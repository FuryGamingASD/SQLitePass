using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>Bounded global metadata read from a KeePass XML import.</summary>
public sealed class KeePassXmlImportMetadata : IDisposable
{
    internal KeePassXmlImportMetadata(string generator, string databaseName, string databaseDescription,
        string defaultUserName, int maintenanceHistoryDays, string databaseColor,
        PwStandardFieldProtection? memoryProtection, int historyMaxItems, long historyMaxSize,
        bool recycleBinEnabled, Guid? recycleBinUuid, Guid? entryTemplatesGroupUuid,
        DateTime? settingsChanged, DateTime? databaseNameChanged, DateTime? databaseDescriptionChanged,
        DateTime? defaultUserNameChanged, DateTime? masterKeyChanged, int masterKeyChangeRec,
        int masterKeyChangeForce, DateTime? recycleBinChanged, DateTime? entryTemplatesGroupChanged,
        Guid? lastSelectedGroupUuid, Guid? lastTopVisibleGroupUuid, Guid? lastSelectedEntryUuid,
        Guid? lastTopVisibleEntryUuid, IReadOnlyDictionary<string, string>? customData = null,
        IReadOnlyList<KeePassDeletedObject>? deletedObjects = null, bool masterKeyChangeForceOnce = false)
    {
        Generator = generator;
        DatabaseName = databaseName;
        DatabaseDescription = databaseDescription;
        DefaultUserName = defaultUserName;
        MaintenanceHistoryDays = maintenanceHistoryDays;
        DatabaseColor = databaseColor;
        MemoryProtection = memoryProtection;
        HistoryMaxItems = historyMaxItems;
        HistoryMaxSize = historyMaxSize;
        RecycleBinEnabled = recycleBinEnabled;
        RecycleBinUuid = recycleBinUuid;
        EntryTemplatesGroupUuid = entryTemplatesGroupUuid;
        SettingsChanged = settingsChanged;
        DatabaseNameChanged = databaseNameChanged;
        DatabaseDescriptionChanged = databaseDescriptionChanged;
        DefaultUserNameChanged = defaultUserNameChanged;
        MasterKeyChanged = masterKeyChanged;
        MasterKeyChangeRec = masterKeyChangeRec;
        MasterKeyChangeForce = masterKeyChangeForce;
        MasterKeyChangeForceOnce = masterKeyChangeForceOnce;
        RecycleBinChanged = recycleBinChanged;
        EntryTemplatesGroupChanged = entryTemplatesGroupChanged;
        LastSelectedGroupUuid = lastSelectedGroupUuid;
        LastTopVisibleGroupUuid = lastTopVisibleGroupUuid;
        LastSelectedEntryUuid = lastSelectedEntryUuid;
        LastTopVisibleEntryUuid = lastTopVisibleEntryUuid;
        CustomData = customData is null ? new(StringComparer.Ordinal) :
            new Dictionary<string, string>(customData, StringComparer.Ordinal);
        DeletedObjects = deletedObjects?.Select(item => new KeePassDeletedObject { Uuid = item.Uuid, DeletedAt = item.DeletedAt }).ToList() ?? [];
    }

    public string Generator { get; private set; }
    public string DatabaseName { get; private set; }
    public string DatabaseDescription { get; private set; }
    public string DefaultUserName { get; private set; }
    public int MaintenanceHistoryDays { get; }
    public string DatabaseColor { get; }
    public PwStandardFieldProtection? MemoryProtection { get; }
    public int HistoryMaxItems { get; }
    public long HistoryMaxSize { get; }
    public bool RecycleBinEnabled { get; }
    public Guid? RecycleBinUuid { get; }
    public Guid? EntryTemplatesGroupUuid { get; }
    public DateTime? SettingsChanged { get; }
    public DateTime? DatabaseNameChanged { get; }
    public DateTime? DatabaseDescriptionChanged { get; }
    public DateTime? DefaultUserNameChanged { get; }
    public DateTime? MasterKeyChanged { get; }
    public int MasterKeyChangeRec { get; }
    public int MasterKeyChangeForce { get; }
    public bool MasterKeyChangeForceOnce { get; }
    public DateTime? RecycleBinChanged { get; }
    public DateTime? EntryTemplatesGroupChanged { get; }
    public Guid? LastSelectedGroupUuid { get; }
    public Guid? LastTopVisibleGroupUuid { get; }
    public Guid? LastSelectedEntryUuid { get; }
    public Guid? LastTopVisibleEntryUuid { get; }
    public IReadOnlyDictionary<string, string> CustomData { get; }
    public IReadOnlyList<KeePassDeletedObject> DeletedObjects { get; }

    public void Dispose()
    {
        Generator = DatabaseName = DatabaseDescription = DefaultUserName = string.Empty;
        if (CustomData is Dictionary<string, string> customData) customData.Clear();
        if (DeletedObjects is List<KeePassDeletedObject> deletedObjects) deletedObjects.Clear();
        GC.SuppressFinalize(this);
    }
}
