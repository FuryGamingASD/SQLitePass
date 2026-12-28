using System.Security.Cryptography;
using System.Text;
using DgNet.Keepass;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class KeePassXmlExportTests
{
    [Fact]
    public async Task RecycledHierarchyRoundTripsThroughKeePassXml()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("synthetic XML hierarchy");
        var settings = new AppSettings { EnableDualFileBackup = false };
        await using var source = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "source.kpd"), master, settings, "General", "Bin");
        var parent = new PwGroup { Name = "Deleted parent", ParentId = source.Metadata.RootGroupId };
        await source.Storage.SaveGroupAsync(parent, source.Crypto);
        var child = new PwGroup { Name = "Deleted child", ParentId = parent.Id, Notes = "synthetic note" };
        await source.Storage.SaveGroupAsync(child, source.Crypto);
        var empty = new PwGroup { Name = "Empty", ParentId = parent.Id };
        await source.Storage.SaveGroupAsync(empty, source.Crypto);
        var entry = new PwEntry { GroupId = child.Id, Title = "Synthetic deleted", Password = "synthetic" };
        try
        {
            await source.Storage.SaveEntryAsync(entry, source.Crypto);
            child.KeePassLastTopVisibleEntryId = entry.Id;
            await source.Storage.SaveGroupAsync(child, source.Crypto);
            await source.Storage.TrashGroupAsync(parent.Id, source.Crypto);
            await source.Storage.SaveKeePassRecycleBinEnabledAsync(false);
            string path = System.IO.Path.Combine(scratch.Path, "hierarchy.xml");
            await source.Storage.ExportKeePassXmlAsync(path, source.Crypto);
            using var plan = ImportExportService.ImportKeePassXmlWithMetadata(await File.ReadAllTextAsync(path), Guid.NewGuid());
            Assert.Equal(3, plan.RecycleBinGroups.Count);
            Assert.Equal(new[] { "Deleted parent", "Deleted child" }, Assert.Single(plan.RecycleBinEntries).SourceGroupSegments);
            Assert.Equal(entry.Id, plan.RecycleBinGroups.Single(g => g.Path[^1] == "Deleted child").LastTopVisibleEntrySourceKeePassUuid);
            using var destinationMaster = new MasterKey("synthetic XML destination");
            await using var destination = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "destination.kpd"), destinationMaster, settings, "General", "Bin");
            await destination.Storage.ImportEntriesAsync(plan.RecycleBinEntries, destination.Metadata.RecycleBinGroupId!.Value,
                destination.Crypto, sourceGroups: plan.RecycleBinGroups, sourceCustomIcons: plan.CustomIcons, allowRecycleBinTarget: true);
            var groups = await destination.Storage.LoadAllGroupsAsync(destination.Crypto);
            var importedChild = groups.Single(g => g.Name == "Deleted child");
            Assert.True(importedChild.IsRecycleBin);
            Assert.NotNull(importedChild.KeePassLastTopVisibleEntryId);
            Assert.True(groups.Single(g => g.Name == "Empty").IsRecycleBin);
            Assert.Empty((await destination.Storage.LoadEntryPageAsync(destination.Crypto, new(SearchText: "Synthetic deleted"))).Entries);
            using var secondPlan = ImportExportService.ImportKeePassXmlWithMetadata(await File.ReadAllTextAsync(path), Guid.NewGuid());
            await destination.Storage.ImportEntriesAsync(secondPlan.RecycleBinEntries, destination.Metadata.RecycleBinGroupId.Value,
                destination.Crypto, sourceGroups: secondPlan.RecycleBinGroups, sourceCustomIcons: secondPlan.CustomIcons, allowRecycleBinTarget: true);
            var merged = (await destination.Storage.LoadAllGroupsAsync(destination.Crypto)).Single(g => g.Id == importedChild.Id);
            Assert.Equal(importedChild.KeePassLastTopVisibleEntryId, merged.KeePassLastTopVisibleEntryId);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task ExportAndImportPreserveDeletedObjectTombstonesForReview()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic XML deleted object test");
        await using var session = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var tombstone = new KeePassDeletedObject
        {
            Uuid = Guid.Parse("33333333-3333-3333-3333-333333333333"),
            DeletedAt = new DateTime(2026, 12, 24, 11, 12, 13, DateTimeKind.Utc)
        };
        session.Metadata.KeePassDeletedObjects = [tombstone];
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, deletedObjects: [tombstone]);

        string destination = System.IO.Path.Combine(scratch.Path, "deleted-objects.xml");
        await session.Storage.ExportKeePassXmlAsync(destination, session.Crypto);
        string xml = await File.ReadAllTextAsync(destination, new UTF8Encoding(false, true));
        Assert.Contains($"<UUID>{Uuid(tombstone.Uuid)}</UUID>", xml, StringComparison.Ordinal);
        Assert.Contains("<DeletionTime>2026-12-24T11:12:13Z</DeletionTime>", xml, StringComparison.Ordinal);
        using var plan = ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid());
        var imported = Assert.Single(plan.SourceMetadata!.DeletedObjects);
        Assert.Equal(tombstone.Uuid, imported.Uuid);
        Assert.Equal(tombstone.DeletedAt, imported.DeletedAt);
    }

    private static string Uuid(Guid value) => Convert.ToBase64String(GuidRfc4122.ToBytes(value));

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-keepass-xml-export-" + Guid.NewGuid().ToString("N"));
        public Scratch() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            string root = System.IO.Path.GetFullPath(Path);
            if (!root.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(root).StartsWith("SQLitePass-keepass-xml-export-", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing to remove an unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ExportsAndImportsKeePassXmlRecycleBinEntriesWithoutActivatingThem()
    {
        using var scratch = new Scratch();
        string vaultPath = System.IO.Path.Combine(scratch.Path, "vault.kpd");
        using var master = new MasterKey("SQLitePass synthetic XML export source");
        await using var session = await VaultSession.CreateAsync(vaultPath, master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await session.Storage.SaveHistoryRetentionAsync(historyMaxItems: 100,
            historyMaxSize: 8L * 1024 * 1024 + 123, crypto: session.Crypto);
        await session.Storage.SaveDescriptionAsync("Synthetic plaintext XML database description Ω");
        session.Metadata.Description = "Synthetic plaintext XML database description Ω";
        await session.Storage.SaveVaultNameAsync("Synthetic XML database name Ω");
        session.Metadata.VaultName = "Synthetic XML database name Ω";
        await session.Storage.SaveKeePassMemoryProtectionAsync(
            PwStandardFieldProtection.Title | PwStandardFieldProtection.Password | PwStandardFieldProtection.Url);
        session.Metadata.KeePassMemoryProtection =
            PwStandardFieldProtection.Title | PwStandardFieldProtection.Password | PwStandardFieldProtection.Url;
        List<PwGroup> groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        PwGroup root = groups.Single(group => group.IsRoot);
        root.Notes = "synthetic XML root group notes";
        root.Tags = "root;xml";
        root.EnableAutoType = false;
        await session.Storage.SaveGroupAsync(root, session.Crypto);
        PwGroup general = groups.Single(group => group.Name == "General");
        PwGroup trash = groups.Single(group => group.IsRecycleBin);
        var customIcon = new PwCustomIcon
        {
            Name = "Synthetic XML icon",
            Data = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            LastModificationTime = new DateTime(2025, 2, 2, 3, 4, 5, DateTimeKind.Utc)
        };
        Guid customIconUuid = customIcon.Uuid;
        await session.Storage.SaveCustomIconsAsync([customIcon]);
        session.Metadata.CustomIcons.Add(customIcon.DeepClone());
        customIcon.Clear();
        var nested = new PwGroup { ParentId = general.Id, Name = "Accounts Ω", IconIndex = 42, SortOrder = 3,
            DefaultAutoTypeSequence = "{USERNAME}{ENTER}", EnableAutoType = false, EnableSearching = true,
            Notes = "synthetic XML group notes", Tags = "accounts;xml", CustomIconUuid = customIconUuid, IsExpanded = false,
            LastAccessAt = new DateTime(2025, 2, 4, 5, 6, 7, DateTimeKind.Utc),
            ExpiryDate = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc),
            UsageCount = 9, LocationChangedAt = new DateTime(2025, 2, 5, 6, 7, 8, DateTimeKind.Utc) };
        nested.CustomData["com.example.group"] = "synthetic XML group custom value";
        await session.Storage.SaveGroupAsync(nested, session.Crypto);

        byte[] attachment = Encoding.UTF8.GetBytes("synthetic XML attachment");
        var entry = new PwEntry
        {
            GroupId = nested.Id,
            Title = "XML export Ω",
            UserName = "synthetic-user",
            Password = "synthetic-xml-secret",
            Url = "https://example.invalid/xml-export",
            OverrideUrl = "https://alternate.invalid/{URL:HOST}",
            Notes = "KeePass XML exchange fixture",
            Tags = "synthetic;roundtrip",
            IconIndex = 4,
            CustomIconUuid = customIconUuid,
            CreatedAt = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2025, 2, 3, 4, 5, 6, DateTimeKind.Utc),
            LastAccessAt = new DateTime(2025, 2, 4, 5, 6, 7, DateTimeKind.Utc),
            ExpiryDate = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc),
            AutoTypeSequence = "{USERNAME}{TAB}+~{PASSWORD}{ENTER}",
            AutoTypeDataTransferObfuscation = 1,
            StandardFieldProtection = PwStandardFieldProtection.Title | PwStandardFieldProtection.Url
        };
        Guid entryId = entry.Id;
        entry.CustomFields.Add(new PwCustomField { Key = "RecoveryCode", Value = "synthetic-recovery", IsProtected = true });
        entry.CustomData["com.example.synthetic"] = "synthetic XML custom value Ω";
        entry.AutoTypeAssociations.Add(new() { Window = "*Sign in*", Sequence = "{PASSWORD}{ENTER}" });
        entry.Attachments.Add(new PwAttachment { FileName = "recovery.txt", Data = attachment.ToArray(), FileSize = attachment.Length });
        for (int index = 0; index < 55; index++)
        {
            entry.Title = $"XML history {index}";
            entry.History.Add(entry.CreateHistorySnapshot());
        }
        entry.Title = "XML export Ω";
        try { await session.Storage.SaveEntryAsync(entry, session.Crypto); }
        finally { entry.ClearSecrets(); }

        await session.Storage.SaveKeePassDatabaseProvenanceAsync(
            generator: "KeePass 2.61.1 synthetic",
            masterKeyChanged: new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            masterKeyChangeRec: 42,
            masterKeyChangeForce: 84,
            defaultUserNameChanged: new DateTime(2026, 12, 20, 10, 1, 0, DateTimeKind.Utc),
            recycleBinChanged: new DateTime(2026, 12, 20, 10, 2, 0, DateTimeKind.Utc),
            entryTemplatesGroupChanged: new DateTime(2026, 12, 20, 10, 3, 0, DateTimeKind.Utc),
            maintenanceHistoryDays: 365,
            databaseColor: "#334455",
            databaseNameChanged: new DateTime(2026, 12, 20, 10, 4, 0, DateTimeKind.Utc),
            databaseDescriptionChanged: new DateTime(2026, 12, 20, 10, 5, 0, DateTimeKind.Utc),
            settingsChanged: new DateTime(2026, 12, 20, 10, 6, 0, DateTimeKind.Utc),
            customData: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["com.example.metadata"] = "synthetic XML metadata custom value"
            });
        await session.Storage.SaveKeePassNavigationAsync(nested.Id, nested.Id);
        await session.Storage.SaveKeePassEntryNavigationAsync(entryId, entryId);

        var deleted = new PwEntry { GroupId = trash.Id, Title = "Trashed fixture", Password = "synthetic-trash-secret" };
        try { await session.Storage.SaveEntryAsync(deleted, session.Crypto); }
        finally { deleted.ClearSecrets(); }

        string destination = System.IO.Path.Combine(scratch.Path, "export.xml");
        await session.Storage.ExportKeePassXmlAsync(destination, session.Crypto);
        string xml = await File.ReadAllTextAsync(destination, new UTF8Encoding(false, true));
        Assert.Contains("synthetic-xml-secret", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("Protected=\"True\"", xml, StringComparison.Ordinal);
        var exportedStrings = System.Xml.Linq.XDocument.Parse(xml).Descendants("Entry").First(entryNode =>
            entryNode.Element("String")?.Element("Value")?.Value == "XML export Ω")
            .Elements("String").ToDictionary(node => node.Element("Key")!.Value,
                node => node.Element("Value")!.Attribute("ProtectInMemory")?.Value ?? "False", StringComparer.OrdinalIgnoreCase);
        Assert.Equal("True", exportedStrings["Title"]);
        Assert.Equal("False", exportedStrings["UserName"]);
        Assert.Equal("False", exportedStrings["Password"]);
        Assert.Equal("True", exportedStrings["URL"]);
        Assert.Equal("False", exportedStrings["Notes"]);
        Assert.Contains("<EnableAutoType>False</EnableAutoType>", xml, StringComparison.Ordinal);
        Assert.Contains("<EnableSearching>True</EnableSearching>", xml, StringComparison.Ordinal);
        Assert.Contains("<DataTransferObfuscation>1</DataTransferObfuscation>", xml, StringComparison.Ordinal);
        Assert.Contains("<DefaultSequence>{USERNAME}{TAB}{+}{~}{PASSWORD}{ENTER}</DefaultSequence>", xml, StringComparison.Ordinal);
        Assert.Contains("<Notes>synthetic XML root group notes</Notes>", xml, StringComparison.Ordinal);
        Assert.Contains("<Notes>synthetic XML group notes</Notes>", xml, StringComparison.Ordinal);
        Assert.Contains("<Tags>root;xml</Tags>", xml, StringComparison.Ordinal);
        Assert.Contains("<Tags>accounts;xml</Tags>", xml, StringComparison.Ordinal);
        Assert.Contains("<HistoryMaxItems>100</HistoryMaxItems>", xml, StringComparison.Ordinal);
        Assert.Contains("<HistoryMaxSize>8388731</HistoryMaxSize>", xml, StringComparison.Ordinal);
        var memoryProtection = System.Xml.Linq.XDocument.Parse(xml).Descendants("MemoryProtection").Single();
        Assert.Equal("True", memoryProtection.Element("ProtectTitle")!.Value);
        Assert.Equal("False", memoryProtection.Element("ProtectUserName")!.Value);
        Assert.Equal("True", memoryProtection.Element("ProtectPassword")!.Value);
        Assert.Equal("True", memoryProtection.Element("ProtectURL")!.Value);
        Assert.Equal("False", memoryProtection.Element("ProtectNotes")!.Value);
        Assert.Contains("<DatabaseName>Synthetic XML database name Ω</DatabaseName>", xml, StringComparison.Ordinal);
        Assert.Contains("<DatabaseDescription>Synthetic plaintext XML database description Ω</DatabaseDescription>", xml, StringComparison.Ordinal);
        Assert.Contains("<Generator>KeePass 2.61.1 synthetic</Generator>", xml, StringComparison.Ordinal);
        Assert.Contains("<SettingsChanged>2026-12-20T10:06:00Z</SettingsChanged>", xml, StringComparison.Ordinal);
        Assert.Contains("<DatabaseNameChanged>2026-12-20T10:04:00Z</DatabaseNameChanged>", xml, StringComparison.Ordinal);
        Assert.Contains("<DatabaseDescriptionChanged>2026-12-20T10:05:00Z</DatabaseDescriptionChanged>", xml, StringComparison.Ordinal);
        Assert.Contains("<DefaultUserNameChanged>2026-12-20T10:01:00Z</DefaultUserNameChanged>", xml, StringComparison.Ordinal);
        Assert.Contains("<MaintenanceHistoryDays>365</MaintenanceHistoryDays>", xml, StringComparison.Ordinal);
        Assert.Contains("<Color>#334455</Color>", xml, StringComparison.Ordinal);
        Assert.Contains("synthetic XML metadata custom value", xml, StringComparison.Ordinal);
        Assert.Contains("<MasterKeyChanged>2026-12-20T10:00:00Z</MasterKeyChanged>", xml, StringComparison.Ordinal);
        Assert.Contains("<MasterKeyChangeRec>42</MasterKeyChangeRec>", xml, StringComparison.Ordinal);
        Assert.Contains("<MasterKeyChangeForce>84</MasterKeyChangeForce>", xml, StringComparison.Ordinal);
        Assert.Contains("<RecycleBinEnabled>True</RecycleBinEnabled>", xml, StringComparison.Ordinal);
        Assert.Contains($"<RecycleBinUUID>{Uuid(trash.Id)}</RecycleBinUUID>", xml, StringComparison.Ordinal);
        Assert.Contains("<RecycleBinChanged>2026-12-20T10:02:00Z</RecycleBinChanged>", xml, StringComparison.Ordinal);
        Assert.Contains("<EntryTemplatesGroupChanged>2026-12-20T10:03:00Z</EntryTemplatesGroupChanged>", xml, StringComparison.Ordinal);
        Assert.Contains($"<LastSelectedGroup>{Uuid(nested.Id)}</LastSelectedGroup>", xml, StringComparison.Ordinal);
        Assert.Contains($"<LastTopVisibleGroup>{Uuid(nested.Id)}</LastTopVisibleGroup>", xml, StringComparison.Ordinal);
        Assert.Contains($"<LastSelectedEntry>{Uuid(entryId)}</LastSelectedEntry>", xml, StringComparison.Ordinal);
        Assert.Contains($"<LastTopVisibleEntry>{Uuid(entryId)}</LastTopVisibleEntry>", xml, StringComparison.Ordinal);
        Assert.Contains("<CustomIcons>", xml, StringComparison.Ordinal);
        Assert.Contains("<CustomData>", xml, StringComparison.Ordinal);
        Assert.Contains("synthetic XML custom value Ω", xml, StringComparison.Ordinal);
        Assert.Contains("synthetic XML group custom value", xml, StringComparison.Ordinal);
        Assert.Contains("<Name>Synthetic XML icon</Name>", xml, StringComparison.Ordinal);
        Assert.Contains($"<CustomIconUUID>{Uuid(customIconUuid)}</CustomIconUUID>", xml, StringComparison.Ordinal);
        Assert.Contains(Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), xml, StringComparison.Ordinal);
        Assert.Equal(55, System.Xml.Linq.XDocument.Parse(xml).Descendants("History")
            .Single(history => history.Elements("Entry").Count() == 55).Elements("Entry").Count());
        Assert.Contains("synthetic-trash-secret", xml, StringComparison.Ordinal);
        using (var importPlan = ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid()))
        {
            Assert.Equal("synthetic XML metadata custom value", importPlan.SourceMetadata!.CustomData["com.example.metadata"]);
            Assert.Equal(customIconUuid, Assert.Single(importPlan.CustomIcons).Uuid);
            Assert.Equal(customIconUuid, Assert.Single(importPlan.Entries).CustomIconUuid);
            Assert.Equal("synthetic XML root group notes", importPlan.RootGroupNotes);
            Assert.Equal("root;xml", importPlan.RootGroupTags);
            Assert.Equal("synthetic XML group notes", importPlan.Groups.Single(group => group.Path[^1] == "Accounts Ω").Notes);
            Assert.Equal("accounts;xml", importPlan.Groups.Single(group => group.Path[^1] == "Accounts Ω").Tags);
            Assert.Equal("synthetic XML group custom value",
                importPlan.Groups.Single(group => group.Path[^1] == "Accounts Ω").CustomData["com.example.group"]);
            Assert.Equal(customIconUuid, importPlan.Groups.Single(group => group.Path[^1] == "Accounts Ω").CustomIconUuid);
            var importedGroup = importPlan.Groups.Single(group => group.Path[^1] == "Accounts Ω");
            Assert.Equal(42, importedGroup.IconIndex);
            Assert.False(importedGroup.IsExpanded);
            Assert.Equal(new DateTime(2025, 2, 4, 5, 6, 7, DateTimeKind.Utc), importedGroup.LastAccessAt);
            Assert.Equal(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), importedGroup.ExpiryDate);
            Assert.Equal(9, importedGroup.UsageCount);
            Assert.Equal(new DateTime(2025, 2, 5, 6, 7, 8, DateTimeKind.Utc), importedGroup.LocationChangedAt);
            PwEntry deletedFromXml = Assert.Single(importPlan.RecycleBinEntries);
            Assert.Equal("Trashed fixture", deletedFromXml.Title);
            Assert.Null(deletedFromXml.SourceGroupPath);
        }

        List<PwEntry> imported = await ImportExportService.ImportFromFileAsync(destination, VaultImportFormat.KeePassXml, Guid.NewGuid());
        try
        {
            PwEntry roundTrip = Assert.Single(imported);
            Assert.Equal("XML export Ω", roundTrip.Title);
            Assert.Equal("https://alternate.invalid/{URL:HOST}", roundTrip.OverrideUrl);
            Assert.Equal(1, roundTrip.AutoTypeDataTransferObfuscation);
            Assert.True(roundTrip.AutoTypeUseKeePassModifiers);
            Assert.True(roundTrip.AutoTypeUseKeePassEnterAlias);
            Assert.Equal("synthetic-xml-secret", roundTrip.Password);
            Assert.Equal("synthetic;roundtrip", roundTrip.Tags);
            Assert.Equal(new[] { "General", "Accounts Ω" }, roundTrip.SourceGroupSegments);
            Assert.Equal(new[] { null, "{USERNAME}{ENTER}" }, roundTrip.SourceGroupDefaultAutoTypeSequences);
            Assert.Equal(new bool?[] { null, false }, roundTrip.SourceGroupAutoTypeRules);
            Assert.Equal(new bool?[] { null, true }, roundTrip.SourceGroupSearchRules);
            Assert.Contains("<IconID>42</IconID>", xml, StringComparison.Ordinal);
            Assert.Equal("synthetic-recovery", Assert.Single(roundTrip.CustomFields).Value);
            Assert.Equal("synthetic XML custom value Ω", roundTrip.CustomData["com.example.synthetic"]);
            Assert.Equal("*Sign in*", Assert.Single(roundTrip.AutoTypeAssociations).Window);
            Assert.Equal("{PASSWORD}{ENTER}", roundTrip.AutoTypeAssociations[0].Sequence);
            Assert.True(roundTrip.CustomFields.Single().IsProtected);
            Assert.Equal(attachment, Assert.Single(roundTrip.Attachments).Data);
            Assert.Equal(50, roundTrip.History.Count);
            Assert.Equal("XML history 5", roundTrip.History.First().Title);
            Assert.Equal("XML history 54", roundTrip.History.Last().Title);
            Assert.Equal("synthetic-xml-secret", roundTrip.History.Last().Password);
            Assert.Equal(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), roundTrip.ExpiryDate);
            Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Url, roundTrip.StandardFieldProtection);
        }
        finally
        {
            foreach (PwEntry importedEntry in imported) importedEntry.ClearSecrets();
            CryptographicOperations.ZeroMemory(attachment);
        }
    }

    [Fact]
    public async Task ExportRejectsReplacingVaultAndPreservesExistingDestinationOnFailure()
    {
        using var scratch = new Scratch();
        string vaultPath = System.IO.Path.Combine(scratch.Path, "vault.kpd");
        using var master = new MasterKey("SQLitePass synthetic XML export safety source");
        await using var session = await VaultSession.CreateAsync(vaultPath, master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        byte[] vaultBefore = await File.ReadAllBytesAsync(vaultPath);
        await Assert.ThrowsAsync<ArgumentException>(() => session.Storage.ExportKeePassXmlAsync(vaultPath, session.Crypto));
        Assert.Equal(vaultBefore, await File.ReadAllBytesAsync(vaultPath));

        string destination = System.IO.Path.Combine(scratch.Path, "existing.xml");
        await File.WriteAllTextAsync(destination, "previous destination");
        var root = new PwGroup { Name = "Root", IsRoot = true };
        var entry = new PwEntry { GroupId = root.Id, Title = "Invalid XML character \u0001" };
        var snapshot = new VaultSnapshot(new VaultMetadata { RootGroupId = root.Id }, [root], [entry]);
        await Assert.ThrowsAnyAsync<Exception>(() => KeePassXmlExportService.ExportAsync(destination, snapshot));
        Assert.Equal("previous destination", await File.ReadAllTextAsync(destination));
        Assert.Empty(Directory.GetFiles(scratch.Path, ".SQLitePass-keepass-xml-export-*.tmp"));
    }

    [Fact]
    public async Task CancelledExportDoesNotCreateDestinationOrTemporaryFiles()
    {
        using var scratch = new Scratch();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var root = new PwGroup { Name = "Root", IsRoot = true };
        var snapshot = new VaultSnapshot(new VaultMetadata { RootGroupId = root.Id }, [root], []);
        string destination = System.IO.Path.Combine(scratch.Path, "cancelled.xml");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            KeePassXmlExportService.ExportAsync(destination, snapshot, cancellation.Token));
        Assert.False(File.Exists(destination));
        Assert.Empty(Directory.GetFiles(scratch.Path, ".SQLitePass-keepass-xml-export-*.tmp"));
    }

    [Fact]
    public async Task OversizedXmlDoesNotReplaceAnExistingDestination()
    {
        using var scratch = new Scratch();
        string destination = System.IO.Path.Combine(scratch.Path, "bounded.xml");
        await File.WriteAllTextAsync(destination, "previous destination");
        var root = new PwGroup { Name = "Root", IsRoot = true };
        var entry = new PwEntry { GroupId = root.Id, Title = "Large synthetic note", Notes = new string('x', 32 * 1024 * 1024) };
        var snapshot = new VaultSnapshot(new VaultMetadata { RootGroupId = root.Id }, [root], [entry]);

        await Assert.ThrowsAsync<InvalidDataException>(() => KeePassXmlExportService.ExportAsync(destination, snapshot));
        Assert.Equal("previous destination", await File.ReadAllTextAsync(destination));
        Assert.Empty(Directory.GetFiles(scratch.Path, ".SQLitePass-keepass-xml-export-*.tmp"));
        entry.Notes = string.Empty;
    }
}
