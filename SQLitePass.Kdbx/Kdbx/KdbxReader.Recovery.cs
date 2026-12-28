using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DgNet.Keepass;

public partial class KdbxReader {
	private static byte[] DecryptTwofishPrefix(byte[] ciphertext, byte[] key, byte[] iv) {
		int length = ciphertext.Length & ~15;
		if (length < 16) throw new InvalidDataException("No complete Twofish blocks to recover.");
		var result = new byte[length];
		try {
			var cipher = new Org.BouncyCastle.Crypto.Modes.CbcBlockCipher(new Org.BouncyCastle.Crypto.Engines.TwofishEngine());
			cipher.Init(false, new Org.BouncyCastle.Crypto.Parameters.ParametersWithIV(
				new Org.BouncyCastle.Crypto.Parameters.KeyParameter(key), iv));
			for (int offset = 0; offset < length; offset += 16) cipher.ProcessBlock(ciphertext, offset, result, offset);
			return result;
		} catch { CryptographicOperations.ZeroMemory(result); throw; }
	}

	private static MemoryStream XmlStream(string xml) {
		byte[] bytes = Encoding.UTF8.GetBytes(xml);
		try { var stream = new MemoryStream(); stream.Write(bytes); stream.Position = 0; return stream; }
		finally { CryptographicOperations.ZeroMemory(bytes); }
	}

	private static void CopyRecovered(Stream source, MemoryStream target) {
		byte[] buffer = new byte[4096];
		try {
			while (true) {
				int count;
				try { count = source.Read(buffer, 0, buffer.Length); }
				catch (Exception ex) when (ex is CryptographicException or InvalidDataException or EndOfStreamException or Org.BouncyCastle.Crypto.InvalidCipherTextException) { break; }
				if (count == 0) break;
				if (target.Length > MaxPlaintextBytes - count) throw new InvalidDataException("Recovered KDBX exceeds the supported limit.");
				target.Write(buffer, 0, count);
			}
		} finally { CryptographicOperations.ZeroMemory(buffer); }
	}

	// Keep only complete entries from a verified prefix. Closing tags contain no protected values.
	private static MemoryStream RebuildRecoveredXml(MemoryStream plain) {
		int start = checked((int)plain.Position);
		int length = checked((int)plain.Length - start);
		var bytes = plain.GetBuffer().AsSpan(start, length);
		var decoder = new UTF8Encoding(false, true).GetDecoder();
		char[] chars = new char[bytes.Length];
		try {
			decoder.Convert(bytes, chars, false, out _, out int used, out _);
			string xml = new string(chars, 0, used).TrimStart('\uFEFF');
			var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
				MaxCharactersInDocument = MaxPlaintextBytes };
			try {
				using var full = XmlReader.Create(new StringReader(xml), settings);
				while (full.Read()) { }
				return XmlStream(xml);
			} catch (XmlException) { }
			var starts = new System.Collections.Generic.List<int> { 0 };
			for (int i = 0; i < xml.Length; i++) if (xml[i] == '\n') starts.Add(i + 1);
			var names = new System.Collections.Generic.List<string>();
			int prefixEnd = -1; string? suffix = null;
			try {
				using var reader = XmlReader.Create(new StringReader(xml), settings);
				var info = (IXmlLineInfo)reader;
				while (reader.Read()) {
					if (reader.NodeType == XmlNodeType.Element) {
						if (reader.Depth > 128) throw new InvalidDataException("KDBX XML is too deep.");
						while (names.Count > reader.Depth) names.RemoveAt(names.Count - 1);
						if (!reader.IsEmptyElement) names.Add(reader.Name);
					} else if (reader.NodeType == XmlNodeType.EndElement) {
						if (reader.Name == "Entry" && reader.Depth >= 3 && names.Count > reader.Depth &&
							names[reader.Depth - 1] == "Group" && !names.Contains("History") && info.HasLineInfo()) {
							int pos = starts[info.LineNumber - 1] + info.LinePosition - 1;
							int tag = xml.LastIndexOf("</", Math.Min(pos, xml.Length - 1), StringComparison.Ordinal);
							if (tag >= 0 && pos - tag <= 3 && xml.AsSpan(tag).StartsWith("</Entry", StringComparison.Ordinal)) {
								int end = xml.IndexOf('>', tag);
								if (end >= 0) {
									var sb = new StringBuilder();
									for (int j = reader.Depth - 1; j >= 0; j--) sb.Append("</").Append(names[j]).Append('>');
									prefixEnd = end + 1; suffix = sb.ToString();
								}
							}
						}
						while (names.Count > reader.Depth) names.RemoveAt(names.Count - 1);
					}
				}
			} catch (XmlException) { }
			if (prefixEnd < 0 || suffix == null) throw new InvalidDataException("No complete KDBX entries exist in the verified prefix.");
			return XmlStream(xml[..prefixEnd] + suffix);
		} finally { Array.Clear(chars); }
	}
}
