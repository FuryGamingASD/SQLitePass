using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Core.Database;

public readonly record struct HmacOtpStoredCode(string Value, ulong UsedCounter, long Revision);

public sealed partial class SqliteStorageProvider
{
    private const int MaximumEntryPageSize = 500;
    private const int MaximumPasswordPreviewLength = 512;

    private readonly record struct EntryOrderKey(string Value, Guid Id);

    private static EntryOrderKey OrderKey(PwEntry entry, EntrySortField field) => new(field switch
    {
        EntrySortField.UserName => entry.UserName ?? "",
        EntrySortField.Password => entry.Password ?? "",
        EntrySortField.Url => entry.Url ?? "",
        EntrySortField.Notes => entry.Notes ?? "",
        EntrySortField.UpdatedAt => entry.UpdatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
        _ => entry.Title ?? ""
    }, entry.Id);

    private static IComparer<EntryOrderKey> OrderComparer(bool descending) => Comparer<EntryOrderKey>.Create((a, b) =>
    {
        int value = StringComparer.OrdinalIgnoreCase.Compare(a.Value, b.Value);
        if (value != 0) return descending ? -value : value;
        return a.Id.CompareTo(b.Id);
    });

    private static string SnapshotStamp(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "SELECT authentication FROM sp_metadata WHERE singleton=1";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((string)command.ExecuteScalar()!)));
    }

    private static readonly byte[] QueryStampKey = RandomNumberGenerator.GetBytes(32);
    private static string QueryStamp(EntryPageQuery query)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(query);
        try { return Convert.ToHexString(HMACSHA256.HashData(QueryStampKey, bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static long EstimatedEntryBytes(PwEntry entry) => 1024L + 2L *
        ((long)(entry.Title?.Length ?? 0) + (entry.UserName?.Length ?? 0) + (entry.GridPasswordLength ?? entry.Password?.Length ?? 0) +
        (entry.Url?.Length ?? 0) + (entry.Notes?.Length ?? 0) + (entry.Tags?.Length ?? 0) +
        (entry.GridAutoTypeSequenceLength ?? entry.AutoTypeSequence?.Length ?? 0));

    private static bool Matches(PwEntry entry, EntryPageQuery query, VaultMetadata metadata, EntrySearchMatcher? matcher,
        IReadOnlyDictionary<Guid, bool>? searchingEnabledByGroup, string? groupNotes = null, string? groupName = null,
        IReadOnlyDictionary<Guid, PwGroup>? groupsById = null, IReadOnlySet<Guid>? xpathMatches = null)
    {
        bool trash = entry.GroupId == metadata.RecycleBinGroupId || groupsById?.GetValueOrDefault(entry.GroupId)?.IsRecycleBin == true;
        if (query.OnlyRecycleBin ? !trash : trash) return false;
        bool isSearch = matcher != null || query.SearchText.Trim().Length != 0 || query.Tag.Trim().Length != 0 ||
            query.Expiry != EntryExpiryFilter.All;
        if (isSearch && !query.OnlyRecycleBin && query.AdvancedSearch?.IgnoreGroupSearchSettings != true &&
            searchingEnabledByGroup?.GetValueOrDefault(entry.GroupId, false) != true) return false;
        if (query.Expiry != EntryExpiryFilter.All)
        {
            if (!entry.ExpiryDate.HasValue) return false;
            var date = DateOnly.FromDateTime(entry.ExpiryDate.Value);
            var reference = query.ExpiryReferenceDate!.Value;
            if (query.Expiry == EntryExpiryFilter.Expired ? date >= reference : date < reference || date > reference.AddDays(30)) return false;
        }
        if (query.Tag.Trim() is { Length: > 0 } tag &&
            !HasTag(entry, tag, groupsById)) return false;
        if (matcher != null)
        {
            if (query.AdvancedSearch!.Scope == EntrySearchScope.CurrentGroup && entry.GroupId != query.GroupId) return false;
            if (matcher.IsXPath) return xpathMatches?.Contains(entry.Id) == true;
            return matcher.Matches(entry, groupNotes, groupName, groupsById);
        }
        string search = query.SearchText.Trim();
        if (search.Length == 0) return !query.GroupId.HasValue ||
            query.OnlyRecycleBin && query.GroupId == metadata.RecycleBinGroupId || entry.GroupId == query.GroupId;
        // Searching from a normal folder remains a global search of active entries.
        return entry.Title?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.UserName?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.Url?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.Notes?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.Tags?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
    }

    private static bool HasTag(PwEntry entry, string tag, IReadOnlyDictionary<Guid, PwGroup>? groupsById)
    {
        if ((entry.Tags ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(tag, StringComparer.OrdinalIgnoreCase)) return true;
        var visited = new HashSet<Guid>();
        Guid? current = entry.GroupId;
        while (current.HasValue && groupsById?.TryGetValue(current.Value, out PwGroup? group) == true && visited.Add(current.Value))
        {
            if (group.Tags.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Contains(tag, StringComparer.OrdinalIgnoreCase)) return true;
            current = group.ParentId;
        }
        return false;
    }

    public Task<VaultEntryPage> LoadEntryPageAsync(CryptoEngine crypto, EntryPageQuery query,
        EntryPageCursor? cursor = null, Guid? focusEntryId = null, CancellationToken cancellationToken = default,
        IProgress<VaultReadProgress>? progress = null) =>
        LoadEntryPageAsync(crypto, query, cursor, focusEntryId, cancellationToken, progress, forGrid: false);

    public Task<VaultEntryPage> LoadEntryGridPageAsync(CryptoEngine crypto, EntryPageQuery query,
        EntryPageCursor? cursor = null, CancellationToken cancellationToken = default) =>
        LoadEntryPageAsync(crypto, query, cursor, focusEntryId: null, cancellationToken, progress: null, forGrid: true);

    private Task<VaultEntryPage> LoadEntryPageAsync(CryptoEngine crypto, EntryPageQuery query, EntryPageCursor? cursor,
        Guid? focusEntryId, CancellationToken cancellationToken, IProgress<VaultReadProgress>? progress, bool forGrid)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.PageSize is < 1 or > MaximumEntryPageSize || query.MaximumPageBytes is < 1024 or > 64L * 1024 * 1024 ||
            query.SearchText == null || query.SearchText.Length > 4096 || !Enum.IsDefined(query.SortBy) ||
            !Enum.IsDefined(query.Expiry) || query.Tag == null || query.Tag.Length > 256 ||
            query.ExpiryReferenceDate > DateOnly.MaxValue.AddDays(-30))
            throw new ArgumentException("Unsupported entry query.", nameof(query));
        if (query.Expiry != EntryExpiryFilter.All && query.ExpiryReferenceDate == null)
            query = query with { ExpiryReferenceDate = DateOnly.FromDateTime(DateTime.Today) };
        bool isQuickSearch = query.AdvancedSearch == null && !string.IsNullOrWhiteSpace(query.SearchText);
        if (isQuickSearch)
        {
            var quick = QuickEntrySearch.Parse(query.SearchText);
            query = query with { SearchText = quick.Text, AdvancedSearch = quick.Options };
        }
        if (query.AdvancedSearch?.Scope == EntrySearchScope.CurrentGroup && !query.GroupId.HasValue)
            throw new ArgumentException("Current-group search requires a group identity.", nameof(query));
        var matcher = query.AdvancedSearch == null ? null : new EntrySearchMatcher(query.SearchText, query.AdvancedSearch);
        JsonSerializerOptions? projection = null;
        if (matcher != null && !isQuickSearch)
            projection = EntrySerialization.CreateSearchProjection(query.AdvancedSearch!.Fields,
                query.SortBy == EntrySortField.Password || matcher.NeedsPassword,
                includeOverrideUrl: matcher.NeedsOverrideUrl);
        else if (forGrid)
            projection = query.SortBy == EntrySortField.Password || matcher?.NeedsPassword == true
                ? EntrySerialization.PasswordSortedGridOptions : EntrySerialization.GridOptions;
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            string stamp = SnapshotStamp(connection, transaction), queryStamp = QueryStamp(query);
            if (cursor != null && (cursor.SnapshotStamp != stamp || cursor.QueryStamp != queryStamp)) throw new VaultPageChangedException();
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var groupsById = groups.ToDictionary(group => group.Id);
            var groupIds = groupsById.Keys.ToHashSet();
            var searchingEnabledByGroup = PwGroupRules.ResolveInherited(groups, group => group.EnableSearching, defaultValue: true);
            if (query.GroupId.HasValue && !groupIds.Contains(query.GroupId.Value)) throw new VaultPageChangedException();
            IReadOnlySet<Guid>? xpathMatches = null;
            if (matcher?.IsXPath == true)
            {
                IEnumerable<PwEntry> EnumerateXPathContextEntries()
                {
                    foreach (PwEntry entry in EnumerateEntries(connection, transaction, key, metadata, includeDetails: false,
                        cancellationToken: cancellationToken, progress: progress, projection: projection))
                    {
                        try
                        {
                            if (!groupsById.TryGetValue(entry.GroupId, out PwGroup? group))
                                throw new InvalidDataException("Entry without a group in authenticated XPath context.");
                            if (group.IsRecycleBin == query.OnlyRecycleBin) yield return entry;
                        }
                        finally { entry.ClearSecrets(); }
                    }
                }

                // The normal and Recycle Bin views are separate XPath documents. Group
                // search settings and CurrentGroup remain result filters over the selected
                // view's full document, as in the approved multi-entry XPath contract.
                PwGroup[] xpathGroups = groups.Where(group => group.Id == metadata.RootGroupId ||
                    group.IsRecycleBin == query.OnlyRecycleBin).ToArray();
                xpathMatches = matcher.MatchXPathDocument(EnumerateXPathContextEntries(), xpathGroups);
            }
            var order = OrderComparer(query.Descending);
            bool backward = cursor?.Backward == true;
            var selectionOrder = backward ? Comparer<EntryOrderKey>.Create((a, b) => order.Compare(b, a)) : order;
            // Reversed comparer makes the farthest candidate the first one to evict.
            var heap = new PriorityQueue<PwEntry, EntryOrderKey>(query.PageSize + 2,
                Comparer<EntryOrderKey>.Create((a, b) => selectionOrder.Compare(b, a)));
            EntryPageCursor? start = cursor;
            EntryOrderKey? startKey = null;
            if ((cursor?.EntryId ?? focusEntryId) is Guid anchorId)
            {
                var anchor = ReadEntries(connection, transaction, key, metadata, includeDetails: false, entryId: anchorId,
                    cancellationToken: cancellationToken, projection: projection).SingleOrDefault();
                try
                {
                    if (anchor != null && Matches(anchor, query, metadata, matcher, searchingEnabledByGroup,
                        groupsById.GetValueOrDefault(anchor.GroupId)?.Notes,
                        groupsById.GetValueOrDefault(anchor.GroupId)?.Name, groupsById, xpathMatches))
                    {
                        ClearSearchOnlyData(anchor, matcher);
                        startKey = OrderKey(anchor, query.SortBy);
                        start ??= new(anchor.Id, stamp, queryStamp, IncludeBoundary: true);
                    }
                    else if (cursor != null) throw new VaultPageChangedException();
                }
                finally { anchor?.ClearSecrets(); }
            }
            bool includeBoundary = start?.IncludeBoundary == true;
            int matched = 0, total = 0, before = 0;
            long retainedBytes = 0;
            EntryOrderKey? excludedBoundary = null;
            List<PwEntry>? selected = null;
            try
            {
                foreach (var entry in EnumerateEntries(connection, transaction, key, metadata, includeDetails: false,
                    cancellationToken: cancellationToken, progress: progress, projection: projection))
                {
                    bool retained = false;
                    try
                    {
                        total++;
                        if (!groupIds.Contains(entry.GroupId)) throw new InvalidDataException("Entry without a group.");
                        if (!Matches(entry, query, metadata, matcher, searchingEnabledByGroup,
                            groupsById.GetValueOrDefault(entry.GroupId)?.Notes,
                            groupsById.GetValueOrDefault(entry.GroupId)?.Name, groupsById, xpathMatches)) continue;
                        ClearSearchOnlyData(entry, matcher);
                        // Search-only fields never leave the scan. Preserve only the password needed for sorting.
                        foreach (var field in entry.CustomFields) field.Value = string.Empty;
                        entry.CustomFields.Clear();
                        if ((forGrid || matcher != null && !isQuickSearch) && query.SortBy != EntrySortField.Password)
                        {
                            entry.GridPasswordLength ??= entry.Password?.Length ?? 0;
                            entry.Password = string.Empty;
                        }
                        matched++;
                        var entryKey = OrderKey(entry, query.SortBy);
                        if (startKey is { } boundaryKey)
                        {
                            int comparison = selectionOrder.Compare(entryKey, boundaryKey);
                            if (comparison < 0 || comparison == 0 && !includeBoundary) { before++; continue; }
                        }
                        if (excludedBoundary is { } boundary && selectionOrder.Compare(entryKey, boundary) >= 0) continue;
                        heap.Enqueue(entry, entryKey); retained = true; retainedBytes += EstimatedEntryBytes(entry);
                        while (heap.Count > query.PageSize || heap.Count > 1 && retainedBytes > query.MaximumPageBytes)
                        {
                            var evicted = heap.Dequeue(); var evictedKey = OrderKey(evicted, query.SortBy);
                            retainedBytes -= EstimatedEntryBytes(evicted);
                            // Keep a contiguous prefix: never skip a large row and include later small rows.
                            if (excludedBoundary == null || selectionOrder.Compare(evictedKey, excludedBoundary.Value) < 0) excludedBoundary = evictedKey;
                            evicted.ClearSecrets();
                        }
                    }
                    finally { if (!retained) entry.ClearSecrets(); }
                }
                cancellationToken.ThrowIfCancellationRequested();
                selected = heap.UnorderedItems.Select(item => item.Element).OrderBy(entry => OrderKey(entry, query.SortBy), order).ToList();
                int firstIndex = selected.Count == 0 ? 0 : backward ? matched - before - selected.Count + 1 : before + 1;
                EntryPageCursor? next = null, previous = null;
                if (selected.Count > 0 && firstIndex + selected.Count - 1 < matched)
                    next = new(selected[^1].Id, stamp, queryStamp);
                if (firstIndex > 1)
                    previous = new(selected[0].Id, stamp, queryStamp, Backward: true);
                if (forGrid || matcher != null && !isQuickSearch)
                {
                    foreach (var entry in selected)
                    {
                        entry.GridPasswordLength ??= entry.Password?.Length ?? 0;
                        entry.Password = string.Empty;
                        if (forGrid)
                        {
                            entry.AutoTypeSequence = string.Empty;
                            entry.GridAutoTypeSequenceLength = null;
                        }
                    }
                }
                return new VaultEntryPage(metadata, groups, selected, matched, total, firstIndex, start, next, previous) { SnapshotStamp = stamp };
            }
            catch
            {
                foreach (var item in heap.UnorderedItems) item.Element.ClearSecrets();
                if (selected != null) foreach (var entry in selected) entry.ClearSecrets();
                throw;
            }
        }, cancellationToken, progress);
    }

    private static void ClearSearchOnlyData(PwEntry entry, EntrySearchMatcher? matcher)
    {
        if (matcher?.NeedsOverrideUrl == true) entry.OverrideUrl = string.Empty;
        if (matcher?.NeedsEntryCustomData == true) entry.CustomData.Clear();
        if (matcher?.NeedsAttachments == true)
        {
            foreach (var attachment in entry.Attachments)
                CryptographicOperations.ZeroMemory(attachment.Data);
            entry.Attachments.Clear();
        }
        if (matcher?.NeedsHistory == true)
        {
            foreach (var snapshot in entry.History) snapshot.ClearSensitiveValues();
            entry.History.Clear();
        }
    }

    public Task<IReadOnlyDictionary<Guid, string>> LoadPasswordColumnAsync(CryptoEngine crypto, string snapshotStamp,
        IReadOnlyDictionary<Guid, long> expectedRevisions, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(snapshotStamp);
        ArgumentNullException.ThrowIfNull(expectedRevisions);
        if (expectedRevisions.Count > MaximumEntryPageSize) throw new ArgumentOutOfRangeException(nameof(expectedRevisions));
        var revisions = new Dictionary<Guid, long>(expectedRevisions);
        var ids = revisions.Keys.ToArray();
        CheckCrypto(crypto);
        return ReadAsync<IReadOnlyDictionary<Guid, string>>((connection, transaction, key, metadata) =>
        {
            if (SnapshotStamp(connection, transaction) != snapshotStamp) throw new VaultPageChangedException();
            var passwords = new Dictionary<Guid, string>(ids.Length);
            if (ids.Length == 0) return passwords;
            var recycledGroups = ReadGroups(connection, transaction, key, metadata)
                .Where(group => group.IsRecycleBin).Select(group => group.Id).ToHashSet();

            foreach (var entry in EnumerateEntries(connection, transaction, key, metadata, cancellationToken: cancellationToken,
                projection: EntrySerialization.PasswordOptions, entryIds: ids))
            {
                try
                {
                    if (entry.Revision != revisions[entry.Id] || recycledGroups.Contains(entry.GroupId))
                        throw new VaultPageChangedException();
                    string password = entry.Password ?? string.Empty;
                    passwords.Add(entry.Id, password.Length <= MaximumPasswordPreviewLength ? password : password[..MaximumPasswordPreviewLength]);
                }
                finally { entry.ClearSecrets(); }
            }
            if (passwords.Count != ids.Length) throw new VaultPageChangedException();
            return passwords;
        }, cancellationToken);
    }

    public Task<List<AutoTypeCandidate>> FindAutoTypeCandidatesAsync(CryptoEngine crypto, string windowTitle,
        Guid? selectedEntryId = null, long? expectedRevision = null, CancellationToken cancellationToken = default) =>
        FindAutoTypeCandidatesCoreAsync(crypto, windowTitle, selectedEntryId, expectedRevision, cancellationToken, 2, includeUserName: false);

    public async Task<AutoTypeCandidateChoices> FindAutoTypeChoicesAsync(CryptoEngine crypto, string windowTitle,
        Guid? selectedEntryId = null, long? expectedRevision = null, CancellationToken cancellationToken = default)
    {
        const int maximumChoices = 100;
        var matches = await FindAutoTypeCandidatesCoreAsync(crypto, windowTitle, selectedEntryId, expectedRevision,
            cancellationToken, maximumChoices + 1, includeUserName: true).ConfigureAwait(false);
        if (matches.Count > maximumChoices) return new([], TooMany: true);
        return new(matches.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.UserName, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id).ToArray(), TooMany: false);
    }

    private Task<List<AutoTypeCandidate>> FindAutoTypeCandidatesCoreAsync(CryptoEngine crypto, string windowTitle,
        Guid? selectedEntryId, long? expectedRevision, CancellationToken cancellationToken, int limit, bool includeUserName)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var groupsById = groups.ToDictionary(group => group.Id);
            var enabledByGroup = PwGroupRules.ResolveInherited(groups, group => group.EnableAutoType, defaultValue: true);
            var result = new List<AutoTypeCandidate>();
            var windows = new AutoTypeWindowMatcher();
            using var referenceLookup = new AutoTypeReferenceLookup(connection, transaction, key, metadata,
                groupsById, cancellationToken);
            DateTimeOffset localNow = DateTimeOffset.Now;
            DateTimeOffset utcNow = localNow.ToUniversalTime();
            foreach (var entry in EnumerateEntries(connection, transaction, key, metadata, entryId: selectedEntryId,
                cancellationToken: cancellationToken, projection: includeUserName ? EntrySerialization.AutoTypeChoiceOptions : EntrySerialization.AutoTypeMatchOptions))
            {
                try
                {
                    entry.SourceDatabasePath = FilePath;
                    if (selectedEntryId.HasValue && expectedRevision.HasValue && entry.Revision != expectedRevision)
                        throw new VaultConflictException("Entry changed before Auto-Type.");
                    bool matches = false;
                    if (entry.AutoTypeEnabled && groupsById.GetValueOrDefault(entry.GroupId)?.IsRecycleBin == false &&
                        enabledByGroup.GetValueOrDefault(entry.GroupId))
                    {
                        if (selectedEntryId.HasValue) matches = true;
                        else
                        {
                            var groupContext = GetAutoTypeGroupContext(entry.GroupId, groupsById, metadata.RootGroupId ?? Guid.Empty);
                            PwEntry? detailedEntry = null;
                            try
                            {
                                if (AutoTypeService.WindowPatternsRequireSensitiveEntry(entry))
                                {
                                    detailedEntry = ReadEntries(connection, transaction, key, metadata, entryId: entry.Id,
                                        cancellationToken: cancellationToken, projection: EntrySerialization.AutoTypeExecutionOptions)
                                        .SingleOrDefault();
                                    if (detailedEntry != null) detailedEntry.SourceDatabasePath = FilePath;
                                    if (detailedEntry == null || detailedEntry.Revision != entry.Revision)
                                        throw new VaultConflictException("Entry changed while compiling Auto-Type window filters.");
                                }

                                PwEntry filterEntry = detailedEntry ?? entry;
                                string Expand(string value) => AutoTypeService.ExpandWindowPattern(value, filterEntry,
                                    groupContext.Notes, groupContext.Name, groupContext.Path, localNow, utcNow,
                                    referenceLookup.Resolve);
                                string compiledTitle = Expand(entry.Title ?? string.Empty);
                                string compiledUrl = Expand(entry.Url ?? string.Empty);
                                bool titleMatch = !string.IsNullOrWhiteSpace(compiledTitle) &&
                                    windowTitle.Contains(compiledTitle, StringComparison.OrdinalIgnoreCase);
                                bool urlMatch = Uri.TryCreate(compiledUrl, UriKind.Absolute, out var uri) &&
                                    !string.IsNullOrWhiteSpace(uri.Host) &&
                                    windowTitle.Contains(uri.Host, StringComparison.OrdinalIgnoreCase);
                                bool associationMatch = windows.FirstMatch(entry.AutoTypeAssociations, windowTitle, Expand) != null;
                                matches = titleMatch || urlMatch || associationMatch;
                            }
                            finally { detailedEntry?.ClearSecrets(); }
                        }
                    }
                    string userName = entry.UserName ?? "", title = entry.Title ?? "";
                    if (matches) result.Add(new(entry.Id, entry.Revision, includeUserName && title.Length > 256 ? title[..256] : title)
                    {
                        UserName = includeUserName ? (userName.Length <= 128 ? userName : userName[..128]) : null
                    });
                    if (result.Count == limit) break;
                }
                finally { entry.ClearSecrets(); }
            }
            cancellationToken.ThrowIfCancellationRequested(); return result;
        }, cancellationToken);
    }

    private static (string Name, string Path, string Notes) GetAutoTypeGroupContext(Guid groupId,
        IReadOnlyDictionary<Guid, PwGroup> groupsById, Guid rootGroupId)
    {
        if (!groupsById.TryGetValue(groupId, out var entryGroup)) return (string.Empty, string.Empty, string.Empty);
        var pathSegments = new List<string>();
        PwGroup? pathGroup = entryGroup;
        while (pathGroup != null)
        {
            pathSegments.Add(pathGroup.Name ?? string.Empty);
            if (pathGroup.Id == rootGroupId)
            {
                if (pathSegments.Count > 1) pathSegments.RemoveAt(pathSegments.Count - 1);
                break;
            }
            pathGroup = pathGroup.ParentId is { } parentId && groupsById.TryGetValue(parentId, out var parent)
                ? parent
                : null;
        }
        pathSegments.Reverse();
        return (entryGroup.Name ?? string.Empty, string.Join('.', pathSegments), entryGroup.Notes ?? string.Empty);
    }

    private static string? GetInheritedAutoTypeSequence(Guid groupId, IReadOnlyDictionary<Guid, PwGroup> groupsById)
    {
        var visited = new HashSet<Guid>();
        Guid? current = groupId;
        while (current.HasValue)
        {
            if (!visited.Add(current.Value) || !groupsById.TryGetValue(current.Value, out var group))
                throw new InvalidDataException("La gerarchia dei gruppi non è valida.");
            if (!string.IsNullOrWhiteSpace(group.DefaultAutoTypeSequence)) return group.DefaultAutoTypeSequence;
            current = group.ParentId;
        }
        return null;
    }

    private sealed class AutoTypeReferenceLookup : IDisposable
    {
        private const int MaximumCachedSearches = 4096;
        private readonly SqliteConnection _connection;
        private readonly SqliteTransaction _transaction;
        private readonly CryptoEngine _key;
        private readonly VaultMetadata _metadata;
        private readonly IReadOnlyDictionary<Guid, PwGroup> _groupsById;
        private readonly CancellationToken _cancellationToken;
        private readonly byte[] _cacheKey = RandomNumberGenerator.GetBytes(32);
        private readonly Dictionary<string, Guid?> _targetIds = new(StringComparer.Ordinal);

        public AutoTypeReferenceLookup(SqliteConnection connection, SqliteTransaction transaction, CryptoEngine key,
            VaultMetadata metadata, IReadOnlyDictionary<Guid, PwGroup> groupsById, CancellationToken cancellationToken)
        {
            _connection = connection;
            _transaction = transaction;
            _key = key;
            _metadata = metadata;
            _groupsById = groupsById;
            _cancellationToken = cancellationToken;
        }

        public AutoTypeReferenceTarget? Resolve(char searchField, string searchText)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (searchText.Length > 4096) throw new AutoTypeReferenceException("Ricerca del riferimento KeePass troppo lunga.");
            EntrySearchFields fields = searchField switch
            {
                'T' => EntrySearchFields.Title,
                'U' => EntrySearchFields.UserName,
                'P' => EntrySearchFields.Password,
                'A' => EntrySearchFields.Url,
                'N' => EntrySearchFields.Notes,
                'I' => EntrySearchFields.Title,
                'O' => EntrySearchFields.CustomNames | EntrySearchFields.CustomValues | EntrySearchFields.ProtectedCustomValues,
                _ => throw new AutoTypeReferenceException("Campo di ricerca del riferimento KeePass non supportato.")
            };
            var matcher = new EntrySearchMatcher(searchText, new EntrySearchOptions(Fields: fields));
            var uuidProbe = searchField == 'I' ? new PwEntry() : null;
            string cacheId = MakeCacheId(searchField, searchText);
            if (_targetIds.TryGetValue(cacheId, out Guid? cachedId))
            {
                if (!cachedId.HasValue) return null;
                PwEntry? cachedEntry = ReadEntries(_connection, _transaction, _key, _metadata,
                    entryId: cachedId.Value, cancellationToken: _cancellationToken,
                    projection: EntrySerialization.AutoTypeReferenceOptions).SingleOrDefault();
                if (cachedEntry == null) throw new VaultConflictException("Il riferimento KeePass è cambiato durante Auto-Type.");
                return CreateTarget(cachedEntry);
            }

            PwEntry? found = null;
            foreach (var candidate in EnumerateEntries(_connection, _transaction, _key, _metadata,
                cancellationToken: _cancellationToken, projection: EntrySerialization.AutoTypeReferenceOptions,
                stableOrder: true))
            {
                try
                {
                    if (_groupsById.GetValueOrDefault(candidate.GroupId)?.IsRecycleBin != false) { candidate.ClearSecrets(); continue; }
                    bool matches;
                    if (searchField == 'I')
                    {
                        uuidProbe!.Title = Convert.ToHexString(candidate.Id.ToByteArray());
                        matches = matcher.Matches(uuidProbe);
                    }
                    else matches = matcher.Matches(candidate);
                    if (matches) { found = candidate; break; }
                }
                catch { candidate.ClearSecrets(); throw; }
                candidate.ClearSecrets();
            }

            if (_targetIds.Count < MaximumCachedSearches) _targetIds[cacheId] = found?.Id;
            return found == null ? null : CreateTarget(found);
        }

        private AutoTypeReferenceTarget CreateTarget(PwEntry entry)
        {
            var context = GetAutoTypeGroupContext(entry.GroupId, _groupsById, _metadata.RootGroupId ?? Guid.Empty);
            return new AutoTypeReferenceTarget(entry, context.Name, context.Path, context.Notes);
        }

        private string MakeCacheId(char searchField, string searchText)
        {
            byte[] data = Encoding.UTF8.GetBytes(string.Concat(searchField, ":", searchText));
            byte[] digest = [];
            try
            {
                digest = HMACSHA256.HashData(_cacheKey, data);
                return Convert.ToHexString(digest);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(data);
                if (digest.Length != 0) CryptographicOperations.ZeroMemory(digest);
            }
        }

        public void Dispose()
        {
            CryptographicOperations.ZeroMemory(_cacheKey);
            _targetIds.Clear();
        }
    }

    public async Task<PwEntry> LoadAutoTypeEntryAsync(Guid entryId, long expectedRevision, CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        AutoTypeEntryContext context = await LoadAutoTypeEntryContextAsync(entryId, expectedRevision, crypto,
            cancellationToken).ConfigureAwait(false);
        return context.DetachEntry();
    }

    public Task<AutoTypeEntryContext> LoadAutoTypeEntryContextAsync(Guid entryId, long expectedRevision, CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var enabledByGroup = PwGroupRules.ResolveInherited(groups, group => group.EnableAutoType, defaultValue: true);
            var groupsById = groups.ToDictionary(group => group.Id);
            var entry = ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                cancellationToken: cancellationToken, projection: EntrySerialization.AutoTypeExecutionOptions).SingleOrDefault()
                ?? throw new VaultConflictException("The Auto-Type entry no longer exists.");
            entry.SourceDatabasePath = FilePath;
            if (entry.Revision != expectedRevision || !entry.AutoTypeEnabled || groupsById.GetValueOrDefault(entry.GroupId)?.IsRecycleBin == true ||
                !enabledByGroup.GetValueOrDefault(entry.GroupId) || !groupsById.ContainsKey(entry.GroupId))
            { entry.ClearSecrets(); throw new VaultConflictException("The confirmed Auto-Type entry changed or is unavailable."); }
            var groupContext = GetAutoTypeGroupContext(entry.GroupId, groupsById, metadata.RootGroupId ?? Guid.Empty);
            return new AutoTypeEntryContext(entry, groupContext.Name, groupContext.Path, groupContext.Notes);
        }, cancellationToken);
    }

    public Task<AutoTypeExecutionPlan> LoadAutoTypeExecutionPlanAsync(Guid entryId, long expectedRevision,
        string windowTitle, CryptoEngine crypto, CancellationToken cancellationToken = default,
        IReadOnlyList<PasswordGeneratorProfile>? passwordProfiles = null)
    {
        ArgumentNullException.ThrowIfNull(windowTitle);
        if (windowTitle.Length > 4096) throw new ArgumentOutOfRangeException(nameof(windowTitle));
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var groupsById = groups.ToDictionary(group => group.Id);
            var enabledByGroup = PwGroupRules.ResolveInherited(groups, group => group.EnableAutoType, defaultValue: true);
            PwEntry entry = ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                cancellationToken: cancellationToken, projection: EntrySerialization.AutoTypeExecutionOptions).SingleOrDefault()
                ?? throw new VaultConflictException("La voce Auto-Type non esiste più.");
            entry.SourceDatabasePath = FilePath;
            bool ownershipTransferred = false;
            try
            {
                if (entry.Revision != expectedRevision || !entry.AutoTypeEnabled || groupsById.GetValueOrDefault(entry.GroupId)?.IsRecycleBin == true ||
                    !enabledByGroup.GetValueOrDefault(entry.GroupId) || !groupsById.ContainsKey(entry.GroupId))
                    throw new VaultConflictException("La voce Auto-Type confermata è cambiata o non è disponibile.");

                var groupContext = GetAutoTypeGroupContext(entry.GroupId, groupsById, metadata.RootGroupId ?? Guid.Empty);
                string? inheritedSequence = GetInheritedAutoTypeSequence(entry.GroupId, groupsById);
                using var referenceLookup = new AutoTypeReferenceLookup(connection, transaction, key, metadata,
                    groupsById, cancellationToken);
                AutoTypeExecutionPlan plan = AutoTypeService.CreateExecutionPlan(entry, windowTitle, inheritedSequence,
                    groupContext.Notes, groupContext.Name, groupContext.Path, referenceLookup.Resolve,
                    passwordProfiles);
                ownershipTransferred = true;
                return plan;
            }
            finally
            {
                if (!ownershipTransferred) entry.ClearSecrets();
            }
        }, cancellationToken);
    }

    public Task<EntryUrlResolution> ResolveEntryUrlAsync(Guid entryId, long expectedRevision, CryptoEngine crypto,
        CancellationToken cancellationToken = default, string? schemeOverrides = null)
    {
        CheckCrypto(crypto);
        var rules = UrlSchemeOverrides.Parse(schemeOverrides);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var groups = ReadGroups(connection, transaction, key, metadata);
            ValidateTree(groups, []); ValidateSystemGroups(groups, metadata);
            var groupsById = groups.ToDictionary(group => group.Id);
            PwEntry? entry = null;
            try
            {
                PwEntry ReadUrlEntry(System.Text.Json.JsonSerializerOptions projection) =>
                    ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                        cancellationToken: cancellationToken, projection: projection).SingleOrDefault()
                    ?? throw new VaultConflictException("The URL entry no longer exists.");

                entry = ReadUrlEntry(EntrySerialization.UrlOptions);
                if (entry.Revision != expectedRevision || !groupsById.ContainsKey(entry.GroupId))
                    throw new VaultConflictException("The URL entry changed or is unavailable.");
                Guid? groupId = entry.GroupId;
                while (groupId.HasValue)
                {
                    var group = groupsById[groupId.Value];
                    if (group.IsRecycleBin || group.Id == metadata.RecycleBinGroupId)
                        throw new VaultConflictException("The URL entry is in the recycle bin.");
                    groupId = group.ParentId;
                }

                string? schemeTemplate = string.IsNullOrWhiteSpace(entry.OverrideUrl) ? UrlSchemeOverrides.Match(entry.Url, rules) : null;
                string? template = string.IsNullOrWhiteSpace(entry.OverrideUrl) ? schemeTemplate : entry.OverrideUrl;
                if (template != null && EntryUrlService.RequiresSensitiveFields(template))
                {
                    entry.ClearSecrets();
                    entry = ReadUrlEntry(EntrySerialization.UrlSensitiveOptions);
                }
                var context = GetAutoTypeGroupContext(entry.GroupId, groupsById, metadata.RootGroupId ?? Guid.Empty);
                using var lookup = new AutoTypeReferenceLookup(connection, transaction, key, metadata, groupsById, cancellationToken);
                bool referenceReadFailed = false;
                AutoTypeReferenceTarget? ResolveReference(char field, string text)
                {
                    try { return lookup.Resolve(field, text); }
                    catch { referenceReadFailed = true; throw; }
                }
                try
                {
                    return new EntryUrlResolution(EntryUrlService.Resolve(entry, context.Name, context.Path, context.Notes,
                        ResolveReference, schemeTemplate), template != null);
                }
                catch (Exception error) when (!referenceReadFailed && (error is InvalidDataException or FormatException))
                {
                    // Invalid templates are input errors and must never mark the vault read-only.
                    throw new ArgumentException("The URL override could not be expanded.", error);
                }
            }
            finally
            {
                entry?.ClearSecrets();
                foreach (var group in groups) group.ClearNotes();
            }
        }, cancellationToken);
    }

    public Task<PwEntry> LoadTimeOtpEntryAsync(Guid entryId, long expectedRevision, CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var entry = ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                cancellationToken: cancellationToken, projection: EntrySerialization.TimeOtpOptions).SingleOrDefault()
                ?? throw new VaultConflictException("The TOTP entry no longer exists.");
            if (entry.Revision != expectedRevision || IsRecycleBinGroup(ReadGroups(connection, transaction, key, metadata), entry.GroupId))
            {
                entry.ClearSecrets();
                throw new VaultConflictException("The TOTP entry changed or is unavailable.");
            }
            return entry;
        }, cancellationToken);
    }

    public Task<PwEntry> LoadHmacOtpEntryAsync(Guid entryId, long expectedRevision, CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        return ReadAsync((connection, transaction, key, metadata) =>
        {
            var entry = ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                cancellationToken: cancellationToken, projection: EntrySerialization.HmacOtpOptions).SingleOrDefault()
                ?? throw new VaultConflictException("The HOTP entry no longer exists.");
            if (entry.Revision != expectedRevision || IsRecycleBinGroup(ReadGroups(connection, transaction, key, metadata), entry.GroupId))
            {
                entry.ClearSecrets();
                throw new VaultConflictException("The HOTP entry changed or is unavailable.");
            }
            return entry;
        }, cancellationToken);
    }

    public async Task<HmacOtpStoredCode> GenerateHmacOtpAsync(Guid entryId, long expectedRevision, CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        HmacOtpStoredCode stored = default;
        await WriteAsync((connection, transaction, key, metadata) =>
        {
            var entry = ReadEntries(connection, transaction, key, metadata, entryId: entryId,
                cancellationToken: cancellationToken).SingleOrDefault()
                ?? throw new VaultConflictException("The HOTP entry no longer exists.");
            if (entry.Revision != expectedRevision || IsRecycleBinGroup(ReadGroups(connection, transaction, key, metadata), entry.GroupId))
            {
                entry.ClearSecrets();
                throw new VaultConflictException("The HOTP entry changed or is unavailable.");
            }

            try
            {
                HmacOtpGeneration generated = HmacOtpService.GenerateNext(entry);
                var counter = entry.CustomFields.FirstOrDefault(field =>
                    field.Key.Equals("HmacOtp-Counter", StringComparison.OrdinalIgnoreCase));
                if (counter == null)
                {
                    counter = new PwCustomField
                    {
                        EntryId = entry.Id,
                        Key = "HmacOtp-Counter",
                        IsProtected = false
                    };
                    entry.CustomFields.Add(counter);
                }
                counter.Value = generated.NextCounter.ToString(CultureInfo.InvariantCulture);
                entry.UpdatedAt = DateTime.UtcNow;
                WriteEntry(connection, transaction, entry, key, metadata);
                stored = new HmacOtpStoredCode(generated.Value, generated.UsedCounter, entry.Revision + 1);
            }
            finally { entry.ClearSecrets(); }
        }, cancellationToken).ConfigureAwait(false);
        return stored;
    }

    public Task<IReadOnlyDictionary<Guid, long>> LoadEntryRevisionsAsync(Guid groupId, CryptoEngine crypto,
        CancellationToken cancellationToken = default)
    {
        CheckCrypto(crypto);
        return ReadAsync<IReadOnlyDictionary<Guid, long>>((connection, transaction, key, metadata) =>
        {
            using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "SELECT id,revision FROM sp_entries WHERE group_id=$group";
            command.Parameters.AddWithValue("$group", groupId.ToString());
            using var reader = command.ExecuteReader(); var result = new Dictionary<Guid, long>();
            while (reader.Read()) { cancellationToken.ThrowIfCancellationRequested(); result.Add(Guid.Parse(reader.GetString(0)), reader.GetInt64(1)); }
            return result;
        }, cancellationToken);
    }
}
