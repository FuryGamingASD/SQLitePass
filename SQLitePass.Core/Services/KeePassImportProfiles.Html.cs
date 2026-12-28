using System.Net;
using System.Text;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    private static readonly IReadOnlySet<VaultImportFormat> HtmlFormats = new HashSet<VaultImportFormat>
    {
        VaultImportFormat.MozillaBookmarksHtml, VaultImportFormat.PassphraseKeeperHtml, VaultImportFormat.RoboFormHtml
    };

    private sealed record HtmlToken(string Name, bool Closing, string Text, Dictionary<string, string> Attributes);

    // A bounded, inert tokenizer. It never loads resources, evaluates scripts, or opens a browser.
    private static List<HtmlToken> TokenizeHtml(string html, CancellationToken token)
    {
        var result = new List<HtmlToken>();
        int i = 0;
        while (i < html.Length)
        {
            token.ThrowIfCancellationRequested();
            if (result.Count > 1_000_000) throw new InvalidDataException("HTML troppo complesso.");
            if (html[i] != '<')
            {
                int end = html.IndexOf('<', i); if (end < 0) end = html.Length;
                result.Add(new HtmlToken("", false, WebUtility.HtmlDecode(html[i..end]), new())); i = end; continue;
            }
            if (html.AsSpan(i).StartsWith("<!--", StringComparison.Ordinal))
            {
                int end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                if (end < 0) throw new InvalidDataException("Commento HTML incompleto.");
                i = end + 3; continue;
            }
            int start = ++i; char quote = '\0';
            for (; i < html.Length; i++)
            {
                char c = html[i];
                if (quote != '\0') { if (c == quote) quote = '\0'; }
                else if (c is '\'' or '"') quote = c;
                else if (c == '>') break;
            }
            if (i == html.Length) throw new InvalidDataException("Tag HTML incompleto.");
            string tag = html[start..i++].Trim();
            if (tag.Length == 0 || tag[0] is '!' or '?') continue;
            bool closing = tag[0] == '/'; int p = closing ? 1 : 0;
            int n = p; while (p < tag.Length && (char.IsLetterOrDigit(tag[p]) || tag[p] is '-' or ':')) p++;
            if (p == n) throw new InvalidDataException("Tag HTML non valido.");
            string name = tag[n..p].ToLowerInvariant();
            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (!closing && p < tag.Length)
            {
                while (p < tag.Length && char.IsWhiteSpace(tag[p])) p++;
                if (p == tag.Length || tag[p] == '/') break;
                n = p; while (p < tag.Length && !char.IsWhiteSpace(tag[p]) && tag[p] is not '=' and not '/') p++;
                if (p == n) throw new InvalidDataException("Attributo HTML non valido.");
                string key = tag[n..p]; while (p < tag.Length && char.IsWhiteSpace(tag[p])) p++;
                string value = "";
                if (p < tag.Length && tag[p] == '=')
                {
                    p++; while (p < tag.Length && char.IsWhiteSpace(tag[p])) p++;
                    if (p < tag.Length && tag[p] is '\'' or '"')
                    {
                        char q = tag[p++]; n = p; while (p < tag.Length && tag[p] != q) p++;
                        if (p == tag.Length) throw new InvalidDataException("Attributo HTML incompleto.");
                        value = tag[n..p++];
                    }
                    else { n = p; while (p < tag.Length && !char.IsWhiteSpace(tag[p])) p++; value = tag[n..p]; }
                }
                if (!attrs.TryAdd(key, WebUtility.HtmlDecode(value))) throw new InvalidDataException("Attributo HTML duplicato.");
            }
            result.Add(new HtmlToken(name, closing, "", attrs));
            if (!closing && name is "script" or "style")
            {
                int end = html.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);
                if (end < 0) throw new InvalidDataException("Blocco HTML incompleto.");
                i = end;
            }
        }
        return result;
    }

    private static void ReadHtml(string content, VaultImportFormat format, Guid destination,
        List<PwEntry> entries, CancellationToken token)
    {
        var tokens = TokenizeHtml(content, token);
        PwEntry Add(IReadOnlyList<string> path, string title)
        {
            token.ThrowIfCancellationRequested();
            if (path.Count > 64 || path.Any(s => s.Length is 0 or > 512 || s.Any(char.IsControl)))
                throw new InvalidDataException("Gruppo HTML non valido.");
            var e = NewEntry(destination, path); entries.Add(e); CheckCount(entries.Count); SetField(e, "Title", title); return e;
        }
        string ElementText(ref int i, string end)
        {
            var sb = new StringBuilder();
            for (i++; i < tokens.Count; i++)
            {
                var t = tokens[i];
                if (t.Closing && t.Name == end) return sb.ToString().Trim();
                if (t.Name.Length == 0) sb.Append(t.Text);
                else if (!t.Closing && t.Name == "br") sb.Append('\n');
                else if (!t.Closing && t.Name is "dt" or "dd" or "dl" or "h3" or "a" or "td" or "tr")
                    throw new InvalidDataException("Elemento HTML non terminato.");
            }
            throw new InvalidDataException("Elemento HTML incompleto.");
        }
        static string Attr(HtmlToken t, string key) => t.Attributes.GetValueOrDefault(key) ?? "";
        if (format == VaultImportFormat.MozillaBookmarksHtml)
        {
            if (!content.Contains("<!DOCTYPE NETSCAPE-Bookmark-file-1>", StringComparison.Ordinal))
                throw new InvalidDataException("DOCTYPE dei segnalibri non valido.");
            var groups = new Stack<string>(); var levels = new Stack<bool>();
            string? pending = null; PwEntry? last = null;
            for (int i = 0; i < tokens.Count; i++)
            {
                token.ThrowIfCancellationRequested(); var t = tokens[i];
                if (!t.Closing && t.Name == "h3") pending = ElementText(ref i, "h3");
                else if (!t.Closing && t.Name == "dl")
                {
                    bool push = !string.IsNullOrEmpty(pending);
                    levels.Push(push);
                    if (push) { if (groups.Count >= 64) throw new InvalidDataException("Gerarchia HTML troppo profonda."); groups.Push(pending!); }
                    pending = null;
                }
                else if (t.Closing && t.Name == "dl")
                {
                    if (levels.Count == 0) throw new InvalidDataException("Gerarchia HTML non valida.");
                    if (levels.Pop()) groups.Pop();
                }
                else if (!t.Closing && t.Name == "a")
                {
                    string url = Attr(t, "href"), tags = Attr(t, "tags"), icon = Attr(t, "icon");
                    string title = ElementText(ref i, "a");
                    last = Add(groups.Reverse().ToArray(), title);
                    SetField(last, "Url", url); SetField(last, "Tags", tags);
                    if (icon.Length > 0) AddCustom(last, "Bookmark icon data", icon);
                }
                else if (!t.Closing && t.Name == "dd" && last != null)
                {
                    var sb = new StringBuilder();
                    while (i + 1 < tokens.Count && tokens[i + 1].Name.Length == 0) sb.Append(tokens[++i].Text);
                    SetField(last, "Notes", sb.ToString().Trim());
                }
            }
            if (levels.Count != 0) throw new InvalidDataException("Gerarchia HTML incompleta.");
            return;
        }
        if (format == VaultImportFormat.PassphraseKeeperHtml)
        {
            var cells = new List<string>();
            for (int i = 0; i < tokens.Count; i++)
            {
                var t = tokens[i];
                if (!t.Closing && t.Name == "td")
                {
                    string cls = Attr(t, "class");
                    if (cls.Length == 2 && cls[0] == 'c' && cls[1] is >= '0' and <= '6')
                        cells.Add(ElementText(ref i, "td").Replace("\n", "\n"));
                }
            }
            if (cells.Count < 7 || cells.Count % 7 != 0) throw new InvalidDataException("Tabella Passphrase Keeper non valida.");
            for (int i = 7; i < cells.Count; i += 7)
            {
                var e = Add([], cells[i + 1]); SetField(e, "UserName", cells[i + 2]); SetField(e, "Password", cells[i + 3]);
                SetField(e, "Url", cells[i + 4]); SetField(e, "Notes", cells[i + 5]);
                if (DateTime.TryParse(cells[i + 6], System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var date)) e.UpdatedAt = date.ToUniversalTime();
            }
            return;
        }

        // RoboForm records are tables containing captions and labeled rows.
        var tables = new Stack<List<(string Class, string Text)>>();
        for (int i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            if (t.Name == "table" && !t.Closing)
            {
                if (tables.Count >= 64) throw new InvalidDataException("Tabelle HTML troppo profonde.");
                tables.Push(new()); continue;
            }
            if (t.Name == "table" && t.Closing)
            {
                if (tables.Count == 0) throw new InvalidDataException("Tabella HTML non valida.");
                var cells = tables.Pop();
                var caption = cells.FirstOrDefault(c => c.Class == "caption").Text;
                if (string.IsNullOrEmpty(caption)) continue;
                string[] path = caption.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
                if (path.Length == 0) throw new InvalidDataException("Titolo RoboForm non valido.");
                var e = Add(path[..^1], path[^1]); bool notesHeader = false;
                for (int j = 0; j < cells.Count; j++)
                {
                    var c = cells[j];
                    if (c.Class == "subcaption") SetField(e, "Url", c.Text);
                    else if (c.Class == "field")
                    {
                        if (c.Text.EndsWith(':') && !notesHeader) notesHeader = true;
                        else SetField(e, "Notes", c.Text);
                    }
                    else if (c.Class.StartsWith("key:", StringComparison.Ordinal))
                    {
                        string key = c.Class[4..]; string? mapped = MapName(key);
                        if (mapped != null) SetField(e, mapped, c.Text); else AddCustom(e, key, c.Text);
                    }
                }
                continue;
            }
            if (tables.Count > 0 && !t.Closing && t.Name is "td" or "span" or "div")
            {
                string cls = Attr(t, "class").ToLowerInvariant();
                if (cls is "caption" or "subcaption" or "field")
                    tables.Peek().Add((cls, ElementText(ref i, t.Name)));
                else if (t.Name == "td" && cls.Length == 0)
                {
                    string text = ElementText(ref i, "td");
                    if (text.EndsWith(':'))
                    {
                        string key = text[..^1].Trim();
                        int next = i + 1;
                        while (next < tokens.Count && !(tokens[next].Name == "td" && !tokens[next].Closing)) next++;
                        if (next < tokens.Count && !string.IsNullOrEmpty(key))
                        {
                            i = next; string value = ElementText(ref i, "td"); tables.Peek().Add(("key:" + key, value));
                        }
                    }
                }
            }
        }
        if (tables.Count != 0) throw new InvalidDataException("Tabella HTML incompleta.");
    }
}
