using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    private static readonly IReadOnlySet<VaultImportFormat> TextFormats = new HashSet<VaultImportFormat>
    {
        VaultImportFormat.EnpassTxt, VaultImportFormat.HandySafeTxt, VaultImportFormat.KasperskyPasswordTxt,
        VaultImportFormat.PinsTxt, VaultImportFormat.PersonalVaultTxt, VaultImportFormat.SecurityTxt,
        VaultImportFormat.VisKeeperTxt, VaultImportFormat.ZdnetPasswordProTxt
    };

    private static void ReadText(string content, VaultImportFormat format, Guid destination,
        List<PwEntry> entries, CancellationToken token)
    {
        string normalized = content.Replace("\r\n", "\n").Replace('\r', '\n');
        PwEntry Add(IReadOnlyList<string> path, string title = "")
        {
            token.ThrowIfCancellationRequested();
            var e = NewEntry(destination, path); entries.Add(e); CheckCount(entries.Count);
            SetField(e, "Title", title); return e;
        }
        void Named(PwEntry e, string key, string value)
        {
            string? mapped = key.Trim().ToLowerInvariant() switch
            {
                "user name" or "username" or "login" or "user" => "UserName",
                "password" or "pass" => "Password", "url" or "website" or "shortcut" or "hyperlink" => "Url",
                "notes" or "note" or "comment" or "comments" => "Notes", "title" or "name" => "Title", _ => null
            };
            if (mapped == null) AddCustom(e, key, value);
            else SetField(e, mapped, value);
        }
        static string[] Group(string name)
        {
            if (name.Length is 0 or > 512 || name.Any(char.IsControl)) throw new InvalidDataException("Gruppo non valido.");
            return [name];
        }
        string[] lines = normalized.Split('\n');
        switch (format)
        {
            case VaultImportFormat.EnpassTxt:
                int sep = lines[0].IndexOf(": ", StringComparison.Ordinal);
                if (sep <= 0) throw new InvalidDataException("Intestazione Enpass non valida.");
                string titleKey = lines[0][..sep].Trim();
                PwEntry? current = null; bool notes = false;
                foreach (string line in lines)
                {
                    token.ThrowIfCancellationRequested();
                    int colon = line.IndexOf(": ", StringComparison.Ordinal);
                    string key = colon < 0 ? "" : line[..colon].Trim();
                    string value = colon < 0 ? line : line[(colon + 2)..].Trim();
                    if (key == titleKey) { current = Add([], value); notes = false; continue; }
                    if (current == null) continue;
                    if (notes || colon < 0) { if (line.Length > 0) SetField(current, "Notes", line); notes = true; }
                    else { Named(current, key, value); notes = key.Equals("notes", StringComparison.OrdinalIgnoreCase) || key.Equals("note", StringComparison.OrdinalIgnoreCase); }
                }
                break;
            case VaultImportFormat.HandySafeTxt:
                string[] path = []; PwEntry? card = null; bool inNotes = false;
                foreach (string line in lines)
                {
                    token.ThrowIfCancellationRequested();
                    if (line.StartsWith("[Category: ", StringComparison.Ordinal) && line.EndsWith(']'))
                    { path = Group(line[11..^1]); card = null; inNotes = false; continue; }
                    if (line.StartsWith("[Card, ", StringComparison.Ordinal) && line.EndsWith(']'))
                    { card = Add(path); inNotes = false; continue; }
                    if (card == null) { if (line.Trim().Length != 0) throw new InvalidDataException("Carta Handy Safe mancante."); continue; }
                    if (line == "Note:") { inNotes = true; continue; }
                    if (inNotes) { if (line.Length > 0) SetField(card, "Notes", line); continue; }
                    int colon = line.IndexOf(": ", StringComparison.Ordinal);
                    if (colon > 0) Named(card, line[..colon], line[(colon + 2)..]);
                }
                break;
            case VaultImportFormat.KasperskyPasswordTxt:
                string[] group = [];
                foreach (string block in normalized.Replace("\r\n", "\n").Split("\n\n---\n\n", StringSplitOptions.None))
                {
                    token.ThrowIfCancellationRequested();
                    string[] bl = block.Trim().Split('\n');
                    if (bl.Length == 0 || bl[0].Length == 0) continue;
                    int first = 0;
                    if (!bl[0].Contains(':')) { group = Group(bl[0].Trim()); first = 1; }
                    PwEntry? entry = null; bool comment = false;
                    for (int i = first; i < bl.Length; i++)
                    {
                        string line = bl[i]; int colon = line.IndexOf(':');
                        if (comment || colon < 0)
                        { if (entry != null && line.Length > 0) SetField(entry, "Notes", line.Trim()); continue; }
                        entry ??= Add(group);
                        string key = line[..colon].Trim(), value = line[(colon + 1)..].Trim();
                        switch (key.ToLowerInvariant())
                        {
                            case "website name": case "login name": case "application": case "name": SetField(entry, "Title", value); break;
                            case "login": SetField(entry, "UserName", value); break;
                            case "password": SetField(entry, "Password", value); break;
                            case "website url": SetField(entry, "Url", value); break;
                            case "comment": case "text": SetField(entry, "Notes", value); comment = true; break;
                            default: Named(entry, key, value); break;
                        }
                    }
                }
                break;
            case VaultImportFormat.PinsTxt:
                const string header = "\"Category\"\t\"System\"\t\"User\"\t\"Password\"\t\"URL/Comments\"\t\"Custom\"\t\"Start date\"\t\"Expires\"\t\"More info\"";
                if (lines[0] != header) throw new InvalidDataException("Intestazione PINs non valida.");
                foreach (string line in lines.Skip(1).Where(l => l.Length > 0))
                {
                    string[] parts = line.Split("\"\t\"", StringSplitOptions.None);
                    if (parts.Length != 9 || !parts[0].StartsWith('"') || !parts[^1].EndsWith('"'))
                        throw new InvalidDataException("Record PINs non valido.");
                    parts[0] = parts[0][1..]; parts[^1] = parts[^1][..^1].Replace("||", "\n");
                    var e = Add(parts[0].Length == 0 ? [] : Group(parts[0]), parts[1]);
                    SetField(e, "UserName", parts[2]); SetField(e, "Password", parts[3]); SetField(e, "Url", parts[4]);
                    AddCustom(e, "Custom", parts[5]);
                    if (parts[6].Length > 0) { SetDate(e, parts[6], "Created"); e.UpdatedAt = e.LastAccessAt = e.CreatedAt; }
                    SetDate(e, parts[7], "Expiry"); SetField(e, "Notes", parts[8]);
                }
                break;
            case VaultImportFormat.PersonalVaultTxt:
                string[] vaultGroup = []; PwEntry? vaultEntry = null;
                foreach (string line in lines)
                {
                    token.ThrowIfCancellationRequested();
                    if (line.StartsWith("************", StringComparison.Ordinal))
                    {
                        string name = line.Trim('*').Trim(); vaultGroup = name.Length == 0 ? [] : Group(name);
                        vaultEntry = null; continue;
                    }
                    if (line.StartsWith("----------------------", StringComparison.Ordinal)) { vaultEntry = Add(vaultGroup); continue; }
                    var fields = new (string Prefix, string Target)[] { ("Account:      ", "Title"), ("User Name:    ", "UserName"),
                        ("Password:     ", "Password"), ("Hyperlink:    ", "Url"), ("Email:        ", "E-Mail"),
                        ("Comments:     ", "Notes"), ("              ", "Notes") };
                    foreach (var (prefix, target) in fields)
                    {
                        if (!line.StartsWith(prefix, StringComparison.Ordinal)) continue;
                        vaultEntry ??= Add(vaultGroup);
                        SetField(vaultEntry, target, line[prefix.Length..]); break;
                    }
                }
                break;
            case VaultImportFormat.SecurityTxt:
                var stack = new List<(string Name, bool HasChild)>();
                var nodes = new List<(int Depth, string Name, bool Leaf)>();
                foreach (string line in lines.Where(l => l.Trim().Length > 0))
                {
                    token.ThrowIfCancellationRequested();
                    int depth = line.TakeWhile(c => c == '\t').Count();
                    if (depth > 63 || depth > nodes.Count) throw new InvalidDataException("Indentazione Security non valida.");
                    if (nodes.Count > 0 && depth > nodes[^1].Depth)
                        nodes[^1] = (nodes[^1].Depth, nodes[^1].Name, false);
                    nodes.Add((depth, line.Trim(), true));
                }
                foreach (var node in nodes)
                {
                    while (stack.Count > node.Depth) stack.RemoveAt(stack.Count - 1);
                    if (node.Leaf) Add(stack.Select(s => s.Name).ToArray(), node.Name);
                    stack.Add((node.Name, !node.Leaf));
                }
                break;
            case VaultImportFormat.VisKeeperTxt:
                var marks = new[] { "\n\nOrdner:", "\n\nVorlage:", "\n\nEintrag:", "\n\nNotiz:" };
                int pos = 0;
                while (pos < normalized.Length)
                {
                    token.ThrowIfCancellationRequested();
                    int start = -1; string? mark = null;
                    foreach (string m in marks) { int at = normalized.IndexOf(m, pos, StringComparison.Ordinal); if (at >= 0 && (start < 0 || at < start)) { start = at; mark = m; } }
                    if (mark == null) break;
                    int end = normalized.Length;
                    foreach (string m in marks) { int at = normalized.IndexOf(m, start + mark.Length, StringComparison.Ordinal); if (at >= 0) end = Math.Min(end, at); }
                    string[] part = normalized[(start + mark.Length)..end].Trim('\n').Split('\n'); pos = end;
                    if (mark == marks[0] || part.Length == 0) continue;
                    var e = Add(mark == marks[1] ? ["Vorlagen"] : [], part[0].Trim());
                    bool note = mark == marks[3];
                    foreach (string line in part.Skip(1))
                    {
                        int colon = line.IndexOf(':'); if (colon <= 0) note = true;
                        if (note) SetField(e, "Notes", line);
                        else Named(e, line[..colon], line[(colon + 1)..].Trim());
                    }
                }
                break;
            case VaultImportFormat.ZdnetPasswordProTxt:
                if (!lines[0].StartsWith("Contents of: ", StringComparison.Ordinal)) throw new InvalidDataException("Intestazione ZDNet non valida.");
                PwEntry? zd = null; bool zdNotes = false;
                for (int i = 1; i < lines.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (lines[i].Length == 0 && i + 2 < lines.Length && lines[i + 2].Length > 0 &&
                        lines[i + 2].All(c => c == '-'))
                    { zd = Add([], lines[i + 1]); zdNotes = false; i += 2; continue; }
                    if (zd == null) continue;
                    if (zdNotes) { if (lines[i].Length > 0) SetField(zd, "Notes", lines[i]); continue; }
                    int colon = lines[i].IndexOf(": ", StringComparison.Ordinal); if (colon <= 0) continue;
                    string key = lines[i][..colon], value = lines[i][(colon + 2)..];
                    if (key == "Expires") SetDate(zd, value, "Expiry");
                    else { Named(zd, key, value); zdNotes = key == "Comments"; }
                }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(format));
        }
    }
}
