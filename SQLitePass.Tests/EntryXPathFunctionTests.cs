using DgNet.Keepass;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task XPathResolvesAncestorGroupsWithoutMatchingUnrelatedEntriesOrGroups()
    {
        using var vault = await TestVault.Create();
        var parent = new PwGroup { Name = "Parent", Notes = "ancestor note", Tags = "fleet", ParentId = vault.Root.Id,
            KeePassUuid = Guid.NewGuid(), EnableSearching = true };
        parent.CustomData.Add("category", "synthetic");
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Child", ParentId = parent.Id };
        var sibling = new PwGroup { Name = "Sibling", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        await vault.Storage.SaveGroupAsync(sibling, vault.Crypto);
        var direct = new PwEntry { GroupId = parent.Id, Title = "Direct" };
        var nested = new PwEntry { GroupId = child.Id, Title = "Nested" };
        var unrelated = new PwEntry { GroupId = sibling.Id, Title = "Unrelated" };
        await vault.Storage.SaveEntriesBatchAsync([direct, nested, unrelated], vault.Crypto);
        var options = new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath);
        async Task<Guid[]> Search(string expression, Guid? group = null) =>
            (await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, new EntryPageQuery(SearchText: expression,
                GroupId: group, AdvancedSearch: group.HasValue ? options with { Scope = EntrySearchScope.CurrentGroup } : options)))
                .Entries.Select(entry => entry.Id).Order().ToArray();
        try
        {
            Assert.Equal(new[] { direct.Id, nested.Id }.Order(),
                await Search("//Group[Name='Parent' and Notes='ancestor note']/descendant::Entry"));
            Assert.Equal(direct.Id, Assert.Single(await Search("//Group[Name='Parent']/Entry")));
            Assert.Equal(nested.Id, Assert.Single(await Search("//Group[Name='Parent']/Group[Name='Child']/Entry")));
            Assert.Equal(nested.Id, Assert.Single(await Search("//Group[Name='Parent']/descendant::Entry", child.Id)));
            Assert.Empty(await Search("//Group[Name='Parent']"));
            Assert.Equal(nested.Id, Assert.Single(await Search("//Entry/String[Key='Title' and Value='Nested']/Value")));
            Assert.Empty(await Search("//Entry/.."));
            Assert.Empty(await Search("//Group[Name='Missing']/descendant::Entry"));
            Assert.Equal(new[] { direct.Id, nested.Id }.Order(), await Search(
                "//Group[Tags='fleet' and CustomData/Item[Key='category' and Value='synthetic']]/descendant::Entry"));
            string uuid = Convert.ToBase64String(GuidRfc4122.ToBytes(parent.KeePassUuid!.Value));
            Assert.Equal(new[] { direct.Id, nested.Id }.Order(), await Search($"//Group[UUID='{uuid}']/descendant::Entry"));
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { direct.ClearSecrets(); nested.ClearSecrets(); unrelated.ClearSecrets(); }
    }

    [Fact]
    public void XPathRejectsInvalidGroupChainsAsIntegrityFailures()
    {
        var group = new PwGroup { Name = "Cycle" };
        group.ParentId = group.Id;
        var entry = new PwEntry { GroupId = group.Id };
        var matcher = new EntryXPathMatcher("//Entry");
        Assert.Throws<InvalidDataException>(() => matcher.Matches(entry, null, null,
            new Dictionary<Guid, PwGroup> { [group.Id] = group }));
        Assert.Throws<InvalidDataException>(() => matcher.Matches(entry, null, null, new Dictionary<Guid, PwGroup>()));
    }

    [Fact]
    public void XPathDocumentBudgetRejectsOversizedDataBeforeEvaluation()
    {
        var entry = new PwEntry { Title = "Synthetic" };
        string value = new('x', 1_048_576);
        for (int i = 0; i < 9; i++)
            entry.CustomFields.Add(new PwCustomField { Key = "Field" + i, Value = value });
        try
        {
            var matcher = new EntryXPathMatcher("true()");
            Assert.Throws<ArgumentException>(() => matcher.Matches(entry, "Group", ""));
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void XPathProjectsKeePassCustomIconAndSourceUuid()
    {
        var entry = new PwEntry { KeePassUuid = Guid.NewGuid(), CustomIconUuid = Guid.NewGuid() };
        string icon = Convert.ToBase64String(GuidRfc4122.ToBytes(entry.CustomIconUuid));
        string uuid = Convert.ToBase64String(GuidRfc4122.ToBytes(entry.KeePassUuid.Value));
        var matcher = new EntryXPathMatcher($"//Entry[CustomIconUUID = '{icon}' and UUID = '{uuid}']");
        Assert.True(matcher.Matches(entry, "Group", ""));
    }

    [Fact]
    public async Task KeePassXPathFunctionsEvaluateDocumentedFlagsAndCultures()
    {
        using var vault = await TestVault.Create();
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "Alpha42", Password = "Synthetic password", Notes = "one\ntwo",
            BackgroundColor = "#CCFFCC", ForegroundColor = "#123456", OverrideUrl = "https://example.invalid/override",
            KeePassUuid = Guid.NewGuid(), CustomIconUuid = Guid.NewGuid() };
        // A custom icon must exist before a reference can be saved.
        entry.CustomIconUuid = Guid.Empty;
        try
        {
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            var options = new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath);
            string uuid = Convert.ToBase64String(GuidRfc4122.ToBytes(entry.KeePassUuid!.Value));
            string[] matches =
            [
                "//Entry[kp:matches(String[Key='Title']/Value, '^alpha[0-9]+$', 'i')]",
                "//Entry[kp:matches(String[Key='Title']/Value, '^Alpha42$')]",
                "//Entry[kp:matches(String[Key='Missing']/Value, '^$')]",
                "//Entry[kp:matches(String[Key='Notes']/Value, 'one.two', 's')]",
                "//Entry[kp:matches(String[Key='Notes']/Value, '^two$', 'm')]",
                "//Entry[kp:matches(String[Key='Title']/Value, ' A l p h a 4 2 ', 'x')]",
                "//Entry[kp:matches('a.b', 'a.b', 'q')]",
                "//Entry[kp:string-compare('a', 'A', 'en-US', 'i') = 0]",
                "//Entry[kp:string-compare(1, '1') = 0]",
                "//Entry[kp:string-compare('A', 'a', 'en-US', 'u') < 0]",
                "//Entry[kp:string-compare('ä', 'z', 'de-DE') < 0]",
                "//Entry[kp:string-compare('ä', 'z', 'sv-SE') > 0]",
                $"//Entry[UUID = '{uuid}']",
                "//Entry[BackgroundColor = '#CCFFCC' and ForegroundColor = '#123456']",
                "//Entry[not(CustomIconUUID) and OverrideURL = 'https://example.invalid/override']"
            ];
            foreach (string expression in matches)
            {
                var page = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
                    new EntryPageQuery(SearchText: expression, AdvancedSearch: options));
                Assert.Equal(entry.Id, Assert.Single(page.Entries).Id);
                Assert.Empty(page.Entries[0].Password);
                Assert.Empty(page.Entries[0].OverrideUrl);
            }
            var literal = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, new EntryPageQuery(
                SearchText: "//Entry[kp:matches('axb', 'a.b', 'q')]", AdvancedSearch: options));
            Assert.Empty(literal.Entries);
            var overview = await vault.Storage.LoadEntryPageAsync(vault.Crypto, new EntryPageQuery(
                SearchText: "//Entry[OverrideURL = 'https://example.invalid/override']", AdvancedSearch: options));
            Assert.Empty(Assert.Single(overview.Entries).OverrideUrl);
            Assert.Empty(overview.Entries[0].Password);
            var sorted = await vault.Storage.LoadEntryPageAsync(vault.Crypto, new EntryPageQuery(
                SearchText: "//Entry[OverrideURL = 'https://example.invalid/override']", AdvancedSearch: options,
                SortBy: EntrySortField.Password));
            Assert.Empty(Assert.Single(sorted.Entries).Password);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Theory]
    [InlineData("//Entry[kp:unknown('a')]")]
    [InlineData("//Entry[other:matches('a', 'a')]")]
    [InlineData("//Entry[kp:matches('a')]")]
    [InlineData("document('file:///unavailable')")]
    [InlineData("$external")]
    public void XPathRejectsUnknownFunctionsVariablesAndResolvers(string expression)
    {
        var options = new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath);
        Assert.Throws<ArgumentException>(() => EntrySearchValidation.Validate(expression, options));
    }

    [Theory]
    [InlineData("//Entry[kp:matches('a', '[')]")]
    [InlineData("//Entry[kp:matches('a', '(?=a)', '')]")]
    [InlineData("//Entry[kp:matches('a', 'a', 'z')]")]
    [InlineData("//Entry[kp:string-compare('a', 'b', 'not_a_valid_culture_!')]")]
    [InlineData("//Entry[kp:string-compare('a', 'b', 'en-US', 'z')]")]
    public async Task InvalidXPathFunctionArgumentsNeverMarkTheVaultReadOnly(string expression)
    {
        using var vault = await TestVault.Create();
        await vault.Storage.SaveEntryAsync(new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic" }, vault.Crypto);
        var query = new EntryPageQuery(SearchText: expression, AdvancedSearch: new(EntrySearchFields.Title, EntrySearchMode.XPath));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query));
        Assert.False(vault.Storage.IsReadOnly);
        await vault.Storage.SaveEntryAsync(new PwEntry { GroupId = vault.Root.Id, Title = "Still writable" }, vault.Crypto);
    }
}
