using DgNet.Keepass;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task XPathSearchUsesSiblingEntriesAndGroupsInTheAuthenticatedVaultSnapshot()
    {
        using var vault = await TestVault.Create();
        var first = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic first", KeePassSortOrder = 0 };
        var second = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic second", KeePassSortOrder = 1 };
        var third = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic third", KeePassSortOrder = 2 };
        var alpha = new PwGroup { Name = "Alpha", ParentId = vault.Root.Id };
        var beta = new PwGroup { Name = "Beta", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupsBatchAsync([alpha, beta], vault.Crypto);
        var alphaEntry = new PwEntry { GroupId = alpha.Id, Title = "Synthetic alpha" };
        var betaEntry = new PwEntry { GroupId = beta.Id, Title = "Synthetic beta trigger" };
        try
        {
            await vault.Storage.SaveEntriesBatchAsync([first, second, third, alphaEntry, betaEntry], vault.Crypto);

            async Task<Guid[]> Search(string expression, EntrySearchFields fields = EntrySearchFields.Title) =>
                (await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, new EntryPageQuery(SearchText: expression,
                    AdvancedSearch: new(fields, EntrySearchMode.XPath))))
                    .Entries.Select(entry => entry.Id).Order().ToArray();

            Assert.Equal(new[] { second.Id }, await Search("//Entry[position() = 2]"));
            Assert.Equal(new[] { second.Id }, await Search("//Entry[count(preceding-sibling::Entry) = 1]"));
            Assert.Equal(new[] { third.Id }, await Search("//Entry[preceding-sibling::Entry[String[Key='Title']/Value='Synthetic first'] and String[Key='Title']/Value='Synthetic third']"));
            Assert.Equal(new[] { alphaEntry.Id }, await Search(
                "//Entry[ancestor::Group[Name='Alpha'] and count(../../Group[Name='Beta']/Entry) = 1]",
                EntrySearchFields.Title | EntrySearchFields.GroupNames));
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally
        {
            first.ClearSecrets(); second.ClearSecrets(); third.ClearSecrets();
            alphaEntry.ClearSecrets(); betaEntry.ClearSecrets();
        }
    }

    [Fact]
    public async Task Format2OptionalEntryOrderRoundTripsAndLegacyPayloadsRemainReadable()
    {
        using var vault = await TestVault.Create();
        var legacy = new PwEntry { GroupId = vault.Root.Id, Title = "Legacy order fallback" };
        string legacyPayload = EntrySerialization.Serialize(legacy);
        Assert.DoesNotContain("KeePassSortOrder", legacyPayload, StringComparison.Ordinal);
        PwEntry legacyRead = EntrySerialization.Deserialize("{\"Title\":\"Synthetic old Format 2 payload\"}");
        Assert.Null(legacyRead.KeePassSortOrder);
        var fallbackEntries = new[]
        {
            new PwEntry { GroupId = vault.Root.Id, Title = "Legacy third", CreatedAt = new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc) },
            new PwEntry { GroupId = vault.Root.Id, Title = "Legacy first", CreatedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) },
            new PwEntry { GroupId = vault.Root.Id, Title = "Legacy second", CreatedAt = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc) }
        };
        var legacyMatcher = new EntrySearchMatcher("//Entry[count(preceding-sibling::Entry) = 1]",
            new EntrySearchOptions(EntrySearchFields.Title, EntrySearchMode.XPath));
        Assert.Equal(fallbackEntries[2].Id,
            Assert.Single(legacyMatcher.MatchXPathDocument(fallbackEntries, [vault.Root])));

        var entries = new[]
        {
            new PwEntry { GroupId = vault.Root.Id, Title = "Source third", KeePassSortOrder = 2 },
            new PwEntry { GroupId = vault.Root.Id, Title = "Source first", KeePassSortOrder = 0 },
            new PwEntry { GroupId = vault.Root.Id, Title = "Source second", KeePassSortOrder = 1 }
        };
        var target = new PwGroup { Name = "Move target", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(target, vault.Crypto);
        var targetEntry = new PwEntry { GroupId = target.Id, Title = "Existing target" };
        var batchGroup = new PwGroup { Name = "Batch append", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(batchGroup, vault.Crypto);
        var batchEntries = Enumerable.Range(1, 3).Select(index => new PwEntry
            { GroupId = batchGroup.Id, Title = $"Batch item {index}" }).ToArray();
        var appended = new PwEntry { GroupId = vault.Root.Id, Title = "Source appended" };
        try
        {
            await vault.Storage.SaveEntryAsync(targetEntry, vault.Crypto);
            await vault.Storage.SaveEntriesBatchAsync(batchEntries, vault.Crypto);
            Assert.Equal(new int?[] { 0, 1, 2 }, batchEntries.Select(entry => entry.KeePassSortOrder));
            await vault.Storage.SaveEntriesBatchAsync(entries, vault.Crypto);
            await vault.Storage.SaveEntryAsync(appended, vault.Crypto);
            var page = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
                new EntryPageQuery(GroupId: vault.Root.Id, PageSize: 10));
            VaultMetadata metadata = (await vault.Storage.LoadVaultMetadataAsync())!;
            using var reopenMaster = new MasterKey("test-only-password");
            using var reopenCrypto = CryptoEngine.FromMasterKey(reopenMaster, Convert.FromBase64String(metadata.SaltBase64),
                metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
            await vault.Storage.CloseAsync();
            using var reopened = new SqliteStorageProvider(vault.Storage.FilePath, false);
            await reopened.AuthenticateAsync(reopenCrypto);
            foreach (PwEntry entry in entries)
            {
                PwEntry stored = await reopened.LoadEntryAsync(entry.Id, reopenCrypto);
                try { Assert.Equal(entry.KeePassSortOrder, stored.KeePassSortOrder); }
                finally { stored.ClearSecrets(); }
            }
            PwEntry appendedStored = await reopened.LoadEntryAsync(appended.Id, reopenCrypto);
            try { Assert.Equal(3, appendedStored.KeePassSortOrder); }
            finally { appendedStored.ClearSecrets(); }
            long movedRevision = await reopened.MoveEntryAsync(entries[0].Id, entries[0].Revision, target.Id, reopenCrypto);
            PwEntry movedStored = await reopened.LoadEntryAsync(entries[0].Id, reopenCrypto);
            try
            {
                Assert.Equal(movedRevision, movedStored.Revision);
                Assert.Equal(1, movedStored.KeePassSortOrder);
            }
            finally { movedStored.ClearSecrets(); }
            await reopened.MoveEntriesBatchAsync(batchEntries.ToDictionary(entry => entry.Id, entry => entry.Revision),
                target.Id, reopenCrypto);
            var movedBatchOrders = new List<int?>();
            foreach (PwEntry entry in batchEntries)
            {
                PwEntry stored = await reopened.LoadEntryAsync(entry.Id, reopenCrypto);
                try { movedBatchOrders.Add(stored.KeePassSortOrder); }
                finally { stored.ClearSecrets(); }
            }
            Assert.Equal(new int?[] { 2, 3, 4 }, movedBatchOrders.Order().ToArray());
            var positionPage = await reopened.LoadEntryGridPageAsync(reopenCrypto, new EntryPageQuery(SearchText:
                "//Group[Name='Move target']/Entry[position() = 2]",
                AdvancedSearch: new(EntrySearchFields.Title | EntrySearchFields.GroupNames, EntrySearchMode.XPath)));
            Assert.Equal(new[] { entries[0].Id }, positionPage.Entries.Select(entry => entry.Id));
            Assert.All(positionPage.Entries, entry => entry.ClearSecrets());
            Assert.Equal(4, page.Entries.Count);
            Assert.All(page.Entries, entry => entry.ClearSecrets());
            Assert.False(reopened.IsReadOnly);
        }
        finally
        {
            legacy.ClearSecrets(); legacyRead.ClearSecrets();
            foreach (PwEntry entry in fallbackEntries) entry.ClearSecrets();
            appended.ClearSecrets(); targetEntry.ClearSecrets();
            foreach (PwEntry entry in batchEntries) entry.ClearSecrets();
            foreach (PwEntry entry in entries) entry.ClearSecrets();
        }
    }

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
        async Task<Guid[]> Search(string expression, EntrySearchFields fields, Guid? group = null) =>
            (await vault.Storage.LoadEntryGridPageAsync(vault.Crypto, new EntryPageQuery(SearchText: expression,
                GroupId: group, AdvancedSearch: new(fields, EntrySearchMode.XPath,
                    group.HasValue ? EntrySearchScope.CurrentGroup : EntrySearchScope.AllActive))))
                .Entries.Select(entry => entry.Id).Order().ToArray();
        try
        {
            Assert.Equal(new[] { direct.Id, nested.Id }.Order(),
                await Search("//Group[Name='Parent' and Notes='ancestor note']/descendant::Entry",
                    EntrySearchFields.GroupNames | EntrySearchFields.GroupNotes));
            Assert.Equal(direct.Id, Assert.Single(await Search("//Group[Name='Parent']/Entry", EntrySearchFields.GroupNames)));
            Assert.Equal(nested.Id, Assert.Single(await Search("//Group[Name='Parent']/Group[Name='Child']/Entry", EntrySearchFields.GroupNames)));
            Assert.Equal(nested.Id, Assert.Single(await Search("//Group[Name='Parent']/descendant::Entry", EntrySearchFields.GroupNames, child.Id)));
            Assert.Empty(await Search("//Group[Name='Parent']", EntrySearchFields.GroupNames));
            Assert.Equal(nested.Id, Assert.Single(await Search("//Entry/String[Key='Title' and Value='Nested']/Value", EntrySearchFields.Title)));
            Assert.Empty(await Search("//Entry/..", EntrySearchFields.Title));
            Assert.Empty(await Search("//Group[Name='Missing']/descendant::Entry", EntrySearchFields.GroupNames));
            Assert.Equal(new[] { direct.Id, nested.Id }.Order(), await Search(
                "//Group[Tags='fleet' and CustomData/Item[Key='category' and Value='synthetic']]/descendant::Entry",
                EntrySearchFields.GroupNames | EntrySearchFields.Tags | EntrySearchFields.GroupCustomData));
            string uuid = Convert.ToBase64String(GuidRfc4122.ToBytes(parent.KeePassUuid!.Value));
            Assert.Equal(new[] { direct.Id, nested.Id }.Order(), await Search($"//Group[UUID='{uuid}']/descendant::Entry", EntrySearchFields.Uuids));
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
            var matcher = new EntryXPathMatcher("true()", EntrySearchFields.CustomValues);
            Assert.Throws<ArgumentException>(() => matcher.Matches(entry, "Group", ""));
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void XPathRejectsOptionalSubtreesBeyondTheirDocumentBounds()
    {
        var fields = new PwEntry { Title = "Synthetic" };
        for (int i = 0; i < 257; i++) fields.CustomFields.Add(new PwCustomField { Key = "field" + i, Value = "value" });
        Assert.Throws<ArgumentException>(() => new EntryXPathMatcher("//Entry", EntrySearchFields.CustomValues)
            .Matches(fields, "Group", string.Empty));

        fields.CustomFields.Clear();
        for (int i = 0; i < 257; i++) fields.History.Add(new PwEntryHistory { EntryId = fields.Id, Title = "Synthetic history" });
        Assert.Throws<ArgumentException>(() => new EntryXPathMatcher("//Entry", EntrySearchFields.History)
            .Matches(fields, "Group", string.Empty));

        fields.History.Clear();
        fields.Attachments.Add(new PwAttachment { EntryId = fields.Id, FileName = "synthetic.bin", Data = new byte[4 * 1024 * 1024 + 1] });
        Assert.Throws<ArgumentException>(() => new EntryXPathMatcher("//Entry", EntrySearchFields.AttachmentContents)
            .Matches(fields, "Group", string.Empty));
        fields.ClearSecrets();
    }

    [Fact]
    public void XPathProjectsKeePassCustomIconAndSourceUuid()
    {
        var entry = new PwEntry { KeePassUuid = Guid.NewGuid(), CustomIconUuid = Guid.NewGuid() };
        string icon = Convert.ToBase64String(GuidRfc4122.ToBytes(entry.CustomIconUuid));
        string uuid = Convert.ToBase64String(GuidRfc4122.ToBytes(entry.KeePassUuid.Value));
        var matcher = new EntryXPathMatcher($"//Entry[CustomIconUUID = '{icon}' and UUID = '{uuid}']",
            EntrySearchFields.Icons | EntrySearchFields.Uuids);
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
            var options = new EntrySearchOptions(EntrySearchFields.Title | EntrySearchFields.Notes |
                EntrySearchFields.Uuids | EntrySearchFields.Colors | EntrySearchFields.Icons |
                EntrySearchFields.OverrideUrl, EntrySearchMode.XPath);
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

    [Fact]
    public async Task KeePassSearchHelpExamplesUseSelectedBoundedFields()
    {
        using var vault = await TestVault.Create();
        var group = new PwGroup { Name = "Synthetic credentials", ParentId = vault.Root.Id, Notes = "Private group notes" };
        await vault.Storage.SaveGroupAsync(group, vault.Crypto);
        var entry = new PwEntry
        {
            GroupId = group.Id,
            Title = "Synthetic account",
            IconIndex = 3,
            ExpiryDate = new DateTime(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc),
            BackgroundColor = "#CCFFCC",
            Tags = "Home;Private"
        };
        entry.CustomFields.Add(new PwCustomField { Key = "Telephone", Value = "12345-67890" });
        entry.Attachments.Add(new PwAttachment { EntryId = entry.Id, FileName = "synthetic.pdf", Data = [1, 2, 3] });
        entry.History.Add(new PwEntryHistory { EntryId = entry.Id, Title = "Synthetic previous" });
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        async Task AssertMatch(string expression, EntrySearchFields fields)
        {
            var page = await vault.Storage.LoadEntryGridPageAsync(vault.Crypto,
                new EntryPageQuery(SearchText: expression, AdvancedSearch: new(fields, EntrySearchMode.XPath)));
            Assert.Equal(entry.Id, Assert.Single(page.Entries).Id);
        }

        await AssertMatch("//Entry[(IconID = '3') and not(CustomIconUUID)]", EntrySearchFields.Icons);
        await AssertMatch("//Entry/Times[(Expires = 'True') and starts-with(ExpiryTime, '2025-')]/..", EntrySearchFields.Dates);
        await AssertMatch("//Entry/Times[(Expires = 'True') and (kp:string-compare(ExpiryTime, '2025-01-02T03:04') >= 0) and (kp:string-compare(ExpiryTime, '2025-12-31T23:59') <= 0)]/..",
            EntrySearchFields.Dates);
        await AssertMatch("//Entry/String[(Key = 'Telephone') and contains(Value, '12345')]/..",
            EntrySearchFields.CustomNames | EntrySearchFields.CustomValues);
        await AssertMatch("//Entry/Binary/Key[(string-length(.) >= 4) and (substring(., string-length(.) - 3) = '.pdf')]/../..",
            EntrySearchFields.AttachmentNames);
        await AssertMatch("//Entry[BackgroundColor = '#CCFFCC']", EntrySearchFields.Colors);
        await AssertMatch("//Entry[contains(concat(';', Tags, ';'), ';Home;') and contains(concat(';', Tags, ';'), ';Private;')]",
            EntrySearchFields.Tags);
        await AssertMatch("//Entry[count(History/Entry) >= 1]", EntrySearchFields.History);
        await AssertMatch("//Group[contains(Notes, 'Private')]/Entry", EntrySearchFields.GroupNotes);
        entry.ClearSecrets();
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
