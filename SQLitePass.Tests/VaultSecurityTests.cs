using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using System.Security.Cryptography;
using System.Text.Json;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public void GroupBatchEditAppliesOnlySelectedFieldsAndValidatesBounds()
    {
        var source = new PwGroup
        {
            Name = "Synthetic group",
            IconIndex = 12,
            CustomIconUuid = Guid.NewGuid(),
            DefaultAutoTypeSequence = "{USERNAME}",
            EnableAutoType = true,
            EnableSearching = false,
            IsExpanded = true,
            Notes = "existing notes",
            Tags = "existing;tags"
        };
        var replacementIcon = Guid.NewGuid();
        var edit = new GroupBatchEdit(ApplyCustomIcon: true, CustomIconUuid: replacementIcon,
            ApplyEnableSearching: true, EnableSearching: null,
            ApplyIsExpanded: true, IsExpanded: false,
            ApplyName: true, Name: " Renamed group ",
            ApplyTags: true, Tags: "finance;work",
            ApplyExpiryDate: true, ExpiryDate: new DateTime(2027, 6, 15, 18, 30, 0));
        PwGroup updated = edit.ApplyTo(source);

        Assert.Equal(source.IconIndex, updated.IconIndex);
        Assert.Equal(replacementIcon, updated.CustomIconUuid);
        Assert.Equal(source.DefaultAutoTypeSequence, updated.DefaultAutoTypeSequence);
        Assert.Equal(source.EnableAutoType, updated.EnableAutoType);
        Assert.Null(updated.EnableSearching);
        Assert.False(updated.IsExpanded);
        Assert.Equal("Renamed group", updated.Name);
        Assert.Equal(source.Notes, updated.Notes);
        Assert.Equal("finance;work", updated.Tags);
        Assert.Equal(new DateTime(2027, 6, 15), updated.ExpiryDate);
        Assert.Equal(source.Revision, updated.Revision);
        Assert.Throws<ArgumentOutOfRangeException>(() => new GroupBatchEdit(ApplyIconIndex: true, IconIndex: 69,
            ApplyNotes: true).Validate());
        Assert.Throws<ArgumentException>(() => new GroupBatchEdit(ApplyName: true, Name: " ").Validate());
        Assert.Throws<ArgumentException>(() => new GroupBatchEdit(ApplyName: true, Name: "bad\u0001name").Validate());
        Assert.Throws<ArgumentException>(() => new GroupBatchEdit(ApplyName: true, Name: new string('x', PwGroup.MaximumNameLength + 1)).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new GroupBatchEdit(ApplyTags: true,
            Tags: new string('t', PwGroup.MaximumTagsLength + 1)).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new GroupBatchEdit(ApplyTags: true,
            Tags: "invalid\u0001tag").Validate());
        Assert.Throws<ArgumentException>(() => new GroupBatchEdit().Validate());

        var clearExpiry = new GroupBatchEdit(ApplyExpiryDate: true).ApplyTo(source);
        Assert.Null(clearExpiry.ExpiryDate);
    }

    private sealed class TestVault : IDisposable
    {
        public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "SQLitePass-tests-" + Guid.NewGuid().ToString("N"));
        public SqliteStorageProvider Storage { get; private set; } = null!;
        public CryptoEngine Crypto { get; private set; } = null!;
        public PwGroup Root { get; } = new() { Name = "Private root", IsRoot = true };
        public PwGroup Trash { get; } = new() { Name = "Trash", IsRecycleBin = true };
        public static async Task<TestVault> Create(bool backup = false, string? secondaryBackupDirectory = null)
        {
            var v = new TestVault(); Directory.CreateDirectory(v.DirectoryPath); v.Trash.ParentId = v.Root.Id;
            using var master = new MasterKey("test-only-password"); byte[] salt = RandomNumberGenerator.GetBytes(16);
            v.Crypto = CryptoEngine.FromMasterKey(master, salt, 1, 8192, 1);
            var metadata = new VaultMetadata { SaltBase64 = Convert.ToBase64String(salt), VerificationCanary = v.Crypto.GenerateCanaryToken(), KdfIterations = 1, KdfMemoryKb = 8192, KdfParallelism = 1 };
            v.Storage = await SqliteStorageProvider.CreateVaultAsync(Path.Combine(v.DirectoryPath, "vault.kpd"), metadata, v.Crypto, [v.Root, v.Trash], [], backup, secondaryBackupDirectory);
            return v;
        }
        public async Task<PwEntry> Add(string password = "secret")
        {
            var entry = new PwEntry { GroupId = Root.Id, Title = "Private title", UserName = "ENC:valid-username", Password = password, Url = "https://private.invalid" };
            await Storage.SaveEntryAsync(entry, Crypto); return entry;
        }
        public void Sql(string sql)
        {
            using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Storage.FilePath, Pooling = false }.ToString());
            c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery();
        }
        public void Dispose()
        {
            Storage.Dispose(); Crypto.Dispose();
            string root = Path.GetFullPath(DirectoryPath), temporary = Path.GetFullPath(Path.GetTempPath());
            if (!root.StartsWith(temporary, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(root).StartsWith("SQLitePass-tests-")) throw new InvalidOperationException("Invalid test cleanup path.");
            if (OperatingSystem.IsWindows())
            {
                string databasePath = Path.Combine(root, "vault.kpd");
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (true)
                {
                    try
                    {
                        using var exclusiveProbe = new FileStream(databasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                        break;
                    }
                    catch (IOException) when (timeout.Elapsed < TimeSpan.FromSeconds(5))
                    {
                        Thread.Sleep(50);
                    }
                    catch (IOException ex)
                    {
                        throw new IOException("The synthetic vault remained open after storage disposal; refusing to remove its directory.", ex);
                    }
                }
            }
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CustomIconsRoundTripThroughEncryptedMetadataAndRejectOversizedCatalogItems()
    {
        using var v = await TestVault.Create();
        var icon = new PwCustomIcon { Name = "Synthetic icon", Data = [0x89, 0x50, 0x4E, 0x47] };
        await v.Storage.SaveCustomIconsAsync([icon]);
        var entry = new PwEntry { GroupId = v.Root.Id, Title = "Icon entry", CustomIconUuid = icon.Uuid };
        await v.Storage.SaveEntryAsync(entry, v.Crypto);

        var snapshot = await v.Storage.LoadSnapshotAsync(v.Crypto);
        var storedIcon = Assert.Single(snapshot.Metadata.CustomIcons);
        Assert.Equal(icon.Uuid, storedIcon.Uuid);
        Assert.Equal(icon.Data, storedIcon.Data);
        Assert.Equal(icon.Uuid, Assert.Single(snapshot.Entries).CustomIconUuid);

        var oversized = new PwCustomIcon { Name = "Too large", Data = new byte[PwCustomIcon.MaximumDataBytes + 1] };
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.SaveCustomIconsAsync([oversized]));
        oversized.Clear();
        storedIcon.Clear();
        snapshot.Entries.ForEach(item => item.ClearSecrets());
    }

    [Fact]
    public async Task CustomIconMaintenanceReportsReferencesAndAppliesSafeAgeAndReferenceGuards()
    {
        using var v = await TestVault.Create(backup: true);
        DateTime now = DateTime.UtcNow;
        var referenced = new PwCustomIcon { Name = "Referenced", Data = [1], LastModificationTime = now.AddDays(-30) };
        var oldUnused = new PwCustomIcon { Name = "Old unused", Data = [2], LastModificationTime = now.AddDays(-20) };
        var recentUnused = new PwCustomIcon { Name = "Recent unused", Data = [3], LastModificationTime = now.AddDays(-1) };
        var undatedUnused = new PwCustomIcon { Name = "Undated unused", Data = [4] };
        await v.Storage.SaveCustomIconsAsync([referenced, oldUnused, recentUnused, undatedUnused]);

        v.Root.CustomIconUuid = referenced.Uuid;
        await v.Storage.SaveGroupAsync(v.Root, v.Crypto);
        var entry = new PwEntry { GroupId = v.Root.Id, Title = "Icon entry", CustomIconUuid = referenced.Uuid };
        await v.Storage.SaveEntryAsync(entry, v.Crypto);

        var report = await v.Storage.InspectCustomIconMaintenanceAsync();
        Assert.Equal(4, report.Items.Count);
        Assert.Equal(2, report.Items.Single(item => item.Uuid == referenced.Uuid).ReferenceCount);
        Assert.Contains(report.Unreferenced, item => item.Uuid == oldUnused.Uuid);

        var guarded = await v.Storage.RemoveUnusedCustomIconsAsync(
            [referenced.Uuid, oldUnused.Uuid, recentUnused.Uuid, undatedUnused.Uuid, Guid.NewGuid()], now.AddDays(-2));
        Assert.Equal([oldUnused.Uuid], guarded.Removed);
        Assert.Equal([referenced.Uuid], guarded.SkippedReferenced);
        Assert.Equal([recentUnused.Uuid, undatedUnused.Uuid], guarded.SkippedAgeGuard);
        Assert.Single(guarded.NotFound);

        var pruned = await v.Storage.PruneUnusedCustomIconsAsync(now);
        Assert.Equal([recentUnused.Uuid], pruned.Removed);
        Assert.Equal([referenced.Uuid], pruned.SkippedReferenced);
        Assert.Equal([undatedUnused.Uuid], pruned.SkippedAgeGuard);

        var remaining = await v.Storage.LoadCustomIconsAsync();
        Assert.Equal(new[] { referenced.Uuid, undatedUnused.Uuid }.OrderBy(id => id), remaining.Select(icon => icon.Uuid).OrderBy(id => id));
        foreach (var icon in remaining) icon.Clear();

        string preservedPath = Directory.EnumerateFiles(v.DirectoryPath, "vault.kpd.pre-custom-icon-maintenance-*.backup").First();
        using var integrityProbe = new SqliteStorageProvider(preservedPath, enableBackup: false);
        Assert.True(await integrityProbe.CheckDatabaseIntegrityAsync());
        using var preserved = new SqliteStorageProvider(preservedPath, enableBackup: false);
        var preservedMetadata = (await preserved.LoadVaultMetadataAsync())!;
        using var preservedMaster = new MasterKey("test-only-password");
        using var preservedCrypto = CryptoEngine.FromMasterKey(preservedMaster,
            Convert.FromBase64String(preservedMetadata.SaltBase64), preservedMetadata.KdfIterations,
            preservedMetadata.KdfMemoryKb, preservedMetadata.KdfParallelism);
        await preserved.AuthenticateAsync(preservedCrypto);
        var preservedIcons = await preserved.LoadCustomIconsAsync();
        Assert.Contains(preservedIcons, icon => icon.Uuid == recentUnused.Uuid);
        foreach (var icon in preservedIcons) icon.Clear();
    }

    [Fact]
    public async Task TamperedPayloadBlocksReadWriteAndLeavesBackupUnchanged()
    {
        using var v = await TestVault.Create(backup: true); var entry = await v.Add();
        byte[] backup = File.ReadAllBytes(v.Storage.BackupFilePath);
        v.Sql($"UPDATE sp_entries SET payload=zeroblob(length(payload)) WHERE id='{entry.Id}'");
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.LoadSnapshotStampAsync());
        Assert.True(v.Storage.IsReadOnly);
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.LoadEntriesAsync(null, v.Crypto));
        Assert.True(v.Storage.IsReadOnly);
        await Assert.ThrowsAsync<InvalidOperationException>(() => v.Storage.SaveEntryAsync(entry, v.Crypto));
        Assert.Equal(backup, File.ReadAllBytes(v.Storage.BackupFilePath));
    }

    [Fact]
    public async Task TransplantingCiphertextIsRejected()
    {
        using var v = await TestVault.Create(); var a = await v.Add("alpha"); var b = await v.Add("beta");
        v.Sql($"UPDATE sp_entries SET payload=(SELECT payload FROM sp_entries WHERE id='{b.Id}') WHERE id='{a.Id}'");
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.LoadEntriesAsync(null, v.Crypto));
    }

    [Fact]
    public async Task RemovingARecordIsDetected()
    {
        using var v = await TestVault.Create(); var entry = await v.Add();
        v.Sql($"DELETE FROM sp_entries WHERE id='{entry.Id}'");
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.LoadEntriesAsync(null, v.Crypto));
    }

    [Fact]
    public async Task AuthenticatedSnapshotStampDetectsAChangeFromAnotherSession()
    {
        using var v = await TestVault.Create();
        var stored = await v.Add();
        string original = await v.Storage.LoadSnapshotStampAsync();
        Assert.Equal(original, await v.Storage.LoadSnapshotStampAsync());
        var stale = await v.Storage.LoadEntryAsync(stored.Id, v.Crypto, stored.Revision);

        using var master = new MasterKey("test-only-password");
        using var metadataProbe = new SqliteStorageProvider(v.Storage.FilePath, false);
        var metadata = (await metadataProbe.LoadVaultMetadataAsync())!;
        using var external = new SqliteStorageProvider(v.Storage.FilePath, false);
        using var externalCrypto = CryptoEngine.FromMasterKey(master,
            Convert.FromBase64String(metadata.SaltBase64), metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
        await external.AuthenticateAsync(externalCrypto);
        var latest = await external.LoadEntryAsync(stored.Id, externalCrypto, stored.Revision);
        latest.Notes = "external revision";
        try { await external.SaveEntryAsync(latest, externalCrypto); }
        finally { latest.ClearSecrets(); }

        string changed = await v.Storage.LoadSnapshotStampAsync();
        Assert.NotEqual(original, changed);
        stale.Notes = "stale draft must not replace the external revision";
        try
        {
            await Assert.ThrowsAsync<VaultConflictException>(() => v.Storage.SaveEntryAsync(stale, v.Crypto));
            var reread = await v.Storage.LoadEntryAsync(stored.Id, v.Crypto);
            try { Assert.Equal("external revision", reread.Notes); }
            finally { reread.ClearSecrets(); }
        }
        finally { stale.ClearSecrets(); }

        using var reopenCrypto = CryptoEngine.FromMasterKey(master,
            Convert.FromBase64String(metadata.SaltBase64), metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
        await v.Storage.CloseAsync();
        using var reopened = new SqliteStorageProvider(v.Storage.FilePath, false);
        await reopened.AuthenticateAsync(reopenCrypto);
        var afterReopen = await reopened.LoadEntryAsync(stored.Id, reopenCrypto);
        try { Assert.Equal("external revision", afterReopen.Notes); }
        finally { afterReopen.ClearSecrets(); }
    }

    [Fact]
    public async Task AuthenticatedSnapshotStampIgnoresHarmlessFileTimestampChanges()
    {
        using var v = await TestVault.Create();
        string original = await v.Storage.LoadSnapshotStampAsync();
        File.SetLastWriteTimeUtc(v.Storage.FilePath, DateTime.UtcNow.AddMinutes(-3));
        Assert.Equal(original, await v.Storage.LoadSnapshotStampAsync());
    }

    [Fact]
    public async Task BoundStorageFailsClosedWhenItsLeasedFileIsReplaced()
    {
        using var v = await TestVault.Create();
        using var lease = VaultFileSessionLease.Acquire(v.Storage.FilePath);
        v.Storage.BindSessionLease(lease);
        string replacement = Path.Combine(v.DirectoryPath, "replacement.kpd");
        File.Copy(v.Storage.FilePath, replacement);
        File.Move(replacement, v.Storage.FilePath, overwrite: true);
        await Assert.ThrowsAsync<VaultFileReplacedException>(() => v.Storage.LoadSnapshotStampAsync());
        Assert.True(v.Storage.IsReadOnly);
    }

    [Fact]
    public async Task RemovingAllRecordsAndManifestCannotResetAnExistingVault()
    {
        using var v = await TestVault.Create(); await v.Add();
        v.Sql("DELETE FROM sp_entries; DELETE FROM sp_groups; UPDATE sp_metadata SET authentication=''");
        await v.Storage.CloseAsync();
        using var reopened = new SqliteStorageProvider(v.Storage.FilePath, false);
        var metadata = (await reopened.LoadVaultMetadataAsync())!;
        using var master = new MasterKey("test-only-password");
        using var key = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64), 1, 8192, 1);
        await Assert.ThrowsAsync<InvalidDataException>(() => reopened.AuthenticateAsync(key));
    }

    [Fact]
    public async Task ImportCreatesFoldersAndEntriesTogetherWithoutMutatingTheSource()
    {
        using var v = await TestVault.Create();
        var first = new PwEntry { GroupId = v.Root.Id, SourceGroupPath = v.Root.Name + "/Work/Accounts", Title = "one", Password = "secret" };
        var second = new PwEntry { GroupId = v.Root.Id, SourceGroupPath = "work/accounts", Title = "two" };
        var result = await v.Storage.ImportEntriesAsync([first, second], v.Root.Id, v.Crypto);
        Assert.Equal(new VaultImportResult(2, 2), result);
        var snapshot = await v.Storage.LoadSnapshotAsync(v.Crypto);
        var work = Assert.Single(snapshot.Groups, g => g.Name == "Work");
        var accounts = Assert.Single(snapshot.Groups, g => g.Name == "Accounts");
        Assert.Equal(v.Root.Id, work.ParentId); Assert.Equal(work.Id, accounts.ParentId);
        Assert.All(snapshot.Entries, entry => Assert.Equal(accounts.Id, entry.GroupId));
        Assert.Equal(v.Root.Id, first.GroupId); Assert.Equal(0, first.Revision); Assert.Equal("secret", first.Password);
    }

    [Fact]
    public async Task ImportFailureRollsBackPreviouslyCreatedFoldersAndEntriesAndKeepsBackup()
    {
        using var v = await TestVault.Create(backup: true); var existing = await v.Add();
        byte[] backup = File.ReadAllBytes(v.Storage.BackupFilePath);
        var first = new PwEntry { GroupId = v.Root.Id, SourceGroupPath = "New/Subfolder", Title = "should roll back" };
        var collision = new PwEntry { Id = existing.Id, GroupId = v.Root.Id, Title = "ID collision" };
        await Assert.ThrowsAsync<SqliteException>(() => v.Storage.ImportEntriesAsync([first, collision], v.Root.Id, v.Crypto));
        var snapshot = await v.Storage.LoadSnapshotAsync(v.Crypto);
        Assert.Equal(2, snapshot.Groups.Count); Assert.Equal(existing.Id, Assert.Single(snapshot.Entries).Id);
        Assert.Equal(backup, File.ReadAllBytes(v.Storage.BackupFilePath));
        Assert.False(v.Storage.IsReadOnly);
    }

    private sealed class InlineProgress(Action<VaultImportProgress> report) : IProgress<VaultImportProgress>
    { public void Report(VaultImportProgress value) => report(value); }

    [Fact]
    public async Task ImportCancellationBeforeCommitRollsBackTheEntireBatch()
    {
        using var v = await TestVault.Create(); using var cancellation = new CancellationTokenSource();
        var entries = new[] { new PwEntry { SourceGroupPath = "New/Sub", Title = "one" }, new PwEntry { Title = "two" } };
        var progress = new InlineProgress(value => { if (value.Completed > 0) cancellation.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => v.Storage.ImportEntriesAsync(entries, v.Root.Id, v.Crypto, cancellation.Token, progress));
        var snapshot = await v.Storage.LoadSnapshotAsync(v.Crypto);
        Assert.Equal(2, snapshot.Groups.Count); Assert.Empty(snapshot.Entries);
    }

    [Fact]
    public async Task ImportRejectsAmbiguousFoldersWithoutGuessing()
    {
        using var v = await TestVault.Create();
        await v.Storage.SaveGroupsBatchAsync([new PwGroup { Name = "Work", ParentId = v.Root.Id }, new PwGroup { Name = "work", ParentId = v.Root.Id }], v.Crypto);
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.ImportEntriesAsync([new PwEntry { SourceGroupPath = "Work" }], v.Root.Id, v.Crypto));
        Assert.Empty(await v.Storage.LoadEntriesAsync(null, v.Crypto));
    }

    [Fact]
    public async Task ImportCannotRouteAnEntryIntoTheRecycleBin()
    {
        using var v = await TestVault.Create();
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.ImportEntriesAsync([new PwEntry { SourceGroupPath = v.Trash.Name }], v.Root.Id, v.Crypto));
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.ImportEntriesAsync([new PwEntry()], v.Trash.Id, v.Crypto));
        Assert.Empty(await v.Storage.LoadEntriesAsync(null, v.Crypto));
    }

    [Fact]
    public async Task BatchRoundTripIncludesChildrenAndCanRemoveThem()
    {
        using var v = await TestVault.Create(); var entry = await v.Add();
        entry.CustomFields.Add(new PwCustomField { Key = "recovery", Value = "private" });
        entry.Attachments.Add(new PwAttachment { FileName = "private.txt", Data = [1, 2, 3] });
        entry.History.Add(entry.CreateHistorySnapshot());
        await v.Storage.SaveEntriesBatchAsync([entry], v.Crypto);
        var loaded = Assert.Single(await v.Storage.LoadEntriesAsync(null, v.Crypto));
        Assert.Single(loaded.CustomFields); Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(loaded.Attachments).Data); Assert.Single(loaded.History);
        Assert.Equal("ENC:valid-username", loaded.UserName);
        loaded.CustomFields.Clear(); loaded.Attachments.Clear(); loaded.History.Clear();
        await v.Storage.SaveEntriesBatchAsync([loaded], v.Crypto);
        loaded = Assert.Single(await v.Storage.LoadEntriesAsync(null, v.Crypto));
        Assert.Empty(loaded.CustomFields); Assert.Empty(loaded.Attachments); Assert.Empty(loaded.History);
    }

    [Fact]
    public async Task OldWriterCannotSaveAfterKeyRotation()
    {
        using var v = await TestVault.Create(); var entry = await v.Add();
        using var other = new SqliteStorageProvider(v.Storage.FilePath, false);
        using var master = new MasterKey("test-only-password"); var metadata = (await other.LoadVaultMetadataAsync())!;
        using var oldKey = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64), 1, 8192, 1);
        await other.AuthenticateAsync(oldKey);
        using var replacement = new CryptoEngine(RandomNumberGenerator.GetBytes(32));
        await v.Storage.ChangeMasterKeyAsync(v.Crypto, replacement, Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)), 1, 8192, 1, true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => other.SaveEntryAsync(entry, oldKey));
        Assert.Equal("secret", Assert.Single(await v.Storage.LoadEntriesAsync(null, replacement)).Password);
    }

    [Fact]
    public async Task StaleRevisionDoesNotOverwriteNewerData()
    {
        using var v = await TestVault.Create(); var entry = await v.Add(); var stale = entry.DeepClone();
        entry.Password = "newer"; await v.Storage.SaveEntryAsync(entry, v.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => v.Storage.SaveEntryAsync(stale, v.Crypto));
        Assert.Equal("newer", Assert.Single(await v.Storage.LoadEntriesAsync(null, v.Crypto)).Password);
    }

    [Fact]
    public async Task ExistingVaultCannotBeReinitialized()
    {
        using var v = await TestVault.Create(); await v.Add();
        byte[] before = File.ReadAllBytes(v.Storage.FilePath);
        await Assert.ThrowsAsync<IOException>(() => v.Storage.InitializeDatabaseAndSchemaAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => v.Storage.SaveVaultMetadataAsync(new VaultMetadata()));
        Assert.Equal(before, File.ReadAllBytes(v.Storage.FilePath));
    }

    [Fact]
    public async Task DeepCloneDoesNotShareCustomFieldsOrAttachmentBuffers()
    {
        using var v = await TestVault.Create(); var entry = await v.Add();
        entry.CustomFields.Add(new PwCustomField { Value = "original" }); entry.Attachments.Add(new PwAttachment { Data = [1, 2] });
        var draft = entry.DeepClone(); draft.CustomFields[0].Value = "changed"; draft.Attachments[0].Data[0] = 9;
        Assert.Equal("original", entry.CustomFields[0].Value); Assert.Equal(1, entry.Attachments[0].Data[0]);
        var duplicate = entry.DeepClone(newIdentity: true); Assert.NotEqual(entry.Id, duplicate.Id); Assert.Single(duplicate.CustomFields); Assert.Single(duplicate.Attachments);
    }

    [Fact]
    public async Task DisposedSessionCannotReadOrWriteEvenEmptySecrets()
    {
        using var v = await TestVault.Create(); var entry = await v.Add(""); v.Storage.Dispose();
        await Assert.ThrowsAsync<InvalidOperationException>(() => v.Storage.LoadEntriesAsync(null, v.Crypto));
        await Assert.ThrowsAsync<InvalidOperationException>(() => v.Storage.SaveEntryAsync(entry, v.Crypto));
        await Assert.ThrowsAsync<InvalidOperationException>(() => v.Storage.DeleteEntryAsync(entry.Id));
    }

    [Fact]
    public void AssociatedDataAndEmptyValuesAreAuthenticated()
    {
        using var crypto = new CryptoEngine(RandomNumberGenerator.GetBytes(32));
        string payload = crypto.EncryptString("", "record-A/password");
        Assert.NotEmpty(payload); Assert.Equal("", crypto.DecryptString(payload, "record-A/password"));
        Assert.ThrowsAny<CryptographicException>(() => crypto.DecryptString(payload, "record-B/password"));
        Assert.Throws<CryptographicException>(() => crypto.DecryptString("", "record-A/password"));
    }

    [Theory]
    [InlineData(0, 65536, 2)] [InlineData(3, 1048576, 2)] [InlineData(3, 65536, 100)]
    public void RejectsUnboundedKdfCosts(int iterations, int memory, int parallelism) =>
        Assert.Throws<InvalidDataException>(() => CryptoEngine.ValidateKdf(new byte[16], iterations, memory, parallelism));

    [Fact]
    public async Task RestorePreservesOriginalAndSidecarsWithoutReplayingThem()
    {
        using var v = await TestVault.Create(backup: true); await v.Add(); v.Storage.Dispose();
        byte[] damaged = [3, 1, 4, 1, 5], journal = [9, 2, 6, 5];
        File.WriteAllBytes(v.Storage.FilePath, damaged); File.WriteAllBytes(v.Storage.FilePath + "-wal", journal);
        File.WriteAllBytes(v.Storage.FilePath + "-shm", journal);
        using var master = new MasterKey("test-only-password");
        using var recovery = new SqliteStorageProvider(v.Storage.FilePath, false);
        string preserved = await recovery.RestoreBackupAsync(master);
        Assert.Equal(damaged, File.ReadAllBytes(preserved)); Assert.Equal(journal, File.ReadAllBytes(preserved + "-wal"));
        Assert.False(File.Exists(v.Storage.FilePath + "-wal"));
        var metadata = (await recovery.LoadVaultMetadataAsync())!;
        using var key = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64), 1, 8192, 1);
        await recovery.AuthenticateAsync(key);
        Assert.Equal("secret", Assert.Single(await recovery.LoadEntriesAsync(null, key)).Password);
    }
    [Fact]
    public async Task RestoreDoesNotReplayARealWalLeftByAnInterruptedProcess()
    {
        using var v = await TestVault.Create(backup: true); await v.Add(); v.Storage.Dispose();
        string testAssembly = typeof(VaultSecurityTests).Assembly.Location;
        var start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in new[] { "exec", "--runtimeconfig", Path.ChangeExtension(testAssembly, ".runtimeconfig.json"),
            "--depsfile", Path.ChangeExtension(testAssembly, ".deps.json"), typeof(SQLitePass.TestHost.Marker).Assembly.Location, v.Storage.FilePath }) start.ArgumentList.Add(argument);
        using var child = System.Diagnostics.Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await child.WaitForExitAsync(timeout.Token); Assert.Equal(0, child.ExitCode);
        Assert.True(File.Exists(v.Storage.FilePath + "-wal")); Assert.True(new FileInfo(v.Storage.FilePath + "-wal").Length > 32);
        using var master = new MasterKey("test-only-password"); using var recovery = new SqliteStorageProvider(v.Storage.FilePath, false);
        string preserved = await recovery.RestoreBackupAsync(master); Assert.True(File.Exists(preserved + "-wal"));
        var metadata = (await recovery.LoadVaultMetadataAsync())!;
        using var key = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64), 1, 8192, 1);
        await recovery.AuthenticateAsync(key);
        Assert.Equal("secret", Assert.Single(await recovery.LoadEntriesAsync(null, key)).Password);
    }
    [Fact]
    public async Task WrongBackupCredentialNeverReplacesMainFile()
    {
        using var v = await TestVault.Create(backup: true); await v.Add(); v.Storage.Dispose();
        byte[] before = File.ReadAllBytes(v.Storage.FilePath);
        using var master = new MasterKey("incorrect"); using var recovery = new SqliteStorageProvider(v.Storage.FilePath, false);
        await Assert.ThrowsAsync<CryptographicException>(() => recovery.RestoreBackupAsync(master));
        Assert.Equal(before, File.ReadAllBytes(v.Storage.FilePath));
    }
    [Fact]
    public async Task RestoreRefusesAConcurrentUnlockedSession()
    {
        using var v = await TestVault.Create(backup: true);
        using var master = new MasterKey("test-only-password"); using var recovery = new SqliteStorageProvider(v.Storage.FilePath, false);
        await Assert.ThrowsAsync<IOException>(() => recovery.RestoreBackupAsync(master));
    }
    [Fact]
    public async Task BackupFailureIsVisibleWithoutMisreportingTheCommittedSave()
    {
        using var v = await TestVault.Create();
        Directory.CreateDirectory(v.Storage.BackupFilePath); v.Storage.ConfigureBackup(true, null);
        await v.Add();
        Assert.NotNull(v.Storage.LastBackupError);
        Assert.Single(await v.Storage.LoadEntriesAsync(null, v.Crypto));
    }
    [Fact]
    public async Task GroupTrashPreservesDescendantCredentials()
    {
        using var v = await TestVault.Create();
        var group = new PwGroup { Name = "Parent", ParentId = v.Root.Id }; await v.Storage.SaveGroupAsync(group, v.Crypto);
        var child = new PwGroup { Name = "Child", ParentId = group.Id }; await v.Storage.SaveGroupAsync(child, v.Crypto);
        var entry = new PwEntry { GroupId = child.Id, Password = "preserved" }; await v.Storage.SaveEntryAsync(entry, v.Crypto);
        await v.Storage.TrashGroupAsync(group.Id, v.Crypto);
        Assert.Equal(child.Id, Assert.Single(await v.Storage.LoadEntriesAsync(null, v.Crypto)).GroupId);
        var groups = await v.Storage.LoadAllGroupsAsync(v.Crypto);
        Assert.Equal(v.Trash.Id, groups.Single(item => item.Id == group.Id).ParentId);
        Assert.True(groups.Single(item => item.Id == child.Id).IsRecycleBin);
    }
    [Fact]
    public async Task CyclicGroupChangeRollsBackAtomically()
    {
        using var v = await TestVault.Create();
        var group = new PwGroup { Name = "Child", ParentId = v.Root.Id }; await v.Storage.SaveGroupAsync(group, v.Crypto);
        v.Root.ParentId = group.Id;
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.SaveGroupAsync(v.Root, v.Crypto));
        using var another = new SqliteStorageProvider(v.Storage.FilePath, false);
        using var master = new MasterKey("test-only-password"); var m = (await another.LoadVaultMetadataAsync())!;
        using var key = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(m.SaltBase64), 1, 8192, 1);
        await another.AuthenticateAsync(key);
        Assert.Null((await another.LoadAllGroupsAsync(key)).Single(g => g.Id == v.Root.Id).ParentId);
    }
    [Fact]
    public async Task AddedDatabaseTriggersAreDetectedBeforeTheyCanChangeAWrittenRecord()
    {
        using var v = await TestVault.Create(); var entry = await v.Add();
        v.Sql("CREATE TRIGGER injected AFTER UPDATE ON sp_entries BEGIN DELETE FROM sp_entries; END");
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.SaveEntryAsync(entry, v.Crypto));
        Assert.True(v.Storage.IsReadOnly);
    }
    [Fact]
    public async Task FailedRekeyLeavesTheOldSessionAndRecordsUsable()
    {
        using var v = await TestVault.Create(); await v.Add();
        var replacement = new CryptoEngine(RandomNumberGenerator.GetBytes(32)); replacement.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => v.Storage.ChangeMasterKeyAsync(v.Crypto, replacement,
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)), 1, 8192, 1, true));
        Assert.False(v.Crypto.IsDisposed);
        Assert.Equal("secret", Assert.Single(await v.Storage.LoadEntriesAsync(null, v.Crypto)).Password);
    }
    [Fact]
    public async Task ConcurrentWritersLeaveTheLatestBackupComplete()
    {
        using var v = await TestVault.Create(backup: true);
        using var master = new MasterKey("test-only-password");
        using var other = new SqliteStorageProvider(v.Storage.FilePath);
        var metadata = (await other.LoadVaultMetadataAsync())!;
        using var key = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64), 1, 8192, 1);
        await other.AuthenticateAsync(key);
        var a = new PwEntry { GroupId = v.Root.Id, Password = "a" }; var b = new PwEntry { GroupId = v.Root.Id, Password = "b" };
        await Task.WhenAll(v.Storage.SaveEntryAsync(a, v.Crypto), other.SaveEntryAsync(b, key));
        Assert.Null(v.Storage.LastBackupError); Assert.Null(other.LastBackupError);
        using var snapshot = new SqliteStorageProvider(v.Storage.BackupFilePath, false);
        using var snapshotKey = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64), 1, 8192, 1);
        await snapshot.AuthenticateAsync(snapshotKey);
        Assert.Equal(2, (await snapshot.LoadEntriesAsync(null, snapshotKey)).Count);
    }
    [Fact]
    public async Task RootCannotBeMovedUnderAnotherTopLevelGroup()
    {
        using var v = await TestVault.Create();
        var another = new PwGroup { Name = "Another root" }; await v.Storage.SaveGroupAsync(another, v.Crypto);
        v.Root.ParentId = another.Id;
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.SaveGroupAsync(v.Root, v.Crypto));
        Assert.False(v.Storage.IsReadOnly);
        Assert.Null((await v.Storage.LoadAllGroupsAsync(v.Crypto)).Single(group => group.Id == v.Root.Id).ParentId);
    }

    [Fact]
    public async Task VaultDefaultsAtomicallySaveDatabaseNameDescriptionUsernameAndRootGroupBehavior()
    {
        using var v = await TestVault.Create();
        var root = Assert.Single(await v.Storage.LoadAllGroupsAsync(v.Crypto), group => group.IsRoot);
        root.DefaultAutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}";
        root.EnableAutoType = false;
        root.EnableSearching = true;
        const string rootNotes = "synthetic root group notes encrypted at rest";
        root.Notes = rootNotes;
        await v.Storage.SaveGroupAsync(root, v.Crypto);
        using var initial = await v.Storage.LoadVaultDefaultsSnapshotAsync(v.Crypto);
        root = initial.RootGroup;
        Assert.Empty(root.Notes);

        await v.Storage.SaveVaultDefaultsAsync("vault-user", root, v.Crypto,
            description: "Synthetic settings description", vaultName: "Synthetic settings database",
            maintenanceHistoryDays: 42, databaseColor: "#123456",
            memoryProtection: PwStandardFieldProtection.Title | PwStandardFieldProtection.Password,
            expectedSnapshotStamp: initial.SnapshotStamp);

        Assert.Equal("vault-user", await v.Storage.LoadDefaultUserNameAsync());
        Assert.Equal("Synthetic settings description", await v.Storage.LoadDescriptionAsync());
        Assert.Equal("Synthetic settings database", (await v.Storage.LoadVaultMetadataAsync())!.VaultName);
        var configuredMetadata = (await v.Storage.LoadVaultMetadataAsync())!;
        Assert.Equal(42, configuredMetadata.KeePassMaintenanceHistoryDays);
        Assert.Equal("#123456", configuredMetadata.KeePassDatabaseColor);
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password,
            configuredMetadata.KeePassMemoryProtection);
        string kdbxPath = Path.Combine(v.DirectoryPath, "settings-roundtrip.kdbx");
        await v.Storage.ExportKdbxAsync(kdbxPath, v.Crypto, "synthetic settings exchange");
        using (var exported = new DgNet.Keepass.Database(kdbxPath, "synthetic settings exchange"))
        {
            exported.Open();
            Assert.Equal(42, exported.Metadata.MaintenanceHistoryDays);
            Assert.Equal("#123456", exported.Metadata.Color);
            Assert.True(exported.Metadata.ProtectTitle);
            Assert.False(exported.Metadata.ProtectUserName);
            Assert.True(exported.Metadata.ProtectPassword);
            Assert.False(exported.Metadata.ProtectUrl);
            Assert.False(exported.Metadata.ProtectNotes);
        }
        string xmlPath = Path.Combine(v.DirectoryPath, "settings-roundtrip.xml");
        await v.Storage.ExportKeePassXmlAsync(xmlPath, v.Crypto);
        var xmlProtection = System.Xml.Linq.XDocument.Load(xmlPath).Descendants("MemoryProtection").Single();
        Assert.Equal("True", xmlProtection.Element("ProtectTitle")?.Value);
        Assert.Equal("False", xmlProtection.Element("ProtectUserName")?.Value);
        Assert.Equal("True", xmlProtection.Element("ProtectPassword")?.Value);
        var savedRoot = Assert.Single(await v.Storage.LoadAllGroupsAsync(v.Crypto), group => group.IsRoot);
        Assert.Equal(root.DefaultAutoTypeSequence, savedRoot.DefaultAutoTypeSequence);
        Assert.False(savedRoot.EnableAutoType);
        Assert.True(savedRoot.EnableSearching);
        Assert.Equal(rootNotes, savedRoot.Notes);
        Assert.Equal(root.Revision + 1, savedRoot.Revision);
        Assert.DoesNotContain(rootNotes, System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(v.Storage.FilePath)), StringComparison.Ordinal);

        await v.Storage.CloseAsync();
        using var reopened = new SqliteStorageProvider(v.Storage.FilePath, enableBackup: false);
        using var master = new MasterKey("test-only-password");
        var metadata = (await reopened.LoadVaultMetadataAsync())!;
        using var crypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64),
            metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
        await reopened.AuthenticateAsync(crypto);
        Assert.Equal("vault-user", await reopened.LoadDefaultUserNameAsync());
        Assert.Equal("Synthetic settings description", await reopened.LoadDescriptionAsync());
        Assert.Equal("Synthetic settings database", (await reopened.LoadVaultMetadataAsync())!.VaultName);
        Assert.Equal(42, (await reopened.LoadVaultMetadataAsync())!.KeePassMaintenanceHistoryDays);
        Assert.Equal("#123456", (await reopened.LoadVaultMetadataAsync())!.KeePassDatabaseColor);
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password,
            (await reopened.LoadVaultMetadataAsync())!.KeePassMemoryProtection);
        var reopenedRoot = Assert.Single(await reopened.LoadAllGroupsAsync(crypto), group => group.IsRoot);
        Assert.False(reopenedRoot.EnableAutoType);
        Assert.True(reopenedRoot.EnableSearching);
        Assert.Equal(root.DefaultAutoTypeSequence, reopenedRoot.DefaultAutoTypeSequence);
        Assert.Equal(rootNotes, reopenedRoot.Notes);
    }

    [Fact]
    public async Task GroupNotesRespectTheStorageBound()
    {
        using var v = await TestVault.Create();
        var group = new PwGroup { Name = "Bounded notes", ParentId = v.Root.Id,
            Notes = new string('n', PwGroup.MaximumNotesLength + 1) };
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.SaveGroupAsync(group, v.Crypto));
        Assert.DoesNotContain(await v.Storage.LoadAllGroupsAsync(v.Crypto), item => item.Id == group.Id);
    }

    [Fact]
    public async Task GroupTagsRoundTripAndRespectTheStorageBound()
    {
        using var v = await TestVault.Create();
        var group = new PwGroup { Name = "Tagged group", ParentId = v.Root.Id, Tags = "finance;work" };
        await v.Storage.SaveGroupAsync(group, v.Crypto);
        var loaded = Assert.Single(await v.Storage.LoadAllGroupsAsync(v.Crypto), item => item.Id == group.Id);
        Assert.Equal("finance;work", loaded.Tags);

        var oversized = new PwGroup { Name = "Oversized tags", ParentId = v.Root.Id,
            Tags = new string('t', PwGroup.MaximumTagsLength + 1) };
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.SaveGroupAsync(oversized, v.Crypto));
        var invalid = new PwGroup { Name = "Invalid tags", ParentId = v.Root.Id, Tags = "invalid\u0001tag" };
        await Assert.ThrowsAsync<InvalidDataException>(() => v.Storage.SaveGroupAsync(invalid, v.Crypto));
        Assert.DoesNotContain(await v.Storage.LoadAllGroupsAsync(v.Crypto), item => item.Id == oversized.Id || item.Id == invalid.Id);
    }

    [Fact]
    public async Task StaleVaultDefaultsCannotPartiallyReplaceDatabaseMetadataOrUsername()
    {
        using var v = await TestVault.Create();
        var root = Assert.Single(await v.Storage.LoadAllGroupsAsync(v.Crypto), group => group.IsRoot);
        var staleRoot = root.DeepClone();
        root.EnableAutoType = false;
        await v.Storage.SaveVaultDefaultsAsync("current-user", root, v.Crypto);

        staleRoot.EnableSearching = false;
        await Assert.ThrowsAsync<VaultConflictException>(() =>
            v.Storage.SaveVaultDefaultsAsync("stale-user", staleRoot, v.Crypto, description: "must not save on conflict",
                vaultName: "must not save on conflict"));

        Assert.Equal("current-user", await v.Storage.LoadDefaultUserNameAsync());
        Assert.Equal(string.Empty, await v.Storage.LoadDescriptionAsync());
        Assert.Equal("SQLitePass Vault", (await v.Storage.LoadVaultMetadataAsync())!.VaultName);
        var savedRoot = Assert.Single(await v.Storage.LoadAllGroupsAsync(v.Crypto), group => group.IsRoot);
        Assert.False(savedRoot.EnableAutoType);
        Assert.Null(savedRoot.EnableSearching);
    }

    [Fact]
    public async Task VaultDefaultsRejectsAStaleAuthenticatedMetadataRevision()
    {
        using var v = await TestVault.Create();
        using var stale = await v.Storage.LoadVaultDefaultsSnapshotAsync(v.Crypto);
        await v.Storage.SaveVaultNameAsync("Changed concurrently");

        await Assert.ThrowsAsync<VaultConflictException>(() => v.Storage.SaveVaultDefaultsAsync("stale-user",
            stale.RootGroup, v.Crypto, vaultName: "Stale overwrite", maintenanceHistoryDays: 1,
            expectedSnapshotStamp: stale.SnapshotStamp));

        var metadata = (await v.Storage.LoadVaultMetadataAsync())!;
        Assert.Equal("Changed concurrently", metadata.VaultName);
        Assert.Null(metadata.KeePassMaintenanceHistoryDays);
        Assert.Null(metadata.KeePassDatabaseColor);
        Assert.Null(metadata.KeePassMemoryProtection);
        Assert.Equal(string.Empty, await v.Storage.LoadDefaultUserNameAsync());
    }

    [Fact]
    public async Task UpdatingOnlyKeePassDeletedObjectsPreservesExistingDatabaseProvenanceAndSettings()
    {
        using var v = await TestVault.Create();
        DateTime changed = new(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var protection = PwStandardFieldProtection.Title | PwStandardFieldProtection.Password;
        await v.Storage.SaveKeePassMemoryProtectionAsync(protection);
        DateTime settingsChanged = changed.AddDays(-1);
        await v.Storage.SaveKeePassDatabaseProvenanceAsync("Synthetic KeePass generator", changed, 30,
            masterKeyChangeForce: 90, maintenanceHistoryDays: 42, databaseColor: "#123456",
            settingsChanged: settingsChanged,
            customData: new Dictionary<string, string> { ["synthetic-key"] = "synthetic-value" });
        await v.Storage.SaveVaultDefaultsAsync(string.Empty, v.Root, v.Crypto,
            maintenanceHistoryDays: 42, databaseColor: "#123456", memoryProtection: protection);

        var tombstone = new KeePassDeletedObject { Uuid = Guid.NewGuid(), DeletedAt = changed };
        await v.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, deletedObjects: [tombstone]);

        var metadata = (await v.Storage.LoadVaultMetadataAsync())!;
        Assert.Equal("Synthetic KeePass generator", metadata.KeePassGenerator);
        Assert.Equal(changed, metadata.KeePassMasterKeyChanged);
        Assert.Equal(30, metadata.KeePassMasterKeyChangeRec);
        Assert.Equal(90, metadata.KeePassMasterKeyChangeForce);
        Assert.Equal(42, metadata.KeePassMaintenanceHistoryDays);
        Assert.Equal("#123456", metadata.KeePassDatabaseColor);
        Assert.Equal(protection, metadata.KeePassMemoryProtection);
        Assert.Equal(settingsChanged, metadata.KeePassSettingsChanged);
        Assert.Equal("synthetic-value", metadata.KeePassCustomData["synthetic-key"]);
        Assert.Equal(tombstone.Uuid, Assert.Single(metadata.KeePassDeletedObjects).Uuid);
    }

    [Fact]
    public async Task HistoryRetentionUsesCountAndSerializedSizeLimitsAndSurvivesReopen()
    {
        using var v = await TestVault.Create();
        Assert.Equal(VaultMetadata.DefaultHistoryMaxItems, (await v.Storage.LoadVaultMetadataAsync())!.EffectiveHistoryMaxItems);
        Assert.Equal(VaultMetadata.DefaultHistoryMaxSize, (await v.Storage.LoadVaultMetadataAsync())!.EffectiveHistoryMaxSize);

        var entry = new PwEntry { GroupId = v.Root.Id, Title = "Version 0" };
        for (int index = 0; index < 5; index++)
        {
            PwEntryHistory snapshot = entry.CreateHistorySnapshot();
            snapshot.SavedAt = DateTime.UtcNow.AddMinutes(index - 5);
            entry.History.Add(snapshot);
            entry.Title = $"Version {index + 1}";
        }

        await v.Storage.SaveHistoryRetentionAsync(historyMaxItems: 2, historyMaxSize: -1, v.Crypto);
        await v.Storage.SaveEntryAsync(entry, v.Crypto);
        Assert.Equal(new[] { "Version 3", "Version 4" }, entry.History.Select(history => history.Title));

        PwEntry loaded = Assert.Single(await v.Storage.LoadEntriesAsync(v.Root.Id, v.Crypto));
        Assert.Equal(entry.History.Select(history => history.Id), loaded.History.Select(history => history.Id));
        Assert.Equal(2, (await v.Storage.LoadVaultMetadataAsync())!.EffectiveHistoryMaxItems);

        PwEntryHistory newest = loaded.History.Last();
        long newestSize = EntryHistoryRetention.GetSerializedSizeBytes(newest);
        await v.Storage.SaveHistoryRetentionAsync(historyMaxItems: -1, historyMaxSize: newestSize, v.Crypto);
        await v.Storage.SaveEntryAsync(loaded, v.Crypto);
        Assert.Equal(new[] { "Version 4" }, loaded.History.Select(history => history.Title));

        await v.Storage.CloseAsync();
        using var reopened = new SqliteStorageProvider(v.Storage.FilePath, enableBackup: false);
        using var master = new MasterKey("test-only-password");
        var metadata = (await reopened.LoadVaultMetadataAsync())!;
        using var crypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64),
            metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
        await reopened.AuthenticateAsync(crypto);
        Assert.Equal(-1, (await reopened.LoadVaultMetadataAsync())!.EffectiveHistoryMaxItems);
        Assert.Equal(newestSize, (await reopened.LoadVaultMetadataAsync())!.EffectiveHistoryMaxSize);
        PwEntry persisted = Assert.Single(await reopened.LoadEntriesAsync(v.Root.Id, crypto));
        Assert.Equal(new[] { "Version 4" }, persisted.History.Select(history => history.Title));
        persisted.ClearSecrets();
        loaded.ClearSecrets();
    }

    [Fact]
    public async Task FailedBatchDoesNotApplyHistoryPruningToCallerModels()
    {
        using var v = await TestVault.Create();
        var first = new PwEntry { GroupId = v.Root.Id, Title = "First" };
        var second = new PwEntry { GroupId = v.Root.Id, Title = "Second" };
        await v.Storage.SaveEntriesBatchAsync([first, second], v.Crypto);
        var staleSecond = second.DeepClone();

        for (int index = 0; index < 3; index++)
        {
            PwEntryHistory history = first.CreateHistorySnapshot();
            history.SavedAt = DateTime.UtcNow.AddMinutes(index - 3);
            first.History.Add(history);
        }
        first.Title = "First edited";
        second.Title = "Second changed elsewhere";
        await v.Storage.SaveEntryAsync(second, v.Crypto);
        staleSecond.History.Add(staleSecond.CreateHistorySnapshot());
        staleSecond.History.Add(staleSecond.CreateHistorySnapshot());

        await v.Storage.SaveHistoryRetentionAsync(1, -1, v.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => v.Storage.SaveEntriesBatchAsync([first, staleSecond], v.Crypto));

        Assert.Equal(3, first.History.Count);
        Assert.Equal(2, staleSecond.History.Count);
        PwEntry persistedFirst = (await v.Storage.LoadEntriesAsync(v.Root.Id, v.Crypto)).Single(entry => entry.Id == first.Id);
        Assert.Empty(persistedFirst.History);
        first.ClearSecrets();
        second.ClearSecrets();
        staleSecond.ClearSecrets();
        persistedFirst.ClearSecrets();
    }

    [Fact]
    public async Task HistoryRetentionRejectsInvalidLimitsBeforeWriting()
    {
        using var v = await TestVault.Create();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => v.Storage.SaveHistoryRetentionAsync(-2, -1, v.Crypto));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => v.Storage.SaveHistoryRetentionAsync(1, -2, v.Crypto));
        Assert.Equal(VaultMetadata.DefaultHistoryMaxItems, (await v.Storage.LoadVaultMetadataAsync())!.EffectiveHistoryMaxItems);
    }

    [Fact]
    public void DefaultHistoryRetentionDoesNotChangeLegacyMetadataSerialization()
    {
        string json = JsonSerializer.Serialize(new VaultMetadata());
        Assert.DoesNotContain("HistoryMaxItems", json, StringComparison.Ordinal);
        Assert.DoesNotContain("HistoryMaxSize", json, StringComparison.Ordinal);
        Assert.DoesNotContain("UseKeePassHistorySize", json, StringComparison.Ordinal);
    }

    [Fact]
    public void HistorySerializedSizeMatchesUtf8JsonLengthIncludingEscapes()
    {
        var history = new PwEntryHistory
        {
            Title = "Ω \"quoted\" <title>",
            Password = "line one\nline two",
            SnapshotJson = "{\"notes\":\"\u0001\uD83D\uDD10\"}"
        };
        int expectedBytes = System.Text.Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(history, EntrySerialization.Options));
        Assert.Equal(expectedBytes, EntryHistoryRetention.GetSerializedSizeBytes(history));
    }

    [Fact]
    public async Task HistoryMaintenanceDeletesOldRevisionsAcrossActiveAndRecycleBinEntries()
    {
        using var v = await TestVault.Create(backup: true);
        var old = new PwEntry { GroupId = v.Root.Id, Title = "Old history" };
        var mixed = new PwEntry { GroupId = v.Root.Id, Title = "Mixed history" };
        var trash = new PwEntry { GroupId = v.Trash.Id, Title = "Recycle Bin history" };
        var recent = new PwEntry { GroupId = v.Root.Id, Title = "Recent history" };
        AddHistory(old, "Old revision", DateTime.UtcNow.AddYears(-5));
        AddHistory(mixed, "Old mixed revision", DateTime.UtcNow.AddYears(-5));
        AddHistory(mixed, "Recent mixed revision", DateTime.UtcNow.AddHours(-2));
        AddHistory(trash, "Old recycle-bin revision", DateTime.UtcNow.AddYears(-5));
        AddHistory(recent, "Recent revision", DateTime.UtcNow.AddHours(-2));
        await v.Storage.SaveEntriesBatchAsync([old, mixed, trash, recent], v.Crypto);

        HistoryMaintenanceResult result = await v.Storage.DeleteHistoryOlderThanDaysAsync(365, v.Crypto);

        Assert.Equal(4, result.EntriesScanned);
        Assert.Equal(3, result.EntriesChanged);
        Assert.Equal(3, result.RevisionsRemoved);
        var stored = await v.Storage.LoadSnapshotAsync(v.Crypto);
        try
        {
            PwEntry storedOld = stored.Entries.Single(entry => entry.Id == old.Id);
            PwEntry storedMixed = stored.Entries.Single(entry => entry.Id == mixed.Id);
            PwEntry storedTrash = stored.Entries.Single(entry => entry.Id == trash.Id);
            PwEntry storedRecent = stored.Entries.Single(entry => entry.Id == recent.Id);
            Assert.Empty(storedOld.History);
            Assert.Equal(2, storedOld.Revision);
            Assert.Equal("Recent mixed revision", Assert.Single(storedMixed.History).Title);
            Assert.Equal(2, storedMixed.Revision);
            Assert.Empty(storedTrash.History);
            Assert.Equal(2, storedTrash.Revision);
            Assert.Equal("Recent revision", Assert.Single(storedRecent.History).Title);
            Assert.Equal(1, storedRecent.Revision);
        }
        finally { foreach (PwEntry entry in stored.Entries) entry.ClearSecrets(); }

        Assert.Single(Directory.GetFiles(v.DirectoryPath, "vault.kpd.pre-history-maintenance-*.backup"));
        old.ClearSecrets(); mixed.ClearSecrets(); trash.ClearSecrets(); recent.ClearSecrets();
    }

    [Fact]
    public async Task CancelledHistoryMaintenanceRollsBackEveryRevisionChange()
    {
        using var v = await TestVault.Create();
        var first = new PwEntry { GroupId = v.Root.Id, Title = "First" };
        var second = new PwEntry { GroupId = v.Root.Id, Title = "Second" };
        AddHistory(first, "First old revision", DateTime.UtcNow.AddYears(-2));
        AddHistory(second, "Second old revision", DateTime.UtcNow.AddYears(-2));
        await v.Storage.SaveEntriesBatchAsync([first, second], v.Crypto);
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => v.Storage.DeleteHistoryOlderThanDaysAsync(
            365, v.Crypto, cancellation.Token, new CancelAfterMaintenanceProgress(cancellation)));

        var stored = await v.Storage.LoadSnapshotAsync(v.Crypto);
        try
        {
            Assert.All(stored.Entries, entry => Assert.Single(entry.History));
            Assert.All(stored.Entries, entry => Assert.Equal(1, entry.Revision));
        }
        finally
        {
            foreach (PwEntry entry in stored.Entries) entry.ClearSecrets();
            first.ClearSecrets(); second.ClearSecrets();
        }
    }

    [Fact]
    public async Task HistoryMaintenanceRejectsInvalidAgeBeforeWriting()
    {
        using var v = await TestVault.Create();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => v.Storage.DeleteHistoryOlderThanDaysAsync(-1, v.Crypto));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => v.Storage.DeleteHistoryOlderThanDaysAsync(365_001, v.Crypto));
    }

    [Fact]
    public async Task HistoryMaintenanceZeroDaysRemovesPastRevisions()
    {
        using var v = await TestVault.Create();
        var entry = new PwEntry { GroupId = v.Root.Id, Title = "Synthetic zero-day history" };
        AddHistory(entry, "Synthetic old revision", DateTime.UtcNow.AddMinutes(-1));
        await v.Storage.SaveEntryAsync(entry, v.Crypto);

        HistoryMaintenanceResult result = await v.Storage.DeleteHistoryOlderThanDaysAsync(0, v.Crypto);

        Assert.Equal(1, result.RevisionsRemoved);
        PwEntry stored = Assert.Single(await v.Storage.LoadEntriesAsync(v.Root.Id, v.Crypto));
        Assert.Empty(stored.History);
        entry.ClearSecrets();
        stored.ClearSecrets();
    }

    [Fact]
    public async Task NewVaultUsesTheSelectedKeyDerivationParametersAndReopens()
    {
        var directory = Directory.CreateTempSubdirectory("SQLitePass-kdf-vault-");
        string path = Path.Combine(directory.FullName, "calibrated.kpd");
        using var master = new MasterKey("synthetic-kdf-test-password");
        var parameters = new KdfParameters(1, 8192, 1);
        try
        {
            await using (var created = await VaultSession.CreateAsync(path, master,
                new AppSettings { EnableDualFileBackup = false }, "General", "Recycle bin",
                kdfParameters: parameters))
            {
                Assert.Equal(parameters.Iterations, created.Metadata.KdfIterations);
                Assert.Equal(parameters.MemoryKb, created.Metadata.KdfMemoryKb);
                Assert.Equal(parameters.Parallelism, created.Metadata.KdfParallelism);
            }

            await using var reopened = await VaultSession.OpenAsync(path, master,
                new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(true));
            Assert.NotNull(reopened);
            Assert.Equal(parameters, new KdfParameters(reopened.Metadata.KdfIterations,
                reopened.Metadata.KdfMemoryKb, reopened.Metadata.KdfParallelism));
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void AddHistory(PwEntry entry, string title, DateTime savedAt)
    {
        PwEntryHistory history = entry.CreateHistorySnapshot();
        history.Title = title;
        history.SavedAt = savedAt;
        entry.History.Add(history);
    }

    private sealed class CancelAfterMaintenanceProgress(CancellationTokenSource cancellation) : IProgress<HistoryMaintenanceProgress>
    {
        public void Report(HistoryMaintenanceProgress value)
        {
            if (value.CompletedEntries > 0) cancellation.Cancel();
        }
    }
}
