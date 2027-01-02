using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task MixedEntryOrderBatchKeepsReservationsIndependentAcrossInterleavedGroups()
    {
        using var vault = await TestVault.Create();
        var firstGroup = new PwGroup { ParentId = vault.Root.Id, Name = "Synthetic mixed order first" };
        var secondGroup = new PwGroup { ParentId = vault.Root.Id, Name = "Synthetic mixed order second" };
        await vault.Storage.SaveGroupsBatchAsync([firstGroup, secondGroup], vault.Crypto);

        var firstAutomatic = new PwEntry { GroupId = firstGroup.Id, Title = "First group automatic" };
        var secondAutomatic = new PwEntry { GroupId = secondGroup.Id, Title = "Second group automatic" };
        var firstExplicit = new PwEntry { GroupId = firstGroup.Id, Title = "First group explicit", KeePassSortOrder = 17 };
        var secondExplicit = new PwEntry { GroupId = secondGroup.Id, Title = "Second group explicit", KeePassSortOrder = 1 };
        var firstAfterExplicit = new PwEntry { GroupId = firstGroup.Id, Title = "First group after explicit" };
        var secondAfterExplicit = new PwEntry { GroupId = secondGroup.Id, Title = "Second group after explicit" };
        PwEntry[] entries = [firstAutomatic, secondAutomatic, firstExplicit, secondExplicit,
            firstAfterExplicit, secondAfterExplicit];
        try
        {
            await vault.Storage.SaveEntriesBatchAsync(entries, vault.Crypto);

            Assert.Equal(0, firstAutomatic.KeePassSortOrder);
            Assert.Equal(0, secondAutomatic.KeePassSortOrder);
            Assert.Equal(17, firstExplicit.KeePassSortOrder);
            Assert.Equal(1, secondExplicit.KeePassSortOrder);
            Assert.Equal(18, firstAfterExplicit.KeePassSortOrder);
            Assert.Equal(2, secondAfterExplicit.KeePassSortOrder);

            List<PwEntry> firstStored = await vault.Storage.LoadEntriesAsync(firstGroup.Id, vault.Crypto);
            List<PwEntry> secondStored = await vault.Storage.LoadEntriesAsync(secondGroup.Id, vault.Crypto);
            try
            {
                Assert.Equal(new[] { "First group automatic", "First group explicit", "First group after explicit" },
                    firstStored.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
                Assert.Equal(new[] { "Second group automatic", "Second group explicit", "Second group after explicit" },
                    secondStored.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
            }
            finally
            {
                foreach (PwEntry entry in firstStored) entry.ClearSecrets();
                foreach (PwEntry entry in secondStored) entry.ClearSecrets();
            }
        }
        finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
    }

    [Fact]
    public async Task MixedEntryOrderBatchRollbackRetryReopensAndExportsInAuthenticatedOrder()
    {
        using var vault = await TestVault.Create();
        var group = new PwGroup { ParentId = vault.Root.Id, Name = "Synthetic mixed retry order" };
        await vault.Storage.SaveGroupAsync(group, vault.Crypto);

        var first = new PwEntry { GroupId = group.Id, Title = "Batch first" };
        var explicitEntry = new PwEntry { GroupId = group.Id, Title = "Batch explicit", KeePassSortOrder = 17 };
        var last = new PwEntry { GroupId = group.Id, Title = "Batch last" };
        var intermediate = new PwEntry { GroupId = group.Id, Title = "Committed intermediate" };
        try
        {
            vault.Storage.SimulateIoFailure = stage =>
            {
                if (stage == VaultIoStage.BeforeCommit) throw new IOException("Synthetic mixed-order rollback");
            };
            await Assert.ThrowsAsync<IOException>(() =>
                vault.Storage.SaveEntriesBatchAsync([first, explicitEntry, last], vault.Crypto));
            Assert.Equal(0, first.Revision);
            Assert.Equal(0, explicitEntry.Revision);
            Assert.Equal(0, last.Revision);
            Assert.Null(first.KeePassSortOrder);
            Assert.Equal(17, explicitEntry.KeePassSortOrder);
            Assert.Null(last.KeePassSortOrder);
            Assert.Empty(await vault.Storage.LoadEntriesAsync(group.Id, vault.Crypto));

            vault.Storage.SimulateIoFailure = null;
            await vault.Storage.SaveEntryAsync(intermediate, vault.Crypto);
            await vault.Storage.SaveEntriesBatchAsync([first, explicitEntry, last], vault.Crypto);
            Assert.Equal(0, intermediate.KeePassSortOrder);
            Assert.Equal(1, first.KeePassSortOrder);
            Assert.Equal(17, explicitEntry.KeePassSortOrder);
            Assert.Equal(18, last.KeePassSortOrder);

            List<PwEntry> stored = await vault.Storage.LoadEntriesAsync(group.Id, vault.Crypto);
            try
            {
                Assert.Equal(new[] { "Committed intermediate", "Batch first", "Batch explicit", "Batch last" },
                    stored.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
            }
            finally { foreach (PwEntry entry in stored) entry.ClearSecrets(); }

            string path = vault.Storage.FilePath;
            await vault.Storage.CloseAsync();
            using var master = new MasterKey("test-only-password");
            await using var reopened = await VaultSession.OpenAsync(path, master,
                new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(false));
            Assert.NotNull(reopened);

            var thirdByXPath = await reopened!.Storage.LoadEntryGridPageAsync(reopened.Crypto, new EntryPageQuery(
                SearchText: "//Entry[position() = 3]",
                AdvancedSearch: new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath)));
            try { Assert.Equal("Batch explicit", Assert.Single(thirdByXPath.Entries).Title); }
            finally { foreach (PwEntry entry in thirdByXPath.Entries) entry.ClearSecrets(); }

            List<PwEntry> reloaded = await reopened.Storage.LoadEntriesAsync(group.Id, reopened.Crypto);
            try
            {
                Assert.Equal(new int?[] { 0, 1, 17, 18 },
                    reloaded.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.KeePassSortOrder));
                Assert.Equal(new[] { "Committed intermediate", "Batch first", "Batch explicit", "Batch last" },
                    reloaded.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
            }
            finally { foreach (PwEntry entry in reloaded) entry.ClearSecrets(); }

            string exportPath = Path.Combine(vault.DirectoryPath, "mixed-order-retry.kdbx");
            await reopened.Storage.ExportKdbxAsync(exportPath, reopened.Crypto, "Synthetic mixed order export password");
            using var exported = new DgNet.Keepass.Database(exportPath, "Synthetic mixed order export password");
            exported.Open();
            Assert.Equal(new[] { "Committed intermediate", "Batch first", "Batch explicit", "Batch last" },
                exported.FindGroup("Synthetic mixed retry order")!.Entries.Select(entry => entry.Title));
        }
        finally
        {
            vault.Storage.SimulateIoFailure = null;
            first.ClearSecrets();
            explicitEntry.ClearSecrets();
            last.ClearSecrets();
            intermediate.ClearSecrets();
        }
    }

    [Fact]
    public async Task MixedEntryOrderReservationUsesFinalIntegerIndexAndRejectsFurtherAutomaticOrder()
    {
        using var vault = await TestVault.Create();
        var lastExplicit = new PwEntry
        {
            GroupId = vault.Root.Id,
            Title = "Synthetic penultimate order",
            KeePassSortOrder = int.MaxValue - 1
        };
        var lastAutomatic = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic final order" };
        var beyondLimit = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic order beyond limit" };
        try
        {
            await vault.Storage.SaveEntryAsync(lastExplicit, vault.Crypto);

            await Assert.ThrowsAsync<OverflowException>(() =>
                vault.Storage.SaveEntriesBatchAsync([lastAutomatic, beyondLimit], vault.Crypto));
            Assert.Equal(0, lastAutomatic.Revision);
            Assert.Null(lastAutomatic.KeePassSortOrder);
            Assert.Equal(0, beyondLimit.Revision);
            Assert.Null(beyondLimit.KeePassSortOrder);

            await vault.Storage.SaveEntryAsync(lastAutomatic, vault.Crypto);
            Assert.Equal(int.MaxValue, lastAutomatic.KeePassSortOrder);

            await Assert.ThrowsAsync<OverflowException>(() => vault.Storage.SaveEntryAsync(beyondLimit, vault.Crypto));
            Assert.Equal(0, beyondLimit.Revision);
            Assert.Null(beyondLimit.KeePassSortOrder);

            List<PwEntry> stored = await vault.Storage.LoadEntriesAsync(vault.Root.Id, vault.Crypto);
            try
            {
                Assert.Equal(new int?[] { int.MaxValue - 1, int.MaxValue },
                    stored.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.KeePassSortOrder));
                Assert.DoesNotContain(stored, entry => entry.Title == beyondLimit.Title);
            }
            finally { foreach (PwEntry entry in stored) entry.ClearSecrets(); }
        }
        finally
        {
            lastExplicit.ClearSecrets();
            lastAutomatic.ClearSecrets();
            beyondLimit.ClearSecrets();
        }
    }

    [Fact]
    public async Task MixedEntryOrderBatchPreservesLegacyFallbackForEntriesWithoutAnAuthenticatedOrder()
    {
        using var vault = await TestVault.Create();
        var legacy = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic legacy order" };
        var firstAutomatic = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic first automatic" };
        var explicitEntry = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic explicit", KeePassSortOrder = 17 };
        var lastAutomatic = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic last automatic" };
        try
        {
            await vault.Storage.SaveEntryAsync(legacy, vault.Crypto);
            legacy.KeePassSortOrder = null;
            await vault.Storage.SaveEntryAsync(legacy, vault.Crypto);

            await vault.Storage.SaveEntriesBatchAsync([firstAutomatic, explicitEntry, lastAutomatic], vault.Crypto);

            Assert.Null(firstAutomatic.KeePassSortOrder);
            Assert.Equal(17, explicitEntry.KeePassSortOrder);
            Assert.Null(lastAutomatic.KeePassSortOrder);
            Assert.Equal(2, legacy.Revision);
            Assert.Equal(1, firstAutomatic.Revision);
            Assert.Equal(1, explicitEntry.Revision);
            Assert.Equal(1, lastAutomatic.Revision);
        }
        finally
        {
            legacy.ClearSecrets();
            firstAutomatic.ClearSecrets();
            explicitEntry.ClearSecrets();
            lastAutomatic.ClearSecrets();
        }
    }
}
