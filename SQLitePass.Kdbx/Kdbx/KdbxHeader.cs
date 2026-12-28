using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DgNet.Keepass;

public class KdbxHeader : IHeader, IDisposable {
	private const int MaxHeaderFieldBytes = 16 * 1024 * 1024;

	public static readonly Signature ValidSignature = new(0x9AA2D903, 0xB54BFB67);

	private enum FieldId : byte {
		EndOfHeader         = 0x00,
		Comment             = 0x01,
		CipherId            = 0x02,
		CompressionFlags    = 0x03,
		MasterSeed          = 0x04,
		TransformSeed       = 0x05,
		TransformRounds     = 0x06,
		EncryptionIV        = 0x07,
		ProtectedStreamKey  = 0x08,
		StreamStartBytes    = 0x09,
		InnerRandomStreamId = 0x0A,
		KdfParameters       = 0x0B,
		PublicCustomData    = 0x0C,
	}

	public Signature Signature  { get; private set; } = new();
	public Version   Version    { get; private set; } = new();
	public bool      IsVersion4 => Version.Major == 4;

	public Guid   CipherId     { get; private set; }
	public bool   IsCompressed { get; private set; }
	/// <summary>Optional KDBX outer-header comment, preserved opaquely by the boundary.</summary>
	public string? Comment      { get; set; }
	public byte[] MasterSeed   { get; private set; } = [];
	public byte[] EncryptionIV { get; private set; } = [];

	// KDBX 3.x fields (also used by AES-KDF in 4.x via KdfParameters)
	public byte[]? TransformSeed   { get; private set; }
	public ulong   TransformRounds { get; private set; }

	// KDBX 3.x inner stream (replaced by inner header in 4.x)
	public byte[]?                  ProtectedStreamKey  { get; private set; }
	public byte[]?                  StreamStartBytes    { get; private set; }
	public ProtectedStreamAlgorithm InnerRandomStreamId { get; private set; }

	// KDBX 4.x
	public VariantMap? KdfParameters { get; private set; }
	/// <summary>Raw KDBX 4 PublicCustomData VariantMap bytes, preserved opaquely by the boundary.</summary>
	public byte[]? PublicCustomData { get; set; }

	private KdbxHeader() { }

	// ── Factories ─────────────────────────────────────────────────────────────

	internal static KdbxHeader CreateNewV3(CipherAlgorithm cipher, ProtectedStreamAlgorithm algo, ulong rounds, bool compress) {
		var h = new KdbxHeader();
		h.Signature           = ValidSignature;
		h.Version             = new(3, 1);
		h.CipherId            = SymmetricCipher.UuidFromAlgorithm(cipher);
		h.IsCompressed        = compress;
		h.MasterSeed          = RandomBytes(32);
		h.EncryptionIV        = RandomBytes(ProtectedStream.GetIvSize(cipher));
		h.TransformSeed       = RandomBytes(32);
		h.TransformRounds     = rounds;
		h.StreamStartBytes    = RandomBytes(32);
		h.InnerRandomStreamId = algo;
		h.ProtectedStreamKey  = RandomBytes(32);
		return h;
	}

	internal static KdbxHeader CreateNewV4(CipherAlgorithm cipher, IKdf? kdf, bool compress, ushort minorVersion = 1) {
		var h = new KdbxHeader();
		h.Signature    = ValidSignature;
		h.Version      = new(4, minorVersion);
		h.CipherId     = SymmetricCipher.UuidFromAlgorithm(cipher);
		h.IsCompressed = compress;
		h.MasterSeed   = RandomBytes(32);
		h.EncryptionIV = RandomBytes(ProtectedStream.GetIvSize(cipher));
		h.KdfParameters = kdf?.Parameters() ?? new VariantMap(new Dictionary<string, object> {
			["$UUID"] = GuidRfc4122.ToBytes(Argon2Kdf.Argon2idUuid),
			["S"]     = RandomBytes(32),
			["P"]     = (uint)2,
			["M"]     = (ulong)(64 * 1024 * 1024), // 64 MiB stored as bytes (KDBX convention)
			["I"]     = (ulong)2,
			["V"]     = (uint)0x13,
		});
		return h;
	}

	public static KdbxHeader CreateNew(
		bool v4 = true,
		CipherAlgorithm cipher = CipherAlgorithm.ChaCha20,
		bool compress = true,
		ProtectedStreamAlgorithm innerAlgo = ProtectedStreamAlgorithm.ChaCha20) {

		return v4
			? CreateNewV4(cipher, kdf: null, compress)
			: CreateNewV3(cipher, innerAlgo, rounds: 6000, compress);
	}

	// ── Deserialization ───────────────────────────────────────────────────────

	public static KdbxHeader Read(BinaryReader reader) {
		var h = new KdbxHeader();

		h.Signature = Signature.Read(reader);
		if (h.Signature != ValidSignature)
			throw new FormatException("Invalid KDBX file signatures.");

		h.Version = Version.Read(reader);
		if (h.Version.Major is not (3 or 4) || h.Version.Minor > 1)
			throw new NotSupportedException($"Unsupported KDBX version: {h.Version}");

		bool v4 = h.Version.Major == 4;
		var seen = new HashSet<FieldId>();

		try { while (true) {
			var fieldId = (FieldId)reader.ReadByte();
			if (!Enum.IsDefined(typeof(FieldId), fieldId) || !seen.Add(fieldId) ||
				(v4 && fieldId is FieldId.TransformSeed or FieldId.TransformRounds or FieldId.ProtectedStreamKey or FieldId.StreamStartBytes or FieldId.InnerRandomStreamId) ||
				(!v4 && fieldId is FieldId.KdfParameters or FieldId.PublicCustomData))
				throw new InvalidDataException("Unknown, duplicate or incompatible KDBX header field.");
			uint encodedLength = v4 ? reader.ReadUInt32() : reader.ReadUInt16();
			if (encodedLength > MaxHeaderFieldBytes ||
				(reader.BaseStream.CanSeek && encodedLength > reader.BaseStream.Length - reader.BaseStream.Position))
				throw new InvalidDataException("KDBX header field length is invalid or exceeds the supported limit.");
			int length = (int)encodedLength;
			int expected = fieldId switch {
				FieldId.CipherId => 16, FieldId.CompressionFlags => 4, FieldId.MasterSeed => 32,
				FieldId.TransformSeed => 32, FieldId.TransformRounds => 8, FieldId.StreamStartBytes => 32,
				FieldId.InnerRandomStreamId => 4, _ => -1
			};
			if ((expected >= 0 && length != expected) ||
				(fieldId == FieldId.EndOfHeader && length is not (0 or 4)) ||
				(fieldId == FieldId.EncryptionIV && length is not (12 or 16)) ||
				(fieldId == FieldId.ProtectedStreamKey && length is not (32 or 64)))
				throw new InvalidDataException("Invalid KDBX header field size.");
			byte[] data = reader.ReadBytes(length);
			if (data.Length != length) {
				CryptographicOperations.ZeroMemory(data);
				throw new EndOfStreamException("Unexpected end of KDBX header field.");
			}

			bool retained = false;
			try { switch (fieldId) {
				case FieldId.EndOfHeader:
					if (data.Length != 0 && !data.AsSpan().SequenceEqual(new byte[] { 13, 10, 13, 10 }))
						throw new InvalidDataException("Invalid KDBX header terminator.");
					FieldId[] required = v4
						? [FieldId.CipherId, FieldId.CompressionFlags, FieldId.MasterSeed, FieldId.EncryptionIV, FieldId.KdfParameters]
						: [FieldId.CipherId, FieldId.CompressionFlags, FieldId.MasterSeed, FieldId.TransformSeed,
						   FieldId.TransformRounds, FieldId.EncryptionIV, FieldId.ProtectedStreamKey, FieldId.StreamStartBytes, FieldId.InnerRandomStreamId];
					foreach (var id in required)
						if (!seen.Contains(id)) throw new InvalidDataException("Missing required KDBX header field.");
					var cipher = SymmetricCipher.FromUuid(h.CipherId);
					if (h.EncryptionIV.Length != ProtectedStream.GetIvSize(cipher))
						throw new InvalidDataException("Invalid KDBX cipher IV length.");
					if (!v4 && h.InnerRandomStreamId is not (ProtectedStreamAlgorithm.Salsa20 or ProtectedStreamAlgorithm.ChaCha20))
						throw new NotSupportedException("Unsupported KDBX protected stream.");
					return h;
				case FieldId.Comment:
					h.Comment = new UTF8Encoding(false, true).GetString(data);
					break;
				case FieldId.CipherId:            h.CipherId            = GuidRfc4122.FromBytes(data); break;
				case FieldId.CompressionFlags:
					uint compression = BinaryPrimitives.ReadUInt32LittleEndian(data);
					if (compression > 1) throw new InvalidDataException("Unknown KDBX compression flag.");
					h.IsCompressed = compression == 1;
					break;
				case FieldId.MasterSeed:
					CryptographicOperations.ZeroMemory(h.MasterSeed);
					h.MasterSeed = data;
					retained = true;
					break;
				case FieldId.TransformSeed:
					if (h.TransformSeed != null) CryptographicOperations.ZeroMemory(h.TransformSeed);
					h.TransformSeed = data;
					retained = true;
					break;
				case FieldId.TransformRounds:     h.TransformRounds     = BinaryPrimitives.ReadUInt64LittleEndian(data); break;
				case FieldId.EncryptionIV:
					CryptographicOperations.ZeroMemory(h.EncryptionIV);
					h.EncryptionIV = data;
					retained = true;
					break;
				case FieldId.ProtectedStreamKey:
					if (h.ProtectedStreamKey != null) CryptographicOperations.ZeroMemory(h.ProtectedStreamKey);
					h.ProtectedStreamKey = data;
					retained = true;
					break;
				case FieldId.StreamStartBytes:
					if (h.StreamStartBytes != null) CryptographicOperations.ZeroMemory(h.StreamStartBytes);
					h.StreamStartBytes = data;
					retained = true;
					break;
				case FieldId.InnerRandomStreamId: h.InnerRandomStreamId = (ProtectedStreamAlgorithm)BinaryPrimitives.ReadUInt32LittleEndian(data); break;
				case FieldId.KdfParameters:
					h.KdfParameters?.ZeroizeByteArrays();
					h.KdfParameters = VariantMap.Read(data);
					break;
				case FieldId.PublicCustomData:
					if (!v4) throw new InvalidDataException("PublicCustomData is only valid in KDBX 4.x headers.");
					var publicMap = VariantMap.Read(data);
					publicMap.ZeroizeByteArrays();
					if (h.PublicCustomData != null) CryptographicOperations.ZeroMemory(h.PublicCustomData);
					h.PublicCustomData = data;
					retained = true;
					break;
			}
			} finally { if (!retained) CryptographicOperations.ZeroMemory(data); }
		} } catch { h.ZeroizeSensitiveData(); throw; }
	}

	// ── IHeader ───────────────────────────────────────────────────────────────

	public IKdf CreateKdf() {
		if (!IsVersion4) {
			if (TransformSeed == null)
				throw new InvalidOperationException("TransformSeed missing from header.");
			if (TransformSeed.Length != 32 || TransformRounds is < 1 or > 20_000_000)
				throw new InvalidDataException("Unsafe KDBX AES-KDF parameters.");
			return new AesKdf((byte[])TransformSeed.Clone(), TransformRounds);
		}

		if (KdfParameters == null || !KdfParameters.TryGetValue("$UUID", out var uuidBytes))
			throw new InvalidOperationException("KdfParameters missing or has no $UUID.");

		if (uuidBytes is not byte[] { Length: 16 } uuid)
			throw new InvalidDataException("Invalid KDBX KDF identifier.");
		var kdfId = GuidRfc4122.FromBytes(uuid);

		if (kdfId == Argon2Kdf.Argon2dUuid || kdfId == Argon2Kdf.Argon2idUuid) {
			foreach (string key in KdfParameters.Keys)
				if (key is not ("$UUID" or "S" or "P" or "M" or "I" or "V"))
					throw new NotSupportedException("Unsupported Argon2 KDF parameter.");
			if (!KdfParameters.TryGetValue("S", out var s) || s is not byte[] saltBytes ||
				!KdfParameters.TryGetValue("P", out var p) || p is not uint parallel ||
				!KdfParameters.TryGetValue("M", out var m) || m is not ulong memory ||
				!KdfParameters.TryGetValue("I", out var i) || i is not ulong roundsCount ||
				!KdfParameters.TryGetValue("V", out var v) || v is not uint version || version is not (0x10u or 0x13u) ||
				parallel > int.MaxValue || memory % 1024 != 0 || memory / 1024 > int.MaxValue || roundsCount > int.MaxValue ||
				KdfParameters.TryGetValue("K", out _) || KdfParameters.TryGetValue("A", out _))
				throw new NotSupportedException("Unsupported or invalid Argon2 KDF parameters.");
			if (saltBytes.Length is < 8 or > 1024 || parallel is < 1 or > 16 ||
				memory / 1024 < Math.Max(8u, parallel * 8) || memory / 1024 > 512 * 1024 ||
				roundsCount is < 1 or > 10)
				throw new InvalidDataException("Unsafe KDBX Argon2 parameters.");
			var salt = saltBytes.ToArray();
			var parallelism = (int)parallel;
			var memoryKib = (int)(memory / 1024);
			var iterations = (int)roundsCount;
			var type        = kdfId == Argon2Kdf.Argon2idUuid ? Argon2Type.Id : Argon2Type.D;
			return new Argon2Kdf(salt, parallelism, memoryKib, iterations, type, (Argon2Version)version);
		}

		if (kdfId == AesKdf.Uuid) {
			foreach (string key in KdfParameters.Keys)
				if (key is not ("$UUID" or "S" or "R"))
					throw new NotSupportedException("Unsupported AES-KDF parameter.");
			if (!KdfParameters.TryGetValue("S", out var s) || s is not byte[] { Length: 32 } seedBytes ||
				!KdfParameters.TryGetValue("R", out var r) || r is not ulong rounds)
				throw new InvalidDataException("Invalid AES-KDF parameters.");
			if (rounds is < 1 or > 20_000_000)
				throw new InvalidDataException("Unsafe KDBX AES-KDF parameters.");
			var seed = seedBytes.ToArray();
			return new AesKdf(seed, rounds);
		}

		throw new NotSupportedException($"Unknown KDF UUID: {kdfId}");
	}

	internal void ZeroizeSensitiveData() {
		CryptographicOperations.ZeroMemory(MasterSeed);
		CryptographicOperations.ZeroMemory(EncryptionIV);
		if (PublicCustomData != null) CryptographicOperations.ZeroMemory(PublicCustomData);
		if (TransformSeed != null) CryptographicOperations.ZeroMemory(TransformSeed);
		if (ProtectedStreamKey != null) CryptographicOperations.ZeroMemory(ProtectedStreamKey);
		if (StreamStartBytes != null) CryptographicOperations.ZeroMemory(StreamStartBytes);
		KdfParameters?.ZeroizeByteArrays();
	}

	public void Dispose() => ZeroizeSensitiveData();

	public SymmetricCipher CreateCipher(byte[] key)
		=> new SymmetricCipher(SymmetricCipher.FromUuid(CipherId), key, EncryptionIV);

	public ProtectedStreamAlgorithm InnerStreamAlgorithm
		=> IsVersion4 ? ProtectedStreamAlgorithm.ChaCha20 : InnerRandomStreamId;

	// Updates the V3 outer-header inner-stream fields to match the ProtectedStream
	// that will be used for the XML payload. Must be called before Write() when
	// reusing an existing header with a freshly generated ProtectedStream.
	public void SetInnerStream(ProtectedStreamAlgorithm algorithm, byte[] key) {
		InnerRandomStreamId = algorithm;
		ProtectedStreamKey  = key;
	}

	// ── Serialization ─────────────────────────────────────────────────────────

	public void Write(BinaryWriter writer) {
		bool v4 = IsVersion4;

		this.Signature.Write(writer);
		this.Version.Write(writer);

		WriteField(writer, FieldId.CipherId,         GuidRfc4122.ToBytes(CipherId),        v4);
		WriteField(writer, FieldId.CompressionFlags, GetUInt32LE(IsCompressed ? 1u : 0u), v4);
		WriteField(writer, FieldId.MasterSeed,       MasterSeed,                           v4);
		if (Comment is { Length: > 0 })
			WriteField(writer, FieldId.Comment, new UTF8Encoding(false, true).GetBytes(Comment), v4);

		if (!v4) {
			WriteField(writer, FieldId.TransformSeed,       TransformSeed!,                          v4);
			WriteField(writer, FieldId.TransformRounds,     GetUInt64LE(TransformRounds),            v4);
			WriteField(writer, FieldId.EncryptionIV,        EncryptionIV,                            v4);
			WriteField(writer, FieldId.ProtectedStreamKey,  ProtectedStreamKey!,                     v4);
			WriteField(writer, FieldId.StreamStartBytes,    StreamStartBytes!,                       v4);
			WriteField(writer, FieldId.InnerRandomStreamId, GetUInt32LE((uint)InnerRandomStreamId),  v4);
		} else {
			WriteField(writer, FieldId.EncryptionIV,  EncryptionIV,               v4);
			WriteField(writer, FieldId.KdfParameters, KdfParameters!.Serialize(), v4);
			if (PublicCustomData is { Length: > 0 }) {
				var publicMap = VariantMap.Read(PublicCustomData);
				publicMap.ZeroizeByteArrays();
				WriteField(writer, FieldId.PublicCustomData, PublicCustomData, v4);
			}
		}

		WriteField(writer, FieldId.EndOfHeader, [13, 10, 13, 10], v4);
	}

	public void Write(Stream stream) {
		using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
		Write(writer);
	}

	public string Dump() {
		var sb = new StringBuilder();
		sb.AppendLine($"Signature     : {Signature.Sign1:X8} {Signature.Sign2:X8}");
		sb.AppendLine($"Version       : {Version} ({(IsVersion4 ? "KDBX 4.x" : "KDBX 3.x")})");
		sb.AppendLine($"CipherId      : {CipherId}");
		sb.AppendLine($"IsCompressed  : {IsCompressed}");
		sb.AppendLine($"MasterSeed    : {Hex(MasterSeed)}");
		sb.AppendLine($"EncryptionIV  : {Hex(EncryptionIV)}");
		if (!IsVersion4) {
			sb.AppendLine($"TransformSeed : {Hex(TransformSeed)}");
			sb.AppendLine($"Rounds        : {TransformRounds}");
			sb.AppendLine($"StreamStartB  : {Hex(StreamStartBytes)}");
			sb.AppendLine($"InnerStreamId : {InnerRandomStreamId}");
			sb.AppendLine($"InnerStreamKey: {Hex(ProtectedStreamKey)}");
		} else if (KdfParameters != null) {
			sb.AppendLine("KdfParameters :");
			sb.Append(KdfParameters.Dump());
		}
		return sb.ToString();

		static string Hex(byte[]? b) => b == null ? "(null)" : BitConverter.ToString(b);
	}

	// ── Private helpers ───────────────────────────────────────────────────────

	private static void WriteField(BinaryWriter w, FieldId id, byte[] data, bool v4) {
		w.Write((byte)id);
		if (v4) w.Write((uint)data.Length);
		else    w.Write((ushort)data.Length);
		w.Write(data);
	}

	private static byte[] GetUInt32LE(uint value) {
		var b = new byte[4];
		BinaryPrimitives.WriteUInt32LittleEndian(b, value);
		return b;
	}

	private static byte[] GetUInt64LE(ulong value) {
		var b = new byte[8];
		BinaryPrimitives.WriteUInt64LittleEndian(b, value);
		return b;
	}

	private static byte[] RandomBytes(int count) {
		var b = new byte[count];
		RandomNumberGenerator.Fill(b);
		return b;
	}
}
