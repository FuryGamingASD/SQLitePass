using System.Globalization;
using System.Text;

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

public sealed class VaultPrintDocument(string text, bool containsPlaintextPassword, int entryCount, int groupCount) : IDisposable
{
    public string Text { get; private set; } = text;
    public bool ContainsPlaintextPassword { get; } = containsPlaintextPassword;
    public int EntryCount { get; } = entryCount;
    public int GroupCount { get; } = groupCount;

    public void Dispose() => Text = string.Empty;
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
        return new VaultPrintDocument(builder.ToString(), options.Fields.HasFlag(VaultPrintFields.Password), rows.Length,
            rows.Select(row => row.GroupPath).Distinct(StringComparer.Ordinal).Count());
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
