using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>File-only profiles based on the KeePass 2.62 import providers.</summary>
public static partial class KeePassImportProfiles
{
    private sealed record XmlProfile(string Root, string Group, string GroupName, string Entry,
        IReadOnlyDictionary<string, string> Fields, bool AttributeNames = false, string? Container = null);

    private static readonly IReadOnlyDictionary<VaultImportFormat, XmlProfile> XmlProfiles =
        new Dictionary<VaultImportFormat, XmlProfile>
        {
            [VaultImportFormat.PasswordAgentXml] = new("data", "group", "title", "item",
                new Dictionary<string, string> { ["title"]="Title", ["userId"]="UserName", ["password"]="Password", ["link"]="Url", ["note"]="Notes" }),
            [VaultImportFormat.KeePassXXml] = new("database", "group", "title", "entry",
                new Dictionary<string, string> { ["title"]="Title", ["username"]="UserName", ["password"]="Password", ["url"]="Url", ["comment"]="Notes" }),
            [VaultImportFormat.FlexWalletXml] = new("FlexWallet", "Category", "Description", "Card",
                new Dictionary<string, string> { ["Notes"]="Notes" }, true),
            [VaultImportFormat.PasswordTresorXml] = new("root", "Group", "groupname", "PassItem",
                new Dictionary<string, string> { ["itemname"]="Title", ["username"]="UserName", ["password"]="Password", ["url"]="Url", ["description"]="Notes" }),
            [VaultImportFormat.DesktopKnoxXml] = new("SafeCatalog", "", "Category", "SafeElement",
                new Dictionary<string, string> { ["Title"]="Title", ["Content"]="Notes" }),
            [VaultImportFormat.KeyFolderXml] = new("folder", "folder", "name", "item",
                new Dictionary<string, string> { ["name"]="Title", ["username"]="UserName", ["password"]="Password", ["note"]="Notes" })
        };

    private static readonly IReadOnlySet<VaultImportFormat> CsvFormats = new HashSet<VaultImportFormat>
    {
        VaultImportFormat.AnyPasswordCsv, VaultImportFormat.DataVaultCsv, VaultImportFormat.PasswordKeeperCsv,
        VaultImportFormat.SteganosCsv, VaultImportFormat.TrueKeyCsv, VaultImportFormat.PasswordsPlusCsv,
        VaultImportFormat.TurboPasswordsCsv, VaultImportFormat.Whisper32Csv
    };

    public static bool Supports(VaultImportFormat format) => XmlProfiles.ContainsKey(format) || CsvFormats.Contains(format) || SpecialXmlFormats.Contains(format) || JsonFormats.Contains(format) || TextFormats.Contains(format) || HtmlFormats.Contains(format) || ExtendedCsvFormats.Contains(format) || format is VaultImportFormat.OnePasswordPux or VaultImportFormat.PasswordPrompterDat or VaultImportFormat.KeePassKdb;
    public static string DisplayName(VaultImportFormat format) => format switch
    {
        VaultImportFormat.PasswordAgentXml => "Password Agent XML",
        VaultImportFormat.KeePassXXml => "KeePassX XML",
        VaultImportFormat.FlexWalletXml => "FlexWallet XML",
        VaultImportFormat.PasswordTresorXml => "Passwort.Tresor XML",
        VaultImportFormat.DesktopKnoxXml => "DesktopKnox XML",
        VaultImportFormat.KeyFolderXml => "Key Folder XML",
        VaultImportFormat.AnyPasswordCsv => "Any Password CSV",
        VaultImportFormat.DataVaultCsv => "DataVault CSV",
        VaultImportFormat.PasswordKeeperCsv => "Password Keeper CSV",
        VaultImportFormat.SteganosCsv => "Steganos Password Manager CSV",
        VaultImportFormat.TrueKeyCsv => "True Key CSV",
        VaultImportFormat.PasswordsPlusCsv => "Passwords Plus CSV",
        VaultImportFormat.TurboPasswordsCsv => "TurboPasswords CSV",
        VaultImportFormat.Whisper32Csv => "Whisper 32 CSV",
        VaultImportFormat.AlleMeinePassworteXml => "Alle meine Passworte XML",
        VaultImportFormat.PasswordSaverXml => "Password Saver XML",
        VaultImportFormat.PasswordDepotXml => "Password Depot XML",
        VaultImportFormat.PasswordExporterXml => "Password Exporter XML",
        VaultImportFormat.PasswordMemoryXml => "Password Memory 2008 XML",
        VaultImportFormat.RevelationXml => "Revelation XML",
        VaultImportFormat.SafeWalletXml => "SafeWallet XML",
        VaultImportFormat.StickyPasswordXml => "Sticky Password XML",
        VaultImportFormat.KasperskyPasswordXml => "Kaspersky Password Manager XML",
        VaultImportFormat.HandySafeProXml => "Handy Safe Pro XML",
        VaultImportFormat.KeeperJson => "Keeper JSON",
        VaultImportFormat.DashlaneJson => "Dashlane JSON",
        VaultImportFormat.EnpassTxt => "Enpass TXT",
        VaultImportFormat.HandySafeTxt => "Handy Safe TXT",
        VaultImportFormat.KasperskyPasswordTxt => "Kaspersky Password Manager TXT",
        VaultImportFormat.PinsTxt => "PINs TXT",
        VaultImportFormat.PersonalVaultTxt => "Personal Vault TXT",
        VaultImportFormat.SecurityTxt => "Security TXT",
        VaultImportFormat.VisKeeperTxt => "VisKeeper TXT",
        VaultImportFormat.ZdnetPasswordProTxt => "ZDNet Password Pro TXT",
        VaultImportFormat.MozillaBookmarksHtml => "Mozilla Bookmarks HTML",
        VaultImportFormat.PassphraseKeeperHtml => "Passphrase Keeper HTML",
        VaultImportFormat.RoboFormHtml => "RoboForm HTML",
        VaultImportFormat.MSecureCsv => "mSecure CSV",
        VaultImportFormat.NetworkPasswordCsv => "Network Password Manager CSV",
        VaultImportFormat.OnePasswordProCsv => "1Password Pro CSV",
        VaultImportFormat.SplashIdCsv => "SplashID CSV",
        VaultImportFormat.NPasswordNpw => "nPassword NPW",
        VaultImportFormat.OnePasswordPux => "1Password 1PUX",
        VaultImportFormat.PasswordPrompterDat => "Password Prompter DAT",
        VaultImportFormat.KeePassKdb => "KeePass KDB 1.x",
        VaultImportFormat.PassKeeperUi => "PassKeeper 1.2",
        VaultImportFormat.SteganosUi => "Steganos Password Manager 2007",
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static IReadOnlyList<VaultImportFormat> FilelessFormats => [VaultImportFormat.PassKeeperUi, VaultImportFormat.SteganosUi];
    public static bool IsFileless(VaultImportFormat format) => format is VaultImportFormat.PassKeeperUi or VaultImportFormat.SteganosUi;

    public static bool RequiresPassword(VaultImportFormat format) => format is VaultImportFormat.PasswordPrompterDat or VaultImportFormat.KeePassKdb;
    public static bool IsKdb(VaultImportFormat format) => format == VaultImportFormat.KeePassKdb;
    public static bool IsNPassword(VaultImportFormat format) => format == VaultImportFormat.NPasswordNpw;
    public static bool IsArchive(VaultImportFormat format) => format == VaultImportFormat.OnePasswordPux;
    public static bool IsHtml(VaultImportFormat format) => HtmlFormats.Contains(format);
    public static bool IsText(VaultImportFormat format) => TextFormats.Contains(format);
    public static bool IsJson(VaultImportFormat format) => JsonFormats.Contains(format);
    public static bool IsXml(VaultImportFormat format) => XmlProfiles.ContainsKey(format) || SpecialXmlFormats.Contains(format);
    public static IReadOnlyList<VaultImportFormat> Formats => XmlProfiles.Keys.Concat(CsvFormats).Concat(SpecialXmlFormats).Concat(JsonFormats).Concat(TextFormats).Concat(HtmlFormats).Concat(ExtendedCsvFormats).Append(VaultImportFormat.OnePasswordPux).Append(VaultImportFormat.PasswordPrompterDat).Append(VaultImportFormat.KeePassKdb).OrderBy(f => f.ToString(), StringComparer.Ordinal).ToArray();

    public static List<PwEntry> Import(string content, VaultImportFormat format, Guid destination, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (format == VaultImportFormat.NPasswordNpw && !content.StartsWith("<?xml", StringComparison.Ordinal))
            throw new InvalidDataException("nPassword richiede un file XML non cifrato e non compresso.");
        if (content.Length > 32 * 1024 * 1024) throw new InvalidDataException("Il file supera il limite di 32 MiB.");
        var entries = new List<PwEntry>();
        try
        {
            if (XmlProfiles.TryGetValue(format, out XmlProfile? profile))
                ReadXml(content, profile, format, destination, entries, token);
            else if (SpecialXmlFormats.Contains(format))
                ReadXml(content, new XmlProfile("", "", "", "", new Dictionary<string, string>()), format, destination, entries, token);
            else if (ExtendedCsvFormats.Contains(format))
                ReadExtendedCsv(content, format, destination, entries, token);
            else if (HtmlFormats.Contains(format))
                ReadHtml(content, format, destination, entries, token);
            else if (TextFormats.Contains(format))
                ReadText(content, format, destination, entries, token);
            else if (JsonFormats.Contains(format))
                ReadJson(content, format, destination, entries, token);
            else if (CsvFormats.Contains(format))
                ReadCsv(content, format, destination, entries, token);
            else throw new ArgumentOutOfRangeException(nameof(format));
            if (entries.Count == 0) throw new InvalidDataException("Il file non contiene voci importabili.");
            return entries;
        }
        catch
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
            throw;
        }
    }

    private static void ReadXml(string content, XmlProfile profile, VaultImportFormat format, Guid destination,
        List<PwEntry> entries, CancellationToken token)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 32 * 1024 * 1024,
            IgnoreComments = true, IgnoreProcessingInstructions = true
        };
        using (var preflight = XmlReader.Create(new StringReader(content), settings))
        {
            try
            {
                int nodes = 0;
                while (preflight.Read())
                {
                    token.ThrowIfCancellationRequested();
                    if (preflight.Depth > 64 || ++nodes > 2_000_000) throw new InvalidDataException("XML troppo profondo o complesso.");
                }
            }
            catch (XmlException ex) { throw new InvalidDataException("XML di importazione non valido.", ex); }
        }
        using var reader = XmlReader.Create(new StringReader(content), settings);
        XDocument doc;
        try { doc = XDocument.Load(reader); }
        catch (XmlException ex) { throw new InvalidDataException("XML di importazione non valido.", ex); }
        XElement root = doc.Root ?? throw new InvalidDataException("Radice XML mancante.");
        if (SpecialXmlFormats.Contains(format))
        {
            ReadSpecialXml(root, format, destination, entries, token);
            return;
        }
        bool Equal(string a, string b) => string.Equals(a, b, format == VaultImportFormat.FlexWalletXml
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        // Password Agent 2 uses different entry fields from version 3.
        bool agent2 = format == VaultImportFormat.PasswordAgentXml && root.Attribute("ver_major") != null;
        // Password Tresor's root differs between releases; its Group/PassItem structure is authoritative.
        if (format != VaultImportFormat.PasswordTresorXml && !Equal(root.Name.LocalName, profile.Root))
            throw new InvalidDataException("Radice XML incompatibile con il formato selezionato.");
        if (root.Name.Namespace != XNamespace.None) throw new InvalidDataException("Namespace XML non supportato.");

        string NameOf(XElement e) => profile.AttributeNames
            ? (string?)e.Attribute("Description") ?? (string?)e.Attribute("name") ?? string.Empty
            : e.Elements().FirstOrDefault(n => Equal(n.Name.LocalName, agent2 ? "name" : profile.GroupName))?.Value ?? string.Empty;

        void Visit(XElement node, IReadOnlyList<string> path, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth > 64) throw new InvalidDataException("Gerarchia XML troppo profonda.");
            foreach (XElement child in node.Elements())
            {
                if (child.Name.Namespace != XNamespace.None) throw new InvalidDataException("Namespace XML non supportato.");
                if (profile.Group.Length > 0 && Equal(child.Name.LocalName, profile.Group))
                {
                    string name = NameOf(child).Trim();
                    if (name.Length == 0 || name.Length > 512) throw new InvalidDataException("Nome gruppo XML non valido.");
                    Visit(child, [.. path, name], depth + 1);
                }
                else if (Equal(child.Name.LocalName, agent2 ? "entry" : profile.Entry))
                {
                    var group = path;
                    if (format == VaultImportFormat.DesktopKnoxXml)
                    {
                        string category = child.Element("Category")?.Value.Trim() ?? string.Empty;
                        if (category.Length > 512) throw new InvalidDataException("Nome gruppo XML non valido.");
                        if (category.Length > 0) group = [category];
                    }
                    var entry = NewEntry(destination, group);
                    entries.Add(entry);
                    CheckCount(entries.Count);
                    if (profile.AttributeNames) SetField(entry, "Title", NameOf(child));
                    if (format == VaultImportFormat.KeePassXXml && child.Element("bin") != null)
                        AddAttachment(entry, child.Element("bindesc")?.Value, child.Element("bin")?.Value);
                    foreach (XElement field in child.Elements())
                    {
                        string key = field.Name.LocalName;
                        if (format == VaultImportFormat.DesktopKnoxXml && key == "Category") continue;
                        if (format == VaultImportFormat.KeePassXXml && key is "bindesc" or "bin") continue;
                        if (profile.AttributeNames && Equal(key, "Field")) key = NameOf(field);
                        else if (profile.AttributeNames && !Equal(key, "Notes"))
                            throw new InvalidDataException("Campo FlexWallet non riconosciuto.");
                        string? target = agent2 ? MapName(key) : profile.Fields.FirstOrDefault(p => Equal(p.Key, key)).Value;
                        if (agent2 && key == "name") target = "Title";
                        if (agent2 && key == "account") target = "UserName";
                        if (agent2 && key == "link") target = "Url";
                        if (agent2 && key == "note") target = "Notes";
                        target ??= profile.AttributeNames ? MapName(key) : null;
                        if (field.HasElements && key == "attachment" && format == VaultImportFormat.PasswordAgentXml)
                        {
                            AddAttachment(entry, field.Element("fileName")?.Value, field.Element("fileBytes")?.Value);
                            continue;
                        }
                        if (field.HasElements)
                        {
                            if (key == "link" && format == VaultImportFormat.KeyFolderXml)
                            {
                                string url = field.Element("url")?.Value ?? string.Empty;
                                if ((string?)field.Element("type") == "mail") url = "mailto:" + url;
                                if (entry.Url.Length == 0) SetField(entry, "Url", url);
                                else AddCustom(entry, field.Element("name")?.Value ?? "Link", url);
                                continue;
                            }
                            if (key is "attachment" or "bin" or "bindesc")
                                throw new InvalidDataException("Allegati del formato sorgente non supportati da questo profilo.");
                            throw new InvalidDataException("Campo XML strutturato non riconosciuto.");
                        }
                        if (target != null)
                        {
                            string value = format == VaultImportFormat.KeePassXXml && key == "comment"
                                ? field.Value.Replace("<br/>", "\n").Replace("<br />", "\n") : field.Value;
                            SetField(entry, target, value);
                        }
                        else if (key is "date_added") SetDate(entry, field.Value, "Created");
                        else if (key is "date_modified") SetDate(entry, field.Value, "Updated");
                        else if (key is "date_expire") SetDate(entry, field.Value, "Expiry");
                        else if (key is "creation" or "dateAdded" or "created") SetDate(entry, field.Value, "Created");
                        else if (key is "lastmod" or "dateModified" or "changed") SetDate(entry, field.Value, "Updated");
                        else if (key is "expire" or "dateExpires") SetDate(entry, field.Value, "Expiry");
                        else if (key == "lastaccess") SetDate(entry, field.Value, "Access");
                        else if (key == "icon" && int.TryParse(field.Value, out int icon) && icon is >= 0 and < 69) entry.IconIndex = icon;
                        else if (key != profile.GroupName) AddCustom(entry, key, field.Value);
                    }
                }
            }
        }
        Visit(root, [], 0);
    }

    private static PwEntry NewEntry(Guid destination, IReadOnlyList<string> path) => new()
    {
        GroupId = destination, SourceGroupSegments = path.Count == 0 ? null : path.ToArray()
    };

    private static string? MapName(string key) => key.Trim().ToLowerInvariant() switch
    {
        "title" or "name" => "Title", "username" or "user name" or "user" or "login" => "UserName",
        "password" or "pass" => "Password", "url" or "website" => "Url", "notes" or "note" or "comment" => "Notes", _ => null
    };

    private static void SetField(PwEntry entry, string field, string value)
    {
        Validate(value);
        switch (field)
        {
            case "Title": entry.Title = value; break;
            case "UserName": entry.UserName = value; break;
            case "Password": entry.Password = value; break;
            case "Url": entry.Url = value; break;
            case "Notes": entry.Notes = entry.Notes.Length == 0 ? value : entry.Notes + "\n" + value; break;
            case "Group": entry.SourceGroupPath = value; break;
            case "Tags": entry.Tags = value; break;
            default: AddCustom(entry, field, value); break;
        }
    }

    private static void AddCustom(PwEntry entry, string key, string value)
    {
        Validate(value);
        if (string.IsNullOrWhiteSpace(value)) return;
        if (string.IsNullOrWhiteSpace(key) || key.Length > 256 || key.Any(char.IsControl) ||
            entry.CustomFields.Any(f => string.Equals(f.Key, key, StringComparison.Ordinal)))
            throw new InvalidDataException("Nome di campo personalizzato non valido o duplicato.");
        entry.CustomFields.Add(new PwCustomField { EntryId = entry.Id, Key = key, Value = value, IsProtected = true });
    }

    private static void Validate(string value)
    {
        if (value.Length > 1_048_576 || value.Any(c => char.IsControl(c) && c is not '\r' and not '\n' and not '\t'))
            throw new InvalidDataException("Campo di importazione non valido o troppo lungo.");
    }

    private static void CheckCount(int count)
    {
        if (count > 100_000) throw new InvalidDataException("Il file contiene troppe voci.");
    }

    private static void SetDate(PwEntry entry, string value, string kind)
    {
        if (string.IsNullOrWhiteSpace(value) || value is "Never" or "0000-00-00T00:00:00") return;
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
            throw new InvalidDataException("Data di importazione non valida.");
        DateTime utc = date.UtcDateTime;
        switch (kind)
        {
            case "Created": entry.CreatedAt = utc; break;
            case "Updated": entry.UpdatedAt = utc; break;
            case "Access": entry.LastAccessAt = utc; break;
            case "Expiry": entry.ExpiryDate = utc; break;
        }
    }

    private static void ReadCsv(string content, VaultImportFormat format, Guid destination, List<PwEntry> entries, CancellationToken token)
    {
        var rows = ImportExportService.ParseCsvRecords(content);
        if (rows.Count == 0) return;
        bool header = format is VaultImportFormat.SteganosCsv or VaultImportFormat.TrueKeyCsv or VaultImportFormat.Whisper32Csv;
        string[] names = header ? rows[0].Select(n => n.Trim()).ToArray() : [];
        if (header && (names.Any(n => n.Length is 0 or > 256 || n.Any(char.IsControl)) ||
            names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length))
            throw new InvalidDataException("Intestazioni CSV non valide o duplicate.");
        if (format == VaultImportFormat.Whisper32Csv && !names.SequenceEqual(
            new[] { "ServiceName", "UserName", "Password", "Memo", "Expire", "StartDate", "DaysToLive" }))
            throw new InvalidDataException("Intestazione Whisper 32 non riconosciuta.");
        if (format is VaultImportFormat.SteganosCsv or VaultImportFormat.TrueKeyCsv &&
            !names.Any(n => n.Equals("title", StringComparison.OrdinalIgnoreCase) || n.Equals("name", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Intestazione CSV del prodotto non riconosciuta.");

        for (int r = header ? 1 : 0; r < rows.Count; r++)
        {
            token.ThrowIfCancellationRequested();
            List<string> row = rows[r];
            if (row.All(string.IsNullOrEmpty)) continue;
            var entry = NewEntry(destination, []);
            entries.Add(entry);
            CheckCount(entries.Count);
            void Field(string name, string value)
            {
                Validate(value);
                if (value.Length == 0) return;
                string? mapped = MapName(name);
                if (mapped != null)
                {
                    bool occupied = mapped switch
                    {
                        "Title" => entry.Title.Length > 0, "UserName" => entry.UserName.Length > 0,
                        "Password" => entry.Password.Length > 0, "Url" => entry.Url.Length > 0, _ => false
                    };
                    if (!occupied) SetField(entry, mapped, value);
                    else AddCustom(entry, name, value);
                }
                else AddCustom(entry, name, value);
            }
            void Width(params int[] sizes)
            {
                if (!sizes.Contains(row.Count)) throw new InvalidDataException($"Numero di colonne non valido al record {r + 1}.");
            }

            switch (format)
            {
                case VaultImportFormat.AnyPasswordCsv:
                    Width(6, 7);
                    SetField(entry, "Title", row[0]); SetField(entry, "UserName", row[1]);
                    SetField(entry, "Password", row[2]); SetField(entry, "Url", row[3]);
                    if (row.Count == 7) AddCustom(entry, "Custom", row[4]);
                    SetField(entry, "Notes", row[^2].Replace("<13>", "").Replace("<10>", "\n"));
                    SetDate(entry, row[^1], "Created"); entry.UpdatedAt = entry.LastAccessAt = entry.CreatedAt;
                    break;
                case VaultImportFormat.PasswordKeeperCsv:
                    Width(5);
                    for (int i = 0; i < 5; i++) SetField(entry, new[] { "Title", "UserName", "Password", "Url", "Notes" }[i], row[i]);
                    break;
                case VaultImportFormat.DataVaultCsv:
                    if (row.Count < 3 || row.Count > 255) throw new InvalidDataException("Record DataVault non valido.");
                    SetField(entry, "Title", row[0]);
                    for (int i = 1; i + 1 < row.Count; i += 2)
                        Field(string.IsNullOrWhiteSpace(row[i]) ? "Notes" : row[i], row[i + 1]);
                    if (row.Count % 2 == 0) SetField(entry, "Notes", row[^1]);
                    break;
                case VaultImportFormat.PasswordsPlusCsv:
                    if (row.Count == 5 || row[0].Equals("Is Template", StringComparison.OrdinalIgnoreCase) || row[0] == "1")
                    { entries.RemoveAt(entries.Count - 1); entry.ClearSecrets(); continue; }
                    Width(34);
                    entry.SourceGroupPath = row[2]; SetField(entry, "Title", row[1]);
                    for (int i = 0; i < 10; i++)
                        if (row[3 + i * 3].Length > 0) Field(row[3 + i * 3], row[4 + i * 3]);
                    SetField(entry, "Notes", row[33]);
                    break;
                case VaultImportFormat.TurboPasswordsCsv:
                    if (row[0].StartsWith("TurboPasswords CSV Export File", StringComparison.Ordinal) ||
                        (row.Count >= 2 && row[0] == "Category" && row[1] == "Type"))
                    { entries.RemoveAt(entries.Count - 1); entry.ClearSecrets(); continue; }
                    if (row.Count < 24) throw new InvalidDataException("Record TurboPasswords non valido.");
                    entry.SourceGroupPath = row[0];
                    for (int i = 0; i < 6; i++)
                    {
                        string key = row[2 + 2 * i];
                        if (key == "Description" || (key == "Name" && row[1] is "Contact" or "Personal Info") ||
                            (key == "Company" && row[1] is "Membership" or "Insurance")) key = "Title";
                        else if (key == "SSN") key = "UserName";
                        Field(key.Length == 0 ? "Notes" : key, row[3 + 2 * i]);
                    }
                    SetField(entry, "Notes", row[20]);
                    AddCustom(entry, "Login URL", row[21]);
                    break;
                case VaultImportFormat.Whisper32Csv:
                    Width(7);
                    SetField(entry, "Title", row[0]); SetField(entry, "UserName", row[1]);
                    SetField(entry, "Password", row[2]); SetField(entry, "Notes", row[3]);
                    if (!bool.TryParse(row[4], out bool expires) ||
                        !DateTime.TryParseExact(row[5], "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTime start) ||
                        !double.TryParse(row[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double days) ||
                        !double.IsFinite(days) || days < 0 || days > 365000)
                        throw new InvalidDataException("Date Whisper 32 non valide.");
                    entry.UpdatedAt = entry.LastAccessAt = start.ToUniversalTime();
                    if (expires) entry.ExpiryDate = entry.UpdatedAt.AddDays(days);
                    AddCustom(entry, "Days To Live", row[6]);
                    break;
                case VaultImportFormat.SteganosCsv:
                case VaultImportFormat.TrueKeyCsv:
                    Width(names.Length);
                    for (int i = 0; i < names.Length; i++)
                    {
                        string key = names[i], value = row[i];
                        if (format == VaultImportFormat.SteganosCsv)
                        {
                            value = value.Replace("<COMMA>", ",").Replace("<-N/L-/>", "\n");
                            switch (key.ToLowerInvariant())
                            {
                                case "category": entry.SourceGroupPath = value; continue;
                                case "tags": case "keyword": entry.Tags = value; continue;
                                case "lastmodified":
                                    if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long unix))
                                        throw new InvalidDataException("Data Steganos non valida.");
                                    entry.UpdatedAt = DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime; continue;
                                case "type": case "username_field": case "password_field": case "autofill":
                                case "autofillenabled": case "last_password_change": continue;
                                case "iban": case "card_number": case "name": case "firstname": key = "UserName"; break;
                                case "banking_pin": case "card_pin": key = "Password"; break;
                                case "email": key = "E-Mail"; break;
                            }
                        }
                        else
                        {
                            switch (key.ToLowerInvariant())
                            {
                                case "autologin": case "protectedwithpassword": case "subdomainonly": case "type":
                                case "tk_export_version": case "kind": continue;
                                case "cardholder": case "email": case "login": key = "UserName"; break;
                                case "website": key = "Url"; break;
                                case "memo": case "note": case "document_content": key = "Notes"; break;
                            }
                        }
                        Field(key, value);
                    }
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(format));
            }
        }
    }
}
