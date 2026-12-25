using System.Text;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public class ImportAndSettingsTests
{
    [Theory]
    [InlineData("keepass-synthetic.csv", VaultImportFormat.KeePassCsv, "Portal", "Synthetic Accounts\\Mail", "synthetic note")]
    [InlineData("browser-synthetic.csv", VaultImportFormat.BrowserCsv, "Synthetic Portal", "", "synthetic browser note")]
    public async Task CheckedInCsvFixturesImportThroughBoundedFilePipeline(
        string fixture, VaultImportFormat format, string title, string groupPath, string notes)
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-csv-fixture-{Guid.NewGuid():N}.csv");
        try
        {
            await using Stream resource = typeof(ImportAndSettingsTests).Assembly
                .GetManifestResourceStream($"SQLitePass.Tests.Fixtures.{fixture}")
                ?? throw new InvalidOperationException($"The CSV fixture resource is missing: {fixture}.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            List<PwEntry> entries = await ImportExportService.ImportFromFileAsync(path, format, Guid.NewGuid());
            try
            {
                PwEntry entry = Assert.Single(entries);
                Assert.Equal(title, entry.Title);
                Assert.Equal("synthetic-user", entry.UserName);
                Assert.Equal("synthetic-pass", entry.Password);
                Assert.Equal("https://portal.example", entry.Url);
                Assert.Equal(notes, entry.Notes);
                Assert.Equal(groupPath, entry.SourceGroupPath ?? string.Empty);
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task BitwardenImportsCheckedInFileFixtureWithNestedFoldersAndProtectedUnknownData()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-bitwarden-fixture-{Guid.NewGuid():N}.json");
        try
        {
            await using Stream resource = typeof(ImportAndSettingsTests).Assembly
                .GetManifestResourceStream("SQLitePass.Tests.Fixtures.bitwarden-synthetic-export.json")
                ?? throw new InvalidOperationException("The Bitwarden synthetic fixture resource is missing.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            Guid target = Guid.NewGuid();
            using VaultFileImportPlan plan = await ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.BitwardenJson, target);
            List<PwEntry> entries = plan.TakeEntries();
            try
            {
                Assert.Equal(2, entries.Count);
                PwEntry login = Assert.Single(entries, entry => entry.Title == "Synthetic Bitwarden Login");
                Assert.Equal(1, login.SourceItemType);
                Assert.Equal("synthetic-bitwarden-user", login.UserName);
                Assert.Equal("synthetic-password-bitwarden", login.Password);
                Assert.Equal("https://example.invalid/bitwarden", login.Url);
                Assert.Contains("synthetic Bitwarden note", login.Notes);
                Assert.Contains("TOTP: synthetic-totp-seed", login.Notes);
                Assert.Equal("Synthetic Accounts/Nested", login.SourceGroupPath);
                Assert.Equal("https://example.invalid/bitwarden/secondary",
                    login.CustomFields.Single(field => field.Key == "BitwardenUri:1").Value);
                Assert.All(login.CustomFields, field => Assert.True(field.IsProtected));

                PwEntry card = Assert.Single(entries, entry => entry.Title == "Synthetic Bitwarden Card");
                Assert.Equal("synthetic-card-number", card.CustomFields.Single(field => field.Key == "BitwardenCard.number").Value);
                Assert.Contains("futureProperty", card.CustomFields.Single(field => field.Key == "BitwardenOriginalJson").Value);
                Assert.All(card.CustomFields, field => Assert.True(field.IsProtected));
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Theory]
    [InlineData("enpass-synthetic-export.json", VaultImportFormat.EnpassJson, "Synthetic Enpass Login", "Synthetic Accounts", "https://example.invalid/enpass")]
    [InlineData("mozilla-bookmarks-synthetic.json", VaultImportFormat.MozillaBookmarksJson, "Synthetic Bookmark", "Synthetic Menu", "https://example.invalid/bookmark")]
    [InlineData("firefox-password-exporter-synthetic.csv", VaultImportFormat.FirefoxPasswordExporterCsv, "example.invalid", "", "https://example.invalid/login")]
    public async Task DocumentedImportFixturesUseTheBoundedFilePipeline(string fixture, VaultImportFormat format, string title, string group, string url)
    {
        string extension = Path.GetExtension(fixture);
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-documented-import-{Guid.NewGuid():N}{extension}");
        try
        {
            await using Stream resource = typeof(ImportAndSettingsTests).Assembly
                .GetManifestResourceStream($"SQLitePass.Tests.Fixtures.{fixture}")
                ?? throw new InvalidOperationException($"The documented import fixture resource is missing: {fixture}.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            List<PwEntry> entries = await ImportExportService.ImportFromFileAsync(path, format, Guid.NewGuid());
            try
            {
                PwEntry entry = Assert.Single(entries);
                Assert.Equal(title, entry.Title);
                Assert.Equal(group, entry.SourceGroupPath ?? string.Empty);
                Assert.Equal(url, entry.Url);
                if (format == VaultImportFormat.EnpassJson)
                {
                    Assert.Equal("synthetic-enpass-user", entry.UserName);
                    Assert.Equal("synthetic-enpass-password", entry.Password);
                    Assert.Contains("synthetic Enpass note", entry.Notes);
                    Assert.Equal("synthetic-enpass-totp", entry.Notes.Split('\n').Single(line => line.StartsWith("TOTP:", StringComparison.Ordinal)).Replace("TOTP: ", ""));
                    Assert.Contains(entry.CustomFields, field => field.Key == "EnpassOriginalJson" && field.IsProtected);
                }
                if (format == VaultImportFormat.MozillaBookmarksJson)
                {
                    Assert.Equal("synthetic bookmark note", entry.Notes);
                    Assert.Equal("synthetic,fixture", entry.Tags);
                }
                if (format == VaultImportFormat.FirefoxPasswordExporterCsv)
                {
                    Assert.Equal("synthetic-firefox-user", entry.UserName);
                    Assert.Equal("synthetic-firefox-password", entry.Password);
                    Assert.Contains("formSubmitURL: https://example.invalid/login", entry.Notes);
                }
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void DocumentedImportsRejectAmbiguousOrEncryptedSources()
    {
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromEnpassJson("{\"folders\":[],\"items\":[{\"folders\":[\"missing\"]}]}", Guid.NewGuid()));
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromMozillaBookmarksJson("{\"children\":\"not-an-array\"}", Guid.NewGuid()));
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromFirefoxPasswordExporterCsv("# Generated by Password Exporter; Encrypted: true\n\"hostname\",\"username\",\"password\",\"formSubmitURL\",\"httpRealm\",\"usernameField\",\"passwordField\"\n", Guid.NewGuid()));
    }

    [Theory]
    [InlineData("{\"items\":{}}")]
    [InlineData("{\"items\":[null]}")]
    [InlineData("{\"items\":[{\"type\":\"login\"}]}")]
    public void InvalidBitwardenItemShapesAreRejected(string json) => Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromBitwardenJson(json, Guid.NewGuid()));

    [Fact]
    public void BitwardenUnsupportedTypesAndExtraPropertiesRemainAvailableForReview()
    {
        const string json = """
        {"folders":[{"id":"root","name":"Accounts"},{"id":"child","name":"Cards","parentFolderId":"root"}],"items":[{"type":3,"name":"Synthetic card","folderId":"child","card":{"number":"synthetic-card-number"},"future":{"value":"retained"}},
        {"type":1,"name":"Synthetic login","login":{"username":"test","password":"test","uris":[{"uri":"https://one.invalid"},{"uri":"https://two.invalid"}]}}]}
        """;
        var entries = ImportExportService.ImportFromBitwardenJson(json, Guid.NewGuid());
        Assert.Equal(3, entries[0].SourceItemType); Assert.Equal(1, entries[1].SourceItemType);
        Assert.Equal("Accounts/Cards", entries[0].SourceGroupPath);
        Assert.Equal("synthetic-card-number", entries[0].CustomFields.Single(field => field.Key == "BitwardenCard.number").Value);
        Assert.Contains("future", entries[0].CustomFields.Single(field => field.Key == "BitwardenOriginalJson").Value);
        Assert.Equal("https://two.invalid", entries[1].CustomFields.Single(field => field.Key == "BitwardenUri:1").Value);
        Assert.All(entries.SelectMany(entry => entry.CustomFields), field => Assert.True(field.IsProtected));
    }

    [Theory]
    [InlineData("{\"folders\":[{\"id\":\"a\",\"name\":\"A\",\"parentFolderId\":\"b\"},{\"id\":\"b\",\"name\":\"B\",\"parentFolderId\":\"a\"}],\"items\":[{\"name\":\"Synthetic\",\"folderId\":\"a\"}]}")]
    [InlineData("{\"folders\":[{\"id\":\"a\",\"name\":\"A\",\"parentFolderId\":\"missing\"}],\"items\":[{\"name\":\"Synthetic\",\"folderId\":\"a\"}]}")]
    public void BitwardenFolderCyclesAndMissingParentsAreRejected(string json) =>
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromBitwardenJson(json, Guid.NewGuid()));
    [Theory]
    [InlineData("a,b\n\"unclosed,value")]
    [InlineData("a,b\nvalue\"quote,other")]
    [InlineData("a,b\n\"closed\"junk,other")]
    public void MalformedCsvIsRejected(string input) => Assert.Throws<InvalidDataException>(() => ImportExportService.ParseCsvRecords(input));
    [Fact]
    public void UnknownColumnsAreNotGuessed() => Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromBrowserCsv("first,second,third\na,b,c", Guid.NewGuid()));
    [Fact]
    public void ImportsOfficialKeePass1CsvFormat()
    {
        const string input = "\"Account\",\"Login Name\",\"Password\",\"Web Site\",\"Comments\"\r\n\"Mail\",\"fixture\",\"synthetic secret\",\"https://example.invalid\",\"fixture note\"\r\n";
        var entry = Assert.Single(ImportExportService.ImportFromKeePassCsv(input, Guid.NewGuid()));
        Assert.Equal("Mail", entry.Title);
        Assert.Equal("fixture", entry.UserName);
        Assert.Equal("synthetic secret", entry.Password);
        Assert.Equal("https://example.invalid", entry.Url);
        Assert.Equal("fixture note", entry.Notes);
        Assert.Equal("", entry.SourceGroupPath);
    }

    [Fact]
    public void KeePassCsvDecodesBackslashEscapedQuotesAndBackslashes()
    {
        const string input = """
            "Account","Login Name","Password","Web Site","Comments"
            "Mail","fixture","Pass\,word\\path\"quoted","https://example.invalid","first line
            second line"
            """;

        var entry = Assert.Single(ImportExportService.ImportFromKeePassCsv(input, Guid.NewGuid()));
        Assert.Equal("Pass,word\\path\"quoted", entry.Password);
        Assert.Equal("first line\r\nsecond line", entry.Notes);
    }

    [Fact]
    public void KeePassGroupedCsvDecodesEscapedGroupPathSeparators()
    {
        const string input = """
            "Group","Account","Login Name","Password","Web Site","Comments"
            "Group A\\Group B","Mail","fixture","synthetic secret","https://example.invalid","fixture note"
            """;

        var entry = Assert.Single(ImportExportService.ImportFromKeePassCsv(input, Guid.NewGuid()));
        Assert.Equal("Group A\\Group B", entry.SourceGroupPath);
    }

    [Fact]
    public void KeePassCsvMapsReorderedSemicolonColumnsAndPreservesExtraFields()
    {
        const string input = "Password;Folder;Name;Login Name;Website;Comments;TOTP\nsecret;Accounts/Email;Mail;fixture;https://example.invalid;notes;synthetic-seed\n";
        var entry = Assert.Single(ImportExportService.ImportFromKeePassCsv(input, Guid.NewGuid()));
        Assert.Equal("Mail", entry.Title);
        Assert.Equal("fixture", entry.UserName);
        Assert.Equal("secret", entry.Password);
        Assert.Equal("Accounts/Email", entry.SourceGroupPath);
        var extra = Assert.Single(entry.CustomFields);
        Assert.Equal("TOTP", extra.Key);
        Assert.Equal("synthetic-seed", extra.Value);
        Assert.True(extra.IsProtected);
    }

    [Fact]
    public void SQLitePassCsvRoundTripsBackslashesAndQuotesWithoutChangingThem()
    {
        var entry = new SQLitePass.Core.Models.PwEntry
        {
            Title = "Fixture",
            UserName = "fixture-user",
            Password = "first\\\\second\\\"quoted\"",
            Url = "https://example.invalid",
            Notes = "line one\\\\line two"
        };
        var groupId = Guid.NewGuid();
        entry.GroupId = groupId;
        string csv = ImportExportService.ExportToKeePassCsv([entry], new Dictionary<Guid, string> { [groupId] = "General" });

        var imported = Assert.Single(ImportExportService.ImportFromKeePassCsv(csv, Guid.NewGuid()));
        Assert.Equal(entry.Password, imported.Password);
        Assert.Equal(entry.Notes, imported.Notes);
    }

    [Fact]
    public void AmbiguousKeePassCsvAliasesAreRejected() =>
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassCsv(
            "Group,Title,Account,Username,Password,URL,Notes\ng,t,a,u,p,url,n", Guid.NewGuid()));

    [Fact]
    public void CsvParserDetectsTabSeparatedRecords()
    {
        var records = ImportExportService.ParseCsvRecords("a\tb\nc\td");
        Assert.Equal(2, records.Count);
        Assert.Equal(new[] { "a", "b" }, records[0]);
        Assert.Equal(new[] { "c", "d" }, records[1]);
    }
    [Theory]
    [InlineData("url,username,password,pwd\nhttps://example.invalid,user,one,two")]
    [InlineData("url,username,login,password\nhttps://example.invalid,one,two,secret")]
    public void DuplicateBrowserFieldAliasesAreRejected(string input) =>
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromBrowserCsv(input, Guid.NewGuid()));
    [Fact]
    public void PasswordQualityUsesKeePassEstimatedEntropyBits()
    {
        Assert.Equal(5u, PasswordGenerator.EstimateQualityBits("t"));
        Assert.Equal(11u, PasswordGenerator.EstimateQualityBits("t4"));
        Assert.Equal(92u, PasswordGenerator.EstimateQualityBits("t3XKczXFIOrqHRr_"));
        Assert.Equal(60u, PasswordGenerator.EstimateQualityBits("89673460696657893304"));
        Assert.Equal(9u, PasswordGenerator.EstimateQualityBits("acegikmoqsuwy"));
        Assert.Equal(8u, PasswordGenerator.EstimateQualityBits("Abracadabra"));
        Assert.Equal(19u, PasswordGenerator.EstimateQualityBits("ab®a©@daBra"));
        Assert.Equal(41u, PasswordGenerator.EstimateQualityBits(".Abracadabram!67"));
        Assert.Equal(7u, PasswordGenerator.EstimateQualityBits(new string('a', 40)));
        Assert.Equal(51u, PasswordGenerator.EstimateQualityBits("111oo1o11oo1o1ooo1oo111oo11o1oooo1o11111"));
        Assert.Equal(135u, PasswordGenerator.EstimateQualityBits("hyevwfzfgyrlyafozwatdhujxlyltfdr"));
        Assert.Equal(0u, PasswordGenerator.EstimateQualityBits(string.Empty));
        Assert.True(PasswordGenerator.EstimateQualityBits(new string('a', 257)) > 0);
        Assert.True(PasswordGenerator.EstimateQualityBits(new string('a', PasswordGenerator.MaximumQualityEstimateLength)) > 0);
        Assert.Equal(0d, PasswordGenerator.CalculateEntropy(new string('a', 28)));
        Assert.InRange(PasswordGenerator.CalculateEntropy("Password123!"), 0, 20);
        Assert.Equal(20d, PasswordGenerator.CalculateEntropy("À9!PaSSwORd£6$"));
        Assert.InRange(PasswordGenerator.CalculateEntropy("Ab1!Ab1!Ab1!Ab1!"), 0, 30);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PasswordGenerator.EstimateQualityBits(new string('a', PasswordGenerator.MaximumQualityEstimateLength + 1)));
    }
    [Fact]
    public void GeneratorCustomCharacterSetIsIncludedAndDeduplicated()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 32,
            IncludeUpperCase = false,
            IncludeLowerCase = false,
            IncludeDigits = false,
            IncludeSpecial = false,
            CustomCharacters = "aaéé"
        });
        Assert.Equal(32, generated.Length);
        Assert.All(generated, character => Assert.Contains(character, "aé"));
    }

    [Fact]
    public void GeneratorCustomCharacterSetKeepsSupplementaryUnicodeScalarsIntact()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 32,
            IncludeUpperCase = false,
            IncludeLowerCase = false,
            IncludeDigits = false,
            IncludeSpecial = false,
            CustomCharacters = "🔑"
        });
        Assert.Equal(string.Concat(Enumerable.Repeat("🔑", 32)), generated);
        Assert.True(PasswordGenerator.IsValidCustomCharacterSet(generated));
    }

    [Fact]
    public void GeneratorUniformSamplerCountsCompositionsWithOverlappingClasses()
    {
        Assert.Equal(new System.Numerics.BigInteger(1), PasswordGenerator.CountValidStrings(["ab", "bc"], 1));
        Assert.Equal(new System.Numerics.BigInteger(7), PasswordGenerator.CountValidStrings(["ab", "bc"], 2));
        Assert.Equal(new System.Numerics.BigInteger(25), PasswordGenerator.CountValidStrings(["ab", "bc"], 3));
        Assert.Equal(System.Numerics.BigInteger.Zero, PasswordGenerator.CountValidStrings(["a", "b", "c"], 2));
        Assert.Equal(System.Numerics.BigInteger.Zero, PasswordGenerator.CountValidStrings(["ab", "cd"], 1));
        Assert.Equal(new System.Numerics.BigInteger(4), PasswordGenerator.CountValidStrings(["ab", "cd"], 1, requireEachSet: false));
        Assert.Equal(new System.Numerics.BigInteger(6), PasswordGenerator.CountValidStrings(["ab", "bc"], 2, uniqueCharacters: true));
        Assert.Equal(System.Numerics.BigInteger.Zero, PasswordGenerator.CountValidStrings(["ab", "cd"], 1, uniqueCharacters: true));
        Assert.Equal(new System.Numerics.BigInteger(2), PasswordGenerator.CountValidStrings(["😀😁"], 2, uniqueCharacters: true));
    }

    [Fact]
    public void GeneratorUniqueCountsMatchBruteForceForOverlappingClasses()
    {
        string[] characterSets = ["ab", "bc", "cd"];
        string pool = string.Concat(characterSets).Distinct().Aggregate(string.Empty, (current, character) => current + character);

        for (int length = 0; length <= pool.Length; length++)
        {
            int expected = CountValidUniqueStrings(pool, length, characterSets);
            Assert.Equal(new System.Numerics.BigInteger(expected),
                PasswordGenerator.CountValidStrings(characterSets, length, uniqueCharacters: true));
        }

        static int CountValidUniqueStrings(string characters, int length, IReadOnlyList<string> sets)
        {
            int count = 0;
            var selected = new StringBuilder();
            var used = new HashSet<char>();

            void Visit()
            {
                if (selected.Length == length)
                {
                    if (sets.All(set => selected.ToString().Any(set.Contains))) count++;
                    return;
                }

                foreach (char character in characters)
                {
                    if (!used.Add(character)) continue;
                    selected.Append(character);
                    Visit();
                    selected.Length--;
                    used.Remove(character);
                }
            }

            Visit();
            return count;
        }
    }

    [Fact]
    public void GeneratorAlwaysSatisfiesEverySelectedClassWithCustomUnicode()
    {
        var options = new PasswordGeneratorOptions
        {
            Length = 8,
            IncludeUpperCase = true,
            IncludeLowerCase = false,
            IncludeDigits = true,
            IncludeSpecial = false,
            IncludeBrackets = false,
            ExcludeLookAlike = false,
            CustomCharacters = "🔑"
        };
        for (int attempt = 0; attempt < 50; attempt++)
        {
            string generated = PasswordGenerator.Generate(options);
            Assert.Equal(8, generated.EnumerateRunes().Count());
            Assert.Contains(generated, PasswordGenerator.UpperCaseChars.Contains);
            Assert.Contains(generated, PasswordGenerator.DigitChars.Contains);
            Assert.Contains("🔑", generated, StringComparison.Ordinal);
            Assert.True(PasswordGenerator.IsValidCustomCharacterSet(generated));
        }
    }

    [Fact]
    public void GeneratorHandlesMaximumSupportedLengthWithAllClassesSelected()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions { Length = 1024, IncludeBrackets = true });
        Assert.Equal(1024, generated.EnumerateRunes().Count());
        Assert.Contains(generated, PasswordGenerator.UpperCaseChars.Contains);
        Assert.Contains(generated, PasswordGenerator.LowerCaseChars.Contains);
        Assert.Contains(generated, PasswordGenerator.DigitChars.Contains);
        Assert.Contains(generated, PasswordGenerator.SpecialChars.Contains);
        Assert.Contains(generated, PasswordGenerator.BracketChars.Contains);
    }

    [Fact]
    public void GeneratorExactlySamplesUiMaximumLengthWithAllClassesAndCustomUnicode()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 64,
            IncludeBrackets = true,
            CustomCharacters = "🔑"
        });
        Assert.Equal(64, generated.EnumerateRunes().Count());
        Assert.Contains(generated, PasswordGenerator.UpperCaseChars.Contains);
        Assert.Contains(generated, PasswordGenerator.LowerCaseChars.Contains);
        Assert.Contains(generated, PasswordGenerator.DigitChars.Contains);
        Assert.Contains(generated, PasswordGenerator.SpecialChars.Contains);
        Assert.Contains(generated, PasswordGenerator.BracketChars.Contains);
        Assert.Contains("🔑", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void GeneratorAllowsOverlappingClassesToSatisfyShortLength()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 5,
            IncludeBrackets = true,
            CustomCharacters = PasswordGenerator.UpperCaseChars + PasswordGenerator.LowerCaseChars +
                PasswordGenerator.DigitChars + PasswordGenerator.SpecialChars + PasswordGenerator.BracketChars
        });
        Assert.Equal(5, generated.EnumerateRunes().Count());
        Assert.Contains(generated, PasswordGenerator.UpperCaseChars.Contains);
        Assert.Contains(generated, PasswordGenerator.LowerCaseChars.Contains);
        Assert.Contains(generated, PasswordGenerator.DigitChars.Contains);
        Assert.Contains(generated, PasswordGenerator.SpecialChars.Contains);
        Assert.Contains(generated, PasswordGenerator.BracketChars.Contains);
    }

    [Fact]
    public void GeneratorProfilesAreNormalizedAndPersistedWithSettings()
    {
        using var fixture = new SettingsFixture();
        var settings = fixture.Store.Load();
        settings.PasswordGeneratorProfiles =
        [
            new PasswordGeneratorProfile
            {
                Name = " Work ",
                UseForNewEntries = true,
                Options = new PasswordGeneratorOptions
                {
                    Length = 28, IncludeSpecial = false, RequireEachClass = false, CustomCharacters = "@é", ExcludedCharacters = "0@",
                    UsePattern = true, Pattern = "d{4}", RandomlyPermutePattern = true
                }
            },
            new PasswordGeneratorProfile { Name = "work", Options = new PasswordGeneratorOptions { Length = 12 } },
            new PasswordGeneratorProfile { Name = "ba\td", Options = new PasswordGeneratorOptions() },
            new PasswordGeneratorProfile { Name = "too-many", Options = new PasswordGeneratorOptions { CustomCharacters = new string('x', 257) } },
            new PasswordGeneratorProfile { Name = "too-short", Options = new PasswordGeneratorOptions { Length = 5 } },
            new PasswordGeneratorProfile { Name = "too-long", Options = new PasswordGeneratorOptions { Length = 65 } }
        ];
        fixture.Store.Save(settings);

        var saved = Assert.Single(fixture.Store.Load().PasswordGeneratorProfiles);
        Assert.Equal("Work", saved.Name);
        Assert.True(saved.UseForNewEntries);
        Assert.Equal(28, saved.Options.Length);
        Assert.False(saved.Options.RequireEachClass);
        Assert.Equal("@é", saved.Options.CustomCharacters);
        Assert.Equal("0@", saved.Options.ExcludedCharacters);
        Assert.True(saved.Options.UsePattern);
        Assert.Equal("d{4}", saved.Options.Pattern);
        Assert.True(saved.Options.RandomlyPermutePattern);

        saved.Options.Length = 64;
        Assert.Equal(28, fixture.Store.Load().PasswordGeneratorProfiles.Single().Options.Length);
    }

    [Fact]
    public void SettingsKeepOneAutomaticPasswordProfileAndGenerateFromIt()
    {
        using var fixture = new SettingsFixture();
        var settings = fixture.Store.Load();
        settings.PasswordGeneratorProfiles =
        [
            new PasswordGeneratorProfile
            {
                Name = "First",
                UseForNewEntries = true,
                Options = new PasswordGeneratorOptions { UsePattern = true, Pattern = "d{4}" }
            },
            new PasswordGeneratorProfile
            {
                Name = "Second",
                UseForNewEntries = true,
                Options = new PasswordGeneratorOptions { UsePattern = true, Pattern = "H{8}" }
            }
        ];
        fixture.Store.Save(settings);

        var profiles = fixture.Store.Load().PasswordGeneratorProfiles;
        Assert.False(profiles[0].UseForNewEntries);
        Assert.True(profiles[1].UseForNewEntries);
        Assert.Null(PasswordGenerator.GenerateForNewEntry([new PasswordGeneratorProfile { Name = "Manual" }]));
        string generated = Assert.IsType<string>(PasswordGenerator.GenerateForNewEntry(profiles));
        Assert.Equal(8, generated.Length);
        Assert.All(generated, character => Assert.Contains(character, "0123456789ABCDEF"));
    }

    [Fact]
    public void SearchProfilesAreNormalizedPersistedAndInvalidProfilesAreDropped()
    {
        using var fixture = new SettingsFixture();
        var settings = fixture.Store.Load();
        settings.SearchProfiles =
        [
            new SearchProfile
            {
                Name = " Work ", SearchText = "server -test", Tag = " prod ", Expiry = EntryExpiryFilter.Expired,
                SortBy = EntrySortField.UpdatedAt, Descending = true,
                AdvancedSearch = new(EntrySearchFields.Title | EntrySearchFields.Notes, MatchCase: true)
            },
            new SearchProfile { Name = "work", SearchText = "duplicate" },
            new SearchProfile { Name = "bad\tname", SearchText = "ignored" },
            new SearchProfile { Name = "regex", SearchText = "[", AdvancedSearch = new(EntrySearchFields.Title, EntrySearchMode.RegularExpression) },
            new SearchProfile { Name = "too long", SearchText = new string('x', 4097) }
        ];
        fixture.Store.Save(settings);

        var saved = Assert.Single(fixture.Store.Load().SearchProfiles);
        Assert.Equal("Work", saved.Name);
        Assert.Equal("server -test", saved.SearchText);
        Assert.Equal("prod", saved.Tag);
        Assert.Equal(EntryExpiryFilter.Expired, saved.Expiry);
        Assert.Equal(EntrySortField.UpdatedAt, saved.SortBy);
        Assert.True(saved.Descending);
        Assert.Equal(EntrySearchFields.Title | EntrySearchFields.Notes, saved.AdvancedSearch!.Fields);
        Assert.True(saved.AdvancedSearch.MatchCase);
    }

    [Fact]
    public void GeneratorExcludesCharactersFromTheCombinedClassPool()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 48,
            RequireEachClass = false,
            ExcludedCharacters = "0123456789IlO|"
        });

        Assert.Equal(48, generated.Length);
        Assert.DoesNotContain(generated, character => "0123456789IlO|".Contains(character));
        Assert.All(generated, character => Assert.Contains(character,
            PasswordGenerator.UpperCaseChars + PasswordGenerator.LowerCaseChars + PasswordGenerator.DigitChars + PasswordGenerator.SpecialChars));
    }

    [Fact]
    public void GeneratorRejectsAnExcludedCharacterThatEmptiesARequiredClass()
    {
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            ExcludedCharacters = PasswordGenerator.DigitChars
        }));
    }

    [Fact]
    public void PatternGeneratorAppliesExplicitExclusionsAndRejectsExcludedLiterals()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            UsePattern = true,
            Pattern = "d{64}",
            ExcludedCharacters = "01"
        });

        Assert.Equal(64, generated.Length);
        Assert.All(generated, character => Assert.Contains(character, "23456789"));
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            UsePattern = true,
            Pattern = @"\x",
            ExcludedCharacters = "x"
        }));
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            UsePattern = true,
            Pattern = "[d]",
            ExcludedCharacters = PasswordGenerator.DigitChars
        }));
    }

    [Fact]
    public void GeneratorRejectsInvalidOrOversizedExcludedCharacterSets()
    {
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            ExcludedCharacters = "\u0001"
        }));
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            ExcludedCharacters = new string('x', 257)
        }));
    }

    [Fact]
    public void GeneratorProducesUniqueCharactersWhileSatisfyingOverlappingClasses()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 4,
            IncludeUpperCase = true,
            IncludeLowerCase = true,
            IncludeDigits = false,
            IncludeSpecial = false,
            IncludeBrackets = false,
            CustomCharacters = PasswordGenerator.UpperCaseChars + PasswordGenerator.LowerCaseChars,
            EachCharacterAtMostOnce = true,
            ExcludeLookAlike = false
        });

        Assert.Equal(4, generated.Distinct().Count());
        Assert.Contains(generated, PasswordGenerator.UpperCaseChars.Contains);
        Assert.Contains(generated, PasswordGenerator.LowerCaseChars.Contains);
    }

    [Fact]
    public void GeneratorRejectsImpossibleUniqueLengthsAndPatternRepeats()
    {
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 11,
            IncludeUpperCase = false,
            IncludeLowerCase = false,
            IncludeDigits = true,
            IncludeSpecial = false,
            IncludeBrackets = false,
            EachCharacterAtMostOnce = true,
            ExcludeLookAlike = false
        }));
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            UsePattern = true,
            Pattern = "d{11}",
            EachCharacterAtMostOnce = true
        }));
        Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            UsePattern = true,
            Pattern = "\\x\\x",
            EachCharacterAtMostOnce = true
        }));
        Assert.True(PasswordGeneratorProfile.TryNormalize(new PasswordGeneratorProfile
        {
            Name = "Unique pattern profile",
            Options = new PasswordGeneratorOptions { UsePattern = true, Pattern = "d{4}", EachCharacterAtMostOnce = true }
        }, out _));
    }

    [Fact]
    public void GeneratorPatternUniqueModeAvoidsRepeatedPlaceholderCharacters()
    {
        string generated = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            UsePattern = true,
            Pattern = "d{10}",
            RandomlyPermutePattern = true,
            ExcludeLookAlike = false,
            EachCharacterAtMostOnce = true
        });

        Assert.Equal(10, generated.Distinct().Count());
        Assert.All(generated, character => Assert.Contains(character, PasswordGenerator.DigitChars));
    }

    [Fact]
    public void GeneratorDerivesACharacterPoolFromKeePassPasswordSubsets()
    {
        const string previousPassword = "Aa9! -_[]é🙂";
        Assert.True(PasswordGenerator.TryDeriveOptionsFromPreviousPassword(previousPassword, out PasswordGeneratorOptions options));

        Assert.Equal(11, options.Length);
        Assert.True(options.IncludeUpperCase);
        Assert.True(options.IncludeLowerCase);
        Assert.True(options.IncludeDigits);
        Assert.False(options.IncludeSpecial);
        Assert.True(options.IncludeKeePassSpecial);
        Assert.True(options.IncludeBrackets);
        Assert.True(options.IncludeMinus);
        Assert.True(options.IncludeUnderline);
        Assert.True(options.IncludeSpace);
        Assert.True(options.IncludeLatin1Supplement);
        Assert.False(options.RequireEachClass);
        Assert.Equal("🙂", options.CustomCharacters);
        HashSet<Rune> derived = (PasswordGenerator.UpperCaseChars + PasswordGenerator.LowerCaseChars +
            PasswordGenerator.DigitChars + PasswordGenerator.KeePassSpecialChars + PasswordGenerator.BracketChars +
            "-_ " + PasswordGenerator.Latin1SupplementChars + options.CustomCharacters).EnumerateRunes().ToHashSet();
        Assert.Contains(new Rune('A'), derived);
        Assert.Contains(new Rune('Z'), derived);
        Assert.Contains(new Rune('a'), derived);
        Assert.Contains(new Rune('z'), derived);
        Assert.Contains(new Rune('0'), derived);
        Assert.Contains(new Rune('9'), derived);
        Assert.Contains(new Rune('!'), derived);
        Assert.Contains(new Rune('\\'), derived);
        Assert.Contains(new Rune('-'), derived);
        Assert.Contains(new Rune('_'), derived);
        Assert.Contains(new Rune('['), derived);
        Assert.Contains(new Rune(']'), derived);
        Assert.Contains(new Rune('\u00A1'), derived);
        Assert.Contains(new Rune('é'), derived);
        Assert.Contains(new Rune(0x1F642), derived);
        Assert.Contains(new Rune('*'), derived);
        Assert.DoesNotContain(new Rune('\u00A0'), derived);
        Assert.DoesNotContain(new Rune('\u00AD'), derived);

        string generated = PasswordGenerator.Generate(options);
        Assert.Equal(11, generated.EnumerateRunes().Count());
        Assert.All(generated.EnumerateRunes(), character => Assert.Contains(character, derived));
    }

    [Fact]
    public void GeneratorSupportsKeePassSpecialAndAdditionalCharacterRanges()
    {
        Assert.Equal("!@#$%^&*_-+=~|:;,.?", PasswordGenerator.SpecialChars);
        Assert.Equal("!\"#$%&'*+,./:;=?@\\^`|~", PasswordGenerator.KeePassSpecialChars);
        Assert.Equal(94, PasswordGenerator.Latin1SupplementChars.EnumerateRunes().Count());
        Assert.DoesNotContain('\u00A0', PasswordGenerator.Latin1SupplementChars);
        Assert.DoesNotContain('\u00AD', PasswordGenerator.Latin1SupplementChars);

        Assert.Equal("-", PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 1,
            IncludeUpperCase = false, IncludeLowerCase = false, IncludeDigits = false,
            IncludeSpecial = false, IncludeMinus = true
        }));
        Assert.Equal("_", PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 1,
            IncludeUpperCase = false, IncludeLowerCase = false, IncludeDigits = false,
            IncludeSpecial = false, IncludeUnderline = true
        }));
        Assert.Equal(" ", PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 1,
            IncludeUpperCase = false, IncludeLowerCase = false, IncludeDigits = false,
            IncludeSpecial = false, IncludeSpace = true
        }));
        string latin1 = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            IncludeUpperCase = false, IncludeLowerCase = false, IncludeDigits = false,
            IncludeSpecial = false, IncludeLatin1Supplement = true
        });
        Assert.All(latin1, character => Assert.Contains(character, PasswordGenerator.Latin1SupplementChars));

        string special = PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 128,
            IncludeUpperCase = false,
            IncludeLowerCase = false,
            IncludeDigits = false,
            IncludeSpecial = false,
            IncludeKeePassSpecial = true,
            RequireEachClass = false,
            ExcludeLookAlike = false
        });
        Assert.All(special, character => Assert.Contains(character, PasswordGenerator.KeePassSpecialChars));
    }

    [Fact]
    public void GeneratorDerivesAndGeneratesShortPreviousPasswords()
    {
        Assert.False(PasswordGenerator.TryDeriveOptionsFromPreviousPassword(string.Empty, out _));
        Assert.True(PasswordGenerator.TryDeriveOptionsFromPreviousPassword("A", out PasswordGeneratorOptions options));
        string generated = PasswordGenerator.Generate(options);
        Assert.Single(generated);
        Assert.Contains(generated[0], PasswordGenerator.UpperCaseChars);
    }

    [Fact]
    public void OlderGeneratorProfilesKeepLegacyClassRequirementsWhenLoaded()
    {
        using var fixture = new SettingsFixture();
        Directory.CreateDirectory(fixture.Folder);
        File.WriteAllText(Path.Combine(fixture.Folder, "appsettings.json"),
            "{\"Revision\":0,\"PasswordGeneratorProfiles\":[{\"Name\":\"Legacy\",\"Options\":{\"Length\":20,\"IncludeUpperCase\":true}}]}");

        var profile = Assert.Single(fixture.Store.Load().PasswordGeneratorProfiles);
        Assert.True(profile.Options.IncludeSpecial);
        Assert.False(profile.Options.IncludeKeePassSpecial);
        Assert.True(profile.Options.RequireEachClass);
        Assert.False(profile.Options.UsePattern);
        Assert.False(profile.Options.IncludeMinus);
        Assert.False(profile.Options.IncludeUnderline);
        Assert.False(profile.Options.IncludeSpace);
        Assert.False(profile.Options.IncludeLatin1Supplement);
        Assert.Empty(profile.Options.Pattern);
        Assert.False(profile.UseForNewEntries);
        Assert.Empty(profile.Options.ExcludedCharacters);
    }
    [Fact]
    public void EmptyCharacterSelectionIsRejected() => Assert.Throws<ArgumentException>(() => PasswordGenerator.Generate(new PasswordGeneratorOptions
    { IncludeUpperCase = false, IncludeLowerCase = false, IncludeDigits = false, IncludeSpecial = false }));
    [Fact]
    public void SettingsAreValidatedAndPreviousVersionCanBeRecovered()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SQLitePass-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AppSettingsStore(folder);
            store.Save(new AppSettings { ClipboardClearSeconds = 9999, AutoLockMinutes = -1, RecentVaults = null! });
            var settings = store.Load(); Assert.Equal(300, settings.ClipboardClearSeconds); Assert.Equal(5, settings.AutoLockMinutes); Assert.Empty(settings.RecentVaults);
            settings.ClipboardClearSeconds = 20; store.Save(settings);
            File.WriteAllText(Path.Combine(folder, "appsettings.json"), "{broken");
            Assert.Equal(300, store.Load().ClipboardClearSeconds);
        }
        finally
        {
            string resolved = Path.GetFullPath(folder);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(resolved).StartsWith("SQLitePass-settings-")) throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }

    private sealed class SettingsFixture : IDisposable
    {
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "SQLitePass-settings-" + Guid.NewGuid().ToString("N"));
        public AppSettingsStore Store => new(Folder);
        public void Dispose()
        {
            string resolved = Path.GetFullPath(Folder);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-settings-")) throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }

    [Fact]
    public void ConcurrentPreferenceEditsMergeIndependentChanges()
    {
        using var fixture = new SettingsFixture();
        var firstStore = fixture.Store; var secondStore = fixture.Store;
        var first = firstStore.Load(); var second = secondStore.Load();
        first.DarkMode = false; firstStore.Save(first);
        second.ClipboardClearSeconds = 30; secondStore.Save(second);
        var saved = fixture.Store.Load();
        Assert.False(saved.DarkMode); Assert.Equal(30, saved.ClipboardClearSeconds);
        Assert.False(second.DarkMode); Assert.Equal(2, saved.Revision);
        second.AutoLockMinutes = 10; secondStore.Save(second);
        Assert.False(fixture.Store.Load().DarkMode);
    }

    [Fact]
    public void ConflictingPreferenceEditsAreRejectedWithoutOverwriting()
    {
        using var fixture = new SettingsFixture(); var store = fixture.Store;
        var first = store.Load(); var second = fixture.Store.Load();
        first.ClipboardClearSeconds = 20; store.Save(first);
        second.ClipboardClearSeconds = 30;
        Assert.Throws<SettingsConflictException>(() => fixture.Store.Save(second));
        Assert.Equal(20, store.Load().ClipboardClearSeconds); Assert.Equal(0, second.Revision);
    }

    [Fact]
    public async Task ConcurrentSettingsUpdatesDoNotLoseIncrements()
    {
        using var fixture = new SettingsFixture();
        fixture.Store.Update(s => s.ClipboardClearSeconds = 3);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var store = fixture.Store;
            for (int i = 0; i < 8; i++) store.Update(s => s.ClipboardClearSeconds++);
        })));
        var saved = fixture.Store.Load();
        Assert.Equal(35, saved.ClipboardClearSeconds); Assert.Equal(33, saved.Revision);
    }

    [Fact]
    public async Task SettingsUpdateWaitsForLeaseHeldBeyondPreviousTimeout()
    {
        using var fixture = new SettingsFixture();
        Directory.CreateDirectory(fixture.Folder);
        using var heldLease = new FileStream(Path.Combine(fixture.Folder, "appsettings.json.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var updateStarted = new ManualResetEventSlim();
        AppSettings? saved = null; Exception? failure = null;
        var writer = new Thread(() =>
        {
            updateStarted.Set();
            try { saved = fixture.Store.Update(settings => settings.ClipboardClearSeconds = 21); }
            catch (Exception exception) { failure = exception; }
        }) { IsBackground = true };
        writer.Start();
        Assert.True(updateStarted.Wait(TimeSpan.FromSeconds(10)));

        await Task.Delay(TimeSpan.FromSeconds(5.5));
        Assert.False(writer.Join(0));
        heldLease.Dispose();

        Assert.True(writer.Join(TimeSpan.FromSeconds(5)));
        Assert.Null(failure);
        Assert.NotNull(saved);
        Assert.Equal(21, saved.ClipboardClearSeconds);
    }

    [Fact]
    public void SavingAfterRecoveryPreservesReadableBackup()
    {
        using var fixture = new SettingsFixture(); var store = fixture.Store;
        store.Update(s => s.ClipboardClearSeconds = 20);
        store.Update(s => s.ClipboardClearSeconds = 30);
        string path = Path.Combine(fixture.Folder, "appsettings.json");
        File.WriteAllText(path, "{broken");
        var recovered = store.Load(); Assert.Equal(20, recovered.ClipboardClearSeconds);
        recovered.DarkMode = false; store.Save(recovered);
        File.WriteAllText(path, "{broken-again");
        Assert.Equal(20, store.Load().ClipboardClearSeconds);
        File.Delete(path);
        Assert.Equal(20, store.Load().ClipboardClearSeconds);
    }

    [Fact]
    public void FolderExpansionDoesNotOverwriteOtherPreferencesOrOtherVaults()
    {
        using var fixture = new SettingsFixture(); var dialog = fixture.Store.Load();
        string first = $"{Guid.NewGuid():N}/{Guid.NewGuid():N}", second = $"{Guid.NewGuid():N}/{Guid.NewGuid():N}";
        fixture.Store.Update(s => s.GroupExpansion[first] = false);
        fixture.Store.Update(s => s.GroupExpansion[second] = true);
        dialog.DarkMode = false; fixture.Store.Save(dialog);
        var saved = fixture.Store.Load();
        Assert.False(saved.GroupExpansion[first]); Assert.True(saved.GroupExpansion[second]); Assert.False(saved.DarkMode);
    }

    [Fact]
    public void EntryColumnWidthsArePersistedOnlyForBoundedVaultKeys()
    {
        using var fixture = new SettingsFixture();
        string vaultId = Guid.NewGuid().ToString("N");
        fixture.Store.Update(settings =>
        {
            settings.EntryColumnWidths[vaultId] = [0.2, 0.18, 0.12, 0.2, 0.2, 0.1];
            settings.EntryColumnWidths["not-a-vault"] = [1, 2, 3, 4, 5, 6];
            settings.EntryColumnWidths[Guid.NewGuid().ToString("N")] = [1, 2];
        });

        var saved = fixture.Store.Load();
        var widths = Assert.Single(saved.EntryColumnWidths);
        Assert.Equal(vaultId, widths.Key);
        Assert.Equal(new[] { 0.2, 0.18, 0.12, 0.2, 0.2, 0.1 }, widths.Value);
    }
}
