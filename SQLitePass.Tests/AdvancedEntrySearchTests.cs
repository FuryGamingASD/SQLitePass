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
    public async Task AdvancedSearchFindsGroupNamesPathsAndSourceUuids()
    {
        using var vault = await TestVault.Create();
        var parent = new PwGroup { Name = "Parent", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Child", ParentId = parent.Id };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        var direct = new PwEntry { GroupId = parent.Id, Title = "Direct", KeePassUuid = Guid.NewGuid() };
        var nested = new PwEntry { GroupId = child.Id, Title = "Nested" };
        await vault.Storage.SaveEntriesBatchAsync([direct, nested], vault.Crypto);
        async Task<Guid[]> Search(string text, EntrySearchFields fields, EntrySearchMode mode = EntrySearchMode.Simple) =>
            (await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, new EntryPageQuery(SearchText: text,
                AdvancedSearch: new(fields, mode)))).Entries.Select(entry => entry.Id).ToArray();
        try
        {
            Assert.Equal(direct.Id, Assert.Single(await Search("Parent", EntrySearchFields.GroupNames)));
            Assert.Equal(nested.Id, Assert.Single(await Search("Child", EntrySearchFields.GroupNames)));
            Assert.Equal(new[] { direct.Id, nested.Id }.Order(), (await Search("Parent", EntrySearchFields.GroupPaths)).Order());
            string path = System.Text.RegularExpressions.Regex.Escape(vault.Root.Name + "\nParent\nChild");
            Assert.Equal(nested.Id, Assert.Single(await Search("^" + path + "$", EntrySearchFields.GroupPaths, EntrySearchMode.RegularExpression)));
            string source = Convert.ToHexString(DgNet.Keepass.GuidRfc4122.ToBytes(direct.KeePassUuid!.Value));
            Assert.Equal(direct.Id, Assert.Single(await Search(source.ToLowerInvariant(), EntrySearchFields.Uuids)));
            string native = Convert.ToHexString(DgNet.Keepass.GuidRfc4122.ToBytes(nested.Id));
            Assert.Equal(nested.Id, Assert.Single(await Search(native, EntrySearchFields.Uuids)));
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { direct.ClearSecrets(); nested.ClearSecrets(); }
    }

    [Fact]
    public async Task SearchUsesIndividualInheritedTagsAndHonorsGroupSearchRules()
    {
        using var vault = await TestVault.Create();
        var parent = new PwGroup { Name = "Parent", Tags = "fleet;shared", ParentId = vault.Root.Id, EnableSearching = false };
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Child", Tags = "child", ParentId = parent.Id };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        var entry = new PwEntry { GroupId = child.Id, Title = "Nested", Tags = "direct;two" };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        var options = new EntrySearchOptions(EntrySearchFields.Tags, EntrySearchMode.RegularExpression);
        var query = new EntryPageQuery(SearchText: "^fleet$", AdvancedSearch: options);
        Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query)).Entries);
        query = query with { AdvancedSearch = options with { IgnoreGroupSearchSettings = true } };
        Assert.Equal(entry.Id, Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query)).Entries).Id);
        Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query with { SearchText = "^fleet;shared$" })).Entries);
        Assert.Equal(entry.Id, Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
            query with { SearchText = "^direct$" })).Entries).Id);
        Assert.Empty((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query with
        { SearchText = "fleet -direct", AdvancedSearch = new(EntrySearchFields.Tags, IgnoreGroupSearchSettings: true) })).Entries);
    }

    [Fact]
    public void SearchProfilesPreserveNewFieldFlagsAndLegacyDefaults()
    {
        var fields = EntrySearchFields.GroupNames | EntrySearchFields.GroupPaths | EntrySearchFields.Uuids |
            EntrySearchFields.Icons | EntrySearchFields.Colors | EntrySearchFields.Dates | EntrySearchFields.OverrideUrl |
            EntrySearchFields.EntryCustomData | EntrySearchFields.GroupCustomData | EntrySearchFields.GroupSettings;
        var profile = new SearchProfile { Name = "Synthetic", SearchText = "test", AdvancedSearch = new(fields) };
        var roundTrip = System.Text.Json.JsonSerializer.Deserialize<SearchProfile>(System.Text.Json.JsonSerializer.Serialize(profile));
        Assert.True(SearchProfile.TryNormalize(roundTrip, out var normalized));
        Assert.Equal(fields, normalized.AdvancedSearch!.Fields);
        Assert.False(new EntrySearchOptions().Fields.HasFlag(EntrySearchFields.GroupNames));

        var group = new PwGroup { Name = "Synthetic metadata group", Notes = "Synthetic group notes", DefaultAutoTypeSequence = "{USERNAME}" };
        group.CustomData.Add("SyntheticGroupKey", "Synthetic group metadata");
        var entry = new PwEntry
        {
            GroupId = group.Id,
            Title = "Synthetic metadata entry",
            IconIndex = 7,
            BackgroundColor = "#A1B2C3",
            CreatedAt = new DateTime(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc),
            OverrideUrl = "https://synthetic.invalid/override"
        };
        entry.CustomData.Add("SyntheticEntryKey", "Synthetic entry metadata");
        var groups = new Dictionary<Guid, PwGroup> { [group.Id] = group };
        foreach (var (flag, text) in new[]
        {
            (EntrySearchFields.Icons, "7"), (EntrySearchFields.Colors, "#A1B2C3"),
            (EntrySearchFields.Dates, "2025-03-04"), (EntrySearchFields.OverrideUrl, "synthetic.invalid"),
            (EntrySearchFields.EntryCustomData, "Synthetic entry metadata"),
            (EntrySearchFields.GroupCustomData, "Synthetic group metadata"),
            (EntrySearchFields.GroupSettings, "{USERNAME}")
        })
            Assert.True(new EntrySearchMatcher(text, new(flag)).Matches(entry, group.Notes, group.Name, groups), flag.ToString());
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
    public async Task XPathSearchUsesKeePassShapedFieldsAndDirectGroupContextWithoutReturningSearchData()
    {
        using var vault = await TestVault.Create();
        var group = new PwGroup { Name = "Operations", ParentId = vault.Root.Id, Notes = "private fleet access" };
        await vault.Storage.SaveGroupAsync(group, vault.Crypto);
        var entry = new PwEntry { GroupId = group.Id, Title = "VPN", Notes = "production" };
        entry.CustomFields.Add(new PwCustomField { Key = "Environment", Value = "staging" });
        entry.Attachments.Add(new PwAttachment { EntryId = entry.Id, FileName = "instructions.pdf", Data = [1, 2, 3] });
        entry.History.Add(new PwEntryHistory { EntryId = entry.Id, Title = "Previous title" });
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        var title = new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath);
        var titleQuery = new EntryPageQuery(SearchText: "//Entry/String[(Key = 'Title') and contains(Value, 'VPN')]/..",
            AdvancedSearch: title);
        var result = Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, titleQuery)).Entries);
        Assert.Empty(result.Password); Assert.Empty(result.CustomFields); Assert.Empty(result.Attachments); Assert.Empty(result.History);

        var groupQuery = titleQuery with
        {
            SearchText = "//Group[contains(Notes, 'fleet')]/Entry",
            AdvancedSearch = new(EntrySearchFields.GroupNotes, EntrySearchMode.XPath)
        };
        Assert.Equal(entry.Id, Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto, groupQuery)).Entries).Id);

        var customQuery = titleQuery with
        {
            SearchText = "//Entry/String[(Key = 'Environment') and (Value = 'staging')]/..",
            AdvancedSearch = new(EntrySearchFields.CustomNames | EntrySearchFields.CustomValues, EntrySearchMode.XPath)
        };
        Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto, customQuery)).Entries);

        var attachmentQuery = titleQuery with
        {
            SearchText = "//Entry/Binary/Key[contains(., '.pdf')]/../..",
            AdvancedSearch = new(EntrySearchFields.AttachmentNames, EntrySearchMode.XPath)
        };
        Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto, attachmentQuery)).Entries);

        var historyQuery = titleQuery with
        {
            SearchText = "count(//Entry/History/Entry) = 1",
            AdvancedSearch = new(EntrySearchFields.History, EntrySearchMode.XPath)
        };
        Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto, historyQuery)).Entries);
    }

    [Fact]
    public async Task XPathSearchRequiresExplicitOptInForProtectedHistoryAttachmentsAndGroupNotes()
    {
        using var vault = await TestVault.Create();
        var group = new PwGroup { Name = "Synthetic group", ParentId = vault.Root.Id, Notes = "Synthetic private group note",
            DefaultAutoTypeSequence = "{USERNAME}", EnableAutoType = true };
        await vault.Storage.SaveGroupAsync(group, vault.Crypto);
        var entry = new PwEntry
        {
            GroupId = group.Id,
            Title = "Synthetic visible title",
            Password = "Synthetic protected password",
            OverrideUrl = "https://example.invalid/synthetic",
            BackgroundColor = "#CCFFCC"
        };
        entry.CustomData.Add("SyntheticEntryData", "Synthetic entry metadata value");
        entry.CustomFields.Add(new PwCustomField { Key = "SyntheticProtected", Value = "Synthetic protected custom value", IsProtected = true });
        entry.CustomFields.Add(new PwCustomField { Key = "SyntheticPublic", Value = "Synthetic public custom value" });
        entry.Attachments.Add(new PwAttachment { EntryId = entry.Id, FileName = "synthetic-private.txt", Data = Encoding.UTF8.GetBytes("synthetic attachment body") });
        entry.History.Add(new PwEntryHistory { EntryId = entry.Id, Title = "Synthetic previous", Notes = "Synthetic historical secret" });
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        async Task<bool> Matches(string expression, EntrySearchFields fields) =>
            (await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, new EntryPageQuery(SearchText: expression,
                AdvancedSearch: new(fields, EntrySearchMode.XPath)))).Entries.Any(result => result.Id == entry.Id);

        EntrySearchFields titleOnly = EntrySearchFields.Title;
        string passwordXPath = "//Entry[String[Key='Password' and Value='Synthetic protected password']]";
        Assert.True(new EntryXPathMatcher(passwordXPath, EntrySearchFields.Password).Matches(entry,
            group.Name, group.Notes, new Dictionary<Guid, PwGroup> { [vault.Root.Id] = vault.Root, [group.Id] = group }));
        Assert.False(await Matches("//Entry[String[Key='Password' and Value='Synthetic protected password']]", titleOnly));
        Assert.False(await Matches("//Entry[String[Key='SyntheticProtected' and Value='Synthetic protected custom value']]/..", titleOnly));
        Assert.False(await Matches("//Entry[count(History/Entry) = 1]", titleOnly));
        Assert.False(await Matches("//Entry/Binary/Key[.='synthetic-private.txt']/../..", titleOnly));
        Assert.False(await Matches("//Entry[OverrideURL='https://example.invalid/synthetic']", titleOnly));
        Assert.False(await Matches("//Group[contains(Notes, 'Synthetic private group note')]/Entry", titleOnly));
        Assert.False(await Matches("//Entry[BackgroundColor='#CCFFCC']", titleOnly));
        Assert.False(await Matches("//Entry/Times[CreationTime]", titleOnly));
        Assert.False(await Matches("//Group[DefaultAutoTypeSequence='{USERNAME}']/Entry", titleOnly));
        Assert.False(await Matches("//Entry/CustomData/Item[Value='Synthetic entry metadata value']/..", titleOnly));

        Assert.True(await Matches("//Entry[String[Key='Password' and Value='Synthetic protected password']]", EntrySearchFields.Password));
        Assert.True(await Matches("//Entry/String[Key='SyntheticProtected' and not(Value)]/..", EntrySearchFields.CustomNames));
        Assert.False(await Matches("//Entry/String[Value='Synthetic protected custom value']/..", EntrySearchFields.CustomValues));
        Assert.True(await Matches("//Entry/String[Value='Synthetic protected custom value']/..", EntrySearchFields.ProtectedCustomValues));
        Assert.True(await Matches("//Entry/String[Value='Synthetic public custom value']/..", EntrySearchFields.CustomValues));
        Assert.True(await Matches("//Entry[count(History/Entry) = 1]", EntrySearchFields.History));
        Assert.True(await Matches("//Entry/Binary/Key[.='synthetic-private.txt']/../..", EntrySearchFields.AttachmentNames));
        string attachmentBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("synthetic attachment body"));
        Assert.True(await Matches($"//Entry/Binary/Value[.='{attachmentBase64}']/../..", EntrySearchFields.AttachmentContents));
        Assert.True(await Matches("//Group[contains(Notes, 'Synthetic private group note')]/Entry", EntrySearchFields.GroupNotes));
        Assert.True(await Matches("//Entry[BackgroundColor='#CCFFCC']", EntrySearchFields.Colors));
        Assert.True(await Matches("//Entry/Times[CreationTime]", EntrySearchFields.Dates));
        Assert.True(await Matches("//Entry[OverrideURL='https://example.invalid/synthetic']", EntrySearchFields.OverrideUrl));
        Assert.True(await Matches("//Group[DefaultAutoTypeSequence='{USERNAME}']/Entry", EntrySearchFields.GroupSettings));
        Assert.True(await Matches("//Entry/CustomData/Item[Value='Synthetic entry metadata value']/..", EntrySearchFields.EntryCustomData));
        Assert.False(vault.Storage.IsReadOnly);
        entry.ClearSecrets();
    }

    [Fact]
    public async Task InvalidXPathIsInputValidationAndDoesNotMakeTheVaultReadOnly()
    {
        using var vault = await TestVault.Create();
        await vault.Storage.SaveEntryAsync(new PwEntry { GroupId = vault.Root.Id, Title = "Alpha" }, vault.Crypto);
        var options = new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath);
        var query = new EntryPageQuery(SearchText: "//Entry[String[", AdvancedSearch: options);
        await Assert.ThrowsAsync<ArgumentException>(() => vault.Storage.LoadEntryGridPageAsync(vault.Crypto, query));
        Assert.Throws<ArgumentException>(() => EntrySearchValidation.Validate("//Entry[String[", options));
        Assert.False(vault.Storage.IsReadOnly);

        var valid = query with { SearchText = "//Entry[String[Key = 'Title']/Value = 'Alpha']" };
        Assert.Single((await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, valid)).Entries);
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
    public async Task SearchOnlyPasswordOverrideUrlAndCustomDataAreRemovedFromNonGridResults()
    {
        using var vault = await TestVault.Create();
        var entry = new PwEntry
        {
            GroupId = vault.Root.Id,
            Title = "Synthetic search projection",
            Password = "Synthetic search password",
            OverrideUrl = "https://synthetic.example.invalid/override"
        };
        entry.CustomData.Add("SyntheticSearchKey", "Synthetic custom data value");
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        var returnedEntries = new List<PwEntry>();

        async Task<PwEntry> Search(string text, EntrySearchFields fields)
        {
            var result = Assert.Single((await vault.Storage.LoadEntryPageAsync(vault.Crypto, new EntryPageQuery(
                SearchText: text, AdvancedSearch: new(fields)))).Entries);
            returnedEntries.Add(result);
            return result;
        }

        try
        {
            PwEntry titleResult = await Search("Synthetic search projection", EntrySearchFields.Title);
            Assert.Empty(titleResult.Password);
            Assert.True(titleResult.HasPassword);

            PwEntry passwordResult = await Search("Synthetic search password", EntrySearchFields.Password);
            Assert.Empty(passwordResult.Password);
            Assert.True(passwordResult.HasPassword);

            PwEntry overrideResult = await Search("synthetic.example.invalid", EntrySearchFields.OverrideUrl);
            Assert.Empty(overrideResult.OverrideUrl);

            PwEntry customDataResult = await Search("Synthetic custom data value", EntrySearchFields.EntryCustomData);
            Assert.Empty(customDataResult.CustomData);
        }
        finally
        {
            entry.ClearSecrets();
            foreach (var result in returnedEntries) result.ClearSecrets();
        }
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
