namespace SQLitePass.Core.Models;

/// <summary>Bounded KeePass CustomData values exchanged at KDBX/XML boundaries.</summary>
public static class KeePassCustomData
{
    public const int MaximumItems = 256;
    public const int MaximumKeyLength = 256;
    public const int MaximumValueLength = 16 * 1024;

    public static void Validate(IReadOnlyDictionary<string, string>? values, string fieldName)
    {
        if (values is null) return;
        if (values.Count > MaximumItems)
            throw new InvalidDataException($"{fieldName} supera {MaximumItems} elementi.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in values)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > MaximumKeyLength ||
                pair.Key.Any(char.IsControl) || !keys.Add(pair.Key))
                throw new InvalidDataException($"{fieldName} contiene una chiave vuota, duplicata o non valida.");
            if (pair.Value is null || pair.Value.Length > MaximumValueLength || pair.Value.Any(char.IsControl))
                throw new InvalidDataException($"{fieldName} contiene un valore non valido o troppo lungo.");
        }
    }

    public static void ValidateModificationTimes(IReadOnlyDictionary<string, string>? values,
        IReadOnlyDictionary<string, DateTime>? modificationTimes, string fieldName)
    {
        if (modificationTimes is null) return;
        if (modificationTimes.Count > MaximumItems)
            throw new InvalidDataException($"{fieldName} supera {MaximumItems} timestamp.");
        foreach (var (key, timestamp) in modificationTimes)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > MaximumKeyLength || key.Any(char.IsControl) ||
                values is null || !values.ContainsKey(key) || timestamp == DateTime.MinValue)
                throw new InvalidDataException($"{fieldName} contiene un timestamp orfano o non valido.");
        }
    }
}
