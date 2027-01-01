using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class ImportExportService
{
    private const int MaximumKeePassXml1Entries = 100_000;
    private const int MaximumKeePassXml1Depth = 32;
    private const int MaximumKeePassXml1TextLength = 1_048_576;

    /// <summary>Imports the plaintext KeePass 1.x XML exchange format.</summary>
    public static List<PwEntry> ImportFromKeePassXml1(string xml, Guid defaultGroupId,
        CancellationToken cancellationToken = default) =>
        ImportFromKeePassXml1(xml, defaultGroupId, out _, cancellationToken);

    private static List<PwEntry> ImportFromKeePassXml1(string xml, Guid defaultGroupId,
        out int unsupportedFields, CancellationToken cancellationToken)
    {
        unsupportedFields = 0;
        ArgumentNullException.ThrowIfNull(xml);
        if (xml.Length > MaximumKeePassXmlBytes || System.Text.Encoding.UTF8.GetByteCount(xml) > MaximumKeePassXmlBytes)
            throw new InvalidDataException("L’XML KeePass 1.x supera il limite di importazione di 32 MiB.");

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumKeePassXmlBytes,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        };
        using (var depthReader = XmlReader.Create(new StringReader(xml), settings))
        {
            while (depthReader.Read())
                if (depthReader.Depth > MaximumKeePassXml1Depth)
                    throw new InvalidDataException("L’XML KeePass 1.x supera la profondità strutturale supportata.");
        }

        using var stringReader = new StringReader(xml);
        using var reader = XmlReader.Create(stringReader, settings);
        XDocument document = XDocument.Load(reader, LoadOptions.None);
        XElement root = document.Root ?? throw new InvalidDataException("Il file XML KeePass 1.x è vuoto.");
        if (root.Name != XName.Get("pwlist"))
            throw new InvalidDataException("Il file non è un’esportazione XML KeePass 1.x.");

        // Count discarded elements and attributes without retaining their names or values.
        var supported = new HashSet<XName>(new[] { "title", "username", "password", "url", "notes",
            "group", "uuid", "image", "creationtime", "lastmodtime", "lastaccesstime", "expiretime" }
            .Select(name => XName.Get(name)));
        unsupportedFields += root.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration);
        unsupportedFields += root.Elements().Count(element => element.Name != XName.Get("pwentry"));
        foreach (XElement entry in root.Elements("pwentry"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            unsupportedFields += entry.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration);
            var seen = new HashSet<XName>();
            foreach (XElement field in entry.Elements())
            {
                if (!supported.Contains(field.Name))
                {
                    unsupportedFields++;
                    continue;
                }
                if (!seen.Add(field.Name) || field.HasElements)
                    throw new InvalidDataException("L’XML KeePass 1.x contiene campi duplicati o strutturati non validi.");
                unsupportedFields += field.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration &&
                    !(field.Name == XName.Get("group") && attribute.Name == XName.Get("tree")) &&
                    !(field.Name == XName.Get("expiretime") && attribute.Name == XName.Get("expires")));
                if (field.Name == XName.Get("expiretime") && field.Attribute("expires") is { } expires &&
                    !bool.TryParse(expires.Value, out _))
                    throw new InvalidDataException("L’indicatore di scadenza XML KeePass 1.x non è valido.");
            }
        }

        var entries = new List<PwEntry>();
        var nextEntryOrderByGroup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (XElement element in root.Elements("pwentry"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entries.Count >= MaximumKeePassXml1Entries)
                    throw new InvalidDataException("Il file XML KeePass 1.x supera il limite di 100.000 voci.");
                PwEntry entry = ReadKeePassXml1Entry(element, defaultGroupId);
                string groupKey = string.Join("\0", entry.SourceGroupSegments ?? Array.Empty<string>());
                nextEntryOrderByGroup.TryGetValue(groupKey, out int nextOrder);
                entry.KeePassSortOrder = nextOrder;
                nextEntryOrderByGroup[groupKey] = checked(nextOrder + 1);
                entries.Add(entry);
            }
            return entries;
        }
        catch
        {
            foreach (PwEntry entry in entries) entry.ClearSecrets();
            entries.Clear();
            throw;
        }
    }

    private static PwEntry ReadKeePassXml1Entry(XElement element, Guid defaultGroupId)
    {
        string title = Text("title");
        string userName = Text("username");
        string password = Text("password");
        string url = Text("url");
        string notes = Text("notes");
        string group = Text("group");
        string tree = element.Element("group")?.Attribute("tree")?.Value ?? string.Empty;
        IReadOnlyList<string> groupSegments = GroupSegments(tree, group);
        Guid id = ReadUuid1(Text("uuid"));
        DateTime created = ReadDate1("creationtime") ?? DateTime.UtcNow;
        DateTime updated = ReadDate1("lastmodtime") ?? created;
        DateTime accessed = ReadDate1("lastaccesstime") ?? updated;
        DateTime? expiry = null;
        XElement? expire = element.Element("expiretime");
        if (expire?.Attribute("expires")?.Value.Equals("true", StringComparison.OrdinalIgnoreCase) == true)
            expiry = ParseDate1(expire.Value, "expiretime");
        int icon = ParseInteger1(Text("image"), "image", 0, 0, 68);

        return new PwEntry
        {
            Id = id,
            GroupId = defaultGroupId,
            SourceGroupPath = string.Join('/', groupSegments),
            SourceGroupSegments = groupSegments.ToArray(),
            Title = title,
            UserName = userName,
            Password = password,
            Url = url,
            Notes = notes,
            IconIndex = icon,
            CreatedAt = created,
            UpdatedAt = updated,
            LastAccessAt = accessed,
            ExpiryDate = expiry
        };

        string Text(string name)
        {
            string value = element.Element(name)?.Value ?? string.Empty;
            if (value.Length > MaximumKeePassXml1TextLength)
                throw new InvalidDataException($"Il campo XML KeePass 1.x {name} supera il limite di testo.");
            return value;
        }

        DateTime? ReadDate1(string name) => element.Element(name) is { } date ? ParseDate1(date.Value, name) : null;
    }

    private static IReadOnlyList<string> GroupSegments(string tree, string group)
    {
        IEnumerable<string> segments = string.IsNullOrWhiteSpace(tree) ? [] : tree.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var result = segments.ToList();
        if (!string.IsNullOrWhiteSpace(group)) result.Add(group.Trim());
        if (result.Count == 0) result.Add("General");
        if (result.Any(segment => segment.Length > 256 || segment.Any(char.IsControl)))
            throw new InvalidDataException("L’XML KeePass 1.x contiene un nome di gruppo non valido.");
        return result;
    }

    private static Guid ReadUuid1(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Guid.NewGuid();
        if (value.Length != 32 || !Guid.TryParseExact(value, "N", out Guid id))
            throw new InvalidDataException("L’XML KeePass 1.x contiene un UUID non valido.");
        return id;
    }

    private static DateTime ParseDate1(string value, string field)
    {
        if (!DateTime.TryParseExact(value.Trim(), ["yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"],
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime result))
            throw new InvalidDataException($"La data XML KeePass 1.x {field} non è valida.");
        return result;
    }

    private static int ParseInteger1(string value, string field, int fallback, int minimum, int maximum)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int result) || result < minimum || result > maximum)
            throw new InvalidDataException($"Il campo XML KeePass 1.x {field} non è valido.");
        return result;
    }
}
