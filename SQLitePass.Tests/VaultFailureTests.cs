using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task SuccessfulBackupRemovesTemporaryDatabaseAndJournals()
    {
        using var vault = await TestVault.Create(backup: true);
        await vault.Add();

        Assert.Null(vault.Storage.LastBackupError);
        Assert.True(File.Exists(vault.Storage.BackupFilePath));
        Assert.Empty(Directory.GetFiles(vault.DirectoryPath, "*.tmp*"));
    }

    [Fact]
    public async Task SimulatedFullDiskBeforeCommitRollsBackWithoutUpdatingBackup()
    {
        using var vault = await TestVault.Create(backup: true); var entry = await vault.Add();
        byte[] backup = File.ReadAllBytes(vault.Storage.BackupFilePath);
        vault.Storage.SimulateIoFailure = stage => { if (stage == VaultIoStage.BeforeCommit) throw new IOException("Synthetic full disk"); };
        entry.Password = "must roll back";
        await Assert.ThrowsAsync<IOException>(() => vault.Storage.SaveEntryAsync(entry, vault.Crypto));
        vault.Storage.SimulateIoFailure = null;
        Assert.Equal("secret", (await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto)).Password);
        Assert.Equal(backup, File.ReadAllBytes(vault.Storage.BackupFilePath));
    }

    [Theory]
    [InlineData((int)VaultIoStage.BackupCopied)]
    [InlineData((int)VaultIoStage.BeforeBackupReplacement)]
    public async Task BackupIoFailurePreservesPreviousBackupAndReportsCommittedSave(int failure)
    {
        using var vault = await TestVault.Create(backup: true); var entry = await vault.Add();
        byte[] backup = File.ReadAllBytes(vault.Storage.BackupFilePath);
        vault.Storage.SimulateIoFailure = stage => { if ((int)stage == failure) throw new IOException("Synthetic removal of device"); };
        entry.Password = "committed"; await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        Assert.NotNull(vault.Storage.LastBackupError);
        Assert.Equal("committed", (await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto)).Password);
        Assert.Equal(backup, File.ReadAllBytes(vault.Storage.BackupFilePath));
        Assert.Empty(Directory.GetFiles(vault.DirectoryPath, "*.tmp*"));
    }

    [Fact]
    public async Task CorruptSecondaryBackupCopyIsRejectedBeforeReplacingItsPreviousGeneration()
    {
        string secondaryDirectory = Path.Combine(Path.GetTempPath(), "SQLitePass-secondary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(secondaryDirectory);
        try
        {
            using var vault = await TestVault.Create(backup: true, secondaryBackupDirectory: secondaryDirectory);
            var metadata = (await vault.Storage.LoadVaultMetadataAsync())!;
            string secondaryPath = Path.Combine(secondaryDirectory, $"{metadata.VaultId:N}.kpd.backup");
            byte[] previousSecondary = await File.ReadAllBytesAsync(secondaryPath);
            vault.Storage.SimulateIoFailure = stage =>
            {
                if (stage != VaultIoStage.SecondaryBackupCopied) return;
                string candidate = Assert.Single(Directory.GetFiles(secondaryDirectory, "*.tmp"));
                File.WriteAllBytes(candidate, [0x53, 0x51, 0x4c, 0x69, 0x74, 0x65]);
            };

            PwEntry committed = await vault.Add("secondary corruption check");

            Assert.Equal("secondary corruption check", (await vault.Storage.LoadEntryAsync(committed.Id, vault.Crypto)).Password);
            Assert.NotNull(vault.Storage.LastBackupError);
            Assert.Equal(previousSecondary, await File.ReadAllBytesAsync(secondaryPath));
            Assert.Empty(Directory.GetFiles(secondaryDirectory, "*.tmp"));
        }
        finally { Directory.Delete(secondaryDirectory, recursive: true); }
    }

    [Fact]
    public async Task SecondaryPublicationFailureKeepsPreviousGenerationAndCleansTemporaryCopy()
    {
        string secondaryDirectory = Path.Combine(Path.GetTempPath(), "SQLitePass-secondary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(secondaryDirectory);
        try
        {
            using var vault = await TestVault.Create(backup: true, secondaryBackupDirectory: secondaryDirectory);
            var metadata = (await vault.Storage.LoadVaultMetadataAsync())!;
            string secondaryPath = Path.Combine(secondaryDirectory, $"{metadata.VaultId:N}.kpd.backup");
            byte[] previousSecondary = await File.ReadAllBytesAsync(secondaryPath);
            vault.Storage.SimulateIoFailure = stage =>
            {
                if (stage == VaultIoStage.BeforeSecondaryBackupReplacement)
                    throw new IOException("Synthetic secondary device removal");
            };

            PwEntry committed = await vault.Add("secondary publication check");

            Assert.Equal("secondary publication check", (await vault.Storage.LoadEntryAsync(committed.Id, vault.Crypto)).Password);
            Assert.NotNull(vault.Storage.LastBackupError);
            Assert.Equal(previousSecondary, await File.ReadAllBytesAsync(secondaryPath));
            Assert.Empty(Directory.GetFiles(secondaryDirectory, "*.tmp"));
        }
        finally { Directory.Delete(secondaryDirectory, recursive: true); }
    }

    [Fact]
    public async Task RecoveryCopyAuthenticatesAndPreservesCompleteVaultAndFormatTwo()
    {
        using var vault = await TestVault.Create(backup: true);
        var parent = new PwGroup { Name = "Synthetic recovery parent", ParentId = vault.Root.Id };
        var child = new PwGroup { Name = "Synthetic recovery child", ParentId = parent.Id };
        await vault.Storage.SaveGroupsBatchAsync([parent, child], vault.Crypto);
        var entry = new PwEntry { GroupId = child.Id, Title = "Synthetic recovery record", UserName = "fixture-user",
            Password = "fixture-password", Notes = "recovery payload", Revision = 0 };
        entry.CustomFields.Add(new PwCustomField { Key = "fixture-key", Value = "fixture-value" });
        entry.Attachments.Add(new PwAttachment { FileName = "fixture.bin", Data = [3, 1, 4, 1, 5] });
        entry.History.Add(entry.CreateHistorySnapshot());
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        await vault.Storage.TrashGroupAsync(parent.Id, vault.Crypto);
        var before = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
        try
        {
            var expectedParent = before.Groups.Single(group => group.Id == parent.Id);
            var expectedChild = before.Groups.Single(group => group.Id == child.Id);
            var expectedEntry = before.Entries.Single(item => item.Id == entry.Id);
            Assert.Equal(vault.Trash.Id, expectedParent.ParentId);
            Assert.Equal(expectedParent.Id, expectedChild.ParentId);
            Assert.Equal(expectedChild.Id, expectedEntry.GroupId);

            string destination = Path.Combine(vault.DirectoryPath, "recovered.kpd");
            using var master = new MasterKey("test-only-password");
            await SqliteStorageProvider.RecoverBackupCopyAsync(vault.Storage.BackupFilePath, destination, master);

            using var recovered = new SqliteStorageProvider(destination, enableBackup: false);
            var recoveredMetadata = (await recovered.LoadVaultMetadataAsync())!;
            Assert.Equal(before.Metadata.VaultId, recoveredMetadata.VaultId);
            using var crypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(recoveredMetadata.SaltBase64),
                recoveredMetadata.KdfIterations, recoveredMetadata.KdfMemoryKb, recoveredMetadata.KdfParallelism);
            await recovered.AuthenticateAsync(crypto);
            var after = await recovered.LoadSnapshotAsync(crypto);
            try
            {
                Assert.Equal(before.Groups.Select(group => (group.Id, group.ParentId, group.Revision)).OrderBy(item => item.Id),
                    after.Groups.Select(group => (group.Id, group.ParentId, group.Revision)).OrderBy(item => item.Id));
                var recoveredEntry = Assert.Single(after.Entries);
                Assert.Equal(expectedEntry.Revision, recoveredEntry.Revision);
                Assert.Equal(expectedEntry.Title, recoveredEntry.Title);
                Assert.Equal(expectedEntry.Password, recoveredEntry.Password);
                Assert.Equal(expectedEntry.GroupId, recoveredEntry.GroupId);
                Assert.Equal(expectedEntry.CustomFields.Select(field => (field.Key, field.Value)),
                    recoveredEntry.CustomFields.Select(field => (field.Key, field.Value)));
                Assert.Equal(expectedEntry.Attachments.Select(file => (file.FileName, file.Data)),
                    recoveredEntry.Attachments.Select(file => (file.FileName, file.Data)));
                Assert.Equal(expectedEntry.History.Select(history => (history.Id, history.Title)),
                    recoveredEntry.History.Select(history => (history.Id, history.Title)));
                Assert.Equal(2, ReadUserVersion(destination));
            }
            finally
            {
                foreach (PwEntry item in before.Entries) item.ClearSecrets();
                foreach (PwEntry item in after.Entries) item.ClearSecrets();
            }
        }
        finally { foreach (PwEntry item in before.Entries) item.ClearSecrets(); }
    }

    [Fact]
    public async Task RecoveryCopyIncludesCommittedWalDataWhileAnOlderReaderIsOpen()
    {
        using var vault = await TestVault.Create(backup: true);
        using var master = new MasterKey("test-only-password");
        string backupPath = vault.Storage.BackupFilePath;
        using var reader = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = backupPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        reader.Open();
        using var readTransaction = reader.BeginTransaction(deferred: true);
        using (var read = reader.CreateCommand())
        {
            read.Transaction = readTransaction;
            read.CommandText = "SELECT COUNT(*) FROM sp_entries";
            Assert.Equal(0L, (long)read.ExecuteScalar()!);
        }

        var metadata = (await vault.Storage.LoadVaultMetadataAsync())!;
        using var writer = new SqliteStorageProvider(backupPath, enableBackup: false);
        using var writerCrypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64),
            metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
        await writer.AuthenticateAsync(writerCrypto);
        var walEntry = new PwEntry { GroupId = vault.Root.Id, Title = "Committed WAL record", Password = "fixture-wal-value" };
        await writer.SaveEntryAsync(walEntry, writerCrypto);

        Assert.True(File.Exists(backupPath + "-wal"));
        Assert.True(new FileInfo(backupPath + "-wal").Length > 32);
        using (var oldSnapshotRead = reader.CreateCommand())
        {
            oldSnapshotRead.Transaction = readTransaction;
            oldSnapshotRead.CommandText = "SELECT COUNT(*) FROM sp_entries";
            Assert.Equal(0L, (long)oldSnapshotRead.ExecuteScalar()!);
        }

        string destination = Path.Combine(vault.DirectoryPath, "wal-recovered.kpd");
        await SqliteStorageProvider.RecoverBackupCopyAsync(backupPath, destination, master);
        using var recovered = new SqliteStorageProvider(destination, enableBackup: false);
        var recoveredMetadata = (await recovered.LoadVaultMetadataAsync())!;
        using var recoveredCrypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(recoveredMetadata.SaltBase64),
            recoveredMetadata.KdfIterations, recoveredMetadata.KdfMemoryKb, recoveredMetadata.KdfParallelism);
        await recovered.AuthenticateAsync(recoveredCrypto);
        var recoveredEntry = Assert.Single(await recovered.LoadEntriesAsync(null, recoveredCrypto));
        try
        {
            Assert.Equal(walEntry.Id, recoveredEntry.Id);
            Assert.Equal(walEntry.Revision, recoveredEntry.Revision);
            Assert.Equal("fixture-wal-value", recoveredEntry.Password);
        }
        finally { recoveredEntry.ClearSecrets(); }
    }

    [Fact]
    public async Task RecoveryCopyFailureCancellationAndOccupiedDestinationPreserveFilesAndCleanOwnedStaging()
    {
        using var vault = await TestVault.Create(backup: true);
        using var master = new MasterKey("test-only-password");
        string unrelatedStage = Path.Combine(vault.DirectoryPath, ".sqlitepass-recovery-user-owned");
        Directory.CreateDirectory(unrelatedStage);
        string unrelatedMarker = Path.Combine(unrelatedStage, "keep.txt");
        await File.WriteAllTextAsync(unrelatedMarker, "keep");
        try
        {
            string occupied = Path.Combine(vault.DirectoryPath, "occupied.kpd");
            byte[] marker = [9, 8, 7, 6];
            await File.WriteAllBytesAsync(occupied, marker);
            await Assert.ThrowsAsync<IOException>(() => SqliteStorageProvider.RecoverBackupCopyAsync(
                vault.Storage.BackupFilePath, occupied, master));
            Assert.Equal(marker, await File.ReadAllBytesAsync(occupied));

            string failed = Path.Combine(vault.DirectoryPath, "failed.kpd");
            await Assert.ThrowsAsync<IOException>(() => SqliteStorageProvider.RecoverBackupCopyAsync(
                vault.Storage.BackupFilePath, failed, master, CancellationToken.None, stage =>
                {
                    if (stage == VaultIoStage.BeforeRecoveryCopyPublication)
                        throw new IOException("Synthetic full disk before publication");
                }));
            Assert.False(File.Exists(failed));

            string cancelled = Path.Combine(vault.DirectoryPath, "cancelled.kpd");
            using var cancellation = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SqliteStorageProvider.RecoverBackupCopyAsync(
                vault.Storage.BackupFilePath, cancelled, master, cancellation.Token, stage =>
                {
                    if (stage == VaultIoStage.RecoveryCopyValidated) cancellation.Cancel();
                }));
            Assert.False(File.Exists(cancelled));
            Assert.True(File.Exists(unrelatedMarker));
            Assert.Equal([unrelatedStage], Directory.GetDirectories(vault.DirectoryPath, ".sqlitepass-recovery-*"));
        }
        finally { Directory.Delete(unrelatedStage, recursive: true); }
    }

    [Fact]
    public async Task AbruptProcessExitAfterRecoveryValidationNeverPublishesTheDestination()
    {
        using var vault = await TestVault.Create(backup: true);
        byte[] sourceBackup = await File.ReadAllBytesAsync(vault.Storage.BackupFilePath);
        string destination = Path.Combine(vault.DirectoryPath, "interrupted.kpd");
        string signal = Path.Combine(vault.DirectoryPath, "recovery-paused.txt");
        string testAssembly = typeof(VaultSecurityTests).Assembly.Location;
        var start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in new[] { "exec", "--runtimeconfig", Path.ChangeExtension(testAssembly, ".runtimeconfig.json"),
            "--depsfile", Path.ChangeExtension(testAssembly, ".deps.json"), typeof(SQLitePass.TestHost.Marker).Assembly.Location,
            "--recover-copy-pause", vault.Storage.BackupFilePath, destination, signal }) start.ArgumentList.Add(argument);
        using var child = System.Diagnostics.Process.Start(start)!;
        string? ownedStage = null;
        try
        {
            var timeout = System.Diagnostics.Stopwatch.StartNew();
            while (!File.Exists(signal) && !child.HasExited && timeout.Elapsed < TimeSpan.FromSeconds(20))
                await Task.Delay(25);
            Assert.True(File.Exists(signal), child.HasExited
                ? $"Recovery child exited before the publication checkpoint with code {child.ExitCode}."
                : "Recovery child did not reach the publication checkpoint.");

            ownedStage = Assert.Single(Directory.GetDirectories(vault.DirectoryPath, ".sqlitepass-recovery-*"));
            Assert.True(File.Exists(Path.Combine(ownedStage, "candidate.kpd")));
            Assert.False(File.Exists(destination));
            child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync();

            Assert.False(File.Exists(destination));
            Assert.Equal(sourceBackup, await File.ReadAllBytesAsync(vault.Storage.BackupFilePath));
        }
        finally
        {
            if (!child.HasExited) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); }
            if (ownedStage is not null)
            {
                string resolved = Path.GetFullPath(ownedStage);
                if (Path.GetDirectoryName(resolved) != Path.GetFullPath(vault.DirectoryPath) ||
                    !Path.GetFileName(resolved).StartsWith(".sqlitepass-recovery-", StringComparison.Ordinal))
                    throw new InvalidOperationException("Refusing to remove a recovery stage not owned by this test.");
                Directory.Delete(resolved, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("before-commit", false)]
    [InlineData("after-commit", true)]
    public async Task AbruptExitAtCommitBoundaryReopensToTheLastConfirmedState(string boundary, bool expectNewEntry)
    {
        using var vault = await TestVault.Create();
        PwEntry baseline = await vault.Add("synthetic-baseline");
        Guid baselineId = baseline.Id;
        baseline.ClearSecrets();
        string path = vault.Storage.FilePath;
        string signal = Path.Combine(vault.DirectoryPath, "commit-boundary.signal");
        vault.Storage.Dispose();
        SqliteConnection? walAnchor = null;
        SqliteTransaction? olderReadSnapshot = null;
        try
        {
            if (expectNewEntry)
            {
                walAnchor = new SqliteConnection(new SqliteConnectionStringBuilder
                    { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
                walAnchor.Open();
                using (var disableAutoCheckpoint = walAnchor.CreateCommand())
                {
                    disableAutoCheckpoint.CommandText = "PRAGMA wal_autocheckpoint=0";
                    disableAutoCheckpoint.ExecuteNonQuery();
                }
                olderReadSnapshot = walAnchor.BeginTransaction(deferred: true);
                using (var establishReadSnapshot = walAnchor.CreateCommand())
                {
                    establishReadSnapshot.Transaction = olderReadSnapshot;
                    establishReadSnapshot.CommandText = "SELECT COUNT(*) FROM sp_entries";
                    Assert.Equal(1L, (long)establishReadSnapshot.ExecuteScalar()!);
                }
            }

            using var child = StartTestHost("--commit-boundary-pause", boundary, path, signal);
            int childExitCode;
            try
            {
                await WaitForTestHostSignalAsync(child, signal, TimeSpan.FromSeconds(20));
                Assert.Equal(boundary == "before-commit" ? "before-commit" : "after-commit", await File.ReadAllTextAsync(signal));
                Assert.False(child.HasExited);
                if (expectNewEntry)
                {
                    Assert.True(File.Exists(path + "-wal"));
                    Assert.True(new FileInfo(path + "-wal").Length > 32);
                }
                child.Kill(entireProcessTree: true);
                await child.WaitForExitAsync();
                childExitCode = child.ExitCode;
            }
            finally
            {
                if (!child.HasExited) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); }
            }

            olderReadSnapshot?.Dispose();
            olderReadSnapshot = null;
            walAnchor?.Dispose();
            walAnchor = null;

            await AssertVaultFilesReleasedAsync(path, $"commit-boundary/{boundary}");
            using var reopened = new SqliteStorageProvider(path, enableBackup: false);
            await AssertCrashRecoveryIntegrityAsync(reopened, path, $"commit-boundary/{boundary}", child.Id, childExitCode);
            using var crypto = await CreateTestCryptoAsync(reopened);
            await reopened.AuthenticateAsync(crypto);
            var snapshot = await reopened.LoadSnapshotAsync(crypto);
            try
            {
                Assert.Equal(2, ReadUserVersion(path));
                Assert.Contains(snapshot.Entries, item => item.Id == baselineId);
                Assert.Equal(expectNewEntry ? 2 : 1, snapshot.Entries.Count);
                Assert.Equal(expectNewEntry,
                    snapshot.Entries.Any(item => item.Title == "Synthetic process-boundary commit"));
            }
            finally { foreach (PwEntry entry in snapshot.Entries) entry.ClearSecrets(); }
        }
        finally
        {
            olderReadSnapshot?.Dispose();
            walAnchor?.Dispose();
        }

        await AssertVaultFilesReleasedAsync(path, $"commit-boundary/{boundary}/after-reopen");
    }

    [Fact]
    public async Task AbruptExitWhileWalCheckpointWaitsForReaderPreservesCommittedVault()
    {
        using var vault = await TestVault.Create();
        PwEntry baseline = await vault.Add("synthetic-checkpoint-baseline");
        Guid baselineId = baseline.Id;
        baseline.ClearSecrets();
        string path = vault.Storage.FilePath;
        string signal = Path.Combine(vault.DirectoryPath, "checkpoint.signal");
        vault.Storage.Dispose();
        using var checkpointAnchor = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        checkpointAnchor.Open();
        using (var retainAuthenticatedWalFrame = checkpointAnchor.CreateCommand())
        {
            retainAuthenticatedWalFrame.CommandText = "PRAGMA wal_autocheckpoint=0; REINDEX sp_entries_group";
            retainAuthenticatedWalFrame.ExecuteNonQuery();
        }
        Assert.True(File.Exists(path + "-wal"));
        Assert.True(new FileInfo(path + "-wal").Length > 32);

        using var reader = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        reader.Open();
        using var readTransaction = reader.BeginTransaction(deferred: true);
        using (var read = reader.CreateCommand())
        {
            read.Transaction = readTransaction;
            read.CommandText = "SELECT COUNT(*) FROM sp_entries";
            Assert.Equal(1L, (long)read.ExecuteScalar()!);
        }

        using var child = StartTestHost("--checkpoint-pause", path, signal);
        int childExitCode;
        try
        {
            await WaitForTestHostSignalAsync(child, signal, TimeSpan.FromSeconds(20));
            Assert.Equal("checkpoint-in-flight", await File.ReadAllTextAsync(signal));
            Assert.False(child.HasExited);
            child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync();
            childExitCode = child.ExitCode;
        }
        finally
        {
            if (!child.HasExited) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); }
        }

        readTransaction.Dispose();
        reader.Dispose();
        checkpointAnchor.Dispose();
        await AssertVaultFilesReleasedAsync(path, "wal-checkpoint-in-flight");
        using (var reopened = new SqliteStorageProvider(path, enableBackup: false))
        {
            await AssertCrashRecoveryIntegrityAsync(reopened, path, "wal-checkpoint-in-flight", child.Id, childExitCode);
            using var crypto = await CreateTestCryptoAsync(reopened);
            await reopened.AuthenticateAsync(crypto);
            var snapshot = await reopened.LoadSnapshotAsync(crypto, includeDetails: false);
            try
            {
                Assert.Equal(2, ReadUserVersion(path));
                Assert.Equal(baselineId, Assert.Single(snapshot.Entries).Id);
            }
            finally { foreach (PwEntry entry in snapshot.Entries) entry.ClearSecrets(); }
        }

        await AssertVaultFilesReleasedAsync(path, "wal-checkpoint-in-flight/after-reopen");
    }

    private static System.Diagnostics.Process StartTestHost(params string[] arguments)
    {
        string testAssembly = typeof(VaultSecurityTests).Assembly.Location;
        var start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in new[] { "exec", "--runtimeconfig", Path.ChangeExtension(testAssembly, ".runtimeconfig.json"),
            "--depsfile", Path.ChangeExtension(testAssembly, ".deps.json"), typeof(SQLitePass.TestHost.Marker).Assembly.Location }
            .Concat(arguments)) start.ArgumentList.Add(argument);
        return System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Could not start the synthetic test host.");
    }

    private static async Task WaitForTestHostSignalAsync(System.Diagnostics.Process child, string signal, TimeSpan timeout)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (!File.Exists(signal) && !child.HasExited && timer.Elapsed < timeout)
            await Task.Delay(25);
        Assert.True(File.Exists(signal), child.HasExited
            ? $"The synthetic child exited before its checkpoint signal with code {child.ExitCode}."
            : "The synthetic child did not reach its checkpoint signal.");
    }

    private static async Task AssertCrashRecoveryIntegrityAsync(SqliteStorageProvider storage, string path,
        string scenario, int childProcessId, int childExitCode)
    {
        bool intact;
        try { intact = await storage.CheckDatabaseIntegrityAsync(); }
        catch (SqliteException ex)
        {
            Assert.Fail($"{scenario} failed database integrity after child process {childProcessId} exited with code {childExitCode}. " +
                $"SQLite base error={ex.SqliteErrorCode}, extended error={ex.SqliteExtendedErrorCode}, message={ex.Message}. " +
                CaptureRecoveryDiagnostics(path));
            return;
        }
        Assert.True(intact, $"{scenario} returned an integrity failure after child process {childProcessId} exited with code {childExitCode}. " +
            CaptureRecoveryDiagnostics(path));
    }

    private static async Task AssertVaultFilesReleasedAsync(string path, string scenario)
    {
        if (!OperatingSystem.IsWindows()) return;
        string[] candidates = [path, path + "-wal", path + "-shm"];
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        string[] lockedFiles;
        do
        {
            lockedFiles = candidates.Where(File.Exists).Where(candidate => !CanOpenExclusiveRead(candidate)).ToArray();
            if (lockedFiles.Length == 0) return;
            if (timeout.Elapsed >= TimeSpan.FromSeconds(5)) break;
            await Task.Delay(50);
        } while (true);

        Assert.Fail($"{scenario} left SQLite files with incompatible open handles after connection disposal. " +
            $"Locked files: {string.Join(", ", lockedFiles.Select(DescribeFile))}. {CaptureRecoveryDiagnostics(path)}");
    }

    private static bool CanOpenExclusiveRead(string path)
    {
        try { using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static string CaptureRecoveryDiagnostics(string path)
    {
        string sqliteVersion;
        try
        {
            using var memory = new SqliteConnection("Data Source=:memory:");
            memory.Open();
            using var command = memory.CreateCommand(); command.CommandText = "SELECT sqlite_version()";
            sqliteVersion = Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) ?? "unknown";
        }
        catch (Exception ex) { sqliteVersion = $"unavailable ({ex.GetType().Name}: {ex.Message})"; }

        string[] files = [path, path + "-wal", path + "-shm"];
        return $"Recovery diagnostics: OS={RuntimeInformation.OSDescription}; framework={RuntimeInformation.FrameworkDescription}; " +
            $"SQLite={sqliteVersion}; database={DescribeFile(path)}; sidecars=[{string.Join("; ", files.Skip(1).Select(DescribeFile))}].";
    }

    private static string DescribeFile(string path)
    {
        if (!File.Exists(path)) return $"{Path.GetFileName(path)} missing";
        try
        {
            var file = new FileInfo(path);
            bool exclusive = CanOpenExclusiveRead(path);
            return $"{Path.GetFileName(path)} exists length={file.Length} attributes={file.Attributes} " +
                $"lastWriteUtc={file.LastWriteTimeUtc:O} exclusiveRead={exclusive}";
        }
        catch (Exception ex) { return $"{Path.GetFileName(path)} metadata-error={ex.GetType().Name}:{ex.Message}"; }
    }

    private static async Task<CryptoEngine> CreateTestCryptoAsync(SqliteStorageProvider storage)
    {
        var metadata = (await storage.LoadVaultMetadataAsync()) ?? throw new InvalidDataException("Synthetic vault metadata is missing.");
        using var master = new MasterKey("test-only-password");
        return CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64),
            metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
    }

    private static int ReadUserVersion(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task FilesystemReplacementFailureKeepsPreviousBackupAndCommittedSave()
    {
        using var vault = await TestVault.Create(backup: true); var entry = await vault.Add();
        string backupPath = vault.Storage.BackupFilePath;
        byte[] previousBackup = File.ReadAllBytes(backupPath);
        string blockedRotationPath = backupPath + ".1";
        if (File.Exists(blockedRotationPath)) File.Delete(blockedRotationPath);
        Directory.CreateDirectory(blockedRotationPath);

        entry.Password = "database commit survives backup rotation failure";
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);

        Assert.NotNull(vault.Storage.LastBackupError);
        Assert.Equal(entry.Password, (await vault.Storage.LoadEntryAsync(entry.Id, vault.Crypto)).Password);
        Assert.Equal(previousBackup, File.ReadAllBytes(backupPath));
        Assert.Empty(Directory.GetFiles(vault.DirectoryPath, "*.tmp*"));
    }

    [Fact]
    public async Task DeletionPreservesAReadableSnapshotEvenWhenAutomaticBackupIsDisabled()
    {
        using var vault = await TestVault.Create(); var entry = await vault.Add();
        await vault.Storage.DeleteEntryAsync(entry.Id);
        Assert.Empty(await vault.Storage.LoadEntriesAsync(null, vault.Crypto));
        string path = Assert.Single(Directory.GetFiles(vault.DirectoryPath, "*.pre-delete-*.backup"));
        using var snapshot = new SqliteStorageProvider(path, false);
        using var master = new MasterKey("test-only-password"); var metadata = (await snapshot.LoadVaultMetadataAsync())!;
        using var crypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64), 1, 8192, 1);
        await snapshot.AuthenticateAsync(crypto);
        Assert.Equal("secret", Assert.Single(await snapshot.LoadEntriesAsync(null, crypto)).Password);
    }

    [Theory]
    [InlineData((int)VaultIoStage.RecoveryValidated)]
    [InlineData((int)VaultIoStage.BeforeRecoveryReplacement)]
    public async Task FailedRecoveryKeepsOriginalAndRestoresItsJournals(int failure)
    {
        using var vault = await TestVault.Create(backup: true); await vault.Add();
        await vault.Storage.CloseAsync(); string path = vault.Storage.FilePath;
        byte[] main = File.ReadAllBytes(path), wal = [1, 2, 3, 4], shm = [5, 6, 7];
        File.WriteAllBytes(path + "-wal", wal); File.WriteAllBytes(path + "-shm", shm);
        using var recovery = new SqliteStorageProvider(path, false);
        recovery.SimulateIoFailure = stage => { if ((int)stage == failure) throw new IOException("Synthetic replacement failure"); };
        using var master = new MasterKey("test-only-password");
        await Assert.ThrowsAsync<IOException>(() => recovery.RestoreBackupAsync(master));
        Assert.Equal(main, File.ReadAllBytes(path)); Assert.Equal(wal, File.ReadAllBytes(path + "-wal")); Assert.Equal(shm, File.ReadAllBytes(path + "-shm"));
        Assert.Empty(Directory.GetFiles(vault.DirectoryPath, "*.restore-*.tmp"));
    }
}
