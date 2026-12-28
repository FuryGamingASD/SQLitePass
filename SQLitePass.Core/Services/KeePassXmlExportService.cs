using System.Globalization;
using System.Text;
using System.Xml;
using DgNet.Keepass;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>Exports a bounded, plaintext KeePass 2.x XML exchange file.</summary>
public static class KeePassXmlExportService
{
    internal const long MaximumOutputBytes = 32L * 1024 * 1024;
    private const int MaximumEntries = 100_000;
    private const int MaximumGroups = 10_000;
    private const int MaximumDepth = 63;
    private const int MaximumCustomFields = 256;
    private const long MaximumAttachmentBytes = 20L * 1024 * 1024;
    private const long MaximumTotalAttachmentBytes = 64L * 1024 * 1024;

    public static Task ExportAsync(string destinationPath, VaultSnapshot snapshot,
        CancellationToken cancellationToken = default, IProgress<int>? progress = null) =>
        Task.Run(() => Export(destinationPath, snapshot, cancellationToken, progress), cancellationToken);

    private static void Export(string destinationPath, VaultSnapshot snapshot, CancellationToken token, IProgress<int>? progress)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        token.ThrowIfCancellationRequested();
        if ((snapshot.Metadata.Description ?? string.Empty).Length > VaultMetadata.MaximumDescriptionLength)
            throw new InvalidDataException($"La descrizione del database supera {VaultMetadata.MaximumDescriptionLength} unità UTF-16.");
        if ((snapshot.Metadata.VaultName ?? string.Empty).Length > VaultMetadata.MaximumVaultNameLength)
            throw new InvalidDataException($"Il nome del database supera {VaultMetadata.MaximumVaultNameLength} unità UTF-16.");
        try { VaultMetadata.ValidateHistoryRetention(snapshot.Metadata.EffectiveHistoryMaxItems, snapshot.Metadata.EffectiveHistoryMaxSize); }
        catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("I limiti della cronologia del vault non sono validi.", error); }
        string destination = Path.GetFullPath(destinationPath);
        FileExportSafety.RejectDatabaseDestination(destination);

        Guid rootId = snapshot.Metadata.RootGroupId ?? throw new InvalidDataException("Il vault non contiene l’identificatore della radice.");
        Dictionary<Guid, PwGroup> groups = snapshot.Groups.ToDictionary(group => group.Id);
        if (!groups.TryGetValue(rootId, out PwGroup? root) || !root.IsRoot || root.ParentId.HasValue)
            throw new InvalidDataException("La gerarchia del vault non contiene una radice valida.");
        if (snapshot.Entries.Count > MaximumEntries || groups.Count is < 1 or > MaximumGroups + 1)
            throw new InvalidDataException("Il file XML KeePass supporta al massimo 100.000 voci e 10.000 gruppi più la radice.");
        PwCustomIcon.ValidateCollection(snapshot.Metadata.CustomIcons);
        var customIconIds = snapshot.Metadata.CustomIcons.Select(icon => icon.Uuid).ToHashSet();

        Dictionary<Guid, PwGroup[]> children = snapshot.Groups.Where(group => group.ParentId.HasValue)
            .GroupBy(group => group.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray());
        var activeIds = new HashSet<Guid>();
        Guid? recycleBinId = snapshot.Metadata.RecycleBinGroupId ?? snapshot.Groups.FirstOrDefault(group => group.IsRecycleBin)?.Id;
        if (recycleBinId == rootId)
            throw new InvalidDataException("La radice del vault non può essere il cestino.");
        var reached = new HashSet<Guid>();

        void Visit(PwGroup group, int depth, bool excluded)
        {
            token.ThrowIfCancellationRequested();
            if (depth > MaximumDepth) throw new InvalidDataException("La gerarchia XML KeePass supera i 63 livelli supportati.");
            if (!reached.Add(group.Id)) throw new InvalidDataException("La gerarchia del vault contiene gruppi duplicati o ciclici.");
            bool isExcluded = excluded;
            if (!isExcluded)
            {
                ValidateGroupName(group.Name, allowEmpty: group.IsRoot);
                if ((group.Notes ?? string.Empty).Length > PwGroup.MaximumNotesLength)
                    throw new InvalidDataException($"Le note del gruppo superano {PwGroup.MaximumNotesLength} unità UTF-16.");
                if ((group.Tags ?? string.Empty).Length > PwGroup.MaximumTagsLength || (group.Tags ?? string.Empty).Any(char.IsControl))
                    throw new InvalidDataException("I tag del gruppo superano il limite o contengono caratteri di controllo.");
                if (group.UsageCount < 0)
                    throw new InvalidDataException("Il contatore di utilizzo KeePass del gruppo non può essere negativo.");
                ValidateCustomIconReference(group.CustomIconUuid, customIconIds);
                activeIds.Add(group.Id);
            }
            if (!children.TryGetValue(group.Id, out PwGroup[]? descendants)) return;
            foreach (PwGroup child in descendants) Visit(child, depth + 1, isExcluded);
        }

        Visit(root, 0, excluded: false);
        if (reached.Count != groups.Count)
            throw new InvalidDataException("Il vault contiene gruppi orfani o non raggiungibili dalla radice.");

        Dictionary<Guid, PwEntry[]> entriesByGroup = snapshot.Entries.Where(entry => activeIds.Contains(entry.GroupId))
            .GroupBy(entry => entry.GroupId)
            .ToDictionary(group => group.Key, group => group.OrderBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase).ToArray());
        foreach (PwEntry entry in snapshot.Entries)
            if (!groups.ContainsKey(entry.GroupId)) throw new InvalidDataException("Una voce del vault non appartiene a un gruppo valido.");
        try
        {
            VaultMetadata.ValidateKeePassMemoryProtection(snapshot.Metadata.KeePassMemoryProtection);
            VaultMetadata.ValidateKeePassDatabaseProvenance(snapshot.Metadata.KeePassGenerator,
                snapshot.Metadata.KeePassMasterKeyChanged, snapshot.Metadata.KeePassMasterKeyChangeRec,
                snapshot.Metadata.KeePassMasterKeyChangeForce, snapshot.Metadata.KeePassMaintenanceHistoryDays,
                snapshot.Metadata.KeePassDatabaseColor);
        }
        catch (ArgumentOutOfRangeException error)
        {
            throw new InvalidDataException("I metadata KeePass non sono validi per l’esportazione XML.", error);
        }
        KeePassCustomData.Validate(snapshot.Metadata.KeePassCustomData, "KeePass metadata CustomData");
        try { VaultMetadata.ValidateKeePassDeletedObjects(snapshot.Metadata.KeePassDeletedObjects); }
        catch (ArgumentException error) { throw new InvalidDataException("I tombstone DeletedObjects KeePass non sono validi per l’esportazione XML.", error); }
        if (snapshot.Metadata.KeePassLastSelectedGroupId is Guid selectedGroup && !activeIds.Contains(selectedGroup) ||
            snapshot.Metadata.KeePassLastTopVisibleGroupId is Guid topVisibleGroup && !activeIds.Contains(topVisibleGroup))
            throw new InvalidDataException("Il riferimento di navigazione al gruppo KeePass non appartiene all’XML esportato.");
        var activeEntryIds = entriesByGroup.Values.SelectMany(entries => entries).Select(entry => entry.Id).ToHashSet();
        if (snapshot.Metadata.KeePassLastSelectedEntryId is Guid selectedEntry && !activeEntryIds.Contains(selectedEntry) ||
            snapshot.Metadata.KeePassLastTopVisibleEntryId is Guid topVisibleEntry && !activeEntryIds.Contains(topVisibleEntry))
            throw new InvalidDataException("Il riferimento di navigazione alla voce KeePass non appartiene all’XML esportato.");

        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".SQLitePass-keepass-xml-export-" + Guid.NewGuid().ToString("N") + ".tmp");
        long attachmentBytes = 0;
        int writtenEntries = 0;
        try
        {
            using (var file = new FileStream(temporary, FileExportSafety.PrivateFileOptions(FileOptions.WriteThrough)))
            using (var output = new BoundedOutputStream(file, MaximumOutputBytes, token))
            using (XmlWriter writer = XmlWriter.Create(output, new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                Indent = true,
                CheckCharacters = true,
                CloseOutput = false,
                NewLineHandling = NewLineHandling.Entitize
            }))
            {
                writer.WriteStartDocument(standalone: true);
                writer.WriteStartElement("KeePassFile");
                WriteMetadata(writer);
                writer.WriteStartElement("Root");
                WriteGroup(writer, root, depth: 0, inheritedGroupSequence: null);
                progress?.Report(writtenEntries);
                writer.WriteStartElement("DeletedObjects");
                foreach (KeePassDeletedObject deleted in snapshot.Metadata.KeePassDeletedObjects)
                {
                    writer.WriteStartElement("Object");
                    writer.WriteElementString("UUID", Uuid(deleted.Uuid));
                    WriteDate(writer, "DeletionTime", deleted.DeletedAt);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteEndDocument();
                writer.Flush();
                file.Flush(flushToDisk: true);
            }

            token.ThrowIfCancellationRequested();
            FileExportSafety.RejectDatabaseDestination(destination);
            if (File.Exists(destination)) File.Replace(temporary, destination, null);
            else File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        void WriteMetadata(XmlWriter writer)
        {
            writer.WriteStartElement("Meta");
            writer.WriteElementString("Generator", snapshot.Metadata.KeePassGenerator ?? "SQLitePass");
            WriteOptionalDate(writer, "SettingsChanged", snapshot.Metadata.KeePassSettingsChanged);
            writer.WriteElementString("DatabaseName", snapshot.Metadata.VaultName);
            WriteOptionalDate(writer, "DatabaseNameChanged", snapshot.Metadata.KeePassDatabaseNameChanged);
            writer.WriteElementString("DatabaseDescription", snapshot.Metadata.Description);
            WriteOptionalDate(writer, "DatabaseDescriptionChanged", snapshot.Metadata.KeePassDatabaseDescriptionChanged);
            writer.WriteElementString("DefaultUserName", snapshot.Metadata.DefaultUserName);
            WriteOptionalDate(writer, "DefaultUserNameChanged", snapshot.Metadata.KeePassDefaultUserNameChanged);
            writer.WriteElementString("MaintenanceHistoryDays", (snapshot.Metadata.KeePassMaintenanceHistoryDays ?? 365).ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString("Color", snapshot.Metadata.KeePassDatabaseColor ?? string.Empty);
            if (snapshot.Metadata.KeePassCustomData.Count > 0)
            {
                writer.WriteStartElement("CustomData");
                foreach (var (key, value) in snapshot.Metadata.KeePassCustomData)
                {
                    writer.WriteStartElement("Item");
                    writer.WriteElementString("Key", key);
                    writer.WriteElementString("Value", value);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
            WriteOptionalDate(writer, "MasterKeyChanged", snapshot.Metadata.KeePassMasterKeyChanged);
            writer.WriteElementString("MasterKeyChangeRec", (snapshot.Metadata.KeePassMasterKeyChangeRec ?? -1).ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString("MasterKeyChangeForce", (snapshot.Metadata.KeePassMasterKeyChangeForce ?? -1).ToString(CultureInfo.InvariantCulture));
            if (snapshot.Metadata.KeePassMasterKeyChangeForceOnce)
                writer.WriteElementString("MasterKeyChangeForceOnce", "True");
            if (snapshot.Metadata.CustomIcons.Count > 0)
            {
                writer.WriteStartElement("CustomIcons");
                foreach (PwCustomIcon icon in snapshot.Metadata.CustomIcons)
                {
                    writer.WriteStartElement("Icon");
                    writer.WriteElementString("UUID", Uuid(icon.Uuid));
                    writer.WriteStartElement("Data");
                    writer.WriteBase64(icon.Data, 0, icon.Data.Length);
                    writer.WriteEndElement();
                    writer.WriteElementString("Name", icon.Name);
                    if (icon.LastModificationTime.HasValue)
                        WriteDate(writer, "LastModificationTime", icon.LastModificationTime.Value);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
            writer.WriteStartElement("MemoryProtection");
            PwStandardFieldProtection memoryProtection = snapshot.Metadata.KeePassMemoryProtection ?? PwStandardFieldProtection.Password;
            writer.WriteElementString("ProtectTitle", memoryProtection.HasFlag(PwStandardFieldProtection.Title) ? "True" : "False");
            writer.WriteElementString("ProtectUserName", memoryProtection.HasFlag(PwStandardFieldProtection.UserName) ? "True" : "False");
            writer.WriteElementString("ProtectPassword", memoryProtection.HasFlag(PwStandardFieldProtection.Password) ? "True" : "False");
            writer.WriteElementString("ProtectURL", memoryProtection.HasFlag(PwStandardFieldProtection.Url) ? "True" : "False");
            writer.WriteElementString("ProtectNotes", memoryProtection.HasFlag(PwStandardFieldProtection.Notes) ? "True" : "False");
            writer.WriteEndElement();
            Guid? recycleBinId = snapshot.Metadata.RecycleBinGroupId ?? snapshot.Groups.FirstOrDefault(g => g.IsRecycleBin)?.Id;
            bool recycleEnabled = snapshot.Metadata.KeePassRecycleBinEnabled ?? recycleBinId.HasValue;
            bool retainedTrash = recycleBinId.HasValue && (snapshot.Groups.Any(g => g.ParentId == recycleBinId) ||
                snapshot.Entries.Any(e => e.GroupId == recycleBinId));
            writer.WriteElementString("RecycleBinEnabled", recycleEnabled ? "True" : "False");
            if (recycleBinId.HasValue && (recycleEnabled || retainedTrash)) writer.WriteElementString("RecycleBinUUID", Uuid(recycleBinId.Value));
            WriteOptionalDate(writer, "RecycleBinChanged", snapshot.Metadata.KeePassRecycleBinChanged);
            Guid? templatesGroupId = snapshot.Groups.SingleOrDefault(g => g.IsEntryTemplatesGroup)?.Id;
            writer.WriteElementString("EntryTemplatesGroup", Uuid(templatesGroupId ?? Guid.Empty));
            WriteOptionalDate(writer, "EntryTemplatesGroupChanged", snapshot.Metadata.KeePassEntryTemplatesGroupChanged);
            writer.WriteElementString("HistoryMaxItems", snapshot.Metadata.EffectiveHistoryMaxItems.ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString("HistoryMaxSize", snapshot.Metadata.EffectiveHistoryMaxSize.ToString(CultureInfo.InvariantCulture));
            WriteOptionalUuid(writer, "LastSelectedGroup", snapshot.Metadata.KeePassLastSelectedGroupId);
            WriteOptionalUuid(writer, "LastTopVisibleGroup", snapshot.Metadata.KeePassLastTopVisibleGroupId);
            WriteOptionalUuid(writer, "LastSelectedEntry", snapshot.Metadata.KeePassLastSelectedEntryId);
            WriteOptionalUuid(writer, "LastTopVisibleEntry", snapshot.Metadata.KeePassLastTopVisibleEntryId);
            writer.WriteStartElement("Binaries");
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        void WriteGroup(XmlWriter writer, PwGroup group, int depth, string? inheritedGroupSequence)
        {
            token.ThrowIfCancellationRequested();
            if (depth > MaximumDepth) throw new InvalidDataException("La gerarchia XML KeePass supera i 63 livelli supportati.");
            writer.WriteStartElement("Group");
            writer.WriteElementString("UUID", Uuid(group.Id));
            writer.WriteElementString("Name", group.Name);
            writer.WriteElementString("Notes", group.Notes ?? string.Empty);
            if (!string.IsNullOrEmpty(group.Tags)) writer.WriteElementString("Tags", group.Tags);
            writer.WriteElementString("IconID", StandardGroupIcon(group.IconIndex).ToString(CultureInfo.InvariantCulture));
            WriteGroupTimes(writer, group);
            if (group.CustomIconUuid != Guid.Empty)
                writer.WriteElementString("CustomIconUUID", Uuid(group.CustomIconUuid));
            writer.WriteElementString("IsExpanded", XmlConvert.ToString(group.IsExpanded));
            if (group.KeePassLastTopVisibleEntryId is Guid visibleEntry)
            {
                if (!entriesByGroup.TryGetValue(group.Id, out PwEntry[]? visibleEntries) || !visibleEntries.Any(e => e.Id == visibleEntry))
                    throw new InvalidDataException("La voce visibile del gruppo KeePass non appartiene al gruppo.");
                WriteOptionalUuid(writer, "LastTopVisibleEntry", visibleEntry);
            }
            writer.WriteElementString("DefaultAutoTypeSequence", group.DefaultAutoTypeSequence ?? string.Empty);
            string? effectiveSequence = group.DefaultAutoTypeSequence ?? inheritedGroupSequence;
            bool disabledTrash = !(snapshot.Metadata.KeePassRecycleBinEnabled ?? recycleBinId.HasValue) &&
                (group.Id == recycleBinId || group.IsRecycleBin);
            writer.WriteElementString("EnableAutoType", disabledTrash ? "False" : group.EnableAutoType.HasValue
                ? (group.EnableAutoType.Value ? "True" : "False") : "Null");
            writer.WriteElementString("EnableSearching", disabledTrash ? "False" : group.EnableSearching.HasValue
                ? (group.EnableSearching.Value ? "True" : "False") : "Null");
            KeePassCustomData.Validate(group.CustomData, nameof(group.CustomData));
            if (group.CustomData.Count > 0)
            {
                writer.WriteStartElement("CustomData");
                foreach (var (key, value) in group.CustomData)
                {
                    writer.WriteStartElement("Item");
                    writer.WriteElementString("Key", key);
                    writer.WriteElementString("Value", value);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }

            if (entriesByGroup.TryGetValue(group.Id, out PwEntry[]? entries))
            {
                foreach (PwEntry entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    WriteEntry(writer, entry, effectiveSequence, includeHistory: true);
                    writtenEntries++;
                    if (writtenEntries == 1 || writtenEntries % 100 == 0) progress?.Report(writtenEntries);
                }
            }
            if (children.TryGetValue(group.Id, out PwGroup[]? descendants))
                foreach (PwGroup child in descendants)
                    if (activeIds.Contains(child.Id)) WriteGroup(writer, child, depth + 1, effectiveSequence);
            writer.WriteEndElement();
        }

        void WriteEntry(XmlWriter writer, PwEntry entry, string? inheritedGroupSequence, bool includeHistory)
        {
            ValidateEntry(entry);
            writer.WriteStartElement("Entry");
            writer.WriteElementString("UUID", Uuid(entry.Id));
            writer.WriteElementString("IconID", StandardEntryIcon(entry.IconIndex).ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString("Tags", entry.Tags ?? string.Empty);
            writer.WriteElementString("ForegroundColor", entry.ForegroundColor ?? string.Empty);
            writer.WriteElementString("BackgroundColor", entry.BackgroundColor ?? string.Empty);
            WriteEntryTimes(writer, entry);
            if (entry.CustomIconUuid != Guid.Empty)
            {
                ValidateCustomIconReference(entry.CustomIconUuid, customIconIds);
                writer.WriteElementString("CustomIconUUID", Uuid(entry.CustomIconUuid));
            }
            WriteString(writer, "Title", entry.Title, StandardFieldProtected(entry, PwStandardFieldProtection.Title, legacyDefault: false));
            WriteString(writer, "UserName", entry.UserName, StandardFieldProtected(entry, PwStandardFieldProtection.UserName, legacyDefault: false));
            WriteString(writer, "Password", entry.Password, StandardFieldProtected(entry, PwStandardFieldProtection.Password, legacyDefault: true));
            WriteString(writer, "URL", entry.Url, StandardFieldProtected(entry, PwStandardFieldProtection.Url, legacyDefault: false));
            writer.WriteElementString("OverrideURL", entry.OverrideUrl);
            WriteString(writer, "Notes", entry.Notes, StandardFieldProtected(entry, PwStandardFieldProtection.Notes, legacyDefault: false));
            foreach (PwCustomField field in entry.CustomFields)
                WriteString(writer, field.Key, field.Value, field.IsProtected);
            KeePassCustomData.Validate(entry.CustomData, nameof(entry.CustomData));
            if (entry.CustomData.Count > 0)
            {
                writer.WriteStartElement("CustomData");
                foreach (var (key, value) in entry.CustomData)
                {
                    writer.WriteStartElement("Item");
                    writer.WriteElementString("Key", key);
                    writer.WriteElementString("Value", value);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
            WriteAutoType(writer, entry, inheritedGroupSequence);
            WriteAttachments(writer, entry.Attachments, ref attachmentBytes);

            if (includeHistory)
            {
                writer.WriteStartElement("History");
                foreach (PwEntryHistory history in entry.History)
                {
                    token.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(history.SnapshotJson))
                        throw new InvalidDataException("Una revisione dello storico non contiene una copia dati valida.");
                    PwEntry snapshot = EntrySerialization.Deserialize(history.SnapshotJson);
                    try
                    {
                        snapshot.Id = entry.Id;
                        snapshot.UpdatedAt = Utc(history.SavedAt);
                        WriteEntry(writer, snapshot, inheritedGroupSequence, includeHistory: false);
                    }
                    finally { snapshot.ClearSecrets(); }
                }
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
        }
    }

    private static void ValidateEntry(PwEntry entry)
    {
        if (entry.UsageCount < 0) throw new InvalidDataException("Il contatore di utilizzo della voce KeePass non può essere negativo.");
        try
        {
            PwEntry.ValidateColor(entry.ForegroundColor, nameof(entry.ForegroundColor));
            PwEntry.ValidateColor(entry.BackgroundColor, nameof(entry.BackgroundColor));
        }
        catch (ArgumentException error) { throw new InvalidDataException("Il colore della voce non è valido.", error); }
        if (entry.CustomFields.Count > MaximumCustomFields)
            throw new InvalidDataException("L’esportazione XML KeePass supporta al massimo 256 campi personalizzati per voce.");
        var keys = new HashSet<string>(new[] { "Title", "UserName", "Password", "URL", "Notes" }, StringComparer.OrdinalIgnoreCase);
        foreach (PwCustomField field in entry.CustomFields)
            if (string.IsNullOrWhiteSpace(field.Key) || field.Key.Length > 256 || !keys.Add(field.Key))
                throw new InvalidDataException("Una voce contiene un nome di campo vuoto, troppo lungo o duplicato.");
    }

    private static void ValidateCustomIconReference(Guid uuid, IReadOnlySet<Guid> knownIcons)
    {
        if (uuid != Guid.Empty && !knownIcons.Contains(uuid))
            throw new InvalidDataException("Una voce o un gruppo riferisce un’icona personalizzata assente dal catalogo.");
    }

    private static void ValidateGroupName(string name, bool allowEmpty)
    {
        if ((!allowEmpty && string.IsNullOrWhiteSpace(name)) || name.Length > 256 || name.Any(char.IsControl))
            throw new InvalidDataException("Il vault contiene un nome di cartella non valido per l’esportazione XML KeePass.");
    }

    private static void WriteGroupTimes(XmlWriter writer, PwGroup group)
    {
        writer.WriteStartElement("Times");
        WriteDate(writer, "CreationTime", group.CreatedAt);
        WriteDate(writer, "LastModificationTime", group.UpdatedAt);
        WriteDate(writer, "LastAccessTime", group.LastAccessAt ?? group.UpdatedAt);
        WriteDate(writer, "ExpiryTime", group.ExpiryDate ?? group.UpdatedAt);
        writer.WriteElementString("Expires", XmlConvert.ToString(group.ExpiryDate.HasValue));
        writer.WriteElementString("UsageCount", group.UsageCount.ToString(CultureInfo.InvariantCulture));
        WriteDate(writer, "LocationChanged", group.LocationChangedAt ?? group.UpdatedAt);
        writer.WriteEndElement();
    }

    private static void WriteEntryTimes(XmlWriter writer, PwEntry entry)
    {
        writer.WriteStartElement("Times");
        WriteDate(writer, "CreationTime", entry.CreatedAt);
        WriteDate(writer, "LastModificationTime", entry.UpdatedAt);
        WriteDate(writer, "LastAccessTime", entry.LastAccessAt);
        WriteDate(writer, "ExpiryTime", entry.ExpiryDate ?? entry.UpdatedAt);
        writer.WriteElementString("Expires", XmlConvert.ToString(entry.ExpiryDate.HasValue));
        writer.WriteElementString("UsageCount", entry.UsageCount.ToString(CultureInfo.InvariantCulture));
        WriteDate(writer, "LocationChanged", entry.LocationChangedAt ?? entry.UpdatedAt);
        writer.WriteEndElement();
    }

    private static void WriteDate(XmlWriter writer, string name, DateTime value) =>
        writer.WriteElementString(name, XmlConvert.ToString(Utc(value), XmlDateTimeSerializationMode.Utc));

    private static void WriteOptionalDate(XmlWriter writer, string name, DateTime? value)
    {
        if (value.HasValue) WriteDate(writer, name, value.Value);
    }

    private static void WriteOptionalUuid(XmlWriter writer, string name, Guid? value)
    {
        if (value.HasValue) writer.WriteElementString(name, Uuid(value.Value));
    }

    private static void WriteString(XmlWriter writer, string key, string? value, bool protectInMemory)
    {
        writer.WriteStartElement("String");
        writer.WriteElementString("Key", key);
        writer.WriteStartElement("Value");
        if (protectInMemory) writer.WriteAttributeString("ProtectInMemory", "True");
        writer.WriteString(value ?? string.Empty);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static bool StandardFieldProtected(PwEntry entry, PwStandardFieldProtection field, bool legacyDefault) =>
        entry.StandardFieldProtection is { } protection ? protection.HasFlag(field) : legacyDefault;

    private static void WriteAttachments(XmlWriter writer, IEnumerable<PwAttachment> attachments, ref long totalBytes)
    {
        foreach (PwAttachment attachment in attachments)
        {
            if (string.IsNullOrWhiteSpace(attachment.FileName) || attachment.FileName.Length > 256)
                throw new InvalidDataException("Il vault contiene un nome di allegato vuoto o troppo lungo.");
            if (attachment.Data.LongLength > MaximumAttachmentBytes)
                throw new InvalidDataException("Un allegato KeePass XML supera il limite di 20 MiB.");
            if (attachment.Data.LongLength > MaximumTotalAttachmentBytes - totalBytes)
                throw new InvalidDataException("Gli allegati KeePass XML superano il limite complessivo di 64 MiB.");
            totalBytes += attachment.Data.LongLength;

            writer.WriteStartElement("Binary");
            writer.WriteElementString("Key", attachment.FileName);
            writer.WriteStartElement("Value");
            writer.WriteBase64(attachment.Data, 0, attachment.Data.Length);
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
    }

    private static void WriteAutoType(XmlWriter writer, PwEntry entry, string? inheritedGroupSequence)
    {
        writer.WriteStartElement("AutoType");
        writer.WriteElementString("Enabled", XmlConvert.ToString(entry.AutoTypeEnabled));
        writer.WriteElementString("DefaultSequence", AutoTypeService.ExportDefaultSequence(entry, inheritedGroupSequence));
        writer.WriteElementString("DataTransferObfuscation", XmlConvert.ToString(entry.AutoTypeDataTransferObfuscation));
        foreach (var association in entry.AutoTypeAssociations)
        {
            writer.WriteStartElement("Association");
            writer.WriteElementString("Window", association.Window);
            writer.WriteElementString("KeystrokeSequence", AutoTypeService.EscapeLegacyKeysForKeePass(
                association.Sequence, entry.AutoTypeUseKeePassModifiers, entry.AutoTypeUseKeePassEnterAlias));
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
    }

    private static string Uuid(Guid value) => Convert.ToBase64String(GuidRfc4122.ToBytes(value));
    private static int StandardGroupIcon(int value) => value is >= 0 and <= 68 ? value : 48;
    private static int StandardEntryIcon(int value) => value is >= 0 and <= 68 ? value : 0;

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private sealed class BoundedOutputStream(Stream inner, long maximumBytes, CancellationToken token) : Stream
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
                throw new InvalidDataException("Il file KeePass XML supera il limite di esportazione di 32 MiB.");
            inner.Write(buffer);
            _written += buffer.Length;
        }
    }
}
