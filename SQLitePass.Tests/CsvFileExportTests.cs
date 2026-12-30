using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed partial class AttachmentFileTests
{
    private sealed class ExportProgress(Action<int> callback) : IProgress<int>
    {
        public void Report(int value) => callback(value);
    }

    [Fact]
    public async Task StreamingCsvMatchesTheKeePassFormatWithQuotesUnicodeAndMultilineFields()
    {
        string path = Path.Combine(_folder, "export.csv"); Guid group = Guid.NewGuid();
        var entries = new[] { new PwEntry { GroupId = group, Title = "quoted \"title\"", UserName = "synthetic", Password = "sëcret", Notes = "first\r\nsecond" } };
        var groups = new Dictionary<Guid, string> { [group] = "Root/Subfolder" };
        await ImportExportService.ExportToKeePassCsvFileAsync(path, entries, groups);
        if (OperatingSystem.IsLinux()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        string csv = await File.ReadAllTextAsync(path);
        Assert.Equal(ImportExportService.ExportToKeePassCsv(entries, groups), csv);
        var imported = Assert.Single(ImportExportService.ImportFromKeePassCsv(csv, group));
        Assert.Equal(entries[0].Password, imported.Password); Assert.Equal(entries[0].Notes, imported.Notes);
        Assert.Empty(Directory.GetFiles(_folder, ".SQLitePass-export-*.tmp"));
    }

    [Fact]
    public void KeePassCsvExportUsesOfficialHeaderNamesAndPreservesFieldMapping()
    {
        Guid group = Guid.NewGuid();
        var entry = new PwEntry
        {
            GroupId = group,
            Title = "Synthetic \"portal\"",
            UserName = "synthetic-user",
            Password = "synthetic\\path",
            Url = "https://example.invalid/login",
            Notes = "synthetic note"
        };
        try
        {
            string csv = ImportExportService.ExportToKeePassCsv([entry],
                new Dictionary<Guid, string> { [group] = "Synthetic" });
            var records = ImportExportService.ParseCsvRecords(csv, keepassBackslashEscapes: true);
            Assert.Equal(["Group", "Account", "Login Name", "Password", "Web Site", "Comments"], records[0]);
            Assert.Contains("\"Synthetic \\\"portal\\\"\"", csv, StringComparison.Ordinal);
            Assert.Contains("\"synthetic\\\\path\"", csv, StringComparison.Ordinal);

            var imported = Assert.Single(ImportExportService.ImportFromKeePassCsv(csv, group));
            try
            {
                Assert.Equal(entry.Title, imported.Title);
                Assert.Equal(entry.UserName, imported.UserName);
                Assert.Equal(entry.Password, imported.Password);
                Assert.Equal(entry.Url, imported.Url);
                Assert.Equal(entry.Notes, imported.Notes);
                Assert.Equal("Synthetic", imported.SourceGroupPath);
            }
            finally { imported.ClearSecrets(); }
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void CsvExportCanOmitOptionalColumnsWithoutChangingRequiredKeePassFields()
    {
        Guid group = Guid.NewGuid();
        var entry = new PwEntry { GroupId = group, Title = "title", UserName = "user", Password = "password", Url = "https://example.invalid", Notes = "notes" };
        try
        {
            string csv = ImportExportService.ExportToKeePassCsv([entry], new Dictionary<Guid, string> { [group] = "Group" },
                new KeePassCsvExportOptions(IncludeGroupPath: false, IncludeUrl: false, IncludeNotes: false));

            string newline = Environment.NewLine;
            Assert.Equal($"\"Account\",\"Login Name\",\"Password\"{newline}\"title\",\"user\",\"password\"{newline}", csv);
            var imported = Assert.Single(ImportExportService.ImportFromKeePassCsv(csv, group));
            try
            {
                Assert.Equal("title", imported.Title);
                Assert.Equal("user", imported.UserName);
                Assert.Equal("password", imported.Password);
                Assert.Empty(imported.Url);
                Assert.Empty(imported.Notes);
            }
            finally { imported.ClearSecrets(); }
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void CsvExportRoundTripsCustomFieldsOnlyWhenTheSQLitePassExtensionIsEnabled()
    {
        Guid group = Guid.NewGuid();
        var entry = new PwEntry { GroupId = group, Title = "title", UserName = "user", Password = "password" };
        entry.CustomFields.Add(new PwCustomField { EntryId = entry.Id, Key = "RecoveryCode", Value = "synthetic-code", IsProtected = true });
        entry.CustomFields.Add(new PwCustomField { EntryId = entry.Id, Key = "Label", Value = "secondary", IsProtected = false });
        try
        {
            string csv = ImportExportService.ExportToKeePassCsv([entry], new Dictionary<Guid, string>(),
                new KeePassCsvExportOptions(IncludeGroupPath: false, IncludeUrl: false, IncludeNotes: false,
                    IncludeCustomFields: true));
            Assert.Contains("SQLitePassCustomFields", csv, StringComparison.Ordinal);
            var imported = Assert.Single(ImportExportService.ImportFromKeePassCsv(csv, group));
            try
            {
                Assert.Equal("synthetic-code", imported.CustomFields.Single(field => field.Key == "RecoveryCode").Value);
                Assert.True(imported.CustomFields.Single(field => field.Key == "RecoveryCode").IsProtected);
                Assert.False(imported.CustomFields.Single(field => field.Key == "Label").IsProtected);
            }
            finally { imported.ClearSecrets(); }
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void CsvImportRejectsMalformedSQLitePassCustomFieldExtension()
    {
        string csv = "\"Title\",\"Username\",\"Password\",\"SQLitePassCustomFields\"\n\"title\",\"user\",\"password\",\"not-json\"\n";
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassCsv(csv, Guid.NewGuid()));
    }

    [Fact]
    public async Task StreamingCsvExportIncludesTheBoundedCustomFieldExtension()
    {
        Guid group = Guid.NewGuid();
        var entry = new PwEntry { GroupId = group, Title = "streamed", UserName = "user", Password = "password" };
        entry.CustomFields.Add(new PwCustomField { EntryId = entry.Id, Key = "Token", Value = "synthetic-token", IsProtected = true });
        try
        {
            string path = Path.Combine(_folder, "custom-fields.csv");
            await ImportExportService.ExportToKeePassCsvFileAsync(path, [entry], new Dictionary<Guid, string>(),
                options: new KeePassCsvExportOptions(IncludeGroupPath: false, IncludeUrl: false,
                    IncludeNotes: false, IncludeCustomFields: true));
            var imported = Assert.Single(ImportExportService.ImportFromKeePassCsv(await File.ReadAllTextAsync(path), group));
            try { Assert.Equal("synthetic-token", Assert.Single(imported.CustomFields).Value); }
            finally { imported.ClearSecrets(); }
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task CancellationDuringCsvWritingPreservesThePreviousDestination()
    {
        string path = Path.Combine(_folder, "export.csv"); await File.WriteAllTextAsync(path, "previous export");
        using var cancellation = new CancellationTokenSource();
        var entries = new[] { new PwEntry { Title = "first" }, new PwEntry { Title = "second" } };
        var progress = new ExportProgress(count => { if (count == 1) cancellation.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ImportExportService.ExportToKeePassCsvFileAsync(path, entries, new Dictionary<Guid, string>(), cancellation.Token, progress));
        Assert.Equal("previous export", await File.ReadAllTextAsync(path));
        Assert.Empty(Directory.GetFiles(_folder, ".SQLitePass-export-*.tmp"));
    }

    [Fact]
    public async Task FailedCsvReplacementPreservesThePreviousDestination()
    {
        if (!OperatingSystem.IsWindows()) return;
        string path = Path.Combine(_folder, "export.csv"); await File.WriteAllTextAsync(path, "previous export");
        using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Assert.ThrowsAnyAsync<IOException>(() => ImportExportService.ExportToKeePassCsvFileAsync(path, [new PwEntry { Password = "synthetic" }], new Dictionary<Guid, string>()));
        Assert.Equal("previous export", await File.ReadAllTextAsync(path));
        Assert.Empty(Directory.GetFiles(_folder, ".SQLitePass-export-*.tmp"));
    }
}
