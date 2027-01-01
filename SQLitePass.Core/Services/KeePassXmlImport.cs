using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using DgNet.Keepass;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class ImportExportService
{
    private const int MaximumKeePassXmlBytes = 32 * 1024 * 1024;
    private const int MaximumKeePassXmlEntries = 100_000;
    private const int MaximumKeePassXmlGroups = 10_000;
    private const int MaximumKeePassXmlDepth = 63;
    private const int MaximumKeePassXmlCustomFields = 256;
    private const int MaximumKeePassXmlHistoryItems = 100_000;
    private const long MaximumKeePassXmlAttachmentBytes = 64L * 1024 * 1024;
    private const int MaximumKeePassXmlCustomIconBase64Characters = ((PwCustomIcon.MaximumDataBytes + 2) / 3) * 4;

    /// <summary>Imports an unencrypted KeePass 2.x XML export into new entries.</summary>
    public static List<PwEntry> ImportFromKeePassXml(string xml, Guid defaultGroupId, CancellationToken cancellationToken = default)
    {
        using var plan = ImportKeePassXmlWithMetadata(xml, defaultGroupId, cancellationToken);
        return plan.TakeEntries();
    }

    public static VaultFileImportPlan ImportKeePassXmlWithMetadata(string xml, Guid defaultGroupId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (xml.Length > MaximumKeePassXmlBytes || System.Text.Encoding.UTF8.GetByteCount(xml) > MaximumKeePassXmlBytes)
            throw new InvalidDataException("L’XML KeePass supera il limite di importazione di 32 MiB.");

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumKeePassXmlBytes,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        };

        using (var depthReader = XmlReader.Create(new StringReader(xml), settings))
        {
            while (depthReader.Read())
                if (depthReader.Depth > MaximumKeePassXmlDepth + 16)
                    throw new InvalidDataException("L’XML KeePass supera la profondità strutturale supportata.");
        }

        using var stringReader = new StringReader(xml);
        using var reader = XmlReader.Create(stringReader, settings);
        XDocument document = XDocument.Load(reader, LoadOptions.None);
        XElement root = document.Root ?? throw new InvalidDataException("Il file XML è vuoto.");
        if (root.Name != XName.Get("KeePassFile"))
            throw new InvalidDataException("Il file non è un’esportazione XML KeePass 2.x.");

        int unsupportedXml2Fields = KdbxXmlReader.CountUnrepresented(root, plaintext: true);
        unsupportedXml2Fields += root.Descendants("History").Sum(history => Math.Max(0, history.Elements("Entry").Count() - 50));
        XElement dataRoot = SingleChild(root, "Root", required: true)!;
        XElement sourceRootGroup = SingleChild(dataRoot, "Group", required: true)!;
        XElement? meta = SingleChild(root, "Meta", required: false);
        Guid? recycleBinId = ReadUuid(meta is null ? null : SingleChild(meta, "RecycleBinUUID", required: false));
        Guid? templatesGroupId = ReadUuid(meta is null ? null : SingleChild(meta, "EntryTemplatesGroup", required: false));
        if (templatesGroupId == Guid.Empty) templatesGroupId = null;
        XElement?[] deletedLocations = [SingleChild(dataRoot, "DeletedObjects", required: false),
            SingleChild(root, "DeletedObjects", required: false),
            meta is null ? null : SingleChild(meta, "DeletedObjects", required: false)];
        if (deletedLocations.Count(element => element != null) > 1)
            throw new InvalidDataException("L’XML KeePass contiene più sezioni DeletedObjects.");
        KeePassXmlImportMetadata? sourceMetadata = ReadMetadata(meta, recycleBinId, templatesGroupId,
            deletedLocations.FirstOrDefault(element => element != null));
        IReadOnlyList<string>? templatesGroupPath = null;
        bool templatesGroupReferenceUnsupported = false;
        string? sourceRootAutoTypeSequence = null;
        bool? sourceRootEnableAutoType = null;
        bool? sourceRootEnableSearching = null;
        string sourceRootNotes = string.Empty;
        string sourceRootTags = string.Empty;
        var sourceRootCustomData = new Dictionary<string, string>(StringComparer.Ordinal);
        List<PwCustomIcon> customIcons = [];
        Dictionary<string, byte[]> binaryPool = new(StringComparer.Ordinal);
        var entries = new List<PwEntry>();
        var recycleBinEntries = new List<PwEntry>();
        var groups = new List<VaultImportGroup>();
        var recycleBinGroups = new List<VaultImportGroup>();
        int groupCount = 0;
        int entryCount = 0;
        int historyItemCount = 0;
        long materializedAttachmentBytes = 0;

        try
        {
            binaryPool = ReadBinaryPool(meta, cancellationToken);
            customIcons = ReadCustomIcons(meta, cancellationToken);
            WalkGroup(sourceRootGroup, [], [], [], [], depth: 0, root: true, recycleBinDepth: null, sortOrder: 0);
            if (templatesGroupId.HasValue && templatesGroupPath == null) templatesGroupReferenceUnsupported = true;
            return new VaultFileImportPlan(entries, templatesGroupPath, templatesGroupReferenceUnsupported,
                sourceRootEnableAutoType, sourceRootEnableSearching, groups, sourceRootNotes, customIcons, sourceRootTags,
                sourceMetadata, sourceRootCustomData, recycleBinEntries, recycleBinGroups, unsupportedXml2Fields: unsupportedXml2Fields);
        }
        catch
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
            entries.Clear();
            foreach (PwEntry entry in recycleBinEntries) entry.ClearSecrets();
            recycleBinEntries.Clear();
            foreach (VaultImportGroup importedGroup in groups) { importedGroup.ClearNotes(); importedGroup.ClearTags(); importedGroup.ClearCustomData(); }
            foreach (VaultImportGroup importedGroup in recycleBinGroups) { importedGroup.ClearNotes(); importedGroup.ClearTags(); importedGroup.ClearCustomData(); }
            foreach (PwCustomIcon icon in customIcons) icon.Clear();
            customIcons.Clear();
            sourceRootNotes = string.Empty;
            sourceRootTags = string.Empty;
            sourceRootCustomData.Clear();
            sourceMetadata?.Dispose();
            sourceMetadata = null;
            throw;
        }
        finally
        {
            foreach (byte[] bytes in binaryPool.Values) CryptographicOperations.ZeroMemory(bytes);
        }

        void WalkGroup(XElement group, IReadOnlyList<string> parentPath, IReadOnlyList<string?> parentSequences,
            IReadOnlyList<bool?> parentAutoTypeRules, IReadOnlyList<bool?> parentSearchRules,
            int depth, bool root, int? recycleBinDepth, int sortOrder)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth > MaximumKeePassXmlDepth)
                throw new InvalidDataException("La gerarchia XML KeePass supera i 63 livelli supportati.");

            Guid? groupId = ReadUuid(SingleChild(group, "UUID", required: false));
            string name = ReadText(group, "Name", required: !root) ?? string.Empty;
            IReadOnlyList<string> currentPath = root ? parentPath : parentPath.Append(ValidateGroupName(name)).ToArray();
            if (!recycleBinDepth.HasValue && groupId.HasValue && groupId == recycleBinId)
                recycleBinDepth = currentPath.Count;
            bool trash = recycleBinDepth.HasValue;
            string? groupSequence = ReadText(group, "DefaultAutoTypeSequence", required: false);
            string groupNotes = ReadText(group, "Notes", required: false) ?? string.Empty;
            string groupTags = ReadText(group, "Tags", required: false) ?? string.Empty;
            var groupCustomData = new Dictionary<string, string>(StringComparer.Ordinal);
            ReadCustomData(SingleChild(group, "CustomData", required: false), groupCustomData);
            int groupIconIndex = ReadInteger(group, "Icon", ReadInteger(group, "IconID", 0));
            bool groupIsExpanded = ReadBoolean(group, "IsExpanded", defaultValue: true);
            Guid groupIconUuid = ReadUuid(SingleChild(group, "CustomIconUUID", required: false)) ?? Guid.Empty;
            bool? groupAutoType = ReadNullableBoolean(group, "EnableAutoType");
            bool? groupSearching = ReadNullableBoolean(group, "EnableSearching");
            XElement? groupTimes = SingleChild(group, "Times", required: false);
            DateTime groupCreated = ReadDate(groupTimes, "CreationTime") ?? DateTime.UtcNow;
            DateTime groupUpdated = ReadDate(groupTimes, "LastModificationTime") ?? groupCreated;
            DateTime? groupAccessed = ReadDate(groupTimes, "LastAccessTime");
            bool groupExpires = ReadBoolean(groupTimes, "Expires", defaultValue: false);
            DateTime? groupExpiry = groupExpires ? ReadDate(groupTimes, "ExpiryTime") : null;
            int groupUsage = ReadInteger(groupTimes, "UsageCount", 0);
            DateTime? groupLocationChanged = ReadDate(groupTimes, "LocationChanged");
            if (groupUsage < 0)
                throw new InvalidDataException("Il contatore di utilizzo del gruppo XML KeePass non può essere negativo.");
            if (groupSequence?.Length > 4096)
                throw new InvalidDataException("La sequenza Auto-Type predefinita di un gruppo supera 4096 caratteri.");
            if (groupNotes.Length > PwGroup.MaximumNotesLength)
                throw new InvalidDataException($"Le note del gruppo XML KeePass superano {PwGroup.MaximumNotesLength} unità UTF-16.");
            if (groupTags.Length > PwGroup.MaximumTagsLength || groupTags.Any(char.IsControl))
                throw new InvalidDataException("I tag del gruppo XML KeePass non sono validi.");
            if (groupIconIndex is < 0 or > 68)
                throw new InvalidDataException("L’indice icona standard del gruppo XML KeePass non è supportato.");
            if (root) sourceRootNotes = groupNotes;
            if (root) sourceRootTags = groupTags;
            if (root) foreach (var (key, value) in groupCustomData) sourceRootCustomData.Add(key, value);
            if (root) sourceRootAutoTypeSequence = groupSequence;
            if (root) { sourceRootEnableAutoType = groupAutoType; sourceRootEnableSearching = groupSearching; }
            IReadOnlyList<string?> currentSequences = root ? parentSequences :
                parentSequences.Append(string.IsNullOrWhiteSpace(groupSequence) ? null : groupSequence).ToArray();
            IReadOnlyList<bool?> currentAutoTypeRules = root ? parentAutoTypeRules :
                parentAutoTypeRules.Append(groupAutoType).ToArray();
            IReadOnlyList<bool?> currentSearchRules = root ? parentSearchRules :
                parentSearchRules.Append(groupSearching).ToArray();
            if (groupId.HasValue && groupId == templatesGroupId)
            {
                if (root || trash || templatesGroupPath != null)
                {
                    templatesGroupReferenceUnsupported = true;
                    templatesGroupPath = null;
                }
                else templatesGroupPath = currentPath;
            }
            if (!root && ++groupCount > MaximumKeePassXmlGroups)
                throw new InvalidDataException("Il file XML KeePass supera il limite di 10.000 gruppi.");
            if (!root && (!trash || currentPath.Count > recycleBinDepth))
            {
                IReadOnlyList<string> importPath = trash ? currentPath.Skip(recycleBinDepth!.Value).ToArray() : currentPath.ToArray();
                var importedGroup = new VaultImportGroup(importPath,
                    string.IsNullOrWhiteSpace(groupSequence) ? null : groupSequence, groupAutoType, groupSearching, groupNotes,
                    groupIconUuid, groupCreated, groupUpdated, groupIconIndex, groupIsExpanded, Tags: groupTags,
                    LastAccessAt: groupAccessed, ExpiryDate: groupExpiry, UsageCount: groupUsage,
                    LocationChangedAt: groupLocationChanged, SortOrder: sortOrder, CustomData: groupCustomData,
                    SourceKeePassUuid: groupId,
                LastTopVisibleEntrySourceKeePassUuid: ReadUuid(SingleChild(group, "LastTopVisibleEntry", required: false)) is Guid visible && visible != Guid.Empty ? visible : null);
                (trash ? recycleBinGroups : groups).Add(importedGroup);
            }

            var childNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (entryElement, sourceEntryOrder) in Children(group, "Entry").Select((entry, index) => (entry, index)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++entryCount > MaximumKeePassXmlEntries)
                    throw new InvalidDataException("Il file XML KeePass supera il limite di 100.000 voci.");
                PwEntry imported = ReadEntry(entryElement, currentPath, currentSequences, currentAutoTypeRules, currentSearchRules,
                    sourceRootAutoTypeSequence, includeHistory: true);
                imported.KeePassSortOrder = sourceEntryOrder;
                if (trash)
                {
                    imported.SourceGroupPath = null;
                    int offset = recycleBinDepth!.Value;
                    imported.SourceGroupSegments = currentPath.Skip(offset).ToArray();
                    imported.SourceGroupDefaultAutoTypeSequences = currentSequences.Skip(offset).ToArray();
                    imported.SourceGroupAutoTypeRules = currentAutoTypeRules.Skip(offset).ToArray();
                    imported.SourceGroupSearchRules = currentSearchRules.Skip(offset).ToArray();
                    recycleBinEntries.Add(imported);
                }
                else entries.Add(imported);
            }
            foreach (var (child, childIndex) in Children(group, "Group").Select((child, index) => (child, index)))
            {
                string childName = ValidateGroupName(ReadText(child, "Name", required: true)!);
                if (!childNames.Add(childName))
                    throw new InvalidDataException("Il file XML KeePass contiene gruppi omonimi allo stesso livello, non importabili senza unirli.");
                WalkGroup(child, currentPath, currentSequences, currentAutoTypeRules, currentSearchRules,
                    depth + 1, root: false, recycleBinDepth, childIndex);
            }
        }

        PwEntry ReadEntry(XElement element, IReadOnlyList<string> groupPath,
            IReadOnlyList<string?> groupDefaultAutoTypeSequences, IReadOnlyList<bool?> groupAutoTypeRules,
            IReadOnlyList<bool?> groupSearchRules, string? rootDefaultAutoTypeSequence, bool includeHistory)
        {
            string overrideUrl = ReadText(element, "OverrideURL", required: false) ?? string.Empty;
            if (overrideUrl.Length > EntryUrlService.MaximumTemplateLength)
                throw new InvalidDataException("L’URL alternativo KeePass supera il limite consentito.");
            var strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var customFields = new List<PwCustomField>();
            var customData = new Dictionary<string, string>(StringComparer.Ordinal);
            PwStandardFieldProtection standardProtection = PwStandardFieldProtection.None;
            bool standardProtectionPresent = false;
            foreach (XElement field in Children(element, "String"))
            {
                XElement keyElement = SingleChild(field, "Key", required: true)!;
                XElement valueElement = SingleChild(field, "Value", required: true)!;
                string key = keyElement.Value;
                if (string.IsNullOrWhiteSpace(key) || key.Length > 256)
                    throw new InvalidDataException("L’XML KeePass contiene il nome di un campo vuoto o troppo lungo.");
                if (IsProtected(valueElement))
                    throw new InvalidDataException("L’XML contiene un valore KeePass cifrato dal flusso interno. Esportare dal menu KeePass come XML in chiaro e proteggere il file durante il trasferimento.");
                if (!strings.TryAdd(key, valueElement.Value))
                    throw new InvalidDataException("L’XML KeePass contiene chiavi di campo duplicate.");
                if (IsStandardKeePassField(key))
                {
                    if (valueElement.Attribute("ProtectInMemory") != null)
                    {
                        standardProtectionPresent = true;
                        if (ReadBooleanAttribute(valueElement, "ProtectInMemory", defaultValue: false))
                            standardProtection |= key.ToUpperInvariant() switch
                            {
                                "TITLE" => PwStandardFieldProtection.Title,
                                "USERNAME" => PwStandardFieldProtection.UserName,
                                "PASSWORD" => PwStandardFieldProtection.Password,
                                "URL" => PwStandardFieldProtection.Url,
                                "NOTES" => PwStandardFieldProtection.Notes,
                                _ => PwStandardFieldProtection.None
                            };
                    }
                }
                else
                {
                    if (customFields.Count >= MaximumKeePassXmlCustomFields)
                        throw new InvalidDataException("Una voce XML KeePass supera il limite di 256 campi personalizzati.");
                    customFields.Add(new PwCustomField
                    {
                        Key = key,
                        Value = valueElement.Value,
                        IsProtected = ReadBooleanAttribute(valueElement, "ProtectInMemory", defaultValue: false)
                    });
                }
            }
            ReadCustomData(SingleChild(element, "CustomData", required: false), customData);

            XElement? times = SingleChild(element, "Times", required: false);
            DateTime created = ReadDate(times, "CreationTime") ?? DateTime.UtcNow;
            DateTime updated = ReadDate(times, "LastModificationTime") ?? created;
            DateTime accessed = ReadDate(times, "LastAccessTime") ?? updated;
            bool expires = ReadBoolean(times, "Expires", defaultValue: false);
            DateTime? expiry = expires ? ReadDate(times, "ExpiryTime") : null;
            int usageCount = ReadInteger(times, "UsageCount", 0);
            if (usageCount < 0) throw new InvalidDataException("Il contatore di utilizzo della voce KeePass non può essere negativo.");
            DateTime? locationChanged = ReadDate(times, "LocationChanged");
            int iconIndex = ReadInteger(element, "IconID", 0);
            if (iconIndex is < 0 or > 68)
                throw new InvalidDataException("L’XML KeePass contiene un indice di icona standard non supportato.");

            XElement? autoType = SingleChild(element, "AutoType", required: false);
            bool autoTypeEnabled = ReadBoolean(autoType, "Enabled", defaultValue: true);
            string sequence = ReadText(autoType, "DefaultSequence", required: false) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(sequence) && !groupDefaultAutoTypeSequences.Any(value => !string.IsNullOrWhiteSpace(value)) &&
                !string.IsNullOrWhiteSpace(rootDefaultAutoTypeSequence))
                sequence = rootDefaultAutoTypeSequence;
            var result = new PwEntry
            {
                GroupId = defaultGroupId,
                SourceKeePassUuid = ReadUuid(SingleChild(element, "UUID", required: false)),
                SourceGroupSegments = groupPath.ToArray(),
                SourceGroupDefaultAutoTypeSequences = groupDefaultAutoTypeSequences.ToArray(),
                SourceGroupAutoTypeRules = groupAutoTypeRules.ToArray(),
                SourceGroupSearchRules = groupSearchRules.ToArray(),
                Title = strings.GetValueOrDefault("Title", string.Empty),
                UserName = strings.GetValueOrDefault("UserName", string.Empty),
                Password = strings.GetValueOrDefault("Password", string.Empty),
                Url = strings.GetValueOrDefault("URL", string.Empty),
                OverrideUrl = overrideUrl,
                Notes = strings.GetValueOrDefault("Notes", string.Empty),
                Tags = ReadText(element, "Tags", required: false) ?? string.Empty,
                ForegroundColor = ReadBoundedText(element, "ForegroundColor", PwEntry.MaximumColorLength, string.Empty),
                BackgroundColor = ReadBoundedText(element, "BackgroundColor", PwEntry.MaximumColorLength, string.Empty),
                IconIndex = iconIndex,
                CreatedAt = created,
                UpdatedAt = updated,
                LastAccessAt = accessed,
                ExpiryDate = expiry,
                UsageCount = usageCount,
                LocationChangedAt = locationChanged,
                AutoTypeEnabled = autoTypeEnabled,
                AutoTypeSequence = sequence,
                AutoTypeUseKeePassModifiers = true,
                AutoTypeUseKeePassEnterAlias = true,
                AutoTypeDataTransferObfuscation = ReadInteger(autoType, "DataTransferObfuscation", 0),
                CustomIconUuid = ReadUuid(SingleChild(element, "CustomIconUUID", required: false)) ?? Guid.Empty,
                StandardFieldProtection = standardProtectionPresent ? standardProtection : null
            };

            try
            {
                try
                {
                    PwEntry.ValidateColor(result.ForegroundColor, nameof(result.ForegroundColor));
                    PwEntry.ValidateColor(result.BackgroundColor, nameof(result.BackgroundColor));
                }
                catch (ArgumentException error)
                {
                    throw new InvalidDataException("L’XML KeePass contiene un colore di voce non valido.", error);
                }
                if (autoType != null)
                {
                    var associations = Children(autoType, "Association").ToArray();
                    if (associations.Length > AutoTypeWindowMatcher.MaximumAssociations)
                        throw new InvalidDataException("Troppe associazioni Auto-Type nell’XML KeePass.");
                    foreach (var association in associations)
                        result.AutoTypeAssociations.Add(new AutoTypeWindowAssociation
                        {
                            Window = ReadText(association, "Window", required: false) ?? "",
                            Sequence = ReadText(association, "KeystrokeSequence", required: false) ?? ""
                        });
                }
                foreach (PwCustomField field in customFields)
                {
                    field.EntryId = result.Id;
                    result.CustomFields.Add(field);
                }
                foreach (var (key, value) in customData) result.CustomData.Add(key, value);
                materializedAttachmentBytes = checked(materializedAttachmentBytes +
                    ReadAttachments(element, result, binaryPool, cancellationToken,
                        MaximumKeePassXmlAttachmentBytes - materializedAttachmentBytes));
                if (includeHistory)
                {
                    XElement? history = SingleChild(element, "History", required: false);
                    XElement[] oldEntries = history is null ? [] : Children(history, "Entry").ToArray();
                    foreach (XElement oldEntry in oldEntries.TakeLast(50))
                    {
                        if (++historyItemCount > MaximumKeePassXmlHistoryItems)
                            throw new InvalidDataException("L’XML KeePass supera il limite complessivo di 100.000 elementi di cronologia.");
                        PwEntry snapshot = ReadEntry(oldEntry, groupPath, groupDefaultAutoTypeSequences,
                            groupAutoTypeRules, groupSearchRules,
                            rootDefaultAutoTypeSequence, includeHistory: false);
                        try
                        {
                            result.History.Add(new PwEntryHistory
                            {
                                EntryId = result.Id,
                                Title = snapshot.Title,
                                UserName = snapshot.UserName,
                                Password = snapshot.Password,
                                Url = snapshot.Url,
                                Notes = snapshot.Notes,
                                SnapshotJson = EntrySerialization.Serialize(snapshot, includeHistory: false),
                                SavedAt = snapshot.UpdatedAt
                            });
                        }
                        finally { snapshot.ClearSecrets(); }
                    }
                }
                if (result.AutoTypeEnabled)
                {
                    try { AutoTypeService.ValidateSequence(result); }
                    catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or OverflowException)
                    {
                        result.AutoTypeEnabled = false;
                        string fieldName = "KeePassXml-DisabledAutoTypeSequence";
                        int suffix = 2;
                        while (result.CustomFields.Any(field => field.Key.Equals(fieldName, StringComparison.OrdinalIgnoreCase)))
                            fieldName = $"KeePassXml-DisabledAutoTypeSequence-{suffix++}";
                        result.CustomFields.Add(new PwCustomField
                        {
                            EntryId = result.Id,
                            Key = fieldName,
                            Value = sequence,
                            IsProtected = true
                        });
                    }
                }
                return result;
            }
            catch
            {
                result.ClearSecrets();
                throw;
            }
        }

    }

    private static void ReadCustomData(XElement? customDataElement, Dictionary<string, string> destination)
    {
        if (customDataElement is null) return;
        XElement[] items = Children(customDataElement, "Item").ToArray();
        if (items.Length > KeePassCustomData.MaximumItems)
            throw new InvalidDataException("L’XML KeePass supera il limite di CustomData.");
        foreach (XElement item in items)
        {
            string key = ReadText(item, "Key", required: true)!;
            string value = ReadText(item, "Value", required: true)!;
            if (string.IsNullOrWhiteSpace(key) || key.Length > KeePassCustomData.MaximumKeyLength ||
                key.Any(char.IsControl) || value.Length > KeePassCustomData.MaximumValueLength ||
                value.Any(char.IsControl) || !destination.TryAdd(key, value))
                throw new InvalidDataException("L’XML KeePass contiene CustomData non valido o duplicato.");
        }
    }

    private static Dictionary<string, byte[]> ReadBinaryPool(XElement? meta, CancellationToken token)
    {
        var pool = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        XElement? binaries = meta is null ? null : SingleChild(meta, "Binaries", required: false);
        if (binaries is null) return pool;
        try
        {
            foreach (XElement binary in Children(binaries, "Binary"))
            {
                token.ThrowIfCancellationRequested();
                string rawId = RequiredAttribute(binary, "ID");
                if (!int.TryParse(rawId, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id < 0)
                    throw new InvalidDataException("L’XML KeePass contiene un identificatore binario non valido.");
                byte[] content = DecodeBinary(binary.Value,
                    ReadBooleanAttribute(binary, "Compressed", defaultValue: false));
                if (!pool.TryAdd(id.ToString(CultureInfo.InvariantCulture), content))
                {
                    CryptographicOperations.ZeroMemory(content);
                    throw new InvalidDataException("Il file XML KeePass contiene identificatori binari duplicati.");
                }
            }
            return pool;
        }
        catch
        {
            foreach (byte[] bytes in pool.Values) CryptographicOperations.ZeroMemory(bytes);
            throw;
        }
    }

    private static List<PwCustomIcon> ReadCustomIcons(XElement? meta, CancellationToken token)
    {
        XElement? customIconsElement = meta is null ? null : SingleChild(meta, "CustomIcons", required: false);
        var icons = new List<PwCustomIcon>();
        try
        {
            if (customIconsElement is null) return icons;
            foreach (XElement iconElement in Children(customIconsElement, "Icon"))
            {
                token.ThrowIfCancellationRequested();
                if (icons.Count >= PwCustomIcon.MaximumCount)
                    throw new InvalidDataException($"L’XML KeePass contiene più di {PwCustomIcon.MaximumCount} icone personalizzate.");
                Guid uuid = ReadUuid(SingleChild(iconElement, "UUID", required: true))
                    ?? throw new InvalidDataException("L’XML KeePass contiene un UUID di icona personalizzata mancante.");
                string name = ReadText(iconElement, "Name", required: true) ?? string.Empty;
                string encoded = ReadText(iconElement, "Data", required: true) ?? string.Empty;
                if (encoded.Length > MaximumKeePassXmlCustomIconBase64Characters)
                    throw new InvalidDataException("I dati Base64 di un’icona personalizzata XML superano il limite di 512 KiB.");
                byte[] data;
                try { data = Convert.FromBase64String(encoded); }
                catch (FormatException exception)
                { throw new InvalidDataException("L’XML KeePass contiene dati Base64 non validi per un’icona personalizzata.", exception); }
                var icon = new PwCustomIcon
                {
                    Uuid = uuid,
                    Name = name,
                    Data = data,
                    LastModificationTime = ReadDate(iconElement, "LastModificationTime")
                };
                try { PwCustomIcon.Validate(icon); }
                catch
                {
                    icon.Clear();
                    throw;
                }
                if (icons.Any(item => item.Uuid == icon.Uuid))
                {
                    icon.Clear();
                    throw new InvalidDataException("L’XML KeePass contiene UUID duplicati per le icone personalizzate.");
                }
                icons.Add(icon);
            }
            PwCustomIcon.ValidateCollection(icons);
            return icons;
        }
        catch
        {
            foreach (PwCustomIcon icon in icons) icon.Clear();
            icons.Clear();
            throw;
        }
    }

    private static KeePassXmlImportMetadata? ReadMetadata(XElement? meta, Guid? recycleBinUuid, Guid? templatesGroupUuid,
        XElement? deletedObjectsElement)
    {
        if (meta is null) return null;
        string generator = ReadBoundedText(meta, "Generator", 1024, string.Empty);
        string databaseName = ReadBoundedText(meta, "DatabaseName", VaultMetadata.MaximumVaultNameLength, string.Empty);
        string databaseDescription = ReadBoundedText(meta, "DatabaseDescription", VaultMetadata.MaximumDescriptionLength, string.Empty);
        string defaultUserName = ReadBoundedText(meta, "DefaultUserName", 1024, string.Empty);
        var customData = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadCustomData(SingleChild(meta, "CustomData", required: false), customData);
        int maintenanceHistoryDays = ReadInteger(meta, "MaintenanceHistoryDays", 365);
        string databaseColor = ReadBoundedText(meta, "Color", PwEntry.MaximumColorLength, string.Empty);
        try
        {
            PwEntry.ValidateColor(databaseColor, nameof(databaseColor));
            VaultMetadata.ValidateHistoryRetention(
                ReadInteger(meta, "HistoryMaxItems", VaultMetadata.DefaultHistoryMaxItems),
                ReadLong(meta, "HistoryMaxSize", VaultMetadata.DefaultHistoryMaxSize));
            VaultMetadata.ValidateKeePassDatabaseProvenance(generator,
                ReadDate(meta, "MasterKeyChanged"),
                NormalizeKeePassCounter(ReadInteger(meta, "MasterKeyChangeRec", -1)),
                NormalizeKeePassCounter(ReadInteger(meta, "MasterKeyChangeForce", -1)),
                maintenanceHistoryDays, databaseColor);
        }
        catch (ArgumentOutOfRangeException error)
        {
            throw new InvalidDataException("I metadata globali dell’XML KeePass non sono validi.", error);
        }

        return new KeePassXmlImportMetadata(
            generator, databaseName, databaseDescription, defaultUserName, maintenanceHistoryDays, databaseColor,
            ReadMemoryProtection(meta),
            ReadInteger(meta, "HistoryMaxItems", VaultMetadata.DefaultHistoryMaxItems),
            ReadLong(meta, "HistoryMaxSize", VaultMetadata.DefaultHistoryMaxSize),
            ReadBoolean(meta, "RecycleBinEnabled", recycleBinUuid.HasValue), recycleBinUuid, templatesGroupUuid,
            ReadDate(meta, "SettingsChanged"), ReadDate(meta, "DatabaseNameChanged"),
            ReadDate(meta, "DatabaseDescriptionChanged"), ReadDate(meta, "DefaultUserNameChanged"),
            ReadDate(meta, "MasterKeyChanged"), ReadInteger(meta, "MasterKeyChangeRec", -1),
            ReadInteger(meta, "MasterKeyChangeForce", -1), ReadDate(meta, "RecycleBinChanged"),
            ReadDate(meta, "EntryTemplatesGroupChanged"), ReadUuid(SingleChild(meta, "LastSelectedGroup", false)),
            ReadUuid(SingleChild(meta, "LastTopVisibleGroup", false)), ReadUuid(SingleChild(meta, "LastSelectedEntry", false)),
            ReadUuid(SingleChild(meta, "LastTopVisibleEntry", false)), customData,
            ReadDeletedObjects(deletedObjectsElement), ReadBoolean(meta, "MasterKeyChangeForceOnce", false));
    }

    private static List<KeePassDeletedObject> ReadDeletedObjects(XElement? element)
    {
        var result = new List<KeePassDeletedObject>();
        if (element is null) return result;
        if (element.Elements("Object").Count() > VaultMetadata.MaximumKeePassDeletedObjects)
            throw new InvalidDataException("L’XML KeePass contiene troppi tombstone DeletedObjects.");
        foreach (XElement item in element.Elements("Object"))
        {
            Guid uuid = ReadUuid(SingleChild(item, "UUID", required: true))
                ?? throw new InvalidDataException("L’XML KeePass contiene un UUID DeletedObjects mancante o non valido.");
            DateTime deletedAt = ReadDate(item, "DeletionTime")
                ?? throw new InvalidDataException("L’XML KeePass contiene una data DeletedObjects mancante o non valida.");
            result.Add(new KeePassDeletedObject { Uuid = uuid, DeletedAt = deletedAt });
        }
        try { VaultMetadata.ValidateKeePassDeletedObjects(result); }
        catch (ArgumentException error) { throw new InvalidDataException("I tombstone DeletedObjects XML non sono validi.", error); }
        return result;
    }

    private static PwStandardFieldProtection? ReadMemoryProtection(XElement meta)
    {
        XElement? protection = SingleChild(meta, "MemoryProtection", required: false);
        if (protection is null) return null;
        PwStandardFieldProtection result = PwStandardFieldProtection.None;
        if (ReadBoolean(protection, "ProtectTitle", false)) result |= PwStandardFieldProtection.Title;
        if (ReadBoolean(protection, "ProtectUserName", false)) result |= PwStandardFieldProtection.UserName;
        if (ReadBoolean(protection, "ProtectPassword", false)) result |= PwStandardFieldProtection.Password;
        if (ReadBoolean(protection, "ProtectURL", false)) result |= PwStandardFieldProtection.Url;
        if (ReadBoolean(protection, "ProtectNotes", false)) result |= PwStandardFieldProtection.Notes;
        return result;
    }

    private static string ReadBoundedText(XElement parent, string name, int maximumLength, string defaultValue)
    {
        string value = ReadText(parent, name, required: false) ?? defaultValue;
        if (value.Length > maximumLength)
            throw new InvalidDataException($"L’elemento XML KeePass {name} supera il limite di {maximumLength} caratteri.");
        return value;
    }

    private static long ReadLong(XElement? parent, string name, long defaultValue)
    {
        string? text = ReadText(parent, name, required: false);
        if (text is null) return defaultValue;
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
            throw new InvalidDataException($"L’XML KeePass contiene un intero {name} non valido.");
        return value;
    }

    private static int? NormalizeKeePassCounter(int value) => value == -1 ? null : value;

    private static long ReadAttachments(XElement entryElement, PwEntry entry, IReadOnlyDictionary<string, byte[]> binaryPool,
        CancellationToken token, long remainingCapacity)
    {
        long addedBytes = 0;
        foreach (XElement binary in Children(entryElement, "Binary"))
        {
            token.ThrowIfCancellationRequested();
            string name = ReadText(binary, "Key", required: true)!;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256)
                throw new InvalidDataException("L’XML KeePass contiene un nome di allegato vuoto o troppo lungo.");
            XElement value = SingleChild(binary, "Value", required: true)!;
            byte[] content;
            if (value.Attribute("Ref") is XAttribute reference)
            {
                if (value.Value.Length != 0 || value.Attributes().Any(attribute => attribute.Name != XName.Get("Ref")))
                    throw new InvalidDataException("L’XML KeePass contiene un riferimento binario ambiguo.");
                string rawId = reference.Value;
                if (!int.TryParse(rawId, NumberStyles.None, CultureInfo.InvariantCulture, out int parsedId) || parsedId < 0)
                    throw new InvalidDataException("L’XML KeePass contiene un riferimento binario non valido.");
                string id = parsedId.ToString(CultureInfo.InvariantCulture);
                if (!binaryPool.TryGetValue(id, out byte[]? stored))
                    throw new InvalidDataException("L’XML KeePass fa riferimento a un allegato binario assente.");
                if (stored.LongLength > remainingCapacity - addedBytes)
                    throw new InvalidDataException("Gli allegati XML KeePass superano il limite complessivo di 64 MiB.");
                content = stored.ToArray();
            }
            else
            {
                if (value.HasAttributes) throw new InvalidDataException("L’XML KeePass contiene attributi binari non supportati.");
                content = DecodeBinary(value.Value, compressed: false);
            }

            if (content.LongLength > remainingCapacity - addedBytes)
            {
                CryptographicOperations.ZeroMemory(content);
                throw new InvalidDataException("Gli allegati XML KeePass superano il limite complessivo di 64 MiB.");
            }
            addedBytes += content.LongLength;

            entry.Attachments.Add(new PwAttachment
            {
                EntryId = entry.Id,
                FileName = name,
                Data = content,
                FileSize = content.LongLength,
                CreatedAt = entry.CreatedAt
            });
        }
        return addedBytes;
    }

    private static byte[] DecodeBinary(string text, bool compressed)
    {
        if (text.Length > (AttachmentFileService.MaximumAttachmentBytes * 4L / 3L + 16L))
            throw new InvalidDataException("La codifica Base64 di un allegato XML KeePass supera il limite di 20 MiB.");
        byte[] source;
        try { source = Convert.FromBase64String(text); }
        catch (FormatException exception) { throw new InvalidDataException("L’XML KeePass contiene un allegato Base64 non valido.", exception); }
        if (!compressed)
        {
            if (source.Length > AttachmentFileService.MaximumAttachmentBytes)
            {
                CryptographicOperations.ZeroMemory(source);
                throw new InvalidDataException("Un allegato XML KeePass supera il limite di 20 MiB.");
            }
            return source;
        }

        try
        {
            using var input = new MemoryStream(source, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            byte[] buffer = new byte[81920];
            try
            {
                int read;
                while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + read > AttachmentFileService.MaximumAttachmentBytes)
                        throw new InvalidDataException("Un allegato KeePass compresso supera il limite di 20 MiB dopo la decompressione.");
                    output.Write(buffer, 0, read);
                }
                return output.ToArray();
            }
            finally { CryptographicOperations.ZeroMemory(buffer); }
        }
        catch (InvalidDataException) { throw; }
        finally { CryptographicOperations.ZeroMemory(source); }
    }

    private static XElement? SingleChild(XElement? parent, string name, bool required)
    {
        if (parent is null)
        {
            if (required) throw new InvalidDataException($"L’XML KeePass non contiene l’elemento obbligatorio {name}.");
            return null;
        }
        XElement[] found = Children(parent, name).ToArray();
        if (found.Length > 1 || required && found.Length != 1)
            throw new InvalidDataException($"L’XML KeePass contiene un elemento {name} mancante o duplicato.");
        return found.FirstOrDefault();
    }

    private static IEnumerable<XElement> Children(XElement parent, string name) =>
        parent.Elements(XName.Get(name));

    private static string? ReadText(XElement? parent, string name, bool required)
    {
        XElement? element = SingleChild(parent, name, required);
        return element?.Value;
    }

    private static bool IsProtected(XElement value) => ReadBooleanAttribute(value, "Protected", defaultValue: false);

    private static bool ReadBooleanAttribute(XElement element, string name, bool defaultValue)
    {
        string? text = (string?)element.Attribute(name);
        if (text is null) return defaultValue;
        if (bool.TryParse(text, out bool value)) return value;
        return text.Trim() switch
        {
            "1" => true,
            "0" => false,
            _ => throw new InvalidDataException($"L’XML KeePass contiene un attributo booleano {name} non valido.")
        };
    }

    private static bool IsStandardKeePassField(string key) =>
        key.Equals("Title", StringComparison.OrdinalIgnoreCase) || key.Equals("UserName", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Password", StringComparison.OrdinalIgnoreCase) || key.Equals("URL", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Notes", StringComparison.OrdinalIgnoreCase);

    private static string ValidateGroupName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl))
            throw new InvalidDataException("L’XML KeePass contiene un nome di cartella non valido o superiore a 256 caratteri.");
        return name;
    }

    private static Guid? ReadUuid(XElement? element)
    {
        if (element is null || string.IsNullOrWhiteSpace(element.Value)) return null;
        try
        {
            byte[] bytes = Convert.FromBase64String(element.Value.Trim());
            try
            {
                if (bytes.Length != 16) throw new InvalidDataException("L’XML KeePass contiene un UUID non valido.");
                return GuidRfc4122.FromBytes(bytes);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (FormatException exception) { throw new InvalidDataException("L’XML KeePass contiene un UUID Base64 non valido.", exception); }
    }

    private static bool ReadBoolean(XElement? parent, string name, bool defaultValue)
    {
        string? text = ReadText(parent, name, required: false);
        if (text is null) return defaultValue;
        if (bool.TryParse(text, out bool value)) return value;
        return text.Trim() switch
        {
            "1" => true,
            "0" => false,
            _ => throw new InvalidDataException($"L’XML KeePass contiene un booleano {name} non valido.")
        };
    }

    private static bool? ReadNullableBoolean(XElement? parent, string name)
    {
        string? text = ReadText(parent, name, required: false);
        if (text is null) return null;
        text = text.Trim();
        if (text.Equals("Null", StringComparison.OrdinalIgnoreCase)) return null;
        if (bool.TryParse(text, out bool value)) return value;
        return text.Trim() switch
        {
            "1" => true,
            "0" => false,
            _ => throw new InvalidDataException($"L’XML KeePass contiene un booleano {name} non valido.")
        };
    }

    private static int ReadInteger(XElement? parent, string name, int defaultValue)
    {
        string? text = ReadText(parent, name, required: false);
        if (text is null) return defaultValue;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            throw new InvalidDataException($"L’XML KeePass contiene un intero {name} non valido.");
        return value;
    }

    private static DateTime? ReadDate(XElement? parent, string name)
    {
        string? text = ReadText(parent, name, required: false);
        if (string.IsNullOrWhiteSpace(text)) return null;
        try { return XmlConvert.ToDateTime(text, XmlDateTimeSerializationMode.Utc); }
        catch (FormatException exception) { throw new InvalidDataException($"L’XML KeePass contiene una data {name} non valida.", exception); }
    }

    private static string RequiredAttribute(XElement element, string name)
    {
        string? value = (string?)element.Attribute(name);
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException($"L’XML KeePass non specifica l’attributo {name}.");
        return value;
    }
}
