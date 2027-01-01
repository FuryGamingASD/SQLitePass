using DgNet.Keepass;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.XPath;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static class EntrySearchValidation
{
    public static void Validate(string text, EntrySearchOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);
        if (text.Length > 4096) throw new ArgumentException("Search text is too long.", nameof(text));
        _ = new EntrySearchMatcher(text, options);
    }
}

// Compiled once per page request. Passwords, protected values, history and attachments require explicit selection.
internal sealed class EntrySearchMatcher
{
    internal const int MaximumAttachmentSearchBytes = 4 * 1024 * 1024;
    private readonly EntrySearchOptions _options;
    private readonly List<(string Text, bool Excluded)> _terms = [];
    private readonly Regex? _regex;
    private readonly EntryXPathMatcher? _xpath;
    public bool IsXPath => _xpath != null;
    public bool NeedsPassword => _options.Fields.HasFlag(EntrySearchFields.Password);
    public bool NeedsAttachments => (_options.Fields & (EntrySearchFields.AttachmentNames | EntrySearchFields.AttachmentContents)) != 0;
    public bool NeedsHistory => _options.Fields.HasFlag(EntrySearchFields.History);
    public bool NeedsOverrideUrl => _options.Fields.HasFlag(EntrySearchFields.OverrideUrl);
    public bool NeedsEntryCustomData => _options.Fields.HasFlag(EntrySearchFields.EntryCustomData);

    public EntrySearchMatcher(string text, EntrySearchOptions options)
    {
        const EntrySearchFields allowed = EntrySearchFields.Default | EntrySearchFields.Password |
            EntrySearchFields.CustomNames | EntrySearchFields.CustomValues | EntrySearchFields.ProtectedCustomValues |
            EntrySearchFields.GroupNotes | EntrySearchFields.AttachmentNames | EntrySearchFields.AttachmentContents |
            EntrySearchFields.History | EntrySearchFields.GroupNames | EntrySearchFields.GroupPaths | EntrySearchFields.Uuids |
            EntrySearchFields.Icons | EntrySearchFields.Colors | EntrySearchFields.Dates | EntrySearchFields.OverrideUrl |
            EntrySearchFields.EntryCustomData | EntrySearchFields.GroupCustomData | EntrySearchFields.GroupSettings;
        if (options.Fields == EntrySearchFields.None || (options.Fields & ~allowed) != 0 ||
            !Enum.IsDefined(options.Mode) || !Enum.IsDefined(options.Scope))
            throw new ArgumentException("Unsupported search options.", nameof(options));
        _options = options;
        if (text.Length == 0 || options.Mode == EntrySearchMode.Simple && string.IsNullOrWhiteSpace(text)) return;
        if (options.Mode == EntrySearchMode.XPath)
        {
            try { _xpath = new EntryXPathMatcher(text, options.Fields); }
            catch (Exception ex) when (ex is XPathException or InvalidOperationException)
            { throw new ArgumentException("Invalid or unsupported XPath expression.", nameof(text), ex); }
            return;
        }
        if (options.Mode == EntrySearchMode.RegularExpression)
        {
            try
            {
                var flags = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
                if (!options.MatchCase) flags |= RegexOptions.IgnoreCase;
                _regex = new Regex(text, flags, TimeSpan.FromMilliseconds(200));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            { throw new ArgumentException("Invalid or unsupported regular expression.", nameof(text), ex); }
            return;
        }

        int i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (i == text.Length) break;
            bool excluded = text[i] == '-' && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]);
            if (excluded) i++;
            var term = new StringBuilder(); bool quoted = false;
            while (i < text.Length && (quoted || !char.IsWhiteSpace(text[i])))
            {
                char ch = text[i++];
                if (ch == '"') { quoted = !quoted; continue; }
                term.Append(ch);
            }
            if (quoted) throw new ArgumentException("Unclosed quotation mark in search.", nameof(text));
            if (term.Length > 0) _terms.Add((term.ToString(), excluded));
            if (_terms.Count > 64) throw new ArgumentException("Search supports at most 64 terms.", nameof(text));
        }
    }

    public bool Matches(PwEntry entry, string? groupNotes = null, string? groupName = null,
        IReadOnlyDictionary<Guid, PwGroup>? groupsById = null)
    {
        if (_xpath != null) return _xpath.Matches(entry, groupName, groupNotes, groupsById);
        if (_regex == null && _terms.Count == 0) return true;
        IEnumerable<string> values = Values(entry, groupNotes, groupName, groupsById);
        if (_regex != null)
        {
            try { return values.Any(value => _regex.IsMatch(value)); }
            catch (RegexMatchTimeoutException ex) { throw new ArgumentException("Regular expression search timed out.", ex); }
        }
        var comparison = _options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        foreach (var (term, excluded) in _terms)
        {
            bool found = values.Any(value => value.Contains(term, comparison));
            if (found == excluded) return false;
        }
        return true;
    }

    public IReadOnlySet<Guid> MatchXPathDocument(IEnumerable<PwEntry> entries, IReadOnlyList<PwGroup> groups,
        EntryXPathDocumentLimits? limits = null) =>
        (_xpath ?? throw new InvalidOperationException("This matcher does not use XPath.")).MatchDocument(entries, groups, limits);

    private IEnumerable<string> Values(PwEntry entry, string? groupNotes, string? groupName,
        IReadOnlyDictionary<Guid, PwGroup>? groupsById)
    {
        var fields = _options.Fields;
        if (fields.HasFlag(EntrySearchFields.Title)) yield return entry.Title ?? "";
        if (fields.HasFlag(EntrySearchFields.UserName)) yield return entry.UserName ?? "";
        if (fields.HasFlag(EntrySearchFields.Url)) yield return entry.Url ?? "";
        if (fields.HasFlag(EntrySearchFields.Notes)) yield return entry.Notes ?? "";
        if (fields.HasFlag(EntrySearchFields.Tags))
        {
            foreach (string tag in SplitTags(entry.Tags)) yield return tag;
            foreach (var group in GroupAncestors(entry.GroupId, groupsById))
                foreach (string tag in SplitTags(group.Tags)) yield return tag;
        }
        if (fields.HasFlag(EntrySearchFields.GroupNotes)) yield return groupNotes ?? "";
        if (fields.HasFlag(EntrySearchFields.GroupNames)) yield return groupName ?? "";
        if (fields.HasFlag(EntrySearchFields.GroupPaths))
        {
            var names = GroupAncestors(entry.GroupId, groupsById).Select(group => group.Name ?? string.Empty).Reverse().ToArray();
            yield return names.Length == 0 ? groupName ?? string.Empty : string.Join("\n", names);
        }
        if (fields.HasFlag(EntrySearchFields.Uuids))
        {
            yield return Convert.ToHexString(GuidRfc4122.ToBytes(entry.KeePassUuid ?? entry.Id));
            foreach (var group in GroupAncestors(entry.GroupId, groupsById))
                yield return Convert.ToHexString(GuidRfc4122.ToBytes(group.KeePassUuid ?? group.Id));
        }
        if (fields.HasFlag(EntrySearchFields.Password)) yield return entry.Password ?? "";
        if (fields.HasFlag(EntrySearchFields.Icons))
        {
            yield return entry.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (entry.CustomIconUuid != Guid.Empty) yield return Convert.ToBase64String(GuidRfc4122.ToBytes(entry.CustomIconUuid));
            foreach (var group in GroupAncestors(entry.GroupId, groupsById))
            {
                yield return group.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (group.CustomIconUuid != Guid.Empty) yield return Convert.ToBase64String(GuidRfc4122.ToBytes(group.CustomIconUuid));
            }
        }
        if (fields.HasFlag(EntrySearchFields.Colors))
        {
            yield return entry.ForegroundColor ?? string.Empty;
            yield return entry.BackgroundColor ?? string.Empty;
        }
        if (fields.HasFlag(EntrySearchFields.Dates))
        {
            yield return entry.CreatedAt.ToUniversalTime().ToString("O");
            yield return entry.UpdatedAt.ToUniversalTime().ToString("O");
            yield return entry.LastAccessAt.ToUniversalTime().ToString("O");
            yield return entry.ExpiryDate?.ToUniversalTime().ToString("O") ?? string.Empty;
            yield return entry.ExpiryDate.HasValue.ToString();
            yield return entry.LocationChangedAt?.ToUniversalTime().ToString("O") ?? string.Empty;
            foreach (var group in GroupAncestors(entry.GroupId, groupsById))
            {
                yield return group.CreatedAt.ToUniversalTime().ToString("O");
                yield return group.UpdatedAt.ToUniversalTime().ToString("O");
                yield return group.LastAccessAt?.ToUniversalTime().ToString("O") ?? string.Empty;
                yield return group.ExpiryDate?.ToUniversalTime().ToString("O") ?? string.Empty;
                yield return group.ExpiryDate.HasValue.ToString();
                yield return group.LocationChangedAt?.ToUniversalTime().ToString("O") ?? string.Empty;
            }
        }
        if (fields.HasFlag(EntrySearchFields.OverrideUrl)) yield return entry.OverrideUrl ?? string.Empty;
        foreach (var field in entry.CustomFields)
        {
            if (fields.HasFlag(EntrySearchFields.CustomNames)) yield return field.Key ?? "";
            if (field.IsProtected ? fields.HasFlag(EntrySearchFields.ProtectedCustomValues) :
                fields.HasFlag(EntrySearchFields.CustomValues)) yield return field.Value ?? "";
        }
        if (fields.HasFlag(EntrySearchFields.AttachmentNames))
            foreach (var attachment in entry.Attachments) yield return attachment.FileName ?? "";
        if (fields.HasFlag(EntrySearchFields.AttachmentContents))
            foreach (var attachment in entry.Attachments)
            {
                if (attachment.Data is { Length: > 0 } data)
                {
                    int length = Math.Min(data.Length, MaximumAttachmentSearchBytes);
                    yield return Encoding.UTF8.GetString(data, 0, length);
                }
            }
        if (fields.HasFlag(EntrySearchFields.EntryCustomData))
            foreach (var (key, value) in entry.CustomData)
            {
                yield return key;
                yield return value;
            }
        if (fields.HasFlag(EntrySearchFields.GroupCustomData))
            foreach (var group in GroupAncestors(entry.GroupId, groupsById))
                foreach (var (key, value) in group.CustomData)
                {
                    yield return key;
                    yield return value;
                }
        if (fields.HasFlag(EntrySearchFields.GroupSettings))
            foreach (var group in GroupAncestors(entry.GroupId, groupsById))
            {
                yield return group.DefaultAutoTypeSequence ?? string.Empty;
                yield return group.EnableAutoType?.ToString() ?? string.Empty;
                yield return group.EnableSearching?.ToString() ?? string.Empty;
            }
        if (fields.HasFlag(EntrySearchFields.History))
            foreach (var snapshot in entry.History)
            {
                yield return snapshot.Title ?? "";
                yield return snapshot.UserName ?? "";
                yield return snapshot.Password ?? "";
                yield return snapshot.Url ?? "";
                yield return snapshot.Notes ?? "";
            }
    }
    private static IEnumerable<string> SplitTags(string? tags) => (tags ?? string.Empty)
        .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static IEnumerable<PwGroup> GroupAncestors(Guid groupId, IReadOnlyDictionary<Guid, PwGroup>? groupsById)
    {
        if (groupsById == null) yield break;
        var seen = new HashSet<Guid>();
        Guid? current = groupId;
        while (current.HasValue)
        {
            if (!seen.Add(current.Value) || seen.Count > 64 || !groupsById.TryGetValue(current.Value, out var group))
                throw new InvalidDataException("Invalid group hierarchy.");
            yield return group;
            current = group.ParentId;
        }
    }

}
