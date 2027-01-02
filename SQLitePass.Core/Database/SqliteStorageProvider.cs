using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider : IDisposable
{
    private const int CurrentFormat = 2;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CryptoEngine? _crypto;
    private VaultMetadata? _metadata;
    private Guid _epoch;
    private volatile bool _locked = true;
    private bool _bootstrapAllowed;
    private FileStream? _lease;
    private VaultFileSessionLease? _sessionLease;
    private int _fileReplacementReported;
    internal Action<VaultIoStage>? SimulateIoFailure { get; set; }
    private bool _enableBackup;
    private string? _secondaryBackupDirectory;
    public string FilePath { get; }
    public string BackupFilePath => FilePath + ".backup";
    public bool IsReadOnly { get; private set; }
    public string? LastBackupError { get; private set; }
    public DateTime? LastBackupAt { get; private set; }
    public bool BackupEnabled => _enableBackup;
    public event EventHandler? BackupStatusChanged;
    public event EventHandler? SessionFileReplaced;
    public void ConfigureBackup(bool enabled, string? secondaryDirectory) => ConfigureBackupAsync(enabled, secondaryDirectory).GetAwaiter().GetResult();
    public async Task ConfigureBackupAsync(bool enabled, string? secondaryDirectory)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { _enableBackup = enabled; _secondaryBackupDirectory = secondaryDirectory; }
        finally { _gate.Release(); }
    }

    public SqliteStorageProvider(string filePath, bool enableBackup = true, string? secondaryBackupDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Percorso del vault mancante.", nameof(filePath));
        FilePath = Path.GetFullPath(filePath); _enableBackup = enableBackup; _secondaryBackupDirectory = secondaryBackupDirectory;
    }

    public void BindSessionLease(VaultFileSessionLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        string path = Path.GetFullPath(lease.Identity);
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(path, FilePath, comparison)) throw new ArgumentException("The session lease belongs to a different vault path.", nameof(lease));
        if (!lease.IsCurrentFileIdentity) throw new VaultFileReplacedException();
        if (_sessionLease != null && !ReferenceEquals(_sessionLease, lease))
            throw new InvalidOperationException("A different session lease is already bound to this storage provider.");
        _sessionLease = lease;
        Interlocked.Exchange(ref _fileReplacementReported, 0);
    }

    private void VerifySessionFileIdentity()
    {
        if (_sessionLease is not { IsCurrentFileIdentity: false }) return;
        IsReadOnly = true;
        _locked = true;
        _crypto?.Dispose();
        if (Interlocked.Exchange(ref _fileReplacementReported, 1) == 0)
            SessionFileReplaced?.Invoke(this, EventArgs.Empty);
        throw new VaultFileReplacedException();
    }

    private SqliteConnection Open(bool readOnly = false, string? path = null)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path ?? FilePath, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite, Pooling = false, DefaultTimeout = 5 }.ToString());
        try
        {
            c.Open(); Execute(c, null, "PRAGMA trusted_schema=OFF;");
            if (!readOnly) Execute(c, null, "PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;");
            return c;
        }
        catch { c.Dispose(); throw; }
    }

    private static void Execute(SqliteConnection c, SqliteTransaction? tx, string sql, params (string, object?)[] args)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
    private static bool HasTable(SqliteConnection c, string table)
    {
        using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$table";
        cmd.Parameters.AddWithValue("$table", table); return (long)cmd.ExecuteScalar()! == 1;
    }
    private static void CreateSchema(SqliteConnection c, SqliteTransaction? tx) => Execute(c, tx, """
        CREATE TABLE IF NOT EXISTS sp_metadata(singleton INTEGER PRIMARY KEY CHECK(singleton=1), metadata TEXT NOT NULL, authentication TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS sp_groups(id TEXT PRIMARY KEY, parent_id TEXT NULL REFERENCES sp_groups(id) DEFERRABLE INITIALLY DEFERRED,
            revision INTEGER NOT NULL CHECK(revision>0), payload BLOB NOT NULL);
        CREATE TABLE IF NOT EXISTS sp_entries(id TEXT PRIMARY KEY, group_id TEXT NOT NULL REFERENCES sp_groups(id),
            revision INTEGER NOT NULL CHECK(revision>0), payload BLOB NOT NULL);
        CREATE INDEX IF NOT EXISTS sp_groups_parent ON sp_groups(parent_id);
        CREATE INDEX IF NOT EXISTS sp_entries_group ON sp_entries(group_id);
        PRAGMA user_version=2;
        """);

    public Task InitializeDatabaseAndSchemaAsync() => Task.Run(() =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        using (new FileStream(FilePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None)) { }
        using var c = Open(); Execute(c, null, "PRAGMA journal_mode=WAL;"); CreateSchema(c, null);
        _bootstrapAllowed = true;
    });
    public Task<bool> VaultExistsAsync() => Task.FromResult(File.Exists(FilePath));
    public Task<bool> CheckDatabaseIntegrityAsync() => Task.Run(() =>
    {
        try { using var c = Open(true); return CheckIntegrity(c); }
        // A corrupt or non-SQLite database is an integrity failure. I/O failures and
        // other SQLite errors (for example SQLITE_CANTOPEN) must remain storage errors.
        catch (SqliteException ex) when (ex.SqliteErrorCode is 11 or 26) { return false; }
    });
    private static bool CheckIntegrity(SqliteConnection c)
    {
        using var cmd = c.CreateCommand(); cmd.CommandText = "PRAGMA quick_check";
        using (var r = cmd.ExecuteReader()) if (!r.Read() || r.GetString(0) != "ok" || r.Read()) return false;
        cmd.CommandText = "PRAGMA foreign_key_check"; using var foreign = cmd.ExecuteReader(); return !foreign.Read();
    }
    private static VaultMetadata? ReadMetadata(SqliteConnection c, SqliteTransaction? tx = null)
    {
        using (var version = c.CreateCommand())
        {
            version.Transaction = tx; version.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(version.ExecuteScalar()) > CurrentFormat) throw new InvalidDataException("Versione del vault più recente dell'applicazione.");
        }
        if (!HasTable(c, "sp_metadata")) return LegacyVaultReader.Metadata(c, tx);
        using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "SELECT metadata FROM sp_metadata WHERE singleton=1";
        if (cmd.ExecuteScalar() is not string json) return null;
        var m = JsonSerializer.Deserialize<VaultMetadata>(json) ?? throw new InvalidDataException("Header vuoto.");
        m.KeePassCustomData ??= new(StringComparer.Ordinal);
        if (m.FormatVersion != CurrentFormat) throw new InvalidDataException("Versione del vault non supportata. Aggiornare SQLitePass.");
        try { VaultMetadata.ValidateHistoryRetention(m.EffectiveHistoryMaxItems, m.EffectiveHistoryMaxSize); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I limiti della cronologia del vault non sono validi.", error); }
        try { VaultMetadata.ValidateKeePassMemoryProtection(m.KeePassMemoryProtection); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I flag MemoryProtection KeePass non sono validi.", error); }
        try { VaultMetadata.ValidateKeePassDatabaseProvenance(m.KeePassGenerator, m.KeePassMasterKeyChanged, m.KeePassMasterKeyChangeRec,
            m.KeePassMasterKeyChangeForce); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I metadata di provenienza KeePass non sono validi.", error); }
        KeePassCustomData.Validate(m.KeePassCustomData, "I metadata CustomData KeePass");
        KeePassCustomData.ValidateModificationTimes(m.KeePassCustomData, m.KeePassCustomDataModificationTimes,
            "I timestamp CustomData KeePass");
        try { VaultMetadata.ValidateKeePassPublicCustomData(m.KeePassPublicCustomData); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I metadata PublicCustomData KeePass non sono validi.", error); }
        try { VaultMetadata.ValidateKeePassHeaderComment(m.KeePassHeaderComment); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("Il commento header KeePass non è valido.", error); }
        try { VaultMetadata.ValidateKeePassDeletedObjects(m.KeePassDeletedObjects); }
        catch (ArgumentException error) { throw new InvalidDataException("I tombstone DeletedObjects KeePass non sono validi.", error); }
        CryptoEngine.ValidateKdf(Convert.FromBase64String(m.SaltBase64), m.KdfIterations, m.KdfMemoryKb, m.KdfParallelism);
        return m;
    }
    public Task<VaultMetadata?> LoadVaultMetadataAsync() => Task.Run(() => { using var c = Open(true); return ReadMetadata(c); });

    /// <summary>Loads all values shown by the vault-defaults editor in one authenticated snapshot.</summary>
    public Task<VaultDefaultsSnapshot> LoadVaultDefaultsSnapshotAsync(CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            string defaultUserName = metadata.DefaultUserNameProtected is null
                ? string.Empty : key.DecryptString(metadata.DefaultUserNameProtected, DefaultUserNameContext(metadata));
            string description = metadata.DescriptionProtected is null
                ? string.Empty : key.DecryptString(metadata.DescriptionProtected, DescriptionContext(metadata));
            Guid rootId = metadata.RootGroupId ?? throw new InvalidDataException("Gruppo radice mancante.");
            PwGroup storedRoot = ReadGroup(connection, transaction, key, metadata, rootId)
                ?? throw new InvalidDataException("Gruppo radice mancante.");
            try
            {
                if (storedRoot.ParentId.HasValue) throw new InvalidDataException("Il gruppo radice ha un genitore non valido.");
                var rootProjection = new PwGroup
                {
                    Id = storedRoot.Id,
                    Revision = storedRoot.Revision,
                    IsRoot = true,
                    DefaultAutoTypeSequence = storedRoot.DefaultAutoTypeSequence,
                    EnableAutoType = storedRoot.EnableAutoType,
                    EnableSearching = storedRoot.EnableSearching
                };
                return new VaultDefaultsSnapshot(SnapshotStamp(connection, transaction), defaultUserName, description, metadata.VaultName,
                    metadata.EffectiveHistoryMaxItems, metadata.EffectiveHistoryMaxSize, metadata.UseKeePassHistorySize,
                    metadata.KeePassMasterKeyChangeRec ?? -1, metadata.KeePassMasterKeyChangeForce ?? -1,
                    metadata.KeePassMasterKeyChangeForceOnce, metadata.KeePassMaintenanceHistoryDays ?? 365,
                    metadata.KeePassDatabaseColor ?? string.Empty,
                    metadata.KeePassMemoryProtection ?? PwStandardFieldProtection.Password, rootProjection);
            }
            finally { ClearTransientGroupValues(storedRoot); }
        }, cancellationToken);
    }

    private static string DefaultUserNameContext(VaultMetadata metadata) => $"SQLitePass/default-username/{metadata.VaultId:D}";
    private static string DescriptionContext(VaultMetadata metadata) => $"SQLitePass/vault-description/{metadata.VaultId:D}";
    private static string CustomIconsContext(VaultMetadata metadata) => $"SQLitePass/custom-icons/{metadata.VaultId:D}";

    private static string? EncryptCustomIcons(IReadOnlyList<PwCustomIcon> icons, CryptoEngine crypto, VaultMetadata metadata)
    {
        PwCustomIcon.ValidateCollection(icons);
        if (icons.Count == 0) return null;
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(icons, EntrySerialization.Options);
        try
        {
            byte[] encrypted = crypto.EncryptBytes(plain, CustomIconsContext(metadata));
            try { return Convert.ToBase64String(encrypted); }
            finally { CryptographicOperations.ZeroMemory(encrypted); }
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    private static List<PwCustomIcon> DecryptCustomIcons(VaultMetadata metadata, CryptoEngine crypto)
    {
        if (string.IsNullOrEmpty(metadata.CustomIconsProtected)) return [];
        byte[] encrypted = Convert.FromBase64String(metadata.CustomIconsProtected);
        byte[] plain = crypto.DecryptBytes(encrypted, CustomIconsContext(metadata));
        try
        {
            var icons = JsonSerializer.Deserialize<List<PwCustomIcon>>(plain, EntrySerialization.Options)
                ?? throw new InvalidDataException("Il catalogo delle icone personalizzate è vuoto o non valido.");
            PwCustomIcon.ValidateCollection(icons);
            return icons;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encrypted);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public Task<IReadOnlyList<PwCustomIcon>> LoadCustomIconsAsync(CancellationToken cancellationToken = default) =>
        ReadAsync((_, _, crypto, metadata) =>
        {
            var icons = DecryptCustomIcons(metadata, crypto);
            try { return (IReadOnlyList<PwCustomIcon>)icons.Select(icon => icon.DeepClone()).ToArray(); }
            finally
            {
                foreach (var icon in icons) icon.Clear();
                icons.Clear();
            }
        }, cancellationToken);

    public async Task SaveCustomIconsAsync(IEnumerable<PwCustomIcon> icons, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(icons);
        var copy = icons.Select(icon => icon.DeepClone()).ToList();
        try
        {
            PwCustomIcon.ValidateCollection(copy);
            await WriteAsync((_, _, crypto, metadata) =>
            {
                metadata.CustomIconsProtected = EncryptCustomIcons(copy, crypto, metadata);
                foreach (var icon in metadata.CustomIcons) icon.Clear();
                metadata.CustomIcons.Clear();
                metadata.CustomIcons.AddRange(copy.Select(icon => icon.DeepClone()));
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            foreach (var icon in copy) icon.Clear();
            copy.Clear();
        }
    }

    /// <summary>Inspects custom-icon references without exposing entry secrets or changing the vault.</summary>
    public Task<CustomIconMaintenanceReport> InspectCustomIconMaintenanceAsync(CancellationToken cancellationToken = default)
    {
        return ReadAsync((c, tx, key, metadata) =>
        {
            var icons = DecryptCustomIcons(metadata, key);
            try { return BuildCustomIconMaintenanceReport(c, tx, key, metadata, icons, cancellationToken); }
            finally
            {
                foreach (var icon in icons) icon.Clear();
                icons.Clear();
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Removes only explicitly selected custom icons that are not referenced by a group or entry.
    /// An optional UTC cutoff acts as an additional age guard.
    /// </summary>
    public Task<CustomIconMaintenanceResult> RemoveUnusedCustomIconsAsync(IEnumerable<Guid> iconUuids,
        DateTime? olderThanUtc = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(iconUuids);
        var requested = NormalizeCustomIconIds(iconUuids);
        ValidateCustomIconAgeCutoff(olderThanUtc);
        return RemoveCustomIconsAsync(requested, olderThanUtc, cancellationToken);
    }

    /// <summary>
    /// Removes unreferenced icons whose recorded modification time is at or before the UTC cutoff.
    /// Icons without a timestamp are retained because their age cannot be established safely.
    /// </summary>
    public Task<CustomIconMaintenanceResult> PruneUnusedCustomIconsAsync(DateTime olderThanUtc,
        CancellationToken cancellationToken = default)
    {
        ValidateCustomIconAgeCutoff(olderThanUtc);
        return RemoveCustomIconsAsync(requested: null, olderThanUtc: olderThanUtc, cancellationToken: cancellationToken);
    }

    private async Task<CustomIconMaintenanceResult> RemoveCustomIconsAsync(IReadOnlySet<Guid>? requested,
        DateTime? olderThanUtc, CancellationToken cancellationToken)
    {
        CustomIconMaintenanceResult result = new([], [], [], []);
        await WriteAsync((c, tx, key, metadata) =>
        {
            var icons = DecryptCustomIcons(metadata, key);
            try
            {
                var report = BuildCustomIconMaintenanceReport(c, tx, key, metadata, icons, cancellationToken);
                var candidates = report.Items.Where(item => requested == null || requested.Contains(item.Uuid)).ToArray();
                var candidateIds = candidates.Select(item => item.Uuid).ToHashSet();
                var skippedReferenced = candidates.Where(item => item.IsReferenced).Select(item => item.Uuid).ToList();
                var skippedAgeGuard = candidates
                    .Where(item => !item.IsReferenced && olderThanUtc.HasValue &&
                        (!item.LastModificationTime.HasValue || item.LastModificationTime.Value.Kind != DateTimeKind.Utc ||
                         item.LastModificationTime.Value > olderThanUtc.Value))
                    .Select(item => item.Uuid).ToList();
                var removed = candidates
                    .Where(item => !item.IsReferenced && !skippedAgeGuard.Contains(item.Uuid))
                    .Select(item => item.Uuid).ToHashSet();
                var notFound = requested == null
                    ? []
                    : requested.Where(id => !candidateIds.Contains(id)).ToList();
                var retained = icons.Where(icon => !removed.Contains(icon.Uuid)).ToArray();
                metadata.CustomIconsProtected = EncryptCustomIcons(retained, key, metadata);
                result = new(removed.ToArray(), skippedReferenced, skippedAgeGuard, notFound);
            }
            finally
            {
                foreach (var icon in icons) icon.Clear();
                icons.Clear();
            }
        }, cancellationToken, preservedBackupPurpose: "pre-custom-icon-maintenance").ConfigureAwait(false);
        return result;
    }

    private static CustomIconMaintenanceReport BuildCustomIconMaintenanceReport(SqliteConnection connection,
        SqliteTransaction transaction, CryptoEngine crypto, VaultMetadata metadata, IReadOnlyList<PwCustomIcon> icons,
        CancellationToken cancellationToken)
    {
        var references = icons.ToDictionary(icon => icon.Uuid, _ => 0);
        var groups = ReadGroups(connection, transaction, crypto, metadata);
        var entries = ReadEntries(connection, transaction, crypto, metadata, includeDetails: false,
            cancellationToken: cancellationToken, projection: EntrySerialization.CustomIconReferenceOptions);
        try
        {
            foreach (var group in groups)
                if (group.CustomIconUuid != Guid.Empty && references.ContainsKey(group.CustomIconUuid)) references[group.CustomIconUuid]++;
            foreach (var entry in entries)
            {
                if (entry.CustomIconUuid != Guid.Empty && references.ContainsKey(entry.CustomIconUuid)) references[entry.CustomIconUuid]++;
                foreach (var history in entry.History)
                    if (history.ProjectedCustomIconUuid != Guid.Empty && references.ContainsKey(history.ProjectedCustomIconUuid))
                        references[history.ProjectedCustomIconUuid]++;
            }
            return new(icons.Select(icon => new CustomIconMaintenanceItem(icon.Uuid, icon.Name,
                icon.LastModificationTime, references[icon.Uuid])).ToArray());
        }
        finally
        {
            foreach (var group in groups) group.ClearNotes();
            foreach (var entry in entries) entry.ClearSecrets();
        }
    }

    private static HashSet<Guid> NormalizeCustomIconIds(IEnumerable<Guid> ids)
    {
        var result = ids.ToHashSet();
        if (result.Contains(Guid.Empty)) throw new ArgumentException("L’elenco contiene un UUID di icona non valido.", nameof(ids));
        return result;
    }

    private static void ValidateCustomIconAgeCutoff(DateTime? olderThanUtc)
    {
        if (olderThanUtc.HasValue && olderThanUtc.Value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("La soglia di età deve essere espressa in UTC.", nameof(olderThanUtc));
    }

    public Task<string> LoadDefaultUserNameAsync(CancellationToken cancellationToken = default) =>
        ReadAsync((_, _, crypto, metadata) => string.IsNullOrEmpty(metadata.DefaultUserNameProtected)
            ? string.Empty
            : crypto.DecryptString(metadata.DefaultUserNameProtected, DefaultUserNameContext(metadata)), cancellationToken);

    public Task SaveDefaultUserNameAsync(string? defaultUserName, CancellationToken cancellationToken = default)
    {
        defaultUserName ??= string.Empty;
        if (defaultUserName.Length > 1024) throw new ArgumentOutOfRangeException(nameof(defaultUserName), "Il nome utente predefinito supera 1024 unità UTF-16.");
        string value = defaultUserName;
        return WriteAsync((_, _, crypto, metadata) =>
            metadata.DefaultUserNameProtected = value.Length == 0 ? null : crypto.EncryptString(value, DefaultUserNameContext(metadata)), cancellationToken);
    }

    public Task<string> LoadDescriptionAsync(CancellationToken cancellationToken = default) =>
        ReadAsync((_, _, crypto, metadata) => string.IsNullOrEmpty(metadata.DescriptionProtected)
            ? string.Empty
            : crypto.DecryptString(metadata.DescriptionProtected, DescriptionContext(metadata)), cancellationToken);

    public Task SaveDescriptionAsync(string? description, CancellationToken cancellationToken = default)
    {
        description ??= string.Empty;
        if (description.Length > VaultMetadata.MaximumDescriptionLength)
            throw new ArgumentOutOfRangeException(nameof(description), $"La descrizione del database supera {VaultMetadata.MaximumDescriptionLength} unità UTF-16.");
        string value = description;
        return WriteAsync((_, _, crypto, metadata) =>
            metadata.DescriptionProtected = value.Length == 0 ? null : crypto.EncryptString(value, DescriptionContext(metadata)), cancellationToken);
    }

    public Task SaveVaultNameAsync(string vaultName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vaultName);
        if (vaultName.Length > VaultMetadata.MaximumVaultNameLength)
            throw new ArgumentOutOfRangeException(nameof(vaultName), $"Il nome del database supera {VaultMetadata.MaximumVaultNameLength} unità UTF-16.");
        string value = vaultName;
        return WriteAsync((_, _, _, metadata) => metadata.VaultName = value, cancellationToken);
    }

    public Task SaveVaultDefaultsAsync(string? defaultUserName, PwGroup rootGroup, CryptoEngine crypto,
        CancellationToken cancellationToken = default, int? historyMaxItems = null, long? historyMaxSize = null,
        string? description = null, string? vaultName = null, int? masterKeyChangeRec = null,
        int? masterKeyChangeForce = null, bool? masterKeyChangeForceOnce = null,
        int? maintenanceHistoryDays = null, string? databaseColor = null,
        PwStandardFieldProtection? memoryProtection = null, string? expectedSnapshotStamp = null)
    {
        ArgumentNullException.ThrowIfNull(rootGroup);
        CheckCrypto(crypto);
        if (expectedSnapshotStamp is not null) ArgumentException.ThrowIfNullOrEmpty(expectedSnapshotStamp);
        if (historyMaxItems.HasValue && historyMaxItems.Value < -1)
            throw new ArgumentOutOfRangeException(nameof(historyMaxItems), "Il numero massimo di revisioni deve essere almeno -1.");
        if (historyMaxSize.HasValue && historyMaxSize.Value < -1)
            throw new ArgumentOutOfRangeException(nameof(historyMaxSize), "La dimensione massima della cronologia deve essere almeno -1.");
        if (masterKeyChangeRec.HasValue)
            Services.KeePassMasterKeyChangePolicy.ValidateDays(masterKeyChangeRec, nameof(masterKeyChangeRec));
        if (masterKeyChangeForce.HasValue)
            Services.KeePassMasterKeyChangePolicy.ValidateDays(masterKeyChangeForce, nameof(masterKeyChangeForce));
        VaultMetadata.ValidateKeePassMemoryProtection(memoryProtection);
        if (maintenanceHistoryDays.HasValue)
            VaultMetadata.ValidateKeePassDatabaseProvenance(null, null, null, maintenanceHistoryDays: maintenanceHistoryDays);
        if (databaseColor is not null)
            VaultMetadata.ValidateKeePassDatabaseProvenance(null, null, null, databaseColor: databaseColor);
        defaultUserName ??= string.Empty;
        if (defaultUserName.Length > 1024)
            throw new ArgumentOutOfRangeException(nameof(defaultUserName), "Il nome utente predefinito supera 1024 unità UTF-16.");
        if (description?.Length > VaultMetadata.MaximumDescriptionLength)
            throw new ArgumentOutOfRangeException(nameof(description), $"La descrizione del database supera {VaultMetadata.MaximumDescriptionLength} unità UTF-16.");
        if (vaultName?.Length > VaultMetadata.MaximumVaultNameLength)
            throw new ArgumentOutOfRangeException(nameof(vaultName), $"Il nome del database supera {VaultMetadata.MaximumVaultNameLength} unità UTF-16.");
        if (!rootGroup.IsRoot)
            throw new ArgumentException("Le impostazioni predefinite del vault richiedono il gruppo radice.", nameof(rootGroup));
        string value = defaultUserName;
        string? descriptionValue = description;
        string? vaultNameValue = vaultName;
        string? databaseColorValue = databaseColor;
        return WriteAsync((connection, transaction, key, metadata) =>
        {
            if (expectedSnapshotStamp is not null && SnapshotStamp(connection, transaction) != expectedSnapshotStamp)
                throw new VaultConflictException("Le impostazioni del vault sono cambiate altrove. Ricaricare e riprovare.");
            if (metadata.RootGroupId is not Guid rootId || rootId != rootGroup.Id)
                throw new VaultConflictException("Il gruppo radice è cambiato. Aggiornare le impostazioni del vault.");
            var storedRoot = ReadGroup(connection, transaction, key, metadata, rootId)
                ?? throw new InvalidDataException("Gruppo radice mancante.");
            try
            {
                if (storedRoot.ParentId.HasValue) throw new InvalidDataException("Il gruppo radice ha un genitore non valido.");
                if (storedRoot.Revision != rootGroup.Revision)
                    throw new VaultConflictException("Le impostazioni del vault sono state modificate altrove. Ricaricare e riprovare.");

                storedRoot.DefaultAutoTypeSequence = rootGroup.DefaultAutoTypeSequence;
                storedRoot.EnableAutoType = rootGroup.EnableAutoType;
                storedRoot.EnableSearching = rootGroup.EnableSearching;
                WriteGroup(connection, transaction, storedRoot, key, metadata);
            }
            finally { ClearTransientGroupValues(storedRoot); }
            metadata.DefaultUserNameProtected = value.Length == 0
                ? null : key.EncryptString(value, DefaultUserNameContext(metadata));
            if (descriptionValue is not null)
                metadata.DescriptionProtected = descriptionValue.Length == 0
                    ? null : key.EncryptString(descriptionValue, DescriptionContext(metadata));
            if (vaultNameValue is not null)
                metadata.VaultName = vaultNameValue;
            if (historyMaxItems.HasValue)
                metadata.HistoryMaxItems = VaultMetadata.NormalizeHistoryMaxItems(historyMaxItems.Value);
            if (historyMaxSize.HasValue)
                metadata.HistoryMaxSize = VaultMetadata.NormalizeHistoryMaxSize(historyMaxSize.Value);
            if (masterKeyChangeRec.HasValue)
                metadata.KeePassMasterKeyChangeRec = masterKeyChangeRec.Value == -1 ? null : masterKeyChangeRec.Value;
            if (masterKeyChangeForce.HasValue)
                metadata.KeePassMasterKeyChangeForce = masterKeyChangeForce.Value == -1 ? null : masterKeyChangeForce.Value;
            if (masterKeyChangeForceOnce.HasValue)
                metadata.KeePassMasterKeyChangeForceOnce = masterKeyChangeForceOnce.Value;
            bool keePassSettingsChanged = false;
            if (maintenanceHistoryDays.HasValue && metadata.KeePassMaintenanceHistoryDays != maintenanceHistoryDays.Value)
            {
                metadata.KeePassMaintenanceHistoryDays = maintenanceHistoryDays.Value;
                keePassSettingsChanged = true;
            }
            if (databaseColorValue is not null &&
                !StringComparer.Ordinal.Equals(metadata.KeePassDatabaseColor, databaseColorValue.Length == 0 ? null : databaseColorValue))
            {
                metadata.KeePassDatabaseColor = databaseColorValue.Length == 0 ? null : databaseColorValue;
                keePassSettingsChanged = true;
            }
            if (memoryProtection.HasValue && metadata.KeePassMemoryProtection != memoryProtection.Value)
            {
                metadata.KeePassMemoryProtection = memoryProtection.Value;
                keePassSettingsChanged = true;
            }
            if (keePassSettingsChanged)
                metadata.KeePassSettingsChanged = DateTime.UtcNow;
            if (metadata.KeePassMasterKeyChanged == null &&
                (metadata.KeePassMasterKeyChangeRec.HasValue || metadata.KeePassMasterKeyChangeForce.HasValue ||
                 metadata.KeePassMasterKeyChangeForceOnce))
                metadata.KeePassMasterKeyChanged = DateTime.UtcNow;
        }, cancellationToken);
    }

    public Task SaveHistoryRetentionAsync(int historyMaxItems, long historyMaxSize, CryptoEngine crypto,
        CancellationToken cancellationToken = default) =>
        SaveHistoryRetentionAsync(historyMaxItems, historyMaxSize, crypto, cancellationToken, initializeFromKeePass: false);

    internal Task SaveHistoryRetentionAsync(int historyMaxItems, long historyMaxSize, CryptoEngine crypto,
        CancellationToken cancellationToken, bool initializeFromKeePass)
    {
        CheckCrypto(crypto);
        VaultMetadata.ValidateHistoryRetention(historyMaxItems, historyMaxSize);
        return WriteAsync((_, _, _, metadata) =>
        {
            metadata.HistoryMaxItems = VaultMetadata.NormalizeHistoryMaxItems(historyMaxItems);
            metadata.HistoryMaxSize = VaultMetadata.NormalizeHistoryMaxSize(historyMaxSize);
            if (initializeFromKeePass) metadata.UseKeePassHistorySize = true;
        }, cancellationToken);
    }

    public Task SaveKeePassMemoryProtectionAsync(PwStandardFieldProtection? protection,
        CancellationToken cancellationToken = default, string? expectedSnapshotStamp = null)
    {
        VaultMetadata.ValidateKeePassMemoryProtection(protection);
        if (expectedSnapshotStamp is not null) ArgumentException.ThrowIfNullOrEmpty(expectedSnapshotStamp);
        return WriteAsync((connection, transaction, _, metadata) =>
        {
            if (expectedSnapshotStamp is not null && SnapshotStamp(connection, transaction) != expectedSnapshotStamp)
                throw new VaultConflictException("Le impostazioni del vault sono cambiate altrove. Ricaricare e riprovare.");
            if (metadata.KeePassMemoryProtection != protection)
            {
                metadata.KeePassMemoryProtection = protection;
                metadata.KeePassSettingsChanged = DateTime.UtcNow;
            }
        }, cancellationToken);
    }

    public Task SaveKeePassNavigationAsync(Guid? lastSelectedGroupId, Guid? lastTopVisibleGroupId,
        CancellationToken cancellationToken = default)
    {
        return WriteAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            var ids = groups.Select(group => group.Id).ToHashSet();
            if (lastSelectedGroupId.HasValue && !ids.Contains(lastSelectedGroupId.Value))
                throw new InvalidDataException("Il gruppo KeePass selezionato non esiste nel vault.");
            if (lastTopVisibleGroupId.HasValue && !ids.Contains(lastTopVisibleGroupId.Value))
                throw new InvalidDataException("Il gruppo KeePass visibile non esiste nel vault.");
            metadata.KeePassLastSelectedGroupId = lastSelectedGroupId;
            metadata.KeePassLastTopVisibleGroupId = lastTopVisibleGroupId;
        }, cancellationToken);
    }

    public Task SaveKeePassEntryNavigationAsync(Guid? lastSelectedEntryId, Guid? lastTopVisibleEntryId,
        CancellationToken cancellationToken = default)
    {
        return WriteAsync((c, tx, _, metadata) =>
        {
            var ids = EntryIdentities(c, tx).Select(entry => entry.Id).ToHashSet();
            if (lastSelectedEntryId.HasValue && !ids.Contains(lastSelectedEntryId.Value))
                throw new InvalidDataException("La voce KeePass selezionata non esiste nel vault.");
            if (lastTopVisibleEntryId.HasValue && !ids.Contains(lastTopVisibleEntryId.Value))
                throw new InvalidDataException("La voce KeePass visibile non esiste nel vault.");
            metadata.KeePassLastSelectedEntryId = lastSelectedEntryId;
            metadata.KeePassLastTopVisibleEntryId = lastTopVisibleEntryId;
        }, cancellationToken);
    }

    public Task SaveKeePassDatabaseProvenanceAsync(string? generator, DateTime? masterKeyChanged,
        int? masterKeyChangeRec, CancellationToken cancellationToken = default,
        int? masterKeyChangeForce = null, DateTime? defaultUserNameChanged = null,
        DateTime? recycleBinChanged = null, DateTime? entryTemplatesGroupChanged = null,
        int? maintenanceHistoryDays = null, string? databaseColor = null,
        DateTime? databaseNameChanged = null, DateTime? databaseDescriptionChanged = null,
        DateTime? settingsChanged = null, IReadOnlyDictionary<string, string>? customData = null,
        IReadOnlyList<KeePassDeletedObject>? deletedObjects = null, byte[]? publicCustomData = null, string? headerComment = null,
        bool? masterKeyChangeForceOnce = null,
        IReadOnlyDictionary<string, DateTime>? customDataModificationTimes = null,
        bool replaceProvenance = false)
    {
        VaultMetadata.ValidateKeePassDatabaseProvenance(generator, masterKeyChanged, masterKeyChangeRec, masterKeyChangeForce,
            maintenanceHistoryDays, databaseColor);
        KeePassCustomData.Validate(customData, "KeePass metadata CustomData");
        if (customData is not null)
            KeePassCustomData.ValidateModificationTimes(customData, customDataModificationTimes,
                "KeePass metadata CustomData timestamps");
        VaultMetadata.ValidateKeePassDeletedObjects(deletedObjects);
        VaultMetadata.ValidateKeePassPublicCustomData(publicCustomData);
        VaultMetadata.ValidateKeePassHeaderComment(headerComment);
        return WriteAsync((_, _, _, metadata) =>
        {
            if (replaceProvenance || generator is not null)
                metadata.KeePassGenerator = string.IsNullOrEmpty(generator) ? null : generator;
            if (replaceProvenance || maintenanceHistoryDays.HasValue)
                metadata.KeePassMaintenanceHistoryDays = maintenanceHistoryDays;
            if (replaceProvenance || databaseColor is not null)
                metadata.KeePassDatabaseColor = string.IsNullOrEmpty(databaseColor) ? null : databaseColor;
            if (replaceProvenance || databaseNameChanged.HasValue)
                metadata.KeePassDatabaseNameChanged = databaseNameChanged;
            if (replaceProvenance || databaseDescriptionChanged.HasValue)
                metadata.KeePassDatabaseDescriptionChanged = databaseDescriptionChanged;
            if (replaceProvenance || settingsChanged.HasValue)
                metadata.KeePassSettingsChanged = settingsChanged;
            if (replaceProvenance || masterKeyChanged.HasValue)
                metadata.KeePassMasterKeyChanged = masterKeyChanged;
            if (replaceProvenance || masterKeyChangeRec.HasValue)
                metadata.KeePassMasterKeyChangeRec = masterKeyChangeRec;
            if (replaceProvenance || masterKeyChangeForce.HasValue)
                metadata.KeePassMasterKeyChangeForce = masterKeyChangeForce;
            if (masterKeyChangeForceOnce.HasValue)
                metadata.KeePassMasterKeyChangeForceOnce = masterKeyChangeForceOnce.Value;
            else if (replaceProvenance)
                metadata.KeePassMasterKeyChangeForceOnce = false;
            if (replaceProvenance || defaultUserNameChanged.HasValue)
                metadata.KeePassDefaultUserNameChanged = defaultUserNameChanged;
            if (replaceProvenance || recycleBinChanged.HasValue)
                metadata.KeePassRecycleBinChanged = recycleBinChanged;
            if (replaceProvenance || entryTemplatesGroupChanged.HasValue)
                metadata.KeePassEntryTemplatesGroupChanged = entryTemplatesGroupChanged;
            if (customData != null)
            {
                Dictionary<string, DateTime>? modificationTimes = customDataModificationTimes is not null
                    ? CopyCustomDataModificationTimes(customDataModificationTimes)
                    : ReconcileCustomDataModificationTimes(customData, null,
                        metadata.KeePassCustomData, metadata.KeePassCustomDataModificationTimes);
                metadata.KeePassCustomData.Clear();
                foreach (var (key, value) in customData) metadata.KeePassCustomData.Add(key, value);
                metadata.KeePassCustomDataModificationTimes = modificationTimes;
            }
            else if (customDataModificationTimes is not null)
            {
                KeePassCustomData.ValidateModificationTimes(metadata.KeePassCustomData, customDataModificationTimes,
                    "KeePass metadata CustomData timestamps");
                metadata.KeePassCustomDataModificationTimes = CopyCustomDataModificationTimes(customDataModificationTimes);
            }
            if (deletedObjects != null)
            {
                metadata.KeePassDeletedObjects = deletedObjects
                    .Select(item => new KeePassDeletedObject { Uuid = item.Uuid, DeletedAt = item.DeletedAt })
                    .ToList();
            }
            if (publicCustomData != null)
                metadata.KeePassPublicCustomData = publicCustomData.ToArray();
            if (headerComment != null)
                metadata.KeePassHeaderComment = headerComment;
        }, cancellationToken);
    }

    public Task SaveKeePassRecycleBinEnabledAsync(bool? enabled,
        CancellationToken cancellationToken = default) =>
        WriteAsync((_, _, _, metadata) => metadata.KeePassRecycleBinEnabled = enabled, cancellationToken);

    // Bootstrap only; an initialized header cannot be replaced through this API.
    public Task SaveVaultMetadataAsync(VaultMetadata m) => Task.Run(() =>
    {
        if (!_bootstrapAllowed) throw new InvalidOperationException("L'header può essere inizializzato solo dalla sessione che ha creato il nuovo file.");
        using var c = Open(); using var tx = c.BeginTransaction();
        if (ReadMetadata(c, tx) != null) throw new InvalidOperationException("Il vault è già inizializzato.");
        m.FormatVersion = CurrentFormat; m.EncryptUsernameUrl = true; WriteMetadata(c, tx, m, ""); tx.Commit();
    });

    public Task AuthenticateAsync(CryptoEngine crypto) => AuthenticateAsync(crypto, allowLegacyMigration: true);

    internal async Task AuthenticateAsync(CryptoEngine crypto, bool allowLegacyMigration)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_crypto != null) throw new InvalidOperationException("Sessione già aperta.");
            _lease = new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);
            using var c = Open(true); var m = ReadMetadata(c) ?? throw new InvalidDataException("Vault non inizializzato.");
            CryptoEngine.ValidateKdf(Convert.FromBase64String(m.SaltBase64), m.KdfIterations, m.KdfMemoryKb, m.KdfParallelism);
            if (!crypto.VerifyCanaryToken(m.VerificationCanary)) throw VaultAuthenticationFailure.CreateException();
            if (m.FormatVersion == 1 && !allowLegacyMigration)
                throw new VaultConflictException("The vault format changed during unlock. Reopen the vault.");
            _crypto = crypto; _metadata = m; _epoch = m.KeyEpoch; _locked = false;
            if (m.FormatVersion == 1)
            {
                using var write = Open(); Execute(write, null, "PRAGMA secure_delete=ON;");
                using var tx = write.BeginTransaction();
                if (HasTable(write, "sp_metadata")) throw new InvalidOperationException("Un'altra sessione ha aggiornato il formato. Riaprire il vault.");
                var current = LegacyVaultReader.Metadata(write, tx) ?? throw new InvalidDataException("Header legacy mancante.");
                if (current.VaultId != m.VaultId || current.SaltBase64 != m.SaltBase64 || current.VerificationCanary != m.VerificationCanary ||
                    current.KdfIterations != m.KdfIterations || current.KdfMemoryKb != m.KdfMemoryKb || current.KdfParallelism != m.KdfParallelism)
                    throw new InvalidOperationException("Il vault è cambiato durante lo sblocco. Riaprirlo.");
                m = current; _metadata = current;
                var groups = LegacyVaultReader.Groups(write, tx); ValidateTree(groups, []);
                var migration = LegacyVaultReader.ValidateReferences(write, tx);
                bool legacyPrivateFields = m.EncryptUsernameUrl;
                var groupIds = groups.Select(group => group.Id).ToHashSet();
                // Validate the complete legacy source before changing the schema, without retaining its secrets.
                foreach (var entry in LegacyVaultReader.Entries(write, crypto, legacyPrivateFields, tx, migration))
                    if (!groupIds.Contains(entry.GroupId)) throw new InvalidDataException("Voce legacy senza gruppo.");
                CreateSnapshot(PreservedBackupPath("pre-v2"));
                CreateSchema(write, tx);
                m.FormatVersion = CurrentFormat; m.EncryptUsernameUrl = true; m.KeyEpoch = Guid.NewGuid();
                m.UsesKeyFile = crypto.DerivedWithKeyFile ?? false;
                m.RootGroupId = groups.FirstOrDefault(g => g.ParentId == null)?.Id;
                var legacyTrash = groups.Where(g => g.IconIndex == 43).ToList();
                if (legacyTrash.Count == 0) legacyTrash = groups.Where(g => new[] { "Cestino", "Trash", "Corbeille", "Papierkorb", "Papelera" }.Contains(g.Name, StringComparer.OrdinalIgnoreCase)).ToList();
                if (legacyTrash.Count > 1) throw new InvalidDataException("Più cartelle del vecchio vault corrispondono al cestino. Risolvere l'ambiguità su una copia prima della migrazione.");
                m.RecycleBinGroupId = legacyTrash.SingleOrDefault()?.Id;
                ValidateSystemGroups(groups, m);
                foreach (var group in groups) WriteGroup(write, tx, group, crypto, m);
                foreach (var entry in LegacyVaultReader.Entries(write, crypto, legacyPrivateFields, tx, migration))
                {
                    if (!groupIds.Contains(entry.GroupId)) throw new InvalidDataException("Voce legacy senza gruppo.");
                    // Legacy SQL row order is not authenticated KeePass order and is never promoted into the payload.
                    WriteEntry(write, tx, entry, crypto, m, assignSortOrderIfMissing: false);
                }
                Execute(write, tx, "DROP TABLE kp_history; DROP TABLE kp_attachments; DROP TABLE kp_custom_fields; DROP TABLE kp_entries; DROP TABLE kp_groups; DROP TABLE kp_vault_metadata;");
                Seal(write, tx, m, crypto); SimulateIoFailure?.Invoke(VaultIoStage.BeforeCommit); tx.Commit(); _epoch = m.KeyEpoch;
                Execute(write, null, "PRAGMA wal_checkpoint(TRUNCATE);");
            }
            else
            {
                using var verify = Open(); using var tx = verify.BeginTransaction();
                using var cmd = verify.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "SELECT authentication FROM sp_metadata WHERE singleton=1";
                string auth = (string)cmd.ExecuteScalar()!;
                if (auth.Length == 0)
                {
                    if (!_bootstrapAllowed) throw new InvalidDataException("Firma del vault mancante. Il file non è un nuovo vault creato da questa sessione.");
                    cmd.CommandText = "SELECT (SELECT COUNT(*) FROM sp_groups)+(SELECT COUNT(*) FROM sp_entries)";
                    if ((long)cmd.ExecuteScalar()! != 0) throw new InvalidDataException("Firma dell'header assente.");
                    Seal(verify, tx, m, crypto);
                }
                else Verify(verify, tx, m, crypto);
                tx.Commit();
            }
            _bootstrapAllowed = false;
        }
        catch { _bootstrapAllowed = false; _lease?.Dispose(); _lease = null; _crypto = null; _metadata = null; _locked = true; throw; }
        finally { _gate.Release(); }
    }

    private static void WriteMetadata(SqliteConnection c, SqliteTransaction tx, VaultMetadata m, string auth) => Execute(c, tx,
        "INSERT INTO sp_metadata VALUES(1,$metadata,$auth) ON CONFLICT(singleton) DO UPDATE SET metadata=$metadata,authentication=$auth",
        ("$metadata", JsonSerializer.Serialize(m)), ("$auth", auth));
    private static string Context(VaultMetadata m, string table, Guid id, Guid? parent, long revision) =>
        $"SQLitePass/v2/{m.VaultId:D}/{table}/{id:D}/{parent?.ToString("D") ?? "root"}/{revision.ToString(CultureInfo.InvariantCulture)}";

    private static string Manifest(SqliteConnection c, SqliteTransaction tx, VaultMetadata m,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(m)));
        void AppendLine(string value)
        {
            hash.AppendData("\n"u8); hash.AppendData(Encoding.UTF8.GetBytes(value));
        }
        int completed = 0, total = 0;
        if (progress != null)
        {
            using var count = c.CreateCommand(); count.Transaction = tx;
            count.CommandText = "SELECT (SELECT COUNT(*) FROM sp_groups)+(SELECT COUNT(*) FROM sp_entries)";
            total = Convert.ToInt32(count.ExecuteScalar()); progress.Report(new(VaultReadPhase.Verifying, 0, total));
        }
        using (var schema = c.CreateCommand())
        {
            schema.Transaction = tx;
            schema.CommandText = "SELECT type,name,tbl_name,sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type,name";
            using var reader = schema.ExecuteReader();
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                AppendLine(JsonSerializer.Serialize(new object[]
                { reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? "" : reader.GetString(3) }));
            }
        }
        foreach (string table in new[] { "sp_groups", "sp_entries" })
        {
            // Selecting rowid lets GetStream use SqliteBlob rather than copying the whole BLOB into a MemoryStream.
            using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = $"SELECT *,rowid FROM {table} ORDER BY id COLLATE BINARY";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                AppendLine(JsonSerializer.Serialize(new object[]
                    { table, reader.GetString(0), reader.IsDBNull(1) ? "" : reader.GetString(1), reader.GetInt64(2), PayloadHash(reader) }));
                completed++;
                if (completed % 50 == 0 || completed == total) progress?.Report(new(VaultReadPhase.Verifying, completed, total));
            }
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    private static string PayloadHash(SqliteDataReader reader)
    {
        using var stream = reader.GetStream(3);
        if (stream.Length > 64 * 1024 * 1024) throw new InvalidDataException("Un record supera il limite supportato di 64 MB.");
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    private static void Seal(SqliteConnection c, SqliteTransaction tx, VaultMetadata m, CryptoEngine crypto)
    {
        m.UpdatedAt = DateTime.UtcNow;
        WriteMetadata(c, tx, m, crypto.EncryptString("SQLitePass manifest v2", "SQLitePass/manifest/" + Manifest(c, tx, m)));
    }
    private static void Verify(SqliteConnection c, SqliteTransaction tx, VaultMetadata m, CryptoEngine crypto,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "SELECT authentication FROM sp_metadata WHERE singleton=1";
        string auth = (string?)cmd.ExecuteScalar() ?? throw new InvalidDataException("Firma del vault mancante.");
        if (crypto.DecryptString(auth, "SQLitePass/manifest/" + Manifest(c, tx, m, cancellationToken, progress)) != "SQLitePass manifest v2") throw new CryptographicException("Integrità del vault non valida.");
    }
    private VaultMetadata RequireSession(SqliteConnection c, SqliteTransaction tx, CancellationToken cancellationToken = default,
        IProgress<VaultReadProgress>? progress = null)
    {
        VerifySessionFileIdentity();
        if (_locked || _crypto == null || _crypto.IsDisposed) throw new InvalidOperationException("Il vault è bloccato.");
        var m = ReadMetadata(c, tx) ?? throw new InvalidDataException("Header mancante.");
        if (m.KeyEpoch != _epoch || m.VerificationCanary != _metadata!.VerificationCanary)
        {
            _locked = true; _crypto.Dispose();
            throw new InvalidOperationException("La chiave è cambiata in un'altra sessione. Bloccare e riaprire il vault.");
        }
        Verify(c, tx, m, _crypto, cancellationToken, progress); return m;
    }
    private Task<T> ReadAsync<T>(Func<SqliteConnection, SqliteTransaction, CryptoEngine, VaultMetadata, T> action,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null) => Task.Run(async () =>
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            VerifySessionFileIdentity();
            using var c = Open(); using var tx = c.BeginTransaction(deferred: true);
            var m = RequireSession(c, tx, cancellationToken, progress);
            cancellationToken.ThrowIfCancellationRequested(); return action(c, tx, _crypto!, m);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or InvalidDataException)
        { IsReadOnly = true; throw new InvalidDataException("Verifica di integrità fallita. Nessun dato è stato riscritto: usare un backup verificato.", ex); }
        finally { _gate.Release(); }
    });

    /// <summary>
    /// Returns the authenticated database snapshot identifier used by paged reads.
    /// The check deliberately goes through the normal authenticated read path so a
    /// tampered external file cannot be accepted as a harmless refresh.
    /// </summary>
    public Task<string> LoadSnapshotStampAsync(CancellationToken cancellationToken = default) =>
        ReadAsync((connection, transaction, _, _) => SnapshotStamp(connection, transaction), cancellationToken);
    private Task WriteAsync(Action<SqliteConnection, SqliteTransaction, CryptoEngine, VaultMetadata> action, CancellationToken cancellationToken = default,
        string? preservedBackupPurpose = null, Action? afterCommit = null) => Task.Run(async () =>
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false); var originalCrypto = _crypto; bool committed = false;
        try
        {
            VerifySessionFileIdentity();
            if (IsReadOnly) throw new InvalidOperationException("Il vault è in sola lettura dopo un errore di integrità.");
            using (var c = Open()) using (var tx = c.BeginTransaction())
            {
                VerifySessionFileIdentity();
                cancellationToken.ThrowIfCancellationRequested();
                var m = RequireSession(c, tx);
                if (preservedBackupPurpose != null) CreateSnapshot(PreservedBackupPath(preservedBackupPurpose));
                action(c, tx, _crypto!, m);
                cancellationToken.ThrowIfCancellationRequested();
                VerifySessionFileIdentity();
                if (_locked) throw new OperationCanceledException("Operazione annullata dal blocco del vault.");
                Seal(c, tx, m, _crypto!);
                cancellationToken.ThrowIfCancellationRequested();
                if (_locked) throw new OperationCanceledException("Operazione annullata dal blocco del vault.");
                SimulateIoFailure?.Invoke(VaultIoStage.BeforeCommit);
                VerifySessionFileIdentity();
                tx.Commit(); committed = true; _metadata = m; _epoch = m.KeyEpoch;
            }
            afterCommit?.Invoke();
            if (!ReferenceEquals(originalCrypto, _crypto)) originalCrypto?.Dispose();
            BackupCore();
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
        { IsReadOnly = true; throw new InvalidDataException("Integrità non valida: scrittura annullata.", ex); }
        finally { if (!committed) _crypto = originalCrypto; _gate.Release(); }
    });
    private void CheckCrypto(CryptoEngine crypto)
    { if (!ReferenceEquals(_crypto, crypto) || crypto.IsDisposed || _locked) throw new InvalidOperationException("Sessione del vault non valida."); }

    private static void ClearTransientGroupValues(PwGroup group)
    {
        group.ClearNotes();
        group.Name = string.Empty;
        group.Tags = string.Empty;
        group.DefaultAutoTypeSequence = null;
        group.CustomData.Clear();
    }

    private static PwGroup? ReadGroup(SqliteConnection c, SqliteTransaction tx, CryptoEngine crypto, VaultMetadata m, Guid groupId)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT id,parent_id,revision,payload FROM sp_groups WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", groupId.ToString("D"));
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadGroupRow(reader, crypto, m, null) : null;
    }

    private static PwGroup ReadGroupRow(SqliteDataReader reader, CryptoEngine crypto, VaultMetadata metadata,
        JsonSerializerOptions? projection)
    {
        var id = Guid.Parse(reader.GetString(0));
        Guid? parent = reader.IsDBNull(1) ? null : Guid.Parse(reader.GetString(1));
        long revision = reader.GetInt64(2);
        byte[] plain = crypto.DecryptBytes((byte[])reader[3], Context(metadata, "groups", id, parent, revision));
        PwGroup? group = null;
        try
        {
            group = JsonSerializer.Deserialize<PwGroup>(plain, projection ?? EntrySerialization.Options)
                ?? throw new InvalidDataException("Gruppo vuoto.");
            if (group.Id != id || group.ParentId != parent || group.Revision != revision)
                throw new InvalidDataException("Identità del gruppo non valida.");
            if ((group.Notes ?? string.Empty).Length > PwGroup.MaximumNotesLength)
                throw new InvalidDataException($"Le note del gruppo superano {PwGroup.MaximumNotesLength} unità UTF-16.");
            if ((group.Tags ?? string.Empty).Length > PwGroup.MaximumTagsLength || (group.Tags ?? string.Empty).Any(char.IsControl))
                throw new InvalidDataException("I tag del gruppo non sono validi.");
            group.IsRoot = id == metadata.RootGroupId;
            group.IsRecycleBin = id == metadata.RecycleBinGroupId;
            return group;
        }
        catch
        {
            if (group is not null) ClearTransientGroupValues(group);
            throw;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    private static List<PwGroup> ReadGroups(SqliteConnection c, SqliteTransaction tx, CryptoEngine crypto, VaultMetadata m,
        JsonSerializerOptions? projection = null)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "SELECT id,parent_id,revision,payload FROM sp_groups";
        using var r = cmd.ExecuteReader(); var result = new List<PwGroup>();
        while (r.Read()) result.Add(ReadGroupRow(r, crypto, m, projection));
        // A recycled subtree remains physically in SQLite. Derive this flag from
        // authenticated parent links, never from the serialized UI flag.
        var children = result.Where(group => group.ParentId.HasValue)
            .ToLookup(group => group.ParentId!.Value);
        if (m.RecycleBinGroupId is Guid binId)
        {
            var pending = new Queue<Guid>();
            var visited = new HashSet<Guid>();
            pending.Enqueue(binId);
            while (pending.TryDequeue(out Guid id) && visited.Add(id))
                foreach (var child in children[id])
                {
                    child.IsRecycleBin = true;
                    pending.Enqueue(child.Id);
                }
        }
        return result.OrderBy(g => g.SortOrder).ThenBy(g => g.CreatedAt).ToList();
    }
    private static List<PwEntry> ReadEntries(SqliteConnection c, SqliteTransaction tx, CryptoEngine crypto, VaultMetadata m,
        Guid? groupId = null, bool includeDetails = true, Guid? entryId = null,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null,
        JsonSerializerOptions? projection = null)
    {
        var result = new List<PwEntry>();
        try
        {
            foreach (var entry in EnumerateEntries(c, tx, crypto, m, groupId, includeDetails, entryId, cancellationToken, progress, projection)) result.Add(entry);
            return result;
        }
        catch { foreach (var entry in result) entry.ClearSecrets(); throw; }
    }

    // The consumer owns each yielded model and must clear models it does not retain.
    private static IEnumerable<PwEntry> EnumerateEntries(SqliteConnection c, SqliteTransaction tx, CryptoEngine crypto, VaultMetadata m,
        Guid? groupId = null, bool includeDetails = true, Guid? entryId = null,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null,
        JsonSerializerOptions? projection = null, IReadOnlyList<Guid>? entryIds = null, bool stableOrder = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT id,group_id,revision,payload FROM sp_entries" + (groupId.HasValue ? " WHERE group_id=$group" : "");
        if (groupId.HasValue) cmd.Parameters.AddWithValue("$group", groupId.Value.ToString());
        if (entryId.HasValue)
        {
            cmd.CommandText += groupId.HasValue ? " AND id=$id" : " WHERE id=$id";
            cmd.Parameters.AddWithValue("$id", entryId.Value.ToString());
        }
        else if (entryIds != null)
        {
            var parameters = new string[entryIds.Count];
            for (int i = 0; i < entryIds.Count; i++)
            {
                parameters[i] = "$id" + i.ToString(CultureInfo.InvariantCulture);
                cmd.Parameters.AddWithValue(parameters[i], entryIds[i].ToString());
            }
            cmd.CommandText += (groupId.HasValue ? " AND " : " WHERE ") + $"id IN ({string.Join(", ", parameters)})";
        }
        // KeePass field references return the first match. Stabilize only this caller's scan order.
        if (stableOrder) cmd.CommandText += " ORDER BY rowid";
        int total = 0;
        if (progress != null)
        {
            using var count = c.CreateCommand(); count.Transaction = tx; count.CommandText = "SELECT COUNT(*) FROM sp_entries";
            total = Convert.ToInt32(count.ExecuteScalar()); progress.Report(new(VaultReadPhase.LoadingEntries, 0, total));
        }
        using var r = cmd.ExecuteReader(); int completed = 0;
        while (r.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = Guid.Parse(r.GetString(0)); var group = Guid.Parse(r.GetString(1)); long revision = r.GetInt64(2);
            byte[] plain = crypto.DecryptBytes((byte[])r[3], Context(m, "entries", id, group, revision));
            PwEntry entry;
            try
            {
                entry = JsonSerializer.Deserialize<PwEntry>(plain, projection ?? (includeDetails ? EntrySerialization.Options : EntrySerialization.OverviewOptions))
                    ?? throw new InvalidDataException("Voce vuota.");
                if (entry.Id != id || entry.GroupId != group || entry.Revision != revision)
                { entry.ClearSecrets(); throw new InvalidDataException("Identità della voce non valida."); }
                if (!includeDetails || projection != null) entry.MarkAsOverview();
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
            // Report only after ownership has passed to the consumer, including on cancellation.
            yield return entry;
            completed++;
            if (completed % 50 == 0 || completed == total) progress?.Report(new(VaultReadPhase.LoadingEntries, completed, total));
        }
        cancellationToken.ThrowIfCancellationRequested();
    }
    public Task<List<PwGroup>> LoadAllGroupsAsync(CryptoEngine crypto)
    { CheckCrypto(crypto); return ReadAsync((c, tx, key, m) => { var groups = ReadGroups(c, tx, key, m); ValidateTree(groups, []); return groups; }); }
    public Task<List<PwEntry>> LoadEntriesAsync(Guid? groupId, CryptoEngine crypto)
    { CheckCrypto(crypto); return ReadAsync((c, tx, key, m) => ReadEntries(c, tx, key, m, groupId)); }
    public Task<PwEntry> LoadEntryAsync(Guid entryId, CryptoEngine crypto, long? expectedRevision = null,
        CancellationToken cancellationToken = default) => LoadEntryAsync(entryId, crypto, expectedRevision, projection: null, cancellationToken);

    public Task<PwEntry> LoadEntryOverviewAsync(Guid entryId, CryptoEngine crypto, long expectedRevision,
        CancellationToken cancellationToken = default) => LoadEntryAsync(entryId, crypto, expectedRevision, EntrySerialization.OverviewOptions, cancellationToken);

    public async Task<EntryEditDraft> OpenEntryDraftAsync(Guid entryId, CryptoEngine crypto, long expectedRevision,
        CancellationToken cancellationToken = default)
    {
        var entry = await LoadEntryAsync(entryId, crypto, expectedRevision, EntrySerialization.EditorOptions, cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return EntryEditDraft.TakeDeferredEntry(entry,
                token => LoadEntryAsync(entryId, crypto, expectedRevision, token),
                token => LoadEntryAsync(entryId, crypto, expectedRevision, EntrySerialization.AttachmentOptions, token),
                token => LoadEntryAsync(entryId, crypto, expectedRevision, EntrySerialization.HistoryOptions, token));
        }
        catch
        {
            entry.ClearSecrets();
            throw;
        }
    }

    public Task<string> LoadEntryUserNameAsync(Guid entryId, CryptoEngine crypto, long expectedRevision,
        CancellationToken cancellationToken = default) => LoadEntryCredentialAsync(entryId, crypto, expectedRevision, password: false, cancellationToken);

    public Task<string> LoadEntryPasswordAsync(Guid entryId, CryptoEngine crypto, long expectedRevision,
        CancellationToken cancellationToken = default) => LoadEntryCredentialAsync(entryId, crypto, expectedRevision, password: true, cancellationToken);

    public async Task<IReadOnlyList<EntryCustomFieldName>> LoadEntryCustomFieldNamesAsync(Guid entryId,
        CryptoEngine crypto, long expectedRevision, CancellationToken cancellationToken = default)
    {
        var entry = await LoadEntryAsync(entryId, crypto, expectedRevision, EntrySerialization.CustomFieldNameOptions,
            cancellationToken, rejectRecycleBinDescendant: true).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return entry.CustomFields.Select(field => new EntryCustomFieldName(field.Key, field.IsProtected)).ToArray();
        }
        finally { entry.ClearSecrets(); }
    }

    public async Task<EntryCustomFieldValue> LoadEntryCustomFieldValueAsync(Guid entryId, string fieldKey,
        CryptoEngine crypto, long expectedRevision, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fieldKey);
        var entry = await LoadEntryAsync(entryId, crypto, expectedRevision,
            EntrySerialization.CreateCustomFieldValueOptions(fieldKey), cancellationToken,
            rejectRecycleBinDescendant: true).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            PwCustomField[] matches = entry.CustomFields.Where(field =>
                string.Equals(field.Key, fieldKey, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1)
                throw new VaultConflictException("Il campo personalizzato non è più disponibile. Aggiornare il vault.");
            PwCustomField field = matches[0];
            return new EntryCustomFieldValue(field.Key, field.Value, field.IsProtected);
        }
        finally { entry.ClearSecrets(); }
    }

    private async Task<string> LoadEntryCredentialAsync(Guid entryId, CryptoEngine crypto, long expectedRevision,
        bool password, CancellationToken cancellationToken)
    {
        var projection = password ? EntrySerialization.PasswordOptions : EntrySerialization.UserNameOptions;
        var entry = await LoadEntryAsync(entryId, crypto, expectedRevision, projection, cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return (password ? entry.Password : entry.UserName) ?? string.Empty;
        }
        finally { entry.ClearSecrets(); }
    }

    private Task<PwEntry> LoadEntryAsync(Guid entryId, CryptoEngine crypto, long? expectedRevision,
        JsonSerializerOptions? projection, CancellationToken cancellationToken, bool rejectRecycleBinDescendant = false)
    {
        CheckCrypto(crypto);
        return ReadAsync((c, tx, key, m) =>
        {
            var entry = ReadEntries(c, tx, key, m, entryId: entryId, cancellationToken: cancellationToken, projection: projection).SingleOrDefault()
                ?? throw new VaultConflictException("La voce non esiste più. Aggiornare il vault.");
            try
            {
                if (expectedRevision.HasValue && entry.Revision != expectedRevision.Value)
                    throw new VaultConflictException("La voce è cambiata in un'altra sessione. Aggiornare e riprovare.");
                if (rejectRecycleBinDescendant)
                {
                    var groups = ReadGroups(c, tx, key, m, EntrySerialization.RecycleBinAncestryOptions);
                    try
                    {
                        ValidateTree(groups, [entry]);
                        ValidateSystemGroups(groups, m);
                        if (groups.Single(group => group.Id == entry.GroupId).IsRecycleBin)
                            throw new VaultConflictException("Le voci nel Cestino non possono essere copiate. Aggiornare il vault.");
                    }
                    finally { foreach (PwGroup group in groups) ClearTransientGroupValues(group); }
                }
                return entry;
            }
            catch { entry.ClearSecrets(); throw; }
        }, cancellationToken);
    }
    public Task<VaultSnapshot> LoadSnapshotAsync(CryptoEngine crypto, bool includeDetails = true,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null)
    {
        CheckCrypto(crypto);
        return ReadAsync((c, tx, key, metadata) =>
        {
            var groups = ReadGroups(c, tx, key, metadata);
            var entries = ReadEntries(c, tx, key, metadata, includeDetails: includeDetails, cancellationToken: cancellationToken, progress: progress);
            try
            {
                ValidateTree(groups, entries); ValidateSystemGroups(groups, metadata);
                metadata.DefaultUserName = string.IsNullOrEmpty(metadata.DefaultUserNameProtected) ? string.Empty : crypto.DecryptString(metadata.DefaultUserNameProtected, DefaultUserNameContext(metadata));
                metadata.Description = string.IsNullOrEmpty(metadata.DescriptionProtected) ? string.Empty : crypto.DecryptString(metadata.DescriptionProtected, DescriptionContext(metadata));
                metadata.CustomIcons.AddRange(DecryptCustomIcons(metadata, crypto));
                return new VaultSnapshot(metadata, groups, entries);
            }
            catch { foreach (var entry in entries) entry.ClearSecrets(); throw; }
        }, cancellationToken, progress);
    }

    internal Task<VaultSnapshot> LoadSnapshotForExportAsync(CryptoEngine crypto, long maximumEncryptedPayloadBytes,
        CancellationToken cancellationToken = default, IProgress<VaultReadProgress>? progress = null)
    {
        CheckCrypto(crypto);
        if (maximumEncryptedPayloadBytes < 0) throw new ArgumentOutOfRangeException(nameof(maximumEncryptedPayloadBytes));
        return ReadAsync((c, tx, key, metadata) =>
        {
            using (var size = c.CreateCommand())
            {
                size.Transaction = tx;
                size.CommandText = "SELECT COALESCE((SELECT SUM(length(payload)) FROM sp_entries),0) + COALESCE((SELECT SUM(length(payload)) FROM sp_groups),0)";
                long encryptedPayloadBytes = Convert.ToInt64(size.ExecuteScalar(), CultureInfo.InvariantCulture);
                KdbxExportService.ValidateSnapshotPayloadSize(encryptedPayloadBytes, maximumEncryptedPayloadBytes);
            }

            var groups = ReadGroups(c, tx, key, metadata);
            var entries = ReadEntries(c, tx, key, metadata, includeDetails: true, cancellationToken: cancellationToken, progress: progress);
            try
            {
                ValidateTree(groups, entries); ValidateSystemGroups(groups, metadata);
                metadata.DefaultUserName = string.IsNullOrEmpty(metadata.DefaultUserNameProtected) ? string.Empty : crypto.DecryptString(metadata.DefaultUserNameProtected, DefaultUserNameContext(metadata));
                metadata.Description = string.IsNullOrEmpty(metadata.DescriptionProtected) ? string.Empty : crypto.DecryptString(metadata.DescriptionProtected, DescriptionContext(metadata));
                metadata.CustomIcons.AddRange(DecryptCustomIcons(metadata, crypto));
                return new VaultSnapshot(metadata, groups, entries);
            }
            catch { foreach (var entry in entries) entry.ClearSecrets(); throw; }
        }, cancellationToken, progress);
    }

    private static void ValidateTree(List<PwGroup> groups, IEnumerable<PwEntry> entries)
    {
        var map = groups.ToDictionary(g => g.Id);
        foreach (var group in groups)
        {
            var seen = new HashSet<Guid>(); PwGroup? current = group;
            while (current != null)
            {
                if (!seen.Add(current.Id) || seen.Count > 64) throw new InvalidDataException("Gerarchia ciclica o troppo profonda.");
                if (current.ParentId.HasValue && !map.ContainsKey(current.ParentId.Value)) throw new InvalidDataException("Gruppo orfano.");
                current = current.ParentId.HasValue ? map[current.ParentId.Value] : null;
            }
        }
        if (entries.Any(e => !map.ContainsKey(e.GroupId))) throw new InvalidDataException("Voce senza gruppo.");
    }
    private static bool IsRecycleBinGroup(IEnumerable<PwGroup> groups, Guid id) =>
        groups.Any(group => group.Id == id && group.IsRecycleBin);

    private static void ValidateSystemGroups(List<PwGroup> groups, VaultMetadata metadata)
    {
        var templates = groups.Where(g => g.IsEntryTemplatesGroup).ToArray();
        if (templates.Length > 1 || templates.Any(g => g.Id == metadata.RootGroupId || g.IsRecycleBin || g.Id == metadata.RecycleBinGroupId))
            throw new InvalidDataException("Il gruppo dei modelli deve essere unico e distinto dai gruppi di sistema.");
        var root = groups.FirstOrDefault(g => g.Id == metadata.RootGroupId);
        if (groups.Count > 0 && (root == null || root.ParentId.HasValue)) throw new InvalidDataException("La radice del vault deve esistere al livello principale.");
        if (metadata.RecycleBinGroupId.HasValue)
        {
            var trash = groups.FirstOrDefault(g => g.Id == metadata.RecycleBinGroupId);
            if (trash == null || trash.Id == metadata.RootGroupId || trash.ParentId != metadata.RootGroupId)
                throw new InvalidDataException("Il cestino deve essere una cartella di sistema sotto la radice.");
        }
    }
    private static void WriteGroup(SqliteConnection c, SqliteTransaction tx, PwGroup group, CryptoEngine crypto, VaultMetadata m,
        bool preserveUpdatedAt = false)
    {
        if (group.DefaultAutoTypeSequence?.Length > 4096)
            throw new InvalidDataException("La sequenza Auto-Type predefinita del gruppo supera 4096 caratteri.");
        if ((group.Notes?.Length ?? 0) > PwGroup.MaximumNotesLength)
            throw new InvalidDataException($"Le note del gruppo superano {PwGroup.MaximumNotesLength} unità UTF-16.");
        if ((group.Tags?.Length ?? 0) > PwGroup.MaximumTagsLength || (group.Tags ?? string.Empty).Any(char.IsControl))
            throw new InvalidDataException("I tag del gruppo non sono validi.");
        KeePassCustomData.Validate(group.CustomData, nameof(group.CustomData));
        if (group.UsageCount < 0)
            throw new InvalidDataException("Il contatore di utilizzo KeePass del gruppo non può essere negativo.");
        var copy = JsonSerializer.Deserialize<PwGroup>(JsonSerializer.Serialize(group, EntrySerialization.Options), EntrySerialization.Options)!;
        copy.Revision = group.Revision + 1;
        if (!preserveUpdatedAt) copy.UpdatedAt = DateTime.UtcNow;
        byte[]? plain = null;
        try
        {
            plain = JsonSerializer.SerializeToUtf8Bytes(copy, EntrySerialization.Options);
            Upsert(c, tx, "sp_groups", "parent_id", copy.Id, copy.ParentId, group.Revision,
                crypto.EncryptBytes(plain, Context(m, "groups", copy.Id, copy.ParentId, copy.Revision)));
        }
        finally
        {
            if (plain != null) CryptographicOperations.ZeroMemory(plain);
            copy.Notes = copy.Tags = string.Empty;
            ClearCustomDataValues(copy.CustomData);
        }
    }
    private static HashSet<Guid> WriteEntry(SqliteConnection c, SqliteTransaction tx, PwEntry entry, CryptoEngine crypto,
        VaultMetadata m, bool preserveUpdatedAt = false, bool assignSortOrderIfMissing = true, int? stagedSortOrder = null)
    {
        if (!entry.HasLoadedDetails) throw new InvalidOperationException("Una vista parziale non può essere salvata. Caricare prima i dettagli completi.");
        if (entry.OverrideUrl.Length > EntryUrlService.MaximumTemplateLength)
            throw new ArgumentOutOfRangeException(nameof(entry), "L’URL alternativo supera il limite consentito.");
        PwEntry.ValidateColor(entry.ForegroundColor, nameof(entry.ForegroundColor));
        PwEntry.ValidateColor(entry.BackgroundColor, nameof(entry.BackgroundColor));
        KeePassCustomData.Validate(entry.CustomData, nameof(entry.CustomData));
        if (entry.UsageCount < 0)
            throw new InvalidDataException("Il contatore di utilizzo KeePass non può essere negativo.");
        if (entry.StandardFieldProtection is { } protection &&
            (protection & ~PwStandardFieldProtection.All) != 0)
            throw new InvalidDataException("I flag di protezione dei campi standard non sono validi.");
        if (entry.KeePassSortOrder is < 0)
            throw new InvalidDataException("L’ordine KeePass della voce non può essere negativo.");
        var copy = entry.CreateStorageCopy(); copy.Revision = entry.Revision + 1;
        if (stagedSortOrder.HasValue)
            copy.KeePassSortOrder = stagedSortOrder.Value;
        else if (assignSortOrderIfMissing && entry.Revision == 0 && copy.KeePassSortOrder == null)
            copy.KeePassSortOrder = NextAuthenticatedEntrySortOrder(c, tx, crypto, m, copy.GroupId);
        if (!preserveUpdatedAt) copy.UpdatedAt = DateTime.UtcNow;
        byte[]? plain = null;
        try
        {
            HashSet<Guid> retainedHistoryIds = EntryHistoryRetention.Prune(copy, m.EffectiveHistoryMaxItems,
                m.EffectiveHistoryMaxSize, m.UseKeePassHistorySize);
            plain = JsonSerializer.SerializeToUtf8Bytes(copy, EntrySerialization.Options);
            if (plain.Length > 64 * 1024 * 1024 - 28) throw new InvalidDataException("La voce e la sua cronologia superano 64 MB. Ridurre allegati o revisioni.");
            Upsert(c, tx, "sp_entries", "group_id", copy.Id, copy.GroupId, entry.Revision, crypto.EncryptBytes(plain, Context(m, "entries", copy.Id, copy.GroupId, copy.Revision)));
            return retainedHistoryIds;
        }
        finally
        {
            if (plain != null) CryptographicOperations.ZeroMemory(plain);
            copy.Title = copy.UserName = copy.Password = copy.Url = copy.OverrideUrl = copy.Notes = copy.Tags = string.Empty;
            ClearCustomDataValues(copy.CustomData);
            foreach (var history in copy.History) history.ClearSensitiveValues();
            copy.History.Clear();
        }
    }

    private readonly record struct EntrySortOrderReservation(int? Next, bool Exhausted);

    private static EntrySortOrderReservation ReadAuthenticatedEntrySortOrderReservation(SqliteConnection c,
        SqliteTransaction tx, CryptoEngine crypto, VaultMetadata metadata, Guid groupId)
    {
        List<PwEntry> existing = ReadEntries(c, tx, crypto, metadata, groupId, includeDetails: false,
            projection: EntrySerialization.EntryOrderOptions);
        try
        {
            if (existing.Count == 0) return new EntrySortOrderReservation(0, false);
            if (existing.Any(entry => entry.KeePassSortOrder == null)) return new EntrySortOrderReservation(null, false);
            int maximum = existing.Max(entry => entry.KeePassSortOrder!.Value);
            return maximum == int.MaxValue
                ? new EntrySortOrderReservation(null, true)
                : new EntrySortOrderReservation(maximum + 1, false);
        }
        finally { foreach (PwEntry entry in existing) entry.ClearSecrets(); }
    }

    private static int? NextAuthenticatedEntrySortOrder(SqliteConnection c, SqliteTransaction tx,
        CryptoEngine crypto, VaultMetadata metadata, Guid groupId)
    {
        EntrySortOrderReservation reservation = ReadAuthenticatedEntrySortOrderReservation(c, tx, crypto, metadata, groupId);
        if (reservation.Exhausted) throw new OverflowException("No further KeePass entry sort order is available for this group.");
        return reservation.Next;
    }

    private static EntrySortOrderReservation AdvanceEntrySortOrderReservation(
        EntrySortOrderReservation reservation, int explicitOrder)
    {
        if (reservation.Exhausted || reservation.Next is not int next || explicitOrder < next)
            return reservation;
        return explicitOrder == int.MaxValue
            ? new EntrySortOrderReservation(null, true)
            : new EntrySortOrderReservation(explicitOrder + 1, false);
    }
    private static void Upsert(SqliteConnection c, SqliteTransaction tx, string table, string parentColumn, Guid id, Guid? parent, long expected, byte[] payload)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = expected == 0 ? $"INSERT INTO {table}(id,{parentColumn},revision,payload) VALUES($id,$parent,1,$payload)" :
            $"UPDATE {table} SET {parentColumn}=$parent,revision=$next,payload=$payload WHERE id=$id AND revision=$expected";
        cmd.Parameters.AddWithValue("$id", id.ToString()); cmd.Parameters.AddWithValue("$parent", parent?.ToString() ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$payload", payload); cmd.Parameters.AddWithValue("$expected", expected); cmd.Parameters.AddWithValue("$next", expected + 1);
        if (cmd.ExecuteNonQuery() != 1) throw new VaultConflictException("Record modificato in un'altra sessione. Aggiornare e riprovare.");
    }
    public Task SaveGroupAsync(PwGroup group, CryptoEngine crypto, bool preserveUpdatedAt = false) => SaveGroupsBatchAsync([group], crypto, preserveUpdatedAt);
    public async Task SaveGroupsBatchAsync(IEnumerable<PwGroup> groups, CryptoEngine crypto, bool preserveUpdatedAt = false)
    {
        CheckCrypto(crypto); var list = groups.ToList();
        await WriteAsync((c, tx, key, m) =>
        {
            var existing = ReadGroups(c, tx, key, m).ToDictionary(group => group.Id);
            List<PwGroup>? all = null;
            try
            {
                foreach (var group in list)
                {
                    if (existing.TryGetValue(group.Id, out var previous) && previous.IsRecycleBin &&
                        (group.Id != m.RecycleBinGroupId || group.ParentId != previous.ParentId) ||
                        group.ParentId is Guid parent && existing.GetValueOrDefault(parent)?.IsRecycleBin == true &&
                        group.Id != m.RecycleBinGroupId)
                        throw new VaultConflictException("Use the recycle bin operations to change recycled folders.");
                }
                foreach (var group in list) WriteGroup(c, tx, group, key, m, preserveUpdatedAt);
                all = ReadGroups(c, tx, key, m); ValidateTree(all, []);
                m.RootGroupId ??= all.FirstOrDefault(g => g.ParentId == null)?.Id;
                m.RecycleBinGroupId ??= list.FirstOrDefault(g => g.IsRecycleBin)?.Id;
                ValidateSystemGroups(all, m);
            }
            finally
            {
                foreach (PwGroup group in existing.Values) ClearGroupCustomData(group);
                if (all is not null) foreach (PwGroup group in all) ClearGroupCustomData(group);
            }
        }).ConfigureAwait(false);
        foreach (var g in list)
        {
            g.Revision++; g.IsRoot = g.Id == _metadata!.RootGroupId; g.IsRecycleBin = g.Id == _metadata.RecycleBinGroupId;
        }
    }
    public Task SaveEntryAsync(PwEntry entry, CryptoEngine crypto, bool encryptUsernameUrl = true) => SaveEntriesBatchAsync([entry], crypto, encryptUsernameUrl);
    public async Task SaveEntriesBatchAsync(IEnumerable<PwEntry> entries, CryptoEngine crypto, bool encryptUsernameUrl = true)
    {
        CheckCrypto(crypto); var list = entries.ToList();
        if (list.Count > 100000) throw new InvalidDataException("Troppe voci in una singola operazione.");
        var retainedHistory = new List<(PwEntry Entry, HashSet<Guid> HistoryIds)>(list.Count);
        var stagedSortOrders = new List<(PwEntry Entry, int SortOrder)>();
        await WriteAsync((c, tx, key, m) =>
        {
            var nextEntryOrderByGroup = new Dictionary<Guid, EntrySortOrderReservation>();
            foreach (var entry in list)
            {
                if (entry.Revision == 0 && entry.KeePassSortOrder == null)
                {
                    if (!nextEntryOrderByGroup.TryGetValue(entry.GroupId, out EntrySortOrderReservation reservation))
                    {
                        reservation = ReadAuthenticatedEntrySortOrderReservation(c, tx, key, m, entry.GroupId);
                        nextEntryOrderByGroup.Add(entry.GroupId, reservation);
                    }
                    if (reservation.Exhausted)
                        throw new OverflowException("No further KeePass entry sort order is available for this group.");

                    int? next = reservation.Next;
                    if (next.HasValue)
                    {
                        stagedSortOrders.Add((entry, next.Value));
                        reservation = next.Value == int.MaxValue
                            ? new EntrySortOrderReservation(null, true)
                            : new EntrySortOrderReservation(next.Value + 1, false);
                        nextEntryOrderByGroup[entry.GroupId] = reservation;
                    }
                    retainedHistory.Add((entry, WriteEntry(c, tx, entry, key, m,
                        assignSortOrderIfMissing: false, stagedSortOrder: next)));
                }
                else
                {
                    retainedHistory.Add((entry, WriteEntry(c, tx, entry, key, m)));
                    if (nextEntryOrderByGroup.TryGetValue(entry.GroupId, out EntrySortOrderReservation reservation))
                    {
                        reservation = entry.KeePassSortOrder is int explicitOrder
                            ? AdvanceEntrySortOrderReservation(reservation, explicitOrder)
                            : new EntrySortOrderReservation(null, false);
                        nextEntryOrderByGroup[entry.GroupId] = reservation;
                    }
                }
            }
        }, afterCommit: () =>
        {
            foreach (var (entry, sortOrder) in stagedSortOrders)
                entry.KeePassSortOrder = sortOrder;
            foreach (var (entry, historyIds) in retainedHistory)
            {
                foreach (PwEntryHistory history in entry.History.Where(history => !historyIds.Contains(history.Id)).ToArray())
                {
                    history.ClearSensitiveValues();
                    entry.History.Remove(history);
                }
            }
            foreach (var entry in list)
            {
                entry.Revision++; entry.UpdatedAt = DateTime.UtcNow;
            }
        }).ConfigureAwait(false);
    }

    private static void ClearCustomDataValues(IDictionary<string, string> values)
    {
        foreach (string key in values.Keys.ToArray()) values[key] = string.Empty;
        values.Clear();
    }

    private static void ClearGroupCustomData(PwGroup group)
    {
        group.Notes = group.Tags = string.Empty;
        ClearCustomDataValues(group.CustomData);
    }

    private static Dictionary<string, DateTime>? ReconcileCustomDataModificationTimes(
        IReadOnlyDictionary<string, string> currentValues,
        IReadOnlyDictionary<string, DateTime>? currentModificationTimes,
        IReadOnlyDictionary<string, string> previousValues,
        IReadOnlyDictionary<string, DateTime>? previousModificationTimes)
    {
        var result = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        DateTime changedAt = DateTime.UtcNow;
        foreach (var (key, value) in currentValues)
        {
            if (previousValues.TryGetValue(key, out string? previousValue) &&
                string.Equals(value, previousValue, StringComparison.Ordinal))
            {
                if (previousModificationTimes?.TryGetValue(key, out DateTime previousTime) == true)
                    result.Add(key, previousTime);
                else if (currentModificationTimes?.TryGetValue(key, out DateTime suppliedTime) == true)
                    result.Add(key, suppliedTime);
            }
            else result.Add(key, changedAt);
        }
        return result.Count == 0 ? null : result;
    }

    private static Dictionary<string, DateTime>? CopyCustomDataModificationTimes(
        IReadOnlyDictionary<string, DateTime>? modificationTimes) =>
        modificationTimes is { Count: > 0 }
            ? new Dictionary<string, DateTime>(modificationTimes, StringComparer.Ordinal)
            : null;

    public async Task<HistoryMaintenanceResult> DeleteHistoryOlderThanDaysAsync(int days, CryptoEngine crypto,
        CancellationToken cancellationToken = default, IProgress<HistoryMaintenanceProgress>? progress = null)
    {
        CheckCrypto(crypto);
        if (days is < 0 or > 365_000)
            throw new ArgumentOutOfRangeException(nameof(days), "Il numero di giorni deve essere compreso tra 0 e 365000.");

        DateTime cutoffUtc = DateTime.UtcNow.AddDays(-days);
        HistoryMaintenanceResult? result = null;
        await WriteAsync((connection, transaction, key, metadata) =>
        {
            using var countCommand = connection.CreateCommand();
            countCommand.Transaction = transaction;
            countCommand.CommandText = "SELECT COUNT(*) FROM sp_entries";
            int totalEntries = Convert.ToInt32(countCommand.ExecuteScalar(), CultureInfo.InvariantCulture);
            int scanned = 0, changed = 0, removed = 0;
            string afterId = string.Empty;
            progress?.Report(new HistoryMaintenanceProgress(0, totalEntries));

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rows = new List<HistoryMaintenanceRow>(32);
                try
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = "SELECT id,group_id,revision,payload FROM sp_entries WHERE id>$after ORDER BY id LIMIT 32";
                        command.Parameters.AddWithValue("$after", afterId);
                        using var reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            string idText = reader.GetString(0);
                            var payload = (byte[])reader[3];
                            rows.Add(new HistoryMaintenanceRow(idText, Guid.Parse(idText), Guid.Parse(reader.GetString(1)),
                                reader.GetInt64(2), (byte[])payload.Clone()));
                        }
                    }
                    if (rows.Count == 0) break;
                    afterId = rows[^1].IdText;
                    foreach (HistoryMaintenanceRow row in rows)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        byte[] plain = key.DecryptBytes(row.Payload, Context(metadata, "entries", row.Id, row.GroupId, row.Revision));
                        PwEntry? entry = null;
                        try
                        {
                            entry = JsonSerializer.Deserialize<PwEntry>(plain, EntrySerialization.Options)
                                ?? throw new InvalidDataException("Voce vuota durante la manutenzione della cronologia.");
                            if (entry.Id != row.Id || entry.GroupId != row.GroupId || entry.Revision != row.Revision)
                                throw new InvalidDataException("Identità della voce non valida durante la manutenzione della cronologia.");

                            PwEntryHistory[] oldHistory = entry.History
                                .Where(history => NormalizeHistoryTimestampUtc(history.SavedAt) < cutoffUtc).ToArray();
                            if (oldHistory.Length > 0)
                            {
                                foreach (PwEntryHistory history in oldHistory)
                                {
                                    history.ClearSensitiveValues();
                                    entry.History.Remove(history);
                                }
                                if (row.Revision == long.MaxValue)
                                    throw new InvalidDataException("La revisione della voce ha raggiunto il limite supportato.");

                                long nextRevision = row.Revision + 1;
                                entry.Revision = nextRevision;
                                entry.UpdatedAt = DateTime.UtcNow;
                                byte[] updatedPlain = JsonSerializer.SerializeToUtf8Bytes(entry, EntrySerialization.Options);
                                try
                                {
                                    if (updatedPlain.Length > 64 * 1024 * 1024 - 28)
                                        throw new InvalidDataException("La voce supera il limite di 64 MiB durante la manutenzione.");
                                    byte[] encrypted = key.EncryptBytes(updatedPlain,
                                        Context(metadata, "entries", row.Id, row.GroupId, nextRevision));
                                    try { Upsert(connection, transaction, "sp_entries", "group_id", row.Id, row.GroupId, row.Revision, encrypted); }
                                    finally { CryptographicOperations.ZeroMemory(encrypted); }
                                }
                                finally { CryptographicOperations.ZeroMemory(updatedPlain); }
                                changed++;
                                removed = checked(removed + oldHistory.Length);
                            }
                        }
                        finally
                        {
                            entry?.ClearSecrets();
                            CryptographicOperations.ZeroMemory(plain);
                            CryptographicOperations.ZeroMemory(row.Payload);
                        }

                        scanned++;
                        if (scanned % 50 == 0 || scanned == totalEntries)
                            progress?.Report(new HistoryMaintenanceProgress(scanned, totalEntries));
                    }
                }
                finally { foreach (HistoryMaintenanceRow row in rows) CryptographicOperations.ZeroMemory(row.Payload); }
            }
            result = new HistoryMaintenanceResult(days, cutoffUtc, scanned, changed, removed);
        }, cancellationToken, preservedBackupPurpose: "pre-history-maintenance").ConfigureAwait(false);

        return result ?? throw new InvalidOperationException("Il risultato della manutenzione non è disponibile.");
    }

    private static DateTime NormalizeHistoryTimestampUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private sealed record HistoryMaintenanceRow(string IdText, Guid Id, Guid GroupId, long Revision, byte[] Payload);

    public Task DeleteEntryAsync(Guid entryId) => DeleteEntriesBatchAsync([entryId]);

    // UI confirmations refer to specific revisions. A later edit must not be deleted silently.
    public Task DeleteEntryAsync(Guid entryId, long expectedRevision) =>
        DeleteEntriesBatchAsync(new Dictionary<Guid, long> { [entryId] = expectedRevision });

    public Task DeleteEntriesBatchAsync(IReadOnlyDictionary<Guid, long> expectedRevisions)
    {
        var revisions = expectedRevisions.ToArray();
        return WriteAsync((c, tx, key, m) =>
        {
            foreach (var (id, revision) in revisions)
            {
                using var command = c.CreateCommand(); command.Transaction = tx;
                command.CommandText = "DELETE FROM sp_entries WHERE id=$id AND revision=$revision";
                command.Parameters.AddWithValue("$id", id.ToString());
                command.Parameters.AddWithValue("$revision", revision);
                if (command.ExecuteNonQuery() != 1)
                    throw new VaultConflictException("Record modified in another session. Refresh before retrying.");
            }
            ClearNavigationReferences(c, tx, key, m, [], revisions.Select(pair => pair.Key).ToHashSet());
        }, preservedBackupPurpose: "pre-delete");
    }
    public Task DeleteEntriesBatchAsync(IEnumerable<Guid> entryIds)
    {
        var ids = entryIds.ToList();
        return WriteAsync((c, tx, key, m) =>
        {
            foreach (var id in ids) Execute(c, tx, "DELETE FROM sp_entries WHERE id=$id", ("$id", id.ToString()));
            ClearNavigationReferences(c, tx, key, m, [], ids.ToHashSet());
        }, preservedBackupPurpose: "pre-delete");
    }
    public Task DeleteGroupAsync(Guid groupId) => WriteAsync((c, tx, key, m) =>
    {
        if (groupId == m.RootGroupId || groupId == m.RecycleBinGroupId) throw new InvalidOperationException("Gruppo di sistema protetto.");
        var all = ReadGroups(c, tx, key, m); var ids = new HashSet<Guid> { groupId }; bool added;
        do { added = false; foreach (var g in all) if (g.ParentId.HasValue && ids.Contains(g.ParentId.Value)) added |= ids.Add(g.Id); } while (added);
        var entries = EntryIdentities(c, tx, ids).Select(entry => entry.Id).ToHashSet();
        foreach (var id in ids) Execute(c, tx, "DELETE FROM sp_entries WHERE group_id=$id", ("$id", id.ToString()));
        foreach (var id in ids) Execute(c, tx, "DELETE FROM sp_groups WHERE id=$id", ("$id", id.ToString()));
        ClearNavigationReferences(c, tx, key, m, ids, entries);
    }, preservedBackupPurpose: "pre-delete-group");
    public Task ChangeMasterKeyAsync(CryptoEngine oldCrypto, CryptoEngine newCrypto, string salt, int iterations, int memoryKb, int parallelism, bool encryptUsernameUrl, bool usesKeyFile = false) =>
        RotateMasterKeyAsync(oldCrypto, newCrypto, salt, iterations, memoryKb, parallelism, usesKeyFile);

    internal async Task<VaultMetadata> RotateMasterKeyAsync(CryptoEngine oldCrypto, CryptoEngine newCrypto, string salt,
        int iterations, int memoryKb, int parallelism, bool usesKeyFile, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckCrypto(oldCrypto); CryptoEngine.ValidateKdf(Convert.FromBase64String(salt), iterations, memoryKb, parallelism);
        VaultMetadata? updated = null;
        await WriteAsync((c, tx, key, m) =>
        {
            if (!ReferenceEquals(key, oldCrypto)) throw new VaultConflictException("The vault credential has already changed.");
            string defaultUserName = string.IsNullOrEmpty(m.DefaultUserNameProtected)
                ? string.Empty
                : key.DecryptString(m.DefaultUserNameProtected, DefaultUserNameContext(m));
            string description = string.IsNullOrEmpty(m.DescriptionProtected)
                ? string.Empty
                : key.DecryptString(m.DescriptionProtected, DescriptionContext(m));
            var customIcons = DecryptCustomIcons(m, key);
            var groups = ReadGroups(c, tx, key, m); var entries = EntryIdentities(c, tx);
            var originalMetadata = JsonSerializer.Deserialize<VaultMetadata>(JsonSerializer.Serialize(m))!;
            CreateSnapshot(PreservedBackupPath("pre-rekey"));
            PwGroup rootGroup = groups.Single(group => group.Id == m.RootGroupId);
            ReencryptMergeAuditRecords(rootGroup, m, key, newCrypto);
            m.SaltBase64 = salt; m.KdfIterations = iterations; m.KdfMemoryKb = memoryKb; m.KdfParallelism = parallelism;
            m.KeePassMasterKeyChanged = DateTime.UtcNow;
            m.KeePassMasterKeyChangeForceOnce = false;
            m.VerificationCanary = newCrypto.GenerateCanaryToken(); m.KeyEpoch = Guid.NewGuid(); m.UsesKeyFile = newCrypto.DerivedWithKeyFile ?? usesKeyFile; m.EncryptUsernameUrl = true;
            m.DefaultUserNameProtected = defaultUserName.Length == 0
                ? string.Empty
                : newCrypto.EncryptString(defaultUserName, DefaultUserNameContext(m));
            m.DescriptionProtected = description.Length == 0
                ? null
                : newCrypto.EncryptString(description, DescriptionContext(m));
            m.CustomIconsProtected = EncryptCustomIcons(customIcons, newCrypto, m);
            m.CustomIcons.AddRange(customIcons.Select(icon => icon.DeepClone()));
            foreach (var icon in customIcons) icon.Clear();
            foreach (var group in groups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteGroup(c, tx, group, newCrypto, m);
            }
            foreach (var (id, _) in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = ReadEntries(c, tx, key, originalMetadata, entryId: id, cancellationToken: cancellationToken).Single();
                try { WriteEntry(c, tx, entry, newCrypto, m); }
                finally { entry.ClearSecrets(); }
            }
            _crypto = newCrypto;
            updated = m;
        }, cancellationToken).ConfigureAwait(false);
        return updated!;
    }
    public Task VacuumAsync() => Task.CompletedTask;
    public void Dispose()
    {
        CloseAsync().GetAwaiter().GetResult();
    }
    public async Task CloseAsync()
    {
        _locked = true; _crypto?.Dispose();
        await _gate.WaitAsync().ConfigureAwait(false);
        try { _crypto?.Dispose(); _crypto = null; _lease?.Dispose(); _lease = null; }
        finally { _gate.Release(); }
    }
}
