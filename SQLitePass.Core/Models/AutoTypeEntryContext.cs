namespace SQLitePass.Core.Models;

/// <summary>Entry data and its parent group context, read from one vault snapshot.</summary>
public sealed class AutoTypeEntryContext(PwEntry entry, string groupName, string groupPath, string groupNotes) : IDisposable
{
    private bool _disposed;

    public PwEntry Entry { get; } = entry ?? throw new ArgumentNullException(nameof(entry));
    public string GroupName { get; private set; } = groupName ?? string.Empty;
    public string GroupPath { get; private set; } = groupPath ?? string.Empty;
    public string GroupNotes { get; private set; } = groupNotes ?? string.Empty;

    public AutoTypeEntryContext(PwEntry entry, string groupNotes)
        : this(entry, string.Empty, string.Empty, groupNotes) { }

    /// <summary>Transfers entry ownership and clears parent-group data.</summary>
    public PwEntry DetachEntry()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        GroupName = string.Empty;
        GroupPath = string.Empty;
        GroupNotes = string.Empty;
        _disposed = true;
        return Entry;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Entry.ClearSecrets();
        GroupName = string.Empty;
        GroupPath = string.Empty;
        GroupNotes = string.Empty;
    }
}
