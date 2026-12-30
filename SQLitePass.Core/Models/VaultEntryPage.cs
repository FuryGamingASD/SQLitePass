namespace SQLitePass.Core.Models;

public enum EntrySortField { Title, UserName, Password, Url, Notes, UpdatedAt }
public enum EntryExpiryFilter { All, Expired, NextThirtyDays }

[Flags]
public enum EntrySearchFields
{
    None = 0, Title = 1, UserName = 2, Url = 4, Notes = 8, Tags = 16,
    Password = 32, CustomNames = 64, CustomValues = 128, ProtectedCustomValues = 256,
    GroupNotes = 512, AttachmentNames = 1024, AttachmentContents = 2048, History = 4096,
    GroupNames = 8192, GroupPaths = 16384, Uuids = 32768, Icons = 65536, Colors = 131072,
    Dates = 262144, OverrideUrl = 524288, EntryCustomData = 1048576, GroupCustomData = 2097152,
    GroupSettings = 4194304,
    Default = Title | UserName | Url | Notes | Tags
}
public enum EntrySearchMode { Simple, RegularExpression, XPath }
public enum EntrySearchScope { AllActive, CurrentGroup }
public sealed record EntrySearchOptions(EntrySearchFields Fields = EntrySearchFields.Default,
    EntrySearchMode Mode = EntrySearchMode.Simple, EntrySearchScope Scope = EntrySearchScope.AllActive,
    bool MatchCase = false, bool IgnoreGroupSearchSettings = false);

public sealed record EntryPageQuery(
    Guid? GroupId = null,
    string SearchText = "",
    bool OnlyRecycleBin = false,
    EntrySortField SortBy = EntrySortField.Title,
    bool Descending = false,
    int PageSize = 200,
    long MaximumPageBytes = 8L * 1024 * 1024,
    EntryExpiryFilter Expiry = EntryExpiryFilter.All,
    string Tag = "",
    DateOnly? ExpiryReferenceDate = null,
    EntrySearchOptions? AdvancedSearch = null);

// Cursors identify a boundary in one authenticated snapshot and query without retaining its sort value.
public sealed record EntryPageCursor(Guid EntryId, string SnapshotStamp,
    string QueryStamp, bool IncludeBoundary = false, bool Backward = false);

public sealed record VaultEntryPage(VaultMetadata Metadata, List<PwGroup> Groups, List<PwEntry> Entries,
    int MatchedCount, int TotalCount, int FirstIndex, EntryPageCursor? CurrentCursor, EntryPageCursor? NextCursor,
    EntryPageCursor? PreviousCursor = null)
{
    public string SnapshotStamp { get; init; } = string.Empty;
}

public class VaultConflictException(string message) : InvalidOperationException(message);

public sealed class VaultPageChangedException() : VaultConflictException(
    "The vault changed between pages. Restart the query from the first page.");
