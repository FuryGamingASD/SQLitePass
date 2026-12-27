using System.Text;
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
        Assert.Contains(VaultImportFormat.DashlaneCsv, ExternalImportAdapterRegistry.SupportedFormats);
        Assert.Contains(VaultImportFormat.KeeperCsv, ExternalImportAdapterRegistry.SupportedFormats);
        Assert.Contains(VaultImportFormat.NortonIdentitySafeCsv, ExternalImportAdapterRegistry.SupportedFormats);
        Assert.Equal(VaultImportFormat.LastPassCsv, ExternalImportAdapterRegistry.Get(VaultImportFormat.LastPassCsv).Format);
    }

    [Fact]
    public void CodeWalletTxtMapsMultilineFieldsAndProtectsUnknownFields()
    {
        const string text = "*---------------------------------------------------\r\nPortal\r\n*---------------------------------------------------\r\nUser Name: synthetic-user\r\nPassword: synthetic-pass\r\nURL: https://portal.example\r\nNotes: first line\r\nsecond line\r\nRecovery Code: synthetic-recovery\r\n";

        List<PwEntry> entries = ImportExportService.ImportFromCodeWalletTxt(text, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("Portal", entry.Title);
            Assert.Equal("synthetic-user", entry.UserName);
            Assert.Equal("synthetic-pass", entry.Password);
            Assert.Equal("https://portal.example", entry.Url);
            Assert.Equal("first line\nsecond line", entry.Notes);
            PwCustomField field = Assert.Single(entry.CustomFields);
            Assert.Equal("Recovery Code", field.Key);
            Assert.Equal("synthetic-recovery", field.Value);
            Assert.True(field.IsProtected);
        }
        finally
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
        }
    }

    [Fact]
    public async Task CodeWalletFileImportRequiresUtf16AndRoutesTheFormat()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-codewallet-{Guid.NewGuid():N}.txt");
        try
        {
            const string text = "*---------------------------------------------------\nPortal\n*---------------------------------------------------\nUsername: synthetic-user\nPassword: synthetic-pass\n";
            await File.WriteAllBytesAsync(path, new UnicodeEncoding(false, true).GetBytes(text));
            using VaultFileImportPlan plan = await ImportExportService.ImportFromFilePlanAsync(path, VaultImportFormat.CodeWalletTxt, Guid.NewGuid());
            List<PwEntry> entries = plan.TakeEntries();
            try { Assert.Equal("Portal", Assert.Single(entries).Title); }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }

            await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(text));
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.CodeWalletTxt, Guid.NewGuid()));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CodeWalletTxtRejectsMalformedEncodingAndUnboundedFieldNames()
    {
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromCodeWalletTxt(
            "Portal\nPassword: synthetic-pass\n", Guid.NewGuid()));
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromCodeWalletTxt(
            "*---------------------------------------------------\nPortal\n*---------------------------------------------------\n" + new string('x', 257) + ": value\n", Guid.NewGuid()));
    }

    [Fact]
    public void PasswordSafeXmlMapsCredentialFieldsGroupsDatesAndProtectedExtras()
    {
        const string xml = "<?xml version=\"1.0\"?><passwordsafe delimiter=\"»\"><entry><group>Personal.Web</group><title>Portal</title><username>synthetic-user</username><password>synthetic-pass</password><url>https://portal.example.invalid</url><notes>synthetic note</notes><ctimex>2026-01-02T03:04:05Z</ctimex><pmtimex>2026-01-03T03:04:05Z</pmtimex><xtimex>2027-01-02T03:04:05Z</xtimex><email>synthetic-email@example.invalid</email><autotype>\\u\\t\\p\\n</autotype><custom_fields><custom_field><name>Recovery Code</name><value>synthetic-recovery</value><sensitive>1</sensitive></custom_field></custom_fields></entry></passwordsafe>";

        List<PwEntry> entries = ImportExportService.ImportFromPasswordSafeXml(xml, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("Portal", entry.Title);
            Assert.Equal("synthetic-user", entry.UserName);
            Assert.Equal("synthetic-pass", entry.Password);
            Assert.Equal("https://portal.example.invalid", entry.Url);
            Assert.Equal("Personal/Web", entry.SourceGroupPath);
            Assert.Equal(new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc), entry.ExpiryDate);
            Assert.Equal("synthetic-email@example.invalid", entry.CustomFields.Single(field => field.Key == "PasswordSafe.Email").Value);
            Assert.True(entry.CustomFields.Single(field => field.Key == "PasswordSafe.Custom.Recovery Code").IsProtected);
        }
        finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
    }

    [Fact]
    public async Task PasswordSafeXmlFileFixtureUsesBoundedFilePipeline()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-passwordsafe-{Guid.NewGuid():N}.xml");
        try
        {
            await using Stream resource = typeof(ExternalImportAdapterTests).Assembly
                .GetManifestResourceStream("SQLitePass.Tests.Fixtures.passwordsafe-synthetic.xml")
                ?? throw new InvalidOperationException("The Password Safe fixture resource is missing.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            using VaultFileImportPlan plan = await ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.PasswordSafeXml, Guid.NewGuid());
            List<PwEntry> entries = plan.TakeEntries();
            try
            {
                PwEntry entry = Assert.Single(entries);
                Assert.Equal("Personal/Web", entry.SourceGroupPath);
                Assert.Equal("synthetic-pass", entry.Password);
                Assert.True(entry.CustomFields.Single(field => field.Key == "PasswordSafe.Custom.Recovery Code").IsProtected);
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void PasswordSafeXmlRejectsDtdAndAmbiguousCustomFields()
    {
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromPasswordSafeXml(
            "<!DOCTYPE passwordsafe [<!ENTITY x SYSTEM 'file:///secret'>]><passwordsafe delimiter=\"»\"><entry><title>&x;</title><password>synthetic-pass</password></entry></passwordsafe>", Guid.NewGuid()));
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromPasswordSafeXml(
            "<passwordsafe delimiter=\"»\"><entry><title>Portal</title><password>synthetic-pass</password><custom_fields><custom_field><name>x</name><value>1</value></custom_field><custom_field><name>x</name><value>2</value></custom_field></custom_fields></entry></passwordsafe>", Guid.NewGuid()));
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
        const string csv = "title,username,password,website,one-time password,favorite,archived,tags,notes,vault,type\n" +
            "Portal,synthetic-user,synthetic-pass,portal.example,otpauth://totp/Portal,TRUE,FALSE,work;admin,synthetic note,Personal,login\n";

        List<PwEntry> entries = ExternalImportAdapterRegistry.Get(VaultImportFormat.OnePasswordCsv).Import(csv, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("Portal", entry.Title);
            Assert.Equal("Personal", entry.SourceGroupPath);
            Assert.Equal("portal.example", entry.Url);
            Assert.Equal("work;admin", entry.Tags);
            Assert.Equal("login", entry.CustomFields.Single(field => field.Key == "type").Value);
            Assert.Equal("otpauth://totp/Portal", entry.CustomFields.Single(field => field.Key == "one-time password").Value);
            Assert.All(entry.CustomFields, field => Assert.True(field.IsProtected));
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

    [Theory]
    [InlineData("lastpass-synthetic.csv", VaultImportFormat.LastPassCsv, "Work")]
    [InlineData("onepassword-synthetic.csv", VaultImportFormat.OnePasswordCsv, "Personal")]
    [InlineData("dashlane-synthetic.csv", VaultImportFormat.DashlaneCsv, "Work")]
    [InlineData("keeper-synthetic.csv", VaultImportFormat.KeeperCsv, "Personal\\Work")]
    [InlineData("norton-identity-safe-synthetic.csv", VaultImportFormat.NortonIdentitySafeCsv, "Personal")]
    public async Task FileFixturesRouteAllDocumentedExternalCsvAdapters(string fixture, VaultImportFormat format, string groupPath)
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-external-fixture-{Guid.NewGuid():N}.csv");
        try
        {
            await using Stream resource = typeof(ExternalImportAdapterTests).Assembly
                .GetManifestResourceStream($"SQLitePass.Tests.Fixtures.{fixture}")
                ?? throw new InvalidOperationException($"The external adapter fixture resource is missing: {fixture}.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            using VaultFileImportPlan plan = await ImportExportService.ImportFromFilePlanAsync(path, format, Guid.NewGuid());
            List<PwEntry> entries = plan.TakeEntries();
            try
            {
                PwEntry entry = Assert.Single(entries);
                Assert.Equal("Portal", entry.Title);
                Assert.Equal("synthetic-user", entry.UserName);
                Assert.Equal("synthetic-pass", entry.Password);
                Assert.Equal(groupPath, entry.SourceGroupPath);
                if (format == VaultImportFormat.NortonIdentitySafeCsv)
                    Assert.Empty(entry.CustomFields);
                else
                    Assert.All(entry.CustomFields, field => Assert.True(field.IsProtected));
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void DashlaneAdapterMapsCredentialTemplateAndPreservesOtp()
    {
        const string csv = "name,username,password,url,note,collections,otpSecret,Type\n" +
            "Portal,synthetic-user,synthetic-pass,https://portal.example,synthetic note,Work,synthetic-otp,Login\n";

        List<PwEntry> entries = ExternalImportAdapterRegistry.Get(VaultImportFormat.DashlaneCsv).Import(csv, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("Portal", entry.Title);
            Assert.Equal("synthetic-user", entry.UserName);
            Assert.Equal("synthetic-pass", entry.Password);
            Assert.Equal("https://portal.example", entry.Url);
            Assert.Equal("synthetic note", entry.Notes);
            Assert.Equal("Work", entry.SourceGroupPath);
            Assert.Equal("synthetic-otp", entry.CustomFields.Single(field => field.Key == "otpSecret").Value);
            Assert.Equal("Login", entry.CustomFields.Single(field => field.Key == "Type").Value);
            Assert.All(entry.CustomFields, field => Assert.True(field.IsProtected));
        }
        finally
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
        }
    }

    [Fact]
    public void KeeperAdapterMapsOfficialCredentialColumnsAndFolderPath()
    {
        const string csv = "Folder,Title,Login,Password,Website Address,Notes,Shared Folder,Custom Fields\n" +
            "Personal\\Work,Portal,synthetic-user,synthetic-pass,https://portal.example,synthetic note,,\"Recovery Code,synthetic-value\"\n";

        List<PwEntry> entries = ExternalImportAdapterRegistry.Get(VaultImportFormat.KeeperCsv).Import(csv, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("Portal", entry.Title);
            Assert.Equal("synthetic-user", entry.UserName);
            Assert.Equal("synthetic-pass", entry.Password);
            Assert.Equal("https://portal.example", entry.Url);
            Assert.Equal("synthetic note", entry.Notes);
            Assert.Equal("Personal\\Work", entry.SourceGroupPath);
            Assert.Equal("Recovery Code,synthetic-value", entry.CustomFields.Single(field => field.Key == "Custom Fields").Value);
            Assert.All(entry.CustomFields, field => Assert.True(field.IsProtected));
        }
        finally
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
        }
    }

    [Fact]
    public void NortonIdentitySafeAdapterMapsOfficialCredentialColumnsAndGroup()
    {
        const string csv = "url,username,password,name,group\n" +
            "https://portal.example,synthetic-user,synthetic-pass,Portal,Personal\n";

        List<PwEntry> entries = ExternalImportAdapterRegistry.Get(VaultImportFormat.NortonIdentitySafeCsv).Import(csv, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(entries);
            Assert.Equal("Portal", entry.Title);
            Assert.Equal("synthetic-user", entry.UserName);
            Assert.Equal("synthetic-pass", entry.Password);
            Assert.Equal("https://portal.example", entry.Url);
            Assert.Equal("Personal", entry.SourceGroupPath);
            Assert.Empty(entry.CustomFields);
        }
        finally
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
        }
    }

    [Fact]
    public void ExternalAdapterRejectsOversizedUnmappedHeaderBeforeCreatingEntries()
    {
        string header = new string('x', 257);
        Assert.Throws<InvalidDataException>(() => ExternalImportAdapterRegistry.Get(VaultImportFormat.OnePasswordCsv).Import(
            $"title,username,password,{header}\nPortal,user,pass,value\n", Guid.NewGuid()));
    }
}
