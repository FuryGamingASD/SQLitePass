using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DgNet.Keepass;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using KdbxDatabase = DgNet.Keepass.Database;
using KdbxEntry = DgNet.Keepass.Entry;
using KdbxGroup = DgNet.Keepass.Group;

namespace SQLitePass.Tests;

public sealed class KdbxImportTests
{
    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-kdbx4-" + Guid.NewGuid().ToString("N"));
        public Scratch() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            string root = System.IO.Path.GetFullPath(Path);
            if (!root.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(root).StartsWith("SQLitePass-kdbx4-", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing to remove an unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private sealed class InlineProgress(Action<VaultImportProgress> report) : IProgress<VaultImportProgress>
    { public void Report(VaultImportProgress value) => report(value); }

    private sealed class CapturingKdf : IKdf
    {
        public byte[]? Input { get; private set; }
        public byte[] Transform(byte[] rawKey)
        {
            Input = rawKey;
            return SHA256.HashData(rawKey);
        }
        public VariantMap Parameters() => throw new NotSupportedException();
    }

    private const string SourcePassword = "synthetic KDBX fixture only";

    [Theory]
    [InlineData(Argon2Version.Version10, Argon2Type.D)]
    [InlineData(Argon2Version.Version13, Argon2Type.D)]
    [InlineData(Argon2Version.Version10, Argon2Type.Id)]
    [InlineData(Argon2Version.Version13, Argon2Type.Id)]
    public async Task ImportsAndExportsBothKeePassArgon2Versions(Argon2Version version, Argon2Type type)
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 1,
            kdf: new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1, type, version));

        using var sourceDatabase = new KdbxDatabase(source, SourcePassword);
        sourceDatabase.Open();
        Assert.Equal(version, Assert.IsType<Argon2Kdf>(sourceDatabase.Settings.Kdf).Version);

        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Contains(plan.Entries, entry => entry.Title == "KDBX Ω entry");
        using var master = new MasterKey("synthetic Argon2 version destination");
        string vaultPath = System.IO.Path.Combine(scratch.Path, "argon-version.kpd");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, vaultPath, master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;

        string exportPath = System.IO.Path.Combine(scratch.Path, "argon-version-export.kdbx");
        await session.Storage.ExportKdbxAsync(exportPath, session.Crypto, SourcePassword,
            options: new KdbxExportOptions
            {
                Argon2Version = version,
                KeyDerivation = type == Argon2Type.D ? KdbxExportKeyDerivation.Argon2d : KdbxExportKeyDerivation.Argon2id,
                Argon2Iterations = 1,
                Argon2MemoryKib = 8192,
                Argon2Parallelism = 1
            });

        using var exportedDatabase = new KdbxDatabase(exportPath, SourcePassword);
        exportedDatabase.Open();
        Assert.Equal(version, Assert.IsType<Argon2Kdf>(exportedDatabase.Settings.Kdf).Version);
        Assert.NotNull(exportedDatabase.FindEntry("KDBX Ω entry"));
        using var exportedPlan = await KdbxImportService.ReadAsync(exportPath, SourcePassword);
        Assert.Contains(exportedPlan.Entries, entry => entry.Title == "KDBX Ω entry");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RoundTripsSystemNavigationAndNestedRecycleGroups(bool enabled)
    {
        using var scratch = new Scratch();
        string source = System.IO.Path.Combine(scratch.Path, "source.kdbx");
        Guid rootEntryId = Guid.NewGuid(), binEntryId = Guid.NewGuid(), nestedEntryId = Guid.NewGuid();
        Guid binId = Guid.NewGuid(), nestedId = Guid.NewGuid(), emptyId = Guid.NewGuid();
        using (var database = KdbxDatabase.Create(SourcePassword, new Settings
        {
            Format = KdbxFormat.Kdbx4, Kdf = new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        }))
        {
            var rootEntry = new KdbxEntry { Uuid = rootEntryId, Title = "Root synthetic" };
            var binEntry = new KdbxEntry { Uuid = binEntryId, Title = "Bin synthetic" };
            var nestedEntry = new KdbxEntry { Uuid = nestedEntryId, Title = "Nested synthetic", Password = "synthetic" };
            var bin = new KdbxGroup { Uuid = binId, Name = "Bin" };
            var nested = new KdbxGroup { Uuid = nestedId, Name = "Nested", EnableSearching = true, EnableAutoType = true };
            var empty = new KdbxGroup { Uuid = emptyId, Name = "Empty", Notes = "synthetic note" };
            database.RootGroup.AddEntry(rootEntry); database.RootGroup.LastTopVisibleEntryUuid = rootEntryId;
            bin.AddEntry(binEntry); bin.LastTopVisibleEntryUuid = binEntryId;
            nested.AddEntry(nestedEntry); nested.LastTopVisibleEntryUuid = nestedEntryId;
            nested.AddGroup(empty); bin.AddGroup(nested); database.RootGroup.AddGroup(bin);
            database.Metadata.RecycleBinEnabled = enabled; database.Metadata.RecycleBinUuid = binId;
            database.Metadata.LastSelectedGroupUuid = nestedId; database.Metadata.LastTopVisibleGroupUuid = binId;
            database.Metadata.LastSelectedEntryUuid = nestedEntryId; database.Metadata.LastTopVisibleEntryUuid = rootEntryId;
            database.SaveAs(source);
        }
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Equal(2, plan.RecycleBinGroups.Count);
        Assert.Equal(rootEntryId, plan.RootGroup.LastTopVisibleEntrySourceKeePassUuid);
        Assert.Equal(binEntryId, plan.RecycleBinGroup!.LastTopVisibleEntrySourceKeePassUuid);
        using var master = new MasterKey("synthetic navigation vault");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Local bin");
        await using var session = created.Session;
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var root = groups.Single(group => group.Id == session.Metadata.RootGroupId);
        var binGroup = groups.Single(group => group.Id == session.Metadata.RecycleBinGroupId);
        var nestedGroup = groups.Single(group => group.KeePassUuid == nestedId);
        Assert.True(nestedGroup.IsRecycleBin); Assert.Equal(binGroup.Id, nestedGroup.ParentId);
        Assert.Equal(nestedGroup.Id, session.Metadata.KeePassLastSelectedGroupId);
        Assert.Equal(binGroup.Id, session.Metadata.KeePassLastTopVisibleGroupId);
        Assert.NotNull(root.KeePassLastTopVisibleEntryId); Assert.NotNull(binGroup.KeePassLastTopVisibleEntryId);
        Assert.Empty((await session.Storage.LoadEntryPageAsync(session.Crypto, new(SearchText: "Nested synthetic"))).Entries);
        Assert.Empty((await session.Storage.FindAutoTypeChoicesAsync(session.Crypto, "Nested synthetic")).Candidates);
        string output = System.IO.Path.Combine(scratch.Path, "roundtrip.kdbx");
        await session.Storage.ExportKdbxAsync(output, session.Crypto, SourcePassword);
        using var exported = new KdbxDatabase(output, SourcePassword);
        exported.Open();
        Assert.Equal(enabled, exported.Metadata.RecycleBinEnabled);
        Assert.Equal(binId, exported.Metadata.RecycleBinUuid);
        Assert.Equal(nestedId, exported.Metadata.LastSelectedGroupUuid);
        Assert.Equal(binId, exported.Metadata.LastTopVisibleGroupUuid);
        Assert.Equal(nestedEntryId, exported.Metadata.LastSelectedEntryUuid);
        Assert.Equal(rootEntryId, exported.RootGroup.LastTopVisibleEntryUuid);
        Assert.Equal(binEntryId, exported.FindGroup("Local bin")!.LastTopVisibleEntryUuid);
        Assert.Equal(nestedEntryId, exported.FindGroup("Nested")!.LastTopVisibleEntryUuid);
        Assert.Equal("synthetic note", exported.FindGroup("Empty")!.Notes);
    }

    [Theory]
    [InlineData(true, "icon")]
    [InlineData(false, "icon")]
    [InlineData(true, "reference")]
    [InlineData(false, "reference")]
    [InlineData(true, "counter")]
    [InlineData(false, "counter")]
    [InlineData(false, "sequence")]
    [InlineData(false, "tags")]
    [InlineData(true, "alias")]
    public async Task RejectsInvalidSystemGroupBeforeVaultCreation(bool root, string problem)
    {
        using var scratch = new Scratch();
        string path = System.IO.Path.Combine(scratch.Path, "invalid-group.kdbx");
        using (var database = KdbxDatabase.Create(SourcePassword, new Settings
        {
            Cipher = CipherAlgorithm.ChaCha20,
            Kdf = new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        }))
        {
            var bin = new KdbxGroup { Name = "Synthetic bin" };
            database.RootGroup.AddGroup(bin);
            database.Metadata.RecycleBinUuid = bin.Uuid;
            database.RootGroup.AddEntry(new KdbxEntry { Title = "Synthetic active entry" });
            var group = root ? database.RootGroup : bin;
            switch (problem)
            {
                case "icon": group.IconId = 69; break;
                case "reference": group.CustomIconUuid = Guid.NewGuid(); break;
                case "counter": group.Times.UsageCount = -1; break;
                case "sequence": group.DefaultAutoTypeSequence = new string('x', 4097); break;
                case "tags": group.Tags = "invalid\ntag"; break;
                case "alias": database.Metadata.RecycleBinUuid = database.RootGroup.Uuid; break;
                default: throw new ArgumentOutOfRangeException(nameof(problem));
            }
            database.SaveAs(path);
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(path, SourcePassword));
    }

    [Fact]
    public async Task PreservesSystemGroupMetadataWithoutActiveEntriesAndClearsImportPlan()
    {
        using var scratch = new Scratch();
        string path = System.IO.Path.Combine(scratch.Path, "system.kdbx");
        Guid icon = Guid.NewGuid();
        var changed = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
        using (var database = KdbxDatabase.Create(SourcePassword, new Settings
        {
            Cipher = CipherAlgorithm.ChaCha20,
            Kdf = new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        }))
        {
            database.Metadata.CustomIcons.Add(new CustomIcon { Uuid = icon, Name = "Synthetic", Data = [1, 2, 3] });
            database.RootGroup.CustomIconUuid = icon;
            database.RootGroup.IconId = 49;
            database.RootGroup.IsExpanded = false;
            var bin = new KdbxGroup
            {
                Name = "Source bin", Tags = "inactive", CustomIconUuid = icon, IconId = 42, IsExpanded = false,
                DefaultAutoTypeSequence = "{USERNAME}{TAB}", EnableSearching = false, EnableAutoType = false
            };
            bin.CustomData.Add("fixture", "synthetic");
            bin.Times.LastModificationTime = changed;
            bin.Times.UsageCount = 8;
            bin.Times.Expires = true;
            bin.Times.ExpiryTime = changed.AddYears(1);
            database.RootGroup.AddGroup(bin);
            database.Metadata.RecycleBinEnabled = true;
            database.Metadata.RecycleBinUuid = bin.Uuid;
            database.SaveAs(path);
        }
        using var plan = await KdbxImportService.ReadAsync(path, SourcePassword);
        Assert.Empty(plan.Groups);
        Assert.Empty(plan.Entries);
        Assert.Contains("KdbxPreservedGroupTags", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupCustomData", plan.Report.PreservedData);
        var sourceBin = Assert.IsType<VaultImportGroup>(plan.RecycleBinGroup);
        using var master = new MasterKey("synthetic system group test");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, System.IO.Path.Combine(scratch.Path, "system.kpd"),
            master, new AppSettings { EnableDualFileBackup = false }, "General", "Local bin");
        await using var session = created.Session;
        plan.Dispose();
        Assert.Empty(sourceBin.CustomData);
        Assert.Empty(sourceBin.Tags);
        Assert.Null(sourceBin.DefaultAutoTypeSequence);

        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        var root = Assert.Single(groups, g => g.IsRoot);
        var trash = Assert.Single(groups, g => g.IsRecycleBin);
        Assert.Equal(root.Id, trash.ParentId);
        Assert.Equal("Local bin", trash.Name);
        Assert.Equal(49, root.IconIndex);
        Assert.Equal(icon, root.CustomIconUuid);
        Assert.False(root.IsExpanded);
        Assert.Equal(42, trash.IconIndex);
        Assert.Equal(icon, trash.CustomIconUuid);
        Assert.False(trash.IsExpanded);
        Assert.Equal("inactive", trash.Tags);
        Assert.Equal("synthetic", trash.CustomData["fixture"]);
        Assert.Equal(changed, trash.UpdatedAt);
        Assert.Equal(8, trash.UsageCount);
        Assert.Equal(changed.AddYears(1), trash.ExpiryDate);
        Assert.False(trash.EnableSearching);
        Assert.False(trash.EnableAutoType);
        Assert.Equal("{USERNAME}{TAB}", trash.DefaultAutoTypeSequence);

        string output = System.IO.Path.Combine(scratch.Path, "system-export.kdbx");
        await session.Storage.ExportKdbxAsync(output, session.Crypto, SourcePassword);
        using var roundTrip = await KdbxImportService.ReadAsync(output, SourcePassword);
        var exportedBin = Assert.IsType<VaultImportGroup>(roundTrip.RecycleBinGroup);
        Assert.Equal(root.KeePassUuid, roundTrip.RootGroup.SourceKeePassUuid);
        Assert.Equal(icon, roundTrip.RootGroup.CustomIconUuid);
        Assert.Equal(trash.KeePassUuid, exportedBin.SourceKeePassUuid);
        Assert.Equal(icon, exportedBin.CustomIconUuid);
        Assert.Equal("inactive", exportedBin.Tags);
        Assert.Equal("synthetic", exportedBin.CustomData["fixture"]);
        Assert.Equal(changed, exportedBin.UpdatedAt);
        Assert.False(exportedBin.EnableAutoType);
    }

    [Fact]
    public async Task RejectsDuplicateKeePassUuidsBeforeBuildingAnImportPlan()
    {
        using var scratch = new Scratch();
        string source = System.IO.Path.Combine(scratch.Path, "duplicate-uuids.kdbx");
        Guid duplicateUuid = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        using (var database = KdbxDatabase.Create(SourcePassword, new Settings
        {
            Cipher = CipherAlgorithm.ChaCha20,
            Kdf = new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        }))
        {
            var group = new KdbxGroup { Name = "Duplicate UUID group", Uuid = duplicateUuid };
            group.AddEntry(new KdbxEntry { Title = "Duplicate UUID entry", Uuid = duplicateUuid });
            database.RootGroup.AddGroup(group);
            database.SaveAs(source);
        }

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(source, SourcePassword));
        Assert.Contains("duplicato", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RejectsGroupNavigationThatDoesNotPointToADirectEntry()
    {
        using var scratch = new Scratch();
        string source = System.IO.Path.Combine(scratch.Path, "invalid-group-navigation.kdbx");
        using (var database = KdbxDatabase.Create(SourcePassword, new Settings
        {
            Cipher = CipherAlgorithm.ChaCha20,
            Kdf = new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        }))
        {
            var group = new KdbxGroup { Name = "Navigation fixture" };
            group.AddEntry(new KdbxEntry { Title = "Direct entry" });
            group.LastTopVisibleEntryUuid = Guid.NewGuid();
            database.RootGroup.AddGroup(group);
            database.SaveAs(source);
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(source, SourcePassword));
    }

    [Fact]
    public void KdbxKeyOwnersClearBuffersWhenDisposedAndDerivationClearsCompositeKeyCopy()
    {
        var capturingKdf = new CapturingKdf();
        var derived = DerivedKey.Derive(new CompositeKey("synthetic lifecycle password"), capturingKdf);
        Assert.NotNull(capturingKdf.Input);
        Assert.All(capturingKdf.Input!, value => Assert.Equal((byte)0, value));

        byte[] derivedBytes = derived.GetRawKey();
        byte[] masterSeed = RandomNumberGenerator.GetBytes(32);
        var encryption = new EncryptionKey(masterSeed, derived);
        byte[] encryptionBytes = encryption.GetKey();
        byte[] hmacBytes = encryption.GetHmacKey();
        encryption.Dispose();
        Assert.All(encryptionBytes, value => Assert.Equal((byte)0, value));
        Assert.All(hmacBytes, value => Assert.Equal((byte)0, value));
        Assert.Throws<ObjectDisposedException>(() => encryption.GetKey());
        Assert.Throws<ObjectDisposedException>(() => encryption.GetHmacKey());

        derived.Dispose();
        Assert.All(derivedBytes, value => Assert.Equal((byte)0, value));
        Assert.Throws<ObjectDisposedException>(() => derived.GetRawKey());

        byte[] streamKey = RandomNumberGenerator.GetBytes(64);
        var protectedStream = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, streamKey);
        protectedStream.Dispose();
        Assert.All(streamKey, value => Assert.Equal((byte)0, value));
        Assert.Throws<ObjectDisposedException>(() => protectedStream.Process([]));

        byte[] cipherKey = RandomNumberGenerator.GetBytes(32);
        byte[] iv = RandomNumberGenerator.GetBytes(12);
        var cipher = new SymmetricCipher(CipherAlgorithm.ChaCha20, cipherKey, iv);
        cipher.Dispose();
        Assert.Throws<ObjectDisposedException>(() => cipher.CreateDecryptingStream(new MemoryStream()));
        Assert.Contains(cipherKey, value => value != 0);
        Assert.Contains(iv, value => value != 0);
    }

    [Fact]
    public async Task ImportsEncryptedKdbx4IntoNewVaultAndReportsPreservedAndUnsupportedData()
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 1, dataTransferObfuscation: 1);
        byte[] sourceHash = SHA256.HashData(File.ReadAllBytes(source));
        byte[] encrypted = File.ReadAllBytes(source);
        Assert.DoesNotContain("synthetic-password", Encoding.Latin1.GetString(encrypted));

        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Equal("4.1", plan.Report.FormatVersion);
        Assert.Equal(1, plan.Report.EntriesImported);
        Assert.Equal(2, plan.Report.GroupsImported);
        Assert.Equal(0, plan.Report.RecycleBinEntriesSkipped);
        Assert.Single(plan.RecycleBinEntries);
        Assert.Contains("KdbxPreservedAttachments", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedDefaultUserName", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedDatabaseDescription", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedDatabaseName", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupNotes", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupAutoTypeDefaults", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupBehaviorRules", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupTags", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedRecycleBinEntries", plan.Report.PreservedData);
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedGroupNotes");
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedRecycleBinEntries");
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedDatabaseMetadata");
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedAttachmentProtectionFlags");
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedDefaultFolderIcons");
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedUsageAndMoveDates");
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedGroupDates");
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedStandardFieldProtectionFlags");
        Assert.Contains("KdbxPreservedCustomIcons", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedEntryCustomData", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupCustomData", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedMetadataCustomData", plan.Report.PreservedData);

        using var destinationMaster = new MasterKey("new synthetic SQLitePass password");
        string destination = System.IO.Path.Combine(scratch.Path, "imported.kpd");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, destination,
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        Assert.Equal("synthetic-default-user", session.Metadata.DefaultUserName);
        Assert.Equal(42, session.Metadata.KeePassMaintenanceHistoryDays);
        Assert.Equal("#334455", session.Metadata.KeePassDatabaseColor);
        Assert.Equal(new DateTime(2026, 12, 20, 11, 0, 0, DateTimeKind.Utc), session.Metadata.KeePassDatabaseNameChanged);
        Assert.Equal(new DateTime(2026, 12, 20, 11, 1, 0, DateTimeKind.Utc), session.Metadata.KeePassDatabaseDescriptionChanged);
        Assert.Equal(new DateTime(2026, 12, 20, 11, 2, 0, DateTimeKind.Utc), session.Metadata.KeePassSettingsChanged);
        Assert.Equal("Synthetic encrypted import fixture", session.Metadata.VaultName);
        Assert.Equal("Synthetic encrypted KeePass database description Ω", session.Metadata.Description);
        Assert.Equal("Synthetic encrypted KeePass database description Ω", await session.Storage.LoadDescriptionAsync());
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password | PwStandardFieldProtection.Url,
            session.Metadata.KeePassMemoryProtection);
        Assert.Equal("KeePass synthetic fixture", session.Metadata.KeePassGenerator);
        Assert.Equal(new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc), session.Metadata.KeePassMasterKeyChanged);
        Assert.Equal(3, session.Metadata.KeePassMasterKeyChangeRec);
        Assert.Equal(-1, session.Metadata.KeePassMasterKeyChangeForce);
        Assert.Equal(new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc), session.Metadata.KeePassDefaultUserNameChanged);
        Assert.Equal(new DateTime(2026, 12, 20, 12, 1, 0, DateTimeKind.Utc), session.Metadata.KeePassRecycleBinChanged);
        Assert.Equal(new DateTime(2026, 12, 20, 12, 2, 0, DateTimeKind.Utc), session.Metadata.KeePassEntryTemplatesGroupChanged);
        Assert.True(session.Metadata.KeePassRecycleBinEnabled);
        Assert.Equal("synthetic metadata custom value", session.Metadata.KeePassCustomData["com.example.metadata"]);
        Assert.Contains("KdbxPreservedRecycleBinEnabled", plan.Report.PreservedData);
        Assert.Equal("4.1", created.Report.FormatVersion);
        Assert.True(File.Exists(destination));
        Assert.Equal(destination, session.Storage.FilePath);
        Assert.True(await session.Storage.CheckDatabaseIntegrityAsync());
        Assert.Equal(sourceHash, SHA256.HashData(File.ReadAllBytes(source)));

        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        Assert.Contains("KdbxPreservedLastSelectedEntry", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedLastTopVisibleEntry", plan.Report.PreservedData);
        Assert.Equal(new[] { "Accounts/Personal" },
            GroupPath(snapshot.Groups, session.Metadata.KeePassLastSelectedGroupId!.Value, session.Metadata.RootGroupId!.Value));
        Assert.Equal(new[] { "Accounts/Personal", "Ω" },
            GroupPath(snapshot.Groups, session.Metadata.KeePassLastTopVisibleGroupId!.Value, session.Metadata.RootGroupId!.Value));
        var imported = Assert.Single(snapshot.Entries, entry => entry.GroupId != session.Metadata.RecycleBinGroupId);
        Assert.Equal(imported.Id, session.Metadata.KeePassLastSelectedEntryId);
        Assert.Equal(imported.Id, session.Metadata.KeePassLastTopVisibleEntryId);
        Assert.Equal("KDBX Ω entry", imported.Title);
        Assert.Equal("synthetic-password", imported.Password);
        Assert.Equal("https://example.invalid/kdbx", imported.Url);
        Assert.Equal("αβγ notes", imported.Notes);
        Assert.Equal("one;two", imported.Tags);
        Assert.Equal("#123456", imported.ForegroundColor);
        Assert.Equal("#ABCDEF", imported.BackgroundColor);
        Assert.Equal(7, imported.UsageCount);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 30, 0, DateTimeKind.Utc), imported.LocationChangedAt);
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.UserName | PwStandardFieldProtection.Url,
            imported.StandardFieldProtection);
        Assert.NotEqual(Guid.Empty, imported.CustomIconUuid);
        Assert.Equal(imported.CustomIconUuid, snapshot.Metadata.CustomIcons.Single().Uuid);
        Assert.Equal(imported.CustomIconUuid, snapshot.Groups.Single(group => group.Name == "Accounts/Personal").CustomIconUuid);
        Assert.Equal("{USERNAME}{TAB}{PASSWORD}{ENTER}", imported.AutoTypeSequence);
        Assert.Equal(1, imported.AutoTypeDataTransferObfuscation);
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedAdvancedAutoType");
        Assert.Equal(new[] { "Accounts/Personal", "Ω" },
            GroupPath(snapshot.Groups, imported.GroupId, session.Metadata.RootGroupId!.Value));
        Assert.Equal("{USERNAME}{ENTER}", await session.Storage.LoadInheritedAutoTypeSequenceAsync(imported.GroupId, session.Crypto));
        PwGroup rootGroup = snapshot.Groups.Single(group => group.Id == session.Metadata.RootGroupId);
        Assert.Equal("synthetic root group note", rootGroup.Notes);
        Assert.Equal("root-tag", rootGroup.Tags);
        Assert.Equal("synthetic root custom value", rootGroup.CustomData["com.example.root"]);
        Assert.Equal(new DateTime(2026, 12, 17, 7, 14, 0, DateTimeKind.Utc), rootGroup.CreatedAt);
        Assert.Equal(new DateTime(2026, 12, 18, 8, 14, 0, DateTimeKind.Utc), rootGroup.UpdatedAt);
        Assert.Equal(new DateTime(2026, 12, 19, 9, 14, 0, DateTimeKind.Utc), rootGroup.LastAccessAt);
        Assert.Equal(new DateTime(2027, 12, 18, 8, 14, 0, DateTimeKind.Utc), rootGroup.ExpiryDate);
        Assert.Equal(17, rootGroup.UsageCount);
        Assert.Equal(new DateTime(2026, 12, 19, 10, 14, 0, DateTimeKind.Utc), rootGroup.LocationChangedAt);
        Assert.Equal("{URL}{ENTER}", rootGroup.DefaultAutoTypeSequence);
        Assert.False(rootGroup.EnableSearching);
        PwGroup importedAccounts = snapshot.Groups.Single(group => group.Name == "Accounts/Personal");
        Assert.Equal("synthetic group note", importedAccounts.Notes);
        Assert.Equal("accounts;private", importedAccounts.Tags);
        Assert.Equal("synthetic group custom value", importedAccounts.CustomData["com.example.group"]);
        Assert.Equal(new DateTime(2026, 12, 18, 8, 15, 0, DateTimeKind.Utc), importedAccounts.CreatedAt);
        Assert.Equal(new DateTime(2026, 12, 19, 9, 20, 0, DateTimeKind.Utc), importedAccounts.UpdatedAt);
        Assert.Equal(new DateTime(2026, 12, 19, 10, 21, 0, DateTimeKind.Utc), importedAccounts.LastAccessAt);
        Assert.Equal(new DateTime(2027, 12, 19, 9, 20, 0, DateTimeKind.Utc), importedAccounts.ExpiryDate);
        Assert.Equal(11, importedAccounts.UsageCount);
        Assert.Equal(new DateTime(2026, 12, 19, 11, 22, 0, DateTimeKind.Utc), importedAccounts.LocationChangedAt);
        Assert.Equal(0, importedAccounts.SortOrder);
        Assert.False(importedAccounts.EnableAutoType);
        Assert.True(importedAccounts.EnableSearching);
        Assert.Equal(13, importedAccounts.IconIndex);
        Assert.False(importedAccounts.IsExpanded);
        Assert.True(snapshot.Groups.Single(group => group.Name == "Ω").EnableSearching);
        Assert.Equal("synthetic recycle bin note", snapshot.Groups.Single(group => group.Id == session.Metadata.RecycleBinGroupId).Notes);
        var importedRecycleBinEntry = Assert.Single(snapshot.Entries, entry =>
            entry.GroupId == session.Metadata.RecycleBinGroupId && entry.Title == "Deleted fixture entry");
        Assert.Equal("deleted fixture secret", importedRecycleBinEntry.Password);
        var archived = Assert.Single(snapshot.Groups, group => group.ParentId == session.Metadata.RecycleBinGroupId);
        Assert.Equal("Archived", archived.Name);
        Assert.True(archived.IsRecycleBin);
        Assert.Equal("synthetic nested recycle group note", archived.Notes);
        Assert.Empty((await session.Storage.FindAutoTypeChoicesAsync(session.Crypto, "KDBX Ω entry")).Candidates);
        Assert.Single((await session.Storage.LoadEntryPageAsync(session.Crypto, new(SearchText: "KDBX Ω entry"))).Entries);
        var recoveryField = Assert.Single(imported.CustomFields, field => field.Key == "recovery-key");
        Assert.Equal("protected synthetic field", recoveryField.Value);
        Assert.True(recoveryField.IsProtected);
        Assert.Equal("{REF:U@T:KDBX Ω entry}", Assert.Single(imported.CustomFields, field => field.Key == "reference-template").Value);
        Assert.Equal("synthetic custom value Ω", imported.CustomData["com.example.synthetic"]);
        Assert.Equal("7", imported.CustomData["priority"]);
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedKeePassReferences");
        var importedAttachment = Assert.Single(imported.Attachments);
        Assert.Equal(new byte[] { 0x11, 0x22, 0x33 }, importedAttachment.Data);
        Assert.True(importedAttachment.IsProtected);
        Assert.Single(imported.History);
        Assert.Equal("previous synthetic-password", imported.History[0].Password);
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedRecycleBinEntries");
    }

    [Fact]
    public async Task ImportsKdbxWithOnlyEmptyGroupsIntoNewVault()
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 0);
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Equal(0, plan.Report.EntriesImported);
        Assert.Equal(2, plan.Report.GroupsImported);
        Assert.Contains("KdbxPreservedActiveFolderHierarchy", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupAutoTypeDefaults", plan.Report.PreservedData);
        Assert.Contains("KdbxPreservedGroupBehaviorRules", plan.Report.PreservedData);
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedEmptyGroups");

        using var destinationMaster = new MasterKey("new synthetic SQLitePass password");
        string destination = System.IO.Path.Combine(scratch.Path, "empty-groups-import.kpd");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, destination,
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        Assert.DoesNotContain(snapshot.Entries, entry => entry.GroupId != session.Metadata.RecycleBinGroupId);
        Assert.Single(snapshot.Entries, entry => entry.GroupId == session.Metadata.RecycleBinGroupId);
        PwGroup general = snapshot.Groups.Single(group => group.Name == "General");
        PwGroup accounts = snapshot.Groups.Single(group => group.Name == "Accounts/Personal");
        PwGroup nested = snapshot.Groups.Single(group => group.Name == "Ω");
        Assert.Equal(general.Id, accounts.ParentId);
        Assert.Equal(accounts.Id, nested.ParentId);
        Assert.Equal("{USERNAME}{ENTER}", accounts.DefaultAutoTypeSequence);
        Assert.False(accounts.EnableAutoType);
        Assert.True(accounts.EnableSearching);
        Assert.True(await session.Storage.CheckDatabaseIntegrityAsync());
    }

    [Fact]
    public async Task ImportsRootNotesOnlyKdbxIntoNewVault()
    {
        using var scratch = new Scratch();
        string source = System.IO.Path.Combine(scratch.Path, "root-notes-only.kdbx");
        using (var database = KdbxDatabase.Create(SourcePassword, new Settings
        {
            Cipher = CipherAlgorithm.ChaCha20,
            Kdf = new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        }))
        {
            database.RootGroup.Notes = "synthetic root-only group notes";
            database.SaveAs(source);
        }

        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Empty(plan.Entries);
        Assert.Empty(plan.Groups);
        Assert.Contains("KdbxPreservedGroupNotes", plan.Report.PreservedData);

        using var destinationMaster = new MasterKey("new synthetic root-notes-only password");
        var created = await KdbxImportService.CreateNewVaultAsync(plan,
            System.IO.Path.Combine(scratch.Path, "root-notes-only.kpd"), destinationMaster,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        PwGroup root = Assert.Single(await session.Storage.LoadAllGroupsAsync(session.Crypto), group => group.IsRoot);
        Assert.Equal("synthetic root-only group notes", root.Notes);
    }

    [Theory]
    [InlineData("real-keepass-2.62-kdbx3-fixture.kdbx", "3.1")]
    [InlineData("real-keepass-2.62-fixture.kdbx", "4.0")]
    [InlineData("real-keepass-2.61.1-kdbx41-fixture.kdbx", "4.1")]
    public async Task ImportsRichKeePassProducerFixtureIntoAuthenticatedVault(string fileName, string version)
    {
        const string sequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}";
        const string password = "synthetic-password-2.62";
        bool isVersion41 = version == "4.1";
        using var scratch = new Scratch();
        string source = System.IO.Path.Combine(scratch.Path, fileName);
        using (var fixture = typeof(KdbxImportTests).Assembly.GetManifestResourceStream("SQLitePass.Tests.Fixtures." + fileName)!)
        using (var output = File.Create(source))
            await fixture.CopyToAsync(output);

        byte[] encryptedSource = File.ReadAllBytes(source);
        Assert.DoesNotContain(password, Encoding.Latin1.GetString(encryptedSource));
        Assert.DoesNotContain("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Encoding.Latin1.GetString(encryptedSource));
        using var plan = await KdbxImportService.ReadAsync(source, "synthetic KeePass 2.62 fixture only");
        Assert.Equal(version, plan.Report.FormatVersion);
        Assert.Equal(1, plan.Report.EntriesImported);
        Assert.Equal(1, plan.Report.GroupsImported);
        Assert.Single(plan.DeletedObjects);
        Assert.Equal(VaultMetadata.DefaultHistoryMaxItems, plan.HistoryMaxItems);
        Assert.Equal(VaultMetadata.DefaultHistoryMaxSize, plan.HistoryMaxSize);
        Assert.Contains("KdbxPreservedAttachments", plan.Report.PreservedData);
        var group = Assert.Single(plan.Groups);
        Assert.Equal(["Accounts Ω"], group.Path);
        Assert.Equal(49, group.IconIndex);
        Assert.Equal(!isVersion41, group.IsExpanded);
        Assert.Equal(isVersion41 ? "fixture-group" : "", group.Tags);
        Assert.Equal("Synthetic group notes Ω", group.Notes);
        Assert.Equal(sequence, group.DefaultAutoTypeSequence);
        Assert.True(group.EnableAutoType);
        Assert.True(group.EnableSearching);
        var entry = Assert.Single(plan.Entries);
        Assert.Equal(sequence, Assert.Single(entry.SourceGroupDefaultAutoTypeSequences!));
        CheckEntry(entry);
        if (isVersion41)
        {
            var icon = Assert.Single(plan.CustomIcons);
            Assert.Equal("Synthetic pixel", icon.Name);
            Assert.NotEmpty(icon.Data);
            Assert.NotEqual(Guid.Empty, icon.Uuid);
            Assert.Equal(icon.Uuid, group.CustomIconUuid);
            Assert.Equal(icon.Uuid, entry.CustomIconUuid);
        }

        using var destinationMaster = new MasterKey("new synthetic SQLitePass password");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, System.IO.Path.Combine(scratch.Path, "independent.kpd"),
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        Assert.Equal(VaultMetadata.DefaultHistoryMaxItems, session.Metadata.EffectiveHistoryMaxItems);
        Assert.Equal(VaultMetadata.DefaultHistoryMaxSize, session.Metadata.EffectiveHistoryMaxSize);
        Assert.Single(session.Metadata.KeePassDeletedObjects);
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        try
        {
            var imported = Assert.Single(snapshot.Entries);
            CheckEntry(imported);
            var parent = Assert.Single(snapshot.Groups, item => item.Id == imported.GroupId);
            Assert.Equal("Accounts Ω", parent.Name);
            Assert.Equal(group.IconIndex, parent.IconIndex);
            Assert.Equal(group.IsExpanded, parent.IsExpanded);
            Assert.Equal(group.Notes, parent.Notes);
            Assert.Equal(group.Tags, parent.Tags);
            Assert.Equal(sequence, parent.DefaultAutoTypeSequence);
            Assert.True(parent.EnableAutoType);
            Assert.True(parent.EnableSearching);
            if (isVersion41)
            {
                var icon = Assert.Single(snapshot.Metadata.CustomIcons);
                Assert.Equal(group.CustomIconUuid, icon.Uuid);
                Assert.Equal(icon.Uuid, parent.CustomIconUuid);
                Assert.Equal(icon.Uuid, imported.CustomIconUuid);
                Assert.Equal(plan.CustomIcons[0].Data, icon.Data);
            }
        }
        finally
        {
            foreach (var item in snapshot.Entries) item.ClearSecrets();
            foreach (var item in snapshot.Groups) item.ClearNotes();
            foreach (var icon in snapshot.Metadata.CustomIcons) icon.Clear();
        }
        Assert.Equal(encryptedSource, File.ReadAllBytes(source));

        static void CheckEntry(PwEntry item)
        {
            Assert.Equal("KeePass 2.62 Ω fixture", item.Title);
            Assert.Equal("synthetic-user", item.UserName);
            Assert.Equal(PwStandardFieldProtection.Password, item.StandardFieldProtection);
            Assert.Equal(password, item.Password);
            Assert.Equal("https://example.invalid/keepass-2.62", item.Url);
            Assert.Equal(0, item.IconIndex);
            Assert.Equal("synthetic", item.Tags);
            Assert.True(item.AutoTypeEnabled);
            Assert.Equal(sequence, item.AutoTypeSequence);
            var association = Assert.Single(item.AutoTypeAssociations);
            Assert.Equal("KeePass synthetic window", association.Window);
            Assert.Equal(sequence, association.Sequence);
            var attachment = Assert.Single(item.Attachments);
            Assert.Equal("synthetic-fixture.txt", attachment.FileName);
            Assert.True(attachment.IsProtected);
            Assert.Equal("Synthetic attachment payload only.", Encoding.UTF8.GetString(attachment.Data));
            var revision = Assert.Single(item.History);
            Assert.Equal(password, revision.Password);
            // KeePassLib 2.61.1 PwEntry.GetSize on all three independent producer files.
            Assert.Equal(1747L, revision.KeePassSourceSize);
            Assert.EndsWith(" historical revision", revision.Notes);
            var otpSecret = Assert.Single(item.CustomFields, field => field.Key == "TimeOtp-Secret-Base32");
            Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", otpSecret.Value);
            Assert.True(otpSecret.IsProtected);
            Assert.Equal("30", Assert.Single(item.CustomFields, field => field.Key == "TimeOtp-Period").Value);
            Assert.Equal("6", Assert.Single(item.CustomFields, field => field.Key == "TimeOtp-Length").Value);
            Assert.Equal("HMAC-SHA-1", Assert.Single(item.CustomFields, field => field.Key == "TimeOtp-Algorithm").Value);
            Assert.Equal("{REF:U@T:KeePass 2.62 Ω fixture}",
                Assert.Single(item.CustomFields, field => field.Key == "reference-template").Value);
        }
    }

    [Fact]
    public void ReadsStandardAndLegacyKeePassDeletedObjectElementNames()
    {
        Guid uuid = Guid.Parse("55555555-5555-5555-5555-555555555555");
        string encodedUuid = Convert.ToBase64String(uuid.ToByteArray());
        DateTime deletedAt = new(2026, 12, 24, 10, 13, 14, DateTimeKind.Utc);
        byte[] encodedTimeBytes = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(encodedTimeBytes,
            (deletedAt.Ticks - DateTime.MinValue.Ticks) / TimeSpan.TicksPerSecond);
        string encodedTime = Convert.ToBase64String(encodedTimeBytes);
        foreach (string elementName in new[] { "DeletedObject", "Object" })
        {
            string xml = $"""
                <KeePassFile>
                  <Meta />
                  <Root>
                    <Group><UUID>{Convert.ToBase64String(Guid.Parse("66666666-6666-6666-6666-666666666666").ToByteArray())}</UUID><Name>Root</Name></Group>
                    <DeletedObjects>
                      <{elementName}><UUID>{encodedUuid}</UUID><DeletionTime>{encodedTime}</DeletionTime></{elementName}>
                    </DeletedObjects>
                  </Root>
                </KeePassFile>
                """;
            var database = new KdbxDatabase();
            using var protectedStream = new ProtectedStream(ProtectedStreamAlgorithm.ChaCha20, new byte[32]);
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            new KdbxXmlReader(database, protectedStream, isV4: true).ReadFrom(input);
            var tombstone = Assert.Single(database.Metadata.DeletedObjects);
            Assert.Equal(uuid, tombstone.Uuid);
            Assert.Equal(deletedAt, tombstone.DeletionTime);
        }
    }

    [Fact]
    public async Task ImportsRichKdbx41FileFixtureWithoutExposingSecrets()
    {
        using var scratch = new Scratch();
        string source = System.IO.Path.Combine(scratch.Path, "rich-kdbx41.kdbx");
        string resource = typeof(KdbxImportTests).Assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".rich-sqlitepass-kdbx41-fixture.kdbx", StringComparison.Ordinal));
        using (var fixture = typeof(KdbxImportTests).Assembly.GetManifestResourceStream(resource)!)
        using (var output = File.Create(source))
            await fixture.CopyToAsync(output);

        byte[] encryptedSource = File.ReadAllBytes(source);
        Assert.DoesNotContain("synthetic-password", Encoding.Latin1.GetString(encryptedSource));

        using var plan = await KdbxImportService.ReadAsync(source, "synthetic KDBX 4.1 fixture only");
        Assert.Equal("4.1", plan.Report.FormatVersion);
        PwEntry entry = Assert.Single(plan.Entries, item => item.Title == "SQLitePass interop fixture");
        Assert.Equal("synthetic;interop", entry.Tags);
        Assert.Equal("synthetic-password", entry.Password);
        Assert.Contains("KdbxPreservedAttachments", plan.Report.PreservedData);
        Assert.NotEmpty(entry.Attachments);
        Assert.NotEmpty(entry.History);
        Assert.NotEmpty(plan.RecycleBinEntries);
    }

    [Theory]
    [InlineData(723, false)]
    [InlineData(724, true)]
    [InlineData(-1, true)]
    public async Task KeePassHistorySizeMatchesPreviewAndSubsequentWrites(long limit, bool keep)
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 1, historyMaxSize: limit);
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Equal(724L, Assert.Single(Assert.Single(plan.Entries).History).KeePassSourceSize);
        Assert.Equal(!keep, plan.Report.UnsupportedData.Any(item =>
            item.TextKey == "KdbxUnsupportedHistoryRetention" && item.Count == 1));

        using var master = new MasterKey("synthetic destination");
        var created = await KdbxImportService.CreateNewVaultAsync(plan,
            System.IO.Path.Combine(scratch.Path, "size.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        Assert.True(session.Metadata.UseKeePassHistorySize);
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        var draft = new PwEntry();
        try
        {
            var entry = Assert.Single(snapshot.Entries, item => item.GroupId != session.Metadata.RecycleBinGroupId);
            Assert.Equal(keep ? 1 : 0, entry.History.Count);
            await session.Storage.SaveHistoryRetentionAsync(-1, 534, session.Crypto);
            Assert.True((await session.Storage.LoadVaultMetadataAsync())!.UseKeePassHistorySize);
            draft.Id = entry.Id;
            var newest = draft.CreateHistorySnapshot();
            newest.SavedAt = DateTime.UtcNow.AddMinutes(1);
            entry.History.Add(newest);
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            Assert.Equal(newest.Id, Assert.Single(entry.History).Id);
            await session.Storage.SaveHistoryRetentionAsync(-1, 533, session.Crypto);
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            Assert.Empty(entry.History);
            Assert.Empty(newest.SnapshotJson);
        }
        finally
        {
            draft.ClearSecrets();
            foreach (var item in snapshot.Entries) item.ClearSecrets();
            foreach (var group in snapshot.Groups) group.ClearNotes();
        }
    }

    [Fact]
    public async Task SparseKeePassRevisionKeepsSourceSizeAcrossStorageCopies()
    {
        using var scratch = new Scratch();
        string path = System.IO.Path.Combine(scratch.Path, "sparse.kdbx");
        using (var database = KdbxDatabase.Create(SourcePassword, new Settings
        {
            Cipher = CipherAlgorithm.ChaCha20,
            Kdf = new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        }))
        {
            database.Metadata.HistoryMaxSize = 328;
            var entry = new KdbxEntry { Title = "Current" };
            entry.History.Add(new KdbxEntry { Title = "Ω" });
            database.RootGroup.AddEntry(entry);
            database.SaveAs(path);
        }
        using var plan = await KdbxImportService.ReadAsync(path, SourcePassword);
        Assert.DoesNotContain(plan.Report.UnsupportedData, item => item.TextKey == "KdbxUnsupportedHistoryRetention");
        using var master = new MasterKey("synthetic destination");
        var created = await KdbxImportService.CreateNewVaultAsync(plan,
            System.IO.Path.Combine(scratch.Path, "sparse.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        try
        {
            var imported = Assert.Single(snapshot.Entries);
            Assert.Equal(328L, Assert.Single(imported.History).KeePassSourceSize);
            await session.Storage.SaveEntryAsync(imported, session.Crypto);
            Assert.Equal("Ω", Assert.Single(imported.History).Title);
        }
        finally
        {
            foreach (var item in snapshot.Entries) item.ClearSecrets();
            foreach (var group in snapshot.Groups) group.ClearNotes();
        }
    }

    [Fact]
    public void KeePassHistorySizeUsesUtf16AndRawAttachments()
    {
        var entry = new PwEntry
        {
            Title = "syntheticΩ", Tags = "one;two,one", OverrideUrl = "https://example.invalid/",
            AutoTypeSequence = "{URL}",
            AutoTypeAssociations = [new AutoTypeWindowAssociation { Window = "app", Sequence = "{TAB}" }]
        };
        try
        {
            entry.Attachments.Add(new PwAttachment { FileName = "file", Data = new byte[1024] });
            entry.CustomFields.Add(new PwCustomField { Key = "extra", Value = "abc", IsProtected = true });
            entry.CustomData.Add("xyz", "abc");
            Assert.Equal(1861L, EntryHistoryRetention.EstimateKeePassSize(entry));
            entry.Title += "🔐";
            Assert.Equal(1865L, EntryHistoryRetention.EstimateKeePassSize(entry));
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task ReportsHistoryRemovedBySourceRetentionPolicy()
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 1, historyMaxItems: 0);
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Equal(0, plan.HistoryMaxItems);
        Assert.Contains(plan.Report.UnsupportedData,
            item => item.TextKey == "KdbxUnsupportedHistoryRetention" && item.Count == 1);

        using var destinationMaster = new MasterKey("new synthetic SQLitePass password");
        var created = await KdbxImportService.CreateNewVaultAsync(plan,
            System.IO.Path.Combine(scratch.Path, "history-policy.kpd"), destinationMaster,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        PwEntry imported = Assert.Single(snapshot.Entries, entry => entry.GroupId != session.Metadata.RecycleBinGroupId);
        Assert.Empty(imported.History);
        imported.ClearSecrets();
    }

    [Fact]
    public async Task SupportsKeyFileOnlyAndDoesNotModifyTheSource()
    {
        using var scratch = new Scratch();
        string keyFile = System.IO.Path.Combine(scratch.Path, "source.keyx");
        string source = CreateKdbx4(scratch.Path, entryCount: 1, password: string.Empty, keyFilePath: keyFile);
        using var plan = await KdbxImportService.ReadAsync(source, string.Empty, keyFile);
        Assert.Equal(1, plan.Report.EntriesImported);
        using var destinationMaster = new MasterKey("new synthetic SQLitePass password");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, System.IO.Path.Combine(scratch.Path, "key-only.kpd"),
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var session = created.Session;
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
        Assert.Equal("synthetic-password", Assert.Single(snapshot.Entries,
            entry => entry.GroupId != session.Metadata.RecycleBinGroupId).Password);
    }

    [Theory]
    [InlineData(CipherAlgorithm.Aes128Cbc, false)]
    [InlineData(CipherAlgorithm.Aes256Cbc, true)]
    [InlineData(CipherAlgorithm.Twofish256Cbc, false)]
    public async Task ReadsSupportedKdbx4CiphersAndAesKdf(CipherAlgorithm cipher, bool aesKdf)
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 1, cipher: cipher,
            kdf: aesKdf ? new AesKdf(RandomNumberGenerator.GetBytes(32), 10) : null);
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        Assert.Equal(1, plan.Report.EntriesImported);
    }

    [Fact]
    public async Task ImportsKdbx3AndRejectsWrongCredentialsAndUnsafeKdfBeforeImport()
    {
        using var scratch = new Scratch();
        string kdbx4 = CreateKdbx4(scratch.Path, entryCount: 1);
        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(kdbx4, "wrong password"));

        string kdbx3 = CreateKdbx3(scratch.Path);
        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(kdbx3, "wrong password"));
        using var plan = await KdbxImportService.ReadAsync(kdbx3, SourcePassword);
        Assert.Equal("3.1", plan.Report.FormatVersion);
        Assert.Equal(1, plan.Report.EntriesImported);
        Assert.Equal(1, plan.Report.GroupsImported);
        Assert.Contains("KdbxPreservedAttachments", plan.Report.PreservedData);

        using var destinationMaster = new MasterKey("new synthetic SQLitePass password");
        var created = await KdbxImportService.CreateNewVaultAsync(plan, System.IO.Path.Combine(scratch.Path, "imported-v3.kpd"),
            destinationMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using (created.Session)
        {
            var imported = Assert.Single((await created.Session.Storage.LoadSnapshotAsync(created.Session.Crypto)).Entries);
            Assert.Equal("Synthetic KDBX3 fixture", imported.Title);
            Assert.Equal("synthetic-password-v3", imported.Password);
            Assert.Equal("https://example.invalid/kdbx3", imported.Url);
            Assert.Equal("synthetic;legacy", imported.Tags);
            Assert.Equal("{USERNAME}{TAB}{PASSWORD}{ENTER}", imported.AutoTypeSequence);
            Assert.Equal("legacy synthetic notes", imported.Notes);
            Assert.NotEqual(Guid.Empty, imported.CustomIconUuid);
            Assert.Equal(new byte[] { 0x31, 0x32, 0x33 }, Assert.Single(imported.Attachments).Data);
            Assert.Single(imported.History);
            var groups = await created.Session.Storage.LoadAllGroupsAsync(created.Session.Crypto);
            var legacy = groups.Single(group => group.Name == "Legacy accounts");
            Assert.Equal("legacy group notes", legacy.Notes);
            Assert.Equal(imported.CustomIconUuid, legacy.CustomIconUuid);
            Assert.Equal("{USERNAME}{ENTER}", legacy.DefaultAutoTypeSequence);
            Assert.False(legacy.EnableAutoType);
            Assert.True(legacy.EnableSearching);
        }

        string unsafeKdbx3 = System.IO.Path.Combine(scratch.Path, "unsafe-kdbx3.kdbx");
        File.Copy(kdbx3, unsafeKdbx3);
        SetKdbx3TransformRounds(unsafeKdbx3, 20_000_001);
        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(unsafeKdbx3, SourcePassword));

        string unsafeKdf = System.IO.Path.Combine(scratch.Path, "unsafe-kdf.kdbx");
        File.Copy(kdbx4, unsafeKdf);
        SetArgon2MemoryBytes(unsafeKdf, (512UL * 1024 + 1) * 1024);
        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(unsafeKdf, SourcePassword));

        string unsafeHeader = System.IO.Path.Combine(scratch.Path, "unsafe-header.kdbx");
        File.Copy(kdbx4, unsafeHeader);
        SetFirstHeaderFieldLength(unsafeHeader, uint.MaxValue);
        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(unsafeHeader, SourcePassword));

        string missingArgonVersion = System.IO.Path.Combine(scratch.Path, "missing-argon-version.kdbx");
        File.Copy(kdbx4, missingArgonVersion);
        MutateArgon2Version(missingArgonVersion, remove: true);
        await Assert.ThrowsAsync<NotSupportedException>(() => KdbxImportService.ReadAsync(missingArgonVersion, SourcePassword));

        string wrongTypeArgonVersion = System.IO.Path.Combine(scratch.Path, "wrong-type-argon-version.kdbx");
        File.Copy(kdbx4, wrongTypeArgonVersion);
        MutateArgon2Version(wrongTypeArgonVersion, remove: false);
        await Assert.ThrowsAsync<NotSupportedException>(() => KdbxImportService.ReadAsync(wrongTypeArgonVersion, SourcePassword));

        string unsupportedArgonVersion = System.IO.Path.Combine(scratch.Path, "unsupported-argon-version.kdbx");
        File.Copy(kdbx4, unsupportedArgonVersion);
        MutateArgon2Version(unsupportedArgonVersion, remove: false, replacementVersion: 0x11);
        await Assert.ThrowsAsync<NotSupportedException>(() => KdbxImportService.ReadAsync(unsupportedArgonVersion, SourcePassword));

        string oversizedKeyFile = System.IO.Path.Combine(scratch.Path, "oversized.key");
        File.WriteAllBytes(oversizedKeyFile, new byte[4 * 1024 * 1024 + 1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => KdbxImportService.ReadAsync(kdbx4, SourcePassword, oversizedKeyFile));
    }

    [Fact]
    public async Task CancellationDuringImportRemovesTheStagingVaultAndLeavesNoDestination()
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 55);
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        string destination = System.IO.Path.Combine(scratch.Path, "cancelled.kpd");
        using var master = new MasterKey("destination password");
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress(value => { if (value.Completed >= 50) cancellation.Cancel(); });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => KdbxImportService.CreateNewVaultAsync(plan, destination,
            master, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin", cancellation.Token, progress));

        Assert.False(File.Exists(destination));
        Assert.Single(Directory.EnumerateFiles(scratch.Path), file => file == source);
        Assert.Empty(Directory.EnumerateDirectories(scratch.Path));
    }

    [Fact]
    public async Task FailedMidBatchImportRollsBackAndDoesNotPublishAFile()
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 55);
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        string destination = System.IO.Path.Combine(scratch.Path, "failed.kpd");
        using var master = new MasterKey("destination password");
        var progress = new InlineProgress(value =>
        {
            if (value.Completed >= 50) throw new IOException("synthetic storage failure");
        });

        await Assert.ThrowsAsync<IOException>(() => KdbxImportService.CreateNewVaultAsync(plan, destination,
            master, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin", default, progress));

        Assert.False(File.Exists(destination));
        Assert.Single(Directory.EnumerateFiles(scratch.Path), file => file == source);
        Assert.Empty(Directory.EnumerateDirectories(scratch.Path));
    }

    [Fact]
    public async Task ExistingDestinationIsNeverOverwritten()
    {
        using var scratch = new Scratch();
        string source = CreateKdbx4(scratch.Path, entryCount: 1);
        using var plan = await KdbxImportService.ReadAsync(source, SourcePassword);
        string destination = System.IO.Path.Combine(scratch.Path, "existing.kpd");
        byte[] sentinel = Encoding.UTF8.GetBytes("existing destination fixture");
        File.WriteAllBytes(destination, sentinel);
        using var master = new MasterKey("destination password");

        await Assert.ThrowsAsync<IOException>(() => KdbxImportService.CreateNewVaultAsync(plan, destination,
            master, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin"));

        Assert.Equal(sentinel, File.ReadAllBytes(destination));
        Assert.Empty(Directory.EnumerateDirectories(scratch.Path));
    }

    private static IReadOnlyList<string> GroupPath(IReadOnlyList<PwGroup> groups, Guid leafId, Guid rootId)
    {
        var byId = groups.ToDictionary(group => group.Id);
        var result = new List<string>();
        Guid? current = leafId;
        while (current != null && current != rootId)
        {
            var group = byId[current.Value];
            result.Insert(0, group.Name);
            current = group.ParentId;
        }
        return result.Skip(1).ToArray(); // skip the SQLitePass General target group
    }

    private static string CreateKdbx4(string directory, int entryCount, string password = SourcePassword,
        string? keyFilePath = null, CipherAlgorithm cipher = CipherAlgorithm.ChaCha20, IKdf? kdf = null,
        int historyMaxItems = VaultMetadata.DefaultHistoryMaxItems,
        long historyMaxSize = VaultMetadata.DefaultHistoryMaxSize, int dataTransferObfuscation = 0)
    {
        string path = System.IO.Path.Combine(directory, $"fixture-{Guid.NewGuid():N}.kdbx");
        string? sourceKeyFile = keyFilePath;
        if (!string.IsNullOrWhiteSpace(sourceKeyFile)) File.WriteAllBytes(sourceKeyFile, RandomNumberGenerator.GetBytes(32));
        var settings = new Settings
        {
            Cipher = cipher,
            Kdf = kdf ?? new Argon2Kdf(RandomNumberGenerator.GetBytes(16), 1, 8192, 1)
        };
        using var database = sourceKeyFile == null
            ? KdbxDatabase.Create(password, settings)
            : KdbxDatabase.Create(password, sourceKeyFile, settings);
        database.Metadata.Name = "Synthetic encrypted import fixture";
        database.Metadata.Description = "Synthetic encrypted KeePass database description Ω";
        database.Metadata.DefaultUserName = "synthetic-default-user";
        database.Metadata.MaintenanceHistoryDays = 42;
        database.Metadata.Color = "#334455";
        database.Metadata.CustomData["com.example.metadata"] = "synthetic metadata custom value";
        database.Metadata.DatabaseNameChanged = new DateTime(2026, 12, 20, 11, 0, 0, DateTimeKind.Utc);
        database.Metadata.DatabaseDescriptionChanged = new DateTime(2026, 12, 20, 11, 1, 0, DateTimeKind.Utc);
        database.Metadata.SettingsChanged = new DateTime(2026, 12, 20, 11, 2, 0, DateTimeKind.Utc);
        database.Metadata.ProtectTitle = true;
        database.Metadata.ProtectUserName = false;
        database.Metadata.ProtectPassword = true;
        database.Metadata.ProtectUrl = true;
        database.Metadata.ProtectNotes = false;
        database.Metadata.Generator = "KeePass synthetic fixture";
        database.Metadata.MasterKeyChanged = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
        database.Metadata.MasterKeyChangeRec = 3;
        database.Metadata.MasterKeyChangeForce = -1;
        database.Metadata.DefaultUserNameChanged = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        database.Metadata.RecycleBinChanged = new DateTime(2026, 12, 20, 12, 1, 0, DateTimeKind.Utc);
        database.Metadata.EntryTemplatesGroupChanged = new DateTime(2026, 12, 20, 12, 2, 0, DateTimeKind.Utc);
        database.Metadata.HistoryMaxItems = historyMaxItems;
        database.Metadata.HistoryMaxSize = historyMaxSize;
        database.Metadata.RecycleBinEnabled = true;
        Guid customIcon = Guid.NewGuid();
        database.Metadata.CustomIcons.Add(new CustomIcon { Uuid = customIcon, Name = "Synthetic icon", Data = [0x89, 0x50, 0x4E, 0x47] });

        var accounts = new KdbxGroup
        {
            Name = "Accounts/Personal",
            Notes = "synthetic group note",
            Tags = "accounts;private",
            CustomIconUuid = customIcon,
            IconId = 13,
            IsExpanded = false,
            DefaultAutoTypeSequence = "{USERNAME}{ENTER}",
            EnableAutoType = false,
            EnableSearching = true,
            Times = new Times
            {
                CreationTime = new DateTime(2026, 12, 18, 8, 15, 0, DateTimeKind.Utc),
                LastModificationTime = new DateTime(2026, 12, 19, 9, 20, 0, DateTimeKind.Utc),
                LastAccessTime = new DateTime(2026, 12, 19, 10, 21, 0, DateTimeKind.Utc),
                Expires = true,
                ExpiryTime = new DateTime(2027, 12, 19, 9, 20, 0, DateTimeKind.Utc),
                UsageCount = 11,
                LocationChanged = new DateTime(2026, 12, 19, 11, 22, 0, DateTimeKind.Utc)
            }
        };
        accounts.CustomData["com.example.group"] = "synthetic group custom value";
        var unicode = new KdbxGroup { Name = "Ω" };
        accounts.AddGroup(unicode);
        database.RootGroup.AddGroup(accounts);
        database.Metadata.LastSelectedGroupUuid = accounts.Uuid;
        database.Metadata.LastTopVisibleGroupUuid = unicode.Uuid;
        database.RootGroup.DefaultAutoTypeSequence = "{URL}{ENTER}";
        database.RootGroup.Notes = "synthetic root group note";
        database.RootGroup.Tags = "root-tag";
        database.RootGroup.CustomData["com.example.root"] = "synthetic root custom value";
        database.RootGroup.EnableSearching = false;
        database.RootGroup.Times = new Times
        {
            CreationTime = new DateTime(2026, 12, 17, 7, 14, 0, DateTimeKind.Utc),
            LastModificationTime = new DateTime(2026, 12, 18, 8, 14, 0, DateTimeKind.Utc),
            LastAccessTime = new DateTime(2026, 12, 19, 9, 14, 0, DateTimeKind.Utc),
            Expires = true,
            ExpiryTime = new DateTime(2027, 12, 18, 8, 14, 0, DateTimeKind.Utc),
            UsageCount = 17,
            LocationChanged = new DateTime(2026, 12, 19, 10, 14, 0, DateTimeKind.Utc)
        };

        for (int i = 0; i < entryCount; i++)
        {
            var entry = new KdbxEntry
            {
                Title = i == 0 ? "KDBX Ω entry" : $"KDBX fixture entry {i}",
                UserName = "synthetic-user",
                Password = "synthetic-password",
                Url = "https://example.invalid/kdbx",
                Notes = "αβγ notes",
                Tags = "one;two",
                ForegroundColor = "#123456",
                BackgroundColor = "#ABCDEF",
                IconId = 10,
                CustomIconUuid = customIcon,
                AutoType = new AutoType { Enabled = true, DefaultSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}",
                    DataTransferObfuscation = dataTransferObfuscation,
                    Associations = [new AutoTypeAssociation { Window = "example.invalid", Sequence = "{USERNAME}{ENTER}" }] }
            };
            entry.Times.UsageCount = 7;
            entry.Times.LocationChanged = new DateTime(2026, 12, 20, 10, 30, 0, DateTimeKind.Utc);
            entry.Strings["Title"].Protected = true;
            entry.Strings["UserName"].Protected = true;
            entry.Strings["Password"].Protected = false;
            entry.Strings["URL"].Protected = true;
            entry.Strings["Notes"].Protected = false;
            entry.Strings["recovery-key"] = new EntryString { Value = "protected synthetic field", Protected = true };
            entry.Strings["reference-template"] = new EntryString { Value = "{REF:U@T:KDBX Ω entry}", Protected = false };
            entry.CustomData["com.example.synthetic"] = "synthetic custom value Ω";
            entry.CustomData["priority"] = "7";
            entry.Binaries.Add(new EntryBinary { Name = "fixture.bin", Data = [0x11, 0x22, 0x33], IsProtected = true });
            if (i == 0)
            {
                entry.Times.Expires = true;
                entry.Times.ExpiryTime = DateTime.UtcNow.AddDays(30);
                entry.History.Add(new KdbxEntry
                {
                    Title = "KDBX Ω entry",
                    UserName = "synthetic-user",
                    Password = "previous synthetic-password",
                    Url = "https://example.invalid/kdbx",
                    Notes = "previous notes",
                    Times = Times.Create()
                });
            }
            unicode.AddEntry(entry);
        }
        if (unicode.Entries.Count > 0)
        {
            database.Metadata.LastSelectedEntryUuid = unicode.Entries[0].Uuid;
            database.Metadata.LastTopVisibleEntryUuid = unicode.Entries[0].Uuid;
        }

        var recycleBin = new KdbxGroup
        {
            Name = "Recycle Bin", Uuid = Guid.NewGuid(), IsExpanded = false,
            Notes = "synthetic recycle bin note"
        };
        database.Metadata.RecycleBinUuid = recycleBin.Uuid;
        database.RootGroup.AddGroup(recycleBin);
        recycleBin.AddGroup(new KdbxGroup { Name = "Archived", Notes = "synthetic nested recycle group note" });
        recycleBin.AddEntry(new KdbxEntry { Title = "Deleted fixture entry", Password = "deleted fixture secret" });
        database.SaveAs(path);
        return path;
    }

    private static string CreateKdbx3(string directory)
    {
        string path = System.IO.Path.Combine(directory, $"fixture-v3-{Guid.NewGuid():N}.kdbx");
        var settings = new Settings
        {
            Format = KdbxFormat.Kdbx3,
            Kdf = new AesKdf(RandomNumberGenerator.GetBytes(32), 10)
        };
        using var database = KdbxDatabase.Create(SourcePassword, settings);
        database.Metadata.Name = "Synthetic KDBX3 metadata";
        database.Metadata.Description = "Synthetic KDBX3 description";
        database.Metadata.DefaultUserName = "synthetic-default-v3";
        Guid customIcon = Guid.NewGuid();
        database.Metadata.CustomIcons.Add(new CustomIcon { Uuid = customIcon, Name = "Synthetic KDBX3 icon", Data = [0x89, 0x50, 0x4E, 0x47] });
        var group = new KdbxGroup
        {
            Name = "Legacy accounts",
            Notes = "legacy group notes",
            IconId = 12,
            CustomIconUuid = customIcon,
            DefaultAutoTypeSequence = "{USERNAME}{ENTER}",
            EnableAutoType = false,
            EnableSearching = true
        };
        database.RootGroup.AddGroup(group);
        var entry = new KdbxEntry
        {
            Title = "Synthetic KDBX3 fixture",
            UserName = "synthetic-user-v3",
            Password = "synthetic-password-v3",
            Url = "https://example.invalid/kdbx3",
            Notes = "legacy synthetic notes",
            Tags = "synthetic;legacy",
            IconId = 10,
            CustomIconUuid = customIcon,
            AutoType = new AutoType
            {
                Enabled = true,
                DefaultSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}",
                Associations = [new AutoTypeAssociation { Window = "legacy.example.invalid", Sequence = "{PASSWORD}{ENTER}" }]
            },
            Binaries = { new EntryBinary { Name = "fixture-v3.bin", Data = [0x31, 0x32, 0x33] } }
        };
        entry.History.Add(new KdbxEntry
        {
            Title = entry.Title,
            UserName = entry.UserName,
            Password = "previous-synthetic-password-v3",
            Url = entry.Url,
            Notes = "previous legacy notes",
            Times = Times.Create()
        });
        group.AddEntry(entry);
        database.SaveAs(path);
        return path;
    }

    private static void SetKdbx3TransformRounds(string path, ulong rounds)
    {
        byte[] file = File.ReadAllBytes(path);
        int offset = 12;
        while (offset < file.Length)
        {
            byte fieldId = file[offset++];
            ushort fieldLength = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(offset, 2));
            offset += 2;
            if (fieldLength > file.Length - offset) throw new InvalidDataException("Bad KDBX 3 test fixture header.");
            if (fieldId == 0x06)
            {
                Assert.Equal(8, fieldLength);
                BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(offset, 8), rounds);
                File.WriteAllBytes(path, file);
                return;
            }
            offset += fieldLength;
            if (fieldId == 0) break;
        }
        throw new InvalidDataException("KDBX 3 transform-rounds field is missing from test fixture.");
    }

    private static void SetArgon2MemoryBytes(string path, ulong memoryBytes)
    {
        byte[] file = File.ReadAllBytes(path);
        int offset = 12;
        while (offset < file.Length)
        {
            byte fieldId = file[offset++];
            uint fieldLength = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(offset, 4));
            offset += 4;
            if (fieldLength > file.Length - offset) throw new InvalidDataException("Bad test fixture header.");
            if (fieldId == 0x0B)
            {
                int mapOffset = offset + 2;
                while (mapOffset < offset + fieldLength)
                {
                    byte type = file[mapOffset++];
                    if (type == 0) break;
                    uint keyLength = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(mapOffset, 4));
                    mapOffset += 4;
                    string key = Encoding.UTF8.GetString(file, mapOffset, checked((int)keyLength));
                    mapOffset += checked((int)keyLength);
                    uint valueLength = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(mapOffset, 4));
                    mapOffset += 4;
                    if (key == "M")
                    {
                        Assert.Equal(8u, valueLength);
                        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(mapOffset, 8), memoryBytes);
                        File.WriteAllBytes(path, file);
                        return;
                    }
                    mapOffset += checked((int)valueLength);
                }
                throw new InvalidDataException("Argon2 memory field is missing from test fixture.");
            }
            offset += (int)fieldLength;
            if (fieldId == 0) break;
        }
        throw new InvalidDataException("KDBX KDF header is missing from test fixture.");
    }

    private static void SetFirstHeaderFieldLength(string path, uint length)
    {
        byte[] file = File.ReadAllBytes(path);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(13, 4), length);
        File.WriteAllBytes(path, file);
    }

    private static void MutateArgon2Version(string path, bool remove, uint? replacementVersion = null)
    {
        byte[] file = File.ReadAllBytes(path);
        int fieldOffset = 12;
        while (fieldOffset < file.Length)
        {
            byte fieldId = file[fieldOffset++];
            int fieldLengthOffset = fieldOffset;
            uint fieldLength = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(fieldOffset, 4));
            fieldOffset += 4;
            if (fieldLength > file.Length - fieldOffset) throw new InvalidDataException("Bad test fixture header.");
            int fieldEnd = fieldOffset + checked((int)fieldLength);
            if (fieldId == 0x0B)
            {
                int cursor = fieldOffset + 2;
                while (cursor < fieldEnd)
                {
                    int itemStart = cursor;
                    byte type = file[cursor++];
                    if (type == 0) break;
                    uint keyLength = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(cursor, 4));
                    cursor += 4;
                    string key = Encoding.UTF8.GetString(file, cursor, checked((int)keyLength));
                    cursor += checked((int)keyLength);
                    uint valueLength = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(cursor, 4));
                    cursor += 4;
                    int valueOffset = cursor;
                    cursor += checked((int)valueLength);
                    if (key != "V") continue;
                    if (!remove)
                    {
                        if (replacementVersion is uint replacement)
                            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(valueOffset, 4), replacement);
                        else file[itemStart] = 0x18; // String instead of the required UInt32.
                        File.WriteAllBytes(path, file);
                        return;
                    }

                    int removedBytes = cursor - itemStart;
                    byte[] updated = new byte[file.Length - removedBytes];
                    Buffer.BlockCopy(file, 0, updated, 0, itemStart);
                    Buffer.BlockCopy(file, cursor, updated, itemStart, file.Length - cursor);
                    BinaryPrimitives.WriteUInt32LittleEndian(updated.AsSpan(fieldLengthOffset, 4), fieldLength - (uint)removedBytes);
                    File.WriteAllBytes(path, updated);
                    return;
                }
                throw new InvalidDataException("Argon2 version field is missing from the fixture.");
            }
            fieldOffset = fieldEnd;
            if (fieldId == 0) break;
        }
        throw new InvalidDataException("KDBX KDF header is missing from the fixture.");
    }
}
