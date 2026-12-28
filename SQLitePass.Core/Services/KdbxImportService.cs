using System.Security.Cryptography;
using DgNet.Keepass;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using KdbxDatabase = DgNet.Keepass.Database;
using KdbxEntry = DgNet.Keepass.Entry;
using KdbxGroup = DgNet.Keepass.Group;
using KdbxCustomIcon = DgNet.Keepass.CustomIcon;

namespace SQLitePass.Core.Services;

/// <summary>Reads bounded KDBX 3/4 files and imports them only into a new SQLitePass vault.</summary>
public static class KdbxImportService
{
    private const long MaximumSourceBytes = 128L * 1024 * 1024;
    private const int MaximumKeyFileBytes = 4 * 1024 * 1024;
    private const int MaximumArgon2MemoryKib = 512 * 1024;
    private const int MaximumArgon2Iterations = 10;
    private const int MaximumArgon2Parallelism = 16;
    private const ulong MaximumAesKdfRounds = 20_000_000;
    private const int MaximumEntries = 100_000;
    private const int MaximumGroups = 10_000;
    private const int MaximumDepth = 63;

    public static Task<KdbxImportPlan> ReadAsync(string sourcePath, string sourcePassword, string? sourceKeyFilePath = null,
        CancellationToken cancellationToken = default)
    {
        if (sourcePassword == null) throw new ArgumentNullException(nameof(sourcePassword));
        return Task.Run(() => Read(sourcePath, sourcePassword, sourceKeyFilePath, cancellationToken, false), cancellationToken);
    }

    public static Task<KdbxImportPlan> ReadRecoveryAsync(string sourcePath, string sourcePassword, string? sourceKeyFilePath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourcePassword);
        return Task.Run(() => Read(sourcePath, sourcePassword, sourceKeyFilePath, cancellationToken, true), cancellationToken);
    }

    public static async Task<(VaultSession Session, KdbxImportReport Report)> CreateNewVaultAsync(KdbxImportPlan plan,
        string destinationPath, MasterKey destinationMasterKey, AppSettings settings, string generalGroupName,
        string recycleBinName, CancellationToken cancellationToken = default,
        IProgress<VaultImportProgress>? progress = null, KdfParameters? kdfParameters = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(destinationMasterKey);
        ArgumentNullException.ThrowIfNull(settings);
        if (plan.Report.EntriesImported is < 0 or > MaximumEntries || plan.Report.GroupsImported is < 0 or > MaximumGroups ||
            plan.Report.EntriesImported == 0 && plan.Groups.Count == 0 &&
            !HasGroupData(plan.RootGroup) && !HasGroupData(plan.RecycleBinGroup) &&
            plan.MetadataCustomData.Count == 0 && plan.RecycleBinEntries.Count == 0 &&
            plan.DeletedObjects.Count == 0)
            throw new InvalidDataException("Il database KeePass non contiene voci o gruppi attivi importabili o supera i limiti supportati.");

        string destination = Path.GetFullPath(destinationPath);
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("Il file di destinazione esiste già e non verrà sovrascritto.");

        string parent = Path.GetDirectoryName(destination) ?? throw new ArgumentException("Percorso di destinazione non valido.", nameof(destinationPath));
        Directory.CreateDirectory(parent);
        cancellationToken.ThrowIfCancellationRequested();

        string stagingDirectory = Path.Combine(parent, $".{Path.GetFileName(destination)}.import-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);
        string stagingPath = Path.Combine(stagingDirectory, Path.GetFileName(destination));
        VaultSession? staging = null;
        bool published = false;
        byte[]? publishedHash = null;

        try
        {
            // Backups are configured only after the completed vault has been atomically published.
            var stagingSettings = new AppSettings { EnableDualFileBackup = false };
            staging = await VaultSession.CreateAsync(stagingPath, destinationMasterKey, stagingSettings,
                generalGroupName, recycleBinName, cancellationToken, kdfParameters).ConfigureAwait(false);
            await staging.Storage.SaveHistoryRetentionAsync(plan.HistoryMaxItems, plan.HistoryMaxSize,
                staging.Crypto, cancellationToken, initializeFromKeePass: true).ConfigureAwait(false);
            await staging.Storage.SaveDefaultUserNameAsync(plan.DefaultUserName, cancellationToken).ConfigureAwait(false);
            staging.Metadata.DefaultUserName = plan.DefaultUserName;
            await staging.Storage.SaveDescriptionAsync(plan.Description, cancellationToken).ConfigureAwait(false);
            staging.Metadata.Description = plan.Description;
            if (plan.CustomIcons.Count > 0)
            {
                await staging.Storage.SaveCustomIconsAsync(plan.CustomIcons, cancellationToken).ConfigureAwait(false);
                staging.Metadata.CustomIcons.AddRange(plan.CustomIcons.Select(icon => icon.DeepClone()));
            }
            if (plan.DatabaseName.Length != 0)
            {
                await staging.Storage.SaveVaultNameAsync(plan.DatabaseName, cancellationToken).ConfigureAwait(false);
                staging.Metadata.VaultName = plan.DatabaseName;
            }
            await staging.Storage.SaveKeePassMemoryProtectionAsync(plan.MemoryProtection, cancellationToken).ConfigureAwait(false);
            staging.Metadata.KeePassMemoryProtection = plan.MemoryProtection;
            await staging.Storage.SaveKeePassDatabaseProvenanceAsync(plan.Generator, plan.MasterKeyChanged,
                plan.MasterKeyChangeRec, cancellationToken, plan.MasterKeyChangeForce,
                plan.DefaultUserNameChanged, plan.RecycleBinChanged, plan.EntryTemplatesGroupChanged,
                plan.MaintenanceHistoryDays, plan.DatabaseColor, plan.DatabaseNameChanged,
                plan.DatabaseDescriptionChanged, plan.SettingsChanged, plan.MetadataCustomData,
                plan.DeletedObjects, plan.PublicCustomData, plan.HeaderComment, plan.MasterKeyChangeForceOnce,
                plan.MetadataCustomDataModificationTimes).ConfigureAwait(false);
            staging.Metadata.KeePassGenerator = plan.Generator;
            staging.Metadata.KeePassMaintenanceHistoryDays = plan.MaintenanceHistoryDays;
            staging.Metadata.KeePassDatabaseColor = plan.DatabaseColor;
            staging.Metadata.KeePassDatabaseNameChanged = plan.DatabaseNameChanged;
            staging.Metadata.KeePassDatabaseDescriptionChanged = plan.DatabaseDescriptionChanged;
            staging.Metadata.KeePassSettingsChanged = plan.SettingsChanged;
            staging.Metadata.KeePassMasterKeyChanged = plan.MasterKeyChanged;
            staging.Metadata.KeePassMasterKeyChangeRec = plan.MasterKeyChangeRec;
            staging.Metadata.KeePassMasterKeyChangeForce = plan.MasterKeyChangeForce;
            staging.Metadata.KeePassMasterKeyChangeForceOnce = plan.MasterKeyChangeForceOnce;
            staging.Metadata.KeePassDefaultUserNameChanged = plan.DefaultUserNameChanged;
            staging.Metadata.KeePassRecycleBinChanged = plan.RecycleBinChanged;
            staging.Metadata.KeePassEntryTemplatesGroupChanged = plan.EntryTemplatesGroupChanged;
            staging.Metadata.KeePassCustomDataModificationTimes = plan.MetadataCustomDataModificationTimes.Count > 0
                ? new Dictionary<string, DateTime>(plan.MetadataCustomDataModificationTimes, StringComparer.Ordinal) : null;
            staging.Metadata.KeePassDeletedObjects = plan.DeletedObjects
                .Select(item => new KeePassDeletedObject { Uuid = item.Uuid, DeletedAt = item.DeletedAt }).ToList();
            await staging.Storage.SaveKeePassRecycleBinEnabledAsync(plan.RecycleBinEnabled, cancellationToken).ConfigureAwait(false);
            staging.Metadata.KeePassRecycleBinEnabled = plan.RecycleBinEnabled;
            var groups = await staging.Storage.LoadAllGroupsAsync(staging.Crypto).ConfigureAwait(false);
            Guid rootId = staging.Metadata.RootGroupId ?? throw new InvalidDataException("Il vault temporaneo non ha un gruppo principale.");
            var targets = groups.Where(group => group.ParentId == rootId &&
                group.Name.Equals(generalGroupName, StringComparison.OrdinalIgnoreCase) && !group.IsRecycleBin).ToArray();
            if (targets.Length != 1) throw new InvalidDataException("Il vault temporaneo non contiene un gruppo di importazione univoco.");

            // Keep the new vault's system identities, localized names and revisions.
            var systemGroups = new List<PwGroup> { groups.Single(group => group.Id == rootId) };
            try
            {
                ApplySystemGroup(plan.RootGroup, systemGroups[0]);
                if (staging.Metadata.RecycleBinGroupId is Guid binId && plan.RecycleBinKeePassUuid.HasValue)
                {
                    var bin = groups.Single(group => group.Id == binId);
                    systemGroups.Add(bin);
                    if (plan.RecycleBinGroup is { } sourceBin) ApplySystemGroup(sourceBin, bin);
                    else bin.KeePassUuid = plan.RecycleBinKeePassUuid;
                }
                await staging.Storage.SaveGroupsBatchAsync(systemGroups, staging.Crypto, preserveUpdatedAt: true).ConfigureAwait(false);
            }
            finally
            {
                foreach (var group in systemGroups)
                {
                    group.ClearNotes();
                    group.Tags = string.Empty;
                    group.CustomData.Clear();
                    group.DefaultAutoTypeSequence = null;
                }
            }

            // Root entries belong to the root, while ordinary source paths retain the
            // existing import container. Keep source UUID maps from every transaction.
            var entryIds = new Dictionary<Guid, Guid>();
            void AddEntryIds(VaultImportResult? result)
            {
                if (result?.SourceEntryIds != null)
                    foreach (var (sourceId, id) in result.SourceEntryIds) entryIds.Add(sourceId, id);
            }
            var rootEntries = plan.Entries.Where(entry => entry.SourceGroupSegments?.Count == 0).ToArray();
            var groupedEntries = plan.Entries.Where(entry => entry.SourceGroupSegments?.Count > 0).ToArray();
            if (rootEntries.Length > 0)
                AddEntryIds(await staging.Storage.ImportEntriesAsync(rootEntries, rootId, staging.Crypto,
                    cancellationToken, progress).ConfigureAwait(false));
            if (groupedEntries.Length > 0 || plan.Groups.Count > 0)
                AddEntryIds(await staging.Storage.ImportEntriesAsync(groupedEntries, targets[0].Id, staging.Crypto,
                    cancellationToken, progress, sourceGroups: plan.Groups, applyExistingGroupNotes: true).ConfigureAwait(false));
            if (staging.Metadata.RecycleBinGroupId is Guid recycleId &&
                (plan.RecycleBinEntries.Count > 0 || plan.RecycleBinGroups.Count > 0))
                AddEntryIds(await staging.Storage.ImportEntriesAsync(plan.RecycleBinEntries, recycleId, staging.Crypto,
                    cancellationToken, progress, sourceGroups: plan.RecycleBinGroups,
                    allowRecycleBinTarget: true).ConfigureAwait(false));
            if (plan.TemplatesPath is { Count: > 0 } path)
            {
                var existing = await staging.Storage.LoadAllGroupsAsync(staging.Crypto).ConfigureAwait(false);
                var templateParent = targets[0];
                foreach (string segment in path)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var child = existing.SingleOrDefault(g => g.ParentId == templateParent.Id && g.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
                    if (child == null)
                    {
                        child = new PwGroup { Name = segment, ParentId = templateParent.Id };
                        await staging.Storage.SaveGroupAsync(child, staging.Crypto).ConfigureAwait(false);
                        existing.Add(child);
                    }
                    templateParent = child;
                }
                await staging.Storage.SetEntryTemplatesGroupAsync(templateParent.Id, templateParent.Revision, null, staging.Crypto).ConfigureAwait(false);
            }
            var importedNavigationGroups = await staging.Storage.LoadAllGroupsAsync(staging.Crypto).ConfigureAwait(false);
            Guid? ResolveGroup(Guid? sourceId) => sourceId.HasValue
                ? importedNavigationGroups.SingleOrDefault(group => group.KeePassUuid == sourceId)?.Id : null;
            Guid? lastSelectedGroupId = ResolveGroup(plan.LastSelectedGroupUuid);
            Guid? lastTopVisibleGroupId = ResolveGroup(plan.LastTopVisibleGroupUuid);
            if (plan.LastSelectedGroupUuid.HasValue && !lastSelectedGroupId.HasValue)
                throw new InvalidDataException("Il gruppo KeePass selezionato non è stato importato in modo univoco.");
            if (plan.LastTopVisibleGroupUuid.HasValue && !lastTopVisibleGroupId.HasValue)
                throw new InvalidDataException("Il gruppo KeePass visibile non è stato importato in modo univoco.");
            Guid? ResolveEntry(Guid? sourceId) => sourceId.HasValue && entryIds.TryGetValue(sourceId.Value, out Guid id) ? id : null;
            Guid? lastSelectedEntryId = ResolveEntry(plan.LastSelectedEntryUuid);
            Guid? lastTopVisibleEntryId = ResolveEntry(plan.LastTopVisibleEntryUuid);
            var systemNavigation = new List<PwGroup>();
            foreach (var (source, id) in new[] { (plan.RootGroup, (Guid?)rootId),
                (plan.RecycleBinGroup, staging.Metadata.RecycleBinGroupId) })
            {
                if (source?.LastTopVisibleEntrySourceKeePassUuid is not Guid sourceEntry || !id.HasValue) continue;
                if (!entryIds.TryGetValue(sourceEntry, out Guid entryId))
                    throw new InvalidDataException("La voce visibile del gruppo di sistema non è stata importata.");
                var group = importedNavigationGroups.Single(item => item.Id == id.Value);
                group.KeePassLastTopVisibleEntryId = entryId;
                systemNavigation.Add(group);
            }
            if (systemNavigation.Count > 0)
                await staging.Storage.SaveGroupsBatchAsync(systemNavigation, staging.Crypto, preserveUpdatedAt: true).ConfigureAwait(false);
            if (plan.LastSelectedEntryUuid.HasValue && !lastSelectedEntryId.HasValue)
                throw new InvalidDataException("La voce KeePass selezionata non è stata importata in modo univoco.");
            if (plan.LastTopVisibleEntryUuid.HasValue && !lastTopVisibleEntryId.HasValue)
                throw new InvalidDataException("La voce KeePass visibile non è stata importata in modo univoco.");
            if (lastSelectedGroupId.HasValue || lastTopVisibleGroupId.HasValue)
            {
                await staging.Storage.SaveKeePassNavigationAsync(lastSelectedGroupId, lastTopVisibleGroupId,
                    cancellationToken).ConfigureAwait(false);
                staging.Metadata.KeePassLastSelectedGroupId = lastSelectedGroupId;
                staging.Metadata.KeePassLastTopVisibleGroupId = lastTopVisibleGroupId;
            }
            if (lastSelectedEntryId.HasValue || lastTopVisibleEntryId.HasValue)
            {
                await staging.Storage.SaveKeePassEntryNavigationAsync(lastSelectedEntryId, lastTopVisibleEntryId,
                    cancellationToken).ConfigureAwait(false);
                staging.Metadata.KeePassLastSelectedEntryId = lastSelectedEntryId;
                staging.Metadata.KeePassLastTopVisibleEntryId = lastTopVisibleEntryId;
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!await staging.Storage.CheckDatabaseIntegrityAsync().ConfigureAwait(false))
                throw new InvalidDataException("Il vault SQLitePass temporaneo non ha superato il controllo d’integrità.");

            await staging.DisposeAsync().ConfigureAwait(false);
            staging = null;
            RemoveStagingSidecars(stagingDirectory, stagingPath);

            // This same-volume move is the only operation that makes the destination visible.
            publishedHash = await HashFileAsync(stagingPath, cancellationToken).ConfigureAwait(false);
            File.Move(stagingPath, destination, overwrite: false);
            published = true;

            // The database is complete at this point. Opening it is not cancellable so a late
            // cancellation cannot leave a successfully imported vault reported as rolled back.
            var finalSession = await VaultSession.OpenAsync(destination, destinationMasterKey, settings,
                () => Task.FromResult(true), CancellationToken.None).ConfigureAwait(false)
                ?? throw new InvalidDataException("Non è stato possibile aprire il vault importato.");
            return (finalSession, plan.Report);
        }
        catch
        {
            if (staging != null) await staging.DisposeAsync().ConfigureAwait(false);
            if (published && publishedHash != null)
            {
                try
                {
                    if (File.Exists(destination))
                    {
                        byte[] currentHash = await HashFileAsync(destination, CancellationToken.None).ConfigureAwait(false);
                        try
                        {
                            if (CryptographicOperations.FixedTimeEquals(publishedHash, currentHash))
                                File.Delete(destination);
                        }
                        finally { CryptographicOperations.ZeroMemory(currentHash); }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
        finally
        {
            if (publishedHash != null) CryptographicOperations.ZeroMemory(publishedHash);
            try { if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static KdbxImportPlan Read(string sourcePath, string sourcePassword, string? sourceKeyFilePath, CancellationToken token, bool recovery)
    {
        token.ThrowIfCancellationRequested();
        byte[]? keyFileBytes = ReadKeyFileSnapshot(sourceKeyFilePath);
        try
        {
        string fullSourcePath = Path.GetFullPath(sourcePath);
        using var sourceStream = new FileStream(fullSourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (sourceStream.Length < 16 || sourceStream.Length > MaximumSourceBytes)
            throw new InvalidDataException("Il file KDBX è vuoto, incompleto o supera il limite di importazione di 128 MiB.");
        ValidateKdbxHeader(sourceStream);
        token.ThrowIfCancellationRequested();
        if (sourcePassword.Length == 0 && keyFileBytes is null)
            throw new ArgumentException("Inserire la password KeePass o selezionare un file chiave.", nameof(sourcePassword));

        var compositeKey = new CompositeKey();
        if (sourcePassword.Length != 0) compositeKey.AddPassword(sourcePassword);
        if (keyFileBytes != null)
        {
            compositeKey.AddKeyFile(keyFileBytes);
            CryptographicOperations.ZeroMemory(keyFileBytes);
            keyFileBytes = null;
        }

        using var database = new KdbxDatabase(fullSourcePath, compositeKey);
        List<PwEntry> entries = [];
        List<PwEntry> recycleBinEntries = [];
        var importedGroups = new List<VaultImportGroup>();
        var recycleBinGroups = new List<VaultImportGroup>();
        var sourceGroupUuids = new HashSet<Guid>();
        var sourceEntryUuids = new HashSet<Guid>();
        PwCustomIcon[] customIcons = [];
        VaultImportGroup? rootGroup = null;
        VaultImportGroup? recycleBinGroup = null;
        var metadataCustomData = new Dictionary<string, string>(StringComparer.Ordinal);
        byte[]? publicCustomData = null;
        string? headerComment = null;
        sourceStream.Position = 0;
        try
        {
            var reader = new KdbxReader(database);
            bool recovered = false;
            if (recovery) recovered = reader.ReadForRecovery(sourceStream);
            else reader.ReadFrom(sourceStream);
            token.ThrowIfCancellationRequested();
            try { VaultMetadata.ValidateKeePassPublicCustomData(database.PublicCustomData); }
            catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I metadata PublicCustomData KDBX superano il limite supportato.", error); }
            try { VaultMetadata.ValidateKeePassHeaderComment(database.HeaderComment); }
            catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("Il commento header KDBX non è valido.", error); }
            if ((database.Metadata.DefaultUserName ?? string.Empty).Length > 1024)
                throw new InvalidDataException("Il nome utente predefinito KDBX supera 1024 unità UTF-16.");
            if ((database.Metadata.Description ?? string.Empty).Length > VaultMetadata.MaximumDescriptionLength)
                throw new InvalidDataException($"La descrizione KDBX supera {VaultMetadata.MaximumDescriptionLength} unità UTF-16.");
            if ((database.Metadata.Name ?? string.Empty).Length > VaultMetadata.MaximumVaultNameLength)
                throw new InvalidDataException($"Il nome del database KDBX supera {VaultMetadata.MaximumVaultNameLength} unità UTF-16.");
            int historyMaxItems = database.Metadata.HistoryMaxItems;
            long historyMaxSize = database.Metadata.HistoryMaxSize;
            try { VaultMetadata.ValidateHistoryRetention(historyMaxItems, historyMaxSize); }
            catch (ArgumentOutOfRangeException error)
            {
                throw new InvalidDataException("I limiti della cronologia KDBX non sono validi.", error);
            }
            try { VaultMetadata.ValidateKeePassDatabaseProvenance(database.Metadata.Generator, database.Metadata.MasterKeyChanged,
                database.Metadata.MasterKeyChangeRec, database.Metadata.MasterKeyChangeForce,
                database.Metadata.MaintenanceHistoryDays, database.Metadata.Color); }
            catch (ArgumentOutOfRangeException error)
            {
                throw new InvalidDataException("I metadata colore/manutenzione KDBX non sono validi.", error);
            }
            var unsupported = new Dictionary<string, int?>(StringComparer.Ordinal);
            if (recovered) unsupported["KdbxRecoveryPartial"] = null;
            if (database.Metadata.UnrepresentedPropertyCount > 0)
                unsupported["KdbxUnsupportedProperties"] = database.Metadata.UnrepresentedPropertyCount;
            var groupSegments = new List<string>();
            int groupCount = 0;
            Guid recycleBinId = database.Metadata.RecycleBinUuid;
            if (recycleBinId != Guid.Empty && recycleBinId == database.RootGroup.Uuid)
                throw new InvalidDataException("La radice KeePass non può essere il Cestino.");
            Guid templatesId = database.Metadata.EntryTemplatesGroupUuid;
            IReadOnlyList<string>? templatesPath = null;
            var groupDefaultSequences = new List<string?>();
            var groupAutoTypeRules = new List<bool?>();
            var groupSearchRules = new List<bool?>();
            var deletedObjects = database.Metadata.DeletedObjects
                .Select(item => new KeePassDeletedObject { Uuid = item.Uuid, DeletedAt = Utc(item.DeletionTime) }).ToList();
            try { VaultMetadata.ValidateKeePassDeletedObjects(deletedObjects); }
            catch (ArgumentException error) { throw new InvalidDataException("I tombstone DeletedObjects KDBX non sono validi.", error); }
            bool groupTagsSupported = database.Version >= new DgNet.Keepass.Version(4, 1);
            bool preservedGroupTags = false;
            bool preservedGroupNavigation = false;
            bool preservedGroupCustomData = false;
            bool preservedEntryCustomData = false;
            bool preservedPreviousParentGroup = false;
            bool preservedQualityCheck = false;
            bool preservedCustomDataModificationTimes = database.Metadata.CustomDataModificationTimes.Count > 0;
            KeePassCustomData.Validate(database.Metadata.CustomData, "KDBX metadata CustomData");
            KeePassCustomData.ValidateModificationTimes(database.Metadata.CustomData,
                database.Metadata.CustomDataModificationTimes, "KDBX metadata CustomData timestamps");
            bool preservedMetadataCustomData = database.Metadata.CustomData.Count > 0;
            customIcons = database.Metadata.CustomIcons.Select(ConvertCustomIcon).ToArray();
            PwCustomIcon.ValidateCollection(customIcons);
            var customIconIds = customIcons.Select(icon => icon.Uuid).ToHashSet();
            var sourceUuids = new HashSet<Guid>();
            bool preservedGroupBehaviorRules = false;
            bool preservedGroupAutoTypeDefaults = false;
            bool preservedGroupNotes = false;

            void AddUnsupported(string code, int? count)
            {
                if (count is <= 0) return;
                unsupported[code] = unsupported.TryGetValue(code, out var previous)
                    ? (previous.HasValue && count.HasValue ? previous.Value + count.Value : null)
                    : count;
            }

            void ReportEntryLosses(KdbxEntry entry)
            {
                AddUnsupported("KdbxUnsupportedHistoryBeyondLimit", Math.Max(0, entry.History.Count - 50));
                foreach (var revision in entry.History.TakeLast(50).Prepend(entry))
                {
                    preservedPreviousParentGroup |= revision.PreviousParentGroupUuid != Guid.Empty;
                    preservedQualityCheck |= revision.QualityCheck == false;
                    AddUnsupported("KdbxUnsupportedAttachmentDates", revision.Binaries.Count);
                    AddUnsupported("KdbxUnsupportedAutoTypeAssociations",
                        Math.Max(0, revision.AutoType.Associations.Count - AutoTypeWindowMatcher.MaximumAssociations));
                }
            }

            void RegisterSourceUuid(Guid uuid, string objectType)
            {
                if (uuid == Guid.Empty || !sourceUuids.Add(uuid))
                    throw new InvalidDataException($"Il database KeePass contiene un UUID {objectType} vuoto o duplicato.");
            }

            void Walk(KdbxGroup group, int depth, bool root, bool underRecycleBin, int sourceSortOrder)
            {
                token.ThrowIfCancellationRequested();
                RegisterSourceUuid(group.Uuid, "gruppo");
                sourceGroupUuids.Add(group.Uuid);
                if (!root && depth > MaximumDepth)
                    throw new InvalidDataException("La gerarchia KeePass supera i 63 livelli supportati.");
                bool inRecycleBin = underRecycleBin || (recycleBinId != Guid.Empty && group.Uuid == recycleBinId);
                if (inRecycleBin && !underRecycleBin && depth != 1)
                    throw new InvalidDataException("Il Cestino KeePass deve essere un figlio diretto della radice.");
                string groupNotes = group.Notes ?? string.Empty;
                string groupTags = groupTagsSupported ? group.Tags ?? string.Empty : string.Empty;
                if ((group.Tags ?? string.Empty).Length > PwGroup.MaximumTagsLength)
                    throw new InvalidDataException("I tag del gruppo KDBX superano 4096 caratteri.");
                if (groupTags.Any(char.IsControl))
                    throw new InvalidDataException("I tag del gruppo KDBX contengono caratteri di controllo.");
                if (group.LastTopVisibleEntryUuid != Guid.Empty &&
                    group.Entries.Count(entry => entry.Uuid == group.LastTopVisibleEntryUuid) != 1)
                    throw new InvalidDataException("La voce visibile del gruppo KeePass non è una voce figlia diretta univoca.");
                KeePassCustomData.Validate(group.CustomData, "KDBX group CustomData");
                preservedPreviousParentGroup |= group.PreviousParentGroupUuid != Guid.Empty;
                if (!groupTagsSupported && !string.IsNullOrEmpty(group.Tags))
                    AddUnsupported("KdbxUnsupportedFolderTags", 1);
                if (groupNotes.Length > PwGroup.MaximumNotesLength)
                    throw new InvalidDataException($"Le note del gruppo KDBX superano {PwGroup.MaximumNotesLength} unità UTF-16.");
                {
                    if (group.IconId is < 0 or > 68)
                        throw new InvalidDataException("Il gruppo KeePass contiene un indice icona non supportato.");
                    if (group.Times.UsageCount < 0)
                        throw new InvalidDataException("Il contatore di utilizzo del gruppo KeePass non può essere negativo.");
                    if (group.DefaultAutoTypeSequence.Length > 4096)
                        throw new InvalidDataException("La sequenza Auto-Type predefinita di un gruppo supera 4096 caratteri.");
                    preservedGroupAutoTypeDefaults |= !string.IsNullOrEmpty(group.DefaultAutoTypeSequence);
                    preservedGroupBehaviorRules |= group.EnableAutoType.HasValue || group.EnableSearching.HasValue;
                    preservedGroupNotes |= groupNotes.Length > 0;
                    preservedGroupTags |= groupTags.Length > 0;
                    preservedGroupCustomData |= group.CustomData.Count > 0;
                    ValidateCustomIconReference(group.CustomIconUuid, customIconIds);
                }

                VaultImportGroup ProjectGroup(string[] path, int? order = null, Guid? visibleEntry = null) =>
                    new(path, group.DefaultAutoTypeSequence, group.EnableAutoType, group.EnableSearching,
                        groupNotes, group.CustomIconUuid, UtcOrNull(group.Times.CreationTime),
                        UtcOrNull(group.Times.LastModificationTime), group.IconId, group.IsExpanded, groupTags,
                        UtcOrNull(group.Times.LastAccessTime), group.Times.Expires ? UtcOrNull(group.Times.ExpiryTime) : null,
                        group.Times.UsageCount, UtcOrNull(group.Times.LocationChanged), order, group.CustomData,
                        group.Uuid, visibleEntry, group.PreviousParentGroupUuid);

                if (group.Groups.Where(child => recycleBinId == Guid.Empty || child.Uuid != recycleBinId)
                    .GroupBy(child => child.Name, StringComparer.OrdinalIgnoreCase).Any(siblings => siblings.Count() > 1))
                    throw new InvalidDataException("Il database KeePass contiene cartelle omonime allo stesso livello che non possono essere importate senza unirle.");
                if (!root && (!inRecycleBin || underRecycleBin))
                {
                    if (++groupCount > MaximumGroups) throw new InvalidDataException("Il database KeePass supera il limite di 10.000 gruppi.");
                    if (string.IsNullOrWhiteSpace(group.Name) || group.Name.Length > 256)
                        throw new InvalidDataException("Il database KeePass contiene un nome di gruppo vuoto o superiore a 256 caratteri.");
                    preservedGroupNavigation |= group.LastTopVisibleEntryUuid != Guid.Empty;
                    groupSegments.Add(group.Name);
                    (inRecycleBin ? recycleBinGroups : importedGroups).Add(ProjectGroup(groupSegments.ToArray(), sourceSortOrder,
                        group.LastTopVisibleEntryUuid == Guid.Empty ? null : group.LastTopVisibleEntryUuid));
                    groupDefaultSequences.Add(group.DefaultAutoTypeSequence);
                    bool? inheritedAutoType = groupAutoTypeRules.Count == 0 ? database.RootGroup.EnableAutoType : groupAutoTypeRules[^1];
                    bool? inheritedSearching = groupSearchRules.Count == 0 ? database.RootGroup.EnableSearching : groupSearchRules[^1];
                    groupAutoTypeRules.Add(group.EnableAutoType ?? inheritedAutoType);
                    groupSearchRules.Add(group.EnableSearching ?? inheritedSearching);
                    if (!inRecycleBin && templatesId != Guid.Empty && group.Uuid == templatesId) templatesPath = groupSegments.ToArray();
                }

                if (root) rootGroup = ProjectGroup([], visibleEntry: group.LastTopVisibleEntryUuid == Guid.Empty ? null : group.LastTopVisibleEntryUuid);
                else if (inRecycleBin && !underRecycleBin)
                    recycleBinGroup = ProjectGroup([], visibleEntry: group.LastTopVisibleEntryUuid == Guid.Empty ? null : group.LastTopVisibleEntryUuid);

                foreach (var entry in group.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    RegisterSourceUuid(entry.Uuid, "voce");
                    sourceEntryUuids.Add(entry.Uuid);
                    preservedEntryCustomData |= entry.CustomData.Count > 0;
                    ReportEntryLosses(entry);
                    if (inRecycleBin)
                    {
                        if (entries.Count + recycleBinEntries.Count >= MaximumEntries)
                            throw new InvalidDataException("Il database KeePass supera il limite di 100.000 voci nel Cestino.");
                        PwEntry deleted = ConvertEntry(entry, groupSegments, groupDefaultSequences, groupAutoTypeRules, groupSearchRules, customIconIds);
                        ValidateCustomIconReference(entry.CustomIconUuid, customIconIds);
                        recycleBinEntries.Add(deleted);
                        continue;
                    }
                    if (entries.Count + recycleBinEntries.Count >= MaximumEntries)
                        throw new InvalidDataException("Il database KeePass supera il limite di 100.000 voci.");
                    PwEntry converted = ConvertEntry(entry, groupSegments, groupDefaultSequences, groupAutoTypeRules, groupSearchRules, customIconIds);
                    if (converted.AutoTypeEnabled)
                    {
                        try { AutoTypeService.ValidateSequence(converted); }
                        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or OverflowException)
                        {
                            converted.AutoTypeEnabled = false;
                            AddUnsupported("KdbxUnsupportedAutoTypeSequences", 1);
                        }
                    }
                    entries.Add(converted);
                    ValidateCustomIconReference(entry.CustomIconUuid, customIconIds);
                }

                foreach (var (child, childIndex) in group.Groups.Select((child, index) => (child, index)))
                {
                    int childDepth = root ? 1 : depth + 1;
                    Walk(child, childDepth, root: false, inRecycleBin, childIndex);
                }

                if (!root && (!inRecycleBin || underRecycleBin))
                {
                    groupSegments.RemoveAt(groupSegments.Count - 1);
                    groupDefaultSequences.RemoveAt(groupDefaultSequences.Count - 1);
                    groupAutoTypeRules.RemoveAt(groupAutoTypeRules.Count - 1);
                    groupSearchRules.RemoveAt(groupSearchRules.Count - 1);
                }
            }

            Walk(database.RootGroup, 0, root: true, underRecycleBin: false, sourceSortOrder: 0);
            Guid? lastSelectedEntryUuid = sourceEntryUuids.Contains(database.Metadata.LastSelectedEntryUuid)
                ? database.Metadata.LastSelectedEntryUuid : null;
            Guid? lastTopVisibleEntryUuid = sourceEntryUuids.Contains(database.Metadata.LastTopVisibleEntryUuid)
                ? database.Metadata.LastTopVisibleEntryUuid : null;
            if (database.Metadata.LastSelectedGroupUuid != Guid.Empty && !sourceGroupUuids.Contains(database.Metadata.LastSelectedGroupUuid))
                AddUnsupported("KdbxUnsupportedNavigationGroup", 1);
            if (database.Metadata.LastTopVisibleGroupUuid != Guid.Empty && !sourceGroupUuids.Contains(database.Metadata.LastTopVisibleGroupUuid))
                AddUnsupported("KdbxUnsupportedNavigationGroup", 1);
            if (database.Metadata.LastSelectedEntryUuid != Guid.Empty && lastSelectedEntryUuid == null)
                AddUnsupported("KdbxUnsupportedNavigationEntry", 1);
            if (database.Metadata.LastTopVisibleEntryUuid != Guid.Empty && lastTopVisibleEntryUuid == null)
                AddUnsupported("KdbxUnsupportedNavigationEntry", 1);
            int historyRetentionPruned = 0;
            foreach (PwEntry entry in entries.Concat(recycleBinEntries))
                historyRetentionPruned = checked(historyRetentionPruned + EntryHistoryRetention.CountPruned(
                    entry, historyMaxItems, historyMaxSize, useKeePassSize: true));
            if (historyRetentionPruned > 0)
                AddUnsupported("KdbxUnsupportedHistoryRetention", historyRetentionPruned);
            if (templatesId != Guid.Empty && templatesPath == null) AddUnsupported("KdbxUnsupportedTemplatesGroup", 1);
            if (rootGroup == null) throw new InvalidDataException("Radice KeePass mancante.");
            if (entries.Count == 0 && importedGroups.Count == 0 && !HasGroupData(rootGroup) &&
                !HasGroupData(recycleBinGroup) && !preservedMetadataCustomData && recycleBinEntries.Count == 0)
                throw new InvalidDataException("Il database KeePass non contiene voci o gruppi attivi da importare.");
            metadataCustomData = new Dictionary<string, string>(database.Metadata.CustomData, StringComparer.Ordinal);
            publicCustomData = database.PublicCustomData?.ToArray();
            headerComment = database.HeaderComment;
            ClearSourceSensitiveData(database);

            var unsupportedItems = unsupported.Select(pair => new KdbxUnsupportedData(pair.Key, pair.Value)).ToArray();
            var report = new KdbxImportReport(
                database.Version.ToString(),
                importedGroups.Count,
                entries.Count,
                0,
                new[]
                {
                    "KdbxPreservedActiveFolderHierarchy",
                    "KdbxPreservedStandardEntryFields",
                    "KdbxPreservedCustomFields",
                    "KdbxPreservedTagsIconsAndDates",
                    "KdbxPreservedAttachments",
                    "KdbxPreservedHistory",
                    "KdbxPreservedAutoType",
                    "KdbxPreservedKeePassUuids",
                    "KdbxPreservedDestinationEncryption"
                }
                    .Concat(templatesPath != null ? ["KdbxPreservedTemplatesGroup"] : Array.Empty<string>())
                    .Concat(preservedGroupAutoTypeDefaults ? ["KdbxPreservedGroupAutoTypeDefaults"] : Array.Empty<string>())
                    .Concat(preservedGroupBehaviorRules ? ["KdbxPreservedGroupBehaviorRules"] : Array.Empty<string>())
                    .Concat(preservedGroupNotes ? ["KdbxPreservedGroupNotes"] : Array.Empty<string>())
                    .Concat(preservedGroupTags ? ["KdbxPreservedGroupTags"] : Array.Empty<string>())
                    .Concat(preservedGroupNavigation ? ["KdbxPreservedGroupNavigation"] : Array.Empty<string>())
                    .Concat(preservedGroupCustomData ? ["KdbxPreservedGroupCustomData"] : Array.Empty<string>())
                    .Concat(preservedMetadataCustomData ? ["KdbxPreservedMetadataCustomData"] : Array.Empty<string>())
                    .Concat(preservedPreviousParentGroup ? ["KdbxPreservedPreviousParentGroup"] : Array.Empty<string>())
                    .Concat(preservedQualityCheck ? ["KdbxPreservedQualityCheck"] : Array.Empty<string>())
                    .Concat(preservedCustomDataModificationTimes ? ["KdbxPreservedCustomDataModificationTimes"] : Array.Empty<string>())
                    .Concat(deletedObjects.Count == 0 ? Array.Empty<string>() : ["KdbxPreservedDeletedObjects"])
                    .Concat(string.IsNullOrEmpty(database.Metadata.Name) ? Array.Empty<string>() : ["KdbxPreservedDatabaseName"])
                    .Concat(string.IsNullOrEmpty(database.Metadata.DefaultUserName) ? Array.Empty<string>() : ["KdbxPreservedDefaultUserName"])
                    .Concat(string.IsNullOrEmpty(database.Metadata.Description) ? Array.Empty<string>() : ["KdbxPreservedDatabaseDescription"])
                    .Concat(database.Metadata.MaintenanceHistoryDays == 365 ? Array.Empty<string>() : ["KdbxPreservedMaintenanceHistoryDays"])
                    .Concat(string.IsNullOrEmpty(database.Metadata.Color) ? Array.Empty<string>() : ["KdbxPreservedDatabaseColor"])
                    .Concat(database.Metadata.DatabaseNameChanged.HasValue ? ["KdbxPreservedDatabaseNameChanged"] : Array.Empty<string>())
                    .Concat(database.Metadata.DatabaseDescriptionChanged.HasValue ? ["KdbxPreservedDatabaseDescriptionChanged"] : Array.Empty<string>())
                    .Concat(database.Metadata.SettingsChanged.HasValue ? ["KdbxPreservedSettingsChanged"] : Array.Empty<string>())
                    .Concat(["KdbxPreservedRecycleBinEnabled"])
                    .Concat(recycleBinEntries.Count == 0 ? Array.Empty<string>() : ["KdbxPreservedRecycleBinEntries"])
                    .Concat(recycleBinGroups.Count == 0 ? Array.Empty<string>() : ["KdbxPreservedRecycleBinGroups"])
                    .Concat(sourceGroupUuids.Contains(database.Metadata.LastSelectedGroupUuid) ? ["KdbxPreservedLastSelectedGroup"] : Array.Empty<string>())
                    .Concat(sourceGroupUuids.Contains(database.Metadata.LastTopVisibleGroupUuid) ? ["KdbxPreservedLastTopVisibleGroup"] : Array.Empty<string>())
                    .Concat(lastSelectedEntryUuid != null ? ["KdbxPreservedLastSelectedEntry"] : Array.Empty<string>())
                    .Concat(lastTopVisibleEntryUuid != null ? ["KdbxPreservedLastTopVisibleEntry"] : Array.Empty<string>())
                    .Concat(customIcons.Length == 0 ? Array.Empty<string>() : ["KdbxPreservedCustomIcons"])
                    .Concat(preservedEntryCustomData ? ["KdbxPreservedEntryCustomData"] : Array.Empty<string>())
                    .Concat(publicCustomData == null ? Array.Empty<string>() : ["KdbxPreservedPublicCustomData"])
                    .Concat(headerComment == null ? Array.Empty<string>() : ["KdbxPreservedHeaderComment"])
                    .Concat(["KdbxPreservedHistoryRetention"])
                    .ToArray(),
                unsupportedItems);
            var importPlan = new KdbxImportPlan(entries, report, rootGroup, recycleBinGroup, templatesPath,
                database.Metadata.DefaultUserName ?? string.Empty, importedGroups, historyMaxItems, historyMaxSize,
                database.Metadata.Description ?? string.Empty, database.Metadata.Name ?? string.Empty,
                customIcons, ReadMemoryProtection(database.Metadata),
                string.IsNullOrEmpty(database.Metadata.Generator) ? null : database.Metadata.Generator,
                database.Metadata.MasterKeyChanged,
                database.Metadata.MasterKeyChangeRec,
                database.Metadata.MasterKeyChangeForce,
                UtcOrNull(database.Metadata.DefaultUserNameChanged ?? default),
                UtcOrNull(database.Metadata.RecycleBinChanged ?? default),
                UtcOrNull(database.Metadata.EntryTemplatesGroupChanged ?? default),
                database.Metadata.MaintenanceHistoryDays,
                string.IsNullOrEmpty(database.Metadata.Color) ? null : database.Metadata.Color,
                UtcOrNull(database.Metadata.DatabaseNameChanged ?? default),
                UtcOrNull(database.Metadata.DatabaseDescriptionChanged ?? default),
                UtcOrNull(database.Metadata.SettingsChanged ?? default),
                lastSelectedEntryUuid, lastTopVisibleEntryUuid,
                database.Metadata.RecycleBinEnabled, recycleBinEntries, metadataCustomData, deletedObjects,
                recycleBinId == Guid.Empty ? null : recycleBinId, publicCustomData, headerComment,
                database.Metadata.MasterKeyChangeForceOnce, database.Metadata.CustomDataModificationTimes)
            {
                RecycleBinGroups = recycleBinGroups,
                LastSelectedGroupUuid = sourceGroupUuids.Contains(database.Metadata.LastSelectedGroupUuid) ? database.Metadata.LastSelectedGroupUuid : null,
                LastTopVisibleGroupUuid = sourceGroupUuids.Contains(database.Metadata.LastTopVisibleGroupUuid) ? database.Metadata.LastTopVisibleGroupUuid : null
            };
            metadataCustomData.Clear();
            if (publicCustomData != null) { CryptographicOperations.ZeroMemory(publicCustomData); publicCustomData = null; }
            return importPlan;
        }
        catch
        {
            try { ClearSourceSensitiveData(database); }
            catch (InvalidOperationException) { }
            // Converted records may already own duplicate secret strings and attachment buffers.
            foreach (var entry in entries) entry.ClearSecrets();
            foreach (var entry in recycleBinEntries) entry.ClearSecrets();
            foreach (var icon in customIcons) icon.Clear();
            foreach (VaultImportGroup group in importedGroups) KdbxImportPlan.ClearGroup(group);
            if (rootGroup != null) KdbxImportPlan.ClearGroup(rootGroup);
            if (recycleBinGroup != null) KdbxImportPlan.ClearGroup(recycleBinGroup);
            metadataCustomData.Clear();
            if (publicCustomData != null) CryptographicOperations.ZeroMemory(publicCustomData);
            throw;
        }
        }
        finally
        {
            if (keyFileBytes != null) CryptographicOperations.ZeroMemory(keyFileBytes);
        }
    }

    private static bool HasGroupData(VaultImportGroup? group) => group != null &&
        (group.Notes.Length > 0 || group.Tags.Length > 0 || group.CustomData.Count > 0 ||
         group.PreviousParentGroupSourceKeePassUuid.HasValue ||
         group.CustomIconUuid != Guid.Empty || group.IconIndex != 0 || !group.IsExpanded ||
         group.ExpiryDate.HasValue || group.UsageCount > 0 || group.EnableAutoType.HasValue ||
         group.EnableSearching.HasValue || !string.IsNullOrWhiteSpace(group.DefaultAutoTypeSequence));

    private static void ApplySystemGroup(VaultImportGroup source, PwGroup target)
    {
        target.KeePassUuid = source.SourceKeePassUuid;
        target.KeePassPreviousParentGroupUuid = source.PreviousParentGroupSourceKeePassUuid;
        target.IconIndex = source.IconIndex;
        target.CustomIconUuid = source.CustomIconUuid;
        target.IsExpanded = source.IsExpanded;
        target.Notes = source.Notes;
        target.Tags = source.Tags;
        target.DefaultAutoTypeSequence = source.DefaultAutoTypeSequence;
        target.EnableAutoType = source.EnableAutoType;
        target.EnableSearching = source.EnableSearching;
        target.CreatedAt = source.CreatedAt ?? target.CreatedAt;
        target.UpdatedAt = source.UpdatedAt ?? target.UpdatedAt;
        target.LastAccessAt = source.LastAccessAt;
        target.ExpiryDate = source.ExpiryDate;
        target.UsageCount = source.UsageCount;
        target.LocationChangedAt = source.LocationChangedAt;
        target.CustomData.Clear();
        foreach (var (key, value) in source.CustomData) target.CustomData.Add(key, value);
    }

    private static PwEntry ConvertEntry(KdbxEntry source, IReadOnlyList<string> groupSegments,
        IReadOnlyList<string?> groupDefaultAutoTypeSequences, IReadOnlyList<bool?> groupAutoTypeRules,
        IReadOnlyList<bool?> groupSearchRules, IReadOnlySet<Guid> customIconIds)
    {
        ValidateCustomIconReference(source.CustomIconUuid, customIconIds);
        if (source.OverrideUrl.Length > EntryUrlService.MaximumTemplateLength)
            throw new InvalidDataException("L’URL alternativo KeePass supera il limite consentito.");
        PwEntry.ValidateColor(source.ForegroundColor, "Il colore di primo piano KeePass");
        PwEntry.ValidateColor(source.BackgroundColor, "Il colore di sfondo KeePass");
        if (source.Times.UsageCount < 0)
            throw new InvalidDataException("Il contatore di utilizzo KeePass non può essere negativo.");
        var entry = new PwEntry
        {
            Id = Guid.NewGuid(),
            SourceKeePassUuid = source.Uuid,
            KeePassUuid = source.Uuid,
            KeePassPreviousParentGroupUuid = source.PreviousParentGroupUuid,
            KeePassQualityCheck = source.QualityCheck,
            GroupId = Guid.Empty,
            SourceGroupSegments = groupSegments.ToArray(),
            SourceGroupDefaultAutoTypeSequences = groupDefaultAutoTypeSequences.ToArray(),
            SourceGroupAutoTypeRules = groupAutoTypeRules.ToArray(),
            SourceGroupSearchRules = groupSearchRules.ToArray(),
            Title = source.Title,
            UserName = source.UserName,
            Password = source.Password,
            Url = source.Url,
            OverrideUrl = source.OverrideUrl,
            Notes = source.Notes,
            Tags = source.Tags,
            ForegroundColor = source.ForegroundColor,
            BackgroundColor = source.BackgroundColor,
            CustomIconUuid = source.CustomIconUuid,
            StandardFieldProtection = ReadStandardFieldProtection(source),
            IconIndex = Math.Max(0, source.IconId),
            AutoTypeEnabled = source.AutoType.Enabled && source.AutoType.Associations.Count <= AutoTypeWindowMatcher.MaximumAssociations,
            AutoTypeSequence = source.AutoType.DefaultSequence,
            AutoTypeDataTransferObfuscation = source.AutoType.DataTransferObfuscation,
            AutoTypeUseKeePassModifiers = true,
            AutoTypeUseKeePassEnterAlias = true,
            AutoTypeAssociations = source.AutoType.Associations.Take(AutoTypeWindowMatcher.MaximumAssociations)
                .Select(a => new AutoTypeWindowAssociation { Window = a.Window, Sequence = a.Sequence }).ToList(),
            CreatedAt = Utc(source.Times.CreationTime),
            UpdatedAt = Utc(source.Times.LastModificationTime),
            LastAccessAt = Utc(source.Times.LastAccessTime),
            UsageCount = source.Times.UsageCount,
            LocationChangedAt = source.Times.LocationChanged == default ? null : Utc(source.Times.LocationChanged),
            ExpiryDate = source.Times.Expires ? Utc(source.Times.ExpiryTime) : null,
        };

        foreach (var (key, field) in source.Strings)
        {
            if (IsStandardField(key)) continue;
            entry.CustomFields.Add(new PwCustomField { EntryId = entry.Id, Key = key, Value = field.Value, IsProtected = field.Protected });
        }
        KeePassCustomData.Validate(source.CustomData, "KDBX entry CustomData");
        foreach (var (key, value) in source.CustomData) entry.CustomData.Add(key, value);

        foreach (var binary in source.Binaries)
        {
            entry.Attachments.Add(new PwAttachment
            {
                EntryId = entry.Id,
                FileName = binary.Name,
                Data = binary.Data.ToArray(),
                FileSize = binary.Data.LongLength,
                IsProtected = binary.IsProtected,
                CreatedAt = entry.CreatedAt
            });
        }

        foreach (var previous in source.History.TakeLast(50))
        {
            PwEntry? snapshot = null;
            try
            {
                snapshot = ConvertEntry(previous, groupSegments, groupDefaultAutoTypeSequences, groupAutoTypeRules, groupSearchRules, customIconIds);
                string json = EntrySerialization.Serialize(snapshot, includeHistory: false);
                entry.History.Add(new PwEntryHistory
                {
                    EntryId = entry.Id,
                    Title = snapshot.Title,
                    UserName = snapshot.UserName,
                    Password = snapshot.Password,
                    Url = snapshot.Url,
                    Notes = snapshot.Notes,
                    SnapshotJson = json,
                    KeePassSourceSize = EntryHistoryRetention.EstimateKeePassSize(snapshot,
                        previous.Strings.Sum(field => EntryHistoryRetention.StringSize(field.Key, field.Value.Value))),
                    SavedAt = Utc(previous.Times.LastModificationTime)
                });
            }
            finally { snapshot?.ClearSecrets(); }
        }

        return entry;
    }

    private static PwCustomIcon ConvertCustomIcon(KdbxCustomIcon source) => new()
    {
        Uuid = source.Uuid,
        Name = string.IsNullOrWhiteSpace(source.Name) ? $"Custom icon {source.Uuid:D}" : source.Name,
        Data = source.Data.ToArray(),
        LastModificationTime = source.LastModificationTime
    };

    private static PwStandardFieldProtection ReadMemoryProtection(DgNet.Keepass.Metadata source)
    {
        PwStandardFieldProtection result = PwStandardFieldProtection.None;
        if (source.ProtectTitle) result |= PwStandardFieldProtection.Title;
        if (source.ProtectUserName) result |= PwStandardFieldProtection.UserName;
        if (source.ProtectPassword) result |= PwStandardFieldProtection.Password;
        if (source.ProtectUrl) result |= PwStandardFieldProtection.Url;
        if (source.ProtectNotes) result |= PwStandardFieldProtection.Notes;
        return result;
    }

    private static void ValidateCustomIconReference(Guid uuid, IReadOnlySet<Guid> knownIcons)
    {
        if (uuid != Guid.Empty && !knownIcons.Contains(uuid))
            throw new InvalidDataException("Il database KDBX riferisce un’icona personalizzata mancante.");
    }

    private static IEnumerable<KdbxEntry> EnumerateEntries(KdbxGroup group)
    {
        foreach (var entry in group.Entries) yield return entry;
        foreach (var child in group.Groups)
            foreach (var entry in EnumerateEntries(child)) yield return entry;
    }

    private static void ClearSourceSensitiveData(KdbxDatabase database)
    {
        ClearSourceGroupData(database.RootGroup);
        foreach (var sourceEntry in EnumerateEntries(database.RootGroup))
            foreach (var binary in sourceEntry.Binaries)
                CryptographicOperations.ZeroMemory(binary.Data);
        foreach (var icon in database.Metadata.CustomIcons)
            CryptographicOperations.ZeroMemory(icon.Data);
        database.Metadata.CustomData.Clear();
    }

    private static void ClearSourceGroupData(KdbxGroup group)
    {
        group.Notes = string.Empty;
        group.Tags = string.Empty;
        group.CustomData.Clear();
        group.DefaultAutoTypeSequence = string.Empty;
        foreach (KdbxGroup child in group.Groups) ClearSourceGroupData(child);
    }

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static DateTime? UtcOrNull(DateTime value) => value == default ? null : Utc(value);

    private static bool IsStandardField(string key) =>
        key.Equals("Title", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("UserName", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Password", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("URL", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Notes", StringComparison.OrdinalIgnoreCase);

    private static PwStandardFieldProtection ReadStandardFieldProtection(KdbxEntry source)
    {
        PwStandardFieldProtection result = PwStandardFieldProtection.None;
        foreach (var pair in source.Strings)
        {
            if (!pair.Value.Protected) continue;
            result |= pair.Key switch
            {
                var key when key.Equals("Title", StringComparison.OrdinalIgnoreCase) => PwStandardFieldProtection.Title,
                var key when key.Equals("UserName", StringComparison.OrdinalIgnoreCase) => PwStandardFieldProtection.UserName,
                var key when key.Equals("Password", StringComparison.OrdinalIgnoreCase) => PwStandardFieldProtection.Password,
                var key when key.Equals("URL", StringComparison.OrdinalIgnoreCase) => PwStandardFieldProtection.Url,
                var key when key.Equals("Notes", StringComparison.OrdinalIgnoreCase) => PwStandardFieldProtection.Notes,
                _ => PwStandardFieldProtection.None
            };
        }
        return result;
    }

    private static byte[]? ReadKeyFileSnapshot(string? sourceKeyFilePath)
    {
        if (string.IsNullOrWhiteSpace(sourceKeyFilePath)) return null;
        using var keyFile = new FileStream(Path.GetFullPath(sourceKeyFilePath), FileMode.Open, FileAccess.Read, FileShare.Read);
        if (keyFile.Length is < 1 or > MaximumKeyFileBytes)
            throw new InvalidDataException("Il file chiave KeePass è vuoto o supera il limite supportato di 4 MiB.");
        byte[] snapshot = new byte[(int)keyFile.Length];
        try
        {
            keyFile.ReadExactly(snapshot);
            if (keyFile.ReadByte() != -1)
                throw new InvalidDataException("Il file chiave KeePass è cambiato durante la lettura e supera il limite supportato di 4 MiB.");
            return snapshot;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(snapshot);
            throw;
        }
    }

    private static void ValidateKdbxHeader(Stream stream)
    {
        stream.Position = 0;
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        var header = KdbxHeader.Read(reader);
        try
        {
            if (header.Version.Major == 3)
            {
                ValidateKdbx3Header(header);
                return;
            }
            if (header.Version.Major != 4)
                throw new NotSupportedException("Sono supportati i database KeePass KDBX 3.x e 4.x.");

            if (header.KdfParameters == null || !header.KdfParameters.TryGetValue("$UUID", out object? kdfUuidValue) ||
                kdfUuidValue is not byte[] kdfUuidBytes || kdfUuidBytes.Length != 16)
                throw new InvalidDataException("Il file KDBX non contiene un identificatore KDF valido.");
            Guid kdfUuid = GuidRfc4122.FromBytes(kdfUuidBytes);
            if ((kdfUuid == Argon2Kdf.Argon2dUuid || kdfUuid == Argon2Kdf.Argon2idUuid) &&
                (!header.KdfParameters.TryGetValue("V", out object? version) || version is not uint formatVersion || formatVersion != 0x13))
                throw new NotSupportedException("Il file KDBX deve specificare Argon2 versione 1.3 nel campo V.");

            ValidateKdf(header.CreateKdf());
        }
        finally { header.Dispose(); }
    }

    private static void ValidateKdbx3Header(KdbxHeader header)
    {
        if (header.MasterSeed.Length != 32 || header.TransformSeed is not { Length: 32 } ||
            header.StreamStartBytes is not { Length: 32 } || header.ProtectedStreamKey is not { Length: 32 or 64 })
            throw new InvalidDataException("L’header KDBX 3 contiene un seme o una chiave di lunghezza non valida.");

        CipherAlgorithm cipher = SymmetricCipher.FromUuid(header.CipherId);
        int expectedIvLength = ProtectedStream.GetIvSize(cipher);
        if (header.EncryptionIV.Length != expectedIvLength)
            throw new InvalidDataException("L’IV del database KDBX 3 ha una lunghezza non valida.");
        if (header.InnerRandomStreamId is not (ProtectedStreamAlgorithm.Salsa20 or ProtectedStreamAlgorithm.ChaCha20))
            throw new NotSupportedException("Il flusso protetto del database KDBX 3 usa un algoritmo non supportato.");

        ValidateKdf(header.CreateKdf());
    }

    private static void ValidateKdf(IKdf kdf)
    {
        using var lifetime = kdf as IDisposable;
        switch (kdf)
        {
            case Argon2Kdf argon:
                if (argon.Salt.Length is < 8 or > 1024 || argon.Parallelism is < 1 or > MaximumArgon2Parallelism ||
                    argon.MemoryKib < Math.Max(8, argon.Parallelism * 8) || argon.MemoryKib > MaximumArgon2MemoryKib ||
                    argon.Iterations is < 1 or > MaximumArgon2Iterations)
                    throw new InvalidDataException("I parametri Argon2 del file KDBX superano i limiti sicuri di importazione (512 MiB, 10 iterazioni, parallelismo 16).");
                break;
            case AesKdf aes:
                if (aes.Seed.Length != 32 || aes.Rounds is < 1 or > MaximumAesKdfRounds)
                    throw new InvalidDataException("I parametri AES-KDF del file KDBX superano il limite sicuro di 20 milioni di round.");
                break;
            default:
                throw new NotSupportedException("Il file KDBX usa un algoritmo di derivazione chiavi non supportato.");
        }
    }

    private static async Task<byte[]> HashFileAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
    }

    private static void RemoveStagingSidecars(string stagingDirectory, string stagingPath)
    {
        foreach (string file in Directory.EnumerateFiles(stagingDirectory))
        {
            if (string.Equals(Path.GetFullPath(file), Path.GetFullPath(stagingPath), StringComparison.OrdinalIgnoreCase)) continue;
            string name = Path.GetFileName(file);
            if (name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".backup", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-shm", StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(file);
                continue;
            }
            throw new IOException("Il vault temporaneo contiene un file inatteso e non verrà pubblicato.");
        }
    }
}
