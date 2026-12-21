using SQLitePass.Core.Models;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryBatchEditTests
{
    [Fact]
    public void ApplyEditsOnlyExplicitValuesAndSnapshotsOnlyEntriesThatChange()
    {
        var first = new PwEntry { Revision = 2, Title = "same", UserName = "alice", Password = "first-secret", Tags = "old" };
        var second = new PwEntry { Revision = 4, Title = "same", UserName = "bob", Password = "second-secret", Tags = "old" };
        first.CustomFields.Add(new PwCustomField { Key = "token", Value = "protected", IsProtected = true });
        first.Attachments.Add(new PwAttachment { FileName = "fixture.bin", Data = [1, 2, 3] });
        second.History.Add(second.CreateHistorySnapshot());

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            Title = "shared title",
            Password = "",
            Tags = "",
            AutoTypeEnabled = false
        });

        Assert.Equal(new[] { first, second }, changed);
        Assert.All(changed, entry =>
        {
            Assert.Equal("shared title", entry.Title);
            Assert.Equal("", entry.Password);
            Assert.Equal("", entry.Tags);
            Assert.False(entry.AutoTypeEnabled);
            var snapshot = EntrySerialization.Deserialize(entry.History.Last().SnapshotJson);
            try { Assert.Equal("old", snapshot.Tags); }
            finally { snapshot.ClearSecrets(); }
        });
        Assert.Equal("alice", first.UserName);
        Assert.Equal("bob", second.UserName);
        Assert.Equal("protected", Assert.Single(first.CustomFields).Value);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(first.Attachments).Data);
        Assert.Equal(2, second.History.Count);
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void NoOpPatchDoesNotCreateHistoryAndValidationPrecedesMutation()
    {
        var first = new PwEntry { Revision = 1, Title = "same" };
        var second = new PwEntry { Revision = 1, Title = "same" };
        Assert.Empty(EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch { Title = "same" }));
        Assert.Empty(first.History);
        Assert.Throws<InvalidOperationException>(() => EntryBatchEdit.Apply([first, new PwEntry { Title = "new" }], new EntryBatchEditPatch { Title = "changed" }));
        Assert.Equal("same", first.Title);
        Assert.Empty(first.History);
    }

}

public partial class VaultSecurityTests
{
    [Fact]
    public async Task BatchSaveConflictLeavesEarlierEntryUnchanged()
    {
        using var vault = await TestVault.Create();
        var first = await vault.Add("first original");
        var second = await vault.Add("second original");
        var staleSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, second.Revision);
        var currentSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, second.Revision);
        currentSecond.Password = "concurrent edit";
        await vault.Storage.SaveEntryAsync(currentSecond, vault.Crypto);

        var batchFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, first.Revision);
        var changed = EntryBatchEdit.Apply([batchFirst, staleSecond], new EntryBatchEditPatch { Title = "batch title" });
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.SaveEntriesBatchAsync(changed, vault.Crypto));

        var reloadedFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, first.Revision);
        var reloadedSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, currentSecond.Revision);
        Assert.Equal("Private title", reloadedFirst.Title);
        Assert.Equal("first original", reloadedFirst.Password);
        Assert.Equal("concurrent edit", reloadedSecond.Password);
        Assert.Empty(reloadedFirst.History);
        foreach (var entry in new[] { first, second, staleSecond, currentSecond, batchFirst, reloadedFirst, reloadedSecond }) entry.ClearSecrets();
    }

    [Fact]
    public async Task SuccessfulBatchSaveSurvivesProviderCloseAndReopen()
    {
        using var vault = await TestVault.Create();
        var first = await vault.Add("first original");
        var second = await vault.Add("second original");
        var currentFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, first.Revision);
        var currentSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, second.Revision);
        var changed = EntryBatchEdit.Apply([currentFirst, currentSecond], new EntryBatchEditPatch { Title = "shared batch title" });
        await vault.Storage.SaveEntriesBatchAsync(changed, vault.Crypto);
        string path = vault.Storage.FilePath;
        await vault.Storage.CloseAsync();

        using var master = new MasterKey("test-only-password");
        await using var reopened = await VaultSession.OpenAsync(path, master,
            new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(false));
        Assert.NotNull(reopened);
        var loadedFirst = await reopened.Storage.LoadEntryAsync(first.Id, reopened.Crypto);
        var loadedSecond = await reopened.Storage.LoadEntryAsync(second.Id, reopened.Crypto);
        try
        {
            Assert.Equal(2, loadedFirst.Revision);
            Assert.Equal("shared batch title", loadedFirst.Title);
            Assert.Equal("shared batch title", loadedSecond.Title);
        }
        finally { loadedFirst.ClearSecrets(); loadedSecond.ClearSecrets(); }
    }
}
