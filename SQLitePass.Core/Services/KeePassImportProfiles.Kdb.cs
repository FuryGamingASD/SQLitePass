using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DgNet.Keepass;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    internal static (List<PwEntry> Entries, List<VaultImportGroup> Groups, bool SettingsNotApplied) ImportKdb(
        byte[] file, string password, string? keyFile, Guid destination, CancellationToken token)
    {
        var entries = new List<PwEntry>(); var groups = new List<VaultImportGroup>();
        bool settingsNotApplied = false;
        byte[]? passBytes = null, passHash = null, fileHash = null, raw = null, transformed = null, key = null, plain = null, headerHash = null;
        static uint U32(ReadOnlySpan<byte> b) => b.Length == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(b) : throw new InvalidDataException("Intero KDB non valido.");
        static ushort U16(ReadOnlySpan<byte> b) => b.Length == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(b) : throw new InvalidDataException("Intero KDB non valido.");
        static string String(byte[] b)
        {
            if (b.Length == 0 || b[^1] != 0 || b.AsSpan(0, b.Length - 1).Contains((byte)0))
                throw new InvalidDataException("Stringa KDB non valida.");
            try { string s = new UTF8Encoding(false, true).GetString(b, 0, b.Length - 1); Validate(s); return s; }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("UTF-8 KDB non valido.", ex); }
        }
        static DateTime Time(byte[] b)
        {
            if (b.Length != 5) throw new InvalidDataException("Data KDB non valida.");
            try
            {
                return new DateTime((b[0] << 6) | (b[1] >> 2), ((b[1] & 3) << 2) | (b[2] >> 6),
                    (b[2] >> 1) & 31, ((b[2] & 1) << 4) | (b[3] >> 4), ((b[3] & 15) << 2) | (b[4] >> 6),
                    b[4] & 63, DateTimeKind.Local).ToUniversalTime();
            }
            catch (ArgumentOutOfRangeException ex) { throw new InvalidDataException("Data KDB non valida.", ex); }
        }
        try
        {
            if (file.Length < 140 || U32(file.AsSpan(0, 4)) != 0x9AA2D903 || U32(file.AsSpan(4, 4)) != 0xB54BFB65 ||
                (U32(file.AsSpan(12, 4)) & 0xFFFF0000) != 0x00030000)
                throw new InvalidDataException("Intestazione KeePass KDB non valida.");
            uint flags = U32(file.AsSpan(8, 4)), groupCount = U32(file.AsSpan(48, 4)),
                entryCount = U32(file.AsSpan(52, 4)), rounds = U32(file.AsSpan(120, 4));
            if (flags is not (3 or 9) || groupCount is 0 or > 10000 || entryCount > 100000 || rounds is 0 or > 20_000_000)
                throw new InvalidDataException("Algoritmo o limiti KDB non supportati.");
            token.ThrowIfCancellationRequested();
            var encoding = LegacyWindowsEncoding();
            if (password.Length > 0 || string.IsNullOrEmpty(keyFile))
            { passBytes = encoding.GetBytes(password); passHash = SHA256.HashData(passBytes); }
            if (!string.IsNullOrEmpty(keyFile))
            {
                using var input = new FileStream(keyFile, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length > 32 * 1024 * 1024) throw new InvalidDataException("File chiave KDB troppo grande.");
                byte[] contents = new byte[(int)input.Length];
                try { input.ReadExactly(contents); fileHash = CompositeKey.ReadKeyFile(contents); }
                finally { CryptographicOperations.ZeroMemory(contents); }
            }
            if (passHash != null && fileHash != null)
            {
                byte[] both = [.. passHash, .. fileHash];
                try { raw = SHA256.HashData(both); } finally { CryptographicOperations.ZeroMemory(both); }
            }
            else raw = (passHash ?? fileHash)!.ToArray();
            using (var kdf = new AesKdf(file.AsSpan(88, 32).ToArray(), rounds)) transformed = kdf.Transform(raw);
            byte[] salted = [.. file.AsSpan(16, 16), .. transformed];
            try { key = SHA256.HashData(salted); } finally { CryptographicOperations.ZeroMemory(salted); }
            using (var cipher = new SymmetricCipher(flags == 3 ? CipherAlgorithm.Aes256Cbc : CipherAlgorithm.Twofish256Cbc,
                key, file.AsSpan(32, 16).ToArray()))
            using (var ciphertext = new MemoryStream(file, 124, file.Length - 124, writable: false))
            using (var decrypt = cipher.CreateDecryptingStream(ciphertext))
            using (var output = new MemoryStream())
            {
                try { decrypt.CopyTo(output); plain = output.ToArray(); }
                catch (Exception ex) when (ex is CryptographicException or Org.BouncyCastle.Crypto.InvalidCipherTextException)
                { throw new CryptographicException("Password/file chiave KDB errati o file danneggiato.", ex); }
                finally { if (output.TryGetBuffer(out var buffer)) CryptographicOperations.ZeroMemory(buffer.AsSpan()); }
            }
            byte[] digest = SHA256.HashData(plain);
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(digest, file.AsSpan(56, 32)))
                    throw new CryptographicException("Integrità KDB non valida.");
            }
            finally { CryptographicOperations.ZeroMemory(digest); }
            byte[] header = [.. file.AsSpan(0, 56), .. file.AsSpan(88, 36)];
            try { headerHash = SHA256.HashData(header); } finally { CryptographicOperations.ZeroMemory(header); }
            using var source = new MemoryStream(plain, writable: false); using var reader = new BinaryReader(source);
            Dictionary<ushort, byte[]> Fields()
            {
                var fields = new Dictionary<ushort, byte[]>();
                try
                {
                    for (int n = 0; n < 128; n++)
                    {
                        token.ThrowIfCancellationRequested();
                        ushort type = reader.ReadUInt16(); int size = reader.ReadInt32();
                        if (size < 0 || size > 20 * 1024 * 1024 || size > source.Length - source.Position)
                            throw new InvalidDataException("Campo KDB troppo grande o incompleto.");
                        byte[] value = reader.ReadBytes(size);
                        if (!fields.TryAdd(type, value)) { CryptographicOperations.ZeroMemory(value); throw new InvalidDataException("Campo KDB duplicato."); }
                        if (type == 0xFFFF)
                        {
                            if (size != 0) throw new InvalidDataException("Terminatore KDB non valido.");
                            if (fields.TryGetValue(0, out var extension) && extension.Length > 0)
                            {
                                using var extStream = new MemoryStream(extension, writable: false); using var ext = new BinaryReader(extStream);
                                bool end = false;
                                while (extStream.Position < extStream.Length)
                                {
                                    ushort t = ext.ReadUInt16(); int l = ext.ReadInt32();
                                    if (l < 0 || l > extStream.Length - extStream.Position) throw new InvalidDataException("Estensione KDB non valida.");
                                    byte[] v = ext.ReadBytes(l);
                                    try { if (t == 1 && (l != 32 || !CryptographicOperations.FixedTimeEquals(v, headerHash))) throw new InvalidDataException("Intestazione KDB alterata."); }
                                    finally { CryptographicOperations.ZeroMemory(v); }
                                    if (t == 0xFFFF) { end = true; break; }
                                }
                                if (!end || extStream.Position != extStream.Length) throw new InvalidDataException("Estensione KDB incompleta.");
                            }
                            return fields;
                        }
                    }
                    throw new InvalidDataException("Troppi campi KDB.");
                }
                catch { foreach (var b in fields.Values) CryptographicOperations.ZeroMemory(b); throw; }
            }
            var paths = new Dictionary<uint, string[]>(); var levels = new List<string[]>();
            for (uint i = 0; i < groupCount; i++)
            {
                var f = Fields();
                try
                {
                    if (!f.TryGetValue(1, out var id) || !f.TryGetValue(2, out var name) || !f.TryGetValue(8, out var level))
                        throw new InvalidDataException("Gruppo KDB incompleto.");
                    uint identifier = U32(id); ushort depth = U16(level); string title = String(name);
                    if (depth > 63 || depth > levels.Count || title.Length is 0 or > 512 || title.Any(char.IsControl))
                        throw new InvalidDataException("Gerarchia KDB non valida.");
                    while (levels.Count > depth) levels.RemoveAt(levels.Count - 1);
                    string[] path = depth == 0 ? [title] : [.. levels[depth - 1], title];
                    if (!paths.TryAdd(identifier, path)) throw new InvalidDataException("Gruppo KDB duplicato.");
                    levels.Add(path);
                    int icon = f.TryGetValue(7, out var ic) && U32(ic) < 69 ? (int)U32(ic) : 0;
                    DateTime? GroupTime(ushort field) => f.TryGetValue(field, out var value) ? Time(value) : null;
                    DateTime? expiry = GroupTime(6);
                    groups.Add(new VaultImportGroup(path, CreatedAt: GroupTime(3), UpdatedAt: GroupTime(4),
                        IconIndex: icon, IsExpanded: !f.TryGetValue(9, out var flagsValue) || (U32(flagsValue) & 1) != 0,
                        LastAccessAt: GroupTime(5), ExpiryDate: expiry?.Year < 2999 ? expiry : null));
                }
                finally { foreach (var b in f.Values) CryptographicOperations.ZeroMemory(b); }
            }
            for (uint i = 0; i < entryCount; i++)
            {
                var f = Fields();
                try
                {
                    if (!f.TryGetValue(2, out var group) || !paths.TryGetValue(U32(group), out var path))
                        throw new InvalidDataException("Gruppo della voce KDB mancante.");
                    var e = NewEntry(destination, path); entries.Add(e); CheckCount(entries.Count);
                    if (f.TryGetValue(1, out var uuid) && uuid.Length == 16) e.KeePassUuid = new Guid(uuid, bigEndian: true);
                    if (f.TryGetValue(3, out var icon) && U32(icon) < 69) e.IconIndex = (int)U32(icon);
                    foreach (var (id, name) in new (ushort, string)[] { (4,"Title"), (5,"Url"), (6,"UserName"), (7,"Password"), (8,"Notes") })
                        if (f.TryGetValue(id, out var value)) SetField(e, name, String(value));
                    if (f.ContainsKey(8)) ImportKdbNotesDirectives(e);
					if (f.TryGetValue(9, out var created)) e.CreatedAt = Time(created);
                    if (f.TryGetValue(10, out var updated)) e.UpdatedAt = Time(updated);
                    if (f.TryGetValue(11, out var accessed)) e.LastAccessAt = Time(accessed);
                    if (f.TryGetValue(12, out var expiry) && Time(expiry).Year < 2999) e.ExpiryDate = Time(expiry);
                    if (f.TryGetValue(14, out var binary) && binary.Length > 0)
                    {
                        string name = f.TryGetValue(13, out var bn) ? String(bn) : "File";
                        if (name.Length is 0 or > 256 || name.Any(char.IsControl)) throw new InvalidDataException("Allegato KDB non valido.");
                        e.Attachments.Add(new PwAttachment { EntryId = e.Id, FileName = name, FileSize = binary.Length, Data = binary.ToArray(), IsProtected = true });
                    }
                    if (e.IconIndex == 0 && e.Title == "Meta-Info" && e.UserName == "SYSTEM" && e.Url == "$" &&
                        e.Attachments.Count == 1 && e.Attachments[0].FileName == "bin-stream" &&
                        e.Notes is "Default User Name" or "Database Color")
                    {
                        settingsNotApplied = true;
                        entries.RemoveAt(entries.Count - 1); e.ClearSecrets();
                    }
                }
                finally { foreach (var b in f.Values) CryptographicOperations.ZeroMemory(b); }
            }
            if (source.Position != source.Length) throw new InvalidDataException("Dati KDB aggiuntivi non riconosciuti.");
            return (entries, groups, settingsNotApplied);
        }
        catch (EndOfStreamException ex)
        {
            foreach (var e in entries) e.ClearSecrets(); foreach (var g in groups) { g.ClearNotes(); g.ClearTags(); g.ClearCustomData(); }
            throw new InvalidDataException("File KDB incompleto.", ex);
        }
        catch { foreach (var e in entries) e.ClearSecrets(); foreach (var g in groups) { g.ClearNotes(); g.ClearTags(); g.ClearCustomData(); } throw; }
        finally
        {
            foreach (var b in new[] { passBytes, passHash, fileHash, raw, transformed, key, plain, headerHash })
                if (b != null) CryptographicOperations.ZeroMemory(b);
        }
    }

    private static void ImportKdbNotesDirectives(PwEntry entry)
    {
        string[] lines = entry.Notes.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var remaining = new List<string>();
        var sequences = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var windows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? defaultSequence = null;
        static string ConvertSequence(string value)
        {
            foreach (var (old, current) in new[] { ("{AT}", "@"), ("{PLUS}", "{+}"), ("{PERCENT}", "{%}"),
                ("{CARET}", "{^}"), ("{TILDE}", "{~}"), ("{LEFTBRACE}", "{{}"), ("{RIGHTBRACE}", "{}}"),
                ("{LEFTPAREN}", "{(}"), ("{RIGHTPAREN}", "{)}"), ("(+{END})", "+({END})") })
                value = value.Replace(old, current, StringComparison.OrdinalIgnoreCase);
            return value.Trim();
        }
        foreach (string line in lines)
        {
            int colon = line.IndexOf(':');
            if (colon < 0) { remaining.Add(line); continue; }
            string name = line[..colon].Trim(), value = line[(colon + 1)..].Trim();
            if (name.Equals("Url-Override", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0)
                    entry.OverrideUrl = value;
                else AddCustom(entry, "KDB URL override", value);
            }
            else if (name.StartsWith("Auto-Type-Window", StringComparison.OrdinalIgnoreCase)) windows[name[16..]] = value;
            else if (name.Equals("Auto-Type", StringComparison.OrdinalIgnoreCase)) defaultSequence = value;
            else if (name.StartsWith("Auto-Type-", StringComparison.OrdinalIgnoreCase)) sequences[name[10..]] = value;
            else remaining.Add(line);
        }
        entry.Notes = string.Join("\n", remaining).TrimEnd();
        if (defaultSequence == null && windows.Count == 0 && sequences.Count == 0) return;
        entry.AutoTypeUseKeePassModifiers = entry.AutoTypeUseKeePassEnterAlias = true;
        entry.AutoTypeSequence = ConvertSequence(defaultSequence ?? "");
        foreach (var (index, window) in windows)
            entry.AutoTypeAssociations.Add(new AutoTypeWindowAssociation
            { Window = window, Sequence = ConvertSequence(sequences.GetValueOrDefault(index) ?? "") });
        try { AutoTypeService.ValidateSequence(entry); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentException or OverflowException)
        {
            entry.AutoTypeEnabled = false;
            AddCustom(entry, "KDB disabled Auto-Type", string.Join("\n", lines.Where(l => l.StartsWith("Auto-Type", StringComparison.OrdinalIgnoreCase))));
        }
    }

}
