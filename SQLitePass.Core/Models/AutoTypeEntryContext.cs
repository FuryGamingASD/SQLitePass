namespace SQLitePass.Core.Models;

/// <summary>Entry secrets and the notes on the entry's direct parent group, read from one vault snapshot.</summary>
public sealed class AutoTypeEntryContext(PwEntry entry, string groupNotes) : IDisposable
{
    private bool _disposed;

    public PwEntry Entry { get; } = entry ?? throw new ArgumentNullException(nameof(entry));
    public string GroupNotes { get; private set; } = groupNotes ?? string.Empty;

    /// <summary>Transfers entry ownership to a caller that only needs the entry and clears the group notes.</summary>
    public PwEntry DetachEntry()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        GroupNotes = string.Empty;
        _disposed = true;
        return Entry;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Entry.ClearSecrets();
        GroupNotes = string.Empty;
    }
}
