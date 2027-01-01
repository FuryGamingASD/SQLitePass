using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Core.Database;

public enum VaultMergeEntityKind
{
    Group,
    Entry,
    CustomIcon,
    KeePassDeletedObject
}

public enum VaultMergeConflictKind
{
    ConcurrentChange,
    EditVersusRecycle,
    AmbiguousKeePassUuid,
    MissingFromDestination,
    CustomIconCollision,
    KeePassDeletedObjectCollision,
    GroupCycle,
    InvalidHierarchy
}

public enum VaultMergeChoice
{
    KeepDestination,
    UseSource,
    UseCommonBase
}

public sealed record VaultMergeChange(VaultMergeEntityKind EntityKind, Guid EntityId, string Action,
    IReadOnlyList<string> ChangeAreas);

public sealed record VaultMergeConflict(Guid Id, VaultMergeEntityKind EntityKind, Guid EntityId,
    VaultMergeConflictKind Kind, string Summary, IReadOnlyList<Guid> RelatedEntityIds,
    IReadOnlyList<VaultMergeChoice> AvailableChoices);

public sealed record VaultMergeDecisionAudit(
    [property: JsonPropertyName("c")] Guid ConflictId,
    [property: JsonPropertyName("e")] VaultMergeEntityKind EntityKind,
    [property: JsonPropertyName("i")] Guid EntityId,
    [property: JsonPropertyName("k")] VaultMergeConflictKind Kind,
    [property: JsonPropertyName("v")] VaultMergeChoice Choice);

public sealed record VaultMergeAuditRecord(
    [property: JsonPropertyName("f")] string Fingerprint,
    [property: JsonPropertyName("t")] DateTime CompletedAtUtc,
    [property: JsonPropertyName("b")] string BaseStamp,
    [property: JsonPropertyName("s")] string SourceStamp,
    [property: JsonPropertyName("a")] int AutomaticChangeCount,
    [property: JsonPropertyName("d")] IReadOnlyList<VaultMergeDecisionAudit> Decisions,
    [property: JsonPropertyName("x")] string? DestinationResultFingerprint = null);

public sealed record VaultMergeResult(int AddedGroups, int UpdatedGroups, int AddedEntries, int UpdatedEntries,
    int UpdatedCustomIcons, int AddedKeePassDeletedObjects, int ConflictsResolved, bool AlreadyApplied);

/// <summary>Authenticated snapshot tied to one storage transaction and its manifest stamp.</summary>
public sealed class VaultMergeSnapshot : IDisposable
{
    private bool _disposed;

    internal VaultMergeSnapshot(VaultSnapshot snapshot, string stamp, SqliteStorageProvider storage, CryptoEngine crypto)
    {
        Snapshot = snapshot;
        Stamp = stamp;
        Storage = storage;
        Crypto = crypto;
    }

    public VaultSnapshot Snapshot { get; }
    public string Stamp { get; }
    internal SqliteStorageProvider Storage { get; }
    internal CryptoEngine Crypto { get; }

    internal void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(VaultMergeSnapshot));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (PwEntry entry in Snapshot.Entries) entry.ClearSecrets();
        Snapshot.Entries.Clear();
        foreach (PwGroup group in Snapshot.Groups)
        {
            group.ClearNotes();
            foreach (string key in group.CustomData.Keys.ToArray()) group.CustomData[key] = string.Empty;
            group.CustomData.Clear();
        }
        Snapshot.Groups.Clear();
        foreach (PwCustomIcon icon in Snapshot.Metadata.CustomIcons) icon.Clear();
        Snapshot.Metadata.CustomIcons.Clear();
        Snapshot.Metadata.DefaultUserName = string.Empty;
        Snapshot.Metadata.Description = string.Empty;
        Snapshot.Metadata.KeePassCustomData.Clear();
        Snapshot.Metadata.KeePassDeletedObjects.Clear();
    }
}

/// <summary>
/// A compare-first, three-way merge. The common base is explicitly supplied by the user. SQLitePass
/// authenticates all three files and checks their vault identities, but cannot prove their ancestry.
/// </summary>
public sealed class VaultMergePlan : IDisposable
{
    private readonly List<MergeOperation> _automaticOperations;
    private readonly Dictionary<Guid, VaultMergeChoice> _resolutions = [];
    private bool _disposed;

    internal VaultMergePlan(VaultMergeSnapshot commonBase, VaultMergeSnapshot source,
        VaultMergeSnapshot destination, List<MergeOperation> automaticOperations,
        IReadOnlyList<VaultMergeChange> changes, IReadOnlyList<VaultMergeConflict> conflicts,
        int ignoredAbsences)
    {
        CommonBase = commonBase;
        Source = source;
        Destination = destination;
        _automaticOperations = automaticOperations;
        Changes = changes;
        Conflicts = conflicts;
        IgnoredAbsences = ignoredAbsences;
        Id = Guid.NewGuid();
    }

    public Guid Id { get; }
    public IReadOnlyList<VaultMergeChange> Changes { get; }
    public IReadOnlyList<VaultMergeConflict> Conflicts { get; }
    public int IgnoredAbsences { get; }
    public int PendingConflictCount => Conflicts.Count(conflict => !_resolutions.ContainsKey(conflict.Id));
    public string CommonBasePath => CommonBase.Storage.FilePath;
    public string SourcePath => Source.Storage.FilePath;
    public string DestinationPath => Destination.Storage.FilePath;
    public Guid VaultId => Destination.Snapshot.Metadata.VaultId;

    internal VaultMergeSnapshot CommonBase { get; }
    internal VaultMergeSnapshot Source { get; }
    internal VaultMergeSnapshot Destination { get; }
    internal IReadOnlyList<MergeOperation> AutomaticOperations => _automaticOperations;
    internal IReadOnlyDictionary<Guid, VaultMergeChoice> Resolutions => _resolutions;

    public void Resolve(Guid conflictId, VaultMergeChoice choice)
    {
        ThrowIfDisposed();
        VaultMergeConflict conflict = Conflicts.SingleOrDefault(item => item.Id == conflictId)
            ?? throw new ArgumentOutOfRangeException(nameof(conflictId), "Conflitto non presente nel piano.");
        if (!conflict.AvailableChoices.Contains(choice))
            throw new ArgumentException("La decisione non è disponibile per questo conflitto.", nameof(choice));
        _resolutions[conflictId] = choice;
    }

    public async Task<VaultMergeResult> ApplyAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (PendingConflictCount != 0)
            throw new InvalidOperationException("Risolvere tutti i conflitti prima di applicare il merge.");
        return await Destination.Storage.ApplyMergeAsync(this, cancellationToken).ConfigureAwait(false);
    }

    internal IEnumerable<MergeOperation> ResolvedOperations()
    {
        foreach (MergeOperation operation in _automaticOperations) yield return operation;
        foreach (VaultMergeConflict conflict in Conflicts)
        {
            VaultMergeChoice choice = _resolutions[conflict.Id];
            if (conflict.EntityKind == VaultMergeEntityKind.Group && conflict.Kind == VaultMergeConflictKind.EditVersusRecycle)
            {
                if (choice == VaultMergeChoice.KeepDestination) continue;
                MergeSourceSide selectedSide = choice == VaultMergeChoice.UseSource
                    ? MergeSourceSide.Source : MergeSourceSide.CommonBase;
                yield return new MergeOperation(VaultMergeEntityKind.Group, conflict.EntityId, selectedSide);
                VaultMergeSnapshot selected = selectedSide == MergeSourceSide.Source ? Source : CommonBase;
                foreach (Guid relatedId in conflict.RelatedEntityIds.Where(id => id != conflict.EntityId).Distinct())
                {
                    if (selected.Snapshot.Groups.Any(group => group.Id == relatedId))
                        yield return new MergeOperation(VaultMergeEntityKind.Group, relatedId, selectedSide);
                    if (selected.Snapshot.Entries.Any(entry => entry.Id == relatedId))
                        yield return new MergeOperation(VaultMergeEntityKind.Entry, relatedId, selectedSide);
                }
                continue;
            }
            if (choice == VaultMergeChoice.KeepDestination || conflict.Kind is VaultMergeConflictKind.AmbiguousKeePassUuid
                or VaultMergeConflictKind.MissingFromDestination or VaultMergeConflictKind.GroupCycle or VaultMergeConflictKind.InvalidHierarchy)
                continue;
            yield return new MergeOperation(conflict.EntityKind, conflict.EntityId,
                choice == VaultMergeChoice.UseSource ? MergeSourceSide.Source : MergeSourceSide.CommonBase);
        }
    }

    internal IReadOnlyList<VaultMergeDecisionAudit> GetAuditDecisions() => Conflicts
        .Select(conflict => new VaultMergeDecisionAudit(conflict.Id, conflict.EntityKind, conflict.EntityId,
            conflict.Kind, _resolutions[conflict.Id]))
        .ToArray();

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(VaultMergePlan));
        CommonBase.ThrowIfDisposed(); Source.ThrowIfDisposed(); Destination.ThrowIfDisposed();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CommonBase.Dispose();
        Source.Dispose();
        Destination.Dispose();
        _resolutions.Clear();
        _automaticOperations.Clear();
    }
}

internal enum MergeSourceSide { Source, CommonBase }
internal enum MergeChangedSide { Source, Destination }
internal sealed record MergeOperation(VaultMergeEntityKind EntityKind, Guid EntityId, MergeSourceSide Side);

public static class VaultMergeService
{
    private static readonly JsonSerializerOptions AuditJsonOptions = new(JsonSerializerDefaults.General);
    private static readonly JsonSerializerOptions MergeJsonOptions = EntrySerialization.Options;

    public static async Task<VaultMergePlan> CompareAsync(VaultSession commonBase, VaultSession source,
        VaultSession destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commonBase);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        return await CompareAsync(commonBase.Storage, commonBase.Crypto, source.Storage, source.Crypto,
            destination.Storage, destination.Crypto, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<VaultMergePlan> CompareAsync(SqliteStorageProvider baseStorage, CryptoEngine baseCrypto,
        SqliteStorageProvider sourceStorage, CryptoEngine sourceCrypto, SqliteStorageProvider destinationStorage,
        CryptoEngine destinationCrypto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseStorage); ArgumentNullException.ThrowIfNull(baseCrypto);
        ArgumentNullException.ThrowIfNull(sourceStorage); ArgumentNullException.ThrowIfNull(sourceCrypto);
        ArgumentNullException.ThrowIfNull(destinationStorage); ArgumentNullException.ThrowIfNull(destinationCrypto);
        if (ReferenceEquals(baseStorage, sourceStorage) || ReferenceEquals(baseStorage, destinationStorage) ||
            ReferenceEquals(sourceStorage, destinationStorage) ||
            string.Equals(baseStorage.FilePath, sourceStorage.FilePath, PathComparison) ||
            string.Equals(baseStorage.FilePath, destinationStorage.FilePath, PathComparison) ||
            string.Equals(sourceStorage.FilePath, destinationStorage.FilePath, PathComparison))
            throw new ArgumentException("Base, sorgente e destinazione devono essere tre file distinti.");

        VaultMergeSnapshot? baseSnapshot = null;
        VaultMergeSnapshot? sourceSnapshot = null;
        VaultMergeSnapshot? destinationSnapshot = null;
        try
        {
            baseSnapshot = await baseStorage.LoadMergeSnapshotAsync(baseCrypto, cancellationToken).ConfigureAwait(false);
            sourceSnapshot = await sourceStorage.LoadMergeSnapshotAsync(sourceCrypto, cancellationToken).ConfigureAwait(false);
            destinationSnapshot = await destinationStorage.LoadMergeSnapshotAsync(destinationCrypto, cancellationToken).ConfigureAwait(false);
            ValidateRelationship(baseSnapshot, sourceSnapshot, destinationSnapshot);
            return BuildPlan(baseSnapshot, sourceSnapshot, destinationSnapshot);
        }
        catch
        {
            baseSnapshot?.Dispose(); sourceSnapshot?.Dispose(); destinationSnapshot?.Dispose();
            throw;
        }
    }

    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static void ValidateRelationship(VaultMergeSnapshot commonBase, VaultMergeSnapshot source,
        VaultMergeSnapshot destination)
    {
        VaultMetadata baseline = commonBase.Snapshot.Metadata;
        VaultMetadata sourceMetadata = source.Snapshot.Metadata;
        VaultMetadata destinationMetadata = destination.Snapshot.Metadata;
        if (baseline.FormatVersion != 2 || sourceMetadata.FormatVersion != 2 || destinationMetadata.FormatVersion != 2)
            throw new InvalidOperationException("Il merge supporta solo vault SQLite Format 2.");
        if (baseline.VaultId != sourceMetadata.VaultId || baseline.VaultId != destinationMetadata.VaultId)
            throw new InvalidOperationException("I tre vault non hanno la stessa identità logica. Nessun dato è stato scritto.");
        if (baseline.RootGroupId != sourceMetadata.RootGroupId || baseline.RootGroupId != destinationMetadata.RootGroupId ||
            baseline.RecycleBinGroupId != sourceMetadata.RecycleBinGroupId || baseline.RecycleBinGroupId != destinationMetadata.RecycleBinGroupId)
            throw new InvalidOperationException("Le cartelle di sistema non condividono la stessa base. Nessun dato è stato scritto.");
    }

    private static VaultMergePlan BuildPlan(VaultMergeSnapshot commonBase, VaultMergeSnapshot source,
        VaultMergeSnapshot destination)
    {
        ValidateSnapshotTree(commonBase.Snapshot);
        ValidateSnapshotTree(source.Snapshot);
        ValidateSnapshotTree(destination.Snapshot);

        var operations = new List<MergeOperation>();
        var changes = new List<VaultMergeChange>();
        var conflicts = new List<VaultMergeConflict>();
        var ambiguous = FindAmbiguousKeePassUuids(commonBase.Snapshot, source.Snapshot, destination.Snapshot);
        var blockedIdentities = new HashSet<(VaultMergeEntityKind Kind, Guid Id)>();
        foreach (var group in ambiguous)
        {
            foreach (var identity in group.Identities) blockedIdentities.Add(identity);
            var first = group.Identities.OrderBy(item => item.Kind).ThenBy(item => item.Id).First();
            conflicts.Add(CreateConflict(first.Kind, first.Id, VaultMergeConflictKind.AmbiguousKeePassUuid,
                "UUID KeePass duplicato. Il merge non associa automaticamente identità native diverse.",
                group.Identities.Select(item => item.Id).Distinct().ToArray(), [VaultMergeChoice.KeepDestination]));
        }

        int ignoredAbsences = 0;
        MergeRecords(commonBase.Snapshot, source.Snapshot, destination.Snapshot, blockedIdentities,
            operations, changes, conflicts, ref ignoredAbsences);
        DetectSubtreeRecycleConflicts(commonBase.Snapshot, source.Snapshot, destination.Snapshot,
            operations, changes, conflicts);
        MergeCustomIcons(commonBase.Snapshot.Metadata.CustomIcons, source.Snapshot.Metadata.CustomIcons,
            destination.Snapshot.Metadata.CustomIcons, operations, changes, conflicts);
        MergeDeletedObjects(commonBase.Snapshot.Metadata.KeePassDeletedObjects,
            source.Snapshot.Metadata.KeePassDeletedObjects, destination.Snapshot.Metadata.KeePassDeletedObjects,
            operations, changes, conflicts);

        MarkInvalidHierarchyConflicts(destination.Snapshot, source.Snapshot, commonBase.Snapshot,
            operations, changes, conflicts);
        return new VaultMergePlan(commonBase, source, destination, operations, changes, conflicts, ignoredAbsences);
    }

    private static void MergeRecords(VaultSnapshot commonBase, VaultSnapshot source, VaultSnapshot destination,
        HashSet<(VaultMergeEntityKind Kind, Guid Id)> blocked, List<MergeOperation> operations,
        List<VaultMergeChange> changes, List<VaultMergeConflict> conflicts, ref int ignoredAbsences)
    {
        MergeTypedRecords(VaultMergeEntityKind.Group,
            commonBase.Groups.Where(group => group.Id != commonBase.Metadata.RootGroupId && group.Id != commonBase.Metadata.RecycleBinGroupId).ToDictionary(group => group.Id),
            source.Groups.Where(group => group.Id != source.Metadata.RootGroupId && group.Id != source.Metadata.RecycleBinGroupId).ToDictionary(group => group.Id),
            destination.Groups.Where(group => group.Id != destination.Metadata.RootGroupId && group.Id != destination.Metadata.RecycleBinGroupId).ToDictionary(group => group.Id),
            (left, right) => GroupEquivalent((PwGroup)left, (PwGroup)right),
            (left, right) => GroupContentEquivalent((PwGroup)left, (PwGroup)right),
            (model, groups) => IsGroupRecycled((PwGroup)model, groups),
            group => GroupChangeAreas(group), blocked, operations, changes, conflicts, ref ignoredAbsences);

        MergeTypedRecords(VaultMergeEntityKind.Entry, commonBase.Entries.ToDictionary(entry => entry.Id),
            source.Entries.ToDictionary(entry => entry.Id), destination.Entries.ToDictionary(entry => entry.Id),
            (left, right) => EntryEquivalent((PwEntry)left, (PwEntry)right),
            (left, right) => EntryContentEquivalent((PwEntry)left, (PwEntry)right),
            (model, groups) => IsEntryRecycled((PwEntry)model, groups),
            entry => EntryChangeAreas(entry), blocked, operations, changes, conflicts, ref ignoredAbsences,
            sourceGroups: source.Groups, destinationGroups: destination.Groups, baseGroups: commonBase.Groups);
    }

    private static void MergeTypedRecords<T>(VaultMergeEntityKind kind, Dictionary<Guid, T> baseline,
        Dictionary<Guid, T> source, Dictionary<Guid, T> destination, Func<object, object, bool> equivalent,
        Func<object, object, bool> contentEquivalent, Func<object, IReadOnlyList<PwGroup>, bool> recycled,
        Func<T, IReadOnlyList<string>> changeAreas, HashSet<(VaultMergeEntityKind Kind, Guid Id)> blocked,
        List<MergeOperation> operations, List<VaultMergeChange> changes, List<VaultMergeConflict> conflicts,
        ref int ignoredAbsences, IReadOnlyList<PwGroup>? sourceGroups = null,
        IReadOnlyList<PwGroup>? destinationGroups = null, IReadOnlyList<PwGroup>? baseGroups = null)
    {
        IReadOnlyList<PwGroup> baseTree = baseGroups ?? [], sourceTree = sourceGroups ?? [], destinationTree = destinationGroups ?? [];
        foreach (Guid id in baseline.Keys.Concat(source.Keys).Concat(destination.Keys).Distinct().Order())
        {
            if (blocked.Contains((kind, id))) continue;
            bool hasBase = baseline.TryGetValue(id, out T? b);
            bool hasSource = source.TryGetValue(id, out T? s);
            bool hasDestination = destination.TryGetValue(id, out T? d);

            if (!hasBase)
            {
                if (!hasSource) continue;
                if (!hasDestination)
                {
                    AddOperation(kind, id, MergeSourceSide.Source, s!, "Aggiunta dalla sorgente", changeAreas(s!), operations, changes);
                }
                else if (!equivalent(s!, d!))
                {
                    conflicts.Add(CreateConflict(kind, id, VaultMergeConflictKind.ConcurrentChange,
                        "Lo stesso identificatore nativo è stato aggiunto con contenuti differenti nei due rami.",
                        [id], [VaultMergeChoice.KeepDestination, VaultMergeChoice.UseSource]));
                }
                continue;
            }

            if (!hasSource || !hasDestination)
            {
                ignoredAbsences++;
                if (hasSource && !hasDestination && !equivalent(b!, s!))
                    conflicts.Add(CreateConflict(kind, id, VaultMergeConflictKind.MissingFromDestination,
                        "La destinazione non contiene più questo record. Il merge non lo ricrea da una copia divergente.",
                        [id], [VaultMergeChoice.KeepDestination]));
                continue;
            }

            bool sourceChanged = !equivalent(b!, s!);
            bool destinationChanged = !equivalent(b!, d!);
            if (!sourceChanged) continue;
            if (!destinationChanged)
            {
                AddOperation(kind, id, MergeSourceSide.Source, s!, DescribeChange(b!, s!), changeAreas(s!), operations, changes);
                continue;
            }
            if (equivalent(s!, d!)) continue;

            bool sourceContentChanged = !contentEquivalent(b!, s!);
            bool destinationContentChanged = !contentEquivalent(b!, d!);
            bool sourceRecycledChanged = recycled(b!, baseTree) != recycled(s!, sourceTree);
            bool destinationRecycledChanged = recycled(b!, baseTree) != recycled(d!, destinationTree);
            VaultMergeConflictKind conflictKind = sourceContentChanged && destinationRecycledChanged ||
                destinationContentChanged && sourceRecycledChanged
                ? VaultMergeConflictKind.EditVersusRecycle : VaultMergeConflictKind.ConcurrentChange;
            string summary = conflictKind == VaultMergeConflictKind.EditVersusRecycle
                ? "Una copia ha modificato il record mentre l’altra lo ha spostato nel o fuori dal Cestino. La scelta sostituisce l’intero record e la sua posizione."
                : "Entrambe le copie hanno cambiato lo stesso record. La scelta sostituisce il record completo, inclusi campi protetti, allegati e cronologia.";
            conflicts.Add(CreateConflict(kind, id, conflictKind, summary, [id],
                [VaultMergeChoice.KeepDestination, VaultMergeChoice.UseSource, VaultMergeChoice.UseCommonBase]));
        }
    }

    private static void MergeCustomIcons(IReadOnlyList<PwCustomIcon> baseline, IReadOnlyList<PwCustomIcon> source,
        IReadOnlyList<PwCustomIcon> destination, List<MergeOperation> operations, List<VaultMergeChange> changes,
        List<VaultMergeConflict> conflicts)
    {
        var b = baseline.ToDictionary(icon => icon.Uuid);
        var s = source.ToDictionary(icon => icon.Uuid);
        var d = destination.ToDictionary(icon => icon.Uuid);
        foreach (Guid id in b.Keys.Concat(s.Keys).Concat(d.Keys).Distinct().Order())
        {
            bool hasBase = b.TryGetValue(id, out PwCustomIcon? baseIcon);
            bool hasSource = s.TryGetValue(id, out PwCustomIcon? sourceIcon);
            bool hasDestination = d.TryGetValue(id, out PwCustomIcon? destinationIcon);
            if (!hasSource) continue; // Absence never deletes a catalog item.
            if (!hasBase)
            {
                if (!hasDestination)
                    AddOperation(VaultMergeEntityKind.CustomIcon, id, MergeSourceSide.Source, sourceIcon!, "Aggiunta icona", ["catalogo"], operations, changes);
                else if (!IconEquivalent(sourceIcon!, destinationIcon!))
                    conflicts.Add(CreateConflict(VaultMergeEntityKind.CustomIcon, id, VaultMergeConflictKind.CustomIconCollision,
                        "Lo stesso UUID icona contiene dati diversi nelle due copie.", [id],
                        [VaultMergeChoice.KeepDestination, VaultMergeChoice.UseSource]));
                continue;
            }
            if (!hasDestination) continue; // Never restore a catalog item removed from the destination.
            if (IconEquivalent(baseIcon!, sourceIcon!)) continue;
            if (IconEquivalent(baseIcon!, destinationIcon!))
                AddOperation(VaultMergeEntityKind.CustomIcon, id, MergeSourceSide.Source, sourceIcon!, "Aggiornamento icona", ["nome o immagine"], operations, changes);
            else if (!IconEquivalent(sourceIcon!, destinationIcon!))
                conflicts.Add(CreateConflict(VaultMergeEntityKind.CustomIcon, id, VaultMergeConflictKind.CustomIconCollision,
                    "Lo stesso UUID icona è stato modificato in entrambe le copie.", [id],
                    [VaultMergeChoice.KeepDestination, VaultMergeChoice.UseSource, VaultMergeChoice.UseCommonBase]));
        }
    }

    private static void MergeDeletedObjects(IReadOnlyList<KeePassDeletedObject> baseline,
        IReadOnlyList<KeePassDeletedObject> source, IReadOnlyList<KeePassDeletedObject> destination,
        List<MergeOperation> operations, List<VaultMergeChange> changes, List<VaultMergeConflict> conflicts)
    {
        var b = baseline.ToDictionary(item => item.Uuid);
        var s = source.ToDictionary(item => item.Uuid);
        var d = destination.ToDictionary(item => item.Uuid);
        foreach (Guid id in b.Keys.Concat(s.Keys).Concat(d.Keys).Distinct().Order())
        {
            if (!s.TryGetValue(id, out KeePassDeletedObject? sourceItem)) continue; // Tombstone removal is ignored.
            bool hasBase = b.TryGetValue(id, out KeePassDeletedObject? baseItem);
            bool hasDestination = d.TryGetValue(id, out KeePassDeletedObject? destinationItem);
            if (!hasBase)
            {
                if (!hasDestination)
                    AddOperation(VaultMergeEntityKind.KeePassDeletedObject, id, MergeSourceSide.Source, sourceItem,
                        "Aggiunta tombstone KeePass", ["DeletedObjects"], operations, changes);
                else if (destinationItem!.DeletedAt != sourceItem.DeletedAt)
                    conflicts.Add(CreateConflict(VaultMergeEntityKind.KeePassDeletedObject, id,
                        VaultMergeConflictKind.KeePassDeletedObjectCollision,
                        "Il tombstone KeePass con lo stesso UUID ha metadati differenti. Non è un’identità nativa SQLitePass.",
                        [id], [VaultMergeChoice.KeepDestination, VaultMergeChoice.UseSource]));
                continue;
            }
            if (!hasDestination) continue; // Keep existing destination absence; do not infer a record operation.
            if (baseItem!.DeletedAt == sourceItem.DeletedAt) continue;
            if (baseItem.DeletedAt == destinationItem!.DeletedAt)
                AddOperation(VaultMergeEntityKind.KeePassDeletedObject, id, MergeSourceSide.Source, sourceItem,
                    "Aggiornamento tombstone KeePass", ["DeletedObjects"], operations, changes);
            else if (sourceItem.DeletedAt != destinationItem.DeletedAt)
                conflicts.Add(CreateConflict(VaultMergeEntityKind.KeePassDeletedObject, id,
                    VaultMergeConflictKind.KeePassDeletedObjectCollision,
                    "Lo stesso tombstone KeePass è stato modificato in entrambe le copie.", [id],
                    [VaultMergeChoice.KeepDestination, VaultMergeChoice.UseSource, VaultMergeChoice.UseCommonBase]));
        }
    }

    private static void DetectSubtreeRecycleConflicts(VaultSnapshot commonBase, VaultSnapshot source,
        VaultSnapshot destination, List<MergeOperation> operations, List<VaultMergeChange> changes,
        List<VaultMergeConflict> conflicts)
    {
        var baseGroupMap = commonBase.Groups.ToDictionary(group => group.Id);
        var sourceGroupMap = source.Groups.ToDictionary(group => group.Id);
        var destinationGroupMap = destination.Groups.ToDictionary(group => group.Id);
        var sourceEntryMap = source.Entries.ToDictionary(entry => entry.Id);
        var destinationEntryMap = destination.Entries.ToDictionary(entry => entry.Id);
        var transitions = new List<(Guid GroupId, MergeChangedSide Side, bool FromRecycle, bool ToRecycle)>();
        foreach (PwGroup baselineGroup in commonBase.Groups.Where(group => group.Id != commonBase.Metadata.RootGroupId &&
            group.Id != commonBase.Metadata.RecycleBinGroupId))
        {
            bool fromRecycle = IsGroupRecycled(baselineGroup, commonBase.Groups);
            if (sourceGroupMap.TryGetValue(baselineGroup.Id, out PwGroup? sourceGroup))
            {
                bool toRecycle = IsGroupRecycled(sourceGroup, source.Groups);
                if (fromRecycle != toRecycle)
                    transitions.Add((baselineGroup.Id, MergeChangedSide.Source, fromRecycle, toRecycle));
            }
            if (destinationGroupMap.TryGetValue(baselineGroup.Id, out PwGroup? destinationGroup))
            {
                bool toRecycle = IsGroupRecycled(destinationGroup, destination.Groups);
                if (fromRecycle != toRecycle)
                    transitions.Add((baselineGroup.Id, MergeChangedSide.Destination, fromRecycle, toRecycle));
            }
        }

        // Moving an ancestor changes the derived recycle state of nested groups. Collapse those
        // inherited transitions while retaining independently reparented nested groups.
        var transitionKeys = transitions.Select(item => (item.GroupId, item.Side, item.FromRecycle, item.ToRecycle)).ToHashSet();
        var outermostTransitions = new List<(Guid GroupId, MergeChangedSide Side, bool FromRecycle, bool ToRecycle)>();
        foreach (var candidate in transitions)
        {
            bool hasMatchingAncestor = false;
            Guid? ancestorId = baseGroupMap[candidate.GroupId].ParentId;
            while (ancestorId is Guid parentId && baseGroupMap.TryGetValue(parentId, out PwGroup? ancestor))
            {
                if (transitionKeys.Contains((ancestor.Id, candidate.Side, candidate.FromRecycle, candidate.ToRecycle)))
                {
                    hasMatchingAncestor = true;
                    break;
                }
                ancestorId = ancestor.ParentId;
            }
            if (!hasMatchingAncestor) outermostTransitions.Add(candidate);
        }

        foreach ((Guid groupId, MergeChangedSide transitionSide, _, _) in outermostTransitions)
        {
            IReadOnlyDictionary<Guid, PwGroup> oppositeGroups = transitionSide == MergeChangedSide.Source
                ? destinationGroupMap : sourceGroupMap;
            IReadOnlyDictionary<Guid, PwEntry> oppositeEntries = transitionSide == MergeChangedSide.Source
                ? destinationEntryMap : sourceEntryMap;

            var affected = new HashSet<Guid>();
            foreach (PwGroup baselineGroup in commonBase.Groups.Where(group => group.Id != groupId &&
                IsGroupDescendantOrSelf(baseGroupMap, group.Id, groupId)))
            {
                if (oppositeGroups.TryGetValue(baselineGroup.Id, out PwGroup? oppositeGroup) &&
                    !GroupDirectEquivalent(baselineGroup, oppositeGroup))
                    affected.Add(baselineGroup.Id);
            }
            foreach (PwEntry baselineEntry in commonBase.Entries.Where(entry =>
                IsGroupDescendantOrSelf(baseGroupMap, entry.GroupId, groupId)))
            {
                if (oppositeEntries.TryGetValue(baselineEntry.Id, out PwEntry? oppositeEntry) &&
                    !EntryEquivalent(baselineEntry, oppositeEntry))
                    affected.Add(baselineEntry.Id);
            }
            if (affected.Count == 0) continue;

            affected.ExceptWith(conflicts.Where(conflict => affected.Contains(conflict.EntityId))
                .Select(conflict => conflict.EntityId));
            if (affected.Count == 0) continue;

            var inheritedGroupIds = new HashSet<Guid> { groupId };
            if (transitionSide == MergeChangedSide.Source)
            {
                foreach (PwGroup baselineNested in commonBase.Groups.Where(group => group.Id != groupId &&
                    IsGroupDescendantOrSelf(baseGroupMap, group.Id, groupId)))
                {
                    if (sourceGroupMap.TryGetValue(baselineNested.Id, out PwGroup? sourceNested) &&
                        GroupDirectEquivalent(baselineNested, sourceNested) &&
                        IsGroupRecycled(baselineNested, commonBase.Groups) != IsGroupRecycled(sourceNested, source.Groups))
                        inheritedGroupIds.Add(baselineNested.Id);
                }
            }
            foreach (MergeOperation operation in operations.Where(item => item.Side == MergeSourceSide.Source &&
                (affected.Contains(item.EntityId) || item.EntityKind == VaultMergeEntityKind.Group &&
                    inheritedGroupIds.Contains(item.EntityId))).ToArray())
            {
                operations.Remove(operation);
                changes.RemoveAll(change => change.EntityKind == operation.EntityKind && change.EntityId == operation.EntityId);
            }
            if (conflicts.Any(conflict => conflict.EntityKind == VaultMergeEntityKind.Group && conflict.EntityId == groupId))
                continue;
            conflicts.Add(CreateConflict(VaultMergeEntityKind.Group, groupId,
                VaultMergeConflictKind.EditVersusRecycle,
                "Lo spostamento del gruppo nel o fuori dal Cestino coinvolge record modificati nell’altra copia. La scelta applica la posizione e il contenuto del gruppo selezionato.",
                affected.Append(groupId).Order().ToArray(),
                [VaultMergeChoice.KeepDestination, VaultMergeChoice.UseSource, VaultMergeChoice.UseCommonBase]));
        }
    }

    private static bool GroupDirectEquivalent(PwGroup left, PwGroup right) =>
        left.ParentId == right.ParentId && GroupContentEquivalent(left, right);

    private static bool IsGroupDescendantOrSelf(IReadOnlyList<PwGroup> groups, Guid candidateId, Guid ancestorId)
    {
        return IsGroupDescendantOrSelf(groups.ToDictionary(group => group.Id), candidateId, ancestorId);
    }

    private static bool IsGroupDescendantOrSelf(IReadOnlyDictionary<Guid, PwGroup> map, Guid candidateId, Guid ancestorId)
    {
        var visited = new HashSet<Guid>();
        Guid? current = candidateId;
        while (current.HasValue && map.TryGetValue(current.Value, out PwGroup? group) && visited.Add(current.Value))
        {
            if (current.Value == ancestorId) return true;
            current = group.ParentId;
        }
        return false;
    }

    private static void MarkInvalidHierarchyConflicts(VaultSnapshot destination, VaultSnapshot source,
        VaultSnapshot commonBase, List<MergeOperation> operations, List<VaultMergeChange> changes,
        List<VaultMergeConflict> conflicts)
    {
        var merged = destination.Groups.ToDictionary(group => group.Id, group => group.DeepClone());
        foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.Group))
        {
            PwGroup? model = (operation.Side == MergeSourceSide.Source ? source : commonBase).Groups
                .SingleOrDefault(group => group.Id == operation.EntityId);
            if (model is null) continue;
            if (merged.TryGetValue(model.Id, out PwGroup? current)) { ClearGroup(current); merged[model.Id] = model.DeepClone(); }
            else merged.Add(model.Id, model.DeepClone());
        }
        var cycleIds = FindInvalidGroupIds(merged.Values.ToArray());
        foreach (Guid id in cycleIds)
        {
            MergeOperation? operation = operations.FirstOrDefault(item => item.EntityKind == VaultMergeEntityKind.Group && item.EntityId == id);
            if (operation is null) continue;
            operations.Remove(operation);
            changes.RemoveAll(change => change.EntityKind == VaultMergeEntityKind.Group && change.EntityId == id);
            conflicts.Add(CreateConflict(VaultMergeEntityKind.Group, id,
                cycleIds.Contains(id) && HasCycle(merged.Values, id) ? VaultMergeConflictKind.GroupCycle : VaultMergeConflictKind.InvalidHierarchy,
                "Le modifiche combinate produrrebbero una gerarchia ciclica, orfana o troppo profonda. Per sicurezza resta la struttura di destinazione.",
                cycleIds.Order().ToArray(), [VaultMergeChoice.KeepDestination]));
        }
        foreach (PwGroup group in merged.Values) ClearGroup(group);

        // A record cannot be added or moved into a group that the safe candidate will not contain.
        var availableGroups = destination.Groups.Select(group => group.Id).ToHashSet();
        foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.Group))
            availableGroups.Add(operation.EntityId);
        foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.Entry).ToArray())
        {
            PwEntry? entry = (operation.Side == MergeSourceSide.Source ? source : commonBase).Entries
                .SingleOrDefault(item => item.Id == operation.EntityId);
            if (entry is null || availableGroups.Contains(entry.GroupId)) continue;
            operations.Remove(operation);
            changes.RemoveAll(change => change.EntityKind == VaultMergeEntityKind.Entry && change.EntityId == operation.EntityId);
            conflicts.Add(CreateConflict(VaultMergeEntityKind.Entry, operation.EntityId,
                VaultMergeConflictKind.InvalidHierarchy,
                "La cartella scelta per questo record non è disponibile nella struttura sicura risultante. Il record della destinazione resta invariato.",
                [operation.EntityId, entry.GroupId], [VaultMergeChoice.KeepDestination]));
        }
    }

    private static HashSet<Guid> FindInvalidGroupIds(IReadOnlyCollection<PwGroup> groups)
    {
        var map = groups.ToDictionary(group => group.Id);
        var invalid = new HashSet<Guid>();
        foreach (PwGroup group in groups)
        {
            var visited = new List<Guid>();
            Guid? current = group.Id;
            while (current.HasValue)
            {
                int repeat = visited.IndexOf(current.Value);
                if (repeat >= 0)
                {
                    foreach (Guid id in visited.Skip(repeat)) invalid.Add(id);
                    break;
                }
                if (!map.TryGetValue(current.Value, out PwGroup? node)) { invalid.Add(group.Id); break; }
                visited.Add(node.Id);
                if (visited.Count > 64) { invalid.Add(group.Id); break; }
                current = node.ParentId;
            }
        }
        return invalid;
    }

    private static bool HasCycle(IEnumerable<PwGroup> groups, Guid id)
    {
        var map = groups.ToDictionary(group => group.Id);
        var visited = new HashSet<Guid>();
        Guid? current = id;
        while (current.HasValue && map.TryGetValue(current.Value, out PwGroup? node))
        {
            if (!visited.Add(node.Id)) return true;
            current = node.ParentId;
        }
        return false;
    }

    private static IReadOnlyList<(Guid Uuid, HashSet<(VaultMergeEntityKind Kind, Guid Id)> Identities)> FindAmbiguousKeePassUuids(
        params VaultSnapshot[] snapshots)
    {
        var duplicate = new Dictionary<Guid, HashSet<(VaultMergeEntityKind Kind, Guid Id)>>();
        foreach (VaultSnapshot snapshot in snapshots)
        {
            foreach (var (kind, id, uuid) in snapshot.Groups.Select(group => (VaultMergeEntityKind.Group, group.Id, group.KeePassUuid))
                .Concat(snapshot.Entries.Select(entry => (VaultMergeEntityKind.Entry, entry.Id, entry.KeePassUuid))))
            {
                if (uuid is not Guid value || value == Guid.Empty) continue;
                if (!duplicate.TryGetValue(value, out var ids)) duplicate.Add(value, ids = []);
                ids.Add((kind, id));
            }
        }
        // A UUID must identify one native object across all three authenticated snapshots.
        return duplicate.Where(pair => pair.Value.Count > 1).Select(pair => (pair.Key, pair.Value)).ToArray();
    }

    private static bool GroupEquivalent(PwGroup left, PwGroup right) =>
        GroupContentEquivalent(left, right) && left.ParentId == right.ParentId && left.IsRecycleBin == right.IsRecycleBin;

    private static bool GroupContentEquivalent(PwGroup left, PwGroup right) => CanonicalModelEqual(NormalizeGroup(left), NormalizeGroup(right));

    private static PwGroup NormalizeGroup(PwGroup group)
    {
        PwGroup clone = group.DeepClone();
        clone.Revision = 0; clone.ParentId = null; clone.UpdatedAt = default; clone.LastAccessAt = null;
        clone.LocationChangedAt = null; clone.IsRoot = false; clone.IsRecycleBin = false; clone.IsSelected = false;
        return clone;
    }

    private static bool EntryEquivalent(PwEntry left, PwEntry right) =>
        EntryContentEquivalent(left, right) && left.GroupId == right.GroupId;

    private static bool EntryContentEquivalent(PwEntry left, PwEntry right) => CanonicalModelEqual(NormalizeEntry(left), NormalizeEntry(right));

    private static PwEntry NormalizeEntry(PwEntry entry)
    {
        PwEntry clone = entry.DeepClone();
        clone.Revision = 0; clone.GroupId = Guid.Empty; clone.UpdatedAt = default; clone.LastAccessAt = default;
        clone.LocationChangedAt = null;
        return clone;
    }

    private static bool CanonicalModelEqual<T>(T left, T right)
    {
        byte[] leftBytes = SerializeCanonical(left);
        byte[] rightBytes = SerializeCanonical(right);
        try { return leftBytes.Length == rightBytes.Length && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes); }
        finally { CryptographicOperations.ZeroMemory(leftBytes); CryptographicOperations.ZeroMemory(rightBytes); ClearModel(left); ClearModel(right); }
    }

    private static byte[] SerializeCanonical<T>(T model)
    {
        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(model, MergeJsonOptions);
        using var document = JsonDocument.Parse(raw);
        using var stream = new MemoryStream();
        try
        {
            using (var writer = new Utf8JsonWriter(stream)) WriteCanonical(document.RootElement, writer);
            if (!stream.TryGetBuffer(out ArraySegment<byte> buffer)) throw new InvalidOperationException("Canonical merge buffer is unavailable.");
            byte[] result = buffer.AsSpan(0, checked((int)stream.Length)).ToArray();
            CryptographicOperations.ZeroMemory(buffer.AsSpan());
            return result;
        }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }

    private static void WriteCanonical(JsonElement element, Utf8JsonWriter writer)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty property in element.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
                { writer.WritePropertyName(property.Name); WriteCanonical(property.Value, writer); }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in element.EnumerateArray()) WriteCanonical(item, writer);
                writer.WriteEndArray();
                break;
            default: element.WriteTo(writer); break;
        }
    }

    private static void ClearModel<T>(T model)
    {
        if (model is PwEntry entry) entry.ClearSecrets();
        else if (model is PwGroup group) ClearGroup(group);
    }

    private static void ClearGroup(PwGroup group)
    {
        group.ClearNotes();
        foreach (string key in group.CustomData.Keys.ToArray()) group.CustomData[key] = string.Empty;
        group.CustomData.Clear();
    }

    private static bool IconEquivalent(PwCustomIcon left, PwCustomIcon right) =>
        left.Name == right.Name && left.LastModificationTime == right.LastModificationTime &&
        left.Data.Length == right.Data.Length && CryptographicOperations.FixedTimeEquals(left.Data, right.Data);

    private static bool IsGroupRecycled(PwGroup group, IReadOnlyList<PwGroup> groups) => group.IsRecycleBin ||
        groups.FirstOrDefault(item => item.Id == group.Id)?.IsRecycleBin == true;

    private static bool IsEntryRecycled(PwEntry entry, IReadOnlyList<PwGroup> groups) =>
        groups.FirstOrDefault(item => item.Id == entry.GroupId)?.IsRecycleBin == true;

    private static IReadOnlyList<string> GroupChangeAreas(PwGroup group) => ["contenuto o posizione"];
    private static IReadOnlyList<string> EntryChangeAreas(PwEntry entry) => ["campi, posizione, allegati o cronologia"];

    private static string DescribeChange(object baseline, object source) => baseline switch
    {
        PwGroup left when source is PwGroup right && left.ParentId != right.ParentId => "Spostamento o rinomina",
        PwEntry left when source is PwEntry right && left.GroupId != right.GroupId => "Spostamento",
        _ => "Modifica dalla sorgente"
    };

    private static void AddOperation(VaultMergeEntityKind kind, Guid id, MergeSourceSide side, object value,
        string action, IReadOnlyList<string> areas, List<MergeOperation> operations, List<VaultMergeChange> changes)
    {
        operations.Add(new MergeOperation(kind, id, side));
        changes.Add(new VaultMergeChange(kind, id, action, areas));
    }

    private static VaultMergeConflict CreateConflict(VaultMergeEntityKind kind, Guid id,
        VaultMergeConflictKind conflictKind, string summary, IReadOnlyList<Guid> relatedIds,
        IReadOnlyList<VaultMergeChoice> choices) => new(Guid.NewGuid(), kind, id, conflictKind, summary, relatedIds, choices);

    private static void ValidateSnapshotTree(VaultSnapshot snapshot)
    {
        var map = snapshot.Groups.ToDictionary(group => group.Id);
        if (map.Count != snapshot.Groups.Count) throw new InvalidDataException("Identificatori nativi di gruppo duplicati nel merge.");
        foreach (PwGroup group in snapshot.Groups)
        {
            var visited = new HashSet<Guid>();
            PwGroup? current = group;
            while (current is not null)
            {
                if (!visited.Add(current.Id) || visited.Count > 64)
                    throw new InvalidDataException("Il merge richiede gerarchie di gruppi acicliche e con profondità massima 64.");
                if (current.ParentId is Guid parent && !map.TryGetValue(parent, out current))
                    throw new InvalidDataException("Il merge contiene un gruppo orfano.");
                if (current.ParentId is null) current = null;
            }
        }
        if (snapshot.Entries.Any(entry => !map.ContainsKey(entry.GroupId)))
            throw new InvalidDataException("Il merge contiene una voce senza gruppo.");
    }
}

public sealed partial class SqliteStorageProvider
{
    private const int MaximumMergeAuditRecords = 64;
    private const int MaximumMergeAuditPlaintextBytes = 11_900;
    private const string MergeAuditKeyPrefix = "SQLitePass.MergeAudit.v1/";
    private static string MergeAuditContext(VaultMetadata metadata, Guid rootId, string fingerprint) =>
        $"SQLitePass/merge-audit/{metadata.VaultId:D}/{rootId:D}/{fingerprint}";

    internal static void ReencryptMergeAuditRecords(PwGroup root, VaultMetadata metadata,
        CryptoEngine sourceCrypto, CryptoEngine destinationCrypto)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(sourceCrypto);
        ArgumentNullException.ThrowIfNull(destinationCrypto);
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string key, string value) in root.CustomData.Where(pair =>
            pair.Key.StartsWith(MergeAuditKeyPrefix, StringComparison.Ordinal)))
        {
            string fingerprint = key[MergeAuditKeyPrefix.Length..];
            if (fingerprint.Length != 64 || fingerprint.Any(character => !Uri.IsHexDigit(character)) ||
                value.Length > KeePassCustomData.MaximumValueLength)
                continue;
            byte[]? encrypted = null;
            byte[]? plain = null;
            byte[]? replacement = null;
            try
            {
                encrypted = Convert.FromBase64String(value);
                plain = sourceCrypto.DecryptBytes(encrypted, MergeAuditContext(metadata, root.Id, fingerprint));
                VaultMergeAuditRecord? record = JsonSerializer.Deserialize<VaultMergeAuditRecord>(plain);
                if (record is null || record.Decisions is null ||
                    !StringComparer.Ordinal.Equals(record.Fingerprint, fingerprint) ||
                    record.CompletedAtUtc == default || record.Decisions.Count > 100_000)
                    continue;
                replacement = destinationCrypto.EncryptBytes(plain, MergeAuditContext(metadata, root.Id, fingerprint));
                replacements.Add(key, Convert.ToBase64String(replacement));
            }
            catch (CryptographicException) { }
            catch (FormatException) { }
            catch (JsonException) { }
            finally
            {
                if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
                if (plain is not null) CryptographicOperations.ZeroMemory(plain);
                if (replacement is not null) CryptographicOperations.ZeroMemory(replacement);
            }
        }
        foreach ((string key, string value) in replacements) root.CustomData[key] = value;
        replacements.Clear();
    }

    public Task<VaultMergeSnapshot> LoadMergeSnapshotAsync(CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            var entries = ReadEntries(connection, transaction, key, metadata, includeDetails: true,
                cancellationToken: cancellationToken);
            try
            {
                ValidateTree(groups, entries);
                ValidateSystemGroups(groups, metadata);
                metadata.DefaultUserName = string.IsNullOrEmpty(metadata.DefaultUserNameProtected)
                    ? string.Empty : key.DecryptString(metadata.DefaultUserNameProtected, DefaultUserNameContext(metadata));
                metadata.Description = string.IsNullOrEmpty(metadata.DescriptionProtected)
                    ? string.Empty : key.DecryptString(metadata.DescriptionProtected, DescriptionContext(metadata));
                metadata.CustomIcons.AddRange(DecryptCustomIcons(metadata, key));
                var snapshot = new VaultSnapshot(metadata, groups, entries);
                return new VaultMergeSnapshot(snapshot, SnapshotStamp(connection, transaction), this, crypto);
            }
            catch
            {
                foreach (PwEntry entry in entries) entry.ClearSecrets();
                foreach (PwGroup group in groups) group.ClearNotes();
                throw;
            }
        }, cancellationToken);
    }

    public Task<IReadOnlyList<VaultMergeAuditRecord>> LoadMergeAuditAsync(CancellationToken cancellationToken = default) =>
        ReadAsync((connection, transaction, crypto, metadata) =>
        {
            List<PwGroup> groups = ReadGroups(connection, transaction, crypto, metadata);
            try
            {
                PwGroup root = groups.Single(group => group.Id == metadata.RootGroupId);
                return (IReadOnlyList<VaultMergeAuditRecord>)ReadMergeAudit(root, metadata, crypto);
            }
            finally { foreach (PwGroup group in groups) ClearMergeGroup(group); }
        }, cancellationToken);

    internal async Task<VaultMergeResult> ApplyMergeAsync(VaultMergePlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!ReferenceEquals(plan.Destination.Storage, this))
            throw new ArgumentException("Il piano di merge ha una destinazione diversa dal provider.", nameof(plan));
        plan.CommonBase.ThrowIfDisposed(); plan.Source.ThrowIfDisposed(); plan.Destination.ThrowIfDisposed();
        CheckCrypto(plan.Destination.Crypto);

        // Base and source are reauthenticated after the user confirms. Destination is checked again inside
        // its single write transaction below. The three files cannot be committed atomically as one unit.
        string currentBaseStamp = await plan.CommonBase.Storage.LoadSnapshotStampAsync(cancellationToken).ConfigureAwait(false);
        if (!StringComparer.Ordinal.Equals(currentBaseStamp, plan.CommonBase.Stamp))
            throw new VaultConflictException("La base comune è cambiata dopo il confronto. Ricreare il piano.");
        string currentSourceStamp = await plan.Source.Storage.LoadSnapshotStampAsync(cancellationToken).ConfigureAwait(false);
        if (!StringComparer.Ordinal.Equals(currentSourceStamp, plan.Source.Stamp))
            throw new VaultConflictException("La sorgente è cambiata dopo il confronto. Ricreare il piano.");

        MergeOperation[] operations = plan.ResolvedOperations().ToArray();
        ValidateResolvedMergeShape(plan, operations);
        string fingerprint = MergeFingerprint(plan);
        string auditKey = MergeAuditKeyPrefix + fingerprint;
        PwGroup destinationRoot = plan.Destination.Snapshot.Groups.Single(group => group.Id == plan.Destination.Snapshot.Metadata.RootGroupId);
        IReadOnlyList<VaultMergeDecisionAudit> decisions = plan.GetAuditDecisions();
        List<VaultMergeAuditRecord> destinationAudit = ReadMergeAudit(destinationRoot,
            plan.Destination.Snapshot.Metadata, plan.Destination.Crypto);
        bool auditKeyAlreadyApplied = destinationRoot.CustomData.ContainsKey(auditKey);
        bool noOperationsToApply = operations.Length == 0 && plan.Conflicts.Count == 0;
        bool hasMatchingPriorDecision = !auditKeyAlreadyApplied && !noOperationsToApply && destinationAudit.Any(record =>
            StringComparer.Ordinal.Equals(record.BaseStamp, plan.CommonBase.Stamp) &&
            StringComparer.Ordinal.Equals(record.SourceStamp, plan.Source.Stamp) &&
            record.DestinationResultFingerprint is not null &&
            SameMergeDecisions(record.Decisions, decisions));
        string? destinationContentFingerprint = hasMatchingPriorDecision
            ? MergeDestinationContentFingerprint(plan.Destination.Snapshot) : null;
        bool resultWasAlreadyApplied = destinationContentFingerprint is not null && destinationAudit.Any(record =>
            StringComparer.Ordinal.Equals(record.BaseStamp, plan.CommonBase.Stamp) &&
            StringComparer.Ordinal.Equals(record.SourceStamp, plan.Source.Stamp) &&
            StringComparer.Ordinal.Equals(record.DestinationResultFingerprint, destinationContentFingerprint) &&
            SameMergeDecisions(record.Decisions, decisions));
        if (auditKeyAlreadyApplied || resultWasAlreadyApplied || noOperationsToApply)
        {
            string currentDestinationStamp = await plan.Destination.Storage.LoadSnapshotStampAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!StringComparer.Ordinal.Equals(currentDestinationStamp, plan.Destination.Stamp))
                throw new VaultConflictException("La destinazione è cambiata dopo il confronto. Ricreare il piano.");
            return new VaultMergeResult(0, 0, 0, 0, 0, 0, 0, AlreadyApplied: true);
        }

        int addedGroups = 0, updatedGroups = 0, addedEntries = 0, updatedEntries = 0, updatedIcons = 0, addedDeletedObjects = 0;
        await WriteAsync((connection, transaction, crypto, metadata) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (metadata.VaultId != plan.VaultId || SnapshotStamp(connection, transaction) != plan.Destination.Stamp)
                throw new VaultConflictException("La destinazione è cambiata dopo il confronto. Nessun dato è stato scritto.");
            if (metadata.RootGroupId != plan.Destination.Snapshot.Metadata.RootGroupId ||
                metadata.RecycleBinGroupId != plan.Destination.Snapshot.Metadata.RecycleBinGroupId)
                throw new VaultConflictException("Le cartelle di sistema della destinazione sono cambiate. Ricreare il piano.");

            string recoveryPath = PreservedBackupPath("pre-merge");
            CreateSnapshot(recoveryPath);
            VerifyBackupCandidate(recoveryPath);

            var currentGroups = ReadGroups(connection, transaction, crypto, metadata);
            var currentEntries = ReadEntries(connection, transaction, crypto, metadata, includeDetails: true,
                cancellationToken: cancellationToken);
            try
            {
                var groupMap = currentGroups.ToDictionary(group => group.Id);
                var entryMap = currentEntries.ToDictionary(entry => entry.Id);
                var iconMap = DecryptCustomIcons(metadata, crypto).ToDictionary(icon => icon.Uuid);
                try
                {
                    MergeOperation[] iconOperations = operations.Where(item => item.EntityKind == VaultMergeEntityKind.CustomIcon).ToArray();
                    foreach (MergeOperation operation in iconOperations)
                    {
                        PwCustomIcon? incoming = FindIcon(plan, operation);
                        if (incoming is null) continue;
                        if (iconMap.TryGetValue(operation.EntityId, out PwCustomIcon? existing))
                        {
                            if (IconBytesEqual(existing, incoming)) continue;
                            existing.Clear();
                            iconMap[operation.EntityId] = incoming.DeepClone();
                        }
                        else iconMap.Add(operation.EntityId, incoming.DeepClone());
                        updatedIcons++;
                    }
                    PwCustomIcon.ValidateCollection(iconMap.Values);
                    if (iconOperations.Length > 0)
                        metadata.CustomIconsProtected = EncryptCustomIcons(iconMap.Values.ToArray(), crypto, metadata);

                    foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.KeePassDeletedObject))
                    {
                        KeePassDeletedObject? incoming = FindDeletedObject(plan, operation);
                        if (incoming is null) continue;
                        KeePassDeletedObject? existing = metadata.KeePassDeletedObjects.SingleOrDefault(item => item.Uuid == incoming.Uuid);
                        if (existing is null)
                        {
                            metadata.KeePassDeletedObjects.Add(new KeePassDeletedObject { Uuid = incoming.Uuid, DeletedAt = incoming.DeletedAt });
                            addedDeletedObjects++;
                        }
                        else existing.DeletedAt = incoming.DeletedAt;
                    }
                    VaultMetadata.ValidateKeePassDeletedObjects(metadata.KeePassDeletedObjects);

                    foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.Group))
                    {
                        PwGroup? incoming = FindGroup(plan, operation);
                        if (incoming is null) continue;
                        bool existed = groupMap.TryGetValue(incoming.Id, out PwGroup? current);
                        var copy = incoming.DeepClone();
                        copy.Revision = existed ? current!.Revision : 0;
                        if (copy.ParentId == metadata.RecycleBinGroupId || IsInRecycleBin(copy.ParentId, groupMap, metadata.RecycleBinGroupId))
                            copy.IsEntryTemplatesGroup = false;
                        WriteGroup(connection, transaction, copy, crypto, metadata);
                        if (existed) updatedGroups++; else addedGroups++;
                        if (current is not null) ClearMergeGroup(current);
                        groupMap[incoming.Id] = copy.DeepClone();
                        ClearMergeGroup(copy);
                    }

                    List<PwGroup> finalGroups = ReadGroups(connection, transaction, crypto, metadata);
                    try
                    {
                        ValidateTree(finalGroups, []);
                        ValidateSystemGroups(finalGroups, metadata);
                        var finalGroupMap = finalGroups.ToDictionary(group => group.Id);
                        var originalDestinationGroupIds = plan.Destination.Snapshot.Groups.Select(group => group.Id).ToHashSet();
                        var nextEntryOrderByGroup = new Dictionary<Guid, int?>();
                        int? ReserveEntryOrder(Guid groupId)
                        {
                            if (!nextEntryOrderByGroup.TryGetValue(groupId, out int? next))
                            {
                                next = NextAuthenticatedEntrySortOrder(connection, transaction, crypto, metadata, groupId);
                                nextEntryOrderByGroup[groupId] = next;
                            }
                            if (next.HasValue) nextEntryOrderByGroup[groupId] = checked(next.Value + 1);
                            return next;
                        }
                        foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.Entry))
                        {
                            PwEntry? incoming = FindEntry(plan, operation);
                            if (incoming is null) continue;
                            if (!finalGroupMap.ContainsKey(incoming.GroupId))
                                throw new VaultConflictException("La gerarchia è cambiata e la cartella scelta per una voce non esiste più.");
                            bool existed = entryMap.TryGetValue(incoming.Id, out PwEntry? current);
                            var copy = incoming.DeepClone();
                            copy.Revision = existed ? current!.Revision : 0;
                            bool moved = current is not null && current.GroupId != copy.GroupId;
                            if (current is not null && moved)
                                ClearMovedEntryNavigation(connection, transaction, crypto, metadata, current.GroupId, copy.Id, finalGroups);
                            if (moved || !existed && originalDestinationGroupIds.Contains(copy.GroupId))
                                copy.KeePassSortOrder = ReserveEntryOrder(copy.GroupId);
                            else if (current is not null && copy.KeePassSortOrder == null && current.GroupId == copy.GroupId)
                                copy.KeePassSortOrder = current.KeePassSortOrder;
                            WriteEntry(connection, transaction, copy, crypto, metadata, assignSortOrderIfMissing: false);
                            if (existed) updatedEntries++; else addedEntries++;
                            current?.ClearSecrets();
                            entryMap[incoming.Id] = copy;
                            copy.ClearSecrets();
                        }
                        var verifiedGroups = ReadGroups(connection, transaction, crypto, metadata);
                        var verifiedEntries = ReadEntries(connection, transaction, crypto, metadata, includeDetails: false,
                            cancellationToken: cancellationToken);
                        try
                        {
                            ValidateTree(verifiedGroups, verifiedEntries);
                            ValidateSystemGroups(verifiedGroups, metadata);
                            ValidateMergedIconReferences(verifiedGroups, verifiedEntries, iconMap.Keys.ToHashSet());
                        }
                        finally
                        {
                            foreach (PwGroup group in verifiedGroups) ClearMergeGroup(group);
                            foreach (PwEntry entry in verifiedEntries) entry.ClearSecrets();
                        }
                    }
                    finally { foreach (PwGroup group in finalGroups) ClearMergeGroup(group); }

                    List<PwGroup> auditGroups = ReadGroups(connection, transaction, crypto, metadata);
                    try
                    {
                        List<PwEntry> auditEntries = ReadEntries(connection, transaction, crypto, metadata,
                            includeDetails: true, cancellationToken: cancellationToken);
                        try
                        {
                            PwGroup root = auditGroups.Single(group => group.Id ==
                                (metadata.RootGroupId ?? throw new InvalidDataException("Radice vault mancante durante il merge.")));
                            List<VaultMergeAuditRecord> audit = ReadMergeAudit(root, metadata, crypto);
                            if (!audit.Any(record => StringComparer.Ordinal.Equals(record.Fingerprint, fingerprint)))
                            {
                                string destinationResultFingerprint = MergeDestinationContentFingerprint(metadata,
                                    auditGroups, auditEntries, iconMap.Values);
                                byte[] plain = JsonSerializer.SerializeToUtf8Bytes(new VaultMergeAuditRecord(fingerprint,
                                    DateTime.UtcNow, plan.CommonBase.Stamp, plan.Source.Stamp,
                                    plan.AutomaticOperations.Count, decisions, destinationResultFingerprint));
                                try
                                {
                                    if (plain.Length > MaximumMergeAuditPlaintextBytes)
                                        throw new VaultConflictException("Il registro protetto delle decisioni supererebbe il limite sicuro. Ridurre i conflitti e ripetere il confronto.");
                                    string keyName = auditKey;
                                    if (!root.CustomData.ContainsKey(keyName))
                                    {
                                        string[] oldKeys = root.CustomData.Keys.Where(key => key.StartsWith(MergeAuditKeyPrefix, StringComparison.Ordinal)).ToArray();
                                        int removeCount = Math.Max(0, oldKeys.Length - MaximumMergeAuditRecords + 1);
                                        for (int i = 0; i < removeCount; i++) root.CustomData.Remove(oldKeys[i]);
                                        if (root.CustomData.Count >= KeePassCustomData.MaximumItems)
                                            throw new VaultConflictException("Il gruppo radice ha raggiunto il limite di metadati personalizzati. Il merge non può conservare la traccia protetta.");
                                    }
                                    byte[] encrypted = crypto.EncryptBytes(plain, MergeAuditContext(metadata, root.Id, fingerprint));
                                    string protectedRecord;
                                    try { protectedRecord = Convert.ToBase64String(encrypted); }
                                    finally { CryptographicOperations.ZeroMemory(encrypted); }
                                    root.CustomData[keyName] = protectedRecord;
                                    KeePassCustomData.Validate(root.CustomData, "Traccia protetta del merge");
                                    WriteGroup(connection, transaction, root, crypto, metadata, preserveUpdatedAt: true);
                                    root.Revision++;
                                }
                                finally { CryptographicOperations.ZeroMemory(plain); }
                            }
                        }
                        finally { foreach (PwEntry entry in auditEntries) entry.ClearSecrets(); }
                    }
                    finally { foreach (PwGroup group in auditGroups) ClearMergeGroup(group); }
                }
                finally
                {
                    foreach (PwCustomIcon icon in iconMap.Values) icon.Clear();
                    foreach (PwGroup group in groupMap.Values) ClearMergeGroup(group);
                    foreach (PwEntry entry in entryMap.Values) entry.ClearSecrets();
                }
            }
            finally
            {
                foreach (PwGroup group in currentGroups) ClearMergeGroup(group);
                foreach (PwEntry entry in currentEntries) entry.ClearSecrets();
            }
        }, cancellationToken, preservedBackupPurpose: null).ConfigureAwait(false);

        return new VaultMergeResult(addedGroups, updatedGroups, addedEntries, updatedEntries,
            updatedIcons, addedDeletedObjects, plan.Conflicts.Count, AlreadyApplied: false);
    }

    private static void ValidateResolvedMergeShape(VaultMergePlan plan, IReadOnlyList<MergeOperation> operations)
    {
        List<PwGroup> groups = plan.Destination.Snapshot.Groups.Select(group => group.DeepClone()).ToList();
        var entryGroups = plan.Destination.Snapshot.Entries.ToDictionary(entry => entry.Id, entry => entry.GroupId);
        var groupIconIds = groups.ToDictionary(group => group.Id, group => group.CustomIconUuid);
        var entryIconIds = plan.Destination.Snapshot.Entries.ToDictionary(entry => entry.Id, entry => entry.CustomIconUuid);
        try
        {
            foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.Group))
            {
                PwGroup? incoming = FindGroup(plan, operation);
                if (incoming is null) continue;
                PwGroup copy = incoming.DeepClone();
                if (copy.ParentId == plan.Destination.Snapshot.Metadata.RecycleBinGroupId ||
                    IsInRecycleBin(copy.ParentId, groups.ToDictionary(group => group.Id),
                        plan.Destination.Snapshot.Metadata.RecycleBinGroupId))
                    copy.IsEntryTemplatesGroup = false;
                int index = groups.FindIndex(group => group.Id == copy.Id);
                if (index >= 0)
                {
                    groupIconIds[copy.Id] = copy.CustomIconUuid;
                    ClearMergeGroup(groups[index]);
                    groups[index] = copy;
                }
                else
                {
                    groups.Add(copy);
                    groupIconIds.Add(copy.Id, copy.CustomIconUuid);
                }
            }

            var groupMap = groups.ToDictionary(group => group.Id);
            foreach (PwGroup group in groups)
                group.IsRecycleBin = group.Id == plan.Destination.Snapshot.Metadata.RecycleBinGroupId ||
                    IsInRecycleBin(group.ParentId, groupMap, plan.Destination.Snapshot.Metadata.RecycleBinGroupId);

            foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.Entry))
            {
                PwEntry? incoming = FindEntry(plan, operation);
                if (incoming is null) continue;
                entryGroups[incoming.Id] = incoming.GroupId;
                entryIconIds[incoming.Id] = incoming.CustomIconUuid;
            }

            try
            {
                ValidateTree(groups, []);
                if (entryGroups.Values.Any(groupId => !groupMap.ContainsKey(groupId)))
                    throw new InvalidDataException("Voce senza gruppo.");
                ValidateSystemGroups(groups, plan.Destination.Snapshot.Metadata);
            }
            catch (InvalidDataException)
            {
                throw new VaultConflictException("Le decisioni selezionate produrrebbero una gerarchia o un gruppo di sistema non valido. Nessun dato è stato scritto. Modificare le scelte e ripetere.");
            }

            var iconIds = plan.Destination.Snapshot.Metadata.CustomIcons.Select(icon => icon.Uuid).ToHashSet();
            foreach (MergeOperation operation in operations.Where(item => item.EntityKind == VaultMergeEntityKind.CustomIcon))
                if (FindIcon(plan, operation) is not null) iconIds.Add(operation.EntityId);
            if (groupIconIds.Values.Any(iconId => iconId != Guid.Empty && !iconIds.Contains(iconId)) ||
                entryIconIds.Values.Any(iconId => iconId != Guid.Empty && !iconIds.Contains(iconId)))
                throw new VaultConflictException("Una modifica selezionata usa un’icona non disponibile. Nessun dato è stato scritto.");
        }
        finally
        {
            foreach (PwGroup group in groups) ClearMergeGroup(group);
        }
    }

    private static List<VaultMergeAuditRecord> ReadMergeAudit(PwGroup root, VaultMetadata metadata, CryptoEngine crypto)
    {
        var records = new List<VaultMergeAuditRecord>();
        foreach (var (key, value) in root.CustomData.Where(pair => pair.Key.StartsWith(MergeAuditKeyPrefix, StringComparison.Ordinal)))
        {
            string fingerprint = key[MergeAuditKeyPrefix.Length..];
            if (fingerprint.Length != 64 || fingerprint.Any(character => !Uri.IsHexDigit(character)) || value.Length > KeePassCustomData.MaximumValueLength)
                continue;
            byte[]? encrypted = null;
            byte[]? plain = null;
            try
            {
                encrypted = Convert.FromBase64String(value);
                plain = crypto.DecryptBytes(encrypted, MergeAuditContext(metadata, root.Id, fingerprint));
                VaultMergeAuditRecord? record = JsonSerializer.Deserialize<VaultMergeAuditRecord>(plain);
                if (record is null || !StringComparer.Ordinal.Equals(record.Fingerprint, fingerprint) ||
                    record.Decisions is null || record.Decisions.Count > 100_000 || record.CompletedAtUtc == default ||
                    record.DestinationResultFingerprint is { } resultFingerprint &&
                    (resultFingerprint.Length != 64 || resultFingerprint.Any(character => !Uri.IsHexDigit(character))))
                    continue;
                records.Add(record);
            }
            catch (CryptographicException) { }
            catch (FormatException) { }
            catch (JsonException) { }
            finally
            {
                if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
                if (plain is not null) CryptographicOperations.ZeroMemory(plain);
            }
        }
        return records.OrderBy(record => record.CompletedAtUtc).ToList();
    }

    private static bool SameMergeDecisions(IReadOnlyList<VaultMergeDecisionAudit> left,
        IReadOnlyList<VaultMergeDecisionAudit> right)
    {
        if (left.Count != right.Count) return false;
        VaultMergeDecisionAudit[] orderedLeft = left.OrderBy(item => item.EntityKind).ThenBy(item => item.EntityId)
            .ThenBy(item => item.Kind).ToArray();
        VaultMergeDecisionAudit[] orderedRight = right.OrderBy(item => item.EntityKind).ThenBy(item => item.EntityId)
            .ThenBy(item => item.Kind).ToArray();
        for (int i = 0; i < orderedLeft.Length; i++)
        {
            VaultMergeDecisionAudit a = orderedLeft[i], b = orderedRight[i];
            if (a.EntityKind != b.EntityKind || a.EntityId != b.EntityId || a.Kind != b.Kind || a.Choice != b.Choice)
                return false;
        }
        return true;
    }

    private static string MergeDestinationContentFingerprint(VaultSnapshot snapshot) =>
        MergeDestinationContentFingerprint(snapshot.Metadata, snapshot.Groups, snapshot.Entries,
            snapshot.Metadata.CustomIcons);

    private static string MergeDestinationContentFingerprint(VaultMetadata metadata, IEnumerable<PwGroup> groups,
        IEnumerable<PwEntry> entries, IEnumerable<PwCustomIcon> icons)
    {
        byte[] metadataBytes = JsonSerializer.SerializeToUtf8Bytes(metadata);
        VaultMetadata normalizedMetadata;
        try
        {
            normalizedMetadata = JsonSerializer.Deserialize<VaultMetadata>(metadataBytes)
                ?? throw new InvalidDataException("I metadati della destinazione non sono validi per il fingerprint del merge.");
        }
        finally { CryptographicOperations.ZeroMemory(metadataBytes); }
        normalizedMetadata.UpdatedAt = DateTime.UnixEpoch;

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            AppendMergeContentPart(hash, "metadata", normalizedMetadata);
            foreach (PwGroup group in groups.OrderBy(group => group.Id))
            {
                if (group.Id != normalizedMetadata.RootGroupId)
                {
                    AppendMergeContentPart(hash, "group", group);
                    continue;
                }

                PwGroup normalizedRoot = group.DeepClone();
                try
                {
                    normalizedRoot.Revision = 0;
                    foreach (string key in normalizedRoot.CustomData.Keys.Where(key =>
                        key.StartsWith(MergeAuditKeyPrefix, StringComparison.Ordinal)).ToArray())
                    {
                        normalizedRoot.CustomData[key] = string.Empty;
                        normalizedRoot.CustomData.Remove(key);
                    }
                    AppendMergeContentPart(hash, "root", normalizedRoot);
                }
                finally { ClearMergeGroup(normalizedRoot); }
            }
            foreach (PwEntry entry in entries.OrderBy(entry => entry.Id))
                AppendMergeContentPart(hash, "entry", entry);
            foreach (PwCustomIcon icon in icons.OrderBy(icon => icon.Uuid))
                AppendMergeContentPart(hash, "custom-icon", icon);
            byte[] fingerprintBytes = hash.GetHashAndReset();
            try { return Convert.ToHexString(fingerprintBytes); }
            finally { CryptographicOperations.ZeroMemory(fingerprintBytes); }
        }
        finally
        {
            normalizedMetadata.DefaultUserName = string.Empty;
            normalizedMetadata.Description = string.Empty;
            foreach (string key in normalizedMetadata.KeePassCustomData.Keys.ToArray())
                normalizedMetadata.KeePassCustomData[key] = string.Empty;
            normalizedMetadata.KeePassCustomData.Clear();
        }
    }

    private static void AppendMergeContentPart<T>(IncrementalHash hash, string partName, T value)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value, EntrySerialization.Options);
        try
        {
            byte[] name = Encoding.UTF8.GetBytes(partName);
            Span<byte> length = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32BigEndian(length, name.Length);
            hash.AppendData(length);
            hash.AppendData(name);
            BinaryPrimitives.WriteInt32BigEndian(length, payload.Length);
            hash.AppendData(length);
            hash.AppendData(payload);
        }
        finally { CryptographicOperations.ZeroMemory(payload); }
    }

    private static string MergeFingerprint(VaultMergePlan plan)
    {
        var value = new StringBuilder(plan.CommonBase.Stamp).Append('|').Append(plan.Source.Stamp)
            .Append('|').Append(plan.Destination.Stamp);
        foreach (VaultMergeDecisionAudit decision in plan.GetAuditDecisions().OrderBy(item => item.EntityKind)
            .ThenBy(item => item.EntityId).ThenBy(item => item.Kind))
            value.Append('|').Append((int)decision.EntityKind).Append(':').Append(decision.EntityId.ToString("N"))
                .Append(':').Append((int)decision.Kind).Append(':').Append((int)decision.Choice);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.ToString())));
    }

    private static bool IsInRecycleBin(Guid? parentId, IReadOnlyDictionary<Guid, PwGroup> groups, Guid? recycleBinId)
    {
        if (parentId is not Guid current || recycleBinId is not Guid bin) return false;
        var visited = new HashSet<Guid>();
        while (groups.TryGetValue(current, out PwGroup? group) && visited.Add(current))
        {
            if (current == bin) return true;
            if (group.ParentId is not Guid parent) break;
            current = parent;
        }
        return false;
    }

    private static void ValidateMergedIconReferences(IReadOnlyList<PwGroup> groups, IReadOnlyList<PwEntry> entries,
        IReadOnlySet<Guid> icons)
    {
        if (groups.Any(group => group.CustomIconUuid != Guid.Empty && !icons.Contains(group.CustomIconUuid)) ||
            entries.Any(entry => entry.CustomIconUuid != Guid.Empty && !icons.Contains(entry.CustomIconUuid)))
            throw new VaultConflictException("Una modifica selezionata usa un’icona non disponibile. Nessun dato è stato scritto.");
    }

    private static void ClearMergeGroup(PwGroup group)
    {
        group.ClearNotes();
        foreach (string key in group.CustomData.Keys.ToArray()) group.CustomData[key] = string.Empty;
        group.CustomData.Clear();
    }

    private static bool IconBytesEqual(PwCustomIcon left, PwCustomIcon right) => left.Name == right.Name &&
        left.LastModificationTime == right.LastModificationTime && left.Data.Length == right.Data.Length &&
        CryptographicOperations.FixedTimeEquals(left.Data, right.Data);

    private static PwGroup? FindGroup(VaultMergePlan plan, MergeOperation operation) =>
        (operation.Side == MergeSourceSide.Source ? plan.Source : plan.CommonBase).Snapshot.Groups
            .SingleOrDefault(group => group.Id == operation.EntityId);

    private static PwEntry? FindEntry(VaultMergePlan plan, MergeOperation operation) =>
        (operation.Side == MergeSourceSide.Source ? plan.Source : plan.CommonBase).Snapshot.Entries
            .SingleOrDefault(entry => entry.Id == operation.EntityId);

    private static PwCustomIcon? FindIcon(VaultMergePlan plan, MergeOperation operation) =>
        (operation.Side == MergeSourceSide.Source ? plan.Source : plan.CommonBase).Snapshot.Metadata.CustomIcons
            .SingleOrDefault(icon => icon.Uuid == operation.EntityId);

    private static KeePassDeletedObject? FindDeletedObject(VaultMergePlan plan, MergeOperation operation) =>
        (operation.Side == MergeSourceSide.Source ? plan.Source : plan.CommonBase).Snapshot.Metadata.KeePassDeletedObjects
            .SingleOrDefault(item => item.Uuid == operation.EntityId);
}
