using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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

	public KdbxXmlReader(Database db, ProtectedStream ps, bool isV4,
	                     IReadOnlyList<(bool IsProtected, byte[] Data)>? binaryPool = null) {
		_db         = db;
		_ps         = ps;
		_isV4       = isV4;
		_binaryPool = binaryPool ?? [];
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

		if (_isV4) {
			_pool = [.. _binaryPool];
		} else {
			// V3: binary pool is stored in <Meta><Binaries>
			_pool = ParseMetaBinaries(keePassFile.Element("Meta"));
		}

		var meta = ParseMeta(keePassFile.Element("Meta"));

		var rootGroupEl = keePassFile.Element("Root")?.Element("Group")
			?? throw new InvalidDataException("Missing <Root><Group> element.");

		var root = ParseGroup(rootGroupEl, 0);
		_db.SetupLoadedData(new DatabaseData(meta, root));
	}

	// ── Meta ─────────────────────────────────────────────────────────────────

	private Metadata ParseMeta(XElement? el) {
		if (el == null) return new Metadata();
		return new Metadata {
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
			MasterKeyChangeRec = ParseInt(el.Element("MasterKeyChangeRec")?.Value, 0),
			MasterKeyChangeForce = ParseInt(el.Element("MasterKeyChangeForce")?.Value, 0),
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
			CustomData        = ParseCustomData(el.Element("CustomData")),
			DeletedObjects    = ParseDeletedObjects(el.Element("DeletedObjects")),
		};
	}

	private List<DeletedObject> ParseDeletedObjects(XElement? el) {
		var result = new List<DeletedObject>();
		if (el == null) return result;
		foreach (var item in el.Elements("Object")) {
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

	private Dictionary<string, string> ParseCustomData(XElement? el) {
		var data = new Dictionary<string, string>(StringComparer.Ordinal);
		if (el == null) return data;
		foreach (var item in el.Elements("Item")) {
			string? key = item.Element("Key")?.Value;
			string? value = item.Element("Value")?.Value;
			if (key == null || value == null || !data.TryAdd(key, value))
				throw new InvalidDataException("Invalid KeePass metadata CustomData.");
		}
		return data;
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
				if (idAttr == null || !int.TryParse(idAttr.Value, out int id)) continue;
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
			var key   = strEl.Element("Key")?.Value ?? "";
			var valEl = strEl.Element("Value");
			if (valEl == null) continue;

			bool isProtected = valEl.Attribute("Protected")?.Value
				.Equals("True", StringComparison.OrdinalIgnoreCase) ?? false;

			string value;
			if (isProtected) {
				byte[] cipher = Convert.FromBase64String(valEl.Value);
				try {
					byte[] plain = _ps.Process(cipher);
					try { value = Encoding.UTF8.GetString(plain); }
					finally { CryptographicOperations.ZeroMemory(plain); }
				} finally { CryptographicOperations.ZeroMemory(cipher); }
			} else {
				value = valEl.Value;
			}

			entry.Strings[key] = new EntryString { Value = value, Protected = isProtected };
		}
		ParseCustomData(el.Element("CustomData"), entry.CustomData);

		// Binaries — resolve pool index from <Value Ref="N"/>
		foreach (var binEl in el.Elements("Binary")) {
			var key    = binEl.Element("Key")?.Value ?? "";
			var valEl  = binEl.Element("Value");
			if (valEl == null) continue;

			var refAttr = valEl.Attribute("Ref");
			if (refAttr == null || !int.TryParse(refAttr.Value, out int idx)) continue;
			if (idx < 0 || idx >= _pool.Count) continue;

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
			byte[] bytes   = Convert.FromBase64String(value);
			long   seconds = BinaryPrimitives.ReadInt64LittleEndian(bytes);
			return KdbxV4Epoch.AddSeconds(seconds);
		}
		return DateTime.Parse(value, null, DateTimeStyles.RoundtripKind);
	}

	private static Guid ParseUuid(string? value) {
		if (string.IsNullOrEmpty(value)) return Guid.Empty;
		try {
			return new Guid(Convert.FromBase64String(value));
		} catch {
			return Guid.Empty;
		}
	}

	private static bool ParseBool(string? value, bool defaultValue) {
		if (string.IsNullOrEmpty(value)) return defaultValue;
		return value.Equals("True", StringComparison.OrdinalIgnoreCase);
	}

	private static bool? ParseBoolNullable(string? value) {
		if (string.IsNullOrEmpty(value)) return null;
		return value.Equals("True", StringComparison.OrdinalIgnoreCase);
	}

	private static int ParseInt(string? value, int defaultValue) =>
		int.TryParse(value, out int n) ? n : defaultValue;

	private static int ParseMaintenanceHistoryDays(XElement? element) {
		if (element == null) return 365;
		if (!int.TryParse(element.Value, out int value))
			throw new InvalidDataException("KDBX MaintenanceHistoryDays is not a valid integer.");
		return value;
	}

	private static long ParseLong(string? value, long defaultValue) =>
		long.TryParse(value, out long n) ? n : defaultValue;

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
