using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;

namespace SQLitePass.TestHost;

internal static class VaultBenchmark
{
    private const int OrdinaryEntryCount = 96;
    private const int OrdinaryAttachmentBytes = 128 * 1024;
    private const int LargeEntryCount = 10_000;
    private sealed record Measurement(double Milliseconds, long AllocatedManagedBytes, long RetainedManagedBytes,
        int Entries, int MatchedCount, int AttachmentBuffers, int HistorySnapshots);
    private sealed record Dataset(SqliteStorageProvider Storage, Guid FirstEntryId, int EntryCount,
        int AttachmentBytesPerEntry, int HistorySnapshotsPerEntry);
    private sealed record OpenSession(SqliteStorageProvider Storage, CryptoEngine Crypto, double Milliseconds) : IDisposable
    {
        public void Dispose()
        {
            Storage.Dispose();
            Crypto.Dispose();
        }
    }

    public static async Task<int> RunAsync(bool manyEntries = false)
    {
        // The benchmark never accepts a vault path or credentials.
        string folder = Path.Combine(Path.GetTempPath(), "SQLitePass-benchmark-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        AppContext.SetData("SQLitePass.LogDirectory", Path.Combine(folder, "logs"));
        try
        {
            string path = Path.Combine(folder, "synthetic.kpd");
            string copyPath = Path.Combine(folder, "synthetic-copy.kpd");
            using var master = new MasterKey("synthetic-benchmark-only");
            byte[] salt = Enumerable.Range(1, 16).Select(value => (byte)value).ToArray();
            int entryCount = manyEntries ? LargeEntryCount : OrdinaryEntryCount;
            int attachmentBytes = manyEntries ? 0 : OrdinaryAttachmentBytes;
            int historySnapshots = attachmentBytes > 0 ? 1 : 0;
            Guid firstEntryId;
            using (var creationCrypto = CryptoEngine.FromMasterKey(master, salt, 1, 8192, 1))
            {
                Dataset created = await CreateDataset(path, creationCrypto, salt, entryCount, attachmentBytes, historySnapshots);
                firstEntryId = created.FirstEntryId;
                created.Storage.Dispose();
            }

            using var opened = await OpenAuthenticatedAsync(path, master);
            SqliteStorageProvider storage = opened.Storage;
            CryptoEngine crypto = opened.Crypto;
            // Warm up serializers and crypto paths before recording the read measurements.
            await Measure(storage, crypto, includeDetails: true);
            await Measure(storage, crypto, includeDetails: false);
            await MeasurePagedSearch(storage, crypto);
            Measurement full = await Measure(storage, crypto, includeDetails: true);
            Measurement overview = await Measure(storage, crypto, includeDetails: false);
            Measurement search = await MeasurePagedSearch(storage, crypto);
            var cancellation = await MeasureCancellationAsync(storage, crypto);

            PwEntry edited = await storage.LoadEntryAsync(firstEntryId, crypto);
            edited.Notes = "Synthetic benchmark edit";
            var saveTimer = Stopwatch.StartNew();
            await storage.SaveEntryAsync(edited, crypto);
            saveTimer.Stop();
            edited.ClearSecrets();

            var copyTimer = Stopwatch.StartNew();
            await SqliteStorageProvider.RecoverBackupCopyAsync(path, copyPath, master);
            copyTimer.Stop();
            long copyBytes = new FileInfo(copyPath).Length;
            using var reopenedCopy = await OpenAuthenticatedAsync(copyPath, master);
            var copiedSnapshot = await reopenedCopy.Storage.LoadSnapshotAsync(reopenedCopy.Crypto, includeDetails: false);
            int reopenedEntryCount = copiedSnapshot.Entries.Count;
            foreach (PwEntry entry in copiedSnapshot.Entries) entry.ClearSecrets();

            var output = new
            {
                SyntheticOnly = true,
                Environment = new
                {
                    OperatingSystem = RuntimeInformation.OSDescription,
                    Runtime = RuntimeInformation.FrameworkDescription,
                    Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                    ProcessorCount = Environment.ProcessorCount,
                    AvailableMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes
                },
                Fixture = new
                {
                    Name = manyEntries ? "large-entry-count" : "ordinary-attachment-history",
                    EntryCount = entryCount,
                    GroupDepth = 1,
                    AttachmentBytesPerEntry = attachmentBytes,
                    HistorySnapshotsPerEntry = historySnapshots,
                    DatabaseBytesIncludingSidecars = GetDatabaseBytes(path)
                },
                OpenMilliseconds = opened.Milliseconds,
                Full = full,
                Overview = overview,
                PagedSearch = search,
                Cancellation = cancellation,
                SaveOneEntryMilliseconds = Math.Round(saveTimer.Elapsed.TotalMilliseconds, 2),
                AuthenticatedRecoveryCopyMilliseconds = Math.Round(copyTimer.Elapsed.TotalMilliseconds, 2),
                RecoveryCopyBytes = copyBytes,
                ReopenCopyMilliseconds = reopenedCopy.Milliseconds,
                ReopenedEntryCount = reopenedEntryCount,
                PageEntryLimit = 200,
                PageEstimatedByteBudget = 8 * 1024 * 1024,
                RetainedMemoryReductionPercent = full.RetainedManagedBytes > 0
                    ? Math.Round(100.0 * (full.RetainedManagedBytes - overview.RetainedManagedBytes) / full.RetainedManagedBytes, 2)
                    : (double?)null,
                RetainedMemoryMethod = "Managed heap difference while holding the result and after clearing/releasing it, with full collection at each point. Approximate, not total process memory.",
                Limits = "One local synthetic run on this host. Timing and heap values are not portable thresholds. Each page authenticates ciphertext while scanning records. The estimated byte budget permits one oversized record so navigation never skips it."
            };
            if (full.Entries != entryCount || reopenedEntryCount != entryCount || !cancellation.Cancelled || !cancellation.VaultRemainedReadable)
                throw new InvalidDataException("A synthetic storage benchmark verification did not match its fixture.");
            Console.WriteLine(JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        finally
        {
            string resolved = Path.GetFullPath(folder), temporary = Path.GetFullPath(Path.GetTempPath());
            if (!resolved.StartsWith(temporary, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-benchmark-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid benchmark cleanup path.");
            Directory.Delete(resolved, recursive: true);
        }
    }

    private static async Task<Dataset> CreateDataset(string path, CryptoEngine crypto, byte[] salt, int entryCount,
        int attachmentBytes, int historySnapshots)
    {
        var root = new PwGroup
        {
            Id = Guid.Parse("10000000-0000-0000-0000-000000000001"),
            Name = "Synthetic benchmark",
            IsRoot = true
        };
        var metadata = new VaultMetadata
        {
            VaultId = Guid.Parse("20000000-0000-0000-0000-000000000001"),
            SaltBase64 = Convert.ToBase64String(salt),
            VerificationCanary = crypto.GenerateCanaryToken(),
            KdfIterations = 1,
            KdfMemoryKb = 8192,
            KdfParallelism = 1,
            RootGroupId = root.Id
        };
        var storage = await SqliteStorageProvider.CreateVaultAsync(path, metadata, crypto, [root], [], enableBackup: false);
        var entries = new List<PwEntry>(entryCount);
        try
        {
            for (int index = 0; index < entryCount; index++)
            {
                var entry = new PwEntry
                {
                    Id = Guid.Parse($"30000000-0000-0000-0000-{index + 1:D12}"),
                    GroupId = root.Id,
                    Title = $"Synthetic {index:D5}",
                    UserName = "synthetic",
                    Password = "synthetic-benchmark-password",
                    Notes = "Synthetic benchmark data",
                    CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(index)
                };
                entry.CustomFields.Add(new PwCustomField { Key = "fixture", Value = $"synthetic-{index:D5}" });
                if (attachmentBytes > 0)
                {
                    byte[] data = new byte[attachmentBytes];
                    for (int offset = 0; offset < data.Length; offset++) data[offset] = (byte)((index + offset * 17) & 0xFF);
                    entry.Attachments.Add(new PwAttachment { FileName = "fixture.bin", Data = data, FileSize = attachmentBytes });
                    for (int historyIndex = 0; historyIndex < historySnapshots; historyIndex++)
                        entry.History.Add(entry.CreateHistorySnapshot());
                }
                entries.Add(entry);
            }
            await storage.SaveEntriesBatchAsync(entries, crypto);
            return new Dataset(storage, entries[0].Id, entryCount, attachmentBytes, historySnapshots);
        }
        catch { storage.Dispose(); throw; }
        finally { foreach (PwEntry entry in entries) entry.ClearSecrets(); entries.Clear(); }
    }

    private static async Task<OpenSession> OpenAuthenticatedAsync(string path, MasterKey master)
    {
        var timer = Stopwatch.StartNew();
        var storage = new SqliteStorageProvider(path, enableBackup: false);
        CryptoEngine? crypto = null;
        try
        {
            VaultMetadata metadata = await storage.LoadVaultMetadataAsync()
                ?? throw new InvalidDataException("Synthetic benchmark metadata is missing.");
            crypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64),
                metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
            await storage.AuthenticateAsync(crypto);
            timer.Stop();
            return new OpenSession(storage, crypto, Math.Round(timer.Elapsed.TotalMilliseconds, 2));
        }
        catch
        {
            crypto?.Dispose();
            storage.Dispose();
            throw;
        }
    }

    private static long GetDatabaseBytes(string path) => new[] { "", "-wal", "-shm" }
        .Select(suffix => new FileInfo(path + suffix)).Where(file => file.Exists).Sum(file => file.Length);

    private static async Task<Measurement> Measure(SqliteStorageProvider storage, CryptoEngine crypto, bool includeDetails)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocated = GC.GetTotalAllocatedBytes(precise: true);
        var timer = Stopwatch.StartNew();
        var snapshot = await storage.LoadSnapshotAsync(crypto, includeDetails);
        timer.Stop();
        long allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        long heldBytes = GC.GetTotalMemory(forceFullCollection: true);
        var result = new Measurement(Math.Round(timer.Elapsed.TotalMilliseconds, 2), allocatedBytes, 0,
            snapshot.Entries.Count, snapshot.Entries.Count, snapshot.Entries.Sum(entry => entry.Attachments.Count),
            snapshot.Entries.Sum(entry => entry.History.Count));
        GC.KeepAlive(snapshot);
        foreach (PwEntry entry in snapshot.Entries) entry.ClearSecrets();
        snapshot.Entries.Clear(); snapshot.Groups.Clear(); snapshot = null;
        return result with { RetainedManagedBytes = Math.Max(0, heldBytes - GC.GetTotalMemory(forceFullCollection: true)) };
    }

    private static async Task<Measurement> MeasurePagedSearch(SqliteStorageProvider storage, CryptoEngine crypto)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long allocated = GC.GetTotalAllocatedBytes(precise: true);
        var timer = Stopwatch.StartNew();
        var page = await storage.LoadEntryPageAsync(crypto, new EntryPageQuery(SearchText: "Synthetic", PageSize: 200));
        timer.Stop();
        long allocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        long heldBytes = GC.GetTotalMemory(forceFullCollection: true);
        var result = new Measurement(Math.Round(timer.Elapsed.TotalMilliseconds, 2), allocatedBytes, 0,
            page.Entries.Count, page.MatchedCount, page.Entries.Sum(entry => entry.Attachments.Count),
            page.Entries.Sum(entry => entry.History.Count));
        GC.KeepAlive(page);
        foreach (PwEntry entry in page.Entries) entry.ClearSecrets();
        page.Entries.Clear(); page.Groups.Clear(); page = null;
        return result with { RetainedManagedBytes = Math.Max(0, heldBytes - GC.GetTotalMemory(forceFullCollection: true)) };
    }

    private static async Task<CancellationMeasurement> MeasureCancellationAsync(SqliteStorageProvider storage, CryptoEngine crypto)
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new CancelOnFirstReadProgress(cancellation);
        var timer = Stopwatch.StartNew();
        bool cancelled = false;
        try
        {
            var page = await storage.LoadEntryPageAsync(crypto,
                new EntryPageQuery(SearchText: "Synthetic", PageSize: 200), cancellationToken: cancellation.Token, progress: progress);
            foreach (PwEntry entry in page.Entries) entry.ClearSecrets();
        }
        catch (OperationCanceledException) { cancelled = true; }
        timer.Stop();
        bool readable = await storage.LoadVaultMetadataAsync() != null && !storage.IsReadOnly;
        return new CancellationMeasurement(cancelled, progress.CancelledAfterFirstRead, Math.Round(timer.Elapsed.TotalMilliseconds, 2), readable);
    }

    private sealed record CancellationMeasurement(bool Cancelled, bool CancelledAfterFirstRead, double Milliseconds,
        bool VaultRemainedReadable);

    private sealed class CancelOnFirstReadProgress(CancellationTokenSource cancellation) : IProgress<VaultReadProgress>
    {
        public bool CancelledAfterFirstRead { get; private set; }
        public void Report(VaultReadProgress value)
        {
            if (value.Phase == VaultReadPhase.LoadingEntries && value.Completed > 0 && value.Completed < value.Total)
            {
                CancelledAfterFirstRead = true;
                cancellation.Cancel();
            }
        }
    }
}
