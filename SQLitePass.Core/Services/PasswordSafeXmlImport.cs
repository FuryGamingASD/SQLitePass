using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class ImportExportService
{
    private const int PasswordSafeMaximumEntries = 100_000;
    private const int PasswordSafeMaximumFieldLength = 1_048_576;
    private const int PasswordSafeMaximumCustomFields = 256;

    /// <summary>
    /// Imports the bounded plaintext XML interchange format emitted by Password Safe.
    /// Only credential fields are projected; unsupported source fields are retained as
    /// protected custom fields and are never interpreted as executable Auto-Type data.
    /// </summary>
    public static List<PwEntry> ImportFromPasswordSafeXml(string content, Guid defaultGroupId)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > 32 * 1024 * 1024)
            throw new InvalidDataException("Il file Password Safe XML supera 32 MB.");

        XDocument document;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
                IgnoreComments = true,
                IgnoreWhitespace = false
            };
            using var reader = XmlReader.Create(new StringReader(content), settings);
            document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException error)
        {
            throw new InvalidDataException("Il file Password Safe XML non è valido.", error);
        }

        XElement root = document.Root ?? throw new InvalidDataException("Il file Password Safe XML non contiene una radice.");
        if (!root.Name.LocalName.Equals("passwordsafe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Il file XML non è un export Password Safe riconoscibile.");

        string? delimiter = root.Attribute("delimiter")?.Value;
        if (delimiter is not { Length: 1 } || char.IsControl(delimiter[0]))
            throw new InvalidDataException("Il file Password Safe deve specificare un delimitatore valido.");

        var result = new List<PwEntry>();
        try
        {
            foreach (XElement element in root.Elements().Where(IsElement("entry")))
            {
                if (result.Count >= PasswordSafeMaximumEntries)
                    throw new InvalidDataException("Il file Password Safe contiene troppe voci.");

                PwEntry entry = ParsePasswordSafeEntry(element, defaultGroupId);
                result.Add(entry);
            }

            if (result.Count == 0)
                throw new InvalidDataException("Il file Password Safe non contiene voci importabili.");
            return result;
        }
        catch
        {
            foreach (PwEntry entry in result) entry.ClearSecrets();
            result.Clear();
            throw;
        }
    }

    private static PwEntry ParsePasswordSafeEntry(XElement element, Guid defaultGroupId)
    {
        string title = RequiredPasswordSafeValue(element, "title");
        string password = RequiredPasswordSafeValue(element, "password");
        string group = OptionalPasswordSafeValue(element, "group");
        string username = OptionalPasswordSafeValue(element, "username");
        string url = OptionalPasswordSafeValue(element, "url");
        string notes = OptionalPasswordSafeValue(element, "notes");
        DateTime created = ReadPasswordSafeDate(element, "ctimex") ?? DateTime.UtcNow;
        DateTime updated = ReadPasswordSafeDate(element, "pmtimex") ?? created;
        DateTime? lastAccess = ReadPasswordSafeDate(element, "atimex");
        DateTime? expiry = ReadPasswordSafeDate(element, "xtimex");
        var entry = new PwEntry
        {
            Id = Guid.NewGuid(),
            GroupId = defaultGroupId,
            Title = string.IsNullOrWhiteSpace(title) ? "Password Safe entry" : title,
            UserName = username,
            Password = password,
            Url = url,
            Notes = notes,
            CreatedAt = created,
            UpdatedAt = updated,
            LastAccessAt = lastAccess ?? updated,
            ExpiryDate = expiry,
            SourceGroupPath = NormalizePasswordSafeGroup(group),
            SourceGroupSegments = SplitPasswordSafeGroup(group)
        };

        AddPasswordSafeField(entry, element, "twofactorkey", "TwoFactorKey");
        AddPasswordSafeField(entry, element, "email", "Email");
        AddPasswordSafeField(entry, element, "autotype", "AutoType");
        AddPasswordSafeField(entry, element, "runcommand", "RunCommand");
        AddPasswordSafeField(entry, element, "symbols", "PasswordSymbols");
        AddPasswordSafeField(entry, element, "kbshortcut", "KeyboardShortcut");
        AddPasswordSafeCustomFields(entry, element.Element("custom_fields"));
        ValidatePasswordSafeEntry(entry);
        return entry;
    }

    private static void AddPasswordSafeField(PwEntry entry, XElement element, string sourceName, string fieldName)
    {
        string value = OptionalPasswordSafeValue(element, sourceName);
        if (value.Length == 0) return;
        AddPasswordSafeCustomField(entry, $"PasswordSafe.{fieldName}", value, protectedValue: true);
    }

    private static void AddPasswordSafeCustomFields(PwEntry entry, XElement? fields)
    {
        if (fields == null) return;
        foreach (XElement field in fields.Elements().Where(IsElement("custom_field")))
        {
            string name = RequiredPasswordSafeValue(field, "name");
            string value = RequiredPasswordSafeValue(field, "value");
            if (name.Length > 256 || name.Any(char.IsControl))
                throw new InvalidDataException("Il nome di un campo Password Safe non è valido.");
            bool isProtected = ReadPasswordSafeBoolean(field, "sensitive");
            AddPasswordSafeCustomField(entry, $"PasswordSafe.Custom.{name}", value, isProtected);
        }
    }

    private static void AddPasswordSafeCustomField(PwEntry entry, string name, string value, bool protectedValue)
    {
        if (entry.CustomFields.Count >= PasswordSafeMaximumCustomFields)
            throw new InvalidDataException("La voce Password Safe contiene troppi campi personalizzati.");
        if (name.Length > 256 || name.Any(char.IsControl) || value.Length > PasswordSafeMaximumFieldLength ||
            value.Any(character => character is '\0' or '\uFFFD'))
            throw new InvalidDataException("Un campo Password Safe supera i limiti consentiti.");
        if (entry.CustomFields.Any(field => field.Key.Equals(name, StringComparison.Ordinal)))
            throw new InvalidDataException("Il file Password Safe contiene campi personalizzati duplicati.");
        entry.CustomFields.Add(new PwCustomField
        {
            EntryId = entry.Id,
            Key = name,
            Value = value,
            IsProtected = protectedValue
        });
    }

    private static void ValidatePasswordSafeEntry(PwEntry entry)
    {
        if (entry.Title.Length > 256 || entry.UserName.Length > PasswordSafeMaximumFieldLength ||
            entry.Password.Length > PasswordSafeMaximumFieldLength || entry.Url.Length > 4096 ||
            entry.Notes.Length > PasswordSafeMaximumFieldLength ||
            new[] { entry.Title, entry.UserName, entry.Password, entry.Url, entry.Notes }.Any(value => value.Any(char.IsControl)))
            throw new InvalidDataException("Una voce Password Safe supera i limiti dei campi.");
        if (entry.ExpiryDate is { } expiry && expiry < entry.CreatedAt)
            throw new InvalidDataException("La scadenza Password Safe precede la creazione della voce.");
    }

    private static string RequiredPasswordSafeValue(XElement element, string name)
    {
        XElement? child = element.Elements().SingleOrDefault(IsElement(name));
        if (child == null) throw new InvalidDataException($"Il campo Password Safe {name} è obbligatorio.");
        string value = child.Value;
        if (value.Any(character => character is '\0' or '\uFFFD'))
            throw new InvalidDataException($"Il campo Password Safe {name} non è valido.");
        return value;
    }

    private static string OptionalPasswordSafeValue(XElement element, string name) =>
        element.Elements().SingleOrDefault(IsElement(name))?.Value ?? string.Empty;

    private static DateTime? ReadPasswordSafeDate(XElement element, string name)
    {
        string value = OptionalPasswordSafeValue(element, name);
        if (value.Length == 0) return null;
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind | DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed))
            throw new InvalidDataException($"La data Password Safe {name} non è valida.");
        return parsed.UtcDateTime;
    }

    private static bool ReadPasswordSafeBoolean(XElement element, string name)
    {
        string value = OptionalPasswordSafeValue(element, name);
        if (value.Length == 0) return false;
        return value switch
        {
            "1" or "true" or "True" or "TRUE" => true,
            "0" or "false" or "False" or "FALSE" => false,
            _ => throw new InvalidDataException($"Il valore booleano Password Safe {name} non è valido.")
        };
    }

    private static string NormalizePasswordSafeGroup(string group) =>
        string.Join('/', SplitPasswordSafeGroup(group));

    private static IReadOnlyList<string> SplitPasswordSafeGroup(string group) =>
        group.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(segment => segment.Replace('/', '_').Replace('\\', '_'))
            .Where(segment => segment.Length > 0)
            .ToArray();

    private static Func<XElement, bool> IsElement(string name) =>
        element => element.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);
}
