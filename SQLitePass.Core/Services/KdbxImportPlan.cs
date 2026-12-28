using System.Security.Cryptography;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class KdbxImportPlan : IDisposable
{
    private List<PwEntry>? _entries;
    private List<PwEntry>? _recycleBinEntries;
    private List<PwCustomIcon>? _customIcons;
    private Dictionary<string, string> _metadataCustomData;
    private Dictionary<string, DateTime> _metadataCustomDataModificationTimes;
    private List<KeePassDeletedObject> _deletedObjects;
    private byte[]? _publicCustomData;
    private string? _headerComment;

    internal KdbxImportPlan(List<PwEntry> entries, KdbxImportReport report,
        VaultImportGroup rootGroup, VaultImportGroup? recycleBinGroup,
        IReadOnlyList<string>? templatesPath = null, string defaultUserName = "", IReadOnlyList<VaultImportGroup>? groups = null,
        int historyMaxItems = VaultMetadata.DefaultHistoryMaxItems,
        long historyMaxSize = VaultMetadata.DefaultHistoryMaxSize,
        string description = "", string databaseName = "",
        IReadOnlyList<PwCustomIcon>? customIcons = null, PwStandardFieldProtection? memoryProtection = null,
        string? generator = null, DateTime? masterKeyChanged = null, int? masterKeyChangeRec = null,
        int? masterKeyChangeForce = null, DateTime? defaultUserNameChanged = null,
        DateTime? recycleBinChanged = null, DateTime? entryTemplatesGroupChanged = null,
        int? maintenanceHistoryDays = null, string? databaseColor = null,
        DateTime? databaseNameChanged = null, DateTime? databaseDescriptionChanged = null,
        DateTime? settingsChanged = null, Guid? lastSelectedEntryUuid = null,
        Guid? lastTopVisibleEntryUuid = null,
        bool? recycleBinEnabled = null, IReadOnlyList<PwEntry>? recycleBinEntries = null,
        IReadOnlyDictionary<string, string>? metadataCustomData = null,
        IReadOnlyList<KeePassDeletedObject>? deletedObjects = null,
        Guid? recycleBinKeePassUuid = null, byte[]? publicCustomData = null, string? headerComment = null,
        bool masterKeyChangeForceOnce = false,
        IReadOnlyDictionary<string, DateTime>? metadataCustomDataModificationTimes = null)
    {
        _entries = entries;
        _recycleBinEntries = recycleBinEntries?.ToList() ?? [];
        _customIcons = customIcons?.ToList() ?? [];
        Report = report;
        TemplatesPath = templatesPath;
        DefaultUserName = defaultUserName;
        RootGroup = rootGroup;
        RecycleBinGroup = recycleBinGroup;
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
        LastSelectedEntryUuid = lastSelectedEntryUuid;
        LastTopVisibleEntryUuid = lastTopVisibleEntryUuid;
        MasterKeyChangeRec = masterKeyChangeRec;
        MasterKeyChangeForce = masterKeyChangeForce;
        DefaultUserNameChanged = defaultUserNameChanged;
        RecycleBinChanged = recycleBinChanged;
        EntryTemplatesGroupChanged = entryTemplatesGroupChanged;
        RecycleBinEnabled = recycleBinEnabled;
        MasterKeyChangeForceOnce = masterKeyChangeForceOnce;
        _metadataCustomData = metadataCustomData is null ? new(StringComparer.Ordinal) :
            new Dictionary<string, string>(metadataCustomData, StringComparer.Ordinal);
        _metadataCustomDataModificationTimes = metadataCustomDataModificationTimes is null ? new(StringComparer.Ordinal) :
            new Dictionary<string, DateTime>(metadataCustomDataModificationTimes, StringComparer.Ordinal);
        _deletedObjects = deletedObjects?.Select(item => new KeePassDeletedObject { Uuid = item.Uuid, DeletedAt = item.DeletedAt }).ToList() ?? [];
        RecycleBinKeePassUuid = recycleBinKeePassUuid;
        _publicCustomData = publicCustomData?.ToArray();
        _headerComment = headerComment;
    }

    public KdbxImportReport Report { get; }
    internal IReadOnlyList<string>? TemplatesPath { get; }
    internal string DefaultUserName { get; }
    internal VaultImportGroup RootGroup { get; }
    internal VaultImportGroup? RecycleBinGroup { get; }
    internal IReadOnlyList<VaultImportGroup> Groups { get; }
    internal IReadOnlyList<VaultImportGroup> RecycleBinGroups { get; init; } = [];
    internal Guid? LastSelectedGroupUuid { get; init; }
    internal Guid? LastTopVisibleGroupUuid { get; init; }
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
    internal Guid? LastSelectedEntryUuid { get; }
    internal Guid? LastTopVisibleEntryUuid { get; }
    internal int? MasterKeyChangeRec { get; }
    internal int? MasterKeyChangeForce { get; }
    internal DateTime? DefaultUserNameChanged { get; }
    internal DateTime? RecycleBinChanged { get; }
    internal DateTime? EntryTemplatesGroupChanged { get; }
    internal bool? RecycleBinEnabled { get; }
    internal bool MasterKeyChangeForceOnce { get; }
    internal IReadOnlyDictionary<string, string> MetadataCustomData => _metadataCustomData;
    internal IReadOnlyDictionary<string, DateTime> MetadataCustomDataModificationTimes => _metadataCustomDataModificationTimes;
    internal IReadOnlyList<KeePassDeletedObject> DeletedObjects => _deletedObjects;
    internal Guid? RecycleBinKeePassUuid { get; }
    internal byte[]? PublicCustomData => _publicCustomData;
    internal string? HeaderComment => _headerComment;

    internal IReadOnlyList<PwEntry> Entries => _entries ?? throw new ObjectDisposedException(nameof(KdbxImportPlan));
    internal IReadOnlyList<PwEntry> RecycleBinEntries => _recycleBinEntries ?? throw new ObjectDisposedException(nameof(KdbxImportPlan));
    internal IReadOnlyList<PwCustomIcon> CustomIcons => _customIcons ?? throw new ObjectDisposedException(nameof(KdbxImportPlan));

    internal static void ClearGroup(VaultImportGroup group)
    {
        group.ClearNotes();
        group.ClearTags();
        group.ClearCustomData();
        group.ClearAutoTypeSequence();
    }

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
        foreach (VaultImportGroup group in Groups) ClearGroup(group);
        foreach (VaultImportGroup group in RecycleBinGroups) ClearGroup(group);
        ClearGroup(RootGroup);
        if (RecycleBinGroup != null) ClearGroup(RecycleBinGroup);
        _metadataCustomData.Clear();
        _metadataCustomDataModificationTimes.Clear();
        _deletedObjects.Clear();
        if (_publicCustomData != null) CryptographicOperations.ZeroMemory(_publicCustomData);
        _publicCustomData = null;
        _headerComment = null;
    }
}
