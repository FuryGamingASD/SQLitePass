namespace SQLitePass.Core.Models;

using SQLitePass.Core.Services;

public enum EntryBatchCustomFieldAction
{
    SetOrAdd,
    Remove
}

/// <summary>Changes one custom field by exact key. Existing protection flags change only when explicitly requested.</summary>
public sealed record EntryBatchCustomFieldChange
{
    public string Key { get; init; } = string.Empty;
    public EntryBatchCustomFieldAction Action { get; init; }
    public string Value { get; init; } = string.Empty;
    public bool ProtectNewField { get; init; } = true;
    /// <summary>When set, also applies the protection marker to an existing matching field.</summary>
    public bool? ProtectExistingField { get; init; }
}

/// <summary>Sets a shared calendar-date expiry, or clears expiry when the date is null.</summary>
public sealed record EntryBatchExpiryChange
{
    public DateTime? ExpiryDate { get; init; }
}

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
    public string? OverrideUrl { get; init; }
    public string? Notes { get; init; }
    public string? Tags { get; init; }
    /// <summary>Sets the KeePass foreground color; an empty string clears it.</summary>
    public string? ForegroundColor { get; init; }
    /// <summary>Sets the KeePass background color; an empty string clears it.</summary>
    public string? BackgroundColor { get; init; }
    /// <summary>Sets the KeePass per-entry protection markers for the five standard fields.</summary>
    public PwStandardFieldProtection? StandardFieldProtection { get; init; }
    public int? IconIndex { get; init; }
    /// <summary>Sets the shared custom icon UUID; <see cref="Guid.Empty"/> clears it.</summary>
    public Guid? CustomIconUuid { get; init; }
    public bool? AutoTypeEnabled { get; init; }
    public string? AutoTypeSequence { get; init; }
    public bool? AutoTypeTwoChannel { get; init; }
    public bool? AutoTypeUseKeePassModifiers { get; init; }
    public bool? AutoTypeUseKeePassEnterAlias { get; init; }
    /// <summary>Replaces all window associations; null leaves each entry unchanged.</summary>
    public IReadOnlyList<AutoTypeWindowAssociation>? AutoTypeAssociations { get; init; }
    public EntryBatchCustomFieldChange? CustomFieldChange { get; init; }
    public EntryBatchExpiryChange? ExpiryChange { get; init; }

    public bool HasChanges => Title != null || UserName != null || Password != null || Url != null ||
        OverrideUrl != null || Notes != null || Tags != null || ForegroundColor != null || BackgroundColor != null ||
        StandardFieldProtection.HasValue ||
        IconIndex.HasValue || CustomIconUuid.HasValue || AutoTypeEnabled.HasValue ||
        AutoTypeSequence != null || AutoTypeTwoChannel.HasValue || AutoTypeUseKeePassModifiers.HasValue ||
        AutoTypeUseKeePassEnterAlias.HasValue || AutoTypeAssociations != null ||
        CustomFieldChange != null || ExpiryChange != null;
}

/// <summary>Applies an explicit patch to complete, persisted entries while preserving per-entry history.</summary>
public static class EntryBatchEdit
{
    private const int MaximumStandardIconIndex = 68;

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

        if (patch.OverrideUrl != null && patch.OverrideUrl.Length > EntryUrlService.MaximumTemplateLength)
            throw new ArgumentOutOfRangeException(nameof(patch), "The URL override exceeds the supported length.");
        if (patch.IconIndex is < 0 or > MaximumStandardIconIndex)
            throw new ArgumentOutOfRangeException(nameof(patch), "The standard icon index is outside the supported range.");
        if (patch.ForegroundColor != null)
            PwEntry.ValidateColor(patch.ForegroundColor, nameof(patch.ForegroundColor));
        if (patch.BackgroundColor != null)
            PwEntry.ValidateColor(patch.BackgroundColor, nameof(patch.BackgroundColor));
        if (patch.StandardFieldProtection is { } protection && (protection & ~PwStandardFieldProtection.All) != 0)
            throw new InvalidDataException("I flag di protezione dei campi standard non sono validi.");
        if (patch.AutoTypeAssociations != null)
            AutoTypeService.ValidateWindowAssociations(selected, patch.AutoTypeAssociations);

        var customFieldChange = patch.CustomFieldChange;
        DateTime? expiryDate = patch.ExpiryChange?.ExpiryDate?.Date;
        static bool SameAssociations(IReadOnlyList<AutoTypeWindowAssociation> left,
            IReadOnlyList<AutoTypeWindowAssociation> right) => left.Count == right.Count &&
            left.Zip(right).All(pair => string.Equals(pair.First.Window, pair.Second.Window, StringComparison.Ordinal) &&
                string.Equals(pair.First.Sequence, pair.Second.Sequence, StringComparison.Ordinal));
        if (customFieldChange != null &&
            (string.IsNullOrWhiteSpace(customFieldChange.Key) ||
             !string.Equals(customFieldChange.Key, customFieldChange.Key.Trim(), StringComparison.Ordinal) ||
             !Enum.IsDefined(customFieldChange.Action) || customFieldChange.Value is null))
            throw new InvalidDataException("The custom field batch operation is invalid.");

        var updates = new List<(PwEntry Entry, PwEntryHistory Snapshot, PwCustomField? MatchingField)>(selected.Length);
        try
        {
            foreach (var entry in selected)
            {
                PwCustomField? matchingField = null;
                if (customFieldChange != null)
                {
                    var matchingFields = entry.CustomFields.Where(field =>
                        string.Equals(field.Key, customFieldChange.Key, StringComparison.Ordinal)).Take(2).ToArray();
                    if (matchingFields.Length > 1)
                        throw new InvalidDataException("A selected entry contains duplicate custom field keys.");
                    matchingField = matchingFields.SingleOrDefault();
                }

                bool customFieldDiffers = customFieldChange != null && customFieldChange.Action switch
                {
                    EntryBatchCustomFieldAction.SetOrAdd => matchingField == null ||
                        !string.Equals(matchingField.Value, customFieldChange.Value, StringComparison.Ordinal) ||
                        customFieldChange.ProtectExistingField.HasValue &&
                        matchingField.IsProtected != customFieldChange.ProtectExistingField.Value,
                    EntryBatchCustomFieldAction.Remove => matchingField != null,
                    _ => false
                };
                bool differs =
                    patch.Title != null && !string.Equals(entry.Title, patch.Title, StringComparison.Ordinal) ||
                    patch.UserName != null && !string.Equals(entry.UserName, patch.UserName, StringComparison.Ordinal) ||
                    patch.Password != null && !string.Equals(entry.Password, patch.Password, StringComparison.Ordinal) ||
                    patch.Url != null && !string.Equals(entry.Url, patch.Url, StringComparison.Ordinal) ||
                    patch.OverrideUrl != null && !string.Equals(entry.OverrideUrl, patch.OverrideUrl, StringComparison.Ordinal) ||
                    patch.Notes != null && !string.Equals(entry.Notes, patch.Notes, StringComparison.Ordinal) ||
                    patch.Tags != null && !string.Equals(entry.Tags, patch.Tags, StringComparison.Ordinal) ||
                    patch.ForegroundColor != null && !string.Equals(entry.ForegroundColor, patch.ForegroundColor, StringComparison.Ordinal) ||
                    patch.BackgroundColor != null && !string.Equals(entry.BackgroundColor, patch.BackgroundColor, StringComparison.Ordinal) ||
                    patch.StandardFieldProtection.HasValue && entry.StandardFieldProtection != patch.StandardFieldProtection.Value ||
                    patch.IconIndex.HasValue && entry.IconIndex != patch.IconIndex.Value ||
                    patch.CustomIconUuid.HasValue && entry.CustomIconUuid != patch.CustomIconUuid.Value ||
                    patch.AutoTypeEnabled.HasValue && entry.AutoTypeEnabled != patch.AutoTypeEnabled.Value ||
                    patch.AutoTypeSequence != null && !string.Equals(entry.AutoTypeSequence, patch.AutoTypeSequence, StringComparison.Ordinal) ||
                    patch.AutoTypeTwoChannel.HasValue && (entry.AutoTypeDataTransferObfuscation != 0) != patch.AutoTypeTwoChannel.Value ||
                    patch.AutoTypeUseKeePassModifiers.HasValue && entry.AutoTypeUseKeePassModifiers != patch.AutoTypeUseKeePassModifiers.Value ||
                    patch.AutoTypeUseKeePassEnterAlias.HasValue && entry.AutoTypeUseKeePassEnterAlias != patch.AutoTypeUseKeePassEnterAlias.Value ||
                    patch.AutoTypeAssociations != null && !SameAssociations(entry.AutoTypeAssociations, patch.AutoTypeAssociations) ||
                    patch.ExpiryChange != null && entry.ExpiryDate?.Date != expiryDate ||
                    customFieldDiffers;
                if (!differs) continue;
                updates.Add((entry, entry.CreateHistorySnapshot(), matchingField));
            }
        }
        catch
        {
            foreach (var (_, snapshot, _) in updates) snapshot.ClearSensitiveValues();
            throw;
        }

        foreach (var (entry, snapshot, matchingField) in updates)
        {
            entry.History.Add(snapshot);
            if (patch.Title != null) entry.Title = patch.Title;
            if (patch.UserName != null) entry.UserName = patch.UserName;
            if (patch.Password != null) entry.Password = patch.Password;
            if (patch.Url != null) entry.Url = patch.Url;
            if (patch.OverrideUrl != null) entry.OverrideUrl = patch.OverrideUrl;
            if (patch.Notes != null) entry.Notes = patch.Notes;
            if (patch.Tags != null) entry.Tags = patch.Tags;
            if (patch.ForegroundColor != null) entry.ForegroundColor = patch.ForegroundColor;
            if (patch.BackgroundColor != null) entry.BackgroundColor = patch.BackgroundColor;
            if (patch.StandardFieldProtection.HasValue) entry.StandardFieldProtection = patch.StandardFieldProtection.Value;
            if (patch.IconIndex.HasValue) entry.IconIndex = patch.IconIndex.Value;
            if (patch.CustomIconUuid.HasValue) entry.CustomIconUuid = patch.CustomIconUuid.Value;
            if (patch.AutoTypeEnabled.HasValue) entry.AutoTypeEnabled = patch.AutoTypeEnabled.Value;
            if (patch.AutoTypeSequence != null) entry.AutoTypeSequence = patch.AutoTypeSequence;
            if (patch.AutoTypeTwoChannel.HasValue) entry.AutoTypeDataTransferObfuscation = patch.AutoTypeTwoChannel.Value ? 1 : 0;
            if (patch.AutoTypeUseKeePassModifiers.HasValue) entry.AutoTypeUseKeePassModifiers = patch.AutoTypeUseKeePassModifiers.Value;
            if (patch.AutoTypeUseKeePassEnterAlias.HasValue) entry.AutoTypeUseKeePassEnterAlias = patch.AutoTypeUseKeePassEnterAlias.Value;
            if (patch.AutoTypeAssociations != null)
            {
                foreach (var association in entry.AutoTypeAssociations) association.Window = association.Sequence = string.Empty;
                entry.AutoTypeAssociations = patch.AutoTypeAssociations.Select(association => new AutoTypeWindowAssociation
                {
                    Window = association.Window,
                    Sequence = association.Sequence
                }).ToList();
            }
            if (patch.ExpiryChange != null) entry.ExpiryDate = expiryDate;
            if (customFieldChange?.Action == EntryBatchCustomFieldAction.Remove)
            {
                matchingField!.Value = string.Empty;
                entry.CustomFields.Remove(matchingField);
            }
            else if (customFieldChange?.Action == EntryBatchCustomFieldAction.SetOrAdd)
            {
                if (matchingField == null)
                    entry.CustomFields.Add(new PwCustomField
                    {
                        EntryId = entry.Id,
                        Key = customFieldChange.Key,
                        Value = customFieldChange.Value,
                        IsProtected = customFieldChange.ProtectNewField
                    });
                else
                {
                    matchingField.Value = customFieldChange.Value;
                    if (customFieldChange.ProtectExistingField.HasValue)
                        matchingField.IsProtected = customFieldChange.ProtectExistingField.Value;
                }
            }
            entry.UpdatedAt = DateTime.UtcNow;
        }
        return updates.Select(update => update.Entry).ToArray();
    }
}
