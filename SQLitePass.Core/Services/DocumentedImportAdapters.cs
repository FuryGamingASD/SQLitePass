using System.Globalization;
using System.Text.Json;

using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class ImportExportService
{
    private const int DocumentedImportMaximumEntries = 100_000;
    private const int DocumentedImportMaximumDepth = 64;
    private const int DocumentedImportMaximumFieldLength = 1_048_576;

    /// <summary>Imports the unencrypted JSON export emitted by Enpass.</summary>
    public static List<PwEntry> ImportFromEnpassJson(string content, Guid defaultGroupId)
    {
        ArgumentNullException.ThrowIfNull(content);
        using JsonDocument document = ParseDocumentedJson(content, "Enpass");
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("items", out JsonElement items) || items.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("L'esportazione Enpass deve contenere un array items.");

        var folders = ReadEnpassFolders(document.RootElement);
        var result = new List<PwEntry>(Math.Min(items.GetArrayLength(), DocumentedImportMaximumEntries));
        try
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (result.Count >= DocumentedImportMaximumEntries)
                    throw new InvalidDataException("L'esportazione Enpass contiene troppe voci.");
                if (item.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Una voce Enpass non è un oggetto JSON.");

                PwEntry entry = ParseEnpassItem(item, folders, defaultGroupId);
                result.Add(entry);
            }
            if (result.Count == 0) throw new InvalidDataException("L'esportazione Enpass non contiene voci importabili.");
            return result;
        }
        catch
        {
            foreach (PwEntry entry in result) entry.ClearSecrets();
            result.Clear();
            throw;
        }
    }

    /// <summary>Imports a Firefox Places JSON bookmark backup as URL-only entries.</summary>
    public static List<PwEntry> ImportFromMozillaBookmarksJson(string content, Guid defaultGroupId)
    {
        ArgumentNullException.ThrowIfNull(content);
        using JsonDocument document = ParseDocumentedJson(content, "Mozilla Bookmarks");
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Il backup Mozilla Bookmarks deve avere una radice JSON oggetto.");

        var result = new List<PwEntry>();
        try
        {
            VisitMozillaBookmarkNode(document.RootElement, [], result, defaultGroupId, 0);
            if (result.Count == 0) throw new InvalidDataException("Il backup Mozilla Bookmarks non contiene segnalibri importabili.");
            return result;
        }
        catch
        {
            foreach (PwEntry entry in result) entry.ClearSecrets();
            result.Clear();
            throw;
        }
    }

    /// <summary>Imports the legacy Firefox Password Exporter CSV format.</summary>
    public static List<PwEntry> ImportFromFirefoxPasswordExporterCsv(string content, Guid defaultGroupId)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > 32 * 1024 * 1024) throw new InvalidDataException("Il file Password Exporter supera 32 MB.");
        if (content.Split('\n').Any(line => line.TrimStart().StartsWith('#') && line.Contains("Encrypted:", StringComparison.OrdinalIgnoreCase) && line.Contains("true", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Il file Password Exporter cifrato/obfuscato non è supportato.");
        string csv = string.Join('\n', content.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));
        var records = ParseCsvRecords(csv);
        if (records.Count <= 1) throw new InvalidDataException("Il file Password Exporter non contiene voci.");

        string[] required = ["hostname", "username", "password", "formsubmiturl", "httprealm", "usernamefield", "passwordfield"];
        var columns = records[0].Select(NormalizeDocumentedHeader).ToArray();
        var indexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < columns.Length; index++)
        {
            if (!indexes.TryAdd(columns[index], index)) throw new InvalidDataException("Il file Password Exporter contiene intestazioni duplicate.");
        }
        if (required.Any(column => !indexes.ContainsKey(column)))
            throw new InvalidDataException("Il file Password Exporter non ha le intestazioni richieste.");

        var result = new List<PwEntry>(Math.Min(records.Count - 1, DocumentedImportMaximumEntries));
        try
        {
            for (int rowIndex = 1; rowIndex < records.Count; rowIndex++)
            {
                if (result.Count >= DocumentedImportMaximumEntries) throw new InvalidDataException("Il file Password Exporter contiene troppe voci.");
                string[] row = records[rowIndex].ToArray();
                if (row.Length != columns.Length) throw new InvalidDataException($"CSV Password Exporter non valido alla riga {rowIndex + 1}.");
                string hostname = row[indexes["hostname"]];
                string username = row[indexes["username"]];
                string password = row[indexes["password"]];
                ValidateDocumentedText(hostname, 4096, "hostname");
                ValidateDocumentedText(username, DocumentedImportMaximumFieldLength, "username");
                ValidateDocumentedText(password, DocumentedImportMaximumFieldLength, "password");
                if (hostname.Length == 0 && username.Length == 0 && password.Length == 0) continue;

                string title = DeriveDocumentedTitle(hostname, username);
                string formSubmitUrl = row[indexes["formsubmiturl"]];
                string realm = row[indexes["httprealm"]];
                string usernameField = row[indexes["usernamefield"]];
                string passwordField = row[indexes["passwordfield"]];
                ValidateDocumentedText(formSubmitUrl, 4096, "formSubmitURL");
                ValidateDocumentedText(realm, 4096, "httpRealm");
                ValidateDocumentedText(usernameField, 256, "usernameField");
                ValidateDocumentedText(passwordField, 256, "passwordField");
                var notes = new List<string>();
                if (formSubmitUrl.Length > 0) notes.Add($"formSubmitURL: {formSubmitUrl}");
                if (realm.Length > 0) notes.Add($"httpRealm: {realm}");
                if (usernameField.Length > 0) notes.Add($"usernameField: {usernameField}");
                if (passwordField.Length > 0) notes.Add($"passwordField: {passwordField}");
                result.Add(new PwEntry
                {
                    Id = Guid.NewGuid(), GroupId = defaultGroupId, Title = title, UserName = username, Password = password,
                    Url = hostname, Notes = string.Join('\n', notes), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
                });
            }
            if (result.Count == 0) throw new InvalidDataException("Il file Password Exporter non contiene credenziali importabili.");
            return result;
        }
        catch
        {
            foreach (PwEntry entry in result) entry.ClearSecrets();
            result.Clear();
            throw;
        }
    }

    private static JsonDocument ParseDocumentedJson(string content, string format)
    {
        if (content.Length > 32 * 1024 * 1024) throw new InvalidDataException($"Il file {format} supera 32 MB.");
        try
        {
            return JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = DocumentedImportMaximumDepth, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        }
        catch (JsonException error) { throw new InvalidDataException($"Il file {format} non è un JSON valido.", error); }
    }

    private static Dictionary<string, string> ReadEnpassFolders(JsonElement root)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!root.TryGetProperty("folders", out JsonElement folders)) return result;
        if (folders.ValueKind != JsonValueKind.Array || folders.GetArrayLength() > DocumentedImportMaximumEntries)
            throw new InvalidDataException("Le cartelle Enpass non sono valide o sono troppe.");
        foreach (JsonElement folder in folders.EnumerateArray())
        {
            if (folder.ValueKind != JsonValueKind.Object || !TryGetString(folder, "uuid", out string id) || !TryGetString(folder, "title", out string title))
                throw new InvalidDataException("Una cartella Enpass non ha uuid e title testuali.");
            ValidateDocumentedText(id, 256, "uuid cartella"); ValidateDocumentedText(title, 256, "titolo cartella");
            if (!result.TryAdd(id, title)) throw new InvalidDataException("Le cartelle Enpass hanno uuid duplicati.");
        }
        return result;
    }

    private static PwEntry ParseEnpassItem(JsonElement item, IReadOnlyDictionary<string, string> folders, Guid defaultGroupId)
    {
        string title = GetOptionalString(item, "title");
        string note = GetOptionalString(item, "note");
        string group = string.Empty;
        if (item.TryGetProperty("folders", out JsonElement itemFolders) && itemFolders.ValueKind == JsonValueKind.Array && itemFolders.GetArrayLength() > 0)
        {
            if (itemFolders[0].ValueKind != JsonValueKind.String) throw new InvalidDataException("La cartella Enpass della voce non è testuale.");
            string folderId = itemFolders[0].GetString() ?? string.Empty;
            if (!folders.TryGetValue(folderId, out string? resolvedGroup)) throw new InvalidDataException("Una voce Enpass fa riferimento a una cartella inesistente.");
            group = resolvedGroup;
        }
        string username = string.Empty, password = string.Empty, url = string.Empty, totp = string.Empty;
        var extras = new List<(string Key, string Value)>();
        if (item.TryGetProperty("fields", out JsonElement fields))
        {
            if (fields.ValueKind != JsonValueKind.Array || fields.GetArrayLength() > 256) throw new InvalidDataException("I campi Enpass non sono validi o sono troppi.");
            foreach (JsonElement field in fields.EnumerateArray())
            {
                if (field.ValueKind != JsonValueKind.Object || !TryGetString(field, "label", out string label) || !TryGetString(field, "value", out string value))
                    throw new InvalidDataException("Un campo Enpass non ha label e value testuali.");
                ValidateDocumentedText(label, 256, "label Enpass"); ValidateDocumentedText(value, DocumentedImportMaximumFieldLength, "value Enpass");
                string normalized = label.Trim().ToLowerInvariant();
                if (normalized is "username" or "login" or "benutzername") username = FirstEnpassValue(username, value);
                else if (normalized is "password" or "kennwort") password = FirstEnpassValue(password, value);
                else if (normalized is "url" or "website") url = FirstEnpassValue(url, value);
                else if (normalized is "totp" or "one-time code") totp = FirstEnpassValue(totp, value);
                else if (value.Length > 0) extras.Add((label, value));
            }
        }
        if (username.Length == 0) username = GetOptionalString(item, "username");
        if (password.Length == 0) password = GetOptionalString(item, "password");
        if (url.Length == 0) url = GetOptionalString(item, "url");
        if (totp.Length > 0) extras.Add(("TOTP", totp));
        foreach ((string key, string value) in extras) note = string.IsNullOrEmpty(note) ? $"{key}: {value}" : $"{note}\n{key}: {value}";
        ValidateDocumentedText(note, DocumentedImportMaximumFieldLength, "note Enpass");
        if (title.Length == 0) title = DeriveDocumentedTitle(url, username);
        ValidateDocumentedText(title, 256, "title Enpass"); ValidateDocumentedText(username, DocumentedImportMaximumFieldLength, "username Enpass");
        ValidateDocumentedText(password, DocumentedImportMaximumFieldLength, "password Enpass"); ValidateDocumentedText(url, 4096, "url Enpass");
        if (title.Length == 0 && username.Length == 0 && password.Length == 0) throw new InvalidDataException("Una voce Enpass non ha dati importabili.");
        var entry = new PwEntry
        {
            Id = Guid.NewGuid(), GroupId = defaultGroupId, Title = title.Length == 0 ? "Enpass item" : title,
            UserName = username, Password = password, Url = url, Notes = note, SourceGroupPath = group,
            CreatedAt = ReadEnpassTimestamp(item, "createdAt") ?? DateTime.UtcNow,
            UpdatedAt = ReadEnpassTimestamp(item, "updated_at") ?? DateTime.UtcNow
        };
        string raw = item.GetRawText();
        if (raw.Length > DocumentedImportMaximumFieldLength) throw new InvalidDataException("Una voce Enpass è troppo grande.");
        AddProtectedDocumentedField(entry, "EnpassOriginalJson", raw);
        return entry;
    }

    private static void VisitMozillaBookmarkNode(JsonElement node, IReadOnlyList<string> groups, List<PwEntry> result, Guid defaultGroupId, int depth)
    {
        if (depth > DocumentedImportMaximumDepth || result.Count > DocumentedImportMaximumEntries) throw new InvalidDataException("Il backup Mozilla Bookmarks supera i limiti di profondità o quantità.");
        if (node.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Un nodo Mozilla Bookmarks non è un oggetto JSON.");
        string title = GetOptionalString(node, "title");
        string type = GetOptionalString(node, "type");
        if (type.Equals("text/x-moz-place", StringComparison.OrdinalIgnoreCase) && node.TryGetProperty("uri", out JsonElement uriElement))
        {
            if (uriElement.ValueKind != JsonValueKind.String) throw new InvalidDataException("Un segnalibro Mozilla ha un URI non testuale.");
            string url = uriElement.GetString() ?? string.Empty; ValidateDocumentedText(url, 4096, "URI Mozilla");
            if (url.Length == 0) return;
            string description = GetOptionalString(node, "description"); string tags = GetOptionalString(node, "tags");
            ValidateDocumentedText(title, 256, "titolo Mozilla"); ValidateDocumentedText(description, DocumentedImportMaximumFieldLength, "descrizione Mozilla"); ValidateDocumentedText(tags, 4096, "tag Mozilla");
            result.Add(new PwEntry { Id = Guid.NewGuid(), GroupId = defaultGroupId, Title = title.Length == 0 ? DeriveDocumentedTitle(url, string.Empty) : title, Url = url, Notes = description, Tags = tags, SourceGroupPath = string.Join('/', groups), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            return;
        }
        if (!node.TryGetProperty("children", out JsonElement children)) return;
        if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > DocumentedImportMaximumEntries) throw new InvalidDataException("I figli Mozilla Bookmarks non sono validi o sono troppi.");
        var childGroups = string.IsNullOrWhiteSpace(title) || title.Equals("Bookmarks Menu", StringComparison.OrdinalIgnoreCase) || title.Equals("placesRoot", StringComparison.OrdinalIgnoreCase) ? groups : groups.Append(title).ToArray();
        foreach (JsonElement child in children.EnumerateArray()) VisitMozillaBookmarkNode(child, childGroups, result, defaultGroupId, depth + 1);
    }

    private static DateTime? ReadEnpassTimestamp(JsonElement item, string property)
    {
        if (!item.TryGetProperty(property, out JsonElement value)) return null;
        long seconds;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out seconds) || value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds))
        {
            try { return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime; } catch (ArgumentOutOfRangeException) { throw new InvalidDataException($"La data Enpass {property} non è valida."); }
        }
        throw new InvalidDataException($"La data Enpass {property} non è valida.");
    }

    private static string GetOptionalString(JsonElement element, string property) => TryGetString(element, property, out string value) ? value : string.Empty;

    private static bool TryGetString(JsonElement element, string property, out string value)
    {
        if (element.TryGetProperty(property, out JsonElement propertyValue) && propertyValue.ValueKind == JsonValueKind.String)
        { value = propertyValue.GetString() ?? string.Empty; return true; }
        value = string.Empty; return false;
    }

    private static string FirstEnpassValue(string current, string value) => current.Length == 0 ? value : current;

    private static void AddProtectedDocumentedField(PwEntry entry, string key, string value) => entry.CustomFields.Add(new PwCustomField { EntryId = entry.Id, Key = key, Value = value, IsProtected = true });

    private static void ValidateDocumentedText(string value, int maximumLength, string field)
    {
        if (value.Length > maximumLength || value.Any(character => character is '\0' or '\uFFFD' || char.IsControl(character) && character is not '\r' and not '\n' and not '\t'))
            throw new InvalidDataException($"Il campo {field} non è valido o supera i limiti.");
    }

    private static string NormalizeDocumentedHeader(string value) => value.Trim().Trim('\uFEFF').Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();

    private static string DeriveDocumentedTitle(string url, string username)
    {
        if (url.Length > 0) try { return new Uri(url.Contains("://", StringComparison.Ordinal) ? url : $"https://{url}").Host; } catch (UriFormatException) { return url; }
        return username;
    }
}
