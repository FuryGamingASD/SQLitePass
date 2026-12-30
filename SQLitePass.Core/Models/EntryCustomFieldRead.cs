namespace SQLitePass.Core.Models;

/// <summary>Non-secret custom-field metadata suitable for presenting a copy choice.</summary>
public readonly record struct EntryCustomFieldName(string Key, bool IsProtected);

/// <summary>A single revision-checked custom-field value held briefly for an explicit clipboard action.</summary>
public sealed class EntryCustomFieldValue(string key, string value, bool isProtected) : IDisposable
{
    public string Key { get; } = key;
    public bool IsProtected { get; } = isProtected;
    public string Value { get; private set; } = value;

    public void Dispose() => Value = string.Empty;
}
