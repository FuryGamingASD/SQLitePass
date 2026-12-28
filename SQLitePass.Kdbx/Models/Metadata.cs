using System;
using System.Collections.Generic;

namespace DgNet.Keepass;

public class Metadata {
	/// <summary>Count of unrepresented XML properties. Contains no names or values.</summary>
	public int UnrepresentedPropertyCount { get; internal set; }
	public string             Name              { get; set; } = "";
	public string             Description       { get; set; } = "";
	public string             DefaultUserName   { get; set; } = "";
	public int                MaintenanceHistoryDays { get; set; } = 365;
	public string             Color             { get; set; } = "";
	public string             Generator         { get; set; } = "";
	public DateTime?          MasterKeyChanged  { get; set; }
	public int                MasterKeyChangeRec { get; set; } = -1;
	public int                MasterKeyChangeForce { get; set; } = -1;
	public bool               MasterKeyChangeForceOnce { get; set; }
	public DateTime?          DefaultUserNameChanged { get; set; }
	public DateTime?          DatabaseNameChanged { get; set; }
	public DateTime?          DatabaseDescriptionChanged { get; set; }
	public DateTime?          SettingsChanged { get; set; }
	public bool               RecycleBinEnabled { get; set; } = true;
	public Guid               RecycleBinUuid    { get; set; }
	public DateTime?          RecycleBinChanged { get; set; }
	public Guid               EntryTemplatesGroupUuid { get; set; }
	public DateTime?          EntryTemplatesGroupChanged { get; set; }
	public Guid               LastSelectedGroupUuid { get; set; }
	public Guid               LastTopVisibleGroupUuid { get; set; }
	public Guid               LastSelectedEntryUuid { get; set; }
	public Guid               LastTopVisibleEntryUuid { get; set; }
	public int                HistoryMaxItems   { get; set; } = 10;
	public long               HistoryMaxSize    { get; set; } = 6_291_456; // 6 MiB
	public bool               ProtectPassword   { get; set; } = true;
	public bool               ProtectTitle      { get; set; }
	public bool               ProtectUserName   { get; set; }
	public bool               ProtectUrl        { get; set; }
	public bool               ProtectNotes      { get; set; }
	public List<CustomIcon>   CustomIcons       { get; set; } = [];
	public Dictionary<string, string> CustomData { get; set; } = new(StringComparer.Ordinal);
	public Dictionary<string, DateTime> CustomDataModificationTimes { get; set; } = new(StringComparer.Ordinal);
	public List<DeletedObject> DeletedObjects { get; set; } = [];
}
