using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text.Json;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;

namespace SQLitePass.Core.Services;

/// <summary>Stable identity of an explicitly installed extension binary.</summary>
public readonly record struct ExtensionClientIdentity
{
    private ExtensionClientIdentity(string clientId, string sha256)
        => (ClientId, Sha256) = (clientId, sha256);

    public string ClientId { get; } = string.Empty;
    public string Sha256 { get; } = string.Empty;
    public bool IsValid => IsWellFormed;

    internal bool IsWellFormed => ClientId.Length is > 0 and <= 128 && Sha256.Length == 64 &&
        Sha256.All(Uri.IsHexDigit);

    /// <summary>Creates an identity from bytes read and hashed by the trusted installer or launcher.</summary>
    public static ExtensionClientIdentity FromSha256(string clientId, ReadOnlySpan<byte> digest)
    {
        if (string.IsNullOrWhiteSpace(clientId) || clientId.Length > 128 ||
            clientId.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)))
            throw new ArgumentException("The extension client identifier is invalid.", nameof(clientId));
        if (digest.Length != SHA256.HashSizeInBytes)
            throw new ArgumentException("An extension identity must contain a SHA-256 digest.", nameof(digest));
        return new ExtensionClientIdentity(clientId, Convert.ToHexString(digest));
    }
}

public static class ExtensionApiOperations
{
    public const string GetProtocolInfo = "protocol.info";
    public const string CountActiveEntries = "vault.count-active-entries";
}

/// <summary>A bounded v1 request. Client identity is authenticated by the launcher and is not carried here.</summary>
public sealed record ExtensionApiRequest(int ProtocolVersion, string RequestId, string Operation)
{
    public const int CurrentProtocolVersion = 1;
    public const int MaximumRequestIdLength = 128;
    public static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(30);

    public static ExtensionApiRequest Create(string requestId, string operation) =>
        new(CurrentProtocolVersion, requestId, operation);
}

public sealed record ExtensionApiAcknowledgement(int ProtocolVersion, string RequestId,
    ExtensionApiResultCode ResultCode, int? ActiveEntryCount);

/// <summary>Strict, bounded, length-prefixed UTF-8 JSON framing for the public v1 stdio contract.</summary>
public static class ExtensionApiProtocol
{
    public const int MaximumFrameBytes = 64 * 1024;

    public static byte[] CreateRequest(string operation, string? requestId = null)
    {
        requestId ??= Guid.NewGuid().ToString("N");
        var request = ExtensionApiRequest.Create(requestId, operation);
        ValidateRequest(request);
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = request.ProtocolVersion,
            type = "request",
            requestId = request.RequestId,
            operation = request.Operation
        });
    }

    public static ExtensionApiRequest ParseRequest(ReadOnlySpan<byte> body)
    {
        using JsonDocument document = Parse(body);
        JsonElement root = document.RootElement;
        RequireProperties(root, ["version", "type", "requestId", "operation"]);
        if (!root.GetProperty("version").TryGetInt32(out int version) ||
            root.GetProperty("type").GetString() != "request")
            throw new InvalidDataException("The extension request header is invalid.");
        var request = new ExtensionApiRequest(version, ReadString(root, "requestId"), ReadString(root, "operation"));
        ValidateRequest(request);
        return request;
    }

    public static byte[] CreateResult(string requestId, ExtensionApiResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        ValidateIdentifier(requestId);
        if (!Enum.IsDefined(result.Code) || result.ActiveEntryCount < 0 || result.NegotiatedProtocolVersion < 0 ||
            result.Code != ExtensionApiResultCode.Authorized &&
            (result.ActiveEntryCount.HasValue || result.NegotiatedProtocolVersion.HasValue))
            throw new ArgumentException("The extension result is invalid.", nameof(result));
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = ExtensionApiRequest.CurrentProtocolVersion,
            type = "result",
            requestId,
            code = result.Code.ToString(),
            activeEntryCount = result.ActiveEntryCount,
            negotiatedProtocolVersion = result.NegotiatedProtocolVersion
        });
    }

    public static ExtensionApiResult ParseResult(ReadOnlySpan<byte> body, out string requestId)
    {
        using JsonDocument document = Parse(body);
        JsonElement root = document.RootElement;
        RequireProperties(root, ["version", "type", "requestId", "code", "activeEntryCount", "negotiatedProtocolVersion"]);
        if (!root.GetProperty("version").TryGetInt32(out int version) ||
            version != ExtensionApiRequest.CurrentProtocolVersion || root.GetProperty("type").GetString() != "result")
            throw new InvalidDataException("The extension result header is invalid.");
        requestId = ReadString(root, "requestId");
        string codeText = ReadString(root, "code");
        if (!Enum.TryParse(codeText, ignoreCase: false, out ExtensionApiResultCode code) || !Enum.IsDefined(code))
            throw new InvalidDataException("The extension result code is invalid.");
        int? count = ReadOptionalNonNegativeInt(root, "activeEntryCount");
        int? negotiated = ReadOptionalNonNegativeInt(root, "negotiatedProtocolVersion");
        if (code != ExtensionApiResultCode.Authorized && (count.HasValue || negotiated.HasValue))
            throw new InvalidDataException("A denied extension result contains data.");
        return new ExtensionApiResult(code, count, negotiated);
    }

    public static byte[] CreateAcknowledgement(ExtensionApiAcknowledgement acknowledgement)
    {
        ValidateIdentifier(acknowledgement.RequestId);
        if (acknowledgement.ProtocolVersion != ExtensionApiRequest.CurrentProtocolVersion ||
            !Enum.IsDefined(acknowledgement.ResultCode) || acknowledgement.ActiveEntryCount < 0 ||
            acknowledgement.ResultCode != ExtensionApiResultCode.Authorized && acknowledgement.ActiveEntryCount.HasValue)
            throw new ArgumentException("The extension acknowledgement is invalid.", nameof(acknowledgement));
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = acknowledgement.ProtocolVersion,
            type = "ack",
            requestId = acknowledgement.RequestId,
            code = acknowledgement.ResultCode.ToString(),
            activeEntryCount = acknowledgement.ActiveEntryCount
        });
    }

    public static ExtensionApiAcknowledgement ParseAcknowledgement(ReadOnlySpan<byte> body)
    {
        using JsonDocument document = Parse(body);
        JsonElement root = document.RootElement;
        RequireProperties(root, ["version", "type", "requestId", "code", "activeEntryCount"]);
        if (!root.GetProperty("version").TryGetInt32(out int version) ||
            version != ExtensionApiRequest.CurrentProtocolVersion || root.GetProperty("type").GetString() != "ack")
            throw new InvalidDataException("The extension acknowledgement header is invalid.");
        string requestId = ReadString(root, "requestId");
        if (!Enum.TryParse(ReadString(root, "code"), ignoreCase: false, out ExtensionApiResultCode code) || !Enum.IsDefined(code))
            throw new InvalidDataException("The extension acknowledgement code is invalid.");
        int? count = ReadOptionalNonNegativeInt(root, "activeEntryCount");
        if (code != ExtensionApiResultCode.Authorized && count.HasValue)
            throw new InvalidDataException("A denied extension acknowledgement contains data.");
        return new ExtensionApiAcknowledgement(version, requestId, code, count);
    }

    public static async ValueTask<byte[]> ReadFrameAsync(Stream input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        byte[] header = new byte[sizeof(uint)];
        await ReadExactlyAsync(input, header, cancellationToken).ConfigureAwait(false);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length is 0 or > MaximumFrameBytes) throw new InvalidDataException("The extension frame length is invalid.");
        byte[] body = new byte[(int)length];
        try
        {
            await ReadExactlyAsync(input, body, cancellationToken).ConfigureAwait(false);
            return body;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(body);
            throw;
        }
        finally { CryptographicOperations.ZeroMemory(header); }
    }

    public static async ValueTask WriteFrameAsync(Stream output, ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (body.Length is 0 or > MaximumFrameBytes) throw new InvalidDataException("The extension frame length is invalid.");
        byte[] frame = new byte[sizeof(uint) + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)body.Length);
        body.CopyTo(frame.AsMemory(sizeof(uint)));
        try
        {
            await output.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(frame); }
    }

    private static JsonDocument Parse(ReadOnlySpan<byte> body)
    {
        if (body.Length is 0 or > MaximumFrameBytes) throw new InvalidDataException("The extension message size is invalid.");
        try { return JsonDocument.Parse(body.ToArray(), new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow }); }
        catch (JsonException error) { throw new InvalidDataException("The extension message is not valid JSON.", error); }
    }

    private static void ValidateRequest(ExtensionApiRequest request)
    {
        if (request.ProtocolVersion <= 0) throw new ArgumentOutOfRangeException(nameof(request.ProtocolVersion));
        ValidateIdentifier(request.RequestId);
        if (string.IsNullOrWhiteSpace(request.Operation) || request.Operation.Length > 96 ||
            request.Operation.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)))
            throw new ArgumentException("The extension operation is invalid.", nameof(request.Operation));
    }

    private static void ValidateIdentifier(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > ExtensionApiRequest.MaximumRequestIdLength ||
            value.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)))
            throw new ArgumentException("The extension request identifier is invalid.", nameof(value));
    }

    private static string ReadString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("An extension string field is invalid.");
        string text = value.GetString()!;
        if (string.IsNullOrWhiteSpace(text) || text.Length > ExtensionApiRequest.MaximumRequestIdLength ||
            text.Any(character => char.IsControl(character)))
            throw new InvalidDataException("An extension string field exceeds its bounds.");
        return text;
    }

    private static int? ReadOptionalNonNegativeInt(JsonElement root, string name)
    {
        JsonElement value = root.GetProperty(name);
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (!value.TryGetInt32(out int result) || result < 0)
            throw new InvalidDataException("An extension result number is invalid.");
        return result;
    }

    private static void RequireProperties(JsonElement element, string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("An extension message must be an object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!expected.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name))
                throw new InvalidDataException("An extension message contains an unknown or duplicate field.");
        if (seen.Count != expected.Length) throw new InvalidDataException("An extension message is missing a required field.");
    }

    private static async ValueTask ReadExactlyAsync(Stream input, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int count = await input.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (count == 0) throw new InvalidDataException("The extension frame ended before its declared length.");
            offset += count;
        }
    }
}

public enum ExtensionApiResultCode
{
    Authorized,
    ConsentRequired,
    ClientNotInstalled,
    NotConsented,
    UnsupportedProtocol,
    OperationNotAllowed,
    InvalidRequest,
    RequestReplayed,
    RequestExpired,
    CapacityExceeded,
    VaultChanged,
    Revoked
}

public sealed record ExtensionApiResult(ExtensionApiResultCode Code, int? ActiveEntryCount = null,
    int? NegotiatedProtocolVersion = null)
{
    public bool IsAuthorized => Code == ExtensionApiResultCode.Authorized;
}

public sealed class ExtensionApiTicket
{
    internal ExtensionApiTicket(Guid brokerId, ExtensionApiRequest request, ExtensionClientIdentity client,
        long started, long generation, SqliteStorageProvider storage, CryptoEngine crypto)
        => (BrokerId, Request, Client, Started, Generation, Storage, Crypto) =
            (brokerId, request, client, started, generation, storage, crypto);

    internal Guid BrokerId { get; }
    internal ExtensionApiRequest Request { get; }
    internal ExtensionClientIdentity Client { get; }
    internal long Started { get; }
    internal long Generation { get; }
    internal SqliteStorageProvider Storage { get; }
    internal CryptoEngine Crypto { get; }
}

public readonly record struct ExtensionApiStartResult(ExtensionApiResultCode Code, ExtensionApiTicket? Ticket)
{
    public bool RequiresLocalConsent => Code == ExtensionApiResultCode.ConsentRequired && Ticket != null;
}

/// <summary>
/// Authorizes only the fixed, non-secret v1 read operations. The trusted launcher supplies the
/// observed binary identity. A desktop UI must set locallyConsented only after showing the exact
/// client identity, operation and currently open vault to the user.
/// </summary>
public sealed class ExtensionApiBroker : IDisposable
{
    private const int MaximumInstalledClients = 64;
    private const int MaximumRequestIds = 256;
    private readonly Guid _brokerId = Guid.NewGuid();
    private readonly object _gate = new();
    private readonly HashSet<ExtensionClientIdentity> _installedClients = [];
    private readonly Dictionary<(ExtensionClientIdentity Client, string RequestId), long> _usedRequests = [];
    private readonly Dictionary<(ExtensionClientIdentity Client, string RequestId), ExtensionApiTicket> _pendingRequests = [];
    private readonly SqliteStorageProvider _storage;
    private readonly CryptoEngine _crypto;
    private readonly TimeProvider _clock;
    private long _generation;
    private bool _disposed;

    public ExtensionApiBroker(SqliteStorageProvider storage, CryptoEngine crypto,
        IEnumerable<ExtensionClientIdentity>? installedClients = null, TimeProvider? clock = null)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _crypto = crypto ?? throw new ArgumentNullException(nameof(crypto));
        _clock = clock ?? TimeProvider.System;
        if (installedClients != null)
            foreach (ExtensionClientIdentity client in installedClients)
                RegisterClient(client);
    }

    public void RegisterClient(ExtensionClientIdentity client)
    {
        if (!client.IsWellFormed) throw new ArgumentException("The extension identity is invalid.", nameof(client));
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_installedClients.Contains(client) && _installedClients.Count >= MaximumInstalledClients)
                throw new InvalidOperationException("The extension client installation limit has been reached.");
            _installedClients.Add(client);
        }
    }

    public void RevokeClient(ExtensionClientIdentity client)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _installedClients.Remove(client);
            _generation++;
        }
    }

    public ExtensionApiStartResult Begin(ExtensionApiRequest? request,
        ExtensionClientIdentity authenticatedClient, SqliteStorageProvider storage, CryptoEngine crypto)
    {
        if (request == null || !authenticatedClient.IsWellFormed ||
            string.IsNullOrWhiteSpace(request.RequestId) || request.RequestId.Length > ExtensionApiRequest.MaximumRequestIdLength ||
            request.RequestId.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)))
            return DeniedStart(ExtensionApiResultCode.InvalidRequest);
        if (request.ProtocolVersion != ExtensionApiRequest.CurrentProtocolVersion)
            return DeniedStart(ExtensionApiResultCode.UnsupportedProtocol);
        if (request.Operation is not (ExtensionApiOperations.GetProtocolInfo or ExtensionApiOperations.CountActiveEntries))
            return DeniedStart(ExtensionApiResultCode.OperationNotAllowed);

        lock (_gate)
        {
            if (_disposed) return DeniedStart(ExtensionApiResultCode.Revoked);
            if (!_installedClients.Contains(authenticatedClient)) return DeniedStart(ExtensionApiResultCode.ClientNotInstalled);
            if (!ReferenceEquals(storage, _storage) || !ReferenceEquals(crypto, _crypto)) return DeniedStart(ExtensionApiResultCode.VaultChanged);
            PruneExpiredRequests();
            var key = (authenticatedClient, request.RequestId);
            if (_usedRequests.ContainsKey(key)) return DeniedStart(ExtensionApiResultCode.RequestReplayed);
            if (_usedRequests.Count >= MaximumRequestIds) return DeniedStart(ExtensionApiResultCode.CapacityExceeded);
            long started = _clock.GetTimestamp();
            var ticket = new ExtensionApiTicket(_brokerId, request, authenticatedClient, started, _generation, storage, crypto);
            _usedRequests.Add(key, started);
            _pendingRequests.Add(key, ticket);
            return new ExtensionApiStartResult(ExtensionApiResultCode.ConsentRequired, ticket);
        }
    }

    public async Task<ExtensionApiResult> CompleteAsync(ExtensionApiTicket ticket, bool locallyConsented,
        SqliteStorageProvider storage, CryptoEngine crypto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        long generation;
        lock (_gate)
        {
            if (_disposed) return Denied(ExtensionApiResultCode.Revoked);
            var key = (ticket.Client, ticket.Request.RequestId);
            if (ticket.BrokerId != _brokerId || !_pendingRequests.TryGetValue(key, out ExtensionApiTicket? current) ||
                !ReferenceEquals(current, ticket))
                return Denied(ExtensionApiResultCode.RequestReplayed);
            _pendingRequests.Remove(key);
            if (Expired(ticket.Started)) return Denied(ExtensionApiResultCode.RequestExpired);
            if (ticket.Generation != _generation || !_installedClients.Contains(ticket.Client))
                return Denied(ExtensionApiResultCode.Revoked);
            if (!ReferenceEquals(storage, _storage) || !ReferenceEquals(crypto, _crypto) ||
                !ReferenceEquals(storage, ticket.Storage) || !ReferenceEquals(crypto, ticket.Crypto))
                return Denied(ExtensionApiResultCode.VaultChanged);
            generation = _generation;
            if (!locallyConsented) return Denied(ExtensionApiResultCode.NotConsented);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (ticket.Request.Operation == ExtensionApiOperations.GetProtocolInfo)
        {
            lock (_gate)
            {
                if (_disposed || generation != _generation || !_installedClients.Contains(ticket.Client))
                    return Denied(ExtensionApiResultCode.Revoked);
                return Expired(ticket.Started)
                    ? Denied(ExtensionApiResultCode.RequestExpired)
                    : new ExtensionApiResult(ExtensionApiResultCode.Authorized,
                        NegotiatedProtocolVersion: ExtensionApiRequest.CurrentProtocolVersion);
            }
        }
        int count;
        try { count = await storage.CountActiveEntriesForExtensionAsync(crypto, cancellationToken).ConfigureAwait(false); }
        catch (InvalidOperationException) { return Denied(ExtensionApiResultCode.VaultChanged); }
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_disposed || generation != _generation || !_installedClients.Contains(ticket.Client))
                return Denied(ExtensionApiResultCode.Revoked);
            if (!ReferenceEquals(storage, _storage) || !ReferenceEquals(crypto, _crypto) ||
                !ReferenceEquals(storage, ticket.Storage) || !ReferenceEquals(crypto, ticket.Crypto))
                return Denied(ExtensionApiResultCode.VaultChanged);
            if (Expired(ticket.Started))
                return Denied(ExtensionApiResultCode.RequestExpired);
            return new ExtensionApiResult(ExtensionApiResultCode.Authorized, ActiveEntryCount: count);
        }
    }

    /// <summary>Invalidates all in-flight operations after lock, close, credential change or file replacement.</summary>
    public void RevokePending()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _generation++;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _installedClients.Clear();
            _usedRequests.Clear();
            _pendingRequests.Clear();
            _generation++;
        }
    }

    private bool Expired(long started)
    {
        TimeSpan elapsed = _clock.GetElapsedTime(started, _clock.GetTimestamp());
        return elapsed < TimeSpan.Zero || elapsed > ExtensionApiRequest.MaximumAge;
    }

    private void PruneExpiredRequests()
    {
        foreach (var key in _usedRequests.Where(pair => Expired(pair.Value)).Select(pair => pair.Key).ToArray())
        {
            _usedRequests.Remove(key);
            _pendingRequests.Remove(key);
        }
    }

    private static ExtensionApiResult Denied(ExtensionApiResultCode code) => new(code);
    private static ExtensionApiStartResult DeniedStart(ExtensionApiResultCode code) => new(code, null);
}
