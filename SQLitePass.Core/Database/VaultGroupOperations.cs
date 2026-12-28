using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    public sealed record RecycleBinContents(IReadOnlyDictionary<Guid, long> Groups, IReadOnlyDictionary<Guid, long> Entries)
    {
        public int Count => Groups.Count + Entries.Count;
    }

    public Task<RecycleBinContents> LoadRecycleBinContentsAsync(CryptoEngine crypto, CancellationToken token = default)
    {
        CheckCrypto(crypto);
        return ReadAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var recycled = groups.Where(group => group.IsRecycleBin).Select(group => group.Id).ToHashSet();
            return new RecycleBinContents(groups.Where(group => group.IsRecycleBin && group.Id != metadata.RecycleBinGroupId)
                .ToDictionary(group => group.Id, group => group.Revision),
                EntryIdentities(c, tx, recycled).ToDictionary(entry => entry.Id, entry => entry.Revision));
        }, token);
    }

    public Task EmptyRecycleBinAsync(RecycleBinContents expected, CryptoEngine crypto, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expected);
        CheckCrypto(crypto);
        return WriteAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var recycled = groups.Where(group => group.IsRecycleBin).Select(group => group.Id).ToHashSet();
            var children = groups.Where(group => group.IsRecycleBin && group.Id != metadata.RecycleBinGroupId)
                .ToDictionary(group => group.Id, group => group.Revision);
            var entries = EntryIdentities(c, tx, recycled).ToDictionary(entry => entry.Id, entry => entry.Revision);
            if (children.Count != expected.Groups.Count || entries.Count != expected.Entries.Count ||
                children.Any(pair => !expected.Groups.TryGetValue(pair.Key, out long revision) || revision != pair.Value) ||
                entries.Any(pair => !expected.Entries.TryGetValue(pair.Key, out long revision) || revision != pair.Value))
                throw new VaultConflictException("The recycle bin changed. Refresh before emptying it.");
            foreach (Guid id in entries.Keys) Execute(c, tx, "DELETE FROM sp_entries WHERE id=$id", ("$id", id.ToString()));
            foreach (Guid id in children.Keys) Execute(c, tx, "DELETE FROM sp_groups WHERE id=$id", ("$id", id.ToString()));
            ClearNavigationReferences(c, tx, key, metadata, children.Keys.ToHashSet(), entries.Keys.ToHashSet());
        }, token, preservedBackupPurpose: "pre-empty-recycle-bin");
    }

    private static void ClearNavigationReferences(SqliteConnection c, SqliteTransaction tx, CryptoEngine key,
        VaultMetadata metadata, HashSet<Guid> removedGroups, HashSet<Guid> removedEntries)
    {
        if (metadata.KeePassLastSelectedGroupId is Guid selectedGroup && removedGroups.Contains(selectedGroup))
            metadata.KeePassLastSelectedGroupId = null;
        if (metadata.KeePassLastTopVisibleGroupId is Guid topGroup && removedGroups.Contains(topGroup))
            metadata.KeePassLastTopVisibleGroupId = null;
        if (metadata.KeePassLastSelectedEntryId is Guid selectedEntry && removedEntries.Contains(selectedEntry))
            metadata.KeePassLastSelectedEntryId = null;
        if (metadata.KeePassLastTopVisibleEntryId is Guid topEntry && removedEntries.Contains(topEntry))
            metadata.KeePassLastTopVisibleEntryId = null;
        foreach (var group in ReadGroups(c, tx, key, metadata))
            if (!removedGroups.Contains(group.Id) && group.KeePassLastTopVisibleEntryId is Guid entry && removedEntries.Contains(entry))
            {
                group.KeePassLastTopVisibleEntryId = null;
                WriteGroup(c, tx, group, key, metadata, preserveUpdatedAt: true);
            }
    }

    private static void ClearMovedEntryNavigation(SqliteConnection c, SqliteTransaction tx, CryptoEngine key,
        VaultMetadata metadata, Guid oldGroupId, Guid entryId, List<PwGroup>? groups = null)
    {
        var group = (groups ?? ReadGroups(c, tx, key, metadata)).SingleOrDefault(item => item.Id == oldGroupId);
        if (group?.KeePassLastTopVisibleEntryId != entryId) return;
        group.KeePassLastTopVisibleEntryId = null;
        WriteGroup(c, tx, group, key, metadata, preserveUpdatedAt: true);
        group.Revision++;
    }
    public async Task<string?> LoadInheritedAutoTypeSequenceAsync(Guid groupId, CryptoEngine crypto)
    {
        var groups = await LoadAllGroupsAsync(crypto).ConfigureAwait(false);
        var byId = groups.ToDictionary(group => group.Id);
        var visited = new HashSet<Guid>();
        Guid? current = groupId;
        while (current.HasValue)
        {
            if (!visited.Add(current.Value) || !byId.TryGetValue(current.Value, out var group))
                throw new InvalidDataException("La gerarchia dei gruppi non è valida.");
            if (!string.IsNullOrWhiteSpace(group.DefaultAutoTypeSequence)) return group.DefaultAutoTypeSequence;
            current = group.ParentId;
        }
        return null;
    }

    public Task TrashGroupAsync(Guid groupId, CryptoEngine crypto) => TrashGroupAsync(groupId, null, null, crypto);

    public Task TrashGroupAsync(Guid groupId, long expectedRevision, string recycleBinName, CryptoEngine crypto) =>
        TrashGroupAsync(groupId, (long?)expectedRevision, recycleBinName, crypto);

    private Task TrashGroupAsync(Guid groupId, long? expectedRevision, string? recycleBinName, CryptoEngine crypto)
    {
        CheckCrypto(crypto);
        return WriteAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []);
            RequireEditableGroup(groups, metadata, groupId, expectedRevision);
            Guid trash = GetOrCreateRecycleBin(c, tx, key, metadata, recycleBinName);
            if (groups.All(group => group.Id != trash)) groups = ReadGroups(c, tx, key, metadata);
            var children = groups.ToLookup(group => group.ParentId);
            var subtree = new List<Guid> { groupId };
            for (int index = 0; index < subtree.Count; index++)
                subtree.AddRange(children[subtree[index]].Select(group => group.Id));
            if (subtree.Contains(trash)) throw new InvalidOperationException("The group contains the recycle bin.");
            var subtreeIds = subtree.ToHashSet();
            var root = groups.Single(group => group.Id == groupId);
            root.ParentId = trash;
            try { ValidateTree(groups, []); }
            catch (InvalidDataException) { throw new VaultConflictException("The recycle bin would make the folder hierarchy too deep."); }

            // Move the tree as a unit so empty groups and entry membership survive.
            foreach (var item in groups.Where(group => subtreeIds.Contains(group.Id) && group.IsEntryTemplatesGroup))
            {
                item.IsEntryTemplatesGroup = false;
                if (item.Id != groupId) { WriteGroup(c, tx, item, key, metadata); item.Revision++; }
            }
            root.LocationChangedAt = DateTime.UtcNow;
            WriteGroup(c, tx, root, key, metadata);
        }, preservedBackupPurpose: "pre-trash-group");
    }

    public Task MoveGroupAsync(Guid groupId, long expectedRevision, Guid destinationId, CryptoEngine crypto)
    {
        CheckCrypto(crypto);
        return WriteAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []);
            var group = RequireEditableGroup(groups, metadata, groupId, expectedRevision);
            if (groups.All(item => item.Id != destinationId || item.IsRecycleBin))
                throw new VaultConflictException("The destination folder is unavailable.");
            if (group.ParentId == destinationId) return;
            var map = groups.ToDictionary(item => item.Id);
            for (Guid? ancestor = destinationId; ancestor.HasValue; ancestor = map[ancestor.Value].ParentId)
                if (ancestor == groupId) throw new VaultConflictException("A folder cannot be moved inside itself.");
            group.ParentId = destinationId;
            group.SortOrder = checked(groups.Where(item => item.Id != groupId && item.ParentId == destinationId)
                .Select(item => item.SortOrder).DefaultIfEmpty(-1).Max() + 1);
            try { ValidateTree(groups, []); }
            catch (InvalidDataException) { throw new VaultConflictException("The destination would make the folder hierarchy too deep."); }
            WriteGroup(c, tx, group, key, metadata);
        });
    }

    public Task RestoreGroupAsync(Guid groupId, long expectedRevision, Guid destinationId, CryptoEngine crypto)
    {
        CheckCrypto(crypto);
        return WriteAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var group = groups.SingleOrDefault(item => item.Id == groupId);
            if (group == null || !group.IsRecycleBin || group.Id == metadata.RecycleBinGroupId || group.Revision != expectedRevision)
                throw new VaultConflictException("The recycled folder changed or is unavailable.");
            if (!groups.Any(item => item.Id == destinationId && !item.IsRecycleBin))
                throw new VaultConflictException("The destination folder is unavailable.");
            group.ParentId = destinationId;
            group.LocationChangedAt = DateTime.UtcNow;
            try { ValidateTree(groups, []); }
            catch (InvalidDataException) { throw new VaultConflictException("The destination would make the folder hierarchy too deep."); }
            WriteGroup(c, tx, group, key, metadata);
        });
    }

    public Task ReorderGroupAsync(Guid groupId, long expectedRevision, bool moveDown, CryptoEngine crypto)
    {
        CheckCrypto(crypto);
        return WriteAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            var group = RequireEditableGroup(groups, metadata, groupId, expectedRevision);
            var siblings = groups.Where(item => item.ParentId == group.ParentId && item.Id != metadata.RootGroupId &&
                item.Id != metadata.RecycleBinGroupId).ToList();
            int index = siblings.FindIndex(item => item.Id == groupId);
            int destination = index + (moveDown ? 1 : -1);
            if (destination < 0 || destination >= siblings.Count) return;
            (siblings[index], siblings[destination]) = (siblings[destination], siblings[index]);
            for (int order = 0; order < siblings.Count; order++)
            {
                if (siblings[order].SortOrder == order) continue;
                siblings[order].SortOrder = order;
                WriteGroup(c, tx, siblings[order], key, metadata);
            }
        });
    }

    private static PwGroup RequireEditableGroup(List<PwGroup> groups, VaultMetadata metadata, Guid id, long? expectedRevision)
    {
        if (id == metadata.RootGroupId || id == metadata.RecycleBinGroupId)
            throw new InvalidOperationException("The vault root and recycle bin are protected.");
        var group = groups.FirstOrDefault(item => item.Id == id);
        if (group == null || group.IsRecycleBin || (expectedRevision.HasValue && group.Revision != expectedRevision))
            throw new VaultConflictException("The folder changed after selection. Refresh before retrying.");
        return group;
    }

    private static Guid GetOrCreateRecycleBin(SqliteConnection c, SqliteTransaction tx, CryptoEngine crypto, VaultMetadata metadata, string? name)
    {
        if (metadata.RecycleBinGroupId is { } id) return id;
        if (string.IsNullOrWhiteSpace(name) || metadata.RootGroupId is not { } root)
            throw new InvalidOperationException("The vault does not contain a recycle bin.");
        var group = new PwGroup { Name = name, ParentId = root, IconIndex = 43, IsRecycleBin = true };
        WriteGroup(c, tx, group, crypto, metadata);
        metadata.RecycleBinGroupId = group.Id;
        return group.Id;
    }
}
