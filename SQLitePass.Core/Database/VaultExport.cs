using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    public async Task ExportKdbxAsync(string path, CryptoEngine crypto, string password, string? keyFilePath = null,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null,
        KdbxExportOptions? options = null)
    {
        CheckCrypto(crypto);
        string destination = Path.GetFullPath(path);
        if (destination.Equals(FilePath, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(FilePath + ".", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-wal", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-shm", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Il vault e i file di recupero non possono essere sostituiti dall’esportazione.", nameof(path));

        var snapshot = await LoadSnapshotForExportAsync(crypto, KdbxExportService.MaximumSnapshotPayloadBytes,
            cancellationToken, progress).ConfigureAwait(false);
        try
        {
            await KdbxExportService.ExportAsync(destination, snapshot, password, keyFilePath, cancellationToken, options).ConfigureAwait(false);
        }
        finally
        {
            foreach (var entry in snapshot.Entries) entry.ClearSecrets();
            snapshot.Entries.Clear();
            snapshot.Groups.Clear();
            foreach (var icon in snapshot.Metadata.CustomIcons) icon.Clear();
            snapshot.Metadata.CustomIcons.Clear();
        }
    }

    public async Task ExportKeePassXmlAsync(string path, CryptoEngine crypto, CancellationToken cancellationToken = default,
        IProgress<VaultReadProgress>? progress = null)
    {
        CheckCrypto(crypto);
        string destination = Path.GetFullPath(path);
        if (destination.Equals(FilePath, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(FilePath + ".", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-wal", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-shm", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Il vault e i file di recupero non possono essere sostituiti dall’esportazione.", nameof(path));

        var snapshot = await LoadSnapshotForExportAsync(crypto, KdbxExportService.MaximumSnapshotPayloadBytes,
            cancellationToken, progress).ConfigureAwait(false);
        try
        {
            int totalEntries = snapshot.Entries.Count;
            IProgress<int>? exportProgress = progress is null ? null : new Progress<int>(count =>
                progress.Report(new VaultReadProgress(VaultReadPhase.LoadingEntries, count, totalEntries)));
            await KeePassXmlExportService.ExportAsync(destination, snapshot, cancellationToken, exportProgress).ConfigureAwait(false);
        }
        finally
        {
            foreach (var entry in snapshot.Entries) entry.ClearSecrets();
            snapshot.Entries.Clear();
            snapshot.Groups.Clear();
            foreach (var icon in snapshot.Metadata.CustomIcons) icon.Clear();
            snapshot.Metadata.CustomIcons.Clear();
        }
    }

    public async Task ExportKeePassXml1Async(string path, CryptoEngine crypto, CancellationToken cancellationToken = default,
        IProgress<VaultReadProgress>? progress = null)
    {
        CheckCrypto(crypto);
        string destination = Path.GetFullPath(path);
        if (destination.Equals(FilePath, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(FilePath + ".", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-wal", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-shm", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Il vault e i file di recupero non possono essere sostituiti dall’esportazione.", nameof(path));

        var snapshot = await LoadSnapshotForExportAsync(crypto, KdbxExportService.MaximumSnapshotPayloadBytes,
            cancellationToken, progress).ConfigureAwait(false);
        try
        {
            int totalEntries = snapshot.Entries.Count;
            IProgress<int>? exportProgress = progress is null ? null : new Progress<int>(count =>
                progress.Report(new VaultReadProgress(VaultReadPhase.LoadingEntries, count, totalEntries)));
            await KeePassXml1ExportService.ExportAsync(destination, snapshot, cancellationToken, exportProgress).ConfigureAwait(false);
        }
        finally
        {
            foreach (var entry in snapshot.Entries) entry.ClearSecrets();
            snapshot.Entries.Clear();
            snapshot.Groups.Clear();
            foreach (var icon in snapshot.Metadata.CustomIcons) icon.Clear();
            snapshot.Metadata.CustomIcons.Clear();
        }
    }

    public async Task ExportCsvAsync(string path, CryptoEngine crypto, CancellationToken cancellationToken = default,
        IProgress<int>? progress = null, KeePassCsvExportOptions? options = null)
    {
        CheckCrypto(crypto);
        string destination = Path.GetFullPath(path);
        if (destination.Equals(FilePath, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(FilePath + ".", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-wal", StringComparison.OrdinalIgnoreCase) ||
            destination.Equals(FilePath + "-shm", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The vault and its recovery files cannot be an export destination.", nameof(path));
        await ReadAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var byId = groups.ToDictionary(group => group.Id);
            var paths = new Dictionary<Guid, string>();
            string GroupPath(PwGroup group)
            {
                if (paths.TryGetValue(group.Id, out var known)) return known;
                return paths[group.Id] = group.ParentId.HasValue ? GroupPath(byId[group.ParentId.Value]) + "/" + group.Name : group.Name;
            }
            foreach (var group in groups) GroupPath(group);
            IEnumerable<PwEntry> Entries()
            {
                foreach (var entry in EnumerateEntries(connection, transaction, key, metadata, includeDetails: false,
                    cancellationToken: cancellationToken))
                {
                    try
                    {
                        if (!byId.ContainsKey(entry.GroupId)) throw new InvalidDataException("Entry without a group.");
                        if (entry.GroupId != metadata.RecycleBinGroupId) yield return entry;
                    }
                    finally { entry.ClearSecrets(); }
                }
            }
            ImportExportService.WriteCsvFile(destination, Entries(), paths, options, cancellationToken, progress);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }
}
