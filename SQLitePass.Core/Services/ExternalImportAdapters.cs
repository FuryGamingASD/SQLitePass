using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>Bounded adapter contract for a documented external import format.</summary>
public interface IExternalImportAdapter
{
    VaultImportFormat Format { get; }
    List<PwEntry> Import(string content, Guid defaultGroupId);
}

/// <summary>Registry for import adapters that are independent from the vault format.</summary>
public static class ExternalImportAdapterRegistry
{
    private static readonly IReadOnlyDictionary<VaultImportFormat, IExternalImportAdapter> Adapters =
        new Dictionary<VaultImportFormat, IExternalImportAdapter>
        {
            [VaultImportFormat.LastPassCsv] = new LastPassCsvImportAdapter(),
            [VaultImportFormat.OnePasswordCsv] = new OnePasswordCsvImportAdapter(),
            [VaultImportFormat.DashlaneCsv] = new DashlaneCsvImportAdapter(),
            [VaultImportFormat.KeeperCsv] = new KeeperCsvImportAdapter(),
            [VaultImportFormat.NortonIdentitySafeCsv] = new NortonIdentitySafeCsvImportAdapter()
        };

    public static IReadOnlyCollection<VaultImportFormat> SupportedFormats => Adapters.Keys.ToArray();

    public static IExternalImportAdapter Get(VaultImportFormat format) =>
        Adapters.TryGetValue(format, out IExternalImportAdapter? adapter)
            ? adapter
            : throw new ArgumentOutOfRangeException(nameof(format), "Formato di importazione esterno non supportato.");
}

internal abstract class CsvExternalImportAdapter : IExternalImportAdapter
{
    private const int MaximumCustomFieldNameLength = 256;

    protected abstract IReadOnlyList<string[]> RequiredColumns { get; }
    protected abstract IReadOnlyDictionary<string, string[]> FieldAliases { get; }

    public abstract VaultImportFormat Format { get; }

    public List<PwEntry> Import(string content, Guid defaultGroupId)
    {
        ArgumentNullException.ThrowIfNull(content);
        var records = ImportExportService.ParseCsvRecords(content);
        if (records.Count <= 1) return [];

        IReadOnlyList<string> headers = records[0].Select(NormalizeHeader).ToArray();
        if (headers.Any(string.IsNullOrEmpty))
            throw new InvalidDataException("CSV: ogni colonna deve avere un'intestazione.");
        if (records[0].Any(header => header.Trim().Length > MaximumCustomFieldNameLength))
            throw new InvalidDataException("CSV: il nome di una colonna supera 256 caratteri.");
        if (headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Count)
            throw new InvalidDataException("CSV: le intestazioni duplicate rendono ambigua l'importazione.");

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in FieldAliases)
        {
            int index = FindColumn(headers, field.Value);
            if (index >= 0) columns[field.Key] = index;
        }

        foreach (string[] required in RequiredColumns)
        {
            if (required.Any(alias => !columns.ContainsKey(alias)))
                throw new InvalidDataException($"Formato CSV {Format} non riconosciuto: manca una colonna obbligatoria.");
        }

        var mapped = columns.Values.ToHashSet();
        var result = new List<PwEntry>(Math.Min(records.Count - 1, 100000));
        DateTime now = DateTime.UtcNow;
        for (int rowIndex = 1; rowIndex < records.Count; rowIndex++)
        {
            List<string> values = records[rowIndex];
            if (values.Count != headers.Count)
                throw new InvalidDataException($"CSV: numero di colonne non valido al record {rowIndex + 1}.");

            string title = Value(values, columns, "Title");
            string url = Value(values, columns, "Url");
            string username = Value(values, columns, "Username");
            string password = Value(values, columns, "Password");
            string notes = Value(values, columns, "Notes");
            string tags = Value(values, columns, "Tags");
            if (string.IsNullOrWhiteSpace(title)) title = DeriveTitle(url, username);
            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(username) && string.IsNullOrWhiteSpace(password))
                continue;

            var entry = new PwEntry
            {
                Id = Guid.NewGuid(),
                GroupId = defaultGroupId,
                SourceGroupPath = Value(values, columns, "Group"),
                Title = string.IsNullOrWhiteSpace(title) ? "Imported item" : title,
                UserName = username,
                Password = password,
                Url = url,
                Notes = notes,
                Tags = tags,
                CreatedAt = now,
                UpdatedAt = now
            };

            for (int column = 0; column < headers.Count; column++)
            {
                if (mapped.Contains(column) || string.IsNullOrWhiteSpace(records[0][column])) continue;
                entry.CustomFields.Add(new PwCustomField
                {
                    EntryId = entry.Id,
                    Key = records[0][column].Trim(),
                    Value = values[column],
                    IsProtected = true
                });
            }
            result.Add(entry);
        }

        return result;
    }

    private static int FindColumn(IReadOnlyList<string> headers, IEnumerable<string> aliases)
    {
        var accepted = aliases.Select(NormalizeHeader).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int found = -1;
        for (int index = 0; index < headers.Count; index++)
        {
            if (!accepted.Contains(headers[index])) continue;
            if (found >= 0) throw new InvalidDataException("CSV ambiguo: più colonne corrispondono allo stesso campo.");
            found = index;
        }
        return found;
    }

    private static string Value(IReadOnlyList<string> values, IReadOnlyDictionary<string, int> columns, string name) =>
        columns.TryGetValue(name, out int index) ? values[index] : string.Empty;

    private static string DeriveTitle(string url, string username)
    {
        if (!string.IsNullOrWhiteSpace(url))
        {
            try { return new Uri(url.Contains("://", StringComparison.Ordinal) ? url : $"https://{url}").Host; }
            catch (UriFormatException) { return url; }
        }
        return username;
    }

    private static string NormalizeHeader(string value) =>
        string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}

internal sealed class LastPassCsvImportAdapter : CsvExternalImportAdapter
{
    protected override IReadOnlyList<string[]> RequiredColumns => [["Username"], ["Password"]];

    protected override IReadOnlyDictionary<string, string[]> FieldAliases => new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Title"] = ["name", "title"],
        ["Username"] = ["username", "user name", "login", "email"],
        ["Password"] = ["password", "pwd", "pass"],
        ["Url"] = ["url", "website", "site"],
        ["Notes"] = ["extra", "notes", "note", "comments", "comment"],
        ["Group"] = ["grouping", "group", "folder"]
    };

    public override VaultImportFormat Format => VaultImportFormat.LastPassCsv;
}

internal sealed class OnePasswordCsvImportAdapter : CsvExternalImportAdapter
{
    protected override IReadOnlyList<string[]> RequiredColumns => [["Username"], ["Password"]];

    protected override IReadOnlyDictionary<string, string[]> FieldAliases => new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Title"] = ["title", "name"],
        ["Username"] = ["username", "user name", "email", "login"],
        ["Password"] = ["password", "pwd", "pass"],
        ["Url"] = ["website", "url", "login uri", "uri"],
        ["Notes"] = ["notes", "note", "extra", "comments", "comment"],
        ["Group"] = ["group", "folder", "vault"],
        ["Tags"] = ["tags", "tag"]
    };

    public override VaultImportFormat Format => VaultImportFormat.OnePasswordCsv;
}

internal sealed class DashlaneCsvImportAdapter : CsvExternalImportAdapter
{
    protected override IReadOnlyList<string[]> RequiredColumns => [["Username"], ["Password"]];

    protected override IReadOnlyDictionary<string, string[]> FieldAliases => new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Title"] = ["name", "title"],
        ["Username"] = ["username", "login_user", "user", "login email"],
        ["Password"] = ["password", "login_password", "pwd", "pass"],
        ["Url"] = ["url", "login_uri", "website", "web address"],
        ["Notes"] = ["note", "notes", "comments", "comment"],
        ["Group"] = ["collections", "collection", "folder", "category"],
        ["Tags"] = ["tags", "tag"]
    };

    public override VaultImportFormat Format => VaultImportFormat.DashlaneCsv;
}

internal sealed class KeeperCsvImportAdapter : CsvExternalImportAdapter
{
    protected override IReadOnlyList<string[]> RequiredColumns => [["Username"], ["Password"]];

    protected override IReadOnlyDictionary<string, string[]> FieldAliases => new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Title"] = ["title", "name"],
        ["Username"] = ["login", "username", "user name", "email"],
        ["Password"] = ["password", "pwd", "pass"],
        ["Url"] = ["website address", "website", "url", "web address"],
        ["Notes"] = ["notes", "note", "comments", "comment"],
        ["Group"] = ["folder", "group", "collections"],
        ["Tags"] = ["tags", "tag"]
    };

    public override VaultImportFormat Format => VaultImportFormat.KeeperCsv;
}

internal sealed class NortonIdentitySafeCsvImportAdapter : CsvExternalImportAdapter
{
    protected override IReadOnlyList<string[]> RequiredColumns => [["Username"], ["Password"]];

    protected override IReadOnlyDictionary<string, string[]> FieldAliases => new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Title"] = ["name", "title"],
        ["Username"] = ["username", "user name", "login"],
        ["Password"] = ["password", "pwd", "pass"],
        ["Url"] = ["url", "website", "site"],
        ["Group"] = ["group", "folder", "category"]
    };

    public override VaultImportFormat Format => VaultImportFormat.NortonIdentitySafeCsv;
}
