using SQLitePass.Core.Models;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task StaleConfirmationCannotPermanentlyDeleteANewerEntry()
    {
        using var vault = await TestVault.Create(backup: true); var entry = await vault.Add();
        long confirmedRevision = entry.Revision;
        entry.Password = "updated after confirmation"; await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        byte[] backup = File.ReadAllBytes(vault.Storage.BackupFilePath);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.DeleteEntryAsync(entry.Id, confirmedRevision));
        Assert.Equal(entry.Password, (await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto)).Password);
        Assert.Equal(backup, File.ReadAllBytes(vault.Storage.BackupFilePath));
        Assert.False(vault.Storage.IsReadOnly);
    }

    [Fact]
    public async Task StaleRevisionRollsBackTheWholePermanentDeletionBatch()
    {
        using var vault = await TestVault.Create(); var first = await vault.Add("one"); var second = await vault.Add("two");
        var confirmed = new Dictionary<Guid, long> { [first.Id] = first.Revision, [second.Id] = second.Revision };
        second.Password = "updated"; await vault.Storage.SaveEntryAsync(second, vault.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.DeleteEntriesBatchAsync(confirmed));
        Assert.Equal(2, (await vault.Storage.LoadEntriesAsync(null, vault.Crypto)).Count);
        confirmed[second.Id] = second.Revision;
        await vault.Storage.DeleteEntriesBatchAsync(confirmed);
        Assert.Empty(await vault.Storage.LoadEntriesAsync(null, vault.Crypto));
    }

    [Fact]
    public async Task RestoreFromTrashPreservesUnloadedDetailsAndRejectsRepeatedRestore()
    {
        using var vault = await TestVault.Create(); var entry = await vault.Add();
        entry.CustomFields.Add(new PwCustomField { Key = "protected", Value = "retained", IsProtected = true });
        entry.Attachments.Add(new PwAttachment { FileName = "synthetic.bin", Data = [1, 2, 3], FileSize = 3 });
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        long trashRevision = await vault.Storage.MoveEntryAsync(entry.Id, entry.Revision, vault.Trash.Id, vault.Crypto);
        long restoredRevision = await vault.Storage.RestoreEntryAsync(entry.Id, trashRevision, vault.Root.Id, vault.Crypto);
        var restored = await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto);
        Assert.Equal(vault.Root.Id, restored.GroupId); Assert.Equal(restoredRevision, restored.Revision);
        Assert.Equal("retained", Assert.Single(restored.CustomFields).Value);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(restored.Attachments).Data);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.RestoreEntryAsync(entry.Id, restored.Revision, vault.Root.Id, vault.Crypto));
    }

    [Fact]
    public async Task RestoreRejectsTrashMissingDestinationsAndStaleRevisions()
    {
        using var vault = await TestVault.Create(); var entry = await vault.Add();
        long revision = await vault.Storage.MoveEntryAsync(entry.Id, entry.Revision, vault.Trash.Id, vault.Crypto);
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.Storage.RestoreEntryAsync(entry.Id, revision, vault.Trash.Id, vault.Crypto));
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.RestoreEntryAsync(entry.Id, revision, Guid.NewGuid(), vault.Crypto));
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.RestoreEntryAsync(entry.Id, revision - 1, vault.Root.Id, vault.Crypto));
        Assert.Equal(vault.Trash.Id, (await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto)).GroupId);
    }

    [Fact]
    public async Task BatchMoveAndRestoreCheckAllRevisionsAndCommitAtomically()
    {
        using var vault = await TestVault.Create();
        var first = await vault.Add("synthetic-one");
        var second = await vault.Add("synthetic-two");
        first.Title = "synthetic-one";
        first.CustomFields.Add(new PwCustomField { Key = "protected", Value = "retained", IsProtected = true });
        first.Attachments.Add(new PwAttachment { FileName = "synthetic.bin", Data = [1, 2, 3], FileSize = 3 });
        first.History.Add(first.CreateHistorySnapshot());
        await vault.Storage.SaveEntryAsync(first, vault.Crypto);
        var work = new PwGroup { Name = "Work", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(work, vault.Crypto);
        var revisions = new Dictionary<Guid, long> { [first.Id] = first.Revision, [second.Id] = second.Revision };

        second.Notes = "concurrent edit";
        await vault.Storage.SaveEntryAsync(second, vault.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.MoveEntriesBatchAsync(revisions, work.Id, vault.Crypto));
        Assert.All(await vault.Storage.LoadEntriesAsync(vault.Root.Id, vault.Crypto), entry =>
        {
            Assert.Contains(entry.Id, revisions.Keys);
            entry.ClearSecrets();
        });
        Assert.Empty(await vault.Storage.LoadEntriesAsync(work.Id, vault.Crypto));

        revisions[second.Id] = second.Revision;
        await vault.Storage.TrashEntriesBatchAsync(revisions, "Trash", vault.Crypto);
        var inTrash = await vault.Storage.LoadEntriesAsync(vault.Trash.Id, vault.Crypto);
        Assert.Equal(2, inTrash.Count);
        foreach (var entry in inTrash) entry.ClearSecrets();
        await Assert.ThrowsAsync<VaultConflictException>(() =>
            vault.Storage.RestoreEntriesBatchAsync(new Dictionary<Guid, long> { [first.Id] = first.Revision }, work.Id, vault.Crypto));

        var trashed = await vault.Storage.LoadEntriesAsync(vault.Trash.Id, vault.Crypto);
        var trashedRevisions = trashed.ToDictionary(entry => entry.Id, entry => entry.Revision);
        foreach (var entry in trashed) entry.ClearSecrets();
        await vault.Storage.RestoreEntriesBatchAsync(trashedRevisions, work.Id, vault.Crypto);
        var moved = await vault.Storage.LoadEntriesAsync(work.Id, vault.Crypto);
        Assert.Equal(2, moved.Count);
        var preserved = moved.Single(entry => entry.Id == first.Id);
        Assert.Equal("retained", Assert.Single(preserved.CustomFields).Value);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(preserved.Attachments).Data);
        Assert.Equal("synthetic-one", Assert.Single(preserved.History).Title);
        foreach (var entry in moved) entry.ClearSecrets();
        Assert.Empty(await vault.Storage.LoadEntriesAsync(vault.Trash.Id, vault.Crypto));
    }
}
