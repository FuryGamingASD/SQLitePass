using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task AutoTypeContextLoadsParentGroupDataAndPathFromOneSnapshotAndClearsItOnDispose()
    {
        using var vault = await TestVault.Create();
        vault.Root.Notes = "root instructions";
        await vault.Storage.SaveGroupAsync(vault.Root, vault.Crypto);
        var parent = new PwGroup { Name = "Accounts", ParentId = vault.Root.Id, Notes = "parent instructions" };
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Bank", ParentId = parent.Id, Notes = "bank instructions" };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        var entry = new PwEntry { GroupId = child.Id, Title = "Account", AutoTypeSequence = "{GROUP_NOTES}" };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        AutoTypeEntryContext context = await vault.Storage.LoadAutoTypeEntryContextAsync(
            entry.Id, entry.Revision, vault.Crypto);
        Assert.Equal("Bank", context.GroupName);
        // KeePass omits the database root from paths for entries in child groups.
        Assert.Equal("Accounts.Bank", context.GroupPath);
        Assert.Equal("bank instructions", context.GroupNotes);
        Assert.Equal(entry.Id, context.Entry.Id);
        context.Dispose();
        Assert.Empty(context.GroupName);
        Assert.Empty(context.GroupPath);
        Assert.Empty(context.GroupNotes);
        Assert.Empty(context.Entry.Title);
    }

    [Fact]
    public async Task AutoTypeContextUsesVaultRootNameForEntriesInTheRootGroup()
    {
        using var vault = await TestVault.Create();
        vault.Root.Name = "Private root";
        await vault.Storage.SaveGroupAsync(vault.Root, vault.Crypto);
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "Root entry" };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        using AutoTypeEntryContext context = await vault.Storage.LoadAutoTypeEntryContextAsync(
            entry.Id, entry.Revision, vault.Crypto);
        Assert.Equal("Private root", context.GroupName);
        Assert.Equal("Private root", context.GroupPath);
    }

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

    [Fact]
    public async Task GlobalAutoTypeExpandsAssociationPlaceholdersFromTheAuthenticatedEntrySnapshot()
    {
        using var vault = await TestVault.Create();
        var group = new PwGroup { Name = "Bank", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(group, vault.Crypto);
        var entry = new PwEntry
        {
            GroupId = group.Id,
            Title = "Portal",
            UserName = "alice",
            Password = "synthetic-password",
            Url = "https://{S:tenant}.example/login"
        };
        entry.CustomFields.Add(new PwCustomField { Key = "tenant", Value = "blue", IsProtected = true });
        entry.AutoTypeAssociations.Add(new()
        {
            Window = "*{USERNAME}@{S:tenant}.example - {GROUP_PATH}*",
            Sequence = "{PASSWORD}"
        });
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        var candidates = await vault.Storage.FindAutoTypeCandidatesAsync(vault.Crypto,
            "alice@blue.example - Bank Browser");
        var candidate = Assert.Single(candidates);
        Assert.Equal(entry.Id, candidate.Id);
        Assert.DoesNotContain("synthetic-password", System.Text.Json.JsonSerializer.Serialize(candidate));
    }
}
