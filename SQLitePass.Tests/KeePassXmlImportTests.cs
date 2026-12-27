using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DgNet.Keepass;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public void KeePassXml1ImportMapsStandardFieldsGroupsTimesAndExpiry()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <pwlist>
              <pwentry>
                <group tree="General/Work">Servers</group>
                <title>Production</title><username>alice</username><password>secret</password>
                <url>https://example.test</url><notes>Imported note</notes>
                <uuid>4d9a9420ac7c4a8ae688762eac8871a9</uuid><image>5</image>
                <creationtime>2020-01-02T03:04:05</creationtime>
                <lastmodtime>2021-02-03T04:05:06.123</lastmodtime>
                <lastaccesstime>2022-03-04T05:06:07</lastaccesstime>
                <expiretime expires="true">2030-04-05T06:07:08</expiretime>
              </pwentry>
            </pwlist>
            """;
        List<PwEntry> imported = ImportExportService.ImportFromKeePassXml1(xml, Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(imported);
            Assert.Equal("Production", entry.Title);
            Assert.Equal("alice", entry.UserName);
            Assert.Equal("secret", entry.Password);
            Assert.Equal("https://example.test", entry.Url);
            Assert.Equal("Imported note", entry.Notes);
            Assert.Equal(["General", "Work", "Servers"], entry.SourceGroupSegments);
            Assert.Equal("General/Work/Servers", entry.SourceGroupPath);
            Assert.Equal(5, entry.IconIndex);
            Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), entry.CreatedAt);
            Assert.Equal(new DateTime(2021, 2, 3, 4, 5, 6, 123, DateTimeKind.Utc), entry.UpdatedAt);
            Assert.Equal(new DateTime(2030, 4, 5, 6, 7, 8, DateTimeKind.Utc), entry.ExpiryDate);
        }
        finally
        {
            foreach (PwEntry entry in imported) entry.ClearSecrets();
        }
    }

    [Fact]
    public void KeePassXml1ImportRejectsDtdAndMalformedUuid()
    {
        const string dtd = "<!DOCTYPE pwlist [<!ENTITY leaked 'secret'>]><pwlist><pwentry><title>&leaked;</title></pwentry></pwlist>";
        Assert.Throws<System.Xml.XmlException>(() => ImportExportService.ImportFromKeePassXml1(dtd, Guid.NewGuid()));

        const string invalidUuid = "<pwlist><pwentry><uuid>not-a-uuid</uuid></pwentry></pwlist>";
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml1(invalidUuid, Guid.NewGuid()));
    }

    [Fact]
    public void KeePassXmlImportRejectsInvalidGlobalMetadataBeforeMaterializingEntries()
    {
        string xml = KeePassXml("<Group><Name>Root</Name><Entry><String><Key>Title</Key><Value>synthetic entry</Value></String></Entry></Group>",
            "<DatabaseName>synthetic source</DatabaseName><Color>not-a-color</Color>");
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid()));
    }

    [Fact]
    public async Task KeePassXmlImportPreservesEmptyGroupsAndMergesExistingPathsSafely()
    {
        using var vault = await TestVault.Create();
        var existingGroup = new PwGroup
        {
            Name = "Container", ParentId = vault.Root.Id,
            DefaultAutoTypeSequence = "{TITLE}", EnableAutoType = true,
            Notes = "synthetic destination group notes"
        };
        await vault.Storage.SaveGroupAsync(existingGroup, vault.Crypto);
        string xml = KeePassXml("""
            <Group><UUID>AAAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Root</Name><Notes>synthetic source root notes</Notes>
              <Group><UUID>AQAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Container</Name><Notes>synthetic source container notes</Notes>
                <Icon>42</Icon><DefaultAutoTypeSequence>{USERNAME}{ENTER}</DefaultAutoTypeSequence>
                <EnableAutoType>False</EnableAutoType>
                <Group><UUID>AgAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Nested empty</Name><Notes>synthetic nested notes</Notes>
                  <DefaultAutoTypeSequence>{PASSWORD}</DefaultAutoTypeSequence>
                  <EnableSearching>False</EnableSearching>
                </Group>
              </Group>
              <Group><UUID>AwAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Standalone empty</Name><Notes>synthetic standalone notes</Notes></Group>
            </Group>
            """);
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-empty-groups-{Guid.NewGuid():N}.xml");
        try
        {
            await File.WriteAllTextAsync(path, xml, new UTF8Encoding(false));
            using var plan = await ImportExportService.ImportFromFilePlanAsync(path,
                VaultImportFormat.KeePassXml, vault.Root.Id);
            Assert.Empty(plan.Entries);
            Assert.Equal(3, plan.Groups.Count);
            Assert.Equal("synthetic source root notes", plan.RootGroupNotes);
            Assert.Equal(0, plan.Groups.Single(group => group.Path.SequenceEqual(["Container"])).SortOrder);
            Assert.Equal(42, plan.Groups.Single(group => group.Path.SequenceEqual(["Container"])).IconIndex);
            Assert.Equal(0, plan.Groups.Single(group => group.Path.SequenceEqual(["Container", "Nested empty"])).SortOrder);
            Assert.Equal(1, plan.Groups.Single(group => group.Path.SequenceEqual(["Standalone empty"])).SortOrder);
            var result = await vault.Storage.ImportEntriesAsync(plan.Entries, vault.Root.Id, vault.Crypto,
                sourceGroups: plan.Groups);

            Assert.Equal(0, result.EntriesImported);
            Assert.Equal(2, result.GroupsCreated);
            var groups = await vault.Storage.LoadAllGroupsAsync(vault.Crypto);
            PwGroup container = groups.Single(group => group.Id == existingGroup.Id);
            Assert.Equal("{TITLE}", container.DefaultAutoTypeSequence);
            Assert.True(container.EnableAutoType);
            Assert.Equal("synthetic destination group notes", container.Notes);
            Assert.Equal(string.Empty, groups.Single(group => group.IsRoot).Notes);
            PwGroup nested = Assert.Single(groups, group => group.Name == "Nested empty");
            Assert.Equal(existingGroup.Id, nested.ParentId);
            Assert.Equal("{PASSWORD}", nested.DefaultAutoTypeSequence);
            Assert.False(nested.EnableSearching);
            Assert.Equal("synthetic nested notes", nested.Notes);
            PwGroup standalone = Assert.Single(groups, group => group.Name == "Standalone empty");
            Assert.Equal(vault.Root.Id, standalone.ParentId);
            Assert.Equal("synthetic standalone notes", standalone.Notes);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task KeePassXmlImportPreservesCustomIconCatalogAndReferencesAtomically()
    {
        using var vault = await TestVault.Create();
        Guid iconUuid = Guid.Parse("c5e0bbd8-15b3-4f4d-8be8-2d12dd8fe4cc");
        byte[] iconData = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        string xml = KeePassXml($$"""
            <Group><UUID>{{Uuid(Guid.NewGuid())}}</UUID><Name>Root</Name>
              <Group><UUID>{{Uuid(Guid.NewGuid())}}</UUID><Name>Accounts</Name><CustomIconUUID>{{Uuid(iconUuid)}}</CustomIconUUID>
                <Entry><UUID>{{Uuid(Guid.NewGuid())}}</UUID><CustomIconUUID>{{Uuid(iconUuid)}}</CustomIconUUID>
                  <String><Key>Title</Key><Value>XML custom icon entry</Value></String>
                </Entry>
              </Group>
            </Group>
            """, $$"""
            <CustomIcons><Icon><UUID>{{Uuid(iconUuid)}}</UUID><Name>Imported XML icon</Name><Data>{{Convert.ToBase64String(iconData)}}</Data><LastModificationTime>2025-01-02T03:04:05Z</LastModificationTime></Icon></CustomIcons>
            """);

        using var plan = ImportExportService.ImportKeePassXmlWithMetadata(xml, vault.Root.Id);
        await vault.Storage.ImportEntriesAsync(plan.Entries, vault.Root.Id, vault.Crypto,
            sourceGroups: plan.Groups, sourceCustomIcons: plan.CustomIcons);

        var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
        var storedIcon = Assert.Single(snapshot.Metadata.CustomIcons);
        Assert.Equal(iconUuid, storedIcon.Uuid);
        Assert.Equal(iconData, storedIcon.Data);
        Assert.Equal(new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc), storedIcon.LastModificationTime);
        var importedGroup = Assert.Single(snapshot.Groups, group => group.Name == "Accounts");
        Assert.Equal(iconUuid, importedGroup.CustomIconUuid);
        Assert.Equal(iconUuid, Assert.Single(snapshot.Entries).CustomIconUuid);
        foreach (var icon in snapshot.Metadata.CustomIcons) icon.Clear();
        foreach (var entry in snapshot.Entries) entry.ClearSecrets();
        CryptographicOperations.ZeroMemory(iconData);
    }

    [Fact]
    public async Task KeePassXmlImportRejectsConflictingCustomIconUuidWithoutPartialImport()
    {
        using var vault = await TestVault.Create();
        Guid iconUuid = Guid.Parse("d8bc2e8b-bc41-4f4f-9f62-9c2a64e3f2a1");
        var existing = new PwCustomIcon { Uuid = iconUuid, Name = "Existing icon", Data = [1, 2, 3] };
        await vault.Storage.SaveCustomIconsAsync([existing]);
        string xml = KeePassXml($$"""
            <Group><UUID>{{Uuid(Guid.NewGuid())}}</UUID><Name>Root</Name>
              <Group><UUID>{{Uuid(Guid.NewGuid())}}</UUID><Name>Accounts</Name><CustomIconUUID>{{Uuid(iconUuid)}}</CustomIconUUID>
                <Entry><CustomIconUUID>{{Uuid(iconUuid)}}</CustomIconUUID><String><Key>Title</Key><Value>Should not import</Value></String></Entry>
              </Group>
            </Group>
            """, $$"""
            <CustomIcons><Icon><UUID>{{Uuid(iconUuid)}}</UUID><Name>Conflicting icon</Name><Data>{{Convert.ToBase64String([4, 5, 6])}}</Data></Icon></CustomIcons>
            """);

        using var plan = ImportExportService.ImportKeePassXmlWithMetadata(xml, vault.Root.Id);
        await Assert.ThrowsAsync<InvalidDataException>(() => vault.Storage.ImportEntriesAsync(plan.Entries, vault.Root.Id,
            vault.Crypto, sourceGroups: plan.Groups, sourceCustomIcons: plan.CustomIcons));

        var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
        var storedIcon = Assert.Single(snapshot.Metadata.CustomIcons);
        Assert.Equal(iconUuid, storedIcon.Uuid);
        Assert.Equal("Existing icon", storedIcon.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, storedIcon.Data);
        Assert.Empty(snapshot.Entries);
        Assert.DoesNotContain(snapshot.Groups, group => group.Name == "Accounts");
        storedIcon.Clear();
        snapshot.Entries.ForEach(entry => entry.ClearSecrets());
    }

    [Fact]
    public void KeePassXmlImportRejectsCustomIconDataBeyondTheBound()
    {
        string encoded = Convert.ToBase64String(new byte[PwCustomIcon.MaximumDataBytes + 100]);
        try
        {
            string xml = KeePassXml($$"""
                <CustomIcons><Icon><UUID>{{Uuid(Guid.NewGuid())}}</UUID><Name>Oversized icon</Name><Data>{{encoded}}</Data></Icon></CustomIcons>
                """, "<Group><Name>Root</Name></Group>");
            Assert.Throws<InvalidDataException>(() => ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid()));
        }
        finally
        {
            encoded = string.Empty;
        }
    }

    [Fact]
    public async Task KeePassXmlImportPreservesSupportedEntryDataAndGroupPaths()
    {
        using var vault = await TestVault.Create();
        byte[] attachment = Encoding.UTF8.GetBytes("kept in encrypted vault");
        byte[] compressedAttachment = Gzip(attachment);
        string xml = KeePassXml($$"""
            <Group>
              <UUID>{{Uuid(Guid.NewGuid())}}</UUID><Name>Root</Name>
              <Group>
                <UUID>{{Uuid(Guid.NewGuid())}}</UUID><Name>Accounts</Name><DefaultAutoTypeSequence>&#123;USERNAME&#125;&#123;ENTER&#125;</DefaultAutoTypeSequence>
                <EnableAutoType>False</EnableAutoType><EnableSearching>True</EnableSearching>
                <CustomData><Item><Key>com.example.group</Key><Value>synthetic XML group custom value</Value></Item></CustomData>
                <Times><CreationTime>2025-01-01T01:02:03Z</CreationTime><LastModificationTime>2025-01-01T02:03:04Z</LastModificationTime><LastAccessTime>2025-01-01T03:04:05Z</LastAccessTime><Expires>True</Expires><ExpiryTime>2026-01-01T03:04:05Z</ExpiryTime><UsageCount>9</UsageCount><LocationChanged>2025-01-01T04:05:06Z</LocationChanged></Times>
                <Entry>
                  <UUID>{{Uuid(Guid.NewGuid())}}</UUID><IconID>12</IconID><Tags>work; shared</Tags>
                  <Times><CreationTime>2025-01-02T03:04:05Z</CreationTime><LastModificationTime>2025-02-03T04:05:06Z</LastModificationTime><LastAccessTime>2025-02-04T05:06:07Z</LastAccessTime><Expires>True</Expires><ExpiryTime>2026-03-04T05:06:07Z</ExpiryTime></Times>
                  <String><Key>Title</Key><Value>Mail &amp; identity</Value></String>
                  <String><Key>UserName</Key><Value>alice@example.test</Value></String>
                  <String><Key>Password</Key><Value>correct horse battery staple</Value></String>
                  <String><Key>URL</Key><Value>https://example.test</Value></String>
                  <String><Key>Notes</Key><Value>primary</Value></String>
                  <String><Key>RecoveryCode</Key><Value ProtectInMemory="True">secret-code</Value></String>
                  <CustomData><Item><Key>com.example.synthetic</Key><Value>synthetic XML custom value Ω</Value></Item><Item><Key>priority</Key><Value>7</Value></Item></CustomData>
                  <AutoType><Enabled>True</Enabled><DefaultSequence>{USERNAME}{TAB}{PASSWORD}</DefaultSequence><DataTransferObfuscation>1</DataTransferObfuscation></AutoType>
                  <Binary><Key>recovery.txt</Key><Value Ref="7" /></Binary>
                  <History><Entry><String><Key>Title</Key><Value>Old title</Value></String><String><Key>Password</Key><Value>old-password</Value></String><Times><LastModificationTime>2024-12-01T00:00:00Z</LastModificationTime></Times></Entry></History>
                </Entry>
              </Group>
              <Group><UUID>{{Uuid(vault.Trash.Id)}}</UUID><Name>Recycle Bin</Name><Entry><String><Key>Title</Key><Value>deleted item</Value></String></Entry></Group>
            </Group>
            """, $"<Generator>KeePass 2.61.1 synthetic</Generator>" +
            "<DatabaseName>Synthetic XML source</DatabaseName><DatabaseDescription>synthetic description</DatabaseDescription>" +
            "<DefaultUserName>synthetic-user</DefaultUserName><MaintenanceHistoryDays>42</MaintenanceHistoryDays><Color>#334455</Color>" +
            "<SettingsChanged>2026-12-20T10:06:00Z</SettingsChanged><DatabaseNameChanged>2026-12-20T10:04:00Z</DatabaseNameChanged>" +
            "<DatabaseDescriptionChanged>2026-12-20T10:05:00Z</DatabaseDescriptionChanged><DefaultUserNameChanged>2026-12-20T10:01:00Z</DefaultUserNameChanged>" +
            "<MasterKeyChanged>2026-12-20T10:00:00Z</MasterKeyChanged><MasterKeyChangeRec>42</MasterKeyChangeRec><MasterKeyChangeForce>84</MasterKeyChangeForce>" +
            "<RecycleBinEnabled>True</RecycleBinEnabled>" +
            $"<RecycleBinUUID>{Uuid(vault.Trash.Id)}</RecycleBinUUID>" +
            "<RecycleBinChanged>2026-12-20T10:02:00Z</RecycleBinChanged><EntryTemplatesGroup>AAAAAAAAAAAAAAAAAAAAAA==</EntryTemplatesGroup>" +
            "<EntryTemplatesGroupChanged>2026-12-20T10:03:00Z</EntryTemplatesGroupChanged>" +
            "<HistoryMaxItems>100</HistoryMaxItems><HistoryMaxSize>8388731</HistoryMaxSize>" +
            "<CustomData><Item><Key>com.example.metadata</Key><Value>synthetic XML metadata custom value</Value></Item></CustomData>" +
            "<MemoryProtection><ProtectTitle>True</ProtectTitle><ProtectUserName>False</ProtectUserName><ProtectPassword>True</ProtectPassword><ProtectURL>True</ProtectURL><ProtectNotes>False</ProtectNotes></MemoryProtection>" +
            "<LastSelectedGroup>AQAAAAAAAAAAAAAAAAAAAA==</LastSelectedGroup><LastTopVisibleGroup>AgAAAAAAAAAAAAAAAAAAAA==</LastTopVisibleGroup>" +
            "<LastSelectedEntry>AwAAAAAAAAAAAAAAAAAAAA==</LastSelectedEntry><LastTopVisibleEntry>BAAAAAAAAAAAAAAAAAAAAA==</LastTopVisibleEntry>" +
            $"<Binaries><Binary ID=\"7\" Compressed=\"True\">{Convert.ToBase64String(compressedAttachment)}</Binary></Binaries>");

        using var importPlan = ImportExportService.ImportKeePassXmlWithMetadata(xml, vault.Root.Id);
        Assert.NotNull(importPlan.SourceMetadata);
        KeePassXmlImportMetadata sourceMetadata = importPlan.SourceMetadata!;
        Assert.Equal("KeePass 2.61.1 synthetic", sourceMetadata.Generator);
        Assert.Equal("Synthetic XML source", sourceMetadata.DatabaseName);
        Assert.Equal("synthetic description", sourceMetadata.DatabaseDescription);
        Assert.Equal("synthetic-user", sourceMetadata.DefaultUserName);
        Assert.Equal(42, sourceMetadata.MaintenanceHistoryDays);
        Assert.Equal("#334455", sourceMetadata.DatabaseColor);
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password | PwStandardFieldProtection.Url,
            sourceMetadata.MemoryProtection);
        Assert.Equal(100, sourceMetadata.HistoryMaxItems);
        Assert.Equal(8388731, sourceMetadata.HistoryMaxSize);
        Assert.Equal("synthetic XML metadata custom value", sourceMetadata.CustomData["com.example.metadata"]);
        Assert.True(sourceMetadata.RecycleBinEnabled);
        Assert.Equal(vault.Trash.Id, sourceMetadata.RecycleBinUuid);
        Assert.Null(sourceMetadata.EntryTemplatesGroupUuid);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 6, 0, DateTimeKind.Utc), sourceMetadata.SettingsChanged);
        Assert.Equal(42, sourceMetadata.MasterKeyChangeRec);
        Assert.Equal(84, sourceMetadata.MasterKeyChangeForce);
        Assert.Equal(Guid.Parse("01000000-0000-0000-0000-000000000000"), sourceMetadata.LastSelectedGroupUuid);
        Assert.Equal(Guid.Parse("02000000-0000-0000-0000-000000000000"), sourceMetadata.LastTopVisibleGroupUuid);
        Assert.Equal(Guid.Parse("03000000-0000-0000-0000-000000000000"), sourceMetadata.LastSelectedEntryUuid);
        Assert.Equal(Guid.Parse("04000000-0000-0000-0000-000000000000"), sourceMetadata.LastTopVisibleEntryUuid);
        List<PwEntry> imported = importPlan.Entries.ToList();
        try
        {
            PwEntry entry = Assert.Single(imported);
            Assert.Equal("Mail & identity", entry.Title);
            Assert.Equal("correct horse battery staple", entry.Password);
            Assert.Equal("work; shared", entry.Tags);
            Assert.Equal(12, entry.IconIndex);
            Assert.Equal(new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc), entry.CreatedAt);
            Assert.Equal((DateTime?)new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), entry.ExpiryDate);
            Assert.Equal("{USERNAME}{TAB}{PASSWORD}", entry.AutoTypeSequence);
            Assert.Equal(1, entry.AutoTypeDataTransferObfuscation);
            Assert.Equal(new[] { "Accounts" }, entry.SourceGroupSegments);
            Assert.Equal(new[] { "{USERNAME}{ENTER}" }, entry.SourceGroupDefaultAutoTypeSequences);
            Assert.Equal(new bool?[] { false }, entry.SourceGroupAutoTypeRules);
            Assert.Equal(new bool?[] { true }, entry.SourceGroupSearchRules);
            Assert.Equal("secret-code", Assert.Single(entry.CustomFields).Value);
            Assert.True(entry.CustomFields.Single().IsProtected);
            Assert.Equal("synthetic XML custom value Ω", entry.CustomData["com.example.synthetic"]);
            Assert.Equal("7", entry.CustomData["priority"]);
            Assert.Equal("synthetic XML group custom value", importPlan.Groups.Single().CustomData["com.example.group"]);
            Assert.Equal("recovery.txt", Assert.Single(entry.Attachments).FileName);
            Assert.Equal(attachment, entry.Attachments.Single().Data);
            Assert.Equal("Old title", Assert.Single(entry.History).Title);

            var result = await vault.Storage.ImportEntriesAsync(imported, vault.Root.Id, vault.Crypto,
                sourceGroups: importPlan.Groups);
            Assert.Equal(1, result.EntriesImported);
            Assert.Equal(1, result.GroupsCreated);
            var page = await vault.Storage.LoadEntryPageAsync(vault.Crypto, new(SearchText: "Mail & identity"));
            PwEntry stored = Assert.Single(page.Entries);
            Assert.Equal("Accounts", page.Groups.Single(group => group.Id == stored.GroupId).Name);
            Assert.False(page.Groups.Single(group => group.Id == stored.GroupId).EnableAutoType);
            Assert.True(page.Groups.Single(group => group.Id == stored.GroupId).EnableSearching);
            var storedGroup = page.Groups.Single(group => group.Id == stored.GroupId);
            Assert.Equal("synthetic XML group custom value", storedGroup.CustomData["com.example.group"]);
            Assert.Equal(new DateTime(2025, 1, 1, 3, 4, 5, DateTimeKind.Utc), storedGroup.LastAccessAt);
            Assert.Equal(new DateTime(2026, 1, 1, 3, 4, 5, DateTimeKind.Utc), storedGroup.ExpiryDate);
            Assert.Equal(9, storedGroup.UsageCount);
            Assert.Equal(new DateTime(2025, 1, 1, 4, 5, 6, DateTimeKind.Utc), storedGroup.LocationChangedAt);
            Assert.Equal("{USERNAME}{ENTER}", await vault.Storage.LoadInheritedAutoTypeSequenceAsync(stored.GroupId, vault.Crypto));
            Assert.Empty((await vault.Storage.FindAutoTypeChoicesAsync(vault.Crypto, "Mail & identity")).Candidates);
            stored.ClearSecrets();
        }
        finally
        {
            foreach (PwEntry entry in imported) entry.ClearSecrets();
            CryptographicOperations.ZeroMemory(attachment);
            CryptographicOperations.ZeroMemory(compressedAttachment);
        }
    }

    [Fact]
    public async Task KeePassXmlGroupDefaultDoesNotChangeAnExistingGroupButIsKeptByImportedEntries()
    {
        using var vault = await TestVault.Create();
        var existingGroup = new PwGroup { Name = "Accounts", ParentId = vault.Root.Id, EnableAutoType = true };
        await vault.Storage.SaveGroupAsync(existingGroup, vault.Crypto);
        string xml = KeePassXml("""
            <Group><UUID>AAAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Root</Name>
              <Group><UUID>AQAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Accounts</Name>
                <DefaultAutoTypeSequence>{USERNAME}{ENTER}</DefaultAutoTypeSequence>
                <EnableAutoType>False</EnableAutoType><EnableSearching>True</EnableSearching>
                <Entry><UUID>AgAAAAAAAAAAAAAAAAAAAA==</UUID>
                  <String><Key>Title</Key><Value>synthetic imported entry</Value></String>
                </Entry>
              </Group>
            </Group>
            """);
        using var plan = ImportExportService.ImportKeePassXmlWithMetadata(xml, vault.Root.Id);
        List<PwEntry> entries = plan.TakeEntries();
        try
        {
            await vault.Storage.ImportEntriesAsync(entries, vault.Root.Id, vault.Crypto);
            var groups = await vault.Storage.LoadAllGroupsAsync(vault.Crypto);
            Assert.Null(groups.Single(group => group.Id == existingGroup.Id).DefaultAutoTypeSequence);
            Assert.True(groups.Single(group => group.Id == existingGroup.Id).EnableAutoType);
            Assert.True(groups.Single(group => group.Id == existingGroup.Id).EnableSearching);
            var page = await vault.Storage.LoadEntryPageAsync(vault.Crypto, new(SearchText: "synthetic imported entry"));
            Assert.Equal("{USERNAME}{ENTER}", Assert.Single(page.Entries).AutoTypeSequence);
        }
        finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); }
    }

    [Fact]
    public void KeePassXmlImportAcceptsExportProducedByKeePass()
    {
        using Stream stream = typeof(VaultSecurityTests).Assembly.GetManifestResourceStream(
            "SQLitePass.Tests.Fixtures.keepass-2.61.1-xml-export.xml")!;
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        List<PwEntry> imported = ImportExportService.ImportFromKeePassXml(reader.ReadToEnd(), Guid.NewGuid());
        try
        {
            PwEntry entry = Assert.Single(imported);
            Assert.Equal("KeePass 2.62 Ω fixture", entry.Title);
            Assert.Equal("synthetic-user", entry.UserName);
            Assert.Equal("synthetic-password-2.62", entry.Password);
            Assert.Equal("https://example.invalid/keepass-2.62", entry.Url);
            Assert.Equal("synthetic", entry.Tags);
            Assert.Equal("Accounts Ω", Assert.Single(entry.SourceGroupSegments!));
        }
        finally { foreach (PwEntry entry in imported) entry.ClearSecrets(); }
    }

    [Fact]
    public void KeePassXmlImportAppliesRootAutoTypeDefaultWhenEntryAndGroupsHaveNoOverride()
    {
        string xml = KeePassXml("""
            <Group><UUID>AAAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Root</Name>
              <DefaultAutoTypeSequence>{USERNAME}{ENTER}</DefaultAutoTypeSequence>
              <EnableAutoType>False</EnableAutoType><EnableSearching>False</EnableSearching>
              <Group><UUID>AQAAAAAAAAAAAAAAAAAAAA==</UUID><Name>Accounts</Name>
                <Entry><UUID>AgAAAAAAAAAAAAAAAAAAAA==</UUID>
                  <String><Key>Title</Key><Value>synthetic root-default entry</Value></String>
                </Entry>
              </Group>
            </Group>
            """);
        using var plan = ImportExportService.ImportKeePassXmlWithMetadata(xml, Guid.NewGuid());
        Assert.False(plan.RootEnableAutoType);
        Assert.False(plan.RootEnableSearching);
        List<PwEntry> imported = plan.TakeEntries();
        try
        {
            PwEntry entry = Assert.Single(imported);
            Assert.Equal("{USERNAME}{ENTER}", entry.AutoTypeSequence);
            Assert.Equal(new bool?[] { null }, entry.SourceGroupAutoTypeRules);
            Assert.Equal(new bool?[] { null }, entry.SourceGroupSearchRules);
        }
        finally { foreach (PwEntry entry in imported) entry.ClearSecrets(); }
    }

    [Fact]
    public void KeePassXmlImportPreservesStandardProtectionMarkersAndRejectsMalformedMarkers()
    {
        string marked = KeePassXml("""
            <Group><Name>Root</Name><Entry>
              <String><Key>Title</Key><Value ProtectInMemory="True">synthetic-title</Value></String>
              <String><Key>UserName</Key><Value>synthetic-user</Value></String>
              <String><Key>Password</Key><Value ProtectInMemory="False">synthetic-password</Value></String>
            </Entry></Group>
            """);
        List<PwEntry> imported = ImportExportService.ImportFromKeePassXml(marked, Guid.NewGuid());
        try
        {
            Assert.Equal(PwStandardFieldProtection.Title, Assert.Single(imported).StandardFieldProtection);
        }
        finally
        {
            foreach (PwEntry entry in imported) entry.ClearSecrets();
        }

        string malformed = KeePassXml("<Group><Name>Root</Name><Entry><String><Key>Title</Key><Value ProtectInMemory=\"maybe\">synthetic-title</Value></String></Entry></Group>");
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(malformed, Guid.NewGuid()));
    }

    [Fact]
    public void KeePassXmlImportRejectsDtd()
    {
        string xml = "<!DOCTYPE KeePassFile [<!ENTITY x SYSTEM 'file:///secret'>]><KeePassFile><Root><Group><Name>&x;</Name></Group></Root></KeePassFile>";
        Assert.Throws<System.Xml.XmlException>(() => ImportExportService.ImportFromKeePassXml(xml, Guid.NewGuid()));
    }

    [Fact]
    public void KeePassXmlImportRejectsUnrecognizedDocuments()
    {
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml("<NotKeePass />", Guid.NewGuid()));
    }

    [Fact]
    public void KeePassXmlImportRejectsEncryptedProtectedValuesAndDuplicateGroups()
    {
        string encrypted = KeePassXml("<Group><Name>Root</Name><Entry><String><Key>Password</Key><Value Protected=\"True\">AAAA</Value></String></Entry></Group>");
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(encrypted, Guid.NewGuid()));

        string duplicates = KeePassXml("<Group><Name>Root</Name><Group><Name>same</Name></Group><Group><Name>same</Name></Group></Group>");
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(duplicates, Guid.NewGuid()));
    }

    [Fact]
    public async Task KeePassXmlFileImportUsesStrictBoundedImportPipeline()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-keepass-{Guid.NewGuid():N}.xml");
        try
        {
            await File.WriteAllTextAsync(path, KeePassXml("<Group><Name>Root</Name><Entry><String><Key>Title</Key><Value>one</Value></String></Entry></Group>"), new UTF8Encoding(false));
            List<PwEntry> imported = await ImportExportService.ImportFromFileAsync(path, VaultImportFormat.KeePassXml, Guid.NewGuid());
            try { Assert.Equal("one", Assert.Single(imported).Title); }
            finally { foreach (PwEntry entry in imported) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task KeePassXmlFileImportRejectsNonUtf8BytesAndDeclarations()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-keepass-{Guid.NewGuid():N}.xml");
        try
        {
            await File.WriteAllBytesAsync(path, [0xFF, 0xFE, 0x3C, 0x00]);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                ImportExportService.ImportFromFileAsync(path, VaultImportFormat.KeePassXml, Guid.NewGuid()));

            await File.WriteAllTextAsync(path, "<?xml version=\"1.0\" encoding=\"UTF-16\"?><KeePassFile />", new UTF8Encoding(false));
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                ImportExportService.ImportFromFileAsync(path, VaultImportFormat.KeePassXml, Guid.NewGuid()));

            await File.WriteAllBytesAsync(path, [0xC3, 0x28]);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                ImportExportService.ImportFromFileAsync(path, VaultImportFormat.KeePassXml, Guid.NewGuid()));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void KeePassXmlImportRejectsExcessiveGroupDepthAndInvalidIconIds()
    {
        string nested = "<Group><Name>root</Name>";
        for (int index = 0; index < 64; index++) nested += $"<Group><Name>g{index}</Name>";
        for (int index = 0; index < 65; index++) nested += "</Group>";
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(KeePassXml(nested), Guid.NewGuid()));

        string invalidIcon = KeePassXml("<Group><Name>Root</Name><Entry><IconID>69</IconID></Entry></Group>");
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(invalidIcon, Guid.NewGuid()));
    }

    [Fact]
    public void KeePassXmlImportRejectsMissingAttachmentReferences()
    {
        string xml = KeePassXml("<Group><Name>Root</Name><Entry><Binary><Key>missing.bin</Key><Value Ref=\"91\" /></Binary></Entry></Group>");
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(xml, Guid.NewGuid()));
    }

    [Fact]
    public void KeePassXmlImportCapsRepeatedReferencesToLargeAttachments()
    {
        byte[] source = new byte[20 * 1024 * 1024];
        byte[] compressed = Gzip(source);
        try
        {
            string entries = string.Concat(Enumerable.Range(0, 4).Select(index =>
                $"<Entry><String><Key>Title</Key><Value>{index}</Value></String><Binary><Key>large.bin</Key><Value Ref=\"1\" /></Binary></Entry>"));
            string xml = KeePassXml($"<Group><Name>Root</Name>{entries}</Group>",
                $"<Binaries><Binary ID=\"1\" Compressed=\"True\">{Convert.ToBase64String(compressed)}</Binary></Binaries>");
            Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(xml, Guid.NewGuid()));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(source);
            CryptographicOperations.ZeroMemory(compressed);
        }
    }

    [Fact]
    public async Task KeePassXml2CheckedInFixtureImportsThroughBoundedFilePipeline()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-keepass-xml2-fixture-{Guid.NewGuid():N}.xml");
        try
        {
            await using Stream resource = typeof(VaultSecurityTests).Assembly
                .GetManifestResourceStream("SQLitePass.Tests.Fixtures.keepass-2.61.1-xml-export.xml")
                ?? throw new InvalidOperationException("The KeePass XML 2.x fixture resource is missing.");
            await using (var output = File.Create(path)) await resource.CopyToAsync(output);

            using VaultFileImportPlan plan = await ImportExportService.ImportFromFilePlanAsync(
                path, VaultImportFormat.KeePassXml, Guid.NewGuid());
            List<PwEntry> imported = plan.TakeEntries();
            try
            {
                PwEntry entry = Assert.Single(imported);
                Assert.Equal("KeePass 2.62 Ω fixture", entry.Title);
                Assert.Equal("synthetic-user", entry.UserName);
                Assert.Equal("synthetic-password-2.62", entry.Password);
                Assert.Equal("https://example.invalid/keepass-2.62", entry.Url);
                Assert.Equal("synthetic", entry.Tags);
                Assert.Equal("Accounts Ω", Assert.Single(entry.SourceGroupSegments!));
            }
            finally { foreach (PwEntry entry in imported) entry.ClearSecrets(); }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void KeePassXmlImportRejectsDuplicateEntryCustomData()
    {
        string xml = KeePassXml("<Group><Name>Root</Name><Entry>" +
            "<String><Key>Title</Key><Value>synthetic</Value></String>" +
            "<CustomData><Item><Key>duplicate</Key><Value>one</Value></Item><Item><Key>duplicate</Key><Value>two</Value></Item></CustomData>" +
            "</Entry></Group>");
        Assert.Throws<InvalidDataException>(() => ImportExportService.ImportFromKeePassXml(xml, Guid.NewGuid()));
    }

    private static string KeePassXml(string rootContent, string metaContent = "") =>
        $"<KeePassFile><Meta>{metaContent}</Meta><Root>{rootContent}</Root></KeePassFile>";
    private static string Uuid(Guid value) => Convert.ToBase64String(GuidRfc4122.ToBytes(value));

    private static byte[] Gzip(byte[] bytes)
    {
        using var result = new MemoryStream();
        using (var gzip = new GZipStream(result, CompressionLevel.SmallestSize, leaveOpen: true)) gzip.Write(bytes);
        return result.ToArray();
    }
}
