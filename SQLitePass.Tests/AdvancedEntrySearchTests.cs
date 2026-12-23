using System.Text;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Core.Database;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task AdvancedSearchCombinesTermsExclusionsFieldsAndScope()
    {
        using var vault = await TestVault.Create();
        var folder = new PwGroup { Name = "Other", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(folder, vault.Crypto);
        var a = new PwEntry { GroupId = vault.Root.Id, Title = "Web Server", Notes = "production" };
        var b = new PwEntry { GroupId = folder.Id, Title = "Web Server", Notes = "production" };
        var c = new PwEntry { GroupId = vault.Root.Id, Title = "Web Server", Notes = "production test" };
        await vault.Storage.SaveEntriesBatchAsync([a, b, c], vault.Crypto);
        var options = new EntrySearchOptions(EntrySearchFields.Title | EntrySearchFields.Notes);
        var query = new EntryPageQuery(SearchText: "\"Web Server\" production -test", PageSize: 1, AdvancedSearch: options);
        var first = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query);
        Assert.Equal(2, first.MatchedCount); Assert.NotNull(first.NextCursor);
        var next = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query, first.NextCursor);
        Assert.Equal(new[] { a.Id, b.Id }.Order(), first.Entries.Concat(next.Entries).Select(e => e.Id).Order());
        var scoped = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
            query with { GroupId = vault.Root.Id, AdvancedSearch = options with { Scope = EntrySearchScope.CurrentGroup } });
        Assert.Equal(a.Id, Assert.Single(scoped.Entries).Id);
        await Assert.ThrowsAsync<VaultPageChangedException>(() => vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
            query with { AdvancedSearch = options with { MatchCase = true } }, first.NextCursor));
    }

    [Fact]
    public async Task AdvancedSearchCanSearchDirectParentGroupNotes()
    {
        using var vault = await TestVault.Create();
        var parent = new PwGroup { Name = "Credentials", ParentId = vault.Root.Id, Notes = "private fleet access" };
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Nested", ParentId = parent.Id };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        var sibling = new PwGroup { Name = "Other", ParentId = vault.Root.Id, Notes = "public notes" };
        await vault.Storage.SaveGroupAsync(sibling, vault.Crypto);
        var direct = new PwEntry { GroupId = parent.Id, Title = "direct" };
        var nested = new PwEntry { GroupId = child.Id, Title = "nested" };
        var unrelated = new PwEntry { GroupId = sibling.Id, Title = "unrelated" };
        await vault.Storage.SaveEntriesBatchAsync([direct, nested, unrelated], vault.Crypto);

        var query = new EntryPageQuery(SearchText: "fleet", AdvancedSearch: new(EntrySearchFields.GroupNotes));
        var matches = await vault.Storage.LoadEntryPageAsync(vault.Crypto, query);
        Assert.Equal(direct.Id, Assert.Single(matches.Entries).Id);
        Assert.Equal("private fleet access", matches.Groups.Single(group => group.Id == parent.Id).Notes);
        var focused = await vault.Storage.LoadEntryPageAsync(vault.Crypto, query, focusEntryId: direct.Id);
        Assert.Equal(direct.Id, focused.CurrentCursor?.EntryId);

        var defaultSearch = await vault.Storage.LoadEntryPageAsync(vault.Crypto,
            query with { AdvancedSearch = new() });
        Assert.Empty(defaultSearch.Entries);
    }

    [Fact]
    public async Task AdvancedSearchCanOptIntoAttachmentNamesContentAndHistoryWithoutReturningSearchData()
    {
        using var vault = await TestVault.Create();
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "Current" };
        entry.Attachments.Add(new PwAttachment { EntryId = entry.Id, FileName = "fixture.txt", Data = Encoding.UTF8.GetBytes("synthetic attachment content") });
        entry.History.Add(new PwEntryHistory { EntryId = entry.Id, Title = "Previous", Notes = "historical note" });
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        var defaultQuery = new EntryPageQuery(SearchText: "historical", AdvancedSearch: new(EntrySearchFields.Title));
        Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, defaultQuery)).Entries);

        var nameQuery = defaultQuery with { SearchText = "fixture.txt", AdvancedSearch = new(EntrySearchFields.AttachmentNames) };
        var nameResult = Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, nameQuery)).Entries);
        Assert.Empty(nameResult.Attachments);

        var contentQuery = defaultQuery with { SearchText = "attachment content", AdvancedSearch = new(EntrySearchFields.AttachmentContents) };
        var contentResult = Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto, contentQuery)).Entries);
        Assert.Empty(contentResult.Attachments);

        var historyQuery = defaultQuery with { SearchText = "historical note", AdvancedSearch = new(EntrySearchFields.History) };
        var historyResult = Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, historyQuery)).Entries);
        Assert.Empty(historyResult.History);
    }

    [Fact]
    public async Task SearchRulesAreInheritedAndCanBeIgnoredExplicitly()
    {
        using var vault = await TestVault.Create();
        var disabled = new PwGroup { Name = "Archive", ParentId = vault.Root.Id, EnableSearching = false };
        await vault.Storage.SaveGroupAsync(disabled, vault.Crypto);
        var enabledChild = new PwGroup { Name = "Current", ParentId = disabled.Id, EnableSearching = true };
        await vault.Storage.SaveGroupAsync(enabledChild, vault.Crypto);
        var rootEntry = new PwEntry { GroupId = vault.Root.Id, Title = "matching search entry" };
        var hiddenEntry = new PwEntry { GroupId = disabled.Id, Title = "matching search entry" };
        var visibleChildEntry = new PwEntry { GroupId = enabledChild.Id, Title = "matching search entry" };
        await vault.Storage.SaveEntriesBatchAsync([rootEntry, hiddenEntry, visibleChildEntry], vault.Crypto);

        var query = new EntryPageQuery(SearchText: "matching search entry");
        var normal = await vault.Storage.LoadEntryPageAsync(vault.Crypto, query);
        Assert.Equal(new[] { rootEntry.Id, visibleChildEntry.Id }.Order(), normal.Entries.Select(entry => entry.Id).Order());
        var ignored = await vault.Storage.LoadEntryPageAsync(vault.Crypto,
            query with { AdvancedSearch = new(EntrySearchFields.Title, IgnoreGroupSearchSettings: true) });
        Assert.Equal(3, ignored.MatchedCount);
    }

    [Fact]
    public async Task AdvancedSearchRequiresExplicitSecretFieldsAndNeverReturnsSearchOnlyValues()
    {
        using var vault = await TestVault.Create();
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "A", Password = "secret password" };
        entry.CustomFields.Add(new PwCustomField { Key = "public", Value = "public value" });
        entry.CustomFields.Add(new PwCustomField { Key = "private", Value = "protected value", IsProtected = true });
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        var query = new EntryPageQuery(SearchText: "secret", AdvancedSearch: new());
        Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query)).Entries);
        var password = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
            query with { AdvancedSearch = new(EntrySearchFields.Password) });
        var result = Assert.Single(password.Entries);
        Assert.Empty(result.Password); Assert.True(result.HasPassword); Assert.Empty(result.CustomFields);
        var custom = query with { SearchText = "value", AdvancedSearch = new(EntrySearchFields.CustomValues) };
        Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, custom)).Entries);
        custom = custom with { SearchText = "protected value" };
        Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, custom)).Entries);
        var protectedPage = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
            custom with { AdvancedSearch = new(EntrySearchFields.ProtectedCustomValues) });
        Assert.Empty(Assert.Single(protectedPage.Entries).CustomFields);
        Assert.Empty(Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto,
            custom with { AdvancedSearch = new(EntrySearchFields.ProtectedCustomValues) })).Entries).CustomFields);
    }

    [Fact]
    public async Task AdvancedRegexAndInvalidInputDoNotDamageTheVault()
    {
        using var vault = await TestVault.Create();
        await vault.Storage.SaveEntryAsync(new PwEntry { GroupId = vault.Root.Id, Title = "Alpha42" }, vault.Crypto);
        var options = new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.RegularExpression);
        var query = new EntryPageQuery(SearchText: "^alpha[0-9]+$", AdvancedSearch: options);
        Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query)).Entries);
        await Assert.ThrowsAsync<ArgumentException>(() => vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query with { SearchText = "[" }));
        await Assert.ThrowsAsync<ArgumentException>(() => vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query with { SearchText = "(?=a)" }));
        Assert.Throws<ArgumentException>(() => EntrySearchValidation.Validate("\"unclosed", new()));
        Assert.Throws<ArgumentException>(() => EntrySearchValidation.Validate("x", new(EntrySearchFields.None)));
        Assert.False(vault.Storage.IsReadOnly);
        Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query)).Entries);
    }
}
