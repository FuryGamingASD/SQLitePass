using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    /// <summary>
    /// Counts authenticated, active entries for the deliberately narrow extension API.
    /// Only entry/group identity and ancestry flags are projected from the encrypted payloads.
    /// </summary>
    public Task<int> CountActiveEntriesForExtensionAsync(CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<PwGroup> groups = ReadGroups(connection, transaction, key, metadata,
                EntrySerialization.ExtensionCountGroupOptions);
            try
            {
                ValidateTree(groups, []);
                ValidateSystemGroups(groups, metadata);
                Dictionary<Guid, PwGroup> byId = groups.ToDictionary(group => group.Id);
                int count = 0;
                foreach (PwEntry entry in EnumerateEntries(connection, transaction, key, metadata,
                    includeDetails: false, cancellationToken: cancellationToken,
                    projection: EntrySerialization.ExtensionCountOptions))
                {
                    try
                    {
                        if (!byId.TryGetValue(entry.GroupId, out PwGroup? group))
                            throw new InvalidDataException("An extension-count entry refers to an unknown group.");
                        if (IsExtensionCountEligible(group, byId)) count = checked(count + 1);
                    }
                    finally { entry.ClearSecrets(); }
                }
                return count;
            }
            finally
            {
                foreach (PwGroup group in groups) group.ClearNotes();
                groups.Clear();
            }
        }, cancellationToken);
    }

    private static bool IsExtensionCountEligible(PwGroup group, IReadOnlyDictionary<Guid, PwGroup> byId)
    {
        PwGroup? current = group;
        while (current != null)
        {
            if (current.IsRecycleBin || current.IsEntryTemplatesGroup) return false;
            current = current.ParentId is Guid parentId ? byId.GetValueOrDefault(parentId) : null;
        }
        return true;
    }
}
