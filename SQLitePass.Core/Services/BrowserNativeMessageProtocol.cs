using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SQLitePass.Core.Services;

/// <summary>
/// Message names reserved by the non-secret browser transport contract.
/// Credential-bearing or fill messages are deliberately not part of this set.
/// </summary>
public static class BrowserNativeMessageTypes
{
    public const string Hello = "hello";
    public const string AuthorizationRequest = "authorize";
    public const string AuthorizationDecision = "decision";
    public const string Error = "error";
}

/// <summary>
/// A bounded, versioned and non-secret native-messaging envelope. The payload
/// is restricted to JSON objects; callers must never place credentials or
/// vault data in it.
/// </summary>
public sealed record BrowserNativeMessage(
    int ProtocolVersion,
    string Type,
    string RequestId,
    JsonElement Payload)
{
    public static BrowserNativeMessage Create(
        string type,
        string requestId,
        JsonElement payload) =>
        new(BrowserNativeMessageProtocol.CurrentProtocolVersion, type, requestId, payload.Clone());
}

/// <summary>
/// Implements the browser native-messaging frame without opening a listener or
/// delivering credentials. A frame is a little-endian uint32 byte length
/// followed by one UTF-8 JSON envelope.
/// </summary>
public static class BrowserNativeMessageProtocol
{
    public const int CurrentProtocolVersion = 1;
    public const int MaximumFrameBytes = 64 * 1024;
    public const int MaximumTypeLength = 64;
    public const int MaximumRequestIdLength = 128;
    public const int MaximumPayloadTextLength = 1024;
    private const int MaximumJsonDepth = 32;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.Ordinal)
    {
        BrowserNativeMessageTypes.Hello,
        BrowserNativeMessageTypes.AuthorizationRequest,
        BrowserNativeMessageTypes.AuthorizationDecision,
        BrowserNativeMessageTypes.Error
    };

    public static async ValueTask<BrowserNativeMessage> ReadAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        byte[] header = new byte[sizeof(uint)];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        uint frameLength = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (frameLength == 0 || frameLength > MaximumFrameBytes)
            throw new InvalidDataException("The browser message frame length is outside the allowed bound.");

        byte[] body = new byte[(int)frameLength];
        try
        {
            await ReadExactlyAsync(stream, body, cancellationToken).ConfigureAwait(false);
            string json = StrictUtf8.GetString(body);
            return Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The browser message envelope is not valid JSON.", exception);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("The browser message envelope is not valid UTF-8.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    public static async ValueTask WriteAsync(
        Stream stream,
        BrowserNativeMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(message);
        Validate(message);

        byte[] body = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                protocolVersion = message.ProtocolVersion,
                type = message.Type,
                requestId = message.RequestId,
                payload = message.Payload
            });
        if (body.Length == 0 || body.Length > MaximumFrameBytes)
            throw new InvalidDataException("The browser message envelope exceeds the allowed bound.");

        byte[] frame = new byte[sizeof(uint) + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)body.Length);
        body.CopyTo(frame, sizeof(uint));
        CryptographicOperations.ZeroMemory(body);
        try
        {
            await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(frame);
        }
    }

    public static BrowserNativeMessage Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (StrictUtf8.GetByteCount(json) > MaximumFrameBytes)
            throw new InvalidDataException("The browser message envelope exceeds the allowed bound.");

        try
        {
            using JsonDocument document = JsonDocument.Parse(
                json,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = MaximumJsonDepth
                });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The browser message envelope must be a JSON object.");

            JsonElement root = document.RootElement;
            ValidateProperties(root, ["protocolVersion", "type", "requestId", "payload"]);
            int protocolVersion = ReadInt(root, "protocolVersion");
            string type = ReadString(root, "type", MaximumTypeLength);
            string requestId = ReadString(root, "requestId", MaximumRequestIdLength);
            if (!root.TryGetProperty("payload", out JsonElement payload) || payload.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The browser message payload must be a JSON object.");

            BrowserNativeMessage message = new(protocolVersion, type, requestId, payload.Clone());
            Validate(message);
            return message;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The browser message envelope is not valid JSON.", exception);
        }
    }

    public static void Validate(BrowserNativeMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.ProtocolVersion != CurrentProtocolVersion)
            throw new InvalidDataException("The browser message protocol version is unsupported.");
        ValidateToken(message.Type, MaximumTypeLength, "type");
        if (!AllowedTypes.Contains(message.Type))
            throw new InvalidDataException("The browser message type is not allowed by the non-secret protocol.");
        ValidateToken(message.RequestId, MaximumRequestIdLength, "requestId");
        if (message.Payload.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("The browser message payload must be a JSON object.");
        ValidatePayload(message.Type, message.Payload);
    }

    private static int ReadInt(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out JsonElement value) ||
            !value.TryGetInt32(out int result) || result <= 0)
            throw new InvalidDataException($"The browser message property '{propertyName}' is invalid.");
        return result;
    }

    private static string ReadString(JsonElement root, string propertyName, int maximumLength)
    {
        if (!root.TryGetProperty(propertyName, out JsonElement value) ||
            value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"The browser message property '{propertyName}' is invalid.");
        string? result = value.GetString();
        ValidateToken(result, maximumLength, propertyName);
        return result!;
    }

    private static void ValidateToken(string? value, int maximumLength, string propertyName)
    {
        if (string.IsNullOrEmpty(value) || value.Length > maximumLength ||
            value.Any(char.IsWhiteSpace) || value.Any(char.IsControl))
            throw new InvalidDataException($"The browser message property '{propertyName}' is invalid.");
    }

    private static void ValidatePayload(string type, JsonElement payload)
    {
        string[] allowedProperties = type switch
        {
            BrowserNativeMessageTypes.Hello => ["browser", "extensionId"],
            BrowserNativeMessageTypes.AuthorizationRequest => ["tabId", "pageUrl"],
            BrowserNativeMessageTypes.AuthorizationDecision => ["authorized", "reason"],
            BrowserNativeMessageTypes.Error => ["code", "message"],
            _ => throw new InvalidDataException("The browser message type is not allowed by the non-secret protocol.")
        };

        ValidateProperties(payload, allowedProperties);

        foreach (JsonProperty property in payload.EnumerateObject())
        {
            if (type == BrowserNativeMessageTypes.AuthorizationRequest && property.Name == "tabId")
            {
                if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt64(out long tabId) || tabId <= 0)
                    throw new InvalidDataException("The browser authorization tab id is invalid.");
            }
            else if (type == BrowserNativeMessageTypes.AuthorizationDecision && property.Name == "authorized")
            {
                if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new InvalidDataException("The browser authorization decision is invalid.");
            }
            else
            {
                if (property.Value.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("The browser message payload contains an invalid property value.");
                ValidateToken(property.Value.GetString(), MaximumPayloadTextLength, property.Name);
            }
        }
        if (type == BrowserNativeMessageTypes.AuthorizationDecision)
        {
            string? reasonText = payload.GetProperty("reason").GetString();
            if (!Enum.TryParse<BrowserFillAuthorizationReason>(reasonText, false, out var reason) || !Enum.IsDefined(reason) ||
                reason.ToString() != reasonText || payload.GetProperty("authorized").GetBoolean() != (reason == BrowserFillAuthorizationReason.Authorized))
                throw new InvalidDataException("The browser authorization decision is inconsistent.");
        }
    }

    private static void ValidateProperties(JsonElement element, string[] expected)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!expected.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name))
                throw new InvalidDataException("The browser message contains an unsupported or duplicate property.");
        if (seen.Count != expected.Length)
            throw new InvalidDataException("The browser message is missing a required property.");
    }

    public static BrowserNativeMessage CreateDecision(string requestId, BrowserFillAuthorizationDecision decision)
    {
        if (!Enum.IsDefined(decision.Reason) || decision.IsAuthorized != (decision.Reason == BrowserFillAuthorizationReason.Authorized))
            throw new ArgumentException("The browser authorization decision is inconsistent.", nameof(decision));
        var message = BrowserNativeMessage.Create(BrowserNativeMessageTypes.AuthorizationDecision, requestId,
            JsonSerializer.SerializeToElement(new { authorized = decision.IsAuthorized, reason = decision.Reason.ToString() }));
        Validate(message);
        return message;
    }

    private static async ValueTask ReadExactlyAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (read == 0)
                throw new InvalidDataException("The browser message frame ended before the declared length.");
            offset += read;
        }
    }
}
