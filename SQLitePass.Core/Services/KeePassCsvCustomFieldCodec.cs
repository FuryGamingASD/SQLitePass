using System.Text.Json;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>SQLitePass-only, bounded CSV extension for preserving custom fields.</summary>
internal static class KeePassCsvCustomFieldCodec
{
    internal const string ColumnName = "SQLitePassCustomFields";
    private const int MaximumFields = 256;
    private const int MaximumFieldNameLength = 256;
    private const int MaximumPayloadLength = 1024 * 1024;

    private sealed record TransferField(string Key, string Value, bool Protected);

    internal static string Encode(PwEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Validate(entry.CustomFields);
        string payload = JsonSerializer.Serialize(entry.CustomFields.Select(field =>
            new TransferField(field.Key, field.Value, field.IsProtected)));
        if (payload.Length > MaximumPayloadLength)
            throw new InvalidDataException("I campi personalizzati superano il limite di 1 MiB per record CSV.");
        return payload;
    }

    internal static void Decode(PwEntry entry, string payload)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (payload.Length > MaximumPayloadLength)
            throw new InvalidDataException("I campi personalizzati CSV superano il limite di 1 MiB per record.");
        TransferField?[] fields;
        try
        {
            fields = JsonSerializer.Deserialize<TransferField[]>(payload) ??
                throw new InvalidDataException("La colonna SQLitePassCustomFields non contiene un array JSON.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("La colonna SQLitePassCustomFields non contiene JSON valido.", exception);
        }
        if (fields.Length > MaximumFields || fields.Any(field => field is null || field.Key is null || field.Value is null))
            throw new InvalidDataException("Una voce CSV supera 256 campi personalizzati o contiene un elemento nullo.");
        Validate(fields.Select(field => new PwCustomField { Key = field!.Key, Value = field.Value }));
        foreach (TransferField field in fields!)
            entry.CustomFields.Add(new PwCustomField
            {
                EntryId = entry.Id,
                Key = field.Key,
                Value = field.Value,
                IsProtected = field.Protected
            });
    }

    private static void Validate(IEnumerable<PwCustomField> fields)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (PwCustomField field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Key) || field.Key.Trim() != field.Key ||
                field.Key.Length > MaximumFieldNameLength || field.Key.Any(char.IsControl) ||
                field.Key.Equals(ColumnName, StringComparison.OrdinalIgnoreCase) ||
                !seen.Add(field.Key))
                throw new InvalidDataException("Un campo personalizzato CSV ha un nome vuoto, riservato, duplicato o non valido.");
        }
    }
}
