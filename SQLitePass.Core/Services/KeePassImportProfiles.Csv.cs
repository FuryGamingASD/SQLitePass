using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    private static readonly IReadOnlySet<VaultImportFormat> ExtendedCsvFormats = new HashSet<VaultImportFormat>
    {
        VaultImportFormat.MSecureCsv, VaultImportFormat.NetworkPasswordCsv,
        VaultImportFormat.OnePasswordProCsv, VaultImportFormat.SplashIdCsv
    };

    private static List<List<string>> Delimited(string text, char delimiter, bool quotes, CancellationToken token)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var field = new System.Text.StringBuilder();
        bool quoted = false, closed = false, started = false;
        void EndField() { row.Add(field.ToString()); field.Clear(); closed = false; started = false;
            if (row.Count > 1024) throw new InvalidDataException("Troppe colonne."); }
        void EndRow() { EndField(); if (row.Any(s => s.Length > 0)) rows.Add(row); row = new();
            if (rows.Count > 100_001) throw new InvalidDataException("Troppi record."); }
        for (int i = 0; i < text.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            char c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else { quoted = false; closed = true; }
                }
                else field.Append(c);
            }
            else if (c == delimiter) EndField();
            else if (c is '\r' or '\n') { if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++; EndRow(); }
            else if (quotes && c == '"' && !started && !closed) { quoted = true; started = true; }
            else
            {
                if (closed) throw new InvalidDataException("Carattere dopo un campo delimitato.");
                field.Append(c); started = true;
            }
            if (field.Length > 1_048_576) throw new InvalidDataException("Campo delimitato troppo lungo.");
        }
        if (quoted) throw new InvalidDataException("Campo delimitato incompleto.");
        if (started || closed || row.Count > 0) EndRow();
        return rows;
    }

    private static void ReadExtendedCsv(string content, VaultImportFormat format, Guid destination,
        List<PwEntry> entries, CancellationToken token)
    {
        PwEntry Add(string group, string title)
        {
            Validate(group); Validate(title);
            if (group.Length > 512 || group.Any(char.IsControl)) throw new InvalidDataException("Gruppo CSV non valido.");
            var e = NewEntry(destination, group.Length == 0 ? [] : [group]);
            entries.Add(e); CheckCount(entries.Count); SetField(e, "Title", title); return e;
        }
        static void Put(PwEntry e, string key, string value)
        {
            if (value.Length == 0) return;
            if (key is "Title" or "UserName" or "Password" or "Url" or "Notes") SetField(e, key, value);
            else AddCustom(e, key, value);
        }
        static string Unescape(string s) => s.Replace(@"\\n", "\u0001").Replace(@"\n", "\n").Replace("\u0001", @"\n");
        if (format == VaultImportFormat.NetworkPasswordCsv)
        {
            string group = "";
            foreach (var row in Delimited(content, ',', false, token))
            {
                token.ThrowIfCancellationRequested();
                var v = row.Select(s => s.Replace("#44", ",").Replace("#13", "\n")).ToArray();
                if (v[0].StartsWith('\\')) { group = v[0].Trim('\\'); continue; }
                if (v.Length > 8) throw new InvalidDataException("Record Network Password non valido.");
                var e = Add(group, v[0]);
                string[] keys = ["Title", "UserName", "Password", "Url", "Notes", "Custom 1", "Custom 2", "Custom 3"];
                for (int i = 1; i < v.Length; i++) Put(e, keys[i], v[i]);
            }
            return;
        }
        if (format == VaultImportFormat.OnePasswordProCsv)
        {
            foreach (var v in Delimited(content, '\t', true, token))
            {
                token.ThrowIfCancellationRequested();
                if (v[0] == "Bezeichnung" || v[0] == "Title" && v.Count > 1 && v[1] == "User/ID") continue;
                if (v.Count is not (10 or 11)) throw new InvalidDataException("Record 1Password Pro non valido.");
                int o = v.Count == 11 ? 1 : 0;
                var e = Add(v[8 + o], v[o].Replace(@"\r", "").Replace(@"\n", "\n"));
                string Word(int i) => v[i + o].Replace(@"\r", "").Replace(@"\n", "\n");
                SetField(e, "UserName", Word(1)); SetField(e, "Password", Word(2)); SetField(e, "Url", Word(3));
                SetField(e, "Notes", Word(5)); AddCustom(e, "Password 2", Word(6));
                void Date(string value, string kind)
                {
                    if (value.Length == 0 || value.Equals("nie", StringComparison.OrdinalIgnoreCase) || value.Equals("never", StringComparison.OrdinalIgnoreCase)) return;
                    string[] parts = value.Split(['.', ' ', '-', ':', '\t'], StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length is not (3 or 6) || !parts.All(p => int.TryParse(p, out _)))
                        throw new InvalidDataException("Data 1Password Pro non valida.");
                    try
                    {
                        var date = new DateTime(int.Parse(parts[2]), int.Parse(parts[1]), int.Parse(parts[0]),
                            parts.Length == 6 ? int.Parse(parts[3]) : 0, parts.Length == 6 ? int.Parse(parts[4]) : 0,
                            parts.Length == 6 ? int.Parse(parts[5]) : 0, DateTimeKind.Local).ToUniversalTime();
                        if (kind == "Created") e.CreatedAt = e.UpdatedAt = e.LastAccessAt = date; else e.ExpiryDate = date;
                    }
                    catch (ArgumentOutOfRangeException ex) { throw new InvalidDataException("Data 1Password Pro non valida.", ex); }
                }
                Date(Word(4), "Created"); Date(Word(7), "Expiry");
                foreach (string part in Word(9).Split("|~#~|", StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] fields = part.Split('|');
                    if (fields.Length < 3) throw new InvalidDataException("Campo 1Password Pro non valido.");
                    AddCustom(e, fields[1], string.Join('|', fields.Skip(2)));
                }
            }
            return;
        }
        if (format == VaultImportFormat.MSecureCsv)
        {
            bool v6 = content.Count(c => c == ',') >= content.Count(c => c == ';');
            foreach (var v in Delimited(content, v6 ? ',' : ';', true, token))
            {
                token.ThrowIfCancellationRequested();
                if (v6)
                {
                    if (v.Count < 4) throw new InvalidDataException("Record mSecure non valido.");
                    string[] title = Pipe(v[0]); if (title.Length != 2) throw new InvalidDataException("Titolo mSecure non valido.");
                    var e = Add("", Unescape(title[0])); e.Tags = Unescape(v[2]); SetField(e, "Notes", Unescape(v[3]));
                    foreach (string field in v.Skip(4))
                    {
                        string[] f = Pipe(field);
                        if (f.Length != 3 || !int.TryParse(f[1], out int type)) throw new InvalidDataException("Campo mSecure non valido.");
                        string key = type switch { 2 => "Url", 5 or 7 => "UserName", 8 or 9 => "Password", _ => f[0] };
                        if (key == "UserName" && e.UserName.Length > 0 || key == "Password" && e.Password.Length > 0 ||
                            key == "Url" && e.Url.Length > 0) key = f[0];
                        Put(e, key.Length == 0 ? "Notes" : key, Unescape(f[2]));
                    }
                }
                else
                {
                    if (v.Count < 3) throw new InvalidDataException("Record mSecure legacy non valido.");
                    var e = Add(v[0], v[2]); if (v.Count > 3) SetField(e, "Notes", Unescape(v[3]));
                    string[] keys = LegacySecureKeys(v[1]);
                    for (int i = 4; i < v.Count; i++) Put(e, i - 4 < keys.Length ? keys[i - 4] : "Field " + (i - 3), Unescape(v[i]));
                }
            }
            return;
        }
        if (format == VaultImportFormat.SplashIdCsv)
        {
            foreach (var row in Delimited(content, ',', true, token))
            {
                token.ThrowIfCancellationRequested();
                if (row.Count == 1) continue;
                List<string> v = row;
                if (v.Count == 9) v = [.. v.Take(7), "", "", "", "", v[7], v[8]];
                if (v.Count != 13) throw new InvalidDataException("Record SplashID non valido.");
                string type = v[0], group = v[12].Length > 0 ? v[12] : type;
                string[] keys = SplashKeys(type);
                string Word(string s) => s.Replace('\u000b', '\n');
                var e = Add(group, Word(v[1])); e.Tags = type;
                for (int i = 1; i < 9; i++) Put(e, i < keys.Length ? keys[i] : "Field " + (i + 1), Word(v[i + 1]));
                SetField(e, "Notes", Word(v[11]));
                if (DateTime.TryParse(v[10], System.Globalization.CultureInfo.GetCultureInfo("en-US"),
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var date)) e.UpdatedAt = e.LastAccessAt = date.ToUniversalTime();
            }
            return;
        }
        throw new ArgumentOutOfRangeException(nameof(format));
    }

    private static string[] Pipe(string s) => s.Replace("||", "\u0001").Split('|').Select(p => p.Replace("\u0001", "|")).ToArray();

    private static string[] LegacySecureKeys(string type) => type switch
    {
        "Bank Accounts" => ["UserName","Password","Name","Branch","Phone No."],
        "Birthdays" => ["UserName"], "Calling Cards" or "Social Security" or "Voice Mail" => ["UserName","Password"],
        "Clothes Size" => ["Shirt Size","Pant Size","Shoe Size","Dress Size"],
        "Combinations" => ["Password"], "Credit Cards" => ["UserName","Expiration","Name","Password","Bank","Security Code"],
        "Email Accounts" => ["UserName","Password","POP3 Host","SMTP Host"],
        "Frequent Flyer" => ["Number","Url","UserName","Password","Mileage"],
        "Identity" => ["UserName","UserName","Nick Name","Company","UserName","Address","Address 2","City","State","Country","Zip","Home Phone","Office Phone","Mobile Phone","E-Mail","E-Mail 2","Skype","Url"],
        "Insurance" => ["UserName","Group No.","Insured","Date","Phone No."],
        "Memberships" => ["Password","UserName","Date"], "Note" => [],
        "Passport" => ["UserName","Password","Type","Issuing Country","Issuing Authority","Nationality","Expiration","Place of Birth"],
        "Prescriptions" => ["RX Number","UserName","Doctor","Pharmacy","Phone No."],
        "Registration Codes" => ["UserName","Date"], "Vehicle Info" => ["UserName","Password","Date Purchased","Tire Size"],
        "Web Logins" => ["Url","UserName","Password"], _ => []
    };
    private static string[] SplashKeys(string type) => type switch
    {
        "Addresses" => ["Title","Notes","Notes","Notes","Notes","Notes","Notes","UserName","Notes"],
        "Bank Accounts" or "Bank Accts" => ["Title","UserName","Password","Name","Branch","Phone #"],
        "Birthdays" or "Emergency Info" or "Phone Numbers" => ["Title","UserName"],
        "Calling Cards" or "Voice Mail" => ["Title","UserName","Password"],
        "Clothes Size" => ["Title","Shirt Size","Pant Size","Shoe Size","Dress Size","Ring Size"],
        "Combinations" => ["Title","Password"],
        "Credit Cards" => ["Title","UserName","Expiry Date","Name","Password","Bank"],
        "Email Accounts" or "Email Accts" => ["Title","UserName","Password","POP3 Host","SMTP Host"],
        "Files" => ["Title","Notes","UserName","Date"], "Frequent Flyer" => ["Title","UserName","Name","Date"],
        "Identification" => ["Title","Password","UserName","Date"],
        "Insurance" => ["Title","Password","UserName","Insured","Date","Phone #"],
        "Memberships" => ["Title","Password","UserName","Date"],
        "Prescriptions" => ["Title","Password","UserName","Doctor","Pharmacy","Phone #"],
        "Serial Numbers" => ["Title","Password","Date","Reseller"],
        "Servers" or "Web Logins" => ["Title","UserName","Password","Url"],
        "Vehicle Info" or "Vehicles" => ["Title","UserName","Password","Insurance","Year"], _ => []
    };
}
