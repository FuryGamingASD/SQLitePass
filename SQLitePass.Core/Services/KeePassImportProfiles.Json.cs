using System.Text.Json;
using System.Xml.Linq;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    private static readonly IReadOnlySet<VaultImportFormat> JsonFormats = new HashSet<VaultImportFormat>
    {
        VaultImportFormat.KeeperJson, VaultImportFormat.DashlaneJson
    };

    private static void ReadJson(string content, VaultImportFormat format, Guid destination,
        List<PwEntry> entries, CancellationToken token)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 64 }); }
        catch (JsonException ex) { throw new InvalidDataException("JSON di importazione non valido.", ex); }
        using (document)
        {
            void Check(JsonElement node)
            {
                token.ThrowIfCancellationRequested();
                if (node.ValueKind == JsonValueKind.Object)
                {
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var p in node.EnumerateObject())
                    {
                        if (!keys.Add(p.Name)) throw new InvalidDataException("Proprietà JSON duplicata.");
                        Check(p.Value);
                    }
                }
                else if (node.ValueKind == JsonValueKind.Array)
                    foreach (var item in node.EnumerateArray()) Check(item);
            }
            Check(document.RootElement);
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Radice JSON non valida.");
            string Text(JsonElement obj, string name)
            {
                if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return "";
                if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException("Campo JSON non testuale.");
                string s = value.GetString() ?? ""; Validate(s); return s;
            }
            void Keeper(JsonElement item)
            {
                if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Voce Keeper non valida.");
                var e = NewEntry(destination, []); entries.Add(e); CheckCount(entries.Count);
                foreach (var (source, target) in new[] { ("title","Title"), ("login","UserName"), ("password","Password"), ("login_url","Url"), ("notes","Notes") })
                    SetField(e, target, Text(item, source));
                if (item.TryGetProperty("custom_fields", out var custom) && custom.ValueKind != JsonValueKind.Null)
                {
                    if (custom.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Campi Keeper non validi.");
                    foreach (var p in custom.EnumerateObject())
                    {
                        if (p.Value.ValueKind != JsonValueKind.String) throw new InvalidDataException("Campo Keeper non testuale.");
                        AddCustom(e, p.Name, p.Value.GetString() ?? "");
                    }
                }
                if (item.TryGetProperty("folders", out var folders) && folders.ValueKind != JsonValueKind.Null)
                {
                    if (folders.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Cartelle Keeper non valide.");
                    if (folders.GetArrayLength() > 0)
                    {
                        var folder = folders[0];
                        if (folder.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Cartella Keeper non valida.");
                        string path = Text(folder, "folder");
                        var segments = new List<string>(); var current = new System.Text.StringBuilder();
                        for (int i = 0; i < path.Length; i++)
                        {
                            if (path[i] != '\\') { current.Append(path[i]); continue; }
                            if (i + 1 < path.Length && path[i + 1] == '\\') { current.Append('\\'); i++; continue; }
                            if (current.Length == 0) throw new InvalidDataException("Percorso Keeper non valido.");
                            segments.Add(current.ToString()); current.Clear();
                        }
                        if (current.Length > 0) segments.Add(current.ToString());
                        if (segments.Count > 64 || segments.Any(s => s.Length > 512 || s.Any(char.IsControl)))
                            throw new InvalidDataException("Percorso Keeper non valido.");
                        e.SourceGroupSegments = segments.Count == 0 ? null : segments.ToArray();
                    }
                }
            }
            if (format == VaultImportFormat.KeeperJson)
            {
                if (!document.RootElement.TryGetProperty("records", out var records) || records.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("Sezione records Keeper mancante.");
                foreach (var item in records.EnumerateArray()) { token.ThrowIfCancellationRequested(); Keeper(item); }
            }
            else
            {
                foreach (var type in document.RootElement.EnumerateObject())
                {
                    if (type.Value.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Sezione Dashlane non valida.");
                    foreach (var item in type.Value.EnumerateArray())
                    {
                        token.ThrowIfCancellationRequested();
                        if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Voce Dashlane non valida.");
                        var e = NewEntry(destination, []); entries.Add(e); CheckCount(entries.Count);
                        foreach (var p in item.EnumerateObject())
                        {
                            string value = p.Value.ValueKind switch
                            {
                                JsonValueKind.String => p.Value.GetString() ?? "",
                                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => p.Value.ToString(),
                                JsonValueKind.Null => "",
                                _ => throw new InvalidDataException("Campo Dashlane strutturato non supportato.")
                            };
                            Validate(value);
                            if (value.Length == 0 || Guid.TryParseExact(value, "B", out _)) continue;
                            string key = p.Name.Trim();
                            if (key.StartsWith("BankAccount", StringComparison.OrdinalIgnoreCase) && key.Length > 11) key = key[11..];
                            if (key.Contains("Number", StringComparison.OrdinalIgnoreCase)) key = "UserName";
                            string normalized = key.ToLowerInvariant();
                            string? mapped = normalized switch
                            {
                                "fullname" or "name" or "socialsecurityfullname" => "Title",
                                "secondarylogin" => "Secondary login", "domain" => "Url", _ => MapName(key)
                            };
                            if (normalized == "expiredate" && DateTime.TryParseExact(value.Trim(), "yyyy-M-d",
                                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out DateTime expiry))
                            { e.ExpiryDate = expiry.ToUniversalTime(); continue; }
                            bool occupied = mapped switch
                            {
                                "Title" => e.Title.Length > 0, "UserName" => e.UserName.Length > 0,
                                "Password" => e.Password.Length > 0, "Url" => e.Url.Length > 0, _ => false
                            };
                            if (mapped != null && !occupied && mapped != "Secondary login") SetField(e, mapped, value);
                            else AddCustom(e, key, value);
                        }
                    }
                }
            }
        }
    }

    private static void ReadHandySafe(XElement root, Guid destination, List<PwEntry> entries, CancellationToken token)
    {
        if (root.Name != "HandySafe") throw new InvalidDataException("Radice Handy Safe non valida.");
        void Visit(XElement folder, string[] path)
        {
            token.ThrowIfCancellationRequested();
            foreach (var card in folder.Elements("Card"))
            {
                var e = NewEntry(destination, path); entries.Add(e); CheckCount(entries.Count);
                SetField(e, "Title", (string?)card.Attribute("name") ?? "");
                SetField(e, "Notes", card.Element("Note")?.Value ?? "");
                foreach (var field in card.Elements("Field"))
                {
                    string name = (string?)field.Attribute("name") ?? "";
                    string? mapped = MapName(name);
                    if (mapped != null && mapped != "Title") SetField(e, mapped, field.Value);
                    else AddCustom(e, name, field.Value);
                }
            }
            foreach (var child in folder.Elements("Folder"))
            {
                string name = (string?)child.Attribute("name") ?? "";
                if (name.Length is 0 or > 512 || name.Any(char.IsControl) || path.Length >= 64)
                    throw new InvalidDataException("Cartella Handy Safe non valida.");
                Visit(child, [.. path, name]);
            }
        }
        Visit(root, []);
    }
}
