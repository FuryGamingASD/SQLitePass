using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class XmlBoundaryTests
{
    [Fact]
    public async Task Xml1FilePlanReportsUnsupportedFieldsWithoutRetainingValues()
    {
        string path = Path.Combine(Path.GetTempPath(), "sqlitepass-xml1-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            await File.WriteAllTextAsync(path, """
                <pwlist extra="ignored"><extension>synthetic</extension>
                  <pwentry><title extra="ignored">Example</title><password>synthetic</password>
                    <group tree="Parent">Child</group><expiretime expires="False">2024-01-02T03:04:05</expiretime>
                    <custom>synthetic</custom></pwentry>
                </pwlist>
                """);
            using var plan = await ImportExportService.ImportFromFilePlanAsync(path, VaultImportFormat.KeePassXml1, Guid.NewGuid());
            Assert.Equal(4, plan.UnsupportedXml1Fields);
            Assert.Equal("Example", Assert.Single(plan.Entries).Title);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Theory]
    [InlineData("<title>A</title><title>B</title>")]
    [InlineData("<title><nested>A</nested></title>")]
    [InlineData("<expiretime expires='maybe'>2024-01-02T03:04:05</expiretime>")]
    public void Xml1RejectsAmbiguousFields(string fields)
    {
        Assert.Throws<InvalidDataException>(() =>
            ImportExportService.ImportFromKeePassXml1("<pwlist><pwentry>" + fields + "</pwentry></pwlist>", Guid.NewGuid()));
    }

    [Theory]
    [InlineData("<pwlist><pwentry><title>truncated")]
    [InlineData("<KeePassFile><Meta/><Root><Group><Name>truncated")]
    public void TruncatedXmlIsRejected(string xml)
    {
        if (xml.StartsWith("<pwlist>", StringComparison.Ordinal))
            Assert.Throws<System.Xml.XmlException>(() => ImportExportService.ImportFromKeePassXml1(xml, Guid.NewGuid()));
        else
            Assert.Throws<System.Xml.XmlException>(() => ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationDuringExportPreservesExistingDestination(bool xml1)
    {
        string directory = Path.Combine(Path.GetTempPath(), "sqlitepass-xml-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        using var cancellation = new CancellationTokenSource();
        var root = new PwGroup { Name = "Root", IsRoot = true };
        var entry = new PwEntry { GroupId = root.Id, Title = "Synthetic", Password = "synthetic" };
        var snapshot = new VaultSnapshot(new VaultMetadata { RootGroupId = root.Id }, [root], [entry]);
        try
        {
            string path = Path.Combine(directory, "existing.xml");
            await File.WriteAllTextAsync(path, "previous destination");
            var progress = new CancelOnWrite(cancellation);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => xml1
                ? KeePassXml1ExportService.ExportAsync(path, snapshot, cancellation.Token, progress)
                : KeePassXmlExportService.ExportAsync(path, snapshot, cancellation.Token, progress));
            Assert.Equal("previous destination", await File.ReadAllTextAsync(path));
            Assert.Equal(path, Assert.Single(Directory.GetFiles(directory)));
        }
        finally
        {
            entry.ClearSecrets();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Xml2ReportsUnsupportedPropertiesWithoutDisclosingValues()
    {
        const string xml = """
            <KeePassFile><Meta/><Root><Group><Name>Root</Name><PreviousParentGroup>synthetic</PreviousParentGroup><Entry>
              <String><Key>Title</Key><Value ProtectInMemory="True">Synthetic</Value></String>
              <QualityCheck>False</QualityCheck><PreviousParentGroup>synthetic</PreviousParentGroup>
              <CustomData><Item><Key>key</Key><Value>synthetic</Value><LastModificationTime>2024-01-02T03:04:05Z</LastModificationTime></Item></CustomData>
            </Entry></Group></Root></KeePassFile>
            """;
        using var plan = ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid());
        Assert.Equal(4, plan.UnsupportedXml2Fields);
        Assert.Equal("Synthetic", Assert.Single(plan.Entries).Title);
    }

    [Fact]
    public async Task Xml2RoundTripsEntryColors()
    {
        string path = Path.Combine(Path.GetTempPath(), "sqlitepass-xml-color-" + Guid.NewGuid().ToString("N") + ".xml");
        var root = new PwGroup { IsRoot = true, Name = "Root" };
        var entry = new PwEntry { GroupId = root.Id, Title = "Synthetic", ForegroundColor = "#123ABC", BackgroundColor = "#DEF456",
            UsageCount = 42, LocationChangedAt = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc) };
        try
        {
            await KeePassXmlExportService.ExportAsync(path, new VaultSnapshot(new VaultMetadata { RootGroupId = root.Id }, [root], [entry]));
            using var plan = await ImportExportService.ImportFromFilePlanAsync(path, VaultImportFormat.KeePassXml, Guid.NewGuid());
            PwEntry restored = Assert.Single(plan.Entries);
            Assert.Equal(entry.ForegroundColor, restored.ForegroundColor);
            Assert.Equal(entry.BackgroundColor, restored.BackgroundColor);
            Assert.Equal(entry.UsageCount, restored.UsageCount);
            Assert.Equal(entry.LocationChangedAt, restored.LocationChangedAt);
            Assert.Equal(0, plan.UnsupportedXml2Fields);
        }
        finally { entry.ClearSecrets(); if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Xml2RejectsInvalidEntryColor()
    {
        const string xml = "<KeePassFile><Meta/><Root><Group><Name>Root</Name><Entry><ForegroundColor>invalid</ForegroundColor></Entry></Group></Root></KeePassFile>";
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("Root")]
    [InlineData("KeePassFile")]
    [InlineData("Meta")]
    public void Xml2ReadsDeletedObjectsFromSupportedLocations(string location)
    {
        const string deleted = "<DeletedObjects><Object><UUID>EREREREREREREREREREREQ==</UUID><DeletionTime>2024-01-02T03:04:05Z</DeletionTime></Object></DeletedObjects>";
        string xml = "<KeePassFile>" + "<Meta>" + (location == "Meta" ? deleted : "") + "</Meta>" +
            "<Root><Group><Name>Root</Name></Group>" + (location == "Root" ? deleted : "") + "</Root>" +
            (location == "KeePassFile" ? deleted : "") + "</KeePassFile>";
        using var plan = ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid());
        Assert.Single(plan.SourceMetadata!.DeletedObjects);
    }

    private sealed class CancelOnWrite(CancellationTokenSource cancellation) : IProgress<int>
    {
        public void Report(int value) => cancellation.Cancel();
    }
}
