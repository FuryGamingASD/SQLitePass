namespace SQLitePass.Core.Models;

/// <summary>Authenticated, minimal snapshot used by the vault-defaults editor.</summary>
public sealed class VaultDefaultsSnapshot : IDisposable
{
    public VaultDefaultsSnapshot(string snapshotStamp, string defaultUserName, string description,
        string databaseName, int historyMaxItems, long historyMaxSize, bool useKeePassHistorySize,
        int masterKeyChangeRec, int masterKeyChangeForce, bool masterKeyChangeForceOnce,
        int maintenanceHistoryDays, string databaseColor, PwStandardFieldProtection memoryProtection,
        PwGroup rootGroup)
    {
        SnapshotStamp = snapshotStamp;
        DefaultUserName = defaultUserName;
        Description = description;
        DatabaseName = databaseName;
        HistoryMaxItems = historyMaxItems;
        HistoryMaxSize = historyMaxSize;
        UseKeePassHistorySize = useKeePassHistorySize;
        MasterKeyChangeRec = masterKeyChangeRec;
        MasterKeyChangeForce = masterKeyChangeForce;
        MasterKeyChangeForceOnce = masterKeyChangeForceOnce;
        MaintenanceHistoryDays = maintenanceHistoryDays;
        DatabaseColor = databaseColor;
        MemoryProtection = memoryProtection;
        RootGroup = rootGroup;
    }

    public string SnapshotStamp { get; }
    public string DefaultUserName { get; private set; }
    public string Description { get; private set; }
    public string DatabaseName { get; }
    public int HistoryMaxItems { get; }
    public long HistoryMaxSize { get; }
    public bool UseKeePassHistorySize { get; }
    public int MasterKeyChangeRec { get; }
    public int MasterKeyChangeForce { get; }
    public bool MasterKeyChangeForceOnce { get; }
    public int MaintenanceHistoryDays { get; }
    public string DatabaseColor { get; }
    public PwStandardFieldProtection MemoryProtection { get; }
    public PwGroup RootGroup { get; }

    public void Dispose()
    {
        DefaultUserName = string.Empty;
        Description = string.Empty;
        RootGroup.ClearNotes();
        RootGroup.Name = string.Empty;
        RootGroup.Tags = string.Empty;
        RootGroup.DefaultAutoTypeSequence = null;
        RootGroup.CustomData.Clear();
    }
}
