using System.Text.Json;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class KeePassImportProfileTests
{
    private sealed record Fixture(string Format, string Provider, string File);
    private static readonly string Prefix = "SQLitePass.Tests.Fixtures.keepass-profiles.";

    private static string Read(string name)
    {
        using Stream stream = typeof(KeePassImportProfileTests).Assembly.GetManifestResourceStream(Prefix + name)
            ?? throw new InvalidOperationException("Fixture mancante: " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IEnumerable<object[]> Profiles()
    {
        var fixtures = JsonSerializer.Deserialize<Fixture[]>(Read("manifest.json"), new JsonSerializerOptions
        { PropertyNameCaseInsensitive = true })!;
        return fixtures.Select(f => new object[] { f.Format, f.File });
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public async Task SyntheticFileRoutesThroughBoundedImportPlan(string name, string file)
    {
        var format = Enum.Parse<VaultImportFormat>(name);
        Assert.True(KeePassImportProfiles.Supports(format));
        Assert.False(string.IsNullOrEmpty(KeePassImportProfiles.DisplayName(format)));
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + Path.GetExtension(file));
        try
        {
            if (format is VaultImportFormat.OnePasswordPux or VaultImportFormat.PasswordPrompterDat or VaultImportFormat.KeePassKdb)
            {
                using Stream source = typeof(KeePassImportProfileTests).Assembly.GetManifestResourceStream(Prefix + file)!;
                using var output = File.Create(path); await source.CopyToAsync(output);
            }
            else await File.WriteAllTextAsync(path, Read(file));
            using var plan = await ImportExportService.ImportFromFilePlanAsync(path, format, Guid.NewGuid(), sourcePassword: format is VaultImportFormat.PasswordPrompterDat or VaultImportFormat.KeePassKdb ? "synthetic-fixture" : null);
            List<PwEntry> entries = plan.TakeEntries();
            try
            {
                PwEntry entry = Assert.Single(entries);
                if (format != VaultImportFormat.PasswordExporterXml) Assert.Equal("Portal", entry.Title);
                if (format is not (VaultImportFormat.DesktopKnoxXml or VaultImportFormat.SecurityTxt or VaultImportFormat.MozillaBookmarksHtml))
                {
                    Assert.Equal("synthetic-user", entry.UserName);
                    Assert.Equal("synthetic-pass", entry.Password);
                }
                Assert.All(entry.CustomFields, field => Assert.True(field.IsProtected));
            }
            finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void EveryExposedProfileHasExactlyOneFixture()
    {
        var fixtures = Profiles().Select(p => Enum.Parse<VaultImportFormat>((string)p[0])).ToArray();
        Assert.Equal(KeePassImportProfiles.Formats.Order(), fixtures.Order());
    }

    [Theory]
    [InlineData(VaultImportFormat.PasswordAgentXml, "<!DOCTYPE data [<!ENTITY x SYSTEM 'file:///secret'>]><data><item><title>&x;</title></item></data>")]
    [InlineData(VaultImportFormat.KeePassXXml, "<database><group><title>G</title><entry><bindesc>x</bindesc><bin>!!!!</bin></entry></group></database>")]
    [InlineData(VaultImportFormat.PasswordAgentXml, "<data><group><title>G</title><item>")]
    [InlineData(VaultImportFormat.PasswordSaverXml, "<wrong><RECORD><NAME>x</NAME></RECORD></wrong>")]
    [InlineData(VaultImportFormat.PasswordKeeperCsv, "a,b,c,d")]
    [InlineData(VaultImportFormat.SteganosCsv, "title,password,password\nx,y,z")]
    [InlineData(VaultImportFormat.Whisper32Csv, "title,username,password\nx,y,z")]
    public void RejectsMalformedOrAmbiguousInput(VaultImportFormat format, string content) =>
        Assert.Throws<InvalidDataException>(() => KeePassImportProfiles.Import(content, format, Guid.NewGuid()));

    [Fact]
    public void CancelledImportDoesNotReturnPartialEntries()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => KeePassImportProfiles.Import(
            "Portal,synthetic-user,synthetic-pass,https://example.invalid,Note", VaultImportFormat.PasswordKeeperCsv,
            Guid.NewGuid(), cancellation.Token));
    }

    [Fact]
    public void PreservesNestedGroupsAndProtectedUnmappedFields()
    {
        const string xml = "<FlexWallet><Category Description='Outer'><Category Description='Inner'><Card Description='Portal'><Field Description='Recovery'>synthetic-extra</Field></Card></Category></Category></FlexWallet>";
        var entries = KeePassImportProfiles.Import(xml, VaultImportFormat.FlexWalletXml, Guid.NewGuid());
        try
        {
            var entry = Assert.Single(entries);
            Assert.Equal(new[] { "Outer", "Inner" }, entry.SourceGroupSegments);
            var field = Assert.Single(entry.CustomFields);
            Assert.Equal("Recovery", field.Key);
            Assert.True(field.IsProtected);
        }
        finally { foreach (var entry in entries) entry.ClearSecrets(); }
    }
}
