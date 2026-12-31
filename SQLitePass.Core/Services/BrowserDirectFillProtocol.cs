using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SQLitePass.Core.Services;

public sealed record BrowserDirectFillRequest(string RequestId, long TabId, BrowserOrigin Origin,
    BrowserExtensionIdentity Extension);

public sealed record BrowserDirectFillContext(string RequestId, long TabId, BrowserOrigin Origin);

/// <summary>Bounded framing used only by the installed browser host and the primary desktop client.</summary>
public static class BrowserDirectFillProtocol
{
    public const int CurrentVersion = 1;
    public const int MaximumFrameBytes = 512 * 1024;
    public const string PipeName = "SQLitePass.BrowserFill.v1";
    public const string ExtensionId = "ahopbmjjdohbgmkgicjllehiiklajlkg";
    public const string FirefoxExtensionId = "sqlitepass-browser@sqlitepass.local";
    private const int MaximumRequestIdLength = 128;
    private const int MaximumExtensionIdLength = 256;

    private sealed class ParsedEnvelope(byte[] buffer, JsonDocument document) : IDisposable
    {
        internal JsonElement Root => document.RootElement;

        public void Dispose()
        {
            document.Dispose();
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    public static async ValueTask<byte[]> ReadFrameAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        byte[] header = new byte[sizeof(uint)];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length is 0 or > MaximumFrameBytes) throw new InvalidDataException("The browser-fill frame length is invalid.");
        byte[] body = new byte[(int)length];
        try
        {
            await ReadExactlyAsync(stream, body, cancellationToken).ConfigureAwait(false);
            return body;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(body);
            throw;
        }
    }

    public static async ValueTask WriteFrameAsync(Stream stream, ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (body.Length is 0 or > MaximumFrameBytes) throw new InvalidDataException("The browser-fill frame length is invalid.");
        byte[] frame = new byte[sizeof(uint) + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)body.Length);
        body.CopyTo(frame.AsMemory(sizeof(uint)));
        try
        {
            await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(frame); }
    }

    public static string ReadMessageType(ReadOnlySpan<byte> body) => ReadEnvelopeHeader(body, "type");

    public static string ReadRequestId(ReadOnlySpan<byte> body) => ReadEnvelopeHeader(body, "requestId");

    public static BrowserDirectFillRequest ParseAuthorizationRequest(ReadOnlySpan<byte> body)
    {
        using ParsedEnvelope envelope = ParseEnvelope(body);
        JsonElement root = envelope.Root;
        RequireProperties(root, ["version", "type", "requestId", "payload"]);
        if (ReadInt(root, "version") != CurrentVersion || ReadString(root, "type", 32) != "authorize")
            throw new InvalidDataException("The browser-fill authorization message is unsupported.");
        string requestId = ReadString(root, "requestId", MaximumRequestIdLength);
        ValidateRequestId(requestId);
        JsonElement payload = ReadPayload(root);
        RequireProperties(payload, ["tabId", "pageUrl", "browser", "extensionId"]);
        long tabId = ReadPositiveInt64(payload, "tabId");
        string pageUrl = ReadString(payload, "pageUrl", BrowserOrigin.MaximumUrlLength);
        if (!BrowserOrigin.TryParsePageUrl(pageUrl, out BrowserOrigin origin)) throw new InvalidDataException("The browser-fill page URL is invalid.");
        string browser = ReadString(payload, "browser", 64);
        string extensionId = ReadString(payload, "extensionId", MaximumExtensionIdLength);
        var extension = BrowserExtensionIdentity.Create(browser, extensionId);
        if (!IsSupportedExtension(extension))
            throw new InvalidDataException("The browser-fill extension identity is invalid.");
        return new BrowserDirectFillRequest(requestId, tabId, origin, extension);
    }

    public static BrowserDirectFillContext ParseContextResult(ReadOnlySpan<byte> body)
    {
        using ParsedEnvelope envelope = ParseEnvelope(body);
        JsonElement root = envelope.Root;
        RequireProperties(root, ["version", "type", "requestId", "payload"]);
        if (ReadInt(root, "version") != CurrentVersion || ReadString(root, "type", 32) != "context")
            throw new InvalidDataException("The browser-fill context response is unsupported.");
        string requestId = ReadString(root, "requestId", MaximumRequestIdLength);
        ValidateRequestId(requestId);
        JsonElement payload = ReadPayload(root);
        RequireProperties(payload, ["tabId", "pageUrl"]);
        long tabId = ReadPositiveInt64(payload, "tabId");
        string pageUrl = ReadString(payload, "pageUrl", BrowserOrigin.MaximumUrlLength);
        if (!BrowserOrigin.TryParsePageUrl(pageUrl, out BrowserOrigin origin)) throw new InvalidDataException("The current browser page URL is invalid.");
        return new BrowserDirectFillContext(requestId, tabId, origin);
    }

    public static byte[] CreateAuthorizationRequest(string requestId, long tabId, string pageUrl,
        BrowserExtensionIdentity extension)
    {
        ValidateRequestId(requestId);
        if (tabId <= 0 || !BrowserOrigin.TryParsePageUrl(pageUrl, out _) || !extension.IsWellFormed)
            throw new ArgumentException("The browser-fill request context is invalid.");
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = CurrentVersion, type = "authorize", requestId,
            payload = new { tabId, pageUrl, browser = extension.Browser, extensionId = extension.ExtensionId }
        });
    }

    public static bool IsSupportedExtension(BrowserExtensionIdentity extension) =>
        (extension.Browser == "chromium" && extension.ExtensionId == ExtensionId) ||
        (extension.Browser == "firefox" && extension.ExtensionId == FirefoxExtensionId);

    public static byte[] CreateContextResult(string requestId, long tabId, string pageUrl)
    {
        ValidateRequestId(requestId);
        if (tabId <= 0 || !BrowserOrigin.TryParsePageUrl(pageUrl, out _))
            throw new ArgumentException("The current browser-fill context is invalid.");
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = CurrentVersion, type = "context", requestId, payload = new { tabId, pageUrl }
        });
    }

    public static byte[] CreateContextCheck(string requestId, long tabId)
    {
        ValidateRequestId(requestId);
        if (tabId <= 0) throw new ArgumentOutOfRangeException(nameof(tabId));
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = CurrentVersion, type = "context-check", requestId, payload = new { tabId }
        });
    }

    public static byte[] CreateDenied(string requestId, string reason)
    {
        ValidateRequestId(requestId);
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 64 || reason.Any(char.IsControl))
            throw new ArgumentException("The browser-fill denial reason is invalid.", nameof(reason));
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = CurrentVersion, type = "denied", requestId, payload = new { reason }
        });
    }

    public static byte[] CreateCredentials(string requestId, BrowserCredentialMaterial credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ValidateRequestId(requestId);
        var buffer = new ArrayBufferWriter<byte>();
        try
        {
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                writer.WriteNumber("version", CurrentVersion);
                writer.WriteString("type", "credentials");
                writer.WriteString("requestId", requestId);
                writer.WriteStartObject("payload");
                writer.WriteBase64String("userName", credentials.UserNameUtf8.Span);
                writer.WriteBase64String("password", credentials.PasswordUtf8.Span);
                writer.WriteEndObject();
                writer.WriteEndObject();
                writer.Flush();
            }
            if (buffer.WrittenCount > MaximumFrameBytes)
                throw new InvalidDataException("The browser-fill credentials exceed the transport bound.");
            return buffer.WrittenSpan.ToArray();
        }
        finally
        {
            if (buffer.WrittenCount > 0)
            {
                Span<byte> written = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(buffer.WrittenSpan), buffer.WrittenCount);
                CryptographicOperations.ZeroMemory(written);
            }
        }
    }

    private static ParsedEnvelope ParseEnvelope(ReadOnlySpan<byte> body)
    {
        if (body.Length is 0 or > MaximumFrameBytes) throw new InvalidDataException("The browser-fill envelope length is invalid.");
        byte[] buffer = body.ToArray();
        JsonDocument document;
        try { document = JsonDocument.Parse(buffer, new JsonDocumentOptions { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow }); }
        catch (JsonException error)
        {
            CryptographicOperations.ZeroMemory(buffer);
            throw new InvalidDataException("The browser-fill envelope is not valid JSON.", error);
        }
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            CryptographicOperations.ZeroMemory(buffer);
            throw new InvalidDataException("The browser-fill envelope must be an object.");
        }
        return new ParsedEnvelope(buffer, document);
    }

    private static string ReadEnvelopeHeader(ReadOnlySpan<byte> body, string propertyName)
    {
        var reader = new Utf8JsonReader(body, new JsonReaderOptions { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            throw new InvalidDataException("The browser-fill envelope must be an object.");
        bool found = false;
        string? value = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) throw new InvalidDataException("The browser-fill envelope is malformed.");
            string name = reader.GetString()!;
            if (!reader.Read()) throw new InvalidDataException("The browser-fill envelope is truncated.");
            if (string.Equals(name, propertyName, StringComparison.Ordinal))
            {
                if (found || reader.TokenType != JsonTokenType.String) throw new InvalidDataException("The browser-fill envelope header is invalid.");
                value = reader.GetString();
                found = true;
            }
            else reader.Skip();
        }
        if (reader.TokenType != JsonTokenType.EndObject || !found || string.IsNullOrEmpty(value) || value.Length > MaximumRequestIdLength)
            throw new InvalidDataException("The browser-fill envelope header is missing or invalid.");
        return value;
    }

    private static JsonElement ReadPayload(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out JsonElement payload) || payload.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("The browser-fill payload is invalid.");
        return payload;
    }

    private static int ReadInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int result) ? result :
            throw new InvalidDataException("The browser-fill protocol version is invalid.");

    private static long ReadPositiveInt64(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.TryGetInt64(out long result) && result > 0 ? result :
            throw new InvalidDataException("The browser-fill tab identifier is invalid.");

    private static string ReadString(JsonElement root, string name, int maximumLength)
    {
        if (!root.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("A browser-fill string field is invalid.");
        string result = value.GetString()!;
        if (result.Length == 0 || result.Length > maximumLength || result.Any(char.IsControl))
            throw new InvalidDataException("A browser-fill string field is outside its bound.");
        return result;
    }

    private static void ValidateRequestId(string requestId)
    {
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > MaximumRequestIdLength ||
            requestId.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)))
            throw new ArgumentException("The browser-fill request identifier is invalid.", nameof(requestId));
    }

    private static void RequireProperties(JsonElement element, string[] expected)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!expected.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name))
                throw new InvalidDataException("The browser-fill message contains an unknown or duplicate field.");
        if (seen.Count != expected.Length) throw new InvalidDataException("The browser-fill message is missing a required field.");
    }

    private static async ValueTask ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (count == 0) throw new InvalidDataException("The browser-fill frame ended before its declared length.");
            offset += count;
        }
    }
}
