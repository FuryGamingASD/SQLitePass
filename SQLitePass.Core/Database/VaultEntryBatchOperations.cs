using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    private const int MaximumBatchEntryOperations = 100_000;

    public Task MoveEntriesBatchAsync(IReadOnlyDictionary<Guid, long> expectedRevisions, Guid destinationId, CryptoEngine crypto)
    {
        ValidateBatch(expectedRevisions);
        CheckCrypto(crypto);
        return WriteAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            if (!groups.Any(group => group.Id == destinationId && !group.IsRecycleBin))
                throw new VaultConflictException("The destination folder is unavailable.");
            var nextEntryOrderByGroup = new Dictionary<Guid, int?>();
            foreach (var (id, revision) in expectedRevisions)
                MoveEntryForBatch(connection, transaction, id, revision, destinationId, key, metadata, groups,
                    nextEntryOrderByGroup, sourceMustBeActive: true);
        });
    }

    public Task TrashEntriesBatchAsync(IReadOnlyDictionary<Guid, long> expectedRevisions, string recycleBinName, CryptoEngine crypto)
    {
        ValidateBatch(expectedRevisions);
        CheckCrypto(crypto);
        return WriteAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            Guid recycleBinId = GetOrCreateRecycleBin(connection, transaction, key, metadata, recycleBinName);
            var nextEntryOrderByGroup = new Dictionary<Guid, int?>();
            foreach (var (id, revision) in expectedRevisions)
                MoveEntryForBatch(connection, transaction, id, revision, recycleBinId, key, metadata, groups,
                    nextEntryOrderByGroup, sourceMustBeActive: true);
            ValidateSystemGroups(ReadGroups(connection, transaction, key, metadata), metadata);
        }, preservedBackupPurpose: "pre-trash-batch");
    }

    public Task RestoreEntriesBatchAsync(IReadOnlyDictionary<Guid, long> expectedRevisions, Guid destinationId, CryptoEngine crypto)
    {
        ValidateBatch(expectedRevisions);
        CheckCrypto(crypto);
        return WriteAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            if (!metadata.RecycleBinGroupId.HasValue)
                throw new InvalidOperationException("The vault does not contain a recycle bin.");
            if (!groups.Any(group => group.Id == destinationId && !group.IsRecycleBin))
                throw new VaultConflictException("The destination folder is unavailable.");
            var nextEntryOrderByGroup = new Dictionary<Guid, int?>();
            foreach (var (id, revision) in expectedRevisions)
                MoveEntryForBatch(connection, transaction, id, revision, destinationId, key, metadata, groups,
                    nextEntryOrderByGroup, sourceMustBeActive: false, requireRecycledSource: true);
        });
    }

    private static void ValidateBatch(IReadOnlyDictionary<Guid, long> expectedRevisions)
    {
        ArgumentNullException.ThrowIfNull(expectedRevisions);
        if (expectedRevisions.Count is < 1 or > MaximumBatchEntryOperations ||
            expectedRevisions.Any(item => item.Key == Guid.Empty || item.Value <= 0))
            throw new InvalidDataException("A batch operation requires 1 to 100,000 stored entries with valid revisions.");
    }

    private static void MoveEntryForBatch(SqliteConnection connection, SqliteTransaction transaction, Guid id, long revision,
        Guid destinationId, CryptoEngine crypto, VaultMetadata metadata, List<PwGroup> groups,
        Dictionary<Guid, int?> nextEntryOrderByGroup, bool sourceMustBeActive,
        Guid? expectedSourceGroupId = null, bool requireRecycledSource = false)
    {
        var entry = ReadEntries(connection, transaction, crypto, metadata, entryId: id).SingleOrDefault()
            ?? throw new VaultConflictException("An entry no longer exists. Refresh the vault before retrying.");
        try
        {
            if (entry.Revision != revision ||
                expectedSourceGroupId.HasValue && entry.GroupId != expectedSourceGroupId.Value ||
                sourceMustBeActive && IsRecycleBinGroup(groups, entry.GroupId) ||
                requireRecycledSource && !IsRecycleBinGroup(groups, entry.GroupId))
                throw new VaultConflictException("An entry changed after selection. Refresh the vault before retrying.");
            if (entry.GroupId == destinationId) return;
            ClearMovedEntryNavigation(connection, transaction, crypto, metadata, entry.GroupId, entry.Id, groups);
            entry.GroupId = destinationId;
            if (!nextEntryOrderByGroup.TryGetValue(destinationId, out int? next))
                nextEntryOrderByGroup[destinationId] = next = NextAuthenticatedEntrySortOrder(connection, transaction, crypto, metadata, destinationId);
            entry.KeePassSortOrder = next;
            if (next.HasValue) nextEntryOrderByGroup[destinationId] = checked(next.Value + 1);
            WriteEntry(connection, transaction, entry, crypto, metadata, assignSortOrderIfMissing: false);
        }
        finally { entry.ClearSecrets(); }
    }
}
