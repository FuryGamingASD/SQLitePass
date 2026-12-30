using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>Creates a new, unsaved entry using the vault and local generator defaults.</summary>
public static class EntryDraftFactory
{
    public static EntryEditDraft CreateNew(Guid groupId, string title, string? defaultUserName,
        IEnumerable<PasswordGeneratorProfile> profiles,
        PwStandardFieldProtection? standardFieldProtection = null)
    {
        if (groupId == Guid.Empty) throw new ArgumentException("A destination group is required.", nameof(groupId));
        var entry = new PwEntry
        {
            GroupId = groupId,
            Title = title ?? string.Empty,
            UserName = defaultUserName ?? string.Empty,
            StandardFieldProtection = standardFieldProtection
        };
        try
        {
            entry.Password = PasswordGenerator.GenerateForNewEntry(profiles) ?? string.Empty;
            return EntryEditDraft.Create(entry);
        }
        finally { entry.ClearSecrets(); }
    }
}
