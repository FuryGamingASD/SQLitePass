using System.Text;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class GenericCsvImportTests
{
    [Fact]
    public async Task OnePasswordProProfileImportsCheckedInFileFixtureWithExplicitMappingAndFingerprint()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-1pw-fixture-{Guid.NewGuid():N}.tsv");
        try
        {
            await using Stream resource = typeof(GenericCsvImportTests).Assembly
                .GetManifestResourceStream("SQLitePass.Tests.Fixtures.onepassword-pro-synthetic.tsv")
                ?? throw new InvalidOperationException("The 1PW synthetic fixture resource is missing.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            GenericCsvOptions options = ImportExportService.ApplyGenericCsvProfile(
                new GenericCsvOptions(GenericCsvEncoding.Utf8, ',', null, true, true), GenericCsvProfile.OnePasswordProTsv);
            GenericCsvPreview preview = await ImportExportService.PreviewGenericCsvAsync(path, options);
            Assert.Equal(1, preview.RecordCount);
            Assert.Equal(["1", "2", "3", "4", "5", "6"], preview.Columns);

            GenericCsvColumn[] columns =
            [
                new(GenericCsvField.Title), new(GenericCsvField.UserName), new(GenericCsvField.Password),
                new(GenericCsvField.Url), new(GenericCsvField.Notes), new(GenericCsvField.Custom, "SourceExtra")
            ];
            Guid target = Guid.NewGuid();
            List<PwEntry> entries = await ImportExportService.ImportGenericCsvAsync(path, options, columns, target,
                expectedFingerprint: preview.Fingerprint);
            try
            {
                PwEntry entry = Assert.Single(entries);
                Assert.Equal("SQLitePass 1PW fixture", entry.Title);
                Assert.Equal("synthetic-password-1pw", entry.Password);
                Assert.Equal(target, entry.GroupId);
                PwCustomField custom = Assert.Single(entry.CustomFields);
                Assert.Equal("SourceExtra", custom.Key);
                Assert.Equal("synthetic-extra", custom.Value);
                Assert.True(custom.IsProtected);
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }

            await File.AppendAllTextAsync(path, "\n");
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportGenericCsvAsync(path, options, columns,
                target, expectedFingerprint: preview.Fingerprint));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void OnePasswordProProfileFixesOnlyDocumentedLowLevelSettings()
    {
        var detected = new GenericCsvOptions(GenericCsvEncoding.Windows1252, ',', null, true, true, '/');

        GenericCsvOptions profile = ImportExportService.ApplyGenericCsvProfile(detected, GenericCsvProfile.OnePasswordProTsv);

        Assert.Equal(GenericCsvEncoding.Windows1252, profile.Encoding);
        Assert.Equal('\t', profile.Separator);
        Assert.Equal('"', profile.Qualifier);
        Assert.False(profile.BackslashEscapes);
        Assert.False(profile.HasHeader);
        Assert.Equal('/', profile.GroupSeparator);
    }

    [Fact]
    public async Task OnePasswordProProfileImportsQuotedHeaderlessRowsWithExplicitMapping()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-1pw-{Guid.NewGuid():N}.csv");
        try
        {
            await File.WriteAllTextAsync(path, "\"Portal\"\t\"synthetic-user\"\t\"synthetic-pass\"\t\"https://portal.example\"\t\"synthetic note\"\n");
            GenericCsvOptions options = ImportExportService.ApplyGenericCsvProfile(
                new GenericCsvOptions(GenericCsvEncoding.Utf8, ',', null, true, true), GenericCsvProfile.OnePasswordProTsv);
            Guid target = Guid.NewGuid();
            GenericCsvColumn[] columns =
            [
                new(GenericCsvField.Title), new(GenericCsvField.UserName), new(GenericCsvField.Password),
                new(GenericCsvField.Url), new(GenericCsvField.Notes)
            ];

            GenericCsvPreview preview = await ImportExportService.PreviewGenericCsvAsync(path, options);
            List<PwEntry> entries = await ImportExportService.ImportGenericCsvAsync(path, options, columns, target, expectedFingerprint: preview.Fingerprint);
            try
            {
                PwEntry entry = Assert.Single(entries);
                Assert.Equal("Portal", entry.Title);
                Assert.Equal("synthetic-user", entry.UserName);
                Assert.Equal("synthetic-pass", entry.Password);
                Assert.Equal("https://portal.example", entry.Url);
                Assert.Equal("synthetic note", entry.Notes);
                Assert.Equal(target, entry.GroupId);
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task MapsCustomSyntaxEncodingGroupsAndProtectedFields()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-generic-{Guid.NewGuid():N}.csv");
        try
        {
            Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
            await File.WriteAllBytesAsync(path, encoding.GetBytes("folder;label;login;secret;recovery;notes\r\n'Work.Office';'Café; account';alice;'pa\\'ss';123;'line\\nnext'\r\n"));
            var options = new GenericCsvOptions(GenericCsvEncoding.Windows1252, ';', '\'', true, true, '.');
            GenericCsvPreview preview = await ImportExportService.PreviewGenericCsvAsync(path, options);
            Assert.Equal(1, preview.RecordCount);
            Assert.Equal("label", preview.Columns[1]);
            Assert.Equal("Café; account", preview.Sample[1]);
            Guid target = Guid.NewGuid();
            GenericCsvColumn[] columns = [new(GenericCsvField.Group), new(GenericCsvField.Title), new(GenericCsvField.UserName),
                new(GenericCsvField.Password), new(GenericCsvField.Custom, "Recovery"), new(GenericCsvField.Notes)];
            List<PwEntry> entries = await ImportExportService.ImportGenericCsvAsync(path, options, columns, target, expectedFingerprint: preview.Fingerprint);
            try
            {
                PwEntry entry = Assert.Single(entries);
                Assert.Equal(target, entry.GroupId);
                Assert.Equal("Café; account", entry.Title);
                Assert.Equal("pa'ss", entry.Password);
                Assert.Equal("line\nnext", entry.Notes);
                Assert.Equal(new[] { "Work", "Office" }, entry.SourceGroupSegments);
                Assert.True(Assert.Single(entry.CustomFields).IsProtected);
                Assert.Equal("123", entry.CustomFields[0].Value);
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task SupportsUtf16TabsWithoutHeaderAndRejectsChangedSource()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-generic-{Guid.NewGuid():N}.csv");
        try
        {
            await File.WriteAllTextAsync(path, "Title Ω\tsecret\r\n", Encoding.Unicode);
            var options = new GenericCsvOptions(GenericCsvEncoding.Utf16LittleEndian, '\t', null, false, false);
            GenericCsvPreview preview = await ImportExportService.PreviewGenericCsvAsync(path, options);
            Assert.Equal(new[] { "1", "2" }, preview.Columns);
            GenericCsvColumn[] columns = [new(GenericCsvField.Title), new(GenericCsvField.Password)];
            List<PwEntry> entries = await ImportExportService.ImportGenericCsvAsync(path, options, columns, Guid.NewGuid(), expectedFingerprint: preview.Fingerprint);
            Assert.Equal("Title Ω", Assert.Single(entries).Title);
            foreach (PwEntry entry in entries) entry.ClearSecrets();
            await File.WriteAllTextAsync(path, "changed\tsecret\r\n", Encoding.Unicode);
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportGenericCsvAsync(path, options, columns,
                Guid.NewGuid(), expectedFingerprint: preview.Fingerprint));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task RejectsAmbiguousMappingsMalformedRowsAndInvalidEncoding()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-generic-{Guid.NewGuid():N}.csv");
        try
        {
            var options = new GenericCsvOptions();
            await File.WriteAllTextAsync(path, "a,b\n1,2\n3\n", new UTF8Encoding(false));
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportGenericCsvAsync(path, options,
                [new(GenericCsvField.Title), new(GenericCsvField.Password)], Guid.NewGuid()));
            await File.WriteAllTextAsync(path, "a,b\n1,2\n", new UTF8Encoding(false));
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportGenericCsvAsync(path, options,
                [new(GenericCsvField.Title), new(GenericCsvField.Title)], Guid.NewGuid()));
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportGenericCsvAsync(path, options,
                [new(GenericCsvField.Title), new(GenericCsvField.Custom, "Password")], Guid.NewGuid()));
            await File.WriteAllBytesAsync(path, [0xC3, 0x28]);
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.PreviewGenericCsvAsync(path, options));
            await File.WriteAllTextAsync(path, "a,b\n\"unclosed,2", new UTF8Encoding(false));
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.PreviewGenericCsvAsync(path, options));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void SupportsQuotedNewlinesEscapesAndCustomSeparators()
    {
        var options = ImportExportService.CreateGenericCsvOptions(0, "|", "\"", true, false, "\\t");
        Assert.Equal('\t', options.GroupSeparator);
        var rows = ImportExportService.ParseGenericCsv("\"a|b\"|\"line\nnext\"|escaped\\|pipe|\"a\"\"b\"", options);
        Assert.Equal(new[] { "a|b", "line\nnext", "escaped|pipe", "a\"b" }, Assert.Single(rows));
        Assert.Throws<InvalidDataException>(() => ImportExportService.CreateGenericCsvOptions(0, "::", "\"", false, true, "/"));
    }

    [Fact]
    public async Task SuggestsBomEncodingAndIgnoresSeparatorsInsideQuotes()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-generic-{Guid.NewGuid():N}.csv");
        try
        {
            await File.WriteAllTextAsync(path, "\"Title, label\";Password;Username\n\"Synthetic, one\";secret;alice\n", Encoding.BigEndianUnicode);
            GenericCsvOptions suggestion = await ImportExportService.SuggestGenericCsvOptionsAsync(path);
            Assert.Equal(GenericCsvEncoding.Utf16BigEndian, suggestion.Encoding);
            Assert.Equal(';', suggestion.Separator);
            Assert.True(suggestion.HasHeader);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ImportExportService.SuggestGenericCsvOptionsAsync(path, cancellation.Token));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
