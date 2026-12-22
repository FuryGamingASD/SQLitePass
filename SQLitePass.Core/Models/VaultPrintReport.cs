using System.Globalization;
using System.Text;
using SQLitePass.Core.Services;

namespace SQLitePass.Core.Models;

[Flags]
public enum VaultPrintFields
{
    None = 0,
    Group = 1,
    Title = 2,
    UserName = 4,
    Password = 8,
    Url = 16,
    Notes = 32,
    Tags = 64,
    UpdatedAt = 128
}

public enum VaultPrintMode { Table, Detailed }
public enum VaultPrintScope { Database, CurrentGroup, SelectedEntries }

public sealed record VaultPrintOptions(
    VaultPrintMode Mode,
    VaultPrintFields Fields,
    VaultPrintScope Scope = VaultPrintScope.Database,
    Guid? GroupId = null,
    bool IncludeSubgroups = true,
    IReadOnlySet<Guid>? EntryIds = null,
    bool IncludeRecycleBin = false,
    bool AllowPlaintextPassword = false)
{
    public static VaultPrintOptions Default => new(
        VaultPrintMode.Table,
        VaultPrintFields.Group | VaultPrintFields.Title | VaultPrintFields.UserName | VaultPrintFields.Url);
}

public sealed class VaultPrintDocument(string text, string htmlText, bool containsPlaintextPassword, int entryCount, int groupCount) : IDisposable
{
    public string Text { get; private set; } = text;
    public string HtmlText { get; private set; } = htmlText;
    public bool ContainsPlaintextPassword { get; } = containsPlaintextPassword;
    public int EntryCount { get; } = entryCount;
    public int GroupCount { get; } = groupCount;

    public void Dispose() { Text = string.Empty; HtmlText = string.Empty; }
}

public static class VaultPrintReportService
{
    private const int MaximumFieldLength = 16_384;

    public static VaultPrintDocument Render(VaultSnapshot snapshot, VaultPrintOptions options,
        IReadOnlyDictionary<VaultPrintFields, string>? labels = null,
        DateTimeOffset? generatedAt = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(options.Mode) || !Enum.IsDefined(options.Scope)) throw new ArgumentException("Unsupported print options.", nameof(options));
        VaultPrintFields supported = VaultPrintFields.Group | VaultPrintFields.Title | VaultPrintFields.UserName |
            VaultPrintFields.Password | VaultPrintFields.Url | VaultPrintFields.Notes | VaultPrintFields.Tags | VaultPrintFields.UpdatedAt;
        if ((options.Fields & ~supported) != 0 || options.Fields == VaultPrintFields.None)
            throw new ArgumentException("At least one supported print field is required.", nameof(options));
        if (options.Fields.HasFlag(VaultPrintFields.Password) && !options.AllowPlaintextPassword)
            throw new ArgumentException("Printing passwords requires explicit plaintext consent.", nameof(options));
        if (options.Scope == VaultPrintScope.CurrentGroup && options.GroupId is null)
            throw new ArgumentException("A group is required for current-group printing.", nameof(options));
        if (options.Scope == VaultPrintScope.SelectedEntries && options.EntryIds is not { Count: > 0 })
            throw new ArgumentException("At least one entry is required for selected-entry printing.", nameof(options));

        var groups = snapshot.Groups.ToDictionary(group => group.Id);
        var paths = new Dictionary<Guid, string>();
        string GroupPath(PwGroup group)
        {
            if (paths.TryGetValue(group.Id, out var known)) return known;
            return paths[group.Id] = group.ParentId is { } parent && groups.TryGetValue(parent, out var parentGroup)
                ? GroupPath(parentGroup) + "/" + group.Name
                : group.Name;
        }
        foreach (var group in snapshot.Groups) GroupPath(group);

        bool IsDescendant(Guid groupId, Guid ancestorId)
        {
            var seen = new HashSet<Guid>();
            Guid? current = groupId;
            while (current is { } id && seen.Add(id) && groups.TryGetValue(id, out var group))
            {
                if (id == ancestorId) return true;
                current = group.ParentId;
            }
            return false;
        }

        IEnumerable<PwEntry> selected = snapshot.Entries.Where(entry =>
            options.IncludeRecycleBin || groups.GetValueOrDefault(entry.GroupId)?.IsRecycleBin != true);
        selected = options.Scope switch
        {
            VaultPrintScope.Database => selected,
            VaultPrintScope.CurrentGroup => selected.Where(entry =>
                options.IncludeSubgroups ? IsDescendant(entry.GroupId, options.GroupId!.Value) : entry.GroupId == options.GroupId),
            VaultPrintScope.SelectedEntries => selected.Where(entry => options.EntryIds!.Contains(entry.Id)),
            _ => throw new ArgumentOutOfRangeException()
        };

        var rows = selected.Select(entry => new PrintRow(
            paths.GetValueOrDefault(entry.GroupId, string.Empty),
            entry.Title, entry.UserName, entry.Password, entry.Url, entry.Notes, entry.Tags,
            entry.UpdatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))).ToArray();
        if (rows.Length == 0) throw new InvalidOperationException("No entries match the selected print scope.");
        var fieldLabels = labels ?? DefaultLabels;
        string vaultName = Sanitize(snapshot.Metadata.VaultName, MaximumFieldLength);
        string generated = (generatedAt ?? DateTimeOffset.Now).ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        var builder = new StringBuilder();
        builder.AppendLine(vaultName);
        builder.AppendLine($"{generated} · {rows.Length} entries");
        builder.AppendLine(new string('=', Math.Min(120, Math.Max(20, vaultName.Length))));
        if (options.Mode == VaultPrintMode.Table) RenderTable(builder, rows, options.Fields, fieldLabels);
        else RenderDetailed(builder, rows, options.Fields, fieldLabels);
        return new VaultPrintDocument(builder.ToString(), RenderHtml(vaultName, generated, rows, options.Mode, options.Fields, fieldLabels),
            options.Fields.HasFlag(VaultPrintFields.Password), rows.Length, rows.Select(row => row.GroupPath).Distinct(StringComparer.Ordinal).Count());
    }

    public static async Task WriteFileAsync(string destination, VaultPrintDocument document, bool html,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        ArgumentNullException.ThrowIfNull(document);
        string fullPath = Path.GetFullPath(destination);
        string? directory = Path.GetDirectoryName(fullPath);
        if (directory == null) throw new ArgumentException("The report destination must have a directory.", nameof(destination));
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, ".SQLitePass-report-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileExportSafety.PrivateFileOptions(FileOptions.Asynchronous)))
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                await writer.WriteAsync((html ? document.HtmlText : document.Text).AsMemory(), cancellationToken).ConfigureAwait(false);
            if (File.Exists(fullPath)) File.Replace(temporary, fullPath, null);
            else File.Move(temporary, fullPath);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void RenderTable(StringBuilder builder, IReadOnlyList<PrintRow> rows, VaultPrintFields fields,
        IReadOnlyDictionary<VaultPrintFields, string> labels)
    {
        var columns = Columns(fields).ToArray();
        builder.AppendLine(string.Join("\t", columns.Select(column => labels.GetValueOrDefault(column, column.ToString()))));
        foreach (var row in rows) builder.AppendLine(string.Join("\t", columns.Select(column => EscapeTable(Value(row, column)))));
    }

    private static void RenderDetailed(StringBuilder builder, IReadOnlyList<PrintRow> rows, VaultPrintFields fields,
        IReadOnlyDictionary<VaultPrintFields, string> labels)
    {
        foreach (var row in rows)
        {
            builder.AppendLine();
            foreach (var column in Columns(fields))
            {
                builder.Append(labels.GetValueOrDefault(column, column.ToString())).Append(": ")
                    .AppendLine(Sanitize(Value(row, column), MaximumFieldLength));
            }
            builder.AppendLine(new string('-', 40));
        }
    }

    private static string RenderHtml(string vaultName, string generated, IReadOnlyList<PrintRow> rows, VaultPrintMode mode,
        VaultPrintFields fields, IReadOnlyDictionary<VaultPrintFields, string> labels)
    {
        string E(string value) => System.Net.WebUtility.HtmlEncode(value);
        var builder = new StringBuilder("<!doctype html><html><head><meta charset=\"utf-8\"><title>");
        builder.Append(E(vaultName)).Append("</title><style>body{font-family:Segoe UI,Arial,sans-serif}table{border-collapse:collapse;width:100%}th,td{border:1px solid #999;padding:5px;text-align:left;vertical-align:top}th{background:#eee}.entry{border-bottom:1px solid #999;padding:8px 0}.label{font-weight:600;display:inline-block;min-width:9em}</style></head><body><h1>");
        builder.Append(E(vaultName)).Append("</h1><p>").Append(E(generated)).Append(" · ").Append(rows.Count).Append(" entries</p>");
        var columns = Columns(fields).ToArray();
        if (fields != VaultPrintFields.None)
        {
            builder.Append(optionsMode(columns, rows, mode, labels, E));
        }
        builder.Append("</body></html>");
        return builder.ToString();

        static string optionsMode(VaultPrintFields[] columns, IReadOnlyList<PrintRow> rows, VaultPrintMode mode,
            IReadOnlyDictionary<VaultPrintFields, string> labels, Func<string, string> encode)
        {
            var html = new StringBuilder();
            if (mode == VaultPrintMode.Detailed)
            {
                foreach (var row in rows)
                {
                    html.Append("<div class=\"entry\">");
                    foreach (var column in columns) html.Append("<div><span class=\"label\">").Append(encode(labels.GetValueOrDefault(column, column.ToString())!)).Append("</span>").Append(encode(Value(row, column)).Replace("\n", "<br>")).Append("</div>");
                    html.Append("</div>");
                }
            }
            else if (rows.Count > 0)
            {
                html.Append("<table><thead><tr>");
                foreach (var column in columns) html.Append("<th>").Append(encode(labels.GetValueOrDefault(column, column.ToString())!)).Append("</th>");
                html.Append("</tr></thead><tbody>");
                foreach (var row in rows)
                {
                    html.Append("<tr>");
                    foreach (var column in columns) html.Append("<td>").Append(encode(Value(row, column)).Replace("\n", "<br>")).Append("</td>");
                    html.Append("</tr>");
                }
                html.Append("</tbody></table>");
            }
            return html.ToString();
        }
    }

    private static IEnumerable<VaultPrintFields> Columns(VaultPrintFields fields)
    {
        foreach (var field in new[] { VaultPrintFields.Group, VaultPrintFields.Title, VaultPrintFields.UserName,
            VaultPrintFields.Password, VaultPrintFields.Url, VaultPrintFields.Notes, VaultPrintFields.Tags, VaultPrintFields.UpdatedAt })
            if (fields.HasFlag(field)) yield return field;
    }

    private static string Value(PrintRow row, VaultPrintFields field) => field switch
    {
        VaultPrintFields.Group => row.GroupPath,
        VaultPrintFields.Title => row.Title,
        VaultPrintFields.UserName => row.UserName,
        VaultPrintFields.Password => row.Password,
        VaultPrintFields.Url => row.Url,
        VaultPrintFields.Notes => row.Notes,
        VaultPrintFields.Tags => row.Tags,
        VaultPrintFields.UpdatedAt => row.UpdatedAt,
        _ => string.Empty
    };

    private static string EscapeTable(string value) => Sanitize(value, MaximumFieldLength).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    private static string Sanitize(string? value, int maximum) => (value ?? string.Empty).Length <= maximum ? value ?? string.Empty : (value ?? string.Empty)[..maximum];

    private sealed record PrintRow(string GroupPath, string Title, string UserName, string Password, string Url, string Notes, string Tags, string UpdatedAt);

    private static readonly IReadOnlyDictionary<VaultPrintFields, string> DefaultLabels = new Dictionary<VaultPrintFields, string>
    {
        [VaultPrintFields.Group] = "Group", [VaultPrintFields.Title] = "Title", [VaultPrintFields.UserName] = "User name",
        [VaultPrintFields.Password] = "Password", [VaultPrintFields.Url] = "URL", [VaultPrintFields.Notes] = "Notes",
        [VaultPrintFields.Tags] = "Tags", [VaultPrintFields.UpdatedAt] = "Updated"
    };
}
