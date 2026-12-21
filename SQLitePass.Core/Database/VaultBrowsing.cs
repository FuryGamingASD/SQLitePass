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
        IReadOnlyDictionary<Guid, bool>? searchingEnabledByGroup, string? groupNotes = null)
    {
        bool trash = entry.GroupId == metadata.RecycleBinGroupId;
        if (query.OnlyRecycleBin ? !trash : trash) return false;
        bool isSearch = matcher != null || query.SearchText.Trim().Length != 0 || query.Tag.Trim().Length != 0 ||
            query.Expiry != EntryExpiryFilter.All;
        if (isSearch && query.AdvancedSearch?.IgnoreGroupSearchSettings != true &&
            searchingEnabledByGroup?.GetValueOrDefault(entry.GroupId, false) != true) return false;
        if (query.Expiry != EntryExpiryFilter.All)
        {
            if (!entry.ExpiryDate.HasValue) return false;
            var date = DateOnly.FromDateTime(entry.ExpiryDate.Value);
            var reference = query.ExpiryReferenceDate!.Value;
            if (query.Expiry == EntryExpiryFilter.Expired ? date >= reference : date < reference || date > reference.AddDays(30)) return false;
        }
        if (query.Tag.Trim() is { Length: > 0 } tag &&
            !(entry.Tags ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Contains(tag, StringComparer.OrdinalIgnoreCase)) return false;
        if (matcher != null)
        {
            if (query.AdvancedSearch!.Scope == EntrySearchScope.CurrentGroup && entry.GroupId != query.GroupId) return false;
            return matcher.Matches(entry, groupNotes);
        }
        string search = query.SearchText.Trim();
        if (search.Length == 0) return !query.GroupId.HasValue || entry.GroupId == query.GroupId;
        // Searching from a normal folder remains a global search of active entries.
        return entry.Title?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.UserName?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.Url?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.Notes?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
            entry.Tags?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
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
        if (query.AdvancedSearch?.Scope == EntrySearchScope.CurrentGroup && !query.GroupId.HasValue)
            throw new ArgumentException("Current-group search requires a group identity.", nameof(query));
        var matcher = query.AdvancedSearch == null ? null : new EntrySearchMatcher(query.SearchText, query.AdvancedSearch);
        JsonSerializerOptions? projection = null;
        if (forGrid)
            projection = matcher?.NeedsCustomFields == true
                ? (query.SortBy == EntrySortField.Password || matcher.NeedsPassword ? EntrySerialization.SearchGridOptions : EntrySerialization.CustomSearchGridOptions)
                : query.SortBy == EntrySortField.Password || matcher?.NeedsPassword == true
                    ? EntrySerialization.PasswordSortedGridOptions : EntrySerialization.GridOptions;
        else if (matcher?.NeedsCustomFields == true) projection = EntrySerialization.SearchOverviewOptions;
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
                        groupsById.GetValueOrDefault(anchor.GroupId)?.Notes))
                    {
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
                            groupsById.GetValueOrDefault(entry.GroupId)?.Notes)) continue;
                        // Search-only fields never leave the scan. Preserve only the password needed for sorting.
                        foreach (var field in entry.CustomFields) field.Value = string.Empty;
                        entry.CustomFields.Clear();
                        if (forGrid && query.SortBy != EntrySortField.Password && matcher?.NeedsPassword == true)
                        {
                            entry.GridPasswordLength = entry.Password?.Length ?? 0;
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
                if (forGrid)
                {
                    foreach (var entry in selected)
                    {
                        entry.GridPasswordLength ??= entry.Password?.Length ?? 0;
                        entry.Password = entry.AutoTypeSequence = string.Empty;
                        entry.GridAutoTypeSequenceLength = null;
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

            foreach (var entry in EnumerateEntries(connection, transaction, key, metadata, cancellationToken: cancellationToken,
                projection: EntrySerialization.PasswordOptions, entryIds: ids))
            {
                try
                {
                    if (entry.Revision != revisions[entry.Id] || entry.GroupId == metadata.RecycleBinGroupId)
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
            DateTimeOffset localNow = DateTimeOffset.Now;
            DateTimeOffset utcNow = localNow.ToUniversalTime();
            foreach (var entry in EnumerateEntries(connection, transaction, key, metadata, entryId: selectedEntryId,
                cancellationToken: cancellationToken, projection: includeUserName ? EntrySerialization.AutoTypeChoiceOptions : EntrySerialization.AutoTypeMatchOptions))
            {
                try
                {
                    if (selectedEntryId.HasValue && expectedRevision.HasValue && entry.Revision != expectedRevision)
                        throw new VaultConflictException("Entry changed before Auto-Type.");
                    bool matches = false;
                    if (entry.AutoTypeEnabled && entry.GroupId != metadata.RecycleBinGroupId &&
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
                                    if (detailedEntry == null || detailedEntry.Revision != entry.Revision)
                                        throw new VaultConflictException("Entry changed while compiling Auto-Type window filters.");
                                }

                                PwEntry filterEntry = detailedEntry ?? entry;
                                string Expand(string value) => AutoTypeService.ExpandWindowPattern(value, filterEntry,
                                    groupContext.Notes, groupContext.Name, groupContext.Path, localNow, utcNow);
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
            if (entry.Revision != expectedRevision || !entry.AutoTypeEnabled || entry.GroupId == metadata.RecycleBinGroupId ||
                !enabledByGroup.GetValueOrDefault(entry.GroupId) || !groupsById.ContainsKey(entry.GroupId))
            { entry.ClearSecrets(); throw new VaultConflictException("The confirmed Auto-Type entry changed or is unavailable."); }
            var groupContext = GetAutoTypeGroupContext(entry.GroupId, groupsById, metadata.RootGroupId ?? Guid.Empty);
            return new AutoTypeEntryContext(entry, groupContext.Name, groupContext.Path, groupContext.Notes);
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
            if (entry.Revision != expectedRevision || entry.GroupId == metadata.RecycleBinGroupId)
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
            if (entry.Revision != expectedRevision || entry.GroupId == metadata.RecycleBinGroupId)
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
            if (entry.Revision != expectedRevision || entry.GroupId == metadata.RecycleBinGroupId)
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
