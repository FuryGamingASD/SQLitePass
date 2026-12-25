using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class KeePassXml1ExportTests
{
    [Fact]
    public async Task ImportsCheckedInKeePassXml1FileFixtureWithBoundedPlaintextFields()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-keepass-xml1-fixture-{Guid.NewGuid():N}.xml");
        try
        {
            await using Stream resource = typeof(KeePassXml1ExportTests).Assembly
                .GetManifestResourceStream("SQLitePass.Tests.Fixtures.keepass-1.x-synthetic-export.xml")
                ?? throw new InvalidOperationException("The KeePass XML 1.x fixture resource is missing.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            List<PwEntry> imported = await ImportExportService.ImportFromFileAsync(
                path, VaultImportFormat.KeePassXml1, Guid.NewGuid());
            try
            {
                Assert.Equal(2, imported.Count);
                PwEntry first = Assert.Single(imported, item => item.Title == "SQLitePass XML 1.x fixture");
                Assert.Equal("synthetic-password-xml1", first.Password);
                Assert.Equal(["Accounts", "XML & Legacy"], first.SourceGroupSegments);
                Assert.Equal(12, first.IconIndex);
                Assert.Equal(new DateTime(2030, 4, 5, 6, 7, 8, DateTimeKind.Utc), first.ExpiryDate);

                PwEntry second = Assert.Single(imported, item => item.Title == "SQLitePass XML 1.x second fixture");
                Assert.Equal(["General"], second.SourceGroupSegments);
                Assert.Null(second.ExpiryDate);
            }
            finally { foreach (PwEntry entry in imported) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task ExportsKeePassXml1WithEscapingGroupsDatesAndRoundTrips()
    {
        string directory = Path.Combine(Path.GetTempPath(), "sqlitepass-keepass-xml1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var root = new PwGroup { Id = Guid.NewGuid(), IsRoot = true, Name = "Root" };
            var general = new PwGroup { Id = Guid.NewGuid(), ParentId = root.Id, Name = "General" };
            var work = new PwGroup { Id = Guid.NewGuid(), ParentId = general.Id, Name = "Work & Team" };
            var recycle = new PwGroup { Id = Guid.NewGuid(), ParentId = root.Id, Name = "Recycle Bin", IsRecycleBin = true };
            var id = Guid.Parse("4d9a9420-ac7c-4a8a-e688-762eac8871a9");
            var entry = new PwEntry
            {
                Id = id, GroupId = work.Id, Title = "A & <title>", UserName = "alice", Password = "secret & <value>",
                Url = "https://example.test/?a=1&b=2", Notes = "note \"quoted\"", IconIndex = 5,
                CreatedAt = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                UpdatedAt = new DateTime(2021, 2, 3, 4, 5, 6, DateTimeKind.Utc),
                LastAccessAt = new DateTime(2022, 3, 4, 5, 6, 7, DateTimeKind.Utc),
                ExpiryDate = new DateTime(2030, 4, 5, 6, 7, 8, DateTimeKind.Utc),
                Tags = "omitted"
            };
            entry.CustomFields.Add(new PwCustomField { Key = "Recovery", Value = "omitted" });
            byte[] attachment = Encoding.UTF8.GetBytes("omitted attachment");
            entry.Attachments.Add(new PwAttachment { FileName = "omitted.txt", Data = attachment.ToArray(), FileSize = attachment.Length });
            var deleted = new PwEntry { Id = Guid.NewGuid(), GroupId = recycle.Id, Title = "deleted", Password = "deleted-secret" };
            var snapshot = new VaultSnapshot(new VaultMetadata { RootGroupId = root.Id, RecycleBinGroupId = recycle.Id },
                [root, general, work, recycle], [entry, deleted]);
            string destination = Path.Combine(directory, "export.xml");

            await KeePassXml1ExportService.ExportAsync(destination, snapshot);
            string xml = await File.ReadAllTextAsync(destination, new UTF8Encoding(false, true));
            XDocument document = XDocument.Parse(xml);
            XElement exported = Assert.Single(document.Root!.Elements("pwentry"));
            Assert.Equal("A & <title>", exported.Element("title")!.Value);
            Assert.Equal("General", exported.Element("group")!.Attribute("tree")!.Value);
            Assert.Equal("Work & Team", exported.Element("group")!.Value);
            Assert.Equal(id.ToString("N"), exported.Element("uuid")!.Value);
            Assert.Equal("2020-01-02T03:04:05", exported.Element("creationtime")!.Value);
            Assert.Equal("true", exported.Element("expiretime")!.Attribute("expires")!.Value);
            Assert.DoesNotContain("deleted-secret", xml, StringComparison.Ordinal);
            Assert.DoesNotContain("Recovery", xml, StringComparison.Ordinal);
            Assert.DoesNotContain("omitted.txt", xml, StringComparison.Ordinal);

            List<PwEntry> imported = ImportExportService.ImportFromKeePassXml1(xml, Guid.NewGuid());
            try
            {
                PwEntry roundTrip = Assert.Single(imported);
                Assert.Equal(entry.Title, roundTrip.Title);
                Assert.Equal(entry.Password, roundTrip.Password);
                Assert.Equal(new[] { "General", "Work & Team" }, roundTrip.SourceGroupSegments);
                Assert.Equal(entry.ExpiryDate, roundTrip.ExpiryDate);
            }
            finally { foreach (PwEntry item in imported) item.ClearSecrets(); }
            entry.ClearSecrets(); deleted.ClearSecrets();
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task RejectsInvalidXmlCharactersWithoutReplacingDestination()
    {
        string directory = Path.Combine(Path.GetTempPath(), "sqlitepass-keepass-xml1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string destination = Path.Combine(directory, "existing.xml");
            await File.WriteAllTextAsync(destination, "previous destination");
            var root = new PwGroup { Id = Guid.NewGuid(), IsRoot = true, Name = "Root" };
            var entry = new PwEntry { Id = Guid.NewGuid(), GroupId = root.Id, Title = "invalid \u0001" };
            var snapshot = new VaultSnapshot(new VaultMetadata { RootGroupId = root.Id }, [root], [entry]);

            await Assert.ThrowsAsync<InvalidDataException>(() => KeePassXml1ExportService.ExportAsync(destination, snapshot));
            Assert.Equal("previous destination", await File.ReadAllTextAsync(destination));
            Assert.Empty(Directory.GetFiles(directory, ".SQLitePass-keepass-xml1-export-*.tmp"));
            entry.ClearSecrets();
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}
