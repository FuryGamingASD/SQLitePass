using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    // Review hypothesis: the XPath document and the results use the same visibility rules.
    // The full-document contract can intentionally differ for currentGroup and disabled groups.
    // Compare the normal and Recycle Bin views with the separate ancestry rule in AGENTS.md.
    [Theory]
    [InlineData("active", 2, 2)]
    [InlineData("recycled", 1, 1)]
    [InlineData("disabled", 1, 2)]
    [InlineData("currentGroup", 1, 2)]
    [InlineData("recycleOnly", 1, 1)]
    public async Task Review306_XPathDocumentRespectsRecyclePartitionAndKeepsFullViewContext(
        string branch, int expectedResults, int expectedDocumentEntries)
    {
        using var v = await TestVault.Create();
        var parent = new PwGroup { Name = "Synthetic branch", ParentId = v.Root.Id, EnableSearching = branch != "disabled" };
        await v.Storage.SaveGroupAsync(parent, v.Crypto);
        var child = new PwGroup { Name = "Synthetic child", ParentId = parent.Id };
        await v.Storage.SaveGroupAsync(child, v.Crypto);
        var first = new PwEntry { GroupId = v.Root.Id, Title = "First" };
        var second = new PwEntry { GroupId = child.Id, Title = "Second" };
        try
        {
            await v.Storage.SaveEntriesBatchAsync([first, second], v.Crypto);
            if (branch is "recycled" or "recycleOnly")
                await v.Storage.TrashGroupAsync(parent.Id, parent.Revision, "Trash", v.Crypto);
            var view = new EntryPageQuery(GroupId: branch == "currentGroup" ? v.Root.Id : null,
                OnlyRecycleBin: branch == "recycleOnly", SearchText: "//Entry",
                AdvancedSearch: new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath,
                    branch == "currentGroup" ? EntrySearchScope.CurrentGroup : EntrySearchScope.AllActive));
            var plain = await v.Storage.LoadEntryGridPageAsync(v.Crypto, view);
            Assert.Equal(expectedResults, plain.Entries.Count);
            var counted = await v.Storage.LoadEntryGridPageAsync(v.Crypto,
                view with { SearchText = $"//Entry[count(//Entry) = {expectedDocumentEntries}]" });
            Assert.Equal(expectedResults, counted.Entries.Count);
            var fullSnapshotCount = await v.Storage.LoadEntryGridPageAsync(v.Crypto,
                view with { SearchText = "//Entry[count(//Entry) = 2]" });
            Assert.Equal(expectedDocumentEntries == 2 ? expectedResults : 0, fullSnapshotCount.Entries.Count);
            foreach (PwEntry entry in plain.Entries.Concat(counted.Entries).Concat(fullSnapshotCount.Entries)) entry.ClearSecrets();
        }
        finally { first.ClearSecrets(); second.ClearSecrets(); }
    }

    [Fact]
    public async Task Review306_NormalXPathIgnoresTrashedDescendantsForCountsPositionsFieldsAndGroups()
    {
        using var v = await TestVault.Create();
        var removedParent = new PwGroup { Name = "Synthetic removed parent", ParentId = v.Root.Id, SortOrder = 0 };
        await v.Storage.SaveGroupAsync(removedParent, v.Crypto);
        var removedChild = new PwGroup { Name = "Synthetic removed child", ParentId = removedParent.Id, SortOrder = 0 };
        await v.Storage.SaveGroupAsync(removedChild, v.Crypto);
        var activeGroup = new PwGroup { Name = "Synthetic active group", ParentId = v.Root.Id, SortOrder = 1 };
        await v.Storage.SaveGroupAsync(activeGroup, v.Crypto);
        var trashed = new PwEntry { GroupId = removedChild.Id, Title = "Synthetic trashed title" };
        var active = new PwEntry { GroupId = activeGroup.Id, Title = "Synthetic active title" };
        try
        {
            await v.Storage.SaveEntriesBatchAsync([trashed, active], v.Crypto);
            await v.Storage.TrashGroupAsync(removedParent.Id, removedParent.Revision, "Trash", v.Crypto);
            var fields = EntrySearchFields.Title | EntrySearchFields.GroupNames;

            async Task<Guid[]> Find(string expression, bool onlyRecycleBin = false)
            {
                var result = await v.Storage.LoadEntryGridPageAsync(v.Crypto, new EntryPageQuery(
                    OnlyRecycleBin: onlyRecycleBin,
                    SearchText: expression,
                    AdvancedSearch: new EntrySearchOptions(fields, EntrySearchMode.XPath, EntrySearchScope.AllActive)));
                try { return result.Entries.Select(entry => entry.Id).ToArray(); }
                finally { foreach (PwEntry entry in result.Entries) entry.ClearSecrets(); }
            }

            Assert.Equal(active.Id, Assert.Single(await Find("(//Entry)[1]")));
            Assert.Equal(active.Id, Assert.Single(await Find("//Entry[count(//Entry) = 1]")));
            Assert.Equal(active.Id, Assert.Single(await Find("//Entry[count(//Group[Name = 'Synthetic removed parent']) = 0]")));
            Assert.Equal(active.Id, Assert.Single(await Find("//Entry[count(//Entry[String[Key = 'Title']/Value = 'Synthetic trashed title']) = 0]")));

            Assert.Equal(trashed.Id, Assert.Single(await Find(
                "//Entry[count(//Entry) = 1 and count(//Group[Name = 'Synthetic active group']) = 0]", onlyRecycleBin: true)));
        }
        finally { trashed.ClearSecrets(); active.ClearSecrets(); }
    }

    [Fact]
    public async Task Review306_AbortedAppendThenRetryAssignsFreshOrder()
    {
        using var v = await TestVault.Create();
        var first = new PwEntry { Id = Guid.Parse("10000000-0000-0000-0000-000000000001"), GroupId = v.Root.Id, Title = "First" };
        var second = new PwEntry { Id = Guid.Parse("20000000-0000-0000-0000-000000000002"), GroupId = v.Root.Id, Title = "Second" };
        try
        {
            v.Storage.SimulateIoFailure = s => { if (s == VaultIoStage.BeforeCommit) throw new IOException("Synthetic rollback"); };
            await Assert.ThrowsAsync<IOException>(() => v.Storage.SaveEntryAsync(first, v.Crypto));
            v.Storage.SimulateIoFailure = null;
            Assert.Equal(0, first.Revision);
            Assert.Null(first.KeePassSortOrder);
            await v.Storage.SaveEntryAsync(second, v.Crypto);
            await v.Storage.SaveEntryAsync(first, v.Crypto);
            PwEntry a = await v.Storage.LoadEntryAsync(first.Id, v.Crypto);
            PwEntry b = await v.Storage.LoadEntryAsync(second.Id, v.Crypto);
            try
            {
                var page = await v.Storage.LoadEntryGridPageAsync(v.Crypto, new EntryPageQuery(
                    SearchText: "//Entry[position() = 1]", AdvancedSearch: new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath)));
                Console.WriteLine($"First committed entry still first in XPath: {Assert.Single(page.Entries).Id == second.Id}");
                Console.WriteLine($"Saved before retry={b.KeePassSortOrder}, saved on retry={a.KeePassSortOrder}");
                Assert.Equal(0, b.KeePassSortOrder);
                Assert.Equal(1, a.KeePassSortOrder);
                Assert.Equal(1, first.KeePassSortOrder);
                Assert.Equal(second.Id, Assert.Single(page.Entries).Id);
            }
            finally { a.ClearSecrets(); b.ClearSecrets(); }
        }
        finally { v.Storage.SimulateIoFailure = null; first.ClearSecrets(); second.ClearSecrets(); }
    }

    [Fact]
    public async Task Review306_AbortedBatchRetryAfterIntermediateInsertKeepsCallerOrderTransactionalAndExportsIt()
    {
        using var v = await TestVault.Create();
        var orderGroup = new PwGroup { ParentId = v.Root.Id, Name = "Synthetic order group" };
        await v.Storage.SaveGroupAsync(orderGroup, v.Crypto);
        var first = new PwEntry { Id = Guid.Parse("30000000-0000-0000-0000-000000000003"), GroupId = orderGroup.Id, Title = "Batch first" };
        var second = new PwEntry { Id = Guid.Parse("40000000-0000-0000-0000-000000000004"), GroupId = orderGroup.Id, Title = "Batch second" };
        var middle = new PwEntry { Id = Guid.Parse("50000000-0000-0000-0000-000000000005"), GroupId = orderGroup.Id, Title = "Committed middle" };
        try
        {
            v.Storage.SimulateIoFailure = stage =>
            {
                if (stage == VaultIoStage.BeforeCommit) throw new IOException("Synthetic batch rollback");
            };
            await Assert.ThrowsAsync<IOException>(() => v.Storage.SaveEntriesBatchAsync([first, second], v.Crypto));
            Assert.Equal(0, first.Revision);
            Assert.Equal(0, second.Revision);
            Assert.Null(first.KeePassSortOrder);
            Assert.Null(second.KeePassSortOrder);

            v.Storage.SimulateIoFailure = null;
            await v.Storage.SaveEntryAsync(middle, v.Crypto);
            await v.Storage.SaveEntriesBatchAsync([first, second], v.Crypto);
            Assert.Equal(1, first.KeePassSortOrder);
            Assert.Equal(2, second.KeePassSortOrder);

            var firstByXPath = await v.Storage.LoadEntryGridPageAsync(v.Crypto, new EntryPageQuery(
                SearchText: "(//Entry)[1]", AdvancedSearch: new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath)));
            Assert.Equal("Committed middle", Assert.Single(firstByXPath.Entries).Title);
            foreach (PwEntry entry in firstByXPath.Entries) entry.ClearSecrets();
            var ordered = await v.Storage.LoadEntryGridPageAsync(v.Crypto, new EntryPageQuery(
                SortBy: EntrySortField.Title, SearchText: "//Entry",
                AdvancedSearch: new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath)));
            Assert.Equal(new[] { "Committed middle", "Batch first", "Batch second" },
                ordered.Entries.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
            foreach (PwEntry entry in ordered.Entries) entry.ClearSecrets();

            string path = v.Storage.FilePath;
            await v.Storage.CloseAsync();
            using var master = new MasterKey("test-only-password");
            await using var reopened = await VaultSession.OpenAsync(path, master,
                new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(true));
            Assert.NotNull(reopened);
            List<PwEntry> reloaded = await reopened!.Storage.LoadEntriesAsync(orderGroup.Id, reopened.Crypto);
            try
            {
                Assert.Equal(new int?[] { 0, 1, 2 }, reloaded.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.KeePassSortOrder));
                Assert.Equal(new[] { "Committed middle", "Batch first", "Batch second" },
                    reloaded.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
            }
            finally { foreach (PwEntry entry in reloaded) entry.ClearSecrets(); }

            var reopenedFirstByXPath = await reopened.Storage.LoadEntryGridPageAsync(reopened.Crypto, new EntryPageQuery(
                SearchText: "(//Entry)[1]", AdvancedSearch: new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath)));
            Assert.Equal("Committed middle", Assert.Single(reopenedFirstByXPath.Entries).Title);
            foreach (PwEntry entry in reopenedFirstByXPath.Entries) entry.ClearSecrets();

            string exportPath = Path.Combine(v.DirectoryPath, "order-after-retry.kdbx");
            await reopened.Storage.ExportKdbxAsync(exportPath, reopened.Crypto, "Synthetic order export password");
            using var exported = new DgNet.Keepass.Database(exportPath, "Synthetic order export password");
            exported.Open();
            Assert.Equal(new[] { "Committed middle", "Batch first", "Batch second" },
                exported.FindGroup("Synthetic order group")!.Entries.Select(entry => entry.Title));
        }
        finally
        {
            v.Storage.SimulateIoFailure = null;
            first.ClearSecrets(); second.ClearSecrets(); middle.ClearSecrets();
        }
    }

    [Fact]
    public async Task Review306_ExplicitKeePassOrderIsPreservedBySingleAndBatchSaves()
    {
        using var v = await TestVault.Create();
        var explicitEntry = new PwEntry { GroupId = v.Root.Id, Title = "Explicit order", KeePassSortOrder = 17 };
        try
        {
            await v.Storage.SaveEntryAsync(explicitEntry, v.Crypto);
            Assert.Equal(17, explicitEntry.KeePassSortOrder);
            var automaticEntry = new PwEntry { GroupId = v.Root.Id, Title = "Automatic order" };
            await v.Storage.SaveEntriesBatchAsync([automaticEntry], v.Crypto);
            Assert.Equal(18, automaticEntry.KeePassSortOrder);
            explicitEntry.ClearSecrets();
            automaticEntry.ClearSecrets();
        }
        finally { explicitEntry.ClearSecrets(); }
    }

    [Fact]
    public void Review306_XPathProjectionAppliesObjectAndTextBudgetsDuringStreamingCollection()
    {
        var root = new PwGroup { Name = "Synthetic root", IsRoot = true };
        var matcher = new EntrySearchMatcher("//Entry",
            new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath));

        int textRowsRead = 0;
        Assert.Throws<ArgumentException>(() => matcher.MatchXPathDocument(Entries(() => textRowsRead++), [root],
            new EntryXPathDocumentLimits(MaximumEntries: 10, MaximumGroups: 10, MaximumTextLength: 10, MaximumValues: 100)));
        Assert.Equal(2, textRowsRead);

        int objectRowsRead = 0;
        Assert.Throws<ArgumentException>(() => matcher.MatchXPathDocument(Entries(() => objectRowsRead++), [root],
            new EntryXPathDocumentLimits(MaximumEntries: 1, MaximumGroups: 10, MaximumTextLength: 10_000, MaximumValues: 100)));
        Assert.Equal(2, objectRowsRead);

        IEnumerable<PwEntry> Entries(Action onRead)
        {
            for (int index = 0; index < 3; index++)
            {
                var entry = new PwEntry
                {
                    Id = Guid.Parse($"60000000-0000-0000-0000-{index + 1:000000000000}"),
                    GroupId = root.Id,
                    Title = "x"
                };
                try
                {
                    onRead();
                    yield return entry;
                }
                finally { entry.ClearSecrets(); }
            }
        }
    }
}
