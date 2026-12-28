using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SQLitePass.Core.Models;

// Read-only projection. Historical snapshots contain credentials, so extract only
// the top-level icon UUID and clear the temporary UTF-8 buffer immediately.
internal sealed class CustomIconHistoryReferenceConverter : JsonConverter<PwEntryHistory>
{
    public override PwEntryHistory Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Invalid history record.");
        var result = new PwEntryHistory();
        bool seenSnapshot = false;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException("Invalid history property.");
            bool isSnapshot = reader.ValueTextEquals("SnapshotJson"u8);
            if (!reader.Read()) throw new JsonException("Incomplete history record.");
            if (!isSnapshot) { reader.Skip(); continue; }
            if (seenSnapshot) throw new JsonException("Duplicate history snapshot.");
            seenSnapshot = true;
            if (reader.TokenType == JsonTokenType.Null) continue;
            if (reader.TokenType != JsonTokenType.String) throw new JsonException("Invalid history snapshot.");

            int length = reader.HasValueSequence ? checked((int)reader.ValueSequence.Length) : reader.ValueSpan.Length;
            if (length == 0) continue;
            byte[] rented = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                int written = reader.CopyString(rented.AsSpan(0, length));
                result.ProjectedCustomIconUuid = ReadIcon(rented.AsSpan(0, written));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(rented.AsSpan(0, length));
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
        if (reader.TokenType != JsonTokenType.EndObject) throw new JsonException("Incomplete history record.");
        return result;
    }

    private static Guid ReadIcon(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = 32 });
        if (!reader.Read()) return Guid.Empty;
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Invalid history snapshot.");
        Guid icon = Guid.Empty;
        bool seenIcon = false;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException("Invalid snapshot property.");
            bool isIcon = reader.ValueTextEquals("CustomIconUuid"u8);
            if (!reader.Read()) throw new JsonException("Incomplete history snapshot.");
            if (isIcon)
            {
                if (seenIcon || reader.TokenType != JsonTokenType.String || !reader.TryGetGuid(out icon))
                    throw new JsonException("Invalid historical icon UUID.");
                seenIcon = true;
            }
            else reader.Skip();
        }
        if (reader.TokenType != JsonTokenType.EndObject || reader.Read())
            throw new JsonException("Invalid history snapshot.");
        return icon;
    }

    public override void Write(Utf8JsonWriter writer, PwEntryHistory value, JsonSerializerOptions options) =>
        throw new NotSupportedException("The custom-icon projection is read-only.");
}
