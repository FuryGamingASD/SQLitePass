namespace SQLitePass.Core.Models;

/// <summary>
/// Explicit edits for a set of entries. A null value means keep each entry's current value.
/// Empty strings and false are valid, explicit values.
/// </summary>
public sealed record EntryBatchEditPatch
{
    public string? Title { get; init; }
    public string? UserName { get; init; }
    public string? Password { get; init; }
    public string? Url { get; init; }
    public string? Notes { get; init; }
    public string? Tags { get; init; }
    public bool? AutoTypeEnabled { get; init; }
    public string? AutoTypeSequence { get; init; }

    public bool HasChanges => Title != null || UserName != null || Password != null || Url != null ||
        Notes != null || Tags != null || AutoTypeEnabled.HasValue || AutoTypeSequence != null;
}

/// <summary>Applies an explicit patch to complete, persisted entries while preserving per-entry history.</summary>
public static class EntryBatchEdit
{
    public static IReadOnlyList<PwEntry> Apply(IEnumerable<PwEntry> entries, EntryBatchEditPatch patch)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(patch);
        var selected = entries.ToArray();
        if (selected.Length is < 2 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(entries), "A batch edit requires between 2 and 100,000 entries.");
        if (selected.Any(entry => entry is null || !entry.HasLoadedDetails || entry.Revision <= 0))
            throw new InvalidOperationException("Batch editing requires complete, persisted entries.");
        if (selected.Select(entry => entry.Id).Distinct().Count() != selected.Length)
            throw new InvalidDataException("A batch edit cannot include the same entry more than once.");
        if (!patch.HasChanges) return [];

        var updates = new List<(PwEntry Entry, PwEntryHistory Snapshot)>(selected.Length);
        try
        {
            foreach (var entry in selected)
            {
                bool differs =
                    patch.Title != null && !string.Equals(entry.Title, patch.Title, StringComparison.Ordinal) ||
                    patch.UserName != null && !string.Equals(entry.UserName, patch.UserName, StringComparison.Ordinal) ||
                    patch.Password != null && !string.Equals(entry.Password, patch.Password, StringComparison.Ordinal) ||
                    patch.Url != null && !string.Equals(entry.Url, patch.Url, StringComparison.Ordinal) ||
                    patch.Notes != null && !string.Equals(entry.Notes, patch.Notes, StringComparison.Ordinal) ||
                    patch.Tags != null && !string.Equals(entry.Tags, patch.Tags, StringComparison.Ordinal) ||
                    patch.AutoTypeEnabled.HasValue && entry.AutoTypeEnabled != patch.AutoTypeEnabled.Value ||
                    patch.AutoTypeSequence != null && !string.Equals(entry.AutoTypeSequence, patch.AutoTypeSequence, StringComparison.Ordinal);
                if (!differs) continue;
                updates.Add((entry, entry.CreateHistorySnapshot()));
            }
        }
        catch
        {
            foreach (var (_, snapshot) in updates) snapshot.ClearSensitiveValues();
            throw;
        }

        foreach (var (entry, snapshot) in updates)
        {
            entry.History.Add(snapshot);
            if (patch.Title != null) entry.Title = patch.Title;
            if (patch.UserName != null) entry.UserName = patch.UserName;
            if (patch.Password != null) entry.Password = patch.Password;
            if (patch.Url != null) entry.Url = patch.Url;
            if (patch.Notes != null) entry.Notes = patch.Notes;
            if (patch.Tags != null) entry.Tags = patch.Tags;
            if (patch.AutoTypeEnabled.HasValue) entry.AutoTypeEnabled = patch.AutoTypeEnabled.Value;
            if (patch.AutoTypeSequence != null) entry.AutoTypeSequence = patch.AutoTypeSequence;
            entry.UpdatedAt = DateTime.UtcNow;
        }
        return updates.Select(update => update.Entry).ToArray();
    }
}
