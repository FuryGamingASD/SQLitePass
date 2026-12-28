using System.Security.Cryptography;
using System.Xml.Linq;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    private static readonly IReadOnlySet<VaultImportFormat> SpecialXmlFormats = new HashSet<VaultImportFormat>
    {
        VaultImportFormat.AlleMeinePassworteXml, VaultImportFormat.PasswordSaverXml,
        VaultImportFormat.PasswordDepotXml, VaultImportFormat.PasswordExporterXml,
        VaultImportFormat.PasswordMemoryXml, VaultImportFormat.RevelationXml,
        VaultImportFormat.SafeWalletXml, VaultImportFormat.StickyPasswordXml, VaultImportFormat.KasperskyPasswordXml, VaultImportFormat.HandySafeProXml, VaultImportFormat.NPasswordNpw
    };

    private static void AddAttachment(PwEntry entry, string? name, string? encoded)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl) ||
            string.IsNullOrEmpty(encoded) || encoded.Length > AttachmentFileService.MaximumAttachmentBytes * 4L / 3 + 16 ||
            entry.Attachments.Any(a => a.FileName == name))
            throw new InvalidDataException("Allegato XML non valido.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(encoded); }
        catch (FormatException ex) { throw new InvalidDataException("Allegato XML non valido.", ex); }
        if (bytes.Length > AttachmentFileService.MaximumAttachmentBytes)
        {
            CryptographicOperations.ZeroMemory(bytes);
            throw new InvalidDataException("Allegato XML troppo grande.");
        }
        entry.Attachments.Add(new PwAttachment { EntryId = entry.Id, FileName = name, FileSize = bytes.Length, Data = bytes, IsProtected = true });
    }

    private static void ReadSpecialXml(XElement root, VaultImportFormat format, Guid destination,
        List<PwEntry> entries, CancellationToken token)
    {
        string? expected = format switch
        {
            VaultImportFormat.AlleMeinePassworteXml => "AmP_FILE",
            VaultImportFormat.PasswordSaverXml => "ROOT",
            VaultImportFormat.PasswordExporterXml => "xml",
            VaultImportFormat.PasswordMemoryXml => "CACHE",
            VaultImportFormat.SafeWalletXml => "SafeWallet",
            VaultImportFormat.StickyPasswordXml => "root",
            _ => null
        };
        if (format == VaultImportFormat.KasperskyPasswordXml) expected = "root";
        if (format == VaultImportFormat.NPasswordNpw) { ReadNPassword(root, destination, entries, token); return; }
        if (format == VaultImportFormat.HandySafeProXml) { ReadHandySafe(root, destination, entries, token); return; }
        if (root.Name.Namespace != XNamespace.None || expected != null && root.Name.LocalName != expected)
            throw new InvalidDataException("Radice XML incompatibile con il formato selezionato.");
        PwEntry Add(IReadOnlyList<string> path)
        {
            token.ThrowIfCancellationRequested();
            var entry = NewEntry(destination, path);
            entries.Add(entry); CheckCount(entries.Count);
            return entry;
        }
        static string Value(XElement e, string key) => e.Elements().FirstOrDefault(n =>
            n.Name.LocalName.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
        static string Attr(XElement e, string key) => e.Attributes().FirstOrDefault(a =>
            a.Name.LocalName.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
        static string[] GroupPath(IReadOnlyList<string> path, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Any(char.IsControl) || path.Count >= 64)
                throw new InvalidDataException("Gruppo XML non valido.");
            return [.. path, name];
        }
        static void Named(PwEntry entry, string name, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            string? mapped = MapName(name);
            if (mapped != null) SetField(entry, mapped, value);
            else AddCustom(entry, name, value);
        }

        switch (format)
        {
            case VaultImportFormat.AlleMeinePassworteXml:
                XElement data = root.Element("DATA") ?? throw new InvalidDataException("Sezione DATA mancante.");
                foreach (XElement category in data.Elements())
                {
                    string categoryName = Value(category, "Kategorie");
                    string[] path = string.IsNullOrWhiteSpace(categoryName) ? [] : GroupPath([], categoryName);
                    PwEntry? current = null;
                    foreach (XElement field in category.Elements())
                    {
                        string key = field.Name.LocalName, value = field.Value == "n/a" ? "" : field.Value;
                        if (key == "Kategorie") continue;
                        if (key == "Bezeichnung") { current = Add(path); SetField(current, "Title", value); continue; }
                        if (current == null) throw new InvalidDataException("Voce Alle meine Passworte priva di titolo.");
                        switch (key)
                        {
                            case "Benutzername": SetField(current, "UserName", value); break;
                            case "Passwort1": SetField(current, "Password", value); break;
                            case "Passwort2": if (value != "keins") AddCustom(current, "Password 2", value); break;
                            case "URL_Programm": SetField(current, "Url", value); break;
                            case "Kommentar": SetField(current, "Notes", value); break;
                            case "Ablaufdatum": if (value != "nie") SetDate(current, value, "Expiry"); break;
                            case "Benutzerdefinierte_Felder":
                                string name = "";
                                foreach (XElement custom in field.Elements())
                                {
                                    if (custom.Name.LocalName == "name") name = custom.Value;
                                    else if (custom.Name.LocalName == "wert") { Named(current, name, custom.Value); name = ""; }
                                    else throw new InvalidDataException("Campo personalizzato XML non valido.");
                                }
                                break;
                            default: if (!field.HasElements) AddCustom(current, key, value); else throw new InvalidDataException("Campo XML strutturato sconosciuto."); break;
                        }
                    }
                }
                break;
            case VaultImportFormat.PasswordSaverXml:
                void Saver(XElement node, IReadOnlyList<string> path)
                {
                    foreach (XElement child in node.Elements())
                    {
                        string key = child.Name.LocalName;
                        if (key is "FOLDER" or "GARBAGE")
                            Saver(child, GroupPath(path, key == "GARBAGE" ? "Recycle Bin (Password Saver)" : Value(child, "NAME")));
                        else if (key == "RECORD")
                        {
                            var e = Add(path); SetField(e, "Title", Value(child, "NAME"));
                            foreach (XElement f in child.Element("FIELDS")?.Elements("FIELD") ?? [])
                            {
                                string name = Value(f, "NAME");
                                if (name == "Control Panel" || name == "Webmail Interface") name = "Url";
                                Named(e, name, Value(f, "VALUE"));
                            }
                        }
                    }
                }
                Saver(root, []);
                break;
            case VaultImportFormat.PasswordDepotXml:
                XElement passwords = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("passwords", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("Sezione passwords mancante.");
                void Depot(XElement node, IReadOnlyList<string> path)
                {
                    foreach (XElement child in node.Elements())
                    {
                        string key = child.Name.LocalName.ToLowerInvariant();
                        if (key == "group") Depot(child, GroupPath(path, Attr(child, "name")));
                        else if (key == "item")
                        {
                            var e = Add(path);
                            foreach (XElement field in child.Elements())
                            {
                                string n = field.Name.LocalName.ToLowerInvariant(), v = field.Value;
                                switch (n)
                                {
                                    case "description": SetField(e, "Title", v); break;
                                    case "username": SetField(e, "UserName", v); break;
                                    case "password": SetField(e, "Password", v); break;
                                    case "url": if (e.Url.Length == 0) SetField(e, "Url", v); else AddCustom(e, "Additional URL", v); break;
                                    case "comment": SetField(e, "Notes", v); break;
                                    case "expirydate": SetDate(e, v, "Expiry"); break;
                                    case "created": SetDate(e, v, "Created"); break;
                                    case "lastmodified": SetDate(e, v, "Updated"); break;
                                    case "lastaccessed": SetDate(e, v, "Access"); break;
                                    case "tags": e.Tags = v; break;
                                    case "urls": foreach (XElement u in field.Elements()) { if (e.Url.Length == 0) SetField(e, "Url", u.Value); else AddCustom(e, "URL " + (e.CustomFields.Count + 1), u.Value); } break;
                                    case "customfields":
                                        foreach (XElement f in field.Elements())
                                        {
                                            string name = Value(f, "name"); if (name == "IDS_InformationText") name = "Notes";
                                            Named(e, name, Value(f, "value"));
                                        }
                                        break;
                                    case "hitems": case "template": case "usagecount":
                                        if (!string.IsNullOrEmpty(v)) AddCustom(e, "Password Depot " + n, v); break;
                                    default: if (!field.HasElements) AddCustom(e, "Password Depot " + n, v); break;
                                }
                            }
                        }
                    }
                }
                Depot(passwords, []);
                XElement? trash = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("recyclebin", StringComparison.OrdinalIgnoreCase));
                if (trash != null) Depot(trash, ["Recycle Bin (Password Depot)"]);
                break;
            case VaultImportFormat.PasswordExporterXml:
                foreach (XElement e in root.Element("entries")?.Elements("entry") ?? [])
                {
                    var item = Add([]);
                    string Decode(string v) => v.Replace("%3C", "<").Replace("%3E", ">").Replace("%22", "\"").Replace("%26", "&").Replace("%25", "%");
                    SetField(item, "UserName", Decode(Attr(e, "user"))); SetField(item, "Password", Decode(Attr(e, "password")));
                    SetField(item, "Url", Decode(Attr(e, "host")));
                    AddCustom(item, "FieldID_UserName", Decode(Attr(e, "userFieldName")));
                    AddCustom(item, "FieldID_Password", Decode(Attr(e, "passFieldName")));
                }
                break;
            case VaultImportFormat.PasswordMemoryXml:
                foreach (XElement line in root.Element("LINES")?.Elements("LINE").Skip(2) ?? [])
                {
                    string[] cells = line.Elements("CELL").Select(n => n.Value).ToArray();
                    if (cells.Length != 6) throw new InvalidDataException("Riga Password Memory non valida.");
                    var e = Add(cells[4] == "." || cells[4].Length == 0 ? [] : GroupPath([], cells[4]));
                    if (cells[1] != ".") SetField(e, "Title", cells[1]);
                    if (cells[2] != ".") SetField(e, "UserName", cells[2]);
                    if (cells[3] != ".") SetField(e, "Password", cells[3]);
                }
                break;
            case VaultImportFormat.RevelationXml:
                void Revelation(XElement node, IReadOnlyList<string> path)
                {
                    foreach (XElement item in node.Elements("entry"))
                    {
                        if (Attr(item, "type") == "folder") { Revelation(item, GroupPath(path, Value(item, "name"))); continue; }
                        var e = Add(path); SetField(e, "Title", Value(item, "name")); SetField(e, "Notes", Value(item, "description"));
                        foreach (XElement f in item.Elements("field"))
                        {
                            string key = Attr(f, "id");
                            string? mapped = key switch
                            {
                                "creditcard-cardnumber" or "generic-username" or "generic-location" or "phone-phonenumber" => "UserName",
                                "generic-code" or "generic-password" or "generic-pin" => "Password",
                                "generic-hostname" or "generic-url" => "Url", _ => null
                            };
                            if (mapped != null) SetField(e, mapped, f.Value); else AddCustom(e, key, f.Value);
                        }
                        if (long.TryParse(Value(item, "updated"), out long unix))
                            e.UpdatedAt = DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
                    }
                }
                Revelation(root, []);
                break;
            case VaultImportFormat.SafeWalletXml:
                void Wallet(XElement node, IReadOnlyList<string> path)
                {
                    foreach (XElement item in node.Elements())
                    {
                        string key = item.Name.LocalName;
                        if (key == "T37") { Wallet(item, path); continue; }
                        if (key is "Folder" or "T3" or "T21") { Wallet(item, GroupPath(path, Attr(item, "Caption"))); continue; }
                        if (key is "Card" or "T4" or "T22")
                        {
                            var e = Add(path); SetField(e, "Title", Attr(item, "Caption"));
                            if (key == "T22")
                            {
                                SetField(e, "Url", Attr(item, "URL")); SetField(e, "UserName", Attr(item, "Username")); SetField(e, "Password", Attr(item, "Password"));
                            }
                            else foreach (XElement f in item.Elements()) Named(e, Attr(f, "Caption"), f.Value);
                        }
                    }
                }
                Wallet(root, []);
                break;
            case VaultImportFormat.KasperskyPasswordXml:
            case VaultImportFormat.StickyPasswordXml:
                XElement db = root.Element("Database") ?? throw new InvalidDataException("Database Sticky Password mancante.");
                var groups = new Dictionary<string, (string Name, string Parent)>(StringComparer.Ordinal);
                foreach (XElement g in (db.Element("Groups")?.Elements("Group") ?? []).Concat(db.Element("SecureMemoGroups")?.Elements("Group") ?? []))
                    if (string.IsNullOrEmpty(Attr(g, "ID")) || !groups.TryAdd(Attr(g, "ID"), (Attr(g, "Name"), Attr(g, "ParentID"))))
                        throw new InvalidDataException("Identità gruppo Sticky Password non valida.");
                string[] PathFor(string id)
                {
                    var path = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
                    while (id.Length > 0 && groups.TryGetValue(id, out var group))
                    {
                        if (!seen.Add(id) || seen.Count > 64) throw new InvalidDataException("Gerarchia Sticky Password ciclica.");
                        path.Add(group.Name); id = group.Parent;
                    }
                    path.Reverse(); return path.ToArray();
                }
                var accounts = new Dictionary<string, XElement>(StringComparer.Ordinal);
                foreach (XElement account in db.Element("Accounts")?.Elements("Account") ?? [])
                    foreach (XElement login in account.Element("LoginLinks")?.Elements("Login") ?? [])
                        if (!accounts.TryAdd(Attr(login, "SourceLoginID"), account)) throw new InvalidDataException("Login Sticky Password duplicato.");
                foreach (XElement login in db.Element("Logins")?.Elements("Login") ?? [])
                {
                    accounts.TryGetValue(Attr(login, "ID"), out XElement? account);
                    var e = Add(PathFor(account == null ? "" : Attr(account, "ParentID")));
                    SetField(e, "Title", account == null ? "" : Attr(account, "Name"));
                    SetField(e, "Url", account == null ? "" : Attr(account, "Link"));
                    SetField(e, "Notes", account == null ? "" : Attr(account, "Comments").Replace("/n", "\n"));
                    SetField(e, "UserName", Attr(login, "Name")); SetField(e, "Password", Attr(login, "Password"));
                }
                foreach (XElement memo in db.Element("SecureMemos")?.Elements("SecureMemo") ?? [])
                {
                    var e = Add(PathFor(Attr(memo, "ParentID"))); SetField(e, "Title", Attr(memo, "Name"));
                    byte[] bytes;
                    try { bytes = Convert.FromHexString(memo.Value.Trim()); }
                    catch (FormatException ex) { throw new InvalidDataException("Memo Sticky Password non valido.", ex); }
                    try { e.Notes = System.Text.Encoding.Unicode.GetString(bytes); Validate(e.Notes); }
                    finally { CryptographicOperations.ZeroMemory(bytes); }
                }
                break;
        }
    }
}
