using System.Security.Cryptography;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class KdbxImportPlan : IDisposable
{
    private List<PwEntry>? _entries;
    private List<PwEntry>? _recycleBinEntries;
    private List<PwCustomIcon>? _customIcons;
    private string _rootGroupNotes;
    private string _rootGroupTags;
    private string _recycleBinNotes;
    private Dictionary<string, string> _rootGroupCustomData;
    private Dictionary<string, string> _metadataCustomData;
    private List<KeePassDeletedObject> _deletedObjects;
    private byte[]? _publicCustomData;
    private string? _headerComment;

    internal KdbxImportPlan(List<PwEntry> entries, KdbxImportReport report, IReadOnlyList<string>? templatesPath = null,
        string defaultUserName = "", string rootDefaultAutoTypeSequence = "", bool? rootEnableAutoType = null,
        bool? rootEnableSearching = null, IReadOnlyList<VaultImportGroup>? groups = null,
        int historyMaxItems = VaultMetadata.DefaultHistoryMaxItems,
        long historyMaxSize = VaultMetadata.DefaultHistoryMaxSize,
        string description = "", string databaseName = "", string rootGroupNotes = "", string recycleBinNotes = "",
        IReadOnlyList<PwCustomIcon>? customIcons = null, PwStandardFieldProtection? memoryProtection = null,
        string? generator = null, DateTime? masterKeyChanged = null, int? masterKeyChangeRec = null,
        int? masterKeyChangeForce = null, DateTime? defaultUserNameChanged = null,
        DateTime? recycleBinChanged = null, DateTime? entryTemplatesGroupChanged = null,
        int? maintenanceHistoryDays = null, string? databaseColor = null,
        DateTime? databaseNameChanged = null, DateTime? databaseDescriptionChanged = null,
        DateTime? settingsChanged = null, IReadOnlyList<string>? lastSelectedGroupPath = null,
        IReadOnlyList<string>? lastTopVisibleGroupPath = null, Guid? lastSelectedEntryUuid = null,
        Guid? lastTopVisibleEntryUuid = null, string rootGroupTags = "",
        DateTime? rootGroupCreatedAt = null, DateTime? rootGroupUpdatedAt = null,
        DateTime? rootGroupLastAccessAt = null, DateTime? rootGroupExpiryDate = null,
        int? rootGroupUsageCount = null, DateTime? rootGroupLocationChangedAt = null,
        bool? recycleBinEnabled = null, IReadOnlyList<PwEntry>? recycleBinEntries = null,
        IReadOnlyDictionary<string, string>? rootGroupCustomData = null,
        IReadOnlyDictionary<string, string>? metadataCustomData = null,
        IReadOnlyList<KeePassDeletedObject>? deletedObjects = null,
        Guid? rootGroupKeePassUuid = null, Guid? recycleBinKeePassUuid = null, byte[]? publicCustomData = null, string? headerComment = null)
    {
        _entries = entries;
        _recycleBinEntries = recycleBinEntries?.ToList() ?? [];
        _customIcons = customIcons?.ToList() ?? [];
        Report = report;
        TemplatesPath = templatesPath;
        DefaultUserName = defaultUserName;
        RootDefaultAutoTypeSequence = rootDefaultAutoTypeSequence;
        RootEnableAutoType = rootEnableAutoType;
        RootEnableSearching = rootEnableSearching;
        Groups = groups ?? [];
        HistoryMaxItems = historyMaxItems;
        HistoryMaxSize = historyMaxSize;
        Description = description;
        DatabaseName = databaseName;
        MemoryProtection = memoryProtection;
        Generator = generator;
        MasterKeyChanged = masterKeyChanged;
        MaintenanceHistoryDays = maintenanceHistoryDays;
        DatabaseColor = databaseColor;
        DatabaseNameChanged = databaseNameChanged;
        DatabaseDescriptionChanged = databaseDescriptionChanged;
        SettingsChanged = settingsChanged;
        LastSelectedGroupPath = lastSelectedGroupPath;
        LastTopVisibleGroupPath = lastTopVisibleGroupPath;
        LastSelectedEntryUuid = lastSelectedEntryUuid;
        LastTopVisibleEntryUuid = lastTopVisibleEntryUuid;
        RootGroupCreatedAt = rootGroupCreatedAt;
        RootGroupUpdatedAt = rootGroupUpdatedAt;
        RootGroupLastAccessAt = rootGroupLastAccessAt;
        RootGroupExpiryDate = rootGroupExpiryDate;
        RootGroupUsageCount = rootGroupUsageCount;
        RootGroupLocationChangedAt = rootGroupLocationChangedAt;
        MasterKeyChangeRec = masterKeyChangeRec;
        MasterKeyChangeForce = masterKeyChangeForce;
        DefaultUserNameChanged = defaultUserNameChanged;
        RecycleBinChanged = recycleBinChanged;
        EntryTemplatesGroupChanged = entryTemplatesGroupChanged;
        RecycleBinEnabled = recycleBinEnabled;
        _rootGroupNotes = rootGroupNotes;
        _rootGroupTags = rootGroupTags ?? string.Empty;
        _recycleBinNotes = recycleBinNotes;
        _rootGroupCustomData = rootGroupCustomData is null ? new(StringComparer.Ordinal) :
            new Dictionary<string, string>(rootGroupCustomData, StringComparer.Ordinal);
        _metadataCustomData = metadataCustomData is null ? new(StringComparer.Ordinal) :
            new Dictionary<string, string>(metadataCustomData, StringComparer.Ordinal);
        _deletedObjects = deletedObjects?.Select(item => new KeePassDeletedObject { Uuid = item.Uuid, DeletedAt = item.DeletedAt }).ToList() ?? [];
        RootGroupKeePassUuid = rootGroupKeePassUuid;
        RecycleBinKeePassUuid = recycleBinKeePassUuid;
        _publicCustomData = publicCustomData?.ToArray();
        _headerComment = headerComment;
    }

    public KdbxImportReport Report { get; }
    internal IReadOnlyList<string>? TemplatesPath { get; }
    internal string DefaultUserName { get; }
    internal string RootDefaultAutoTypeSequence { get; }
    internal bool? RootEnableAutoType { get; }
    internal bool? RootEnableSearching { get; }
    internal IReadOnlyList<VaultImportGroup> Groups { get; }
    internal int HistoryMaxItems { get; }
    internal long HistoryMaxSize { get; }
    internal string Description { get; }
    internal string DatabaseName { get; }
    internal PwStandardFieldProtection? MemoryProtection { get; }
    internal string? Generator { get; }
    internal DateTime? MasterKeyChanged { get; }
    internal int? MaintenanceHistoryDays { get; }
    internal string? DatabaseColor { get; }
    internal DateTime? DatabaseNameChanged { get; }
    internal DateTime? DatabaseDescriptionChanged { get; }
    internal DateTime? SettingsChanged { get; }
    internal IReadOnlyList<string>? LastSelectedGroupPath { get; }
    internal IReadOnlyList<string>? LastTopVisibleGroupPath { get; }
    internal Guid? LastSelectedEntryUuid { get; }
    internal Guid? LastTopVisibleEntryUuid { get; }
    internal DateTime? RootGroupCreatedAt { get; }
    internal DateTime? RootGroupUpdatedAt { get; }
    internal DateTime? RootGroupLastAccessAt { get; }
    internal DateTime? RootGroupExpiryDate { get; }
    internal int? RootGroupUsageCount { get; }
    internal DateTime? RootGroupLocationChangedAt { get; }
    internal int? MasterKeyChangeRec { get; }
    internal int? MasterKeyChangeForce { get; }
    internal DateTime? DefaultUserNameChanged { get; }
    internal DateTime? RecycleBinChanged { get; }
    internal DateTime? EntryTemplatesGroupChanged { get; }
    internal bool? RecycleBinEnabled { get; }
    internal string RootGroupNotes => _rootGroupNotes;
    internal string RootGroupTags => _rootGroupTags;
    internal string RecycleBinNotes => _recycleBinNotes;
    internal IReadOnlyDictionary<string, string> RootGroupCustomData => _rootGroupCustomData;
    internal IReadOnlyDictionary<string, string> MetadataCustomData => _metadataCustomData;
    internal IReadOnlyList<KeePassDeletedObject> DeletedObjects => _deletedObjects;
    internal Guid? RootGroupKeePassUuid { get; }
    internal Guid? RecycleBinKeePassUuid { get; }
    internal byte[]? PublicCustomData => _publicCustomData;
    internal string? HeaderComment => _headerComment;

    internal IReadOnlyList<PwEntry> Entries => _entries ?? throw new ObjectDisposedException(nameof(KdbxImportPlan));
    internal IReadOnlyList<PwEntry> RecycleBinEntries => _recycleBinEntries ?? throw new ObjectDisposedException(nameof(KdbxImportPlan));
    internal IReadOnlyList<PwCustomIcon> CustomIcons => _customIcons ?? throw new ObjectDisposedException(nameof(KdbxImportPlan));

    public void Dispose()
    {
        var entries = Interlocked.Exchange(ref _entries, null);
        if (entries != null)
        {
            foreach (var entry in entries) entry.ClearSecrets();
            entries.Clear();
        }
        var recycleBinEntries = Interlocked.Exchange(ref _recycleBinEntries, null);
        if (recycleBinEntries != null)
        {
            foreach (var entry in recycleBinEntries) entry.ClearSecrets();
            recycleBinEntries.Clear();
        }
        var icons = Interlocked.Exchange(ref _customIcons, null);
        if (icons != null)
        {
            foreach (var icon in icons) icon.Clear();
            icons.Clear();
        }
        foreach (VaultImportGroup group in Groups) { group.ClearNotes(); group.ClearTags(); }
        _rootGroupNotes = string.Empty;
        _rootGroupTags = string.Empty;
        _recycleBinNotes = string.Empty;
        _rootGroupCustomData.Clear();
        _metadataCustomData.Clear();
        _deletedObjects.Clear();
        if (_publicCustomData != null) CryptographicOperations.ZeroMemory(_publicCustomData);
        _publicCustomData = null;
        _headerComment = null;
    }
}
