using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    internal static (List<PwEntry> Entries, List<VaultImportGroup> Groups) ImportOnePasswordArchive(
        byte[] bytes, Guid destination, CancellationToken token)
    {
        var entries = new List<PwEntry>(); var groups = new List<VaultImportGroup>();
        var groupNames = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            if (zip.Entries.Count > 100_000) throw new InvalidDataException("Archivio 1PUX troppo complesso.");
            foreach (var file in zip.Entries)
            {
                token.ThrowIfCancellationRequested();
                string name = file.FullName;
                if (name.Length == 0 || name.Contains('\\') || name.StartsWith('/') || name.Split('/').Any(s => s is "." or "..") ||
                    name.Any(char.IsControl) || !names.Add(name))
                    throw new InvalidDataException("Percorso 1PUX non valido o duplicato.");
                total = checked(total + file.Length);
                if (total > 32 * 1024 * 1024) throw new InvalidDataException("Archivio 1PUX espanso troppo grande.");
                files.Add(name, file);
            }
            byte[] ReadFile(string name, int maximum)
            {
                if (!files.TryGetValue(name, out var file) || file.Length > maximum)
                    throw new InvalidDataException("File 1PUX mancante o troppo grande.");
                byte[] data = new byte[checked((int)file.Length)];
                try
                {
                    using var input = file.Open(); input.ReadExactly(data);
                    if (input.ReadByte() != -1) throw new InvalidDataException("Dimensione file 1PUX non valida.");
                    return data;
                }
                catch { CryptographicOperations.ZeroMemory(data); throw; }
            }
            byte[] json = ReadFile("export.data", 32 * 1024 * 1024);
            try
            {
                using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 64 });
                void Check(JsonElement node)
                {
                    token.ThrowIfCancellationRequested();
                    if (node.ValueKind == JsonValueKind.Object)
                    {
                        var seen = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var p in node.EnumerateObject()) { if (!seen.Add(p.Name)) throw new InvalidDataException("Proprietà 1PUX duplicata."); Check(p.Value); }
                    }
                    else if (node.ValueKind == JsonValueKind.Array) foreach (var item in node.EnumerateArray()) Check(item);
                }
                Check(doc.RootElement);
                static string Text(JsonElement node, string key)
                {
                    if (node.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Oggetto 1PUX non valido.");
                    if (!node.TryGetProperty(key, out var v) || v.ValueKind == JsonValueKind.Null) return "";
                    if (v.ValueKind != JsonValueKind.String) throw new InvalidDataException("Campo 1PUX non testuale.");
                    string s = v.GetString() ?? ""; Validate(s); return s;
                }
                static JsonElement.ArrayEnumerator Array(JsonElement node, string key, bool required = false)
                {
                    if (node.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Oggetto 1PUX non valido.");
                    if (!node.TryGetProperty(key, out var v) || v.ValueKind == JsonValueKind.Null)
                    {
                        if (required) throw new InvalidDataException("Sezione 1PUX mancante.");
                        return default;
                    }
                    if (v.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Sezione 1PUX non valida.");
                    return v.EnumerateArray();
                }
                void Attachment(JsonElement file, PwEntry e)
                {
                    string name = Text(file, "fileName"), id = Text(file, "documentId");
                    if (name.Length is 0 or > 256 || id.Length is 0 or > 256 ||
                        name.IndexOfAny(['/', '\\', ':']) >= 0 || id.IndexOfAny(['/', '\\', ':']) >= 0 ||
                        name.Any(char.IsControl) || id.Any(char.IsControl) || e.Attachments.Any(a => a.FileName == name))
                        throw new InvalidDataException("Allegato 1PUX non valido.");
                    byte[] data = ReadFile("files/" + id + "__" + name, AttachmentFileService.MaximumAttachmentBytes);
                    e.Attachments.Add(new PwAttachment { EntryId = e.Id, FileName = name, FileSize = data.Length, Data = data, IsProtected = true });
                }
                foreach (var account in Array(doc.RootElement, "accounts", true))
                foreach (var vault in Array(account, "vaults", true))
                {
                    string group = "";
                    if (vault.TryGetProperty("attrs", out var attrs) && attrs.ValueKind != JsonValueKind.Null)
                    {
                        group = Text(attrs, "name"); string notes = Text(attrs, "desc");
                        if (group.Length > 512 || group.Any(char.IsControl)) throw new InvalidDataException("Gruppo 1PUX non valido.");
                        if (group.Length > 0)
                        {
                            if (!groupNames.Add(group) || groups.Count >= 10000)
                                throw new InvalidDataException("Gruppo 1PUX duplicato o limite gruppi superato.");
                            groups.Add(new VaultImportGroup([group], Notes: notes));
                        }
                    }
                    foreach (var item in Array(vault, "items", true))
                    {
                        token.ThrowIfCancellationRequested();
                        var e = NewEntry(destination, group.Length == 0 ? [] : [group]); entries.Add(e); CheckCount(entries.Count);
                        if (item.TryGetProperty("favIndex", out var fav) && fav.ValueKind == JsonValueKind.Number &&
                            fav.TryGetInt64(out long f) && f != 0) e.Tags = "Favorite";
                        void Time(string key, bool created)
                        {
                            if (item.TryGetProperty(key, out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt64(out long n) && n != 0)
                            {
                                DateTime d;
                                try { d = DateTimeOffset.FromUnixTimeSeconds(n).UtcDateTime; }
                                catch (ArgumentOutOfRangeException ex) { throw new InvalidDataException("Data 1PUX non valida.", ex); }
                                if (created) e.CreatedAt = d; else e.UpdatedAt = d;
                            }
                        }
                        Time("createdAt", true); Time("updatedAt", false);
                        if (item.TryGetProperty("overview", out var overview) && overview.ValueKind != JsonValueKind.Null)
                        {
                            SetField(e, "Title", Text(overview, "title")); SetField(e, "Url", Text(overview, "url"));
                            var tags = new List<string>();
                            foreach (var tag in Array(overview, "tags"))
                            { if (tag.ValueKind != JsonValueKind.String) throw new InvalidDataException("Tag 1PUX non valido."); string s = tag.GetString() ?? ""; Validate(s); tags.Add(s); }
                            if (e.Tags.Length > 0) tags.Insert(0, e.Tags); e.Tags = string.Join("; ", tags);
                            foreach (var url in Array(overview, "urls"))
                            { string s = Text(url, "url"); if (s.Length > 0 && s != e.Url) AddCustom(e, "URL " + (e.CustomFields.Count + 1), s); }
                        }
                        if (!item.TryGetProperty("details", out var details) || details.ValueKind == JsonValueKind.Null) continue;
                        SetField(e, "Password", Text(details, "password")); SetField(e, "Notes", Text(details, "notesPlain"));
                        if (details.TryGetProperty("documentAttributes", out var file) && file.ValueKind == JsonValueKind.Object) Attachment(file, e);
                        foreach (var field in Array(details, "loginFields"))
                        {
                            string designation = Text(field, "designation"), name = Text(field, "name"), value = Text(field, "value");
                            string? mapped = designation switch { "username" => "UserName", "password" => "Password", _ => MapName(name) };
                            if (mapped != null) SetField(e, mapped, value); else AddCustom(e, name.Length == 0 ? "Login field" : name, value);
                        }
                        foreach (var section in Array(details, "sections"))
                        foreach (var field in Array(section, "fields"))
                        {
                            string sectionName = Text(section, "title"), title = Text(field, "title");
                            string name = sectionName.Length == 0 ? title : title.Length == 0 ? sectionName : sectionName + " - " + title;
                            if (!field.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
                                throw new InvalidDataException("Campo di sezione 1PUX non valido.");
                            if (value.TryGetProperty("reference", out _)) continue;
                            if (value.TryGetProperty("file", out var attachment) && attachment.ValueKind == JsonValueKind.Object) { Attachment(attachment, e); continue; }
                            if (name.Length == 0) throw new InvalidDataException("Nome campo 1PUX mancante.");
                            if (sectionName.Length == 0 && MapName(name) is string mapped) name = mapped;
                            string text = "";
                            if (value.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.Object)
                                text = string.Join("\n", new[] { "street", "zip", "city", "state", "country" }.Select(k => Text(address, k)).Where(s => s.Length > 0));
                            else if (value.TryGetProperty("email", out var email) && email.ValueKind == JsonValueKind.Object) text = Text(email, "email_address");
                            else
                                foreach (var p in value.EnumerateObject())
                                {
                                    if (p.Value.ValueKind == JsonValueKind.Null) continue;
                                    if (p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) throw new InvalidDataException("Valore 1PUX strutturato non supportato.");
                                    text = p.Value.ToString(); break;
                                }
                            Validate(text);
                            if (name is "Title" or "UserName" or "Password" or "Url" or "Notes") SetField(e, name, text); else AddCustom(e, name, text);
                        }
                    }
                }
                if (entries.Count == 0) throw new InvalidDataException("Archivio 1PUX senza voci.");
            }
            catch (JsonException ex) { throw new InvalidDataException("JSON 1PUX non valido.", ex); }
            finally { CryptographicOperations.ZeroMemory(json); }
            return (entries, groups);
        }
        catch
        {
            foreach (var e in entries) e.ClearSecrets();
            foreach (var g in groups) g.ClearNotes();
            throw;
        }
    }
}
