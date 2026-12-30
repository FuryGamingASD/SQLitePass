using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DgNet.Keepass;

public class KdbxXmlReader {
	private const int MaxBinaryPoolBytes = 128 * 1024 * 1024;
	private const int MaxBinaryItems = 65536;

	private readonly Database             _db;
	private readonly ProtectedStream      _ps;
	private readonly bool                 _isV4;
	private readonly IReadOnlyList<(bool IsProtected, byte[] Data)> _binaryPool; // V4: from inner header

	// _pool is set in ReadFrom: either _binaryPool (V4) or parsed from <Meta><Binaries> (V3)
	private List<(bool IsProtected, byte[] Data)> _pool = [];
	private readonly HashSet<int> _poolIds = [];
	private readonly Dictionary<XElement, string> _protectedValues = [];
	private readonly byte[]? _headerHash;
	private readonly bool _requireHeaderHash;

	public KdbxXmlReader(Database db, ProtectedStream ps, bool isV4,
	                     IReadOnlyList<(bool IsProtected, byte[] Data)>? binaryPool = null, byte[]? headerHash = null, bool requireHeaderHash = false) {
		_db         = db;
		_ps         = ps;
		_isV4       = isV4;
		_binaryPool = binaryPool ?? [];
		_headerHash = headerHash;
		_requireHeaderHash = requireHeaderHash;
	}

	public void ReadFrom(Stream stream) {
		var settings = new XmlReaderSettings {
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			MaxCharactersInDocument = 256L * 1024 * 1024,
		};
		using var xmlReader = XmlReader.Create(stream, settings);
		var xml = XDocument.Load(xmlReader);
		var keePassFile = xml.Root
			?? throw new InvalidDataException("Missing root XML element.");

		if (keePassFile.Name != "KeePassFile" || keePassFile.Elements("Meta").Count() != 1 ||
			keePassFile.Elements("Root").Count() != 1)
			throw new InvalidDataException("Invalid KDBX XML root.");
		var metaEl = keePassFile.Element("Meta")!;
		var rootEl = keePassFile.Element("Root")!;
		if (metaEl.ElementsAfterSelf().FirstOrDefault() != rootEl || rootEl.Elements("Group").Count() != 1)
			throw new InvalidDataException("Invalid KDBX XML section order.");
		if (_db.Version < new Version(4, 1) && keePassFile.Descendants().Any(element =>
			(element.Name == "QualityCheck" && element.Parent?.Name == "Entry") ||
			(element.Name == "LastModificationTime" && element.Parent?.Name == "Item" &&
			 element.Parent.Parent?.Name == "CustomData" && element.Parent.Parent.Parent?.Name == "Meta")))
			throw new InvalidDataException("KDBX QualityCheck and CustomData item timestamps require version 4.1.");
		bool loaded = false;
		try {
			if (_requireHeaderHash && !_isV4 && metaEl.Element("HeaderHash") == null)
				throw new InvalidDataException("KDBX 3 recovery requires a verified header hash.");
			if (!_isV4 && metaEl.Element("HeaderHash") is { } hashEl) {
				byte[] actual = Convert.FromBase64String(hashEl.Value);
				try {
					if (_headerHash == null || !CryptographicOperations.FixedTimeEquals(actual, _headerHash))
						throw new InvalidDataException("KDBX 3 header hash verification failed.");
				} finally { CryptographicOperations.ZeroMemory(actual); }
			}
			_pool = _isV4 ? [.. _binaryPool] : ParseMetaBinaries(metaEl);
			DecodeProtectedValues(keePassFile, metaEl);
			int unrepresented = CountUnrepresented(keePassFile);
			var meta = ParseMeta(metaEl);
			meta.UnrepresentedPropertyCount = unrepresented;
			if (rootEl.Element("DeletedObjects") is { } deleted) {
				if (metaEl.Element("DeletedObjects") != null)
					throw new InvalidDataException("Duplicate KDBX DeletedObjects sections.");
				meta.DeletedObjects = ParseDeletedObjects(deleted);
			}
			var root = ParseGroup(rootEl.Element("Group")!, 0);
			_db.SetupLoadedData(new DatabaseData(meta, root));
			loaded = true;
		} finally {
			_protectedValues.Clear();
			_poolIds.Clear();
			if (!_isV4 && !loaded) foreach (var binary in _pool) CryptographicOperations.ZeroMemory(binary.Data);
		}
	}

	private void DecodeProtectedValues(XElement root, XElement meta) {
		foreach (var el in root.Descendants()) {
			string? flag = (string?)el.Attribute("Protected");
			if (flag != null && !flag.Equals("True", StringComparison.OrdinalIgnoreCase) &&
				!flag.Equals("False", StringComparison.OrdinalIgnoreCase))
				throw new InvalidDataException("Invalid KDBX protection flag.");
			if (!string.Equals(flag, "True", StringComparison.OrdinalIgnoreCase)) continue;
			if (!_isV4 && el.Name == "Binary" && el.Parent?.Name == "Binaries" && el.Parent.Parent == meta)
				continue;
			if (el.Name != "Value" || el.Parent?.Name != "String" || el.Parent.Parent?.Name != "Entry" ||
				!IsEntryLocation(el.Parent.Parent))
				throw new InvalidDataException("Unsupported protected KDBX XML element.");
			byte[] cipher = Convert.FromBase64String(el.Value);
			try {
				byte[] plain = _ps.Process(cipher);
				try { _protectedValues.Add(el, new UTF8Encoding(false, true).GetString(plain)); }
				finally { CryptographicOperations.ZeroMemory(plain); }
			} finally { CryptographicOperations.ZeroMemory(cipher); }
		}
	}

	private static bool IsEntryLocation(XElement element) {
		XElement? current = element;
		for (int depth = 0; current != null && depth < 140; depth++) {
			if (current.Name == "Entry" && current.Parent?.Name is { } ep && (ep == "Group" || ep == "History"))
				current = current.Parent;
			else if (current.Name == "History" && current.Parent?.Name == "Entry")
				current = current.Parent;
			else if (current.Name == "Group" && current.Parent?.Name == "Group")
				current = current.Parent;
			else return current.Name == "Group" && current.Parent?.Name == "Root" && current.Parent.Parent?.Name == "KeePassFile";
		}
		return false;
	}

	public static int CountUnrepresented(XElement root, bool plaintext = false) {
		var schema = new Dictionary<string, string>(StringComparer.Ordinal) {
			["KeePassFile"] = "Meta Root",
			["Meta"] = "Generator HeaderHash DatabaseName DatabaseNameChanged DatabaseDescription DatabaseDescriptionChanged DefaultUserName DefaultUserNameChanged MaintenanceHistoryDays Color MasterKeyChanged MasterKeyChangeRec MasterKeyChangeForce MasterKeyChangeForceOnce MemoryProtection CustomIcons CustomData Binaries RecycleBinEnabled RecycleBinUUID RecycleBinChanged EntryTemplatesGroup EntryTemplatesGroupChanged HistoryMaxItems HistoryMaxSize LastSelectedGroup LastTopVisibleGroup LastSelectedEntry LastTopVisibleEntry SettingsChanged DeletedObjects",
			["Root"] = "Group DeletedObjects",
			["Group"] = "UUID PreviousParentGroup Name Notes IconID CustomIconUUID Times IsExpanded DefaultAutoTypeSequence EnableAutoType EnableSearching LastTopVisibleEntry Tags CustomData Entry Group",
			["Entry"] = "UUID PreviousParentGroup QualityCheck IconID CustomIconUUID ForegroundColor BackgroundColor OverrideURL Tags Times String Binary AutoType History CustomData",
			["Times"] = "CreationTime LastModificationTime LastAccessTime ExpiryTime Expires UsageCount LocationChanged",
			["String"] = "Key Value", ["Binary"] = "Key Value",
			["AutoType"] = "Enabled DataTransferObfuscation DefaultSequence Association",
			["Association"] = "Window KeystrokeSequence", ["History"] = "Entry",
			["MemoryProtection"] = "ProtectTitle ProtectUserName ProtectPassword ProtectURL ProtectNotes",
			["CustomIcons"] = "Icon", ["Icon"] = "UUID Name Data LastModificationTime",
			["CustomData"] = "Item", ["Item"] = "Key Value LastModificationTime", ["Binaries"] = "Binary",
			["DeletedObjects"] = "Object DeletedObject", ["Object"] = "UUID DeletionTime",
			["DeletedObject"] = "UUID DeletionTime"
		};
		var repeated = new HashSet<(string Parent, string Child)> {
			("Group", "Entry"), ("Group", "Group"), ("Entry", "String"), ("Entry", "Binary"),
			("History", "Entry"), ("AutoType", "Association"), ("CustomIcons", "Icon"),
			("CustomData", "Item"), ("Binaries", "Binary"),
			("DeletedObjects", "Object"), ("DeletedObjects", "DeletedObject")
		};
		int count = 0;
		void Visit(XElement el, int depth) {
			if (depth > 140) throw new InvalidDataException("KDBX XML nesting exceeds the supported limit.");
			string name = el.Name.ToString();
			foreach (var attribute in el.Attributes()) {
				bool supported = (name == "Value" && (attribute.Name == "Protected" || attribute.Name == "Ref" || (plaintext && attribute.Name == "ProtectInMemory"))) ||
					(name == "Binary" && el.Parent?.Name == "Binaries" &&
					 (attribute.Name == "ID" || attribute.Name == "Compressed" || attribute.Name == "Protected"));
				if (!supported) count++;
			}
			if (!schema.TryGetValue(name, out string? children) || (name == "Binary" && el.Parent?.Name == "Binaries")) {
				if (el.HasElements) count++;
				return;
			}
			var allowed = new HashSet<string>(children.Split(' '), StringComparer.Ordinal);
			if (plaintext && name == "KeePassFile") allowed.Add("DeletedObjects");
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var child in el.Elements()) {
				string childName = child.Name.ToString();
				bool supported = allowed.Contains(childName);
				if (plaintext && ((name == "Group" && childName == "PreviousParentGroup") ||
					(name == "Entry" && childName is "PreviousParentGroup" or "QualityCheck")))
					supported = false;
				if (name == "Item" && childName == "LastModificationTime" &&
					(child.Parent?.Parent?.Parent?.Name == "Group" || child.Parent?.Parent?.Parent?.Name == "Entry"))
					supported = false;
				if (plaintext && name == "Entry" && childName == "QualityCheck" &&
					child.Value.Equals("True", StringComparison.OrdinalIgnoreCase)) continue;
				if (!supported) {
					count++;
					continue;
				}
				if (!seen.Add(childName) && !repeated.Contains((name, childName)))
					throw new InvalidDataException("Duplicate KDBX XML property.");
				Visit(child, depth + 1);
			}
		}
		Visit(root, 0);
		return count;
	}

	// ── Meta ─────────────────────────────────────────────────────────────────

	private Metadata ParseMeta(XElement? el) {
		if (el == null) return new Metadata();
		var metadata = new Metadata {
			Name              = el.Element("DatabaseName")?.Value ?? "",
			Description       = el.Element("DatabaseDescription")?.Value ?? "",
			DefaultUserName   = el.Element("DefaultUserName")?.Value ?? "",
			MaintenanceHistoryDays = ParseMaintenanceHistoryDays(el.Element("MaintenanceHistoryDays")),
			Color             = el.Element("Color")?.Value ?? "",
			DefaultUserNameChanged = ParseDateNullable(el.Element("DefaultUserNameChanged")?.Value),
			DatabaseNameChanged = ParseDateNullable(el.Element("DatabaseNameChanged")?.Value),
			DatabaseDescriptionChanged = ParseDateNullable(el.Element("DatabaseDescriptionChanged")?.Value),
			SettingsChanged = ParseDateNullable(el.Element("SettingsChanged")?.Value),
			Generator         = el.Element("Generator")?.Value ?? "",
			MasterKeyChanged  = ParseDateNullable(el.Element("MasterKeyChanged")?.Value),
			MasterKeyChangeRec = ParseInt(el.Element("MasterKeyChangeRec")?.Value, -1),
			MasterKeyChangeForce = ParseInt(el.Element("MasterKeyChangeForce")?.Value, -1),
			MasterKeyChangeForceOnce = ParseBool(el.Element("MasterKeyChangeForceOnce")?.Value, false),
			RecycleBinEnabled = ParseBool(el.Element("RecycleBinEnabled")?.Value, true),
			RecycleBinUuid    = ParseUuid(el.Element("RecycleBinUUID")?.Value),
			RecycleBinChanged = ParseDateNullable(el.Element("RecycleBinChanged")?.Value),
			EntryTemplatesGroupUuid = ParseUuid(el.Element("EntryTemplatesGroup")?.Value),
			EntryTemplatesGroupChanged = ParseDateNullable(el.Element("EntryTemplatesGroupChanged")?.Value),
			LastSelectedGroupUuid = ParseUuid(el.Element("LastSelectedGroup")?.Value),
			LastTopVisibleGroupUuid = ParseUuid(el.Element("LastTopVisibleGroup")?.Value),
			LastSelectedEntryUuid = ParseUuid(el.Element("LastSelectedEntry")?.Value),
			LastTopVisibleEntryUuid = ParseUuid(el.Element("LastTopVisibleEntry")?.Value),
			HistoryMaxItems   = ParseInt(el.Element("HistoryMaxItems")?.Value, 10),
			HistoryMaxSize    = ParseLong(el.Element("HistoryMaxSize")?.Value, 6_291_456),
			ProtectPassword   = ParseBool(
				el.Element("MemoryProtection")?.Element("ProtectPassword")?.Value, true),
			ProtectTitle      = ParseBool(el.Element("MemoryProtection")?.Element("ProtectTitle")?.Value, false),
			ProtectUserName   = ParseBool(el.Element("MemoryProtection")?.Element("ProtectUserName")?.Value, false),
			ProtectUrl        = ParseBool(el.Element("MemoryProtection")?.Element("ProtectURL")?.Value, false),
			ProtectNotes      = ParseBool(el.Element("MemoryProtection")?.Element("ProtectNotes")?.Value, false),
			CustomIcons       = ParseCustomIcons(el.Element("CustomIcons")),
			DeletedObjects    = ParseDeletedObjects(el.Element("DeletedObjects")),
		};
		ParseMetadataCustomData(el.Element("CustomData"), metadata);
		return metadata;
	}

	private List<DeletedObject> ParseDeletedObjects(XElement? el) {
		var result = new List<DeletedObject>();
		if (el == null) return result;
		foreach (var item in el.Elements().Where(item => item.Name == "Object" || item.Name == "DeletedObject")) {
			Guid uuid = ParseUuid(item.Element("UUID")?.Value);
			DateTime deletionTime = ParseDate(item.Element("DeletionTime")?.Value);
			if (uuid == Guid.Empty || deletionTime == DateTime.MinValue || result.Any(existing => existing.Uuid == uuid))
				throw new InvalidDataException("KDBX DeletedObjects contiene un tombstone invalido o duplicato.");
			result.Add(new DeletedObject { Uuid = uuid, DeletionTime = deletionTime });
			if (result.Count > 100_000)
				throw new InvalidDataException("KDBX DeletedObjects supera il limite supportato.");
		}
		return result;
	}

	// ── Custom icons ──────────────────────────────────────────────────────────
	// <CustomIcons><Icon><UUID>…</UUID><Name>…</Name><Data>…</Data></Icon></CustomIcons>

	private List<CustomIcon> ParseCustomIcons(XElement? el) {
		var list = new List<CustomIcon>();
		if (el == null) return list;
		foreach (var iconEl in el.Elements("Icon")) {
			var uuid = ParseUuid(iconEl.Element("UUID")?.Value);
			var data = iconEl.Element("Data")?.Value;
			if (data == null) continue;
			list.Add(new CustomIcon {
				Uuid                 = uuid,
				Data                 = Convert.FromBase64String(data),
				Name                 = iconEl.Element("Name")?.Value ?? "",
				LastModificationTime = ParseDateNullable(iconEl.Element("LastModificationTime")?.Value),
			});
		}
		return list;
	}

	// ── Binary pool (KDBX 3.x) ───────────────────────────────────────────────
	// <Meta><Binaries><Binary ID="N" Compressed="True/False">base64data</Binary></Binaries></Meta>
	// V3 may mark binary-pool values as Protected; those bytes use the same
	// protected stream as protected strings and must be processed in metadata order.

	private List<(bool IsProtected, byte[] Data)> ParseMetaBinaries(XElement? metaEl) {
		var pool = new List<(bool IsProtected, byte[] Data)>();
		var binariesEl = metaEl?.Element("Binaries");
		if (binariesEl == null) return pool;
		long totalBytes = 0;
		try {
			foreach (var el in binariesEl.Elements("Binary")) {
				var idAttr = el.Attribute("ID");
				if (idAttr == null || !int.TryParse(idAttr.Value, out int id) || !_poolIds.Add(id))
					throw new InvalidDataException("Invalid or duplicate KDBX binary-pool ID.");
				if (id < 0 || id >= MaxBinaryItems)
					throw new InvalidDataException("KDBX binary-pool ID exceeds the supported limit.");

				byte[] data = Convert.FromBase64String(el.Value);
				bool retained = false;
				try {
					bool protectedBinary = el.Attribute("Protected")?.Value
						.Equals("True", StringComparison.OrdinalIgnoreCase) ?? false;
					if (protectedBinary) {
						byte[] cipher = data;
						try { data = _ps.Process(cipher); }
						finally { CryptographicOperations.ZeroMemory(cipher); }
					}
					bool compressed = el.Attribute("Compressed")?.Value
						.Equals("True", StringComparison.OrdinalIgnoreCase) ?? false;
					if (compressed) {
						byte[] compressedData = data;
						try { data = Decompress(compressedData, MaxBinaryPoolBytes - checked((int)totalBytes)); }
						finally { CryptographicOperations.ZeroMemory(compressedData); }
					}
					if (data.Length > MaxBinaryPoolBytes - totalBytes)
						throw new InvalidDataException("KDBX binary pool exceeds the supported 128 MiB limit.");

					// Ensure pool has enough slots (IDs may not be contiguous in theory).
					while (pool.Count <= id) pool.Add((false, []));
					if (pool[id].Data.Length != 0) {
						totalBytes -= pool[id].Data.Length;
						CryptographicOperations.ZeroMemory(pool[id].Data);
					}
					pool[id] = (protectedBinary, data);
					retained = true;
					totalBytes += data.Length;
				} finally {
					if (!retained) CryptographicOperations.ZeroMemory(data);
				}
			}
			return pool;
		} catch {
			foreach (var binary in pool) CryptographicOperations.ZeroMemory(binary.Data);
			throw;
		}
	}

	// ── Group (recursive, document order) ────────────────────────────────────

	private Group ParseGroup(XElement el, int depth) {
		if (depth > 63)
			throw new InvalidDataException("KDBX group hierarchy exceeds the supported depth.");
		var group = new Group {
			Uuid            = ParseUuid(el.Element("UUID")?.Value),
			PreviousParentGroupUuid = ParseOptionalUuid(el.Element("PreviousParentGroup")),
			LastTopVisibleEntryUuid = ParseUuid(el.Element("LastTopVisibleEntry")?.Value),
			Name            = el.Element("Name")?.Value ?? "",
			Notes           = el.Element("Notes")?.Value ?? "",
			Tags            = el.Element("Tags")?.Value ?? "",
			DefaultAutoTypeSequence = el.Element("DefaultAutoTypeSequence")?.Value ?? "",
			IconId          = ParseInt(el.Element("IconID")?.Value, 0),
			CustomIconUuid  = ParseUuid(el.Element("CustomIconUUID")?.Value),
			IsExpanded      = ParseBool(el.Element("IsExpanded")?.Value, true),
			EnableAutoType  = ParseBoolNullable(el.Element("EnableAutoType")?.Value),
			EnableSearching = ParseBoolNullable(el.Element("EnableSearching")?.Value),
			Times           = ParseTimes(el.Element("Times")),
		};
		ParseCustomData(el.Element("CustomData"), group.CustomData);

		// Iterate children in document order so ProtectedStream position stays consistent
		foreach (var child in el.Elements()) {
			if (child.Name == "Entry")
				group.AddEntry(ParseEntry(child, 0));
			else if (child.Name == "Group")
				group.AddGroup(ParseGroup(child, depth + 1));
		}

		return group;
	}

	// ── Entry ─────────────────────────────────────────────────────────────────

	private Entry ParseEntry(XElement el, int historyDepth) {
		if (historyDepth > 1)
			throw new InvalidDataException("Nested KDBX entry history exceeds the supported depth.");
		var entry = new Entry {
			Uuid            = ParseUuid(el.Element("UUID")?.Value),
			PreviousParentGroupUuid = ParseOptionalUuid(el.Element("PreviousParentGroup")),
			QualityCheck    = ParseBoolNullable(el.Element("QualityCheck")?.Value),
			IconId          = ParseInt(el.Element("IconID")?.Value, 0),
			CustomIconUuid  = ParseUuid(el.Element("CustomIconUUID")?.Value),
			ForegroundColor = el.Element("ForegroundColor")?.Value ?? "",
			BackgroundColor = el.Element("BackgroundColor")?.Value ?? "",
			OverrideUrl     = el.Element("OverrideURL")?.Value ?? "",
			Tags            = el.Element("Tags")?.Value ?? "",
			Times           = ParseTimes(el.Element("Times")),
			AutoType        = ParseAutoType(el.Element("AutoType")),
		};

		foreach (var strEl in el.Elements("String")) {
			var key = strEl.Element("Key")?.Value;
			var valEl = strEl.Element("Value");
			if (string.IsNullOrEmpty(key) || valEl == null || entry.Strings.ContainsKey(key))
				throw new InvalidDataException("Invalid or duplicate KDBX string key.");

			bool isProtected = valEl.Attribute("Protected")?.Value
				.Equals("True", StringComparison.OrdinalIgnoreCase) ?? false;

			string value;
			if (isProtected) {
				value = _protectedValues.TryGetValue(valEl, out var decoded)
					? decoded : throw new InvalidDataException("Missing protected KDBX value.");
			} else {
				value = valEl.Value;
			}

			entry.Strings[key] = new EntryString { Value = value, Protected = isProtected };
		}
		ParseCustomData(el.Element("CustomData"), entry.CustomData);

		// Binaries — resolve pool index from <Value Ref="N"/>
		var binaryNames = new HashSet<string>(StringComparer.Ordinal);
		foreach (var binEl in el.Elements("Binary")) {
			var key = binEl.Element("Key")?.Value;
			var valEl = binEl.Element("Value");
			var refAttr = valEl?.Attribute("Ref");
			if (string.IsNullOrEmpty(key) || !binaryNames.Add(key) ||
				refAttr == null || !int.TryParse(refAttr.Value, out int idx) ||
				idx < 0 || idx >= _pool.Count || (!_isV4 && !_poolIds.Contains(idx)))
				throw new InvalidDataException("Invalid or duplicate KDBX binary reference.");

			var (isProtected, data) = _pool[idx];
			entry.Binaries.Add(new EntryBinary { Name = key, Data = data, IsProtected = isProtected });
		}

		// History — parsed after current entry's strings so the ProtectedStream
		// advances through current-entry fields before historical ones, preserving
		// document order and preventing keystream desynchronisation.
		var historyEl = el.Element("History");
		if (historyEl != null) {
			foreach (var histEntry in historyEl.Elements("Entry"))
				entry.History.Add(ParseEntry(histEntry, historyDepth + 1));
		}

		return entry;
	}

	private static void ParseCustomData(XElement? element, Dictionary<string, string> destination) {
		if (element == null) return;
		if (element.Elements("Item").Count() > 256)
			throw new InvalidDataException("KDBX entry CustomData exceeds the supported item limit.");
		foreach (var item in element.Elements("Item")) {
			string key = item.Element("Key")?.Value ?? "";
			string value = item.Element("Value")?.Value ?? "";
			if (string.IsNullOrWhiteSpace(key) || key.Length > 256 || key.Any(char.IsControl) ||
				value.Length > 16 * 1024 || value.Any(char.IsControl) || !destination.TryAdd(key, value))
				throw new InvalidDataException("KDBX entry CustomData contains an invalid or duplicate item.");
		}
	}

	private void ParseMetadataCustomData(XElement? element, Metadata metadata) {
		ParseCustomData(element, metadata.CustomData);
		if (element == null) return;
		foreach (var item in element.Elements("Item")) {
			string? key = item.Element("Key")?.Value;
			XElement? time = item.Element("LastModificationTime");
			if (key is not null && time is not null)
				metadata.CustomDataModificationTimes.Add(key, ParseDate(time.Value));
		}
	}

	// ── AutoType ──────────────────────────────────────────────────────────────

	private static AutoType ParseAutoType(XElement? el) {
		if (el == null) return new AutoType();
		var at = new AutoType {
			Enabled                 = ParseBool(el.Element("Enabled")?.Value, true),
			DataTransferObfuscation = ParseInt(el.Element("DataTransferObfuscation")?.Value, 0),
			DefaultSequence         = el.Element("DefaultSequence")?.Value ?? "",
		};
		foreach (var assoc in el.Elements("Association")) {
			at.Associations.Add(new AutoTypeAssociation {
				Window   = assoc.Element("Window")?.Value ?? "",
				Sequence = assoc.Element("KeystrokeSequence")?.Value ?? "",
			});
		}
		return at;
	}

	// ── Times ─────────────────────────────────────────────────────────────────

	private Times ParseTimes(XElement? el) {
		if (el == null) return new Times();
		return new Times {
			CreationTime         = ParseDate(el.Element("CreationTime")?.Value),
			LastModificationTime = ParseDate(el.Element("LastModificationTime")?.Value),
			LastAccessTime       = ParseDate(el.Element("LastAccessTime")?.Value),
			ExpiryTime           = ParseDate(el.Element("ExpiryTime")?.Value),
			Expires              = ParseBool(el.Element("Expires")?.Value,      false),
			UsageCount           = ParseInt(el.Element("UsageCount")?.Value,    0),
			LocationChanged      = ParseDate(el.Element("LocationChanged")?.Value),
		};
	}

	// ── Helpers ───────────────────────────────────────────────────────────────

	private static readonly DateTime KdbxV4Epoch = new(1, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private DateTime? ParseDateNullable(string? value) {
		if (string.IsNullOrEmpty(value)) return null;
		return ParseDate(value);
	}

	private DateTime ParseDate(string? value) {
		if (string.IsNullOrEmpty(value)) return DateTime.MinValue;
		if (_isV4) {
			byte[] bytes = Convert.FromBase64String(value);
			try {
				if (bytes.Length != 8) throw new InvalidDataException("Invalid KDBX timestamp length.");
				long seconds = BinaryPrimitives.ReadInt64LittleEndian(bytes);
				try { return KdbxV4Epoch.AddSeconds(seconds); }
				catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("Invalid KDBX timestamp.", error); }
			} finally { CryptographicOperations.ZeroMemory(bytes); }
		}
		if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date))
			throw new InvalidDataException("Invalid KDBX timestamp.");
		return date;
	}

	private static Guid ParseUuid(string? value) {
		if (string.IsNullOrEmpty(value)) return Guid.Empty;
		byte[] bytes = Convert.FromBase64String(value);
		try {
			if (bytes.Length != 16) throw new InvalidDataException("Invalid KDBX UUID length.");
			return new Guid(bytes);
		} finally { CryptographicOperations.ZeroMemory(bytes); }
	}

	private static Guid? ParseOptionalUuid(XElement? element) {
		if (element == null) return null;
		Guid uuid = ParseUuid(element.Value);
		if (uuid == Guid.Empty) throw new InvalidDataException("Invalid KDBX previous-parent UUID.");
		return uuid;
	}

	private static bool ParseBool(string? value, bool defaultValue) {
		if (string.IsNullOrEmpty(value)) return defaultValue;
		if (bool.TryParse(value, out bool result)) return result;
		throw new InvalidDataException("Invalid KDBX boolean.");
	}

	private static bool? ParseBoolNullable(string? value) =>
		string.IsNullOrEmpty(value) || value.Equals("null", StringComparison.OrdinalIgnoreCase) ? null : ParseBool(value, false);

	private static int ParseInt(string? value, int defaultValue) {
		if (string.IsNullOrEmpty(value)) return defaultValue;
		if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) return number;
		throw new InvalidDataException("Invalid KDBX integer.");
	}

	private static int ParseMaintenanceHistoryDays(XElement? element) {
		if (element == null) return 365;
		if (!int.TryParse(element.Value, out int value))
			throw new InvalidDataException("KDBX MaintenanceHistoryDays is not a valid integer.");
		return value;
	}

	private static long ParseLong(string? value, long defaultValue) {
		if (string.IsNullOrEmpty(value)) return defaultValue;
		if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number)) return number;
		throw new InvalidDataException("Invalid KDBX integer.");
	}

	private static byte[] Decompress(byte[] data, int maximumBytes) {
		using var input  = new MemoryStream(data);
		using var gzip   = new GZipStream(input, CompressionMode.Decompress);
		using var output = new MemoryStream();
		byte[] buffer = new byte[81920];
		try {
			int read;
			while ((read = gzip.Read(buffer, 0, buffer.Length)) != 0) {
				if (output.Length > maximumBytes - read)
					throw new InvalidDataException("KDBX binary decompression exceeds the supported 128 MiB aggregate limit.");
				output.Write(buffer, 0, read);
			}
			return output.ToArray();
		} finally {
			CryptographicOperations.ZeroMemory(buffer);
			if (output.TryGetBuffer(out var outputBuffer))
				CryptographicOperations.ZeroMemory(outputBuffer.AsSpan(0, checked((int)output.Length)));
		}
	}
}
