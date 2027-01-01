using System.Security.Cryptography;
using System.Text;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using DgNet.Keepass;
using KdbxDatabase = DgNet.Keepass.Database;

namespace SQLitePass.Tests;

public sealed class KdbxExportTests
{
    [Fact]
    public async Task KeePassEntryOrderSurvivesFormat2AndInterchangeRoundTrips()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic KeePass order round trip");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "order.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        PwGroup general = (await session.Storage.LoadAllGroupsAsync(session.Crypto)).Single(group => group.Name == "General");
        var group = new PwGroup { ParentId = general.Id, Name = "Order fixture" };
        await session.Storage.SaveGroupAsync(group, session.Crypto);
        var entries = new[]
        {
            new PwEntry { GroupId = group.Id, Title = "Source third", KeePassSortOrder = 2 },
            new PwEntry { GroupId = group.Id, Title = "Source first", KeePassSortOrder = 0 },
            new PwEntry { GroupId = group.Id, Title = "Source second", KeePassSortOrder = 1 }
        };
        try
        {
            await session.Storage.SaveEntriesBatchAsync(entries, session.Crypto);
            string path = System.IO.Path.Combine(scratch.Path, "order.kdbx");
            await session.Storage.ExportKdbxAsync(path, session.Crypto, "Synthetic order export password");
            using (var database = new KdbxDatabase(path, "Synthetic order export password"))
            {
                database.Open();
                Assert.Equal(new[] { "Source first", "Source second", "Source third" },
                    database.FindGroup("Order fixture")!.Entries.Select(entry => entry.Title));
            }
            using var plan = await KdbxImportService.ReadAsync(path, "Synthetic order export password");
            Assert.Equal(new[] { 0, 1, 2 }, plan.Entries.OrderBy(entry => entry.KeePassSortOrder)
                .Select(entry => entry.KeePassSortOrder!.Value));
            Assert.Equal(new[] { "Source first", "Source second", "Source third" },
                plan.Entries.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
            string xml2Path = System.IO.Path.Combine(scratch.Path, "order.xml");
            await session.Storage.ExportKeePassXmlAsync(xml2Path, session.Crypto);
            using (var xml2Plan = await ImportExportService.ImportFromFilePlanAsync(xml2Path,
                VaultImportFormat.KeePassXml, Guid.NewGuid()))
            {
                Assert.Equal(new[] { "Source first", "Source second", "Source third" },
                    xml2Plan.Entries.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
                Assert.Equal(new int?[] { 0, 1, 2 }, xml2Plan.Entries.OrderBy(entry => entry.KeePassSortOrder)
                    .Select(entry => entry.KeePassSortOrder));
            }
            string xml1Path = System.IO.Path.Combine(scratch.Path, "order.xml1");
            await session.Storage.ExportKeePassXml1Async(xml1Path, session.Crypto);
            using (var xml1Plan = await ImportExportService.ImportFromFilePlanAsync(xml1Path,
                VaultImportFormat.KeePassXml1, Guid.NewGuid()))
            {
                Assert.Equal(new[] { "Source first", "Source second", "Source third" },
                    xml1Plan.Entries.OrderBy(entry => entry.KeePassSortOrder).Select(entry => entry.Title));
                Assert.Equal(new int?[] { 0, 1, 2 }, xml1Plan.Entries.OrderBy(entry => entry.KeePassSortOrder)
                    .Select(entry => entry.KeePassSortOrder));
            }
            using var importedMaster = new MasterKey("Synthetic KeePass order import destination");
            var importedVault = await KdbxImportService.CreateNewVaultAsync(plan,
                System.IO.Path.Combine(scratch.Path, "order-import.kpd"), importedMaster,
                new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
            await using (var importedSession = importedVault.Session)
            {
                var importedSnapshot = await importedSession.Storage.LoadSnapshotAsync(importedSession.Crypto);
                try
                {
                    Guid importedGroupId = importedSnapshot.Groups.Single(group => group.Name == "Order fixture").Id;
                    PwEntry[] importedEntries = importedSnapshot.Entries.Where(entry => entry.GroupId == importedGroupId)
                        .OrderBy(entry => entry.KeePassSortOrder).ToArray();
                    Assert.Equal(new[] { "Source first", "Source second", "Source third" }, importedEntries.Select(entry => entry.Title));
                    Assert.Equal(new int?[] { 0, 1, 2 }, importedEntries.Select(entry => entry.KeePassSortOrder));
                }
                finally { foreach (PwEntry entry in importedSnapshot.Entries) entry.ClearSecrets(); }
            }
        }
        finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
    }

    [Fact]
    public void MasterKeyForceOnceUsesKeePassBooleanTextEncoding()
    {
        using var database = KdbxDatabase.Create("Synthetic KDBX writer test");
        database.Metadata.MasterKeyChangeForceOnce = true;
        using var protectedStream = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, new byte[32]);
        using var xml = new MemoryStream();

        new KdbxXmlWriter(database, protectedStream, isV4: true).WriteTo(xml);
        xml.Position = 0;

        var document = System.Xml.Linq.XDocument.Load(xml);
        Assert.Equal("True", document.Root?.Element("Meta")?.Element("MasterKeyChangeForceOnce")?.Value);
    }

    [Fact]
    public async Task KdbxBoundaryRetainsOptionalKeePassUuidsAndMapsNavigation()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic KeePass UUID test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var general = groups.Single(group => group.Name == "General");
        Guid groupKeePassUuid = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        Guid entryKeePassUuid = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var group = new PwGroup { ParentId = general.Id, Name = "UUID fixture", KeePassUuid = groupKeePassUuid };
        await session.Storage.SaveGroupAsync(group, session.Crypto);
        var entry = new PwEntry
        {
            GroupId = group.Id, Title = "UUID entry", UserName = "synthetic-user", Password = "synthetic-password",
            KeePassUuid = entryKeePassUuid
        };
        try { await session.Storage.SaveEntryAsync(entry, session.Crypto); }
        finally { entry.ClearSecrets(); }
        group.KeePassLastTopVisibleEntryId = entry.Id;
        await session.Storage.SaveGroupAsync(group, session.Crypto);
        await session.Storage.SaveKeePassNavigationAsync(group.Id, group.Id);
        await session.Storage.SaveKeePassEntryNavigationAsync(entry.Id, entry.Id);

        string destination = System.IO.Path.Combine(scratch.Path, "uuid.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic export password");
        using (var exported = new KdbxDatabase(destination, "Synthetic export password"))
        {
            exported.Open();
            Assert.Equal(groupKeePassUuid, exported.FindGroup("UUID fixture")!.Uuid);
            Assert.Equal(entryKeePassUuid, exported.FindEntry("UUID entry")!.Uuid);
            Assert.Equal(entryKeePassUuid, exported.FindGroup("UUID fixture")!.LastTopVisibleEntryUuid);
            Assert.Equal(groupKeePassUuid, exported.Metadata.LastSelectedGroupUuid);
            Assert.Equal(entryKeePassUuid, exported.Metadata.LastSelectedEntryUuid);
        }

        using var plan = await KdbxImportService.ReadAsync(destination, "Synthetic export password");
        Assert.Equal(entryKeePassUuid, plan.Entries.Single(entry => entry.Title == "UUID entry").KeePassUuid);
        Assert.Equal(groupKeePassUuid, plan.Groups.Single(group => group.Path[^1] == "UUID fixture").SourceKeePassUuid);
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedKeePassUuids");
        Assert.Contains("KdbxPreservedKeePassUuids", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupNavigation", plan.Report.PreservedData);

        string importedPath = System.IO.Path.Combine(scratch.Path, "imported.kpd");
        using var destinationMaster = new MasterKey("Synthetic imported UUID test");
        await using var importedSession = (await KdbxImportService.CreateNewVaultAsync(plan, importedPath,
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin")).Session;
        var importedGroups = await importedSession.Storage.LoadAllGroupsAsync(importedSession.Crypto);
        Assert.Equal(groupKeePassUuid, importedGroups.Single(group => group.Name == "UUID fixture").KeePassUuid);
        var importedEntries = await importedSession.Storage.LoadEntriesAsync(null, importedSession.Crypto);
        try
        {
            PwEntry importedEntry = importedEntries.Single(entry => entry.Title == "UUID entry");
            Assert.Equal(entryKeePassUuid, importedEntry.KeePassUuid);
            var importedSnapshot = await importedSession.Storage.LoadSnapshotAsync(importedSession.Crypto);
            Assert.Equal(importedEntry.Id, importedSnapshot.Groups.Single(group => group.Name == "UUID fixture").KeePassLastTopVisibleEntryId);
        }
        finally { foreach (var importedEntry in importedEntries) importedEntry.ClearSecrets(); }
    }

    [Fact]
    public void DeletedObjectValidationRejectsEmptyAndDuplicateTombstones()
    {
        var uuid = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var valid = new KeePassDeletedObject { Uuid = uuid, DeletedAt = DateTime.UtcNow };
        Assert.Throws<ArgumentException>(() => VaultMetadata.ValidateKeePassDeletedObjects(
            [valid, new KeePassDeletedObject { Uuid = uuid, DeletedAt = DateTime.UtcNow }]));
        Assert.Throws<ArgumentException>(() => VaultMetadata.ValidateKeePassDeletedObjects(
            [new KeePassDeletedObject { Uuid = Guid.Empty, DeletedAt = DateTime.UtcNow }]));
    }

    [Fact]
    public async Task KdbxBoundaryPreservesPublicCustomDataThroughFormat2RoundTrip()
    {
        byte[] publicCustomData = CreatePublicCustomDataFixture();
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic public custom data test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, publicCustomData: publicCustomData);

        string destination = System.IO.Path.Combine(scratch.Path, "public-custom-data.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic export password");
        using (var exported = new KdbxDatabase(destination, "Synthetic export password"))
        {
            exported.Open();
            Assert.Equal(publicCustomData, exported.PublicCustomData);
        }
        string kdbx3Destination = System.IO.Path.Combine(scratch.Path, "public-custom-data-v3.kdbx");
        await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.ExportKdbxAsync(kdbx3Destination, session.Crypto,
            "Synthetic export password", options: new KdbxExportOptions { Format = KdbxFormat.Kdbx3 }));
        Assert.False(File.Exists(kdbx3Destination));

        using var plan = await KdbxImportService.ReadAsync(destination, "Synthetic export password");
        Assert.Equal(publicCustomData, plan.PublicCustomData);
        Assert.Contains("KdbxPreservedPublicCustomData", plan.Report.PreservedData);

        string importedPath = System.IO.Path.Combine(scratch.Path, "imported.kpd");
        using var destinationMaster = new MasterKey("Synthetic imported public custom data test");
        await using var importedSession = (await KdbxImportService.CreateNewVaultAsync(plan, importedPath,
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin")).Session;
        Assert.Equal(publicCustomData, importedSession.Metadata.KeePassPublicCustomData);
    }

    [Fact]
    public async Task Kdbx41QualityAndPreviousParentRoundTripPreserveMetadataCustomDataTimestamp()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic KDBX 4.1 residual property test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        const string metadataKey = "com.example.metadata.modified";
        const string unchangedMetadataKey = "com.example.metadata.unchanged";
        const string removedMetadataKey = "com.example.metadata.removed";
        const string groupKey = "com.example.group.data";
        const string entryKey = "com.example.entry.data";
        var oldTime = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var metadataTimes = new Dictionary<string, DateTime>(StringComparer.Ordinal)
        {
            [metadataKey] = oldTime,
            [unchangedMetadataKey] = oldTime,
            [removedMetadataKey] = oldTime
        };
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null,
            customData: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [metadataKey] = "metadata before",
                [unchangedMetadataKey] = "stable value",
                [removedMetadataKey] = "removed value"
            },
            customDataModificationTimes: metadataTimes);
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null,
            customData: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [metadataKey] = "metadata after",
                [unchangedMetadataKey] = "stable value"
            });

        var general = (await session.Storage.LoadAllGroupsAsync(session.Crypto)).Single(group => group.Name == "General");
        Guid previousParentUuid = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var group = new PwGroup
        {
            ParentId = general.Id,
            Name = "KDBX 4.1 residual group",
            KeePassUuid = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            KeePassPreviousParentGroupUuid = previousParentUuid
        };
        group.CustomData[groupKey] = "group value";
        await session.Storage.SaveGroupAsync(group, session.Crypto);

        var entry = new PwEntry
        {
            GroupId = group.Id,
            Title = "KDBX 4.1 residual entry",
            Password = "synthetic-residual-password",
            KeePassUuid = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            KeePassPreviousParentGroupUuid = previousParentUuid,
            KeePassQualityCheck = false
        };
        entry.CustomData[entryKey] = "entry value";
        entry.History.Add(entry.CreateHistorySnapshot());
        await session.Storage.SaveEntryAsync(entry, session.Crypto);
        entry.ClearSecrets();

        var loadedEntries = await session.Storage.LoadEntriesAsync(group.Id, session.Crypto);
        try
        {
            PwEntry loaded = Assert.Single(loadedEntries);
            Assert.Equal("entry value", loaded.CustomData[entryKey]);
        }
        finally { foreach (PwEntry loaded in loadedEntries) loaded.ClearSecrets(); }

        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        DateTime changedMetadataTime;
        try
        {
            changedMetadataTime = snapshot.Metadata.KeePassCustomDataModificationTimes![metadataKey];
            Assert.True(changedMetadataTime > oldTime);
            Assert.Equal(oldTime, snapshot.Metadata.KeePassCustomDataModificationTimes[unchangedMetadataKey]);
            Assert.False(snapshot.Metadata.KeePassCustomData.ContainsKey(removedMetadataKey));
            Assert.False(snapshot.Metadata.KeePassCustomDataModificationTimes.ContainsKey(removedMetadataKey));
            PwEntry storedEntry = Assert.Single(snapshot.Entries);
            Assert.Equal("group value", snapshot.Groups.Single(item => item.Id == group.Id).CustomData[groupKey]);
            Assert.Equal("entry value", storedEntry.CustomData[entryKey]);
            PwEntry historySnapshot = EntrySerialization.Deserialize(storedEntry.History[0].SnapshotJson);
            try
            {
                Assert.Equal(false, historySnapshot.KeePassQualityCheck);
                Assert.Equal("entry value", historySnapshot.CustomData[entryKey]);
            }
            finally { historySnapshot.ClearSecrets(); }
        }
        finally { foreach (PwEntry stored in snapshot.Entries) stored.ClearSecrets(); }

        string destination = System.IO.Path.Combine(scratch.Path, "residual-properties.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic export password");
        using (var exported = new KdbxDatabase(destination, "Synthetic export password"))
        {
            exported.Open();
            Assert.Equal("4.1", exported.Version.ToString());
            Assert.True(exported.Metadata.CustomDataModificationTimes[metadataKey] > oldTime);
            DgNet.Keepass.Group exportedGroup = exported.FindGroup("KDBX 4.1 residual group")!;
            Assert.Equal(previousParentUuid, exportedGroup.PreviousParentGroupUuid);
            Assert.Equal("group value", exportedGroup.CustomData[groupKey]);
            DgNet.Keepass.Entry exportedEntry = exported.FindEntry("KDBX 4.1 residual entry")!;
            Assert.Equal(previousParentUuid, exportedEntry.PreviousParentGroupUuid);
            Assert.False(exportedEntry.QualityCheck);
            Assert.Equal("entry value", exportedEntry.CustomData[entryKey]);
            DgNet.Keepass.Entry previous = Assert.Single(exportedEntry.History);
            Assert.Equal(previousParentUuid, previous.PreviousParentGroupUuid);
            Assert.False(previous.QualityCheck);
            Assert.Equal("entry value", previous.CustomData[entryKey]);
        }

        using var plan = await KdbxImportService.ReadAsync(destination, "Synthetic export password");
        Assert.Contains("KdbxPreservedPreviousParentGroup", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedQualityCheck", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedCustomDataModificationTimes", plan.Report.PreservedData);
        Assert.Equal(previousParentUuid, Assert.Single(plan.Entries).KeePassPreviousParentGroupUuid);
        Assert.False(Assert.Single(plan.Entries).KeePassQualityCheck);
        Assert.Equal(previousParentUuid, Assert.Single(plan.Groups, item => item.Path[^1] == group.Name)
            .PreviousParentGroupSourceKeePassUuid);
        Assert.InRange(plan.MetadataCustomDataModificationTimes[metadataKey],
            changedMetadataTime.AddTicks(-TimeSpan.TicksPerSecond), changedMetadataTime);

        string importedVaultPath = System.IO.Path.Combine(scratch.Path, "reimported.kpd");
        using var destinationMaster = new MasterKey("Synthetic imported KDBX 4.1 residual test");
        await using var importedSession = (await KdbxImportService.CreateNewVaultAsync(plan, importedVaultPath,
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin")).Session;
        var importedSnapshot = await importedSession.Storage.LoadSnapshotAsync(importedSession.Crypto);
        try
        {
            Assert.Equal(plan.MetadataCustomDataModificationTimes[metadataKey],
                importedSnapshot.Metadata.KeePassCustomDataModificationTimes![metadataKey]);
            PwGroup importedGroup = Assert.Single(importedSnapshot.Groups, item => item.Name == group.Name);
            Assert.Equal(previousParentUuid, importedGroup.KeePassPreviousParentGroupUuid);
            Assert.Equal("group value", importedGroup.CustomData[groupKey]);
            PwEntry importedEntry = Assert.Single(importedSnapshot.Entries);
            Assert.Equal(previousParentUuid, importedEntry.KeePassPreviousParentGroupUuid);
            Assert.Equal(false, importedEntry.KeePassQualityCheck);
            Assert.Equal("entry value", importedEntry.CustomData[entryKey]);
            PwEntry importedHistory = EntrySerialization.Deserialize(importedEntry.History[0].SnapshotJson);
            try
            {
                Assert.Equal(false, importedHistory.KeePassQualityCheck);
                Assert.Equal("entry value", importedHistory.CustomData[entryKey]);
            }
            finally { importedHistory.ClearSecrets(); }
        }
        finally { foreach (PwEntry importedEntry in importedSnapshot.Entries) importedEntry.ClearSecrets(); }

        string kdbx3Destination = System.IO.Path.Combine(scratch.Path, "residual-properties-v3.kdbx");
        await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.ExportKdbxAsync(kdbx3Destination,
            session.Crypto, "Synthetic export password", options: new KdbxExportOptions
            {
                Format = KdbxFormat.Kdbx3,
                Cipher = CipherAlgorithm.Aes256Cbc,
                InnerStreamAlgorithm = ProtectedStreamAlgorithm.Salsa20,
                KeyDerivation = KdbxExportKeyDerivation.Aes,
                AesKdfRounds = 1
            }));
        Assert.False(File.Exists(kdbx3Destination));

        string kdbx40Destination = System.IO.Path.Combine(scratch.Path, "residual-properties-v40.kdbx");
        await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.ExportKdbxAsync(kdbx40Destination,
            session.Crypto, "Synthetic export password", options: new KdbxExportOptions { Kdbx4MinorVersion = 0 }));
        Assert.False(File.Exists(kdbx40Destination));
    }

    [Fact]
    public async Task PreviousParentGroupAloneDoesNotForceKdbx41()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic previous parent compatibility test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        Guid previousParentUuid = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        PwGroup general = groups.Single(group => group.Name == "General");
        general.KeePassPreviousParentGroupUuid = previousParentUuid;
        await session.Storage.SaveGroupAsync(general, session.Crypto);
        var entry = new PwEntry
        {
            GroupId = general.Id,
            Title = "Previous parent only",
            KeePassPreviousParentGroupUuid = previousParentUuid
        };
        await session.Storage.SaveEntryAsync(entry, session.Crypto);
        entry.ClearSecrets();

        string destination = System.IO.Path.Combine(scratch.Path, "previous-parent-v40.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic export password",
            options: new KdbxExportOptions { Kdbx4MinorVersion = 0 });
        using var exported = new KdbxDatabase(destination, "Synthetic export password");
        exported.Open();
        Assert.Equal("4.0", exported.Version.ToString());
        Assert.Equal(previousParentUuid, exported.FindGroup("General")!.PreviousParentGroupUuid);
        Assert.Equal(previousParentUuid, exported.FindEntry("Previous parent only")!.PreviousParentGroupUuid);
    }

    [Fact]
    public async Task Kdbx40ExportRejectsMetadataCustomDataTimestampWithoutQualityCheck()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic metadata timestamp downgrade test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        const string key = "com.example.metadata.timestamp";
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null,
            customData: new Dictionary<string, string>(StringComparer.Ordinal) { [key] = "synthetic value" },
            customDataModificationTimes: new Dictionary<string, DateTime>(StringComparer.Ordinal)
            {
                [key] = new DateTime(2026, 12, 23, 10, 11, 12, DateTimeKind.Utc)
            });

        string destination = System.IO.Path.Combine(scratch.Path, "metadata-timestamp-v40.kdbx");
        await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.ExportKdbxAsync(destination,
            session.Crypto, "Synthetic export password", options: new KdbxExportOptions { Kdbx4MinorVersion = 0 }));
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task Kdbx40ExportRejects41PropertiesPresentOnlyInEntryHistory()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic historical KDBX 4.1 property test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var general = (await session.Storage.LoadAllGroupsAsync(session.Crypto)).Single(group => group.Name == "General");
        var entry = new PwEntry { GroupId = general.Id, Title = "Historical residual properties" };
        var previousQualityCheck = new PwEntry { GroupId = general.Id, Title = entry.Title, KeePassQualityCheck = false };
        entry.History.Add(previousQualityCheck.CreateHistorySnapshot());
        var previousCustomData = new PwEntry { GroupId = general.Id, Title = entry.Title };
        previousCustomData.CustomData["com.example.historical"] = "synthetic historical value";
        previousCustomData.CustomData["com.example.historical"] = "synthetic historical value";
        entry.History.Add(previousCustomData.CreateHistorySnapshot());
        await session.Storage.SaveEntryAsync(entry, session.Crypto);
        entry.ClearSecrets();
        previousQualityCheck.ClearSecrets();
        previousCustomData.ClearSecrets();

        string destination = System.IO.Path.Combine(scratch.Path, "historical-residual-v40.kdbx");
        await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.ExportKdbxAsync(destination,
            session.Crypto, "Synthetic export password", options: new KdbxExportOptions { Kdbx4MinorVersion = 0 }));
        Assert.False(File.Exists(destination));
    }

    private static byte[] CreatePublicCustomDataFixture()
    {
        using var stream = new System.IO.MemoryStream();
        using var writer = new System.IO.BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        byte[] key = Encoding.UTF8.GetBytes("Synthetic.PublicCustomData");
        byte[] value = Encoding.UTF8.GetBytes("synthetic-value");
        writer.Write((ushort)0x0100);
        writer.Write((byte)0x18);
        writer.Write((uint)key.Length);
        writer.Write(key);
        writer.Write((uint)value.Length);
        writer.Write(value);
        writer.Write((byte)0x00);
        writer.Flush();
        return stream.ToArray();
    }

    [Fact]
    public async Task KdbxBoundaryPreservesOuterHeaderCommentThroughFormat2RoundTrip()
    {
        const string headerComment = "synthetic KDBX header comment\nsecond line";
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic header comment test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, headerComment: headerComment);

        string destination = System.IO.Path.Combine(scratch.Path, "header-comment.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic export password");
        using (var exported = new KdbxDatabase(destination, "Synthetic export password"))
        {
            exported.Open();
            Assert.Equal(headerComment, exported.HeaderComment);
        }

        using var plan = await KdbxImportService.ReadAsync(destination, "Synthetic export password");
        Assert.Equal(headerComment, plan.HeaderComment);
        Assert.Contains("KdbxPreservedHeaderComment", plan.Report.PreservedData);

        string importedPath = System.IO.Path.Combine(scratch.Path, "imported.kpd");
        using var destinationMaster = new MasterKey("Synthetic imported header comment test");
        await using var importedSession = (await KdbxImportService.CreateNewVaultAsync(plan, importedPath,
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin")).Session;
        Assert.Equal(headerComment, importedSession.Metadata.KeePassHeaderComment);

        string kdbx3Path = System.IO.Path.Combine(scratch.Path, "header-comment-v3.kdbx");
        await importedSession.Storage.ExportKdbxAsync(kdbx3Path, importedSession.Crypto, "Synthetic export password",
            options: new KdbxExportOptions
            {
                Format = KdbxFormat.Kdbx3,
                Cipher = CipherAlgorithm.Aes256Cbc,
                InnerStreamAlgorithm = ProtectedStreamAlgorithm.Salsa20,
                KeyDerivation = KdbxExportKeyDerivation.Aes,
                AesKdfRounds = 1
            });
        using var exportedV3 = new KdbxDatabase(kdbx3Path, "Synthetic export password");
        exportedV3.Open();
        Assert.Equal(headerComment, exportedV3.HeaderComment);
    }

    [Fact]
    public async Task KdbxRoundTripPreservesDeletedObjectTombstones()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic deleted object test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var tombstones = new[]
        {
            new KeePassDeletedObject { Uuid = Guid.Parse("11111111-1111-1111-1111-111111111111"), DeletedAt = new DateTime(2026, 12, 24, 10, 11, 12, DateTimeKind.Utc) },
            new KeePassDeletedObject { Uuid = Guid.Parse("22222222-2222-2222-2222-222222222222"), DeletedAt = new DateTime(2026, 12, 24, 10, 12, 13, DateTimeKind.Utc) }
        };
        session.Metadata.KeePassDeletedObjects = tombstones.ToList();
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, deletedObjects: tombstones);

        string destination = System.IO.Path.Combine(scratch.Path, "deleted-objects.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic export password");
        using (var exported = new KdbxDatabase(destination, "Synthetic export password"))
        {
            exported.Open();
            Assert.Equal(tombstones.Select(item => item.Uuid), exported.Metadata.DeletedObjects.Select(item => item.Uuid));
            Assert.Equal(tombstones.Select(item => item.DeletedAt), exported.Metadata.DeletedObjects.Select(item => item.DeletionTime));
        }

        using var plan = await KdbxImportService.ReadAsync(destination, "Synthetic export password");
        Assert.Equal(tombstones.Select(item => item.Uuid), plan.DeletedObjects.Select(item => item.Uuid));
        Assert.Contains("KdbxPreservedDeletedObjects", plan.Report.PreservedData);
    }

    [Theory]
    [InlineData("3.1")]
    [InlineData("4.0")]
    [InlineData("4.1")]
    public async Task KdbxProfilesPreserveOtpReferencesAndDeletedObjectsAndKdbx41CustomIcons(string profile)
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic KDBX interoperability test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        PwGroup general = (await session.Storage.LoadAllGroupsAsync(session.Crypto)).Single(group => group.Name == "General");
        PwCustomIcon? icon = profile == "4.1" ? new PwCustomIcon
        {
            Name = "Synthetic interoperability icon",
            Data = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")
        } : null;
        if (icon is not null)
        {
            await session.Storage.SaveCustomIconsAsync([icon]);
            session.Metadata.CustomIcons.Add(icon.DeepClone());
            general.CustomIconUuid = icon.Uuid;
        }
        general.EnableAutoType = true;
        general.DefaultAutoTypeSequence = "{USERNAME}{ENTER}";
        await session.Storage.SaveGroupAsync(general, session.Crypto);

        var entry = new PwEntry
        {
            GroupId = general.Id,
            Title = "Synthetic KDBX interoperability entry",
            UserName = "synthetic-user",
            Password = "synthetic-password",
            AutoTypeEnabled = false,
            CustomIconUuid = icon?.Uuid ?? Guid.Empty
        };
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", IsProtected = true });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Period", Value = "30" });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Length", Value = "6" });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Algorithm", Value = "HMAC-SHA-1" });
        entry.CustomFields.Add(new PwCustomField
        {
            Key = "reference-template",
            Value = "{REF:U@T:Synthetic KDBX interoperability entry}"
        });
        try { await session.Storage.SaveEntryAsync(entry, session.Crypto); }
        finally { entry.ClearSecrets(); }
        var tombstone = new KeePassDeletedObject
        {
            Uuid = Guid.Parse("33333333-3333-3333-3333-333333333333"),
            DeletedAt = new DateTime(2026, 12, 24, 10, 13, 14, DateTimeKind.Utc)
        };
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, deletedObjects: [tombstone]);

        KdbxExportOptions? options = profile switch
        {
            "3.1" => new KdbxExportOptions
            {
                Format = KdbxFormat.Kdbx3,
                Cipher = CipherAlgorithm.Aes256Cbc,
                InnerStreamAlgorithm = ProtectedStreamAlgorithm.Salsa20,
                KeyDerivation = KdbxExportKeyDerivation.Aes,
                AesKdfRounds = 1
            },
            "4.0" => new KdbxExportOptions { Kdbx4MinorVersion = 0 },
            _ => null
        };
        string destination = System.IO.Path.Combine(scratch.Path, $"interop-{profile}.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic export password", options: options);

        using var plan = await KdbxImportService.ReadAsync(destination, "Synthetic export password");
        Assert.Equal(profile, plan.Report.FormatVersion);
        Assert.Equal(tombstone.Uuid, Assert.Single(plan.DeletedObjects).Uuid);
        PwEntry planned = Assert.Single(plan.Entries);
        Assert.Equal(icon?.Uuid ?? Guid.Empty, planned.CustomIconUuid);
        if (icon is null) Assert.Empty(plan.CustomIcons);
        else Assert.Equal(icon.Uuid, Assert.Single(plan.CustomIcons).Uuid);
        Assert.Equal("{REF:U@T:Synthetic KDBX interoperability entry}",
            Assert.Single(planned.CustomFields, field => field.Key == "reference-template").Value);
        Assert.True(Assert.Single(planned.CustomFields, field => field.Key == "TimeOtp-Secret-Base32").IsProtected);
        Assert.Equal("287082", TimeOtpService.Generate(planned, DateTimeOffset.FromUnixTimeSeconds(59)).Value);

        using var destinationMaster = new MasterKey("Synthetic reimport destination key");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, System.IO.Path.Combine(scratch.Path, "reimported.kpd"),
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var importedSession = created.Session;
        Assert.Equal(tombstone.Uuid, Assert.Single(importedSession.Metadata.KeePassDeletedObjects).Uuid);
        var snapshot = await importedSession.Storage.LoadSnapshotAsync(importedSession.Crypto);
        try
        {
            PwEntry imported = Assert.Single(snapshot.Entries);
            Assert.Equal(icon?.Uuid ?? Guid.Empty, imported.CustomIconUuid);
            if (icon is null) Assert.Empty(snapshot.Metadata.CustomIcons);
            else Assert.Equal(icon.Uuid, Assert.Single(snapshot.Metadata.CustomIcons).Uuid);
            Assert.Equal("287082", TimeOtpService.Generate(imported, DateTimeOffset.FromUnixTimeSeconds(59)).Value);
            Assert.Equal("{USERNAME}{ENTER}", await importedSession.Storage.LoadInheritedAutoTypeSequenceAsync(
                imported.GroupId, importedSession.Crypto));
            Assert.Equal("{REF:U@T:Synthetic KDBX interoperability entry}",
                Assert.Single(imported.CustomFields, field => field.Key == "reference-template").Value);
        }
        finally
        {
            foreach (PwEntry item in snapshot.Entries) item.ClearSecrets();
            foreach (PwGroup group in snapshot.Groups) group.ClearNotes();
            foreach (PwCustomIcon item in snapshot.Metadata.CustomIcons) item.Clear();
        }
    }

    [Fact]
    public async Task SchemeOverridesUseBaseComponentsAndRespectEntryPrecedence()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic scheme override test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var entry = new PwEntry { GroupId = groups.Single(group => group.Name == "General").Id,
            Title = "Synthetic", Url = "custom://example.invalid/path", Password = "synthetic" };
        const string rules = "custom = https://proxy.invalid/{BASE:HOST}?path={BASE:PATH}&value={PASSWORD}";
        try
        {
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            var global = await session.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision, session.Crypto, schemeOverrides: rules);
            Assert.True(global.IsOverride);
            Assert.Equal("https://proxy.invalid/example.invalid?path=/path&value=synthetic", global.Uri.AbsoluteUri);
            entry.OverrideUrl = "https://entry.invalid/{URL:HOST}";
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            var specific = await session.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision, session.Crypto, schemeOverrides: rules);
            Assert.Equal("https://entry.invalid/example.invalid", specific.Uri.AbsoluteUri);
            entry.OverrideUrl = "";
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision,
                session.Crypto, schemeOverrides: "custom = cmd://program"));
            Assert.False(session.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task UrlLaunchResolvesReferencesAndGroupContextInTheAuthenticatedSnapshot()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic URL projection test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var entry = new PwEntry { GroupId = groups.Single(group => group.Name == "General").Id,
            Title = "Synthetic URL", Password = "synthetic-secret", OverrideUrl = "https://example.invalid/?value={PASSWORD}" };
        var target = new PwEntry { GroupId = entry.GroupId, Title = "Other", UserName = "target" };
        try
        {
            var group = groups.Single(item => item.Id == entry.GroupId);
            group.Notes = "groupnote";
            await session.Storage.SaveGroupAsync(group, session.Crypto);
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            await session.Storage.SaveEntryAsync(target, session.Crypto);
            var sensitive = await session.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision, session.Crypto);
            Assert.True(sensitive.IsOverride);
            Assert.Equal("https://example.invalid/?value=synthetic-secret", sensitive.Uri.AbsoluteUri);
            long oldRevision = entry.Revision;
            entry.OverrideUrl = "https://example.invalid/{GROUP}/{GROUP_NOTES}/{REF:U@T:Other}";
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            var resolved = await session.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision, session.Crypto);
            Assert.Equal("https://example.invalid/General/groupnote/target", resolved.Uri.AbsoluteUri);
            await Assert.ThrowsAsync<VaultConflictException>(() => session.Storage.ResolveEntryUrlAsync(entry.Id, oldRevision, session.Crypto));
            entry.Notes = new string('x', 5000);
            entry.OverrideUrl = "https://example.invalid/{NOTES}";
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            await Assert.ThrowsAsync<ArgumentException>(() => session.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision, session.Crypto));
            Assert.False(session.Storage.IsReadOnly);
            entry.OverrideUrl = "https://example.invalid/{REF:U@T:Missing}";
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            await Assert.ThrowsAsync<AutoTypeReferenceException>(() => session.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision, session.Crypto));
            Assert.False(session.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); target.ClearSecrets(); }
    }

    [Fact]
    public async Task ExportsInheritedSequencesWithoutChangingLegacyEntrySyntax()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic inherited sequence test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var parent = groups.Single(group => group.Name == "General");
        parent.DefaultAutoTypeSequence = "{USERNAME}+^%~{ENTER}";
        await session.Storage.SaveGroupAsync(parent, session.Crypto);
        var child = new PwGroup { ParentId = parent.Id, Name = "Inherited" };
        await session.Storage.SaveGroupAsync(child, session.Crypto);
        var cases = new[]
        {
            (Title: "Legacy", Modifiers: false, Alias: false, Expected: "{USERNAME}{+}{^}{%}{~}{ENTER}"),
            (Title: "Modifiers", Modifiers: true, Alias: false, Expected: "{USERNAME}+^%{~}{ENTER}"),
            (Title: "Alias", Modifiers: false, Alias: true, Expected: "{USERNAME}{+}{^}{%}~{ENTER}"),
            (Title: "KeePass", Modifiers: true, Alias: true, Expected: "")
        };
        foreach (var item in cases)
        {
            var entry = new PwEntry { GroupId = child.Id, Title = item.Title,
                AutoTypeUseKeePassModifiers = item.Modifiers, AutoTypeUseKeePassEnterAlias = item.Alias };
            entry.History.Add(entry.CreateHistorySnapshot());
            try { await session.Storage.SaveEntryAsync(entry, session.Crypto); }
            finally { entry.ClearSecrets(); }
        }

        string kdbxPath = System.IO.Path.Combine(scratch.Path, "export.kdbx");
        string xmlPath = System.IO.Path.Combine(scratch.Path, "export.xml");
        await session.Storage.ExportKdbxAsync(kdbxPath, session.Crypto, "Synthetic export password");
        await session.Storage.ExportKeePassXmlAsync(xmlPath, session.Crypto);
        using var database = new KdbxDatabase(kdbxPath, "Synthetic export password");
        database.Open();
        var xml = System.Xml.Linq.XDocument.Load(xmlPath);
        Assert.Equal(parent.DefaultAutoTypeSequence, database.FindGroup("General")!.DefaultAutoTypeSequence);
        foreach (var item in cases)
        {
            var exported = database.FindEntry(item.Title)!;
            Assert.Equal(item.Expected, exported.AutoType.DefaultSequence);
            Assert.Equal(item.Expected, Assert.Single(exported.History).AutoType.DefaultSequence);
            var xmlEntry = xml.Descendants("Entry").Single(e => e.Element("String")?.Element("Value")?.Value == item.Title &&
                e.Element("History") != null);
            Assert.Equal(item.Expected, xmlEntry.Element("AutoType")!.Element("DefaultSequence")!.Value);
            Assert.Equal(item.Expected, xmlEntry.Element("History")!.Element("Entry")!.Element("AutoType")!.Element("DefaultSequence")!.Value);
        }
    }

    [Fact]
    public async Task ExportsKeePassNavigationGroupsWithTheirStableGroupIds()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic navigation metadata test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var general = groups.Single(group => group.Name == "General");
        var nested = new PwGroup { ParentId = general.Id, Name = "Navigation target", IconIndex = 17, IsExpanded = false };
        await session.Storage.SaveGroupAsync(nested, session.Crypto);
        var entry = new PwEntry { GroupId = general.Id, Title = "Navigation entry", Password = "synthetic-navigation-secret" };
        try
        {
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            await session.Storage.SaveKeePassNavigationAsync(nested.Id, general.Id);
            await session.Storage.SaveKeePassEntryNavigationAsync(entry.Id, entry.Id);

            string destination = System.IO.Path.Combine(scratch.Path, "navigation.kdbx");
            await session.Storage.ExportKdbxAsync(destination, session.Crypto, "Synthetic navigation export password");

            using var exported = new KdbxDatabase(destination, "Synthetic navigation export password");
            exported.Open();
            Assert.Equal(nested.Id, exported.Metadata.LastSelectedGroupUuid);
            Assert.Equal(general.Id, exported.Metadata.LastTopVisibleGroupUuid);
            Assert.Equal(17, exported.FindGroup("Navigation target")!.IconId);
            Assert.False(exported.FindGroup("Navigation target")!.IsExpanded);
            Assert.Equal(entry.Id, exported.Metadata.LastSelectedEntryUuid);
            Assert.Equal(entry.Id, exported.Metadata.LastTopVisibleEntryUuid);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task RejectsInvalidEntryCustomDataBeforeKdbxOutput()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic invalid CustomData test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var entry = new PwEntry
        {
            GroupId = (await session.Storage.LoadAllGroupsAsync(session.Crypto)).Single(group => group.Name == "General").Id,
            Title = "CustomData validation"
        };
        entry.CustomData["invalid\nkey"] = "synthetic value";
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.SaveEntryAsync(entry, session.Crypto));
            var invalidGroup = new PwGroup { ParentId = entry.GroupId, Name = "Invalid group" };
            invalidGroup.CustomData["invalid\nkey"] = "synthetic value";
            await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.SaveGroupAsync(invalidGroup, session.Crypto));
            await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.SaveKeePassDatabaseProvenanceAsync(
                "x", null, null, customData: new Dictionary<string, string> { ["invalid\nkey"] = "synthetic value" }));
            Assert.False(session.Storage.IsReadOnly);
            Assert.False(File.Exists(System.IO.Path.Combine(scratch.Path, "invalid.kdbx")));
        }
        finally { entry.ClearSecrets(); }
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-kdbx-export-" + Guid.NewGuid().ToString("N"));
        public Scratch() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            string root = System.IO.Path.GetFullPath(Path);
            if (!root.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(root).StartsWith("SQLitePass-kdbx-export-", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing to remove an unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void UsesTheKeePassArgon2idKdfIdentifier()
    {
        Assert.Equal(new Guid("9e298b19-56db-4773-b23d-fc3ec6f0a1e6"), Argon2Kdf.Argon2idUuid);
    }

    [Fact]
    public async Task ExportsKdbx31WithAesKdfAndKeePassCompatibleProtectedStream()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("SQLitePass KDBX 3 export source");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var entry = new PwEntry { GroupId = groups.Single(group => group.Name == "General").Id,
            Title = "KDBX 3 export", Password = "synthetic-kdbx3-secret" };
        entry.Attachments.Add(new PwAttachment { FileName = "protected.bin", Data = [0x00, 0x11, 0xFF], IsProtected = true });
        entry.Attachments.Add(new PwAttachment { FileName = "plain.bin", Data = [0x22, 0x33, 0x44] });
        try { await session.Storage.SaveEntryAsync(entry, session.Crypto); }
        finally { entry.ClearSecrets(); }

        string destination = System.IO.Path.Combine(scratch.Path, "export-v3.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "KDBX 3 export password",
            options: new KdbxExportOptions
            {
                Format = KdbxFormat.Kdbx3,
                Cipher = CipherAlgorithm.Aes256Cbc,
                InnerStreamAlgorithm = ProtectedStreamAlgorithm.Salsa20,
                KeyDerivation = KdbxExportKeyDerivation.Aes,
                AesKdfRounds = 1
            });

        using var exported = new KdbxDatabase(destination, "KDBX 3 export password");
        exported.Open();
        Assert.Equal("3.1", exported.Version.ToString());
        var exportedEntry = exported.FindEntry("KDBX 3 export")!;
        Assert.Equal("synthetic-kdbx3-secret", exportedEntry.Password);
        Assert.Equal(new byte[] { 0x00, 0x11, 0xFF }, exportedEntry.Binaries.Single(binary => binary.Name == "protected.bin").Data);
        Assert.True(exportedEntry.Binaries.Single(binary => binary.Name == "protected.bin").IsProtected);
        Assert.Equal(new byte[] { 0x22, 0x33, 0x44 }, exportedEntry.Binaries.Single(binary => binary.Name == "plain.bin").Data);
        Assert.False(exportedEntry.Binaries.Single(binary => binary.Name == "plain.bin").IsProtected);
        using var imported = await KdbxImportService.ReadAsync(destination, "KDBX 3 export password");
        var importedEntry = Assert.Single(imported.Entries);
        Assert.Equal("KDBX 3 export", importedEntry.Title);
        Assert.True(importedEntry.Attachments.Single(attachment => attachment.FileName == "protected.bin").IsProtected);
        Assert.False(importedEntry.Attachments.Single(attachment => attachment.FileName == "plain.bin").IsProtected);
        Assert.DoesNotContain(imported.Report.UnsupportedData,
            item => item.TextKey.Contains("Kdf", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void RejectsUnsafeOrIncompatibleKdbxExportProfiles()
    {
        Assert.Throws<InvalidDataException>(() => new KdbxExportOptions
        {
            Format = KdbxFormat.Kdbx3,
            KeyDerivation = KdbxExportKeyDerivation.Argon2id
        }.Validate());
        Assert.Throws<InvalidDataException>(() => new KdbxExportOptions
        {
            KeyDerivation = KdbxExportKeyDerivation.Aes,
            AesKdfRounds = 20_000_001
        }.Validate());
        Assert.Throws<InvalidDataException>(() => new KdbxExportOptions
        {
            Argon2MemoryKib = 1
        }.Validate());
    }

    [Fact]
    public async Task RejectsOversizedEncryptedSnapshotBeforeLoadingItsEntries()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("SQLitePass bounded export read source");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "bounded.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            session.Storage.LoadSnapshotForExportAsync(session.Crypto, maximumEncryptedPayloadBytes: 0));
    }

    [Fact]
    public async Task RejectsMalformedEntryColorsWithoutChangingVaultState()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic malformed color test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "colors.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var entry = new PwEntry
        {
            GroupId = groups.Single(group => group.Name == "General").Id,
            Title = "Malformed color",
            ForegroundColor = "#12345Z"
        };

        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.SaveEntryAsync(entry, session.Crypto));
            Assert.False(session.Storage.IsReadOnly);
            Assert.Empty(await session.Storage.LoadEntriesAsync(null, session.Crypto));
            entry.ForegroundColor = string.Empty;
            entry.UsageCount = -1;
            await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.SaveEntryAsync(entry, session.Crypto));
            Assert.False(session.Storage.IsReadOnly);
            Assert.Empty(await session.Storage.LoadEntriesAsync(null, session.Crypto));
            entry.UsageCount = 0;
            entry.StandardFieldProtection = (PwStandardFieldProtection)32;
            await Assert.ThrowsAsync<InvalidDataException>(() => session.Storage.SaveEntryAsync(entry, session.Crypto));
            Assert.False(session.Storage.IsReadOnly);
            Assert.Empty(await session.Storage.LoadEntriesAsync(null, session.Crypto));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                session.Storage.SaveKeePassMemoryProtectionAsync((PwStandardFieldProtection)32));
            Assert.False(session.Storage.IsReadOnly);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                session.Storage.SaveKeePassDatabaseProvenanceAsync("x", null, -2));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                session.Storage.SaveKeePassDatabaseProvenanceAsync("x", null, null, masterKeyChangeForce: -2));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                session.Storage.SaveKeePassDatabaseProvenanceAsync("x", null, null, maintenanceHistoryDays: -1));
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                session.Storage.SaveKeePassDatabaseProvenanceAsync("x", null, null, databaseColor: "#12345Z"));
            Assert.False(session.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task ExportsAnEmptyVaultWithItsRootAndRecycleBin()
    {
        using var scratch = new Scratch();
        string vaultPath = System.IO.Path.Combine(scratch.Path, "empty.kpd");
        using var master = new MasterKey("SQLitePass empty KDBX export source");
        await using var session = await VaultSession.CreateAsync(vaultPath, master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        string destination = System.IO.Path.Combine(scratch.Path, "empty.kdbx");

        await session.Storage.ExportKdbxAsync(destination, session.Crypto, "empty KDBX export password");

        using var exported = new KdbxDatabase(destination, "empty KDBX export password");
        exported.Open();
        Assert.Equal("4.1", exported.Version.ToString());
        Assert.Empty(exported.RootGroup.Entries);
        Assert.Equal(2, exported.RootGroup.Groups.Count);
        Assert.True(exported.Metadata.RecycleBinEnabled);

        await session.Storage.SaveKeePassRecycleBinEnabledAsync(false);
        session.Metadata.KeePassRecycleBinEnabled = false;
        string disabledDestination = System.IO.Path.Combine(scratch.Path, "empty-disabled.kdbx");
        await session.Storage.ExportKdbxAsync(disabledDestination, session.Crypto, "empty KDBX export password");
        using var disabled = new KdbxDatabase(disabledDestination, "empty KDBX export password");
        disabled.Open();
        Assert.False(disabled.Metadata.RecycleBinEnabled);
        Assert.Equal(Guid.Empty, disabled.Metadata.RecycleBinUuid);
    }

    [Fact]
    public async Task ExportsEncryptedKdbx41WithGroupsAttachmentsHistoryAndRecycleBin()
    {
        using var scratch = new Scratch();
        string vaultPath = System.IO.Path.Combine(scratch.Path, "vault.kpd");
        const string vaultPassword = "SQLitePass synthetic export source";
        const string exportPassword = "KDBX synthetic export password";
        using var vaultMaster = new MasterKey(vaultPassword);
        await using var session = await VaultSession.CreateAsync(vaultPath, vaultMaster,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await session.Storage.SaveHistoryRetentionAsync(historyMaxItems: 100,
            historyMaxSize: 8L * 1024 * 1024 + 123, crypto: session.Crypto);
        await session.Storage.SaveDefaultUserNameAsync("synthetic-default-user");
        session.Metadata.DefaultUserName = "synthetic-default-user";
        await session.Storage.SaveDescriptionAsync("Synthetic KeePass database description Ω");
        session.Metadata.Description = "Synthetic KeePass database description Ω";
        await session.Storage.SaveVaultNameAsync("Synthetic KeePass database name Ω");
        session.Metadata.VaultName = "Synthetic KeePass database name Ω";
        await session.Storage.SaveKeePassMemoryProtectionAsync(
            PwStandardFieldProtection.Title | PwStandardFieldProtection.Password | PwStandardFieldProtection.Url);
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(
            "SQLitePass synthetic export", new DateTime(2026, 12, 22, 14, 30, 0, DateTimeKind.Utc), 4,
            masterKeyChangeForce: -1,
            defaultUserNameChanged: new DateTime(2026, 12, 22, 14, 31, 0, DateTimeKind.Utc),
            recycleBinChanged: new DateTime(2026, 12, 22, 14, 32, 0, DateTimeKind.Utc),
            entryTemplatesGroupChanged: new DateTime(2026, 12, 22, 14, 33, 0, DateTimeKind.Utc),
            maintenanceHistoryDays: 42, databaseColor: "#334455",
            databaseNameChanged: new DateTime(2026, 12, 22, 14, 34, 0, DateTimeKind.Utc),
            databaseDescriptionChanged: new DateTime(2026, 12, 22, 14, 35, 0, DateTimeKind.Utc),
            settingsChanged: new DateTime(2026, 12, 22, 14, 36, 0, DateTimeKind.Utc),
            customData: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["com.example.metadata"] = "synthetic exported metadata custom value"
            });

        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var general = groups.Single(group => group.Name == "General");
        var root = groups.Single(group => group.IsRoot);
        root.Notes = "synthetic exported root notes";
        root.Tags = "root;export";
        root.CustomData["com.example.root"] = "synthetic exported root custom value";
        root.EnableSearching = false;
        root.CreatedAt = new DateTime(2026, 12, 17, 7, 14, 0, DateTimeKind.Utc);
        root.UpdatedAt = new DateTime(2026, 12, 18, 8, 14, 0, DateTimeKind.Utc);
        root.LastAccessAt = new DateTime(2026, 12, 19, 9, 14, 0, DateTimeKind.Utc);
        root.ExpiryDate = new DateTime(2027, 12, 18, 8, 14, 0, DateTimeKind.Utc);
        root.UsageCount = 17;
        root.LocationChangedAt = new DateTime(2026, 12, 19, 10, 14, 0, DateTimeKind.Utc);
        await session.Storage.SaveGroupAsync(root, session.Crypto, preserveUpdatedAt: true);
        var recycleBin = groups.Single(group => group.IsRecycleBin);
        recycleBin.Notes = "synthetic exported recycle notes";
        await session.Storage.SaveGroupAsync(recycleBin, session.Crypto);
        var nested = new PwGroup { ParentId = general.Id, Name = "Accounts Ω", IconIndex = 42, SortOrder = 3,
            DefaultAutoTypeSequence = "{USERNAME}{ENTER}", EnableAutoType = false, EnableSearching = true,
            Notes = "synthetic exported group notes", Tags = "accounts;export",
            CreatedAt = new DateTime(2026, 12, 18, 8, 15, 0, DateTimeKind.Utc),
            LastAccessAt = new DateTime(2026, 12, 19, 10, 21, 0, DateTimeKind.Utc),
            ExpiryDate = new DateTime(2027, 12, 19, 9, 20, 0, DateTimeKind.Utc),
            UsageCount = 11,
            LocationChangedAt = new DateTime(2026, 12, 19, 11, 22, 0, DateTimeKind.Utc) };
        nested.CustomData["com.example.group"] = "synthetic exported group custom value";
        var customIcon = new PwCustomIcon { Name = "Synthetic export icon", Data = [0x89, 0x50, 0x4E, 0x47] };
        await session.Storage.SaveCustomIconsAsync([customIcon]);
        session.Metadata.CustomIcons.Add(customIcon.DeepClone());
        nested.CustomIconUuid = customIcon.Uuid;
        await session.Storage.SaveGroupAsync(nested, session.Crypto);

        var current = new PwEntry
        {
            GroupId = nested.Id,
            Title = "KeePass export Ω",
            UserName = "synthetic-user",
            Password = "synthetic-secret",
            Url = "https://example.invalid/export",
            OverrideUrl = "https://alternate.invalid/{URL:HOST}",
            Notes = "Encrypted KDBX export fixture",
            Tags = "synthetic;roundtrip",
            ForegroundColor = "#102030",
            BackgroundColor = "#E0D0C0",
            UsageCount = 7,
            LocationChangedAt = new DateTime(2026, 12, 20, 10, 30, 0, DateTimeKind.Utc),
            StandardFieldProtection = PwStandardFieldProtection.Title | PwStandardFieldProtection.UserName |
                PwStandardFieldProtection.Url,
            CustomIconUuid = customIcon.Uuid,
            IconIndex = 4,
            AutoTypeSequence = "{USERNAME}{TAB}+~{S:pin}{TAB}{PASSWORD}{ENTER}",
            AutoTypeDataTransferObfuscation = 1
        };
        current.CustomFields.Add(new PwCustomField { Key = "pin", Value = "123456", IsProtected = true });
        current.AutoTypeAssociations.Add(new() { Window = "Sign in*Browser", Sequence = "{PASSWORD}{ENTER}" });
        current.Attachments.Add(new PwAttachment { FileName = "fixture-protected.bin", Data = [0x00, 0x11, 0x22, 0xFF], FileSize = 4, IsProtected = true });
        current.Attachments.Add(new PwAttachment { FileName = "fixture-plain.bin", Data = [0x00, 0x11, 0x22, 0xFF], FileSize = 4 });
        for (int index = 0; index < 55; index++)
        {
            current.Title = $"KeePass export history {index}";
            current.History.Add(current.CreateHistorySnapshot());
        }
        current.Title = "KeePass export Ω";
        try { await session.Storage.SaveEntryAsync(current, session.Crypto); }
        finally { current.ClearSecrets(); }

        var deleted = new PwEntry { GroupId = recycleBin.Id, Title = "Recycle fixture", Password = "synthetic-deleted-secret" };
        try { await session.Storage.SaveEntryAsync(deleted, session.Crypto); }
        finally { deleted.ClearSecrets(); }

        string destination = System.IO.Path.Combine(scratch.Path, "export.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, exportPassword);
        Assert.True(File.Exists(destination));
        Assert.DoesNotContain("synthetic-secret", Encoding.Latin1.GetString(await File.ReadAllBytesAsync(destination)));

        using var exported = new KdbxDatabase(destination, exportPassword);
        exported.Open();
        Assert.Equal("4.1", exported.Version.ToString());
        Assert.Equal("Synthetic KeePass database name Ω", exported.Metadata.Name);
        Assert.Equal("synthetic exported metadata custom value", exported.Metadata.CustomData["com.example.metadata"]);
        Assert.Equal("synthetic-default-user", exported.Metadata.DefaultUserName);
        Assert.Equal(42, exported.Metadata.MaintenanceHistoryDays);
        Assert.Equal("#334455", exported.Metadata.Color);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 34, 0, DateTimeKind.Utc), exported.Metadata.DatabaseNameChanged);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 35, 0, DateTimeKind.Utc), exported.Metadata.DatabaseDescriptionChanged);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 36, 0, DateTimeKind.Utc), exported.Metadata.SettingsChanged);
        Assert.Equal("Synthetic KeePass database description Ω", exported.Metadata.Description);
        Assert.Equal("SQLitePass synthetic export", exported.Metadata.Generator);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 30, 0, DateTimeKind.Utc), exported.Metadata.MasterKeyChanged);
        Assert.Equal(4, exported.Metadata.MasterKeyChangeRec);
        Assert.Equal(-1, exported.Metadata.MasterKeyChangeForce);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 31, 0, DateTimeKind.Utc), exported.Metadata.DefaultUserNameChanged);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 32, 0, DateTimeKind.Utc), exported.Metadata.RecycleBinChanged);
        Assert.Equal(new DateTime(2026, 12, 22, 14, 33, 0, DateTimeKind.Utc), exported.Metadata.EntryTemplatesGroupChanged);
        Assert.True(exported.Metadata.ProtectTitle);
        Assert.False(exported.Metadata.ProtectUserName);
        Assert.True(exported.Metadata.ProtectPassword);
        Assert.True(exported.Metadata.ProtectUrl);
        Assert.False(exported.Metadata.ProtectNotes);
        Assert.Equal("synthetic exported root custom value", exported.RootGroup.CustomData["com.example.root"]);
        Assert.Equal("synthetic exported group custom value",
            exported.RootGroup.Groups.Single(group => group.Name == "General").Groups.Single(group => group.Name == "Accounts Ω")
                .CustomData["com.example.group"]);
        Assert.Equal(100, exported.Metadata.HistoryMaxItems);
        Assert.Equal(8L * 1024 * 1024 + 123, exported.Metadata.HistoryMaxSize);
        Assert.Equal(customIcon.Uuid, Assert.Single(exported.Metadata.CustomIcons).Uuid);
        Assert.Equal(recycleBin.Id, exported.Metadata.RecycleBinUuid);
        Assert.False(exported.RootGroup.EnableSearching);
        Assert.Equal("synthetic exported root notes", exported.RootGroup.Notes);
        Assert.Equal("root;export", exported.RootGroup.Tags);
        Assert.Equal(new DateTime(2026, 12, 17, 7, 14, 0, DateTimeKind.Utc), exported.RootGroup.Times.CreationTime);
        Assert.Equal(new DateTime(2026, 12, 18, 8, 14, 0, DateTimeKind.Utc), exported.RootGroup.Times.LastModificationTime);
        Assert.Equal(new DateTime(2026, 12, 19, 9, 14, 0, DateTimeKind.Utc), exported.RootGroup.Times.LastAccessTime);
        Assert.Equal(new DateTime(2027, 12, 18, 8, 14, 0, DateTimeKind.Utc), exported.RootGroup.Times.ExpiryTime);
        Assert.Equal(17, exported.RootGroup.Times.UsageCount);
        Assert.Equal(new DateTime(2026, 12, 19, 10, 14, 0, DateTimeKind.Utc), exported.RootGroup.Times.LocationChanged);
        Assert.Equal("synthetic exported recycle notes", exported.FindGroup("Recycle Bin")!.Notes);
        var exportedEntry = exported.FindEntry("KeePass export Ω");
        Assert.NotNull(exportedEntry);
        var validExportedEntry = exportedEntry!;
        Assert.Equal("synthetic-user", validExportedEntry.UserName);
        Assert.Equal("synthetic-secret", validExportedEntry.Password);
        Assert.Equal(1, validExportedEntry.AutoType.DataTransferObfuscation);
        Assert.Equal("https://example.invalid/export", validExportedEntry.Url);
        Assert.Equal("https://alternate.invalid/{URL:HOST}", validExportedEntry.OverrideUrl);
        Assert.Equal("Encrypted KDBX export fixture", validExportedEntry.Notes);
        Assert.Equal("synthetic;roundtrip", validExportedEntry.Tags);
        Assert.Equal("#102030", validExportedEntry.ForegroundColor);
        Assert.Equal("#E0D0C0", validExportedEntry.BackgroundColor);
        Assert.Equal(7, validExportedEntry.Times.UsageCount);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 30, 0, DateTimeKind.Utc), validExportedEntry.Times.LocationChanged);
        Assert.True(validExportedEntry.Strings["Title"].Protected);
        Assert.True(validExportedEntry.Strings["UserName"].Protected);
        Assert.False(validExportedEntry.Strings["Password"].Protected);
        Assert.True(validExportedEntry.Strings["URL"].Protected);
        Assert.False(validExportedEntry.Strings["Notes"].Protected);
        Assert.Equal(customIcon.Uuid, validExportedEntry.CustomIconUuid);
        Assert.Equal("{USERNAME}{TAB}{+}{~}{S:pin}{TAB}{PASSWORD}{ENTER}", validExportedEntry.AutoType.DefaultSequence);
        Assert.Equal("Sign in*Browser", Assert.Single(validExportedEntry.AutoType.Associations).Window);
        using (var imported = await KdbxImportService.ReadAsync(destination, exportPassword))
        {
            Assert.Equal("synthetic-default-user", imported.DefaultUserName);
            Assert.Equal("Synthetic KeePass database description Ω", imported.Description);
            Assert.Equal("Synthetic KeePass database name Ω", imported.DatabaseName);
            Assert.Equal(42, imported.MaintenanceHistoryDays);
            Assert.Equal("#334455", imported.DatabaseColor);
            Assert.Equal(new DateTime(2026, 12, 22, 14, 34, 0, DateTimeKind.Utc), imported.DatabaseNameChanged);
            Assert.Equal(new DateTime(2026, 12, 22, 14, 35, 0, DateTimeKind.Utc), imported.DatabaseDescriptionChanged);
            Assert.Equal(new DateTime(2026, 12, 22, 14, 36, 0, DateTimeKind.Utc), imported.SettingsChanged);
            Assert.Equal(customIcon.Uuid, Assert.Single(imported.CustomIcons).Uuid);
            Assert.Equal(100, imported.HistoryMaxItems);
            Assert.Equal(8L * 1024 * 1024 + 123, imported.HistoryMaxSize);
            var association = Assert.Single(imported.Entries.Single(entry => entry.Title == "KeePass export Ω").AutoTypeAssociations);
            Assert.Equal("Sign in*Browser", association.Window);
            Assert.Equal("{PASSWORD}{ENTER}", association.Sequence);
            PwEntry importedEntry = imported.Entries.Single(entry => entry.Title == "KeePass export Ω");
            Assert.Equal("https://alternate.invalid/{URL:HOST}", importedEntry.OverrideUrl);
            Assert.Equal(50, importedEntry.History.Count);
            Assert.Contains(imported.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedHistoryBeyondLimit" && item.Count == 5);
        }
        Assert.Equal("123456", validExportedEntry.Strings["pin"].Value);
        Assert.True(validExportedEntry.Strings["pin"].Protected);
        Assert.Equal(2, validExportedEntry.Binaries.Count);
        var exportedProtected = validExportedEntry.Binaries.Single(binary => binary.Name == "fixture-protected.bin");
        var exportedPlain = validExportedEntry.Binaries.Single(binary => binary.Name == "fixture-plain.bin");
        Assert.Equal(new byte[] { 0x00, 0x11, 0x22, 0xFF }, exportedProtected.Data);
        Assert.True(exportedProtected.IsProtected);
        Assert.False(exportedPlain.IsProtected);
        Assert.Equal(55, validExportedEntry.History.Count);
        Assert.Equal("synthetic-secret", validExportedEntry.History[0].Password);
        var exportedRecycleEntry = exported.FindEntry("Recycle fixture");
        Assert.NotNull(exportedRecycleEntry);
        Assert.Equal("synthetic-deleted-secret", exportedRecycleEntry!.Password);
        Assert.Contains(exported.RootGroup.Groups, group => group.Uuid == general.Id);
        Assert.Equal("{USERNAME}{ENTER}", exported.FindGroup("Accounts Ω")!.DefaultAutoTypeSequence);
        Assert.Equal("synthetic exported group notes", exported.FindGroup("Accounts Ω")!.Notes);
        Assert.Equal("accounts;export", exported.FindGroup("Accounts Ω")!.Tags);
        Assert.Equal(new DateTime(2026, 12, 18, 8, 15, 0, DateTimeKind.Utc), exported.FindGroup("Accounts Ω")!.Times.CreationTime);
        Assert.Equal(new DateTime(2026, 12, 19, 10, 21, 0, DateTimeKind.Utc), exported.FindGroup("Accounts Ω")!.Times.LastAccessTime);
        Assert.True(exported.FindGroup("Accounts Ω")!.Times.Expires);
        Assert.Equal(new DateTime(2027, 12, 19, 9, 20, 0, DateTimeKind.Utc), exported.FindGroup("Accounts Ω")!.Times.ExpiryTime);
        Assert.Equal(11, exported.FindGroup("Accounts Ω")!.Times.UsageCount);
        Assert.Equal(new DateTime(2026, 12, 19, 11, 22, 0, DateTimeKind.Utc), exported.FindGroup("Accounts Ω")!.Times.LocationChanged);
        Assert.False(exported.FindGroup("Accounts Ω")!.EnableAutoType);
        Assert.True(exported.FindGroup("Accounts Ω")!.EnableSearching);
        Assert.Contains(exported.FindGroup("Accounts Ω")!.Entries, entry => entry.Uuid == validExportedEntry.Uuid);

        await session.Storage.SaveKeePassRecycleBinEnabledAsync(false);
        session.Metadata.KeePassRecycleBinEnabled = false;
        string disabledDestination = System.IO.Path.Combine(scratch.Path, "export-recycle-disabled.kdbx");
        await session.Storage.ExportKdbxAsync(disabledDestination, session.Crypto, exportPassword);
        using var disabled = new KdbxDatabase(disabledDestination, exportPassword);
        disabled.Open();
        Assert.False(disabled.Metadata.RecycleBinEnabled);
        Assert.Equal(recycleBin.Id, disabled.Metadata.RecycleBinUuid);
        var bin = Assert.Single(disabled.RootGroup.Groups, g => g.Uuid == recycleBin.Id);
        Assert.False(bin.EnableSearching);
        Assert.False(bin.EnableAutoType);
        using var reimport = await KdbxImportService.ReadAsync(disabledDestination, exportPassword);
        Assert.False(reimport.RecycleBinEnabled);
        Assert.Single(reimport.Entries);
        Assert.Equal("synthetic-deleted-secret", Assert.Single(reimport.RecycleBinEntries).Password);
    }

    [Fact]
    public async Task ExportsUsingOnlyAKeyFileAndRejectsReplacingSqliteVaults()
    {
        using var scratch = new Scratch();
        string vaultPath = System.IO.Path.Combine(scratch.Path, "vault.kpd");
        using var master = new MasterKey("SQLitePass key-file export source");
        await using var session = await VaultSession.CreateAsync(vaultPath, master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var entry = new PwEntry { GroupId = groups.Single(group => group.Name == "General").Id, Title = "Key file export", Password = "synthetic-keyfile-secret" };
        try { await session.Storage.SaveEntryAsync(entry, session.Crypto); }
        finally { entry.ClearSecrets(); }

        string keyFile = System.IO.Path.Combine(scratch.Path, "export.keyx");
        KeyFile.Generate(keyFile);
        string destination = System.IO.Path.Combine(scratch.Path, "key-only.kdbx");
        await session.Storage.ExportKdbxAsync(destination, session.Crypto, string.Empty, keyFile);
        using var exported = new KdbxDatabase(destination, string.Empty, keyFile);
        exported.Open();
        var exportedEntry = exported.FindEntry("Key file export");
        Assert.NotNull(exportedEntry);
        Assert.Equal("synthetic-keyfile-secret", exportedEntry!.Password);

        await Assert.ThrowsAsync<ArgumentException>(() => session.Storage.ExportKdbxAsync(vaultPath, session.Crypto, "another export password"));
        string cancelledPath = System.IO.Path.Combine(scratch.Path, "cancelled.kdbx");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.Storage.ExportKdbxAsync(
            cancelledPath, session.Crypto, "another export password", cancellationToken: cancellation.Token));
        Assert.False(File.Exists(cancelledPath));
        byte[] vaultBytes = await File.ReadAllBytesAsync(vaultPath);
        Assert.Equal("SQLite format 3\0", Encoding.ASCII.GetString(vaultBytes[..16]));
    }
}
