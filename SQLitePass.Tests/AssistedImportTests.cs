using System.IO.Compression;
using System.Security.Cryptography;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class AssistedImportTests
{
    [Fact]
    public void SteganosPreservesGroupsAndUsesFirstAvailableUrl()
    {
        using var a = new AssistedImportRecord { Title = "Portal", UserName = "synthetic-user", Password = "synthetic-pass",
            Group = "Work", Url = "https://example.invalid", AlternateUrl = "https://alternate.invalid", Notes = "note" };
        using var b = new AssistedImportRecord { Title = "Second", Group = "Work", AlternateUrl = "https://alternate.invalid" };
        using var c = new AssistedImportRecord { Title = "Third" };
        using var plan = KeePassImportProfiles.CreateAssistedPlan(VaultImportFormat.SteganosUi, [a, b, c], Guid.NewGuid());
        Assert.Equal(2, plan.Groups.Count);
        Assert.Equal("Steganos", plan.Groups[1].Path.Single());
        Assert.Equal("https://example.invalid", plan.Entries[0].Url);
        Assert.Equal("https://alternate.invalid", plan.Entries[1].Url);
        Assert.Equal("synthetic-pass", plan.Entries[0].Password);
        Assert.Equal(new[] { "Work" }, plan.Entries[0].SourceGroupSegments);
    }

    [Fact]
    public void PassKeeperImportsToDestinationWithoutGroups()
    {
        using var record = new AssistedImportRecord { Title = "Portal", Group = "ignored", Password = "synthetic-pass" };
        Guid destination = Guid.NewGuid();
        using var plan = KeePassImportProfiles.CreateAssistedPlan(VaultImportFormat.PassKeeperUi, [record], destination);
        Assert.Empty(plan.Groups);
        Assert.Equal(destination, Assert.Single(plan.Entries).GroupId);
        Assert.Null(plan.Entries[0].SourceGroupSegments);
    }

    [Fact]
    public void InvalidOrCancelledAssistedPlanIsRejected()
    {
        using var good = new AssistedImportRecord { Title = "Portal" };
        using var bad = new AssistedImportRecord { Title = " " };
        Assert.Throws<InvalidDataException>(() => KeePassImportProfiles.CreateAssistedPlan(VaultImportFormat.PassKeeperUi, [good, bad], Guid.NewGuid()));
        Assert.Throws<ArgumentOutOfRangeException>(() => KeePassImportProfiles.CreateAssistedPlan(VaultImportFormat.GenericCsv, [good], Guid.NewGuid()));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => KeePassImportProfiles.CreateAssistedPlan(
            VaultImportFormat.PassKeeperUi, [good], Guid.NewGuid(), cancellation.Token));
    }

    [Theory]
    [InlineData("../export.data")]
    [InlineData("/export.data")]
    [InlineData("folder\\export.data")]
    [InlineData("EXPORT.DATA")]
    public async Task ArchiveRejectsUnsafeOrDuplicatePaths(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".1pux");
        try
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(zip.CreateEntry("export.data").Open())) writer.Write("{}");
                using (var writer = new StreamWriter(zip.CreateEntry(name).Open())) writer.Write("{}");
            }
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.OnePasswordPux, Guid.NewGuid()));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(VaultImportFormat.KeePassKdb, "KeePassKdb1.kdb")]
    [InlineData(VaultImportFormat.PasswordPrompterDat, "PwPrompterDat12.dat")]
    public async Task WrongSourcePasswordDoesNotProduceAPlan(VaultImportFormat format, string file)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + Path.GetExtension(file));
        try
        {
            using var input = typeof(AssistedImportTests).Assembly.GetManifestResourceStream("SQLitePass.Tests.Fixtures.keepass-profiles." + file)!;
            using (var output = File.Create(path)) await input.CopyToAsync(output);
            await Assert.ThrowsAsync<CryptographicException>(() => ImportExportService.ImportFromFilePlanAsync(
                path, format, Guid.NewGuid(), sourcePassword: "wrong-synthetic-password"));
        }
        finally { File.Delete(path); }
    }
    [Fact]
    public async Task KeePassKdbPreservesGroupTimesAndAttachmentAndReportsDatabaseSettings()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".kdb");
        try
        {
            using var input = typeof(AssistedImportTests).Assembly.GetManifestResourceStream(
                "SQLitePass.Tests.Fixtures.keepass-profiles.KeePassKdb1Metadata.kdb")!;
            using (var output = File.Create(path)) await input.CopyToAsync(output);
            using var plan = await ImportExportService.ImportFromFilePlanAsync(path, VaultImportFormat.KeePassKdb,
                Guid.NewGuid(), sourcePassword: "synthetic-fixture");
            Assert.True(plan.SourceDatabaseSettingsNotApplied);
            var group = Assert.Single(plan.Groups, g => g.Path.Last() == "Outer");
            Assert.False(group.IsExpanded);
            Assert.Equal(2020, group.CreatedAt?.Year);
            var entry = Assert.Single(plan.Entries);
            Assert.Equal("Portal", entry.Title);
            Assert.NotEqual(Guid.Empty, entry.KeePassUuid);
            var attachment = Assert.Single(entry.Attachments);
            Assert.Equal("synthetic.txt", attachment.FileName);
            Assert.True(attachment.IsProtected);
            Assert.Equal("synthetic attachment", System.Text.Encoding.UTF8.GetString(attachment.Data));
        }
        finally { File.Delete(path); }
    }
    [Fact]
    public async Task ArchiveRejectsAmbiguousVaultNames()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".1pux");
        try
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(zip.CreateEntry("export.data").Open()))
                writer.Write("""{"accounts":[{"vaults":[{"attrs":{"name":"Work"},"items":[]},{"attrs":{"name":"Work"},"items":[]}]}]}""");
            await Assert.ThrowsAsync<InvalidDataException>(() => ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.OnePasswordPux, Guid.NewGuid()));
        }
        finally { File.Delete(path); }
    }
}
