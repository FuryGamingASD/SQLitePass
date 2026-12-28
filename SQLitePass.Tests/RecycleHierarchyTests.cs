using SQLitePass.Core.Models;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task TrashingAnOverdeepTreeLeavesTheVaultWritable()
    {
        using var vault = await TestVault.Create();
        var chain = new List<PwGroup>();
        Guid parent = vault.Root.Id;
        for (int index = 0; index < 63; index++)
        {
            var group = new PwGroup { Name = $"Synthetic {index}", ParentId = parent };
            chain.Add(group);
            parent = group.Id;
        }
        await vault.Storage.SaveGroupsBatchAsync(chain, vault.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.TrashGroupAsync(chain[0].Id, vault.Crypto));
        Assert.False(vault.Storage.IsReadOnly);
        Assert.Equal(vault.Root.Id, (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(g => g.Id == chain[0].Id).ParentId);
        await vault.Storage.SaveGroupAsync(new PwGroup { Name = "Still writable", ParentId = vault.Root.Id }, vault.Crypto);
    }

    [Fact]
    public async Task RecycledTreeRemainsInactiveAndRestoresAsAUnit()
    {
        using var vault = await TestVault.Create();
        var parent = new PwGroup { Name = "Parent", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Child", ParentId = parent.Id, EnableAutoType = true, EnableSearching = true };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        var empty = new PwGroup { Name = "Empty", ParentId = parent.Id };
        await vault.Storage.SaveGroupAsync(empty, vault.Crypto);
        var entry = new PwEntry { GroupId = child.Id, Title = "Synthetic recycled", Password = "synthetic", AutoTypeEnabled = true };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        try
        {
            await vault.Storage.TrashGroupAsync(parent.Id, parent.Revision, "Trash", vault.Crypto);
            var groups = await vault.Storage.LoadAllGroupsAsync(vault.Crypto);
            var recycledParent = groups.Single(group => group.Id == parent.Id);
            Assert.Equal(vault.Trash.Id, recycledParent.ParentId);
            Assert.True(groups.Single(group => group.Id == child.Id).IsRecycleBin);
            Assert.True(groups.Single(group => group.Id == empty.Id).IsRecycleBin);
            Assert.Empty((await vault.Storage.LoadEntryPageAsync(vault.Crypto, new(SearchText: "Synthetic recycled"))).Entries);
            Assert.Equal(entry.Id, Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto,
                new(SearchText: "Synthetic recycled", OnlyRecycleBin: true))).Entries).Id);
            Assert.Empty((await vault.Storage.FindAutoTypeChoicesAsync(vault.Crypto, "Synthetic recycled")).Candidates);
            await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.LoadAutoTypeEntryContextAsync(entry.Id, entry.Revision, vault.Crypto));
            await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.LoadTimeOtpEntryAsync(entry.Id, entry.Revision, vault.Crypto));
            await Assert.ThrowsAsync<InvalidOperationException>(() => vault.Storage.RestoreEntryAsync(entry.Id, entry.Revision, child.Id, vault.Crypto));
            await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.RestoreGroupAsync(parent.Id, recycledParent.Revision - 1, vault.Root.Id, vault.Crypto));
            await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.RestoreGroupAsync(parent.Id, recycledParent.Revision, child.Id, vault.Crypto));
            await vault.Storage.RestoreGroupAsync(parent.Id, recycledParent.Revision, vault.Root.Id, vault.Crypto);
            groups = await vault.Storage.LoadAllGroupsAsync(vault.Crypto);
            Assert.False(groups.Single(group => group.Id == child.Id).IsRecycleBin);
            Assert.Equal(child.Id, (await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto)).GroupId);
            Assert.Equal(entry.Id, Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto, new(SearchText: "Synthetic recycled"))).Entries).Id);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task EmptyRecycleBinChecksTheEntireTreeBeforeDeleting()
    {
        using var vault = await TestVault.Create();
        var group = new PwGroup { Name = "Deleted", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(group, vault.Crypto);
        var entry = new PwEntry { GroupId = group.Id, Title = "Synthetic" };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        await vault.Storage.TrashGroupAsync(group.Id, vault.Crypto);
        var confirmed = await vault.Storage.LoadRecycleBinContentsAsync(vault.Crypto);
        Assert.Equal(2, confirmed.Count);
        var changed = await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto);
        try { changed.Notes = "changed"; await vault.Storage.SaveEntryAsync(changed, vault.Crypto); }
        finally { changed.ClearSecrets(); }
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.EmptyRecycleBinAsync(confirmed, vault.Crypto));
        var current = await vault.Storage.LoadRecycleBinContentsAsync(vault.Crypto);
        Assert.Equal(2, current.Count);
        await vault.Storage.EmptyRecycleBinAsync(current, vault.Crypto);
        Assert.Equal(0, (await vault.Storage.LoadRecycleBinContentsAsync(vault.Crypto)).Count);
        Assert.Contains(await vault.Storage.LoadAllGroupsAsync(vault.Crypto), item => item.Id == vault.Trash.Id);
        entry.ClearSecrets();
    }

    [Fact]
    public async Task MovingAndDeletingEntriesClearsStaleNavigation()
    {
        using var vault = await TestVault.Create();
        var entry = await vault.Add();
        var root = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(group => group.Id == vault.Root.Id);
        root.KeePassLastTopVisibleEntryId = entry.Id;
        await vault.Storage.SaveGroupAsync(root, vault.Crypto);
        await vault.Storage.SaveKeePassEntryNavigationAsync(entry.Id, entry.Id);
        long revision = await vault.Storage.MoveEntryAsync(entry.Id, entry.Revision, vault.Trash.Id, vault.Crypto);
        Assert.Null((await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(group => group.Id == root.Id).KeePassLastTopVisibleEntryId);
        await vault.Storage.DeleteEntryAsync(entry.Id, revision);
        var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
        Assert.Null(snapshot.Metadata.KeePassLastSelectedEntryId);
        Assert.Null(snapshot.Metadata.KeePassLastTopVisibleEntryId);
        entry.ClearSecrets();
    }
}
