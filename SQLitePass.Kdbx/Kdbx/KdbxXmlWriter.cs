using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace DgNet.Keepass;

public class KdbxXmlWriter {

	private readonly Database        _db;
	private readonly ProtectedStream _ps;
	private readonly bool            _isV4;
	private readonly List<(bool IsProtected, byte[] Data)> _binaryPool;
	public byte[]? HeaderHash { get; set; }

	// Exposed for KdbxWriter.WriteV4 so it can write binaries to the inner header
	// before calling WriteTo(). Pool is built eagerly in the constructor.
	public IReadOnlyList<(bool IsProtected, byte[] Data)> BinaryPool => _binaryPool;

	public KdbxXmlWriter(Database db, ProtectedStream ps, bool isV4) {
		_db         = db;
		_ps         = ps;
		_isV4       = isV4;
		_binaryPool = BuildBinaryPool();
	}

	public void WriteTo(Stream stream) {
		var xml = new XDocument(
			new XElement("KeePassFile",
				WriteMeta(_db.Metadata!),
				new XElement("Root", WriteGroup(_db.RootGroup!), WriteDeletedObjects(_db.Metadata.DeletedObjects))
			)
		);
		xml.Save(stream);
	}

	private XElement? WriteDeletedObjects(List<DeletedObject> objects) {
		if (objects.Count == 0) return null;
		var result = new XElement("DeletedObjects");
		foreach (var deleted in objects)
			result.Add(new XElement("DeletedObject", new XElement("UUID", GuidToBase64(deleted.Uuid)),
				new XElement("DeletionTime", FormatDate(deleted.DeletionTime))));
		return result;
	}

	// ── Meta ──────────────────────────────────────────────────────────────────

	private XElement WriteMeta(Metadata meta) {
		var el = new XElement("Meta",
			new XElement("DatabaseName",        meta.Name),
			new XElement("DatabaseDescription", meta.Description),
			new XElement("DefaultUserName",     meta.DefaultUserName),
			new XElement("MaintenanceHistoryDays", meta.MaintenanceHistoryDays),
			new XElement("Color",               meta.Color),
			new XElement("RecycleBinEnabled",   meta.RecycleBinEnabled ? "True" : "False"),
			new XElement("RecycleBinUUID",      GuidToBase64(meta.RecycleBinUuid)),
			new XElement("EntryTemplatesGroup", GuidToBase64(meta.EntryTemplatesGroupUuid)),
			new XElement("HistoryMaxItems",     meta.HistoryMaxItems),
			new XElement("HistoryMaxSize",      meta.HistoryMaxSize),
			new XElement("MemoryProtection",
				new XElement("ProtectTitle",      meta.ProtectTitle ? "True" : "False"),
				new XElement("ProtectUserName",   meta.ProtectUserName ? "True" : "False"),
				new XElement("ProtectPassword",   meta.ProtectPassword ? "True" : "False"),
				new XElement("ProtectURL",        meta.ProtectUrl ? "True" : "False"),
				new XElement("ProtectNotes",      meta.ProtectNotes ? "True" : "False")
			)
		);
		if (!_isV4 && HeaderHash != null)
			el.Add(new XElement("HeaderHash", Convert.ToBase64String(HeaderHash)));
		if (meta.DefaultUserNameChanged.HasValue)
			el.Add(new XElement("DefaultUserNameChanged", FormatDate(meta.DefaultUserNameChanged.Value)));
		if (meta.DatabaseNameChanged.HasValue)
			el.Add(new XElement("DatabaseNameChanged", FormatDate(meta.DatabaseNameChanged.Value)));
		if (meta.DatabaseDescriptionChanged.HasValue)
			el.Add(new XElement("DatabaseDescriptionChanged", FormatDate(meta.DatabaseDescriptionChanged.Value)));
		if (meta.SettingsChanged.HasValue && _isV4)
			el.Add(new XElement("SettingsChanged", FormatDate(meta.SettingsChanged.Value)));
		if (meta.RecycleBinChanged.HasValue)
			el.Add(new XElement("RecycleBinChanged", FormatDate(meta.RecycleBinChanged.Value)));
		if (meta.EntryTemplatesGroupChanged.HasValue)
			el.Add(new XElement("EntryTemplatesGroupChanged", FormatDate(meta.EntryTemplatesGroupChanged.Value)));
		if (meta.LastSelectedGroupUuid != Guid.Empty)
			el.Add(new XElement("LastSelectedGroup", GuidToBase64(meta.LastSelectedGroupUuid)));
		if (meta.LastTopVisibleGroupUuid != Guid.Empty)
			el.Add(new XElement("LastTopVisibleGroup", GuidToBase64(meta.LastTopVisibleGroupUuid)));
		if (meta.LastSelectedEntryUuid != Guid.Empty)
			el.Add(new XElement("LastSelectedEntry", GuidToBase64(meta.LastSelectedEntryUuid)));
		if (meta.LastTopVisibleEntryUuid != Guid.Empty)
			el.Add(new XElement("LastTopVisibleEntry", GuidToBase64(meta.LastTopVisibleEntryUuid)));

		if (meta.CustomIcons.Count > 0) {
			var iconsEl = new XElement("CustomIcons");
			foreach (var icon in meta.CustomIcons) {
				var iconEl = new XElement("Icon",
					new XElement("UUID", GuidToBase64(icon.Uuid)),
					new XElement("Data", Convert.ToBase64String(icon.Data))
				);
				if (!string.IsNullOrEmpty(icon.Name))
					iconEl.Add(new XElement("Name", icon.Name));
				if (icon.LastModificationTime.HasValue)
					iconEl.Add(new XElement("LastModificationTime",
						FormatDate(icon.LastModificationTime.Value)));
				iconsEl.Add(iconEl);
			}
			el.Add(iconsEl);
		}
		AddCustomData(el, meta.CustomData, meta.CustomDataModificationTimes);
		if (!string.IsNullOrEmpty(meta.Generator))
			el.Add(new XElement("Generator", meta.Generator));
		if (meta.MasterKeyChanged.HasValue)
			el.Add(new XElement("MasterKeyChanged", FormatDate(meta.MasterKeyChanged.Value)));
		if (meta.MasterKeyChangeRec != -1)
			el.Add(new XElement("MasterKeyChangeRec", meta.MasterKeyChangeRec));
		if (meta.MasterKeyChangeForce != -1)
			el.Add(new XElement("MasterKeyChangeForce", meta.MasterKeyChangeForce));
		if (meta.MasterKeyChangeForceOnce)
			el.Add(new XElement("MasterKeyChangeForceOnce", "True"));

		// V3: binary pool lives in <Meta><Binaries>; V4: it goes in the inner header
		if (!_isV4 && _binaryPool.Count > 0) {
			var binariesEl = new XElement("Binaries");
			for (int i = 0; i < _binaryPool.Count; i++) {
				var (isProtected, data) = _binaryPool[i];
				byte[] payload;
				if (isProtected) {
					// KeePass KDBX 3 protects metadata binaries with the same
					// stateful stream used by protected strings. Keep this before
					// entry serialization so the reader consumes the same sequence.
					payload = _ps.Process(data);
					try {
						binariesEl.Add(new XElement("Binary",
							new XAttribute("ID",        i),
							new XAttribute("Protected", "True"),
							Convert.ToBase64String(payload)
						));
					}
					finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload); }
				}
				else {
					payload = CompressGzip(data);
					try {
						binariesEl.Add(new XElement("Binary",
							new XAttribute("ID",         i),
							new XAttribute("Compressed", "True"),
							Convert.ToBase64String(payload)
						));
					}
					finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload); }
				}
			}
			el.Add(binariesEl);
		}

		return el;
	}

	// ── Group (recursive, entries before sub-groups) ──────────────────────────

	private XElement WriteGroup(Group group) {
		var el = new XElement("Group",
			new XElement("UUID",       GuidToBase64(group.Uuid)),
			new XElement("Name",       group.Name),
			new XElement("Notes",      group.Notes),
			new XElement("DefaultAutoTypeSequence", group.DefaultAutoTypeSequence),
			new XElement("IconID",     group.IconId),
			new XElement("IsExpanded", group.IsExpanded ? "True" : "False"),
			WriteTimes(group.Times)
		);
		if (group.PreviousParentGroupUuid is Guid previousParent)
			el.Add(new XElement("PreviousParentGroup", GuidToBase64(previousParent)));
		if (group.CustomIconUuid != Guid.Empty)
			el.Add(new XElement("CustomIconUUID", GuidToBase64(group.CustomIconUuid)));
		if (group.EnableAutoType.HasValue)
			el.Add(new XElement("EnableAutoType",  group.EnableAutoType.Value  ? "True" : "False"));
		if (group.EnableSearching.HasValue)
			el.Add(new XElement("EnableSearching", group.EnableSearching.Value ? "True" : "False"));
		if (group.LastTopVisibleEntryUuid != Guid.Empty)
			el.Add(new XElement("LastTopVisibleEntry", GuidToBase64(group.LastTopVisibleEntryUuid)));
		if (_db.Version >= new DgNet.Keepass.Version(4, 1) && !string.IsNullOrEmpty(group.Tags))
			el.Add(new XElement("Tags", group.Tags));
		AddCustomData(el, group.CustomData);

		foreach (var entry in group.Entries)
			el.Add(WriteEntry(entry));

		foreach (var sub in group.Groups)
			el.Add(WriteGroup(sub));

		return el;
	}

	// ── Entry ─────────────────────────────────────────────────────────────────

	private XElement WriteEntry(Entry entry) {
		var el = new XElement("Entry",
			new XElement("UUID",            GuidToBase64(entry.Uuid)),
			new XElement("IconID",          entry.IconId),
			new XElement("ForegroundColor", entry.ForegroundColor),
			new XElement("BackgroundColor", entry.BackgroundColor),
			new XElement("OverrideURL",     entry.OverrideUrl),
			new XElement("Tags",            entry.Tags),
			WriteTimes(entry.Times)
		);
		if (entry.PreviousParentGroupUuid is Guid previousParent)
			el.Add(new XElement("PreviousParentGroup", GuidToBase64(previousParent)));
		if (entry.QualityCheck == false)
			el.Add(new XElement("QualityCheck", "False"));
		if (entry.CustomIconUuid != Guid.Empty)
			el.Add(new XElement("CustomIconUUID", GuidToBase64(entry.CustomIconUuid)));

		foreach (var (key, entryStr) in entry.Strings) {
			XElement valEl;
			if (entryStr.Protected) {
				byte[] plain = Encoding.UTF8.GetBytes(entryStr.Value);
				byte[]? cipher = null;
				try {
					cipher = _ps.Process(plain);
					valEl = new XElement("Value", Convert.ToBase64String(cipher));
					valEl.SetAttributeValue("Protected", "True");
				} finally {
					System.Security.Cryptography.CryptographicOperations.ZeroMemory(plain);
					if (cipher != null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(cipher);
				}
			} else {
				valEl = new XElement("Value", entryStr.Value);
			}

			el.Add(new XElement("String",
				new XElement("Key",   key),
				valEl
			));
		}
		AddCustomData(el, entry.CustomData);

		// Binaries — write pool index as <Value Ref="N"/>
		foreach (var bin in entry.Binaries) {
            int idx = GetBinaryIndex(bin.Data, bin.IsProtected);
			if (idx < 0) continue; // should never happen if pool was built correctly
			el.Add(new XElement("Binary",
				new XElement("Key",   bin.Name),
				new XElement("Value", new XAttribute("Ref", idx))
			));
		}

		el.Add(WriteAutoType(entry.AutoType));

		// History — written after current entry's strings so the ProtectedStream
		// keystream position matches the read path (document order).
		if (entry.History.Count > 0) {
			var historyEl = new XElement("History");
			foreach (var hist in entry.History)
				historyEl.Add(WriteEntry(hist));
			el.Add(historyEl);
		}

		return el;
	}

	// ── AutoType ──────────────────────────────────────────────────────────────

	private static XElement WriteAutoType(AutoType at) {
		var el = new XElement("AutoType",
			new XElement("Enabled",                 at.Enabled ? "True" : "False"),
			new XElement("DataTransferObfuscation", at.DataTransferObfuscation),
			new XElement("DefaultSequence",         at.DefaultSequence)
		);
		foreach (var assoc in at.Associations) {
			el.Add(new XElement("Association",
				new XElement("Window",            assoc.Window),
				new XElement("KeystrokeSequence", assoc.Sequence)
			));
		}
		return el;
	}

	// ── Times ─────────────────────────────────────────────────────────────────

	private XElement WriteTimes(Times times) =>
		new("Times",
			new XElement("CreationTime",         FormatDate(times.CreationTime)),
			new XElement("LastModificationTime", FormatDate(times.LastModificationTime)),
			new XElement("LastAccessTime",       FormatDate(times.LastAccessTime)),
			new XElement("ExpiryTime",           FormatDate(times.ExpiryTime)),
			new XElement("Expires",              times.Expires ? "True" : "False"),
			new XElement("UsageCount",           times.UsageCount),
			new XElement("LocationChanged",      FormatDate(times.LocationChanged))
		);

	private void AddCustomData(XElement parent, Dictionary<string, string> values,
		Dictionary<string, DateTime>? modificationTimes = null) {
		if (values.Count == 0) return;
		var customData = new XElement("CustomData");
		foreach (var (key, value) in values) {
			var item = new XElement("Item", new XElement("Key", key), new XElement("Value", value));
			if (_db.Version >= new DgNet.Keepass.Version(4, 1) &&
				modificationTimes?.TryGetValue(key, out DateTime modified) == true)
				item.Add(new XElement("LastModificationTime", FormatDate(modified)));
			customData.Add(item);
		}
		parent.Add(customData);
	}

	// ── Binary pool ───────────────────────────────────────────────────────────

	// Pre-scan all entries (including history) to collect unique binary data.
	// Deduplication is by value (SequenceEqual); order = first occurrence.
	private List<(bool IsProtected, byte[] Data)> BuildBinaryPool() {
		var pool = new List<(bool IsProtected, byte[] Data)>();
		if (_db.RootGroup != null)
			CollectGroupBinaries(_db.RootGroup, pool);
		return pool;
	}

	private static void CollectGroupBinaries(Group group, List<(bool IsProtected, byte[] Data)> pool) {
		foreach (var entry in group.Entries) {
			CollectEntryBinaries(entry, pool);
			foreach (var hist in entry.History)
				CollectEntryBinaries(hist, pool);
		}
		foreach (var sub in group.Groups)
			CollectGroupBinaries(sub, pool);
	}

	private static void CollectEntryBinaries(Entry entry, List<(bool IsProtected, byte[] Data)> pool) {
		foreach (var bin in entry.Binaries)
            if (!pool.Any(p => p.IsProtected == bin.IsProtected && p.Data.SequenceEqual(bin.Data)))
				pool.Add((bin.IsProtected, bin.Data));
	}

    private int GetBinaryIndex(byte[] data, bool isProtected) {
		for (int i = 0; i < _binaryPool.Count; i++)
            if (_binaryPool[i].IsProtected == isProtected && _binaryPool[i].Data.SequenceEqual(data)) return i;
		return -1;
	}

	// ── Helpers ───────────────────────────────────────────────────────────────

	private static readonly DateTime KdbxV4Epoch = new(1, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private string FormatDate(DateTime dt) {
		if (_isV4) {
			long   seconds = (long)(dt.ToUniversalTime() - KdbxV4Epoch).TotalSeconds;
			byte[] buf     = new byte[8];
			BinaryPrimitives.WriteInt64LittleEndian(buf, seconds);
			return Convert.ToBase64String(buf);
		}
		return dt.ToUniversalTime().ToString("O");
	}

	private static string GuidToBase64(Guid g) =>
		Convert.ToBase64String(g.ToByteArray());

	private static byte[] CompressGzip(byte[] data) {
		using var output = new MemoryStream();
		using (var gzip = new GZipStream(output, CompressionMode.Compress, leaveOpen: true)) {
			gzip.Write(data);
		}
		return output.ToArray();
	}
}
