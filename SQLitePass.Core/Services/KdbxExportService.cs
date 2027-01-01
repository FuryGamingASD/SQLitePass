using System.Security.Cryptography;
using System.Text;
using DgNet.Keepass;
using SQLitePass.Core.Models;
using KdbxDatabase = DgNet.Keepass.Database;
using KdbxEntry = DgNet.Keepass.Entry;
using KdbxGroup = DgNet.Keepass.Group;
using KdbxCustomIcon = DgNet.Keepass.CustomIcon;

namespace SQLitePass.Core.Services;

/// <summary>Writes an authenticated SQLitePass snapshot as an encrypted KDBX 4.1 database.</summary>
public static class KdbxExportService
{
    private const int MaximumKeyFileBytes = 4 * 1024 * 1024;
    private const int MaximumEntries = 100_000;
    private const int MaximumGroups = 10_000;
    private const int MaximumDepth = 63;
    private const long MaximumEstimatedPayloadBytes = 96L * 1024 * 1024;
    internal const long MaximumSnapshotPayloadBytes = 128L * 1024 * 1024;
    private const long MaximumOutputBytes = 128L * 1024 * 1024;

    internal static void ValidateSnapshotPayloadSize(long encryptedPayloadBytes, long maximumPayloadBytes = MaximumSnapshotPayloadBytes)
    {
        if (encryptedPayloadBytes is < 0 || encryptedPayloadBytes > maximumPayloadBytes)
            throw new InvalidDataException("Il contenuto del vault supera il limite di lettura KDBX di 128 MiB.");
    }

    public static Task ExportAsync(string destinationPath, VaultSnapshot snapshot, string password,
        string? keyFilePath = null, CancellationToken cancellationToken = default, KdbxExportOptions? options = null) =>
        Task.Run(() => Export(destinationPath, snapshot, password, keyFilePath, cancellationToken, options), cancellationToken);

    private static void Export(string destinationPath, VaultSnapshot snapshot, string password,
        string? keyFilePath, CancellationToken token, KdbxExportOptions? options)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(password);
        token.ThrowIfCancellationRequested();
        if (password.Length == 0 && string.IsNullOrWhiteSpace(keyFilePath))
            throw new ArgumentException("Specificare una password o un file chiave per proteggere il database KDBX.", nameof(password));

        string destination = Path.GetFullPath(destinationPath);
        string? fullKeyFilePath = string.IsNullOrWhiteSpace(keyFilePath) ? null : Path.GetFullPath(keyFilePath);
        if (fullKeyFilePath != null && destination.Equals(fullKeyFilePath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Il file chiave non può essere usato anche come destinazione dell’esportazione.", nameof(destinationPath));
        FileExportSafety.RejectDatabaseDestination(destination);
        ValidateSnapshot(snapshot);
        options ??= new KdbxExportOptions();
        options.Validate();

        byte[]? keyFileBytes = null;
        KdbxDatabase? database = null;
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".SQLitePass-kdbx-export-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (fullKeyFilePath != null) keyFileBytes = ReadKeyFileSnapshot(fullKeyFilePath);
            var compositeKey = new CompositeKey();
            try
            {
                if (password.Length != 0) compositeKey.AddPassword(password);
                if (keyFileBytes != null) compositeKey.AddKeyFile(keyFileBytes);
                database = KdbxDatabase.CreateWithKey(compositeKey, options.CreateSettings());
            }
            catch
            {
                compositeKey.Dispose();
                throw;
            }

            PopulateDatabase(database, snapshot, token);
            token.ThrowIfCancellationRequested();
            using (var stream = new FileStream(temporary, FileExportSafety.PrivateFileOptions(FileOptions.WriteThrough)))
            using (var output = new BoundedCancellationStream(stream, MaximumOutputBytes, token))
            {
                new KdbxWriter(database).WriteTo(output);
                output.Flush();
                stream.Flush(flushToDisk: true);
            }

            token.ThrowIfCancellationRequested();
            FileExportSafety.RejectDatabaseDestination(destination);
            if (File.Exists(destination)) File.Replace(temporary, destination, null);
            else File.Move(temporary, destination);
        }
        finally
        {
            if (database != null)
            {
                try { ClearKdbxDatabase(database); }
                finally
                {
                    if (database.Settings.Kdf is IDisposable kdf) kdf.Dispose();
                    database.Dispose();
                }
            }
            if (keyFileBytes != null) CryptographicOperations.ZeroMemory(keyFileBytes);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static void ValidateSnapshot(VaultSnapshot snapshot)
    {
        if ((snapshot.Metadata.Description ?? string.Empty).Length > VaultMetadata.MaximumDescriptionLength)
            throw new InvalidDataException($"La descrizione del database supera {VaultMetadata.MaximumDescriptionLength} unità UTF-16.");
        if ((snapshot.Metadata.VaultName ?? string.Empty).Length > VaultMetadata.MaximumVaultNameLength)
            throw new InvalidDataException($"Il nome del database supera {VaultMetadata.MaximumVaultNameLength} unità UTF-16.");
        try { VaultMetadata.ValidateHistoryRetention(snapshot.Metadata.EffectiveHistoryMaxItems, snapshot.Metadata.EffectiveHistoryMaxSize); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I limiti della cronologia del vault non sono validi.", error); }
        try { VaultMetadata.ValidateKeePassMemoryProtection(snapshot.Metadata.KeePassMemoryProtection); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I flag MemoryProtection KeePass non sono validi.", error); }
        try { VaultMetadata.ValidateKeePassDatabaseProvenance(snapshot.Metadata.KeePassGenerator,
            snapshot.Metadata.KeePassMasterKeyChanged, snapshot.Metadata.KeePassMasterKeyChangeRec,
            snapshot.Metadata.KeePassMasterKeyChangeForce, snapshot.Metadata.KeePassMaintenanceHistoryDays,
            snapshot.Metadata.KeePassDatabaseColor); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I metadata di provenienza KeePass non sono validi.", error); }
        KeePassCustomData.Validate(snapshot.Metadata.KeePassCustomData, "KeePass metadata CustomData");
        KeePassCustomData.ValidateModificationTimes(snapshot.Metadata.KeePassCustomData,
            snapshot.Metadata.KeePassCustomDataModificationTimes, "KeePass metadata CustomData timestamps");
        try { VaultMetadata.ValidateKeePassPublicCustomData(snapshot.Metadata.KeePassPublicCustomData); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I metadata PublicCustomData KeePass non sono validi per l’esportazione KDBX.", error); }
        try { VaultMetadata.ValidateKeePassHeaderComment(snapshot.Metadata.KeePassHeaderComment); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("Il commento header KeePass non è valido per l’esportazione KDBX.", error); }
        try { VaultMetadata.ValidateKeePassDeletedObjects(snapshot.Metadata.KeePassDeletedObjects); }
        catch (ArgumentException error) { throw new InvalidDataException("I tombstone DeletedObjects KeePass non sono validi per l’esportazione KDBX.", error); }
        PwCustomIcon.ValidateCollection(snapshot.Metadata.CustomIcons);
        var customIconIds = snapshot.Metadata.CustomIcons.Select(icon => icon.Uuid).ToHashSet();
        foreach (var group in snapshot.Groups) ValidateCustomIconReference(group.CustomIconUuid, customIconIds);
        foreach (var entry in snapshot.Entries) ValidateCustomIconReference(entry.CustomIconUuid, customIconIds);
        var groupIds = snapshot.Groups.Select(group => group.Id).ToHashSet();
        if (snapshot.Metadata.KeePassLastSelectedGroupId is Guid lastSelected && !groupIds.Contains(lastSelected))
            throw new InvalidDataException("Il gruppo KeePass selezionato non appartiene al vault esportato.");
        if (snapshot.Metadata.KeePassLastTopVisibleGroupId is Guid lastTopVisible && !groupIds.Contains(lastTopVisible))
            throw new InvalidDataException("Il gruppo KeePass visibile non appartiene al vault esportato.");
        var entryIds = snapshot.Entries.Select(entry => entry.Id).ToHashSet();
        if (snapshot.Metadata.KeePassLastSelectedEntryId is Guid selectedEntry && !entryIds.Contains(selectedEntry))
            throw new InvalidDataException("La voce KeePass selezionata non appartiene al vault esportato.");
        if (snapshot.Metadata.KeePassLastTopVisibleEntryId is Guid topVisibleEntry && !entryIds.Contains(topVisibleEntry))
            throw new InvalidDataException("La voce KeePass visibile non appartiene al vault esportato.");
        var entriesByGroup = snapshot.Entries.GroupBy(entry => entry.GroupId)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Id).ToHashSet());
        foreach (var group in snapshot.Groups)
            if (group.KeePassLastTopVisibleEntryId is Guid topVisibleGroupEntry &&
                (!entriesByGroup.TryGetValue(group.Id, out var directEntries) || !directEntries.Contains(topVisibleGroupEntry)))
                throw new InvalidDataException("La voce visibile del gruppo KeePass non è una voce figlia diretta del gruppo esportato.");
        if (snapshot.Entries.Count > MaximumEntries)
            throw new InvalidDataException("L’esportazione KDBX supporta al massimo 100.000 voci.");
        if (snapshot.Groups.Count is < 1 or > MaximumGroups + 1)
            throw new InvalidDataException("L’esportazione KDBX supporta al massimo 10.000 gruppi più la radice.");

        var exportedUuids = new HashSet<Guid>();
        foreach (var group in snapshot.Groups)
        {
            Guid uuid = group.KeePassUuid ?? group.Id;
            if (uuid == Guid.Empty || !exportedUuids.Add(uuid))
                throw new InvalidDataException("Il vault contiene UUID KeePass vuoti o duplicati.");
        }
        foreach (var entry in snapshot.Entries)
        {
            Guid uuid = entry.KeePassUuid ?? entry.Id;
            if (uuid == Guid.Empty || !exportedUuids.Add(uuid))
                throw new InvalidDataException("Il vault contiene UUID KeePass vuoti o duplicati.");
        }

        long estimatedBytes = 0;
        foreach (var group in snapshot.Groups)
        {
            if (group.IconIndex is < 0 or > 68)
                throw new InvalidDataException("Il gruppo contiene un indice icona standard non supportato.");
            if ((group.Notes ?? string.Empty).Length > PwGroup.MaximumNotesLength)
                throw new InvalidDataException($"Le note del gruppo superano {PwGroup.MaximumNotesLength} unità UTF-16.");
            if ((group.Tags ?? string.Empty).Length > PwGroup.MaximumTagsLength || (group.Tags ?? string.Empty).Any(char.IsControl))
                throw new InvalidDataException("I tag del gruppo superano il limite o contengono caratteri di controllo.");
            KeePassCustomData.Validate(group.CustomData, nameof(group.CustomData));
            if (group.KeePassPreviousParentGroupUuid == Guid.Empty)
                throw new InvalidDataException("Il riferimento KeePass al gruppo precedente non può essere vuoto.");
            if (group.UsageCount < 0)
                throw new InvalidDataException("Il contatore di utilizzo KeePass del gruppo non può essere negativo.");
            AddEstimate(ref estimatedBytes, TextBytes(group.Name) * 4L + 256);
            AddEstimate(ref estimatedBytes, TextBytes(group.Notes ?? string.Empty) * 4L);
            CheckEstimate(estimatedBytes);
        }
        foreach (var icon in snapshot.Metadata.CustomIcons)
            AddEstimate(ref estimatedBytes, 256L + icon.Data.Length * 4L);
        foreach (var (key, value) in snapshot.Metadata.KeePassCustomData)
            AddEstimate(ref estimatedBytes, 128L + ((long)TextBytes(key) + TextBytes(value)) * 4L);
        if (snapshot.Metadata.KeePassCustomDataModificationTimes is not null)
            AddEstimate(ref estimatedBytes, snapshot.Metadata.KeePassCustomDataModificationTimes.Count * 64L);
        foreach (var entry in snapshot.Entries)
        {
            PwEntry.ValidateColor(entry.ForegroundColor, nameof(entry.ForegroundColor));
            PwEntry.ValidateColor(entry.BackgroundColor, nameof(entry.BackgroundColor));
            KeePassCustomData.Validate(entry.CustomData, nameof(entry.CustomData));
            if (entry.KeePassPreviousParentGroupUuid == Guid.Empty)
                throw new InvalidDataException("Il riferimento KeePass al gruppo precedente non può essere vuoto.");
            AddEntryEstimate(ref estimatedBytes, entry, includeHistory: true);
            CheckEstimate(estimatedBytes);
        }
    }

    private static void AddEntryEstimate(ref long total, PwEntry entry, bool includeHistory)
    {
        long textBytes = TextBytes(entry.Title) + (long)TextBytes(entry.UserName) + TextBytes(entry.Password) +
            TextBytes(entry.Url) + TextBytes(entry.OverrideUrl) + TextBytes(entry.Notes) + TextBytes(entry.Tags) + TextBytes(entry.AutoTypeSequence);
        foreach (var association in entry.AutoTypeAssociations)
            textBytes += TextBytes(association.Window) + (long)TextBytes(association.Sequence) + 128;
        AddEstimate(ref total, 1024 + textBytes * 4L);
        foreach (var field in entry.CustomFields)
            AddEstimate(ref total, 128 + ((long)TextBytes(field.Key) + TextBytes(field.Value)) * 4L);
        foreach (var (key, value) in entry.CustomData)
            AddEstimate(ref total, 128 + ((long)TextBytes(key) + TextBytes(value)) * 4L);
        foreach (var attachment in entry.Attachments)
            AddEstimate(ref total, 128 + ((attachment.Data.LongLength + 2) / 3) * 4);
        if (!includeHistory) return;
        foreach (var history in entry.History)
        {
            AddEstimate(ref total, 256 + TextBytes(history.SnapshotJson) * 4L);
            CheckEstimate(total);
        }
    }

    private static bool EntryHistoryRequiresKdbx41(PwEntry entry)
    {
        foreach (PwEntryHistory history in entry.History)
        {
            if (string.IsNullOrWhiteSpace(history.SnapshotJson))
                throw new InvalidDataException("Una revisione dello storico non contiene una copia dati valida.");
            PwEntry previous = EntrySerialization.Deserialize(history.SnapshotJson);
            try
            {
                KeePassCustomData.Validate(previous.CustomData, "Cronologia CustomData");
                if (previous.KeePassPreviousParentGroupUuid == Guid.Empty)
                    throw new InvalidDataException("Il riferimento KeePass al gruppo precedente non può essere vuoto.");
                if (previous.KeePassQualityCheck == false)
                    return true;
            }
            finally { previous.ClearSecrets(); }
        }
        return false;
    }

    private static int TextBytes(string value) => Encoding.UTF8.GetByteCount(value ?? string.Empty);

    private static void AddEstimate(ref long total, long amount)
    {
        try { total = checked(total + amount); }
        catch (OverflowException) { throw new InvalidDataException("Il vault supera i limiti sicuri di esportazione KDBX."); }
    }

    private static void CheckEstimate(long total)
    {
        if (total > MaximumEstimatedPayloadBytes)
            throw new InvalidDataException("Il contenuto stimato supera il limite di esportazione KDBX di 96 MiB.");
    }

    private static void PopulateDatabase(KdbxDatabase database, VaultSnapshot snapshot, CancellationToken token)
    {
        bool needsKdbx41 = snapshot.Entries.Any(entry => entry.KeePassQualityCheck == false ||
                EntryHistoryRequiresKdbx41(entry)) ||
            snapshot.Metadata.KeePassCustomDataModificationTimes is { Count: > 0 };
        if (database.Version < new DgNet.Keepass.Version(4, 1) && needsKdbx41)
            throw new InvalidDataException("QualityCheck=False e i timestamp CustomData richiedono un profilo KDBX 4.1.");
        if (database.Version < new DgNet.Keepass.Version(4, 1) &&
            snapshot.Metadata.CustomIcons.Any(icon => !string.IsNullOrEmpty(icon.Name) || icon.LastModificationTime.HasValue))
            throw new InvalidDataException("I nomi e le date delle icone personalizzate richiedono KDBX 4.1.");
        var customIconIds = snapshot.Metadata.CustomIcons.Select(icon => icon.Uuid).ToHashSet();
        if (database.Version < new DgNet.Keepass.Version(4, 1) && snapshot.Groups.Any(group => !string.IsNullOrEmpty(group.Tags)))
            throw new InvalidDataException("I tag dei gruppi richiedono un profilo KDBX 4.1 o successivo.");
        Guid rootId = snapshot.Metadata.RootGroupId ?? throw new InvalidDataException("Il vault non contiene l’identificatore della radice.");
        var sourceGroups = snapshot.Groups.ToDictionary(group => group.Id);
        var groupUuids = snapshot.Groups.ToDictionary(group => group.Id, group => group.KeePassUuid ?? group.Id);
        var entryUuids = snapshot.Entries.ToDictionary(entry => entry.Id, entry => entry.KeePassUuid ?? entry.Id);
        if (!sourceGroups.TryGetValue(rootId, out var sourceRoot) || sourceRoot.ParentId.HasValue || !sourceRoot.IsRoot)
            throw new InvalidDataException("La gerarchia del vault non contiene una radice valida.");

        database.Metadata.Name = snapshot.Metadata.VaultName;
        database.HeaderComment = snapshot.Metadata.KeePassHeaderComment;
        if (snapshot.Metadata.KeePassPublicCustomData is { } publicCustomData)
        {
            if (database.Version < new DgNet.Keepass.Version(4, 0))
                throw new InvalidDataException("KeePass PublicCustomData richiede un profilo KDBX 4.x.");
            database.PublicCustomData = publicCustomData.ToArray();
        }
        database.Metadata.Description = snapshot.Metadata.Description;
        database.Metadata.DefaultUserName = snapshot.Metadata.DefaultUserName;
        database.Metadata.MaintenanceHistoryDays = snapshot.Metadata.KeePassMaintenanceHistoryDays ?? 365;
        database.Metadata.Color = snapshot.Metadata.KeePassDatabaseColor ?? string.Empty;
        database.Metadata.DatabaseNameChanged = snapshot.Metadata.KeePassDatabaseNameChanged;
        database.Metadata.DatabaseDescriptionChanged = snapshot.Metadata.KeePassDatabaseDescriptionChanged;
        database.Metadata.SettingsChanged = snapshot.Metadata.KeePassSettingsChanged;
        Guid? binId = snapshot.Metadata.RecycleBinGroupId;
        bool recycleBinEnabled = snapshot.Metadata.KeePassRecycleBinEnabled ?? binId.HasValue;
        // Turning off future recycling must not turn existing deleted entries into active ones.
        bool disabledBinWithEntries = !recycleBinEnabled && binId.HasValue &&
            (snapshot.Entries.Any(entry => entry.GroupId == binId) || snapshot.Groups.Any(group => group.ParentId == binId));
        database.Metadata.RecycleBinEnabled = recycleBinEnabled;
        database.Metadata.RecycleBinUuid = (recycleBinEnabled || disabledBinWithEntries) && binId is Guid recycleBinId
            ? groupUuids[recycleBinId] : Guid.Empty;
        database.Metadata.EntryTemplatesGroupUuid = snapshot.Groups.SingleOrDefault(g => g.IsEntryTemplatesGroup) is { } templates
            ? groupUuids[templates.Id] : Guid.Empty;
        database.Metadata.HistoryMaxItems = snapshot.Metadata.EffectiveHistoryMaxItems;
        database.Metadata.HistoryMaxSize = snapshot.Metadata.EffectiveHistoryMaxSize;
        database.Metadata.Generator = snapshot.Metadata.KeePassGenerator ?? string.Empty;
        if (snapshot.Metadata.KeePassCustomDataModificationTimes is not null)
            foreach (var (key, value) in snapshot.Metadata.KeePassCustomDataModificationTimes)
                database.Metadata.CustomDataModificationTimes.Add(key, value);
        database.Metadata.MasterKeyChanged = snapshot.Metadata.KeePassMasterKeyChanged;
        database.Metadata.MasterKeyChangeRec = snapshot.Metadata.KeePassMasterKeyChangeRec ?? -1;
        database.Metadata.MasterKeyChangeForce = snapshot.Metadata.KeePassMasterKeyChangeForce ?? -1;
        database.Metadata.MasterKeyChangeForceOnce = snapshot.Metadata.KeePassMasterKeyChangeForceOnce;
        database.Metadata.DefaultUserNameChanged = snapshot.Metadata.KeePassDefaultUserNameChanged;
        database.Metadata.RecycleBinChanged = snapshot.Metadata.KeePassRecycleBinChanged;
        database.Metadata.EntryTemplatesGroupChanged = snapshot.Metadata.KeePassEntryTemplatesGroupChanged;
        foreach (var (key, value) in snapshot.Metadata.KeePassCustomData)
            database.Metadata.CustomData.Add(key, value);
        foreach (var deleted in snapshot.Metadata.KeePassDeletedObjects)
            database.Metadata.DeletedObjects.Add(new DgNet.Keepass.DeletedObject
            {
                Uuid = deleted.Uuid, DeletionTime = Utc(deleted.DeletedAt)
            });
        database.Metadata.LastSelectedGroupUuid = snapshot.Metadata.KeePassLastSelectedGroupId is Guid selectedGroup
            ? groupUuids[selectedGroup] : Guid.Empty;
        database.Metadata.LastTopVisibleGroupUuid = snapshot.Metadata.KeePassLastTopVisibleGroupId is Guid topGroup
            ? groupUuids[topGroup] : Guid.Empty;
        database.Metadata.LastSelectedEntryUuid = snapshot.Metadata.KeePassLastSelectedEntryId is Guid selectedEntry
            ? entryUuids[selectedEntry] : Guid.Empty;
        database.Metadata.LastTopVisibleEntryUuid = snapshot.Metadata.KeePassLastTopVisibleEntryId is Guid topEntry
            ? entryUuids[topEntry] : Guid.Empty;
        PwStandardFieldProtection memoryProtection = snapshot.Metadata.KeePassMemoryProtection ?? PwStandardFieldProtection.Password;
        database.Metadata.ProtectTitle = memoryProtection.HasFlag(PwStandardFieldProtection.Title);
        database.Metadata.ProtectUserName = memoryProtection.HasFlag(PwStandardFieldProtection.UserName);
        database.Metadata.ProtectPassword = memoryProtection.HasFlag(PwStandardFieldProtection.Password);
        database.Metadata.ProtectUrl = memoryProtection.HasFlag(PwStandardFieldProtection.Url);
        database.Metadata.ProtectNotes = memoryProtection.HasFlag(PwStandardFieldProtection.Notes);
        foreach (var icon in snapshot.Metadata.CustomIcons)
            database.Metadata.CustomIcons.Add(new KdbxCustomIcon
            {
                Uuid = icon.Uuid, Name = icon.Name, Data = icon.Data.ToArray(),
                LastModificationTime = icon.LastModificationTime
            });
        CopyGroup(sourceRoot, database.RootGroup, groupUuids[sourceRoot.Id], entryUuids);
        var groupsById = new Dictionary<Guid, KdbxGroup> { [rootId] = database.RootGroup };
        var inheritedSequences = new Dictionary<Guid, string?> { [rootId] = sourceRoot.DefaultAutoTypeSequence };
        var childrenByParent = snapshot.Groups.Where(group => group.ParentId.HasValue)
            .GroupBy(group => group.ParentId!.Value).ToDictionary(group => group.Key,
                group => group.OrderBy(child => child.SortOrder).ThenBy(child => child.Name, StringComparer.OrdinalIgnoreCase).ToArray());

        void AddChildren(Guid parentId, KdbxGroup targetParent, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth > MaximumDepth) throw new InvalidDataException("La gerarchia supera i 63 livelli supportati.");
            if (!childrenByParent.TryGetValue(parentId, out var children)) return;
            foreach (var child in children)
            {
                if (groupsById.ContainsKey(child.Id)) throw new InvalidDataException("Il vault contiene gruppi duplicati o ciclici.");
                var target = new KdbxGroup();
                CopyGroup(child, target, groupUuids[child.Id], entryUuids);
                if (disabledBinWithEntries && (child.Id == binId || child.IsRecycleBin))
                {
                    target.EnableAutoType = false;
                    target.EnableSearching = false;
                }
                targetParent.AddGroup(target);
                groupsById.Add(child.Id, target);
                inheritedSequences.Add(child.Id, child.DefaultAutoTypeSequence ?? inheritedSequences[parentId]);
                AddChildren(child.Id, target, depth + 1);
            }
        }

        AddChildren(rootId, database.RootGroup, 0);
        if (groupsById.Count != snapshot.Groups.Count)
            throw new InvalidDataException("Il vault contiene gruppi orfani o non raggiungibili dalla radice.");

        foreach (var entryGroup in snapshot.Entries.GroupBy(entry => entry.GroupId))
        {
            foreach (var entry in KeePassEntryOrder.DirectEntries(entryGroup))
            {
                token.ThrowIfCancellationRequested();
                if (!groupsById.TryGetValue(entry.GroupId, out var destinationGroup))
                    throw new InvalidDataException("Una voce del vault non appartiene a un gruppo esportabile.");
                var converted = ConvertEntry(entry, inheritedSequences[entry.GroupId], entryUuids[entry.Id], customIconIds, includeHistory: true);
                try { destinationGroup.AddEntry(converted); }
                catch
                {
                    ClearKdbxEntry(converted);
                    throw;
                }
            }
        }
    }

    private static void CopyGroup(PwGroup source, KdbxGroup destination, Guid kdbxUuid,
        IReadOnlyDictionary<Guid, Guid> entryUuids)
    {
        destination.Uuid = kdbxUuid;
        destination.PreviousParentGroupUuid = source.KeePassPreviousParentGroupUuid;
        destination.CustomIconUuid = source.CustomIconUuid;
        destination.Name = source.Name;
        destination.Notes = source.Notes ?? string.Empty;
        destination.Tags = source.Tags ?? string.Empty;
        destination.IconId = Math.Max(0, source.IconIndex);
        destination.IsExpanded = source.IsExpanded;
        destination.DefaultAutoTypeSequence = source.DefaultAutoTypeSequence ?? string.Empty;
        destination.EnableAutoType = source.EnableAutoType;
        destination.EnableSearching = source.EnableSearching;
        destination.LastTopVisibleEntryUuid = source.KeePassLastTopVisibleEntryId is Guid entryId
            ? entryUuids[entryId] : Guid.Empty;
        KeePassCustomData.Validate(source.CustomData, nameof(source.CustomData));
        foreach (var (key, value) in source.CustomData) destination.CustomData.Add(key, value);
        destination.Times = new Times
        {
            CreationTime = Utc(source.CreatedAt),
            LastModificationTime = Utc(source.UpdatedAt),
            LastAccessTime = Utc(source.LastAccessAt ?? source.UpdatedAt),
            ExpiryTime = Utc(source.ExpiryDate ?? source.UpdatedAt),
            Expires = source.ExpiryDate.HasValue,
            UsageCount = source.UsageCount,
            LocationChanged = Utc(source.LocationChangedAt ?? source.UpdatedAt)
        };
    }

    private static KdbxEntry ConvertEntry(PwEntry source, string? inheritedGroupSequence, Guid kdbxUuid,
        IReadOnlySet<Guid> customIconIds, bool includeHistory)
    {
        ValidateCustomIconReference(source.CustomIconUuid, customIconIds);
        var destination = new KdbxEntry
        {
            Uuid = kdbxUuid,
            PreviousParentGroupUuid = source.KeePassPreviousParentGroupUuid,
            QualityCheck = source.KeePassQualityCheck,
            CustomIconUuid = source.CustomIconUuid,
            IconId = Math.Max(0, source.IconIndex),
            Tags = source.Tags,
            ForegroundColor = source.ForegroundColor,
            BackgroundColor = source.BackgroundColor,
            Times = new Times
            {
                CreationTime = Utc(source.CreatedAt),
                LastModificationTime = Utc(source.UpdatedAt),
                LastAccessTime = Utc(source.LastAccessAt),
                ExpiryTime = Utc(source.ExpiryDate ?? source.UpdatedAt),
                Expires = source.ExpiryDate.HasValue,
                UsageCount = source.UsageCount,
                LocationChanged = Utc(source.LocationChangedAt ?? source.UpdatedAt)
            },
            AutoType = new AutoType
            {
                Enabled = source.AutoTypeEnabled, DefaultSequence = AutoTypeService.ExportDefaultSequence(source, inheritedGroupSequence),
                DataTransferObfuscation = source.AutoTypeDataTransferObfuscation,
                Associations = source.AutoTypeAssociations.Select(a => new DgNet.Keepass.AutoTypeAssociation
                    { Window = a.Window, Sequence = AutoTypeService.EscapeLegacyKeysForKeePass(
                        a.Sequence, source.AutoTypeUseKeePassModifiers, source.AutoTypeUseKeePassEnterAlias) }).ToList()
            }
        };
        try
        {
            destination.Title = source.Title;
            destination.UserName = source.UserName;
            destination.Password = source.Password;
            destination.Url = source.Url;
            destination.OverrideUrl = source.OverrideUrl;
            destination.Notes = source.Notes;

            if (source.StandardFieldProtection is { } protection)
            {
                destination.Strings["Title"].Protected = protection.HasFlag(PwStandardFieldProtection.Title);
                destination.Strings["UserName"].Protected = protection.HasFlag(PwStandardFieldProtection.UserName);
                destination.Strings["Password"].Protected = protection.HasFlag(PwStandardFieldProtection.Password);
                destination.Strings["URL"].Protected = protection.HasFlag(PwStandardFieldProtection.Url);
                destination.Strings["Notes"].Protected = protection.HasFlag(PwStandardFieldProtection.Notes);
            }

            var keys = new HashSet<string>(destination.Strings.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var field in source.CustomFields)
            {
                if (string.IsNullOrWhiteSpace(field.Key) || !keys.Add(field.Key))
                    throw new InvalidDataException("Una voce contiene un nome di campo personalizzato vuoto o duplicato.");
                destination.Strings.Add(field.Key, new EntryString { Value = field.Value, Protected = field.IsProtected });
            }
            KeePassCustomData.Validate(source.CustomData, nameof(source.CustomData));
            foreach (var (key, value) in source.CustomData) destination.CustomData.Add(key, value);

            foreach (var attachment in source.Attachments)
                destination.Binaries.Add(new EntryBinary
                {
                    Name = attachment.FileName,
                    Data = attachment.Data.ToArray(),
                    IsProtected = attachment.IsProtected
                });

            if (includeHistory)
            {
                foreach (var history in source.History)
                {
                    if (string.IsNullOrWhiteSpace(history.SnapshotJson))
                        throw new InvalidDataException("Una revisione dello storico non contiene una copia dati valida.");
                    var previous = EntrySerialization.Deserialize(history.SnapshotJson);
                    try
                    {
                        var snapshot = ConvertEntry(previous, inheritedGroupSequence, kdbxUuid, customIconIds, includeHistory: false);
                        snapshot.Uuid = kdbxUuid;
                        snapshot.Times.LastModificationTime = Utc(history.SavedAt);
                        destination.History.Add(snapshot);
                    }
                    finally { previous.ClearSecrets(); }
                }
            }

            return destination;
        }
        catch
        {
            ClearKdbxEntry(destination);
            throw;
        }
    }

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static void ValidateCustomIconReference(Guid uuid, IReadOnlySet<Guid> knownIcons)
    {
        if (uuid != Guid.Empty && !knownIcons.Contains(uuid))
            throw new InvalidDataException("Il vault riferisce un’icona personalizzata mancante.");
    }

    private static byte[] ReadKeyFileSnapshot(string path)
    {
        using var keyFile = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (keyFile.Length is < 1 or > MaximumKeyFileBytes)
            throw new InvalidDataException("Il file chiave è vuoto o supera il limite supportato di 4 MiB.");
        byte[] snapshot = new byte[(int)keyFile.Length];
        try
        {
            keyFile.ReadExactly(snapshot);
            if (keyFile.ReadByte() != -1) throw new InvalidDataException("Il file chiave è cambiato durante la lettura.");
            return snapshot;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(snapshot);
            throw;
        }
    }

    private static void ClearKdbxDatabase(KdbxDatabase database)
    {
        void ClearGroup(KdbxGroup group)
        {
            group.Name = group.Notes = string.Empty;
            group.CustomData.Clear();
            foreach (var entry in group.Entries) ClearKdbxEntry(entry);
            foreach (var child in group.Groups) ClearGroup(child);
        }
        try
        {
            ClearGroup(database.RootGroup);
            database.Metadata.Name = database.Metadata.Description = database.Metadata.DefaultUserName = string.Empty;
            database.Metadata.CustomData.Clear();
            if (database.PublicCustomData != null) CryptographicOperations.ZeroMemory(database.PublicCustomData);
            database.PublicCustomData = null;
            foreach (var icon in database.Metadata.CustomIcons) CryptographicOperations.ZeroMemory(icon.Data);
            database.Metadata.CustomIcons.Clear();
        }
        catch (InvalidOperationException) { }
    }

    private static void ClearKdbxEntry(KdbxEntry entry)
    {
        foreach (var field in entry.Strings.Values) field.Value = string.Empty;
        entry.Strings.Clear();
        entry.CustomData.Clear();
        foreach (var binary in entry.Binaries)
        {
            CryptographicOperations.ZeroMemory(binary.Data);
            binary.Name = string.Empty;
        }
        entry.Binaries.Clear();
        foreach (var history in entry.History) ClearKdbxEntry(history);
        entry.History.Clear();
        entry.Tags = entry.OverrideUrl = entry.ForegroundColor = entry.BackgroundColor = string.Empty;
        entry.AutoType.DefaultSequence = string.Empty;
        entry.AutoType.Associations.Clear();
    }

    private sealed class BoundedCancellationStream(Stream inner, long maximumBytes, CancellationToken token) : Stream
    {
        private long _written;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { token.ThrowIfCancellationRequested(); inner.Flush(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            token.ThrowIfCancellationRequested();
            if (buffer.Length > maximumBytes - _written)
                throw new InvalidDataException("Il file KDBX supera il limite di esportazione di 128 MiB.");
            inner.Write(buffer);
            _written += buffer.Length;
        }
    }
}
