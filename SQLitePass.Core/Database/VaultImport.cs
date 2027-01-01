using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    public async Task<VaultImportResult> ImportEntriesAsync(IEnumerable<PwEntry> entries, Guid targetGroupId,
        CryptoEngine crypto, CancellationToken cancellationToken = default, IProgress<VaultImportProgress>? progress = null,
        IReadOnlyList<string>? templatesGroupSegments = null, IReadOnlyList<VaultImportGroup>? sourceGroups = null,
        bool applyExistingGroupNotes = false, IReadOnlyList<PwCustomIcon>? sourceCustomIcons = null,
        bool allowRecycleBinTarget = false, IReadOnlyList<PwEntry>? recycleBinEntries = null,
        IReadOnlyList<VaultImportGroup>? recycleBinGroups = null)
    {
        CheckCrypto(crypto); var source = entries.ToList();
        var recycled = recycleBinEntries ?? Array.Empty<PwEntry>();
        var sourceIconCopies = sourceCustomIcons?.Select(icon => icon.DeepClone()).ToList() ?? [];
        try
        {
            PwCustomIcon.ValidateCollection(sourceIconCopies);
            if ((long)source.Count + recycled.Count > 100000 || (long)(sourceGroups?.Count ?? 0) + (recycleBinGroups?.Count ?? 0) > 10000)
                throw new InvalidDataException("L’importazione supera il limite di 100.000 voci o 10.000 gruppi.");
            if (source.Count == 0 && recycled.Count == 0 && templatesGroupSegments == null && sourceGroups is not { Count: > 0 } && recycleBinGroups is not { Count: > 0 })
                throw new InvalidDataException("L’importazione non contiene voci o gruppi da creare.");
            foreach (var groupSet in new[] { sourceGroups, recycleBinGroups })
            {
                if (groupSet == null) continue;
                foreach (VaultImportGroup? importedGroup in groupSet)
                {
                    if (importedGroup?.Path is not { Count: > 0 and <= 63 } ||
                        importedGroup.Path.Any(segment => string.IsNullOrWhiteSpace(segment) || segment.Length > 256) ||
                        importedGroup.DefaultAutoTypeSequence?.Length > 4096 ||
                        importedGroup.Notes.Length > PwGroup.MaximumNotesLength ||
                        importedGroup.Tags.Length > PwGroup.MaximumTagsLength || importedGroup.Tags.Any(char.IsControl) ||
                        importedGroup.IconIndex is < 0 or > 68 || importedGroup.SortOrder is < 0)
                        throw new InvalidDataException("Un percorso o una proprietà di gruppo importata non è valida.");
                    KeePassCustomData.Validate(importedGroup.CustomData, nameof(importedGroup.CustomData));
                }
            }
            int createdCount = 0;
            var sourceEntryIds = new Dictionary<Guid, Guid>();
            var sourceGroupIds = new Dictionary<Guid, Guid>();
            var createdGroupIds = new HashSet<Guid>();
            await WriteAsync((c, tx, key, metadata) =>
            {
                var existingIcons = DecryptCustomIcons(metadata, key);
                var mergedIcons = new List<PwCustomIcon>();
                try
                {
                    mergedIcons.AddRange(existingIcons.Select(icon => icon.DeepClone()));
                    foreach (PwCustomIcon sourceIcon in sourceIconCopies)
                    {
                        PwCustomIcon? existing = mergedIcons.SingleOrDefault(icon => icon.Uuid == sourceIcon.Uuid);
                        if (existing != null)
                        {
                            if (!CustomIconsEqual(existing, sourceIcon))
                                throw new InvalidDataException("L’importazione contiene un UUID di icona personalizzata già usato con dati diversi.");
                        }
                        else mergedIcons.Add(sourceIcon.DeepClone());
                    }
                    PwCustomIcon.ValidateCollection(mergedIcons);
                    var knownCustomIconIds = mergedIcons.Select(icon => icon.Uuid).ToHashSet();
                    foreach (PwEntry entry in source.Concat(recycled))
                        ValidateImportedCustomIconReferences(entry, knownCustomIconIds);
                    foreach (var groupSet in new[] { sourceGroups, recycleBinGroups })
                        if (groupSet != null)
                            foreach (VaultImportGroup group in groupSet)
                                ValidateImportedCustomIconReference(group.CustomIconUuid, knownCustomIconIds);
                    if (sourceIconCopies.Count > 0)
                        metadata.CustomIconsProtected = EncryptCustomIcons(mergedIcons, key, metadata);

                    var groups = ReadGroups(c, tx, key, metadata);
                    ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
                    var destination = groups.FirstOrDefault(g => g.Id == targetGroupId)
                    ?? throw new InvalidDataException("Il gruppo di destinazione non esiste più. Aggiornare il vault e riprovare.");
                    if (destination.IsRecycleBin && (!allowRecycleBinTarget || destination.Id != metadata.RecycleBinGroupId))
                        throw new InvalidDataException("Non è possibile importare nel cestino.");
                    var groupsById = groups.ToDictionary(group => group.Id);
                    var children = new Dictionary<Guid, Dictionary<string, List<PwGroup>>>();
                    void Index(PwGroup group)
                    {
                        if (!group.ParentId.HasValue) return;
                        if (!children.TryGetValue(group.ParentId.Value, out var names))
                            children[group.ParentId.Value] = names = new(StringComparer.OrdinalIgnoreCase);
                        if (!names.TryGetValue(group.Name, out var matches)) names[group.Name] = matches = [];
                        matches.Add(group);
                    }
                    foreach (var group in groups) Index(group);
                    void MapSourceGroup(Guid sourceId, Guid destinationId)
                    {
                        if (sourceGroupIds.TryGetValue(sourceId, out Guid existingId) && existingId != destinationId)
                            throw new InvalidDataException("L’importazione contiene UUID di gruppi duplicati.");
                        sourceGroupIds[sourceId] = destinationId;
                    }
                    int completed = 0;
                    int total = source.Count + recycled.Count;
                    progress?.Report(new(0, total));

                    void ImportBatch(PwGroup target, IReadOnlyList<PwEntry> batchEntries, IReadOnlyList<VaultImportGroup>? batchGroups)
                    {
                        var nextEntryOrderByGroup = new Dictionary<Guid, int?>();
                        (Guid ParentId, string? InheritedSequence) EnsureGroupPath(IReadOnlyList<string> names,
                        IReadOnlyList<string?>? sourceSequences, IReadOnlyList<bool?>? sourceAutoTypeRules,
                        IReadOnlyList<bool?>? sourceSearchRules, IReadOnlyList<string?>? sourceNotes,
                        IReadOnlyList<Guid>? sourceIconUuids, IReadOnlyList<DateTime?>? sourceCreatedAt,
                        IReadOnlyList<DateTime?>? sourceUpdatedAt, IReadOnlyList<int>? sourceIconIndexes,
                        IReadOnlyList<bool>? sourceExpandedStates, IReadOnlyList<string?>? sourceTags,
                        IReadOnlyList<DateTime?>? sourceLastAccessAt, IReadOnlyList<DateTime?>? sourceExpiryDates,
                        IReadOnlyList<int>? sourceUsageCounts, IReadOnlyList<DateTime?>? sourceLocationChangedAt,
                        IReadOnlyList<int?>? sourceSortOrders, IReadOnlyDictionary<string, string>? sourceCustomData,
                        Guid? sourceKeePassUuid, Guid? sourcePreviousParentUuid,
                        int sourceSequenceOffset, bool applyExistingGroupNotes = false)
                        {
                            if (names.Count > 63) throw new InvalidDataException("Percorso delle cartelle troppo profondo.");
                            Guid parent = target.Id;
                            string? inheritedSequence = null;
                            for (int nameIndex = 0; nameIndex < names.Count; nameIndex++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                string name = names[nameIndex];
                                int sourceIndex = nameIndex + sourceSequenceOffset;
                                bool? sourceAutoTypeRule = sourceAutoTypeRules != null && sourceIndex < sourceAutoTypeRules.Count
                                ? sourceAutoTypeRules[sourceIndex] : null;
                                bool? sourceSearchRule = sourceSearchRules != null && sourceIndex < sourceSearchRules.Count
                                ? sourceSearchRules[sourceIndex] : null;
                                if (sourceSequences != null && sourceIndex < sourceSequences.Count &&
                                !string.IsNullOrWhiteSpace(sourceSequences[sourceIndex]))
                                    inheritedSequence = sourceSequences[sourceIndex];
                                string? sourceNote = sourceNotes != null && sourceIndex < sourceNotes.Count ? sourceNotes[sourceIndex] : null;
                                Guid sourceIconUuid = sourceIconUuids != null && sourceIndex < sourceIconUuids.Count
                                ? sourceIconUuids[sourceIndex] : Guid.Empty;
                                DateTime? sourceCreated = sourceCreatedAt != null && sourceIndex < sourceCreatedAt.Count
                                ? sourceCreatedAt[sourceIndex] : null;
                                DateTime? sourceUpdated = sourceUpdatedAt != null && sourceIndex < sourceUpdatedAt.Count
                                ? sourceUpdatedAt[sourceIndex] : null;
                                int sourceIconIndex = sourceIconIndexes != null && sourceIndex < sourceIconIndexes.Count
                                ? sourceIconIndexes[sourceIndex] : 0;
                                bool sourceIsExpanded = sourceExpandedStates == null || sourceIndex >= sourceExpandedStates.Count ||
                                    sourceExpandedStates[sourceIndex];
                                string sourceTagText = sourceTags != null && sourceIndex < sourceTags.Count
                                    ? sourceTags[sourceIndex] ?? string.Empty : string.Empty;
                                DateTime? sourceLastAccess = sourceLastAccessAt != null && sourceIndex < sourceLastAccessAt.Count
                                    ? sourceLastAccessAt[sourceIndex] : null;
                                DateTime? sourceExpiry = sourceExpiryDates != null && sourceIndex < sourceExpiryDates.Count
                                    ? sourceExpiryDates[sourceIndex] : null;
                                int sourceUsageCount = sourceUsageCounts != null && sourceIndex < sourceUsageCounts.Count
                                    ? sourceUsageCounts[sourceIndex] : 0;
                                DateTime? sourceLocationChanged = sourceLocationChangedAt != null && sourceIndex < sourceLocationChangedAt.Count
                                    ? sourceLocationChangedAt[sourceIndex] : null;
                                int? sourceSortOrder = sourceSortOrders != null && sourceIndex < sourceSortOrders.Count
                                    ? sourceSortOrders[sourceIndex] : null;
                                if (string.IsNullOrWhiteSpace(name) || name.Length > 256)
                                    throw new InvalidDataException("Nome cartella non valido o superiore a 256 caratteri.");
                                if (children.TryGetValue(parent, out var siblings) && siblings.TryGetValue(name, out var matches))
                                {
                                    if (matches.Count != 1)
                                        throw new InvalidDataException("Il percorso importato corrisponde a più cartelle. Rinominare le cartelle duplicate prima di riprovare.");
                                    if (matches[0].Id == metadata.RecycleBinGroupId)
                                        throw new InvalidDataException("Un percorso importato corrisponde al cestino. Scegliere un'altra destinazione.");
                                    var matchedGroup = matches[0];
                                    bool rulesUpdated = false;
                                    if (sourceAutoTypeRule.HasValue && !matchedGroup.EnableAutoType.HasValue)
                                    { matchedGroup.EnableAutoType = sourceAutoTypeRule; rulesUpdated = true; }
                                    if (sourceSearchRule.HasValue && !matchedGroup.EnableSearching.HasValue)
                                    { matchedGroup.EnableSearching = sourceSearchRule; rulesUpdated = true; }
                                    if (applyExistingGroupNotes && sourceNote != null && !string.Equals(matchedGroup.Notes, sourceNote, StringComparison.Ordinal))
                                    { matchedGroup.Notes = sourceNote; rulesUpdated = true; }
                                    if (sourceIconUuid != Guid.Empty && matchedGroup.CustomIconUuid == Guid.Empty)
                                    { matchedGroup.CustomIconUuid = sourceIconUuid; rulesUpdated = true; }
                                    if (rulesUpdated) { WriteGroup(c, tx, matchedGroup, key, metadata); matchedGroup.Revision++; }
                                    if (nameIndex == names.Count - 1 && sourceKeePassUuid is Guid matchedSourceUuid && matchedSourceUuid != Guid.Empty)
                                        MapSourceGroup(matchedSourceUuid, matchedGroup.Id);
                                    parent = matchedGroup.Id;
                                }
                                else
                                {
                                    if (++createdCount > 10000)
                                        throw new InvalidDataException("L'importazione crea più di 10.000 cartelle.");
                                    string? groupSequence = sourceSequences != null && sourceIndex < sourceSequences.Count
                                    ? sourceSequences[sourceIndex] : null;
                                    if (groupSequence?.Length > 4096)
                                        throw new InvalidDataException("La sequenza Auto-Type predefinita del gruppo supera 4096 caratteri.");
                                    var group = new PwGroup
                                    {
                                        Name = name,
                                        ParentId = parent,
                                        KeePassUuid = nameIndex == names.Count - 1 ? sourceKeePassUuid : null,
                                        KeePassPreviousParentGroupUuid = nameIndex == names.Count - 1 ? sourcePreviousParentUuid : null,
                                        DefaultAutoTypeSequence = groupSequence,
                                        EnableAutoType = sourceAutoTypeRule,
                                        EnableSearching = sourceSearchRule,
                                        Notes = sourceNote ?? string.Empty,
                                        CustomIconUuid = sourceIconUuid,
                                        Tags = sourceTagText,
                                        IconIndex = sourceIconIndex,
                                        IsExpanded = sourceIsExpanded,
                                        CreatedAt = sourceCreated ?? DateTime.UtcNow,
                                        UpdatedAt = sourceUpdated ?? DateTime.UtcNow,
                                        LastAccessAt = sourceLastAccess,
                                        ExpiryDate = sourceExpiry,
                                        UsageCount = sourceUsageCount,
                                        LocationChangedAt = sourceLocationChanged,
                                        SortOrder = sourceSortOrder ?? 0
                                    };
                                    if (sourceCustomData != null && sourceIndex == names.Count - 1)
                                        foreach (var (key, value) in sourceCustomData) group.CustomData.Add(key, value);
                                    WriteGroup(c, tx, group, key, metadata, preserveUpdatedAt: sourceUpdated.HasValue);
                                    group.Revision++;
                                    groups.Add(group);
                                    groupsById.Add(group.Id, group);
                                    createdGroupIds.Add(group.Id);
                                    if (nameIndex == names.Count - 1 && sourceKeePassUuid is Guid sourceGroupUuid && sourceGroupUuid != Guid.Empty)
                                        MapSourceGroup(sourceGroupUuid, group.Id);
                                    Index(group);
                                    parent = group.Id;
                                }
                            }
                            return (parent, inheritedSequence);
                        }

                        if (batchGroups != null)
                        {
                            foreach (VaultImportGroup importedGroup in batchGroups.OrderBy(group => group.Path.Count))
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (importedGroup.Path is not { Count: > 0 and <= 63 })
                                    throw new InvalidDataException("Un percorso di gruppo importato non è valido.");
                                if (importedGroup.DefaultAutoTypeSequence?.Length > 4096)
                                    throw new InvalidDataException("La sequenza Auto-Type predefinita del gruppo supera 4096 caratteri.");
                                string?[] sequences = new string?[importedGroup.Path.Count];
                                bool?[] autoTypeRules = new bool?[importedGroup.Path.Count];
                                bool?[] searchRules = new bool?[importedGroup.Path.Count];
                                string?[] notes = new string?[importedGroup.Path.Count];
                                Guid[] iconUuids = new Guid[importedGroup.Path.Count];
                                DateTime?[] createdAt = new DateTime?[importedGroup.Path.Count];
                                DateTime?[] updatedAt = new DateTime?[importedGroup.Path.Count];
                                DateTime?[] lastAccessAt = new DateTime?[importedGroup.Path.Count];
                                DateTime?[] expiryDates = new DateTime?[importedGroup.Path.Count];
                                int[] usageCounts = new int[importedGroup.Path.Count];
                                DateTime?[] locationChangedAt = new DateTime?[importedGroup.Path.Count];
                                int?[] sortOrders = new int?[importedGroup.Path.Count];
                                int[] iconIndexes = new int[importedGroup.Path.Count];
                                bool[] expandedStates = new bool[importedGroup.Path.Count];
                                string?[] tags = new string?[importedGroup.Path.Count];
                                sequences[^1] = importedGroup.DefaultAutoTypeSequence;
                                autoTypeRules[^1] = importedGroup.EnableAutoType;
                                searchRules[^1] = importedGroup.EnableSearching;
                                notes[^1] = importedGroup.Notes;
                                iconUuids[^1] = importedGroup.CustomIconUuid;
                                createdAt[^1] = importedGroup.CreatedAt;
                                updatedAt[^1] = importedGroup.UpdatedAt;
                                lastAccessAt[^1] = importedGroup.LastAccessAt;
                                expiryDates[^1] = importedGroup.ExpiryDate;
                                usageCounts[^1] = importedGroup.UsageCount;
                                locationChangedAt[^1] = importedGroup.LocationChangedAt;
                                sortOrders[^1] = importedGroup.SortOrder;
                                iconIndexes[^1] = importedGroup.IconIndex;
                                expandedStates[^1] = importedGroup.IsExpanded;
                                tags[^1] = importedGroup.Tags;
                                EnsureGroupPath(importedGroup.Path, sequences, autoTypeRules, searchRules, notes,
                                iconUuids, createdAt, updatedAt, iconIndexes, expandedStates,
                                tags, lastAccessAt, expiryDates, usageCounts, locationChangedAt, sortOrders,
                                importedGroup.CustomData, importedGroup.SourceKeePassUuid,
                                importedGroup.PreviousParentGroupSourceKeePassUuid,
                                sourceSequenceOffset: 0,
                                applyExistingGroupNotes: applyExistingGroupNotes);
                            }
                        }

                        foreach (var (entry, index) in batchEntries.Select((entry, index) => (entry, index)))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (entry.Revision != 0) throw new InvalidDataException("L'importazione accetta solo nuove voci.");
                            var explicitSegments = entry.SourceGroupSegments;
                            var names = explicitSegments?.ToArray() ?? (entry.SourceGroupPath ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                            if (explicitSegments == null && target.Id == metadata.RootGroupId && names.Length > 0 && names[0].Equals(target.Name, StringComparison.OrdinalIgnoreCase))
                                names = names[1..];
                            int sourceSequenceOffset = explicitSegments != null && names.Length < explicitSegments.Count
                            ? explicitSegments.Count - names.Length : 0;
                            IReadOnlyList<string?>? sourceSequences = entry.SourceGroupDefaultAutoTypeSequences;
                            IReadOnlyList<bool?>? sourceAutoTypeRules = entry.SourceGroupAutoTypeRules;
                            IReadOnlyList<bool?>? sourceSearchRules = entry.SourceGroupSearchRules;
                            var (parent, sourceInheritedSequence) = EnsureGroupPath(names, sourceSequences,
                            sourceAutoTypeRules, sourceSearchRules, sourceNotes: null, sourceIconUuids: null,
                            sourceCreatedAt: null, sourceUpdatedAt: null, sourceIconIndexes: null,
                            sourceExpandedStates: null, sourceTags: null, sourceLastAccessAt: null, sourceExpiryDates: null,
                            sourceUsageCounts: null, sourceLocationChangedAt: null, sourceSortOrders: null, sourceCustomData: null,
                            sourceKeePassUuid: null, sourcePreviousParentUuid: null,
                            sourceSequenceOffset);
                            var copy = entry.DeepClone();
                            try
                            {
                                copy.GroupId = parent;
                                // Keep imported order inside newly created source groups. An existing
                                // destination group appends the batch through WriteEntry's authenticated ordering policy.
                                if (createdGroupIds.Contains(parent))
                                {
                                    if (copy.KeePassSortOrder is int sourceOrder)
                                    {
                                        int next = checked(sourceOrder + 1);
                                        if (!nextEntryOrderByGroup.TryGetValue(parent, out int? previous) || previous.GetValueOrDefault() < next)
                                            nextEntryOrderByGroup[parent] = next;
                                    }
                                    else
                                    {
                                        if (!nextEntryOrderByGroup.TryGetValue(parent, out int? next)) next = 0;
                                        copy.KeePassSortOrder = next;
                                        nextEntryOrderByGroup[parent] = checked(next!.Value + 1);
                                    }
                                }
                                else
                                {
                                    if (!nextEntryOrderByGroup.TryGetValue(parent, out int? next))
                                    {
                                        next = NextAuthenticatedEntrySortOrder(c, tx, key, metadata, parent);
                                        nextEntryOrderByGroup[parent] = next;
                                    }
                                    if (next.HasValue)
                                    {
                                        copy.KeePassSortOrder = next.Value;
                                        nextEntryOrderByGroup[parent] = checked(next.Value + 1);
                                    }
                                    else copy.KeePassSortOrder = null;
                                }
                                if (string.IsNullOrWhiteSpace(copy.AutoTypeSequence) && !string.IsNullOrWhiteSpace(sourceInheritedSequence))
                                {
                                    string? destinationInheritedSequence = null;
                                    Guid? currentGroupId = parent;
                                    while (currentGroupId.HasValue && groupsById.TryGetValue(currentGroupId.Value, out var currentGroup))
                                    {
                                        if (!string.IsNullOrWhiteSpace(currentGroup.DefaultAutoTypeSequence))
                                        {
                                            destinationInheritedSequence = currentGroup.DefaultAutoTypeSequence;
                                            break;
                                        }
                                        currentGroupId = currentGroup.ParentId;
                                    }
                                    if (destinationInheritedSequence == null) copy.AutoTypeSequence = sourceInheritedSequence;
                                }
                                WriteEntry(c, tx, copy, key, metadata, preserveUpdatedAt: true,
                                    assignSortOrderIfMissing: false);
                                if (entry.SourceKeePassUuid is Guid sourceId && sourceId != Guid.Empty)
                                    {
                                    if (!sourceEntryIds.TryAdd(sourceId, copy.Id))
                                        throw new InvalidDataException("L’importazione contiene UUID di voci duplicati.");
                                }
                            }
                            finally { copy.ClearSecrets(); }
                            completed++;
                            if (completed % 50 == 0 || completed == total) progress?.Report(new(completed, total));
                        }
                        if (batchGroups != null)
                        {
                            foreach (VaultImportGroup importedGroup in batchGroups)
                            {
                                if (importedGroup.LastTopVisibleEntrySourceKeePassUuid is not Guid sourceEntryUuid ||
                                    importedGroup.SourceKeePassUuid is not Guid sourceGroupUuid)
                                    continue;
                                if (!sourceGroupIds.TryGetValue(sourceGroupUuid, out Guid groupId))
                                    throw new InvalidDataException("La voce visibile del gruppo KeePass non è stata importata in modo univoco.");
                                // A merge must leave navigation on existing destination groups unchanged.
                                if (!createdGroupIds.Contains(groupId)) continue;
                                if (!sourceEntryIds.TryGetValue(sourceEntryUuid, out Guid entryId))
                                    throw new InvalidDataException("La voce visibile del gruppo KeePass non è stata importata in modo univoco.");
                                PwGroup group = groupsById[groupId];
                                if (!batchEntries.Any(entry => entry.SourceKeePassUuid == sourceEntryUuid &&
                                    entry.SourceGroupSegments?.SequenceEqual(importedGroup.Path) == true))
                                    throw new InvalidDataException("La voce visibile del gruppo KeePass non appartiene al gruppo importato.");
                                group.KeePassLastTopVisibleEntryId = entryId;
                                WriteGroup(c, tx, group, key, metadata);
                                group.Revision++;
                            }
                        }
                    }

                    ImportBatch(destination, source, sourceGroups);
                    if (recycled.Count > 0 || recycleBinGroups is { Count: > 0 })
                    {
                        if (allowRecycleBinTarget || destination.IsRecycleBin)
                            throw new InvalidDataException("Il cestino non può essere importato in un altro cestino.");
                        PwGroup bin = groups.SingleOrDefault(group => group.Id == metadata.RecycleBinGroupId && group.IsRecycleBin)
                            ?? throw new InvalidDataException("Il vault destinazione non contiene un cestino.");
                        ImportBatch(bin, recycled, recycleBinGroups);
                    }
                    if (templatesGroupSegments != null)
                    {
                        if (templatesGroupSegments.Count is < 1 or > 63)
                            throw new InvalidDataException("Il percorso del gruppo modelli XML non è valido.");
                        Guid templateParent = destination.Id;
                        foreach (string segment in templatesGroupSegments)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (string.IsNullOrWhiteSpace(segment) || segment.Length > 256)
                                throw new InvalidDataException("Nome di una cartella modelli non valido.");
                            List<PwGroup>? matches = children.TryGetValue(templateParent, out var siblings) && siblings.TryGetValue(segment, out var found)
                            ? found : null;
                            if (matches is { Count: > 1 })
                                throw new InvalidDataException("Il gruppo modelli corrisponde a più cartelle. Rinominare le cartelle duplicate.");
                            if (matches is { Count: 1 })
                            {
                                if (matches[0].Id == metadata.RecycleBinGroupId)
                                    throw new InvalidDataException("Il gruppo modelli non può essere il cestino.");
                                templateParent = matches[0].Id;
                            }
                            else
                            {
                                if (++createdCount > 10000) throw new InvalidDataException("L’importazione crea più di 10.000 cartelle.");
                                var group = new PwGroup { Name = segment, ParentId = templateParent };
                                WriteGroup(c, tx, group, key, metadata); group.Revision++; groups.Add(group); Index(group); templateParent = group.Id;
                            }
                        }
                        var previous = groups.SingleOrDefault(group => group.IsEntryTemplatesGroup);
                        if (previous != null) { previous.IsEntryTemplatesGroup = false; WriteGroup(c, tx, previous, key, metadata); previous.Revision++; }
                        var templates = groups.Single(group => group.Id == templateParent);
                        templates.IsEntryTemplatesGroup = true;
                        WriteGroup(c, tx, templates, key, metadata); templates.Revision++;
                    }
                    ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
                }
                finally
                {
                    foreach (PwCustomIcon icon in existingIcons) icon.Clear();
                    foreach (PwCustomIcon icon in mergedIcons) icon.Clear();
                    existingIcons.Clear(); mergedIcons.Clear();
                }
            }, cancellationToken).ConfigureAwait(false);
            return new(source.Count + recycled.Count, createdCount, sourceEntryIds.Count == 0 ? null : sourceEntryIds);
        }
        finally
        {
            foreach (PwCustomIcon icon in sourceIconCopies) icon.Clear();
            sourceIconCopies.Clear();
        }
    }

    private static void ValidateImportedCustomIconReferences(PwEntry entry, IReadOnlySet<Guid> knownIconIds)
    {
        ValidateImportedCustomIconReference(entry.CustomIconUuid, knownIconIds);
        foreach (PwEntryHistory history in entry.History)
        {
            if (string.IsNullOrWhiteSpace(history.SnapshotJson))
                continue;
            PwEntry snapshot = EntrySerialization.Deserialize(history.SnapshotJson);
            try { ValidateImportedCustomIconReference(snapshot.CustomIconUuid, knownIconIds); }
            finally { snapshot.ClearSecrets(); }
        }
    }

    private static void ValidateImportedCustomIconReference(Guid uuid, IReadOnlySet<Guid> knownIconIds)
    {
        if (uuid != Guid.Empty && !knownIconIds.Contains(uuid))
            throw new InvalidDataException("L’importazione contiene un riferimento a un’icona personalizzata assente dal catalogo.");
    }

    private static bool CustomIconsEqual(PwCustomIcon left, PwCustomIcon right) =>
        left.Name == right.Name && left.LastModificationTime == right.LastModificationTime &&
        left.Data.AsSpan().SequenceEqual(right.Data);
}
