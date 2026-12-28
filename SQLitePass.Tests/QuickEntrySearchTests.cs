using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Theory]
    [InlineData("  //^alpha[0-9]+$//  ", "^alpha[0-9]+$", EntrySearchMode.RegularExpression)]
    [InlineData("alpha beta -test", "alpha beta -test", EntrySearchMode.Simple)]
    [InlineData("https://example.invalid/", "https://example.invalid/", EntrySearchMode.Simple)]
    [InlineData("//", "//", EntrySearchMode.Simple)]
    public void QuickSearchRecognizesOnlyDelimitedRegularExpressions(string input, string expression, EntrySearchMode mode)
    {
        var parsed = QuickEntrySearch.Parse(input);
        Assert.Equal(expression, parsed.Text);
        Assert.Equal(mode, parsed.Options.Mode);
        Assert.Equal(EntrySearchFields.Default, parsed.Options.Fields);
    }

    [Fact]
    public async Task QuickSearchCombinesTermsAndFiltersWithoutSearchingSecrets()
    {
        using var vault = await TestVault.Create();
        var group = new PwGroup { Name = "Other", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(group, vault.Crypto);
        var first = new PwEntry { GroupId = vault.Root.Id, Title = "Web Server", Notes = "production", Password = "private-token", Tags = "fleet" };
        var second = new PwEntry { GroupId = group.Id, Title = "Production Web Server", Tags = "fleet" };
        var excluded = new PwEntry { GroupId = group.Id, Title = "Web Server", Notes = "production test", Tags = "fleet" };
        try
        {
            await vault.Storage.SaveEntriesBatchAsync([first, second, excluded], vault.Crypto);
            var query = new EntryPageQuery(GroupId: vault.Root.Id, SearchText: "\"Web Server\" production -test", Tag: "fleet", PageSize: 1);
            var page = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query);
            Assert.Equal(2, page.MatchedCount);
            Assert.NotNull(page.NextCursor);
            var next = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query, page.NextCursor);
            Assert.Equal(new[] { first.Id, second.Id }.Order(), page.Entries.Concat(next.Entries).Select(e => e.Id).Order());
            Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
                query with { SearchText = "private-token", Tag = "" })).Entries);
        }
        finally { first.ClearSecrets(); second.ClearSecrets(); excluded.ClearSecrets(); }
    }

    [Fact]
    public async Task QuickRegexAndAdvancedExpressionsRemainIndependent()
    {
        using var vault = await TestVault.Create();
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "Alpha42", Password = "secret123" };
        try
        {
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            var query = new EntryPageQuery(SearchText: "//^alpha[0-9]+$//");
            Assert.Equal(entry.Id, Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query)).Entries).Id);
            Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query with
            { SearchText = "//^secret[0-9]+$//" })).Entries);
            Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query with
            { AdvancedSearch = new(EntrySearchFields.Title, EntrySearchMode.Simple) })).Entries);
            var explicitRegex = query with { SearchText = "^secret[0-9]+$",
                AdvancedSearch = new(EntrySearchFields.Password, EntrySearchMode.RegularExpression) };
            Assert.Equal(entry.Id, Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, explicitRegex)).Entries).Id);
        }
        finally { entry.ClearSecrets(); }
    }

    [Theory]
    [InlineData("//[//")]
    [InlineData("\"unclosed")]
    [InlineData("//(?=a)//")]
    public async Task InvalidQuickSearchDoesNotDamageTheVaultOrSaveAProfile(string text)
    {
        using var vault = await TestVault.Create();
        await Assert.ThrowsAsync<ArgumentException>(() => vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
            new EntryPageQuery(SearchText: text)));
        Assert.False(SearchProfile.TryNormalize(new SearchProfile { Name = "Synthetic", SearchText = text }, out _));
        Assert.False(vault.Storage.IsReadOnly);
        await vault.Storage.SaveEntryAsync(new PwEntry { GroupId = vault.Root.Id, Title = "Still writable" }, vault.Crypto);
    }

    [Fact]
    public void QuickProfilesValidateTheirOwnSyntaxWithoutChangingAdvancedProfiles()
    {
        Assert.True(SearchProfile.TryNormalize(new SearchProfile { Name = "Quick", SearchText = "//^alpha$//" }, out _));
        Assert.True(SearchProfile.TryNormalize(new SearchProfile { Name = "Advanced", SearchText = "//Entry/Title",
            AdvancedSearch = new(EntrySearchFields.Title, EntrySearchMode.XPath) }, out _));
    }
}
