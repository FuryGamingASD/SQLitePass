using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task WindowAssociationsAreEncryptedInStorageAndUsedOnlyForTheMatchingTarget()
    {
        using var vault = await TestVault.Create();
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "Unrelated entry", Password = "synthetic" };
        entry.AutoTypeAssociations.Add(new() { Window = "Sign in*Browser", Sequence = "{PASSWORD}" });
        var trash = new PwEntry { GroupId = vault.Trash.Id, Title = "Other" };
        trash.AutoTypeAssociations.Add(new() { Window = "Sign in*Browser", Sequence = "{USERNAME}" });
        await vault.Storage.SaveEntriesBatchAsync([entry, trash], vault.Crypto);
        Assert.Empty(await vault.Storage.FindAutoTypeCandidatesAsync(vault.Crypto, "Other window"));
        var candidates = await vault.Storage.FindAutoTypeCandidatesAsync(vault.Crypto, "Sign in - Browser");
        var candidate = Assert.Single(candidates);
        Assert.Equal(entry.Id, candidate.Id);
        var grid = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, new());
        Assert.All(grid.Entries, item => Assert.Empty(item.AutoTypeAssociations));
        var loaded = await vault.Storage.LoadAutoTypeEntryAsync(entry.Id, candidate.Revision, vault.Crypto);
        try { Assert.Equal("{PASSWORD}", AutoTypeService.ResolveSequence(loaded, "Sign in - Browser")); }
        finally { loaded.ClearSecrets(); }
        entry.Title = "Changed";
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() =>
            vault.Storage.LoadAutoTypeEntryAsync(entry.Id, candidate.Revision, vault.Crypto));
    }
}
