using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class ExternalImportAdapterTests
{
    [Fact]
    public void RegistryExposesDocumentedExternalCsvAdapters()
    {
        Assert.Contains(VaultImportFormat.LastPassCsv, ExternalImportAdapterRegistry.SupportedFormats);
        Assert.Contains(VaultImportFormat.OnePasswordCsv, ExternalImportAdapterRegistry.SupportedFormats);
        Assert.Equal(VaultImportFormat.LastPassCsv, ExternalImportAdapterRegistry.Get(VaultImportFormat.LastPassCsv).Format);
    }

    [Fact]
    public void LastPassAdapterMapsCoreFieldsGroupsAndProtectsUnmappedColumns()
    {
        const string csv = "url,username,password,extra,name,grouping,fav\n" +
            "https://vault.example/login,synthetic-user,synthetic-pass,synthetic note,Portal,Work,1\n";

        List<PwEntry> entries = ExternalImportAdapterRegistry.Get(VaultImportFormat.LastPassCsv).Import(csv, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("Portal", entry.Title);
            Assert.Equal("synthetic-user", entry.UserName);
            Assert.Equal("synthetic-pass", entry.Password);
            Assert.Equal("https://vault.example/login", entry.Url);
            Assert.Equal("synthetic note", entry.Notes);
            Assert.Equal("Work", entry.SourceGroupPath);
            Assert.Equal("1", Assert.Single(entry.CustomFields).Value);
            Assert.True(entry.CustomFields[0].IsProtected);
            Assert.Equal("fav", entry.CustomFields[0].Key);
        }
        finally
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
        }
    }

    [Fact]
    public void OnePasswordAdapterDerivesTitleAndPreservesUnknownFields()
    {
        const string csv = "username,password,website,notes,vault,type\n" +
            "synthetic-user,synthetic-pass,portal.example,synthetic note,Personal,login\n";

        List<PwEntry> entries = ExternalImportAdapterRegistry.Get(VaultImportFormat.OnePasswordCsv).Import(csv, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("portal.example", entry.Title);
            Assert.Equal("Personal", entry.SourceGroupPath);
            Assert.Equal("portal.example", entry.Url);
            Assert.Equal("login", Assert.Single(entry.CustomFields).Value);
            Assert.Equal("type", entry.CustomFields[0].Key);
        }
        finally
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
        }
    }

    [Fact]
    public void ExternalAdapterRejectsAmbiguousOrIncompleteHeadersBeforeCreatingEntries()
    {
        Assert.Throws<InvalidDataException>(() =>
            ExternalImportAdapterRegistry.Get(VaultImportFormat.LastPassCsv).Import(
                "name,username,password,title\nPortal,user,pass,Duplicate\n", Guid.NewGuid()));
        Assert.Throws<InvalidDataException>(() =>
            ExternalImportAdapterRegistry.Get(VaultImportFormat.OnePasswordCsv).Import(
                "title,username\nPortal,user\n", Guid.NewGuid()));
    }

    [Fact]
    public async Task FileImportRoutesExternalFormatsThroughTheRegistry()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-external-{Guid.NewGuid():N}.csv");
        try
        {
            await File.WriteAllTextAsync(path, "name,username,password,grouping\nPortal,user,pass,Work\n");
            using VaultFileImportPlan plan = await ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.LastPassCsv, Guid.NewGuid());
            List<PwEntry> entries = plan.TakeEntries();
            try { Assert.Equal("Work", Assert.Single(entries).SourceGroupPath); }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
