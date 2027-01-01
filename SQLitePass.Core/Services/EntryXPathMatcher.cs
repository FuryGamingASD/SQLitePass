using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using DgNet.Keepass;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

internal sealed record EntryXPathDocumentLimits(int MaximumEntries, int MaximumGroups,
    int MaximumTextLength, int MaximumValues)
{
    public static EntryXPathDocumentLimits Default { get; } = new(100_000, 10_000, 64 * 1024 * 1024, 1_000_000);
}

// XPath searches build a bounded KeePass-shaped view of one authenticated
// vault view. Sensitive or potentially large subtrees remain opt-in.
internal sealed class EntryXPathMatcher
{
    private const int MaximumValueLength = 6 * 1024 * 1024;
    private const int MaximumEntryDocumentTextLength = 8 * 1024 * 1024;
    private const int MaximumEntryDocumentValues = 16_384;
    private const int MaximumHistoryEntries = 256;
    private const int MaximumCustomFields = 256;
    private readonly EntrySearchFields _fields;
    private readonly XPathExpression _expression;
    private sealed record EntryIdentity(Guid Id);

    public EntryXPathMatcher(string text, EntrySearchFields fields = EntrySearchFields.Default)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new XPathException("XPath expression cannot be empty.");
        _fields = fields;
        _expression = XPathExpression.Compile(text, new EntryXPathContext());
    }

    public bool Matches(PwEntry entry, string? groupName, string? groupNotes,
        IReadOnlyDictionary<Guid, PwGroup>? groupsById = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        XDocument document = BuildDocument(entry, groupName, groupNotes, groupsById, _fields,
            new DocumentBudget(MaximumEntryDocumentTextLength, MaximumEntryDocumentValues));
        XPathNavigator navigator = document.CreateNavigator();
        try
        {
            object result = navigator.Evaluate(_expression);
            return result switch
            {
                bool value => value,
                double value => value != 0 && !double.IsNaN(value),
                string value => value.Length != 0,
                XPathNodeIterator nodes => ContainsEntryNode(nodes),
                _ => false
            };
        }
        catch (Exception ex) when (ex is XPathException or InvalidOperationException or ArgumentException or NotSupportedException)
        { throw new ArgumentException("Invalid or unsupported XPath expression."); }
    }

    public IReadOnlySet<Guid> MatchDocument(IEnumerable<PwEntry> entries, IReadOnlyList<PwGroup> groups,
        EntryXPathDocumentLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(groups);
        limits ??= EntryXPathDocumentLimits.Default;
        var contextEntryIds = new HashSet<Guid>();
        XDocument document;
        try { document = BuildVaultDocument(entries, groups, _fields, contextEntryIds, limits); }
        catch
        {
            contextEntryIds.Clear();
            throw;
        }
        try
        {
            object result = document.CreateNavigator().Evaluate(_expression);
            return result switch
            {
                bool value => value ? new HashSet<Guid>(contextEntryIds) : new HashSet<Guid>(),
                double value => value != 0 && !double.IsNaN(value)
                    ? new HashSet<Guid>(contextEntryIds) : new HashSet<Guid>(),
                string value => value.Length != 0 ? new HashSet<Guid>(contextEntryIds) : new HashSet<Guid>(),
                XPathNodeIterator nodes => CollectEntryIds(nodes),
                _ => new HashSet<Guid>()
            };
        }
        catch (Exception ex) when (ex is XPathException or InvalidOperationException or ArgumentException or NotSupportedException)
        { throw new ArgumentException("Invalid or unsupported XPath expression."); }
        finally
        {
            // Drop transient XML references promptly. Entry models are cleared by the caller.
            document.Root?.RemoveAll();
            contextEntryIds.Clear();
        }
    }

    private static HashSet<Guid> CollectEntryIds(XPathNodeIterator nodes)
    {
        var result = new HashSet<Guid>();
        while (nodes.MoveNext())
        {
            XPathNavigator? current = nodes.Current?.Clone();
            while (current != null && current.NodeType != XPathNodeType.Root)
            {
                if (current.UnderlyingObject is XElement element && element.Annotation<EntryIdentity>() is { } identity)
                {
                    result.Add(identity.Id);
                    break;
                }
                if (!current.MoveToParent()) break;
            }
        }
        return result;
    }

    private static bool ContainsEntryNode(XPathNodeIterator nodes)
    {
        while (nodes.MoveNext())
        {
            XPathNavigator? node = nodes.Current?.Clone();
            while (node != null && node.NodeType != XPathNodeType.Root)
            {
                // A history entry also belongs to the enclosing current entry.
                if (node.NodeType == XPathNodeType.Element && node.LocalName == "Entry")
                {
                    var parent = node.Clone();
                    if (parent.MoveToParent() && parent.NodeType == XPathNodeType.Element && parent.LocalName == "Group")
                        return true;
                }
                if (!node.MoveToParent()) break;
            }
        }
        return false;
    }

    private static XDocument BuildDocument(PwEntry entry, string? groupName, string? groupNotes,
        IReadOnlyDictionary<Guid, PwGroup>? groupsById, EntrySearchFields fields, DocumentBudget budget)
    {
        var root = new XElement("Root");
        XElement parent = root;
        if (groupsById == null)
        {
            var group = new XElement("Group");
            AddGroupFields(group, groupName, groupNotes, null, budget, fields);
            root.Add(group);
            parent = group;
        }
        else
        {
            var path = new Stack<PwGroup>();
            var seen = new HashSet<Guid>();
            Guid? current = entry.GroupId;
            while (current.HasValue)
            {
                if (!seen.Add(current.Value) || seen.Count > 64 || !groupsById.TryGetValue(current.Value, out var group))
                    throw new InvalidDataException("Invalid group hierarchy.");
                path.Push(group);
                current = group.ParentId;
            }
            foreach (var group in path)
            {
                var node = BuildGroup(group, budget, fields);
                parent.Add(node);
                parent = node;
            }
        }
        parent.Add(BuildEntry(entry, budget, fields));
        return new XDocument(new XElement("KeePassFile", root));
    }

    private sealed record ProjectedEntry(Guid Id, int? SortOrder, DateTime CreatedAt, XElement Node);

    private static XDocument BuildVaultDocument(IEnumerable<PwEntry> entries,
        IReadOnlyList<PwGroup> groups, EntrySearchFields fields, HashSet<Guid> contextEntryIds,
        EntryXPathDocumentLimits limits)
    {
        if (groups.Count is < 1 || groups.Count > limits.MaximumGroups)
            throw new ArgumentException("XPath vault context exceeds the supported object limit.");

        var budget = new DocumentBudget(limits.MaximumTextLength, limits.MaximumValues);
        var groupsById = groups.ToDictionary(group => group.Id);
        if (groupsById.Count != groups.Count) throw new InvalidDataException("Duplicate groups in XPath context.");
        var roots = groups.Where(group => !group.ParentId.HasValue).ToArray();
        if (roots.Length != 1) throw new InvalidDataException("Invalid root group in XPath context.");
        var childrenByParent = groups.Where(group => group.ParentId.HasValue)
            .GroupBy(group => group.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(child => child.SortOrder)
                .ThenBy(child => child.Name, StringComparer.OrdinalIgnoreCase).ThenBy(child => child.Id).ToArray());
        var activeGroups = new HashSet<Guid>();
        var visitedGroups = new HashSet<Guid>();
        var groupNodes = new Dictionary<Guid, XElement>(groups.Count);
        var entriesByGroup = new Dictionary<Guid, List<ProjectedEntry>>();

        void PrepareGroup(PwGroup group, int depth)
        {
            if (depth > 64 || !activeGroups.Add(group.Id))
                throw new InvalidDataException("Invalid group hierarchy in XPath context.");
            if (!visitedGroups.Add(group.Id)) throw new InvalidDataException("Duplicate group path in XPath context.");
            groupNodes.Add(group.Id, BuildGroup(group, budget, fields));
            if (childrenByParent.TryGetValue(group.Id, out var children))
                foreach (PwGroup child in children) PrepareGroup(child, depth + 1);
            activeGroups.Remove(group.Id);
        }

        try
        {
            PrepareGroup(roots[0], 0);
            if (visitedGroups.Count != groups.Count) throw new InvalidDataException("Orphan group in XPath context.");

            int entryCount = 0;
            foreach (PwEntry entry in entries)
            {
                if (++entryCount > limits.MaximumEntries)
                    throw new ArgumentException("XPath vault context exceeds the supported object limit.");
                if (!groupsById.ContainsKey(entry.GroupId))
                    throw new InvalidDataException("Entry without a group in XPath context.");
                if (!contextEntryIds.Add(entry.Id))
                    throw new InvalidDataException("Duplicate entry in XPath context.");

                // Charge and project each entry while the authenticated reader still owns only
                // this row. Do not retain all decrypted PwEntry models before enforcing bounds.
                XElement node = BuildEntry(entry, budget, fields);
                node.AddAnnotation(new EntryIdentity(entry.Id));
                if (!entriesByGroup.TryGetValue(entry.GroupId, out List<ProjectedEntry>? directEntries))
                    entriesByGroup[entry.GroupId] = directEntries = [];
                directEntries.Add(new(entry.Id, entry.KeePassSortOrder, entry.CreatedAt, node));
            }

            XElement BuildGroupTree(PwGroup group)
            {
                XElement result = groupNodes[group.Id];
                if (entriesByGroup.TryGetValue(group.Id, out List<ProjectedEntry>? directEntries))
                {
                    bool hasCompleteKeePassOrder = directEntries.All(entry => entry.SortOrder.HasValue);
                    IEnumerable<ProjectedEntry> orderedEntries = hasCompleteKeePassOrder
                        ? directEntries.OrderBy(entry => entry.SortOrder).ThenBy(entry => entry.Id)
                        : directEntries.OrderBy(entry => entry.CreatedAt.ToUniversalTime()).ThenBy(entry => entry.Id);
                    foreach (ProjectedEntry entry in orderedEntries) result.Add(entry.Node);
                }
                if (childrenByParent.TryGetValue(group.Id, out PwGroup[]? children))
                    foreach (PwGroup child in children) result.Add(BuildGroupTree(child));
                return result;
            }

            XElement rootGroup = BuildGroupTree(roots[0]);
            return new XDocument(new XElement("KeePassFile", new XElement("Root", rootGroup)));
        }
        catch
        {
            foreach (XElement groupNode in groupNodes.Values) groupNode.RemoveAll();
            foreach (ProjectedEntry entry in entriesByGroup.Values.SelectMany(group => group)) entry.Node.RemoveAll();
            groupNodes.Clear();
            entriesByGroup.Clear();
            activeGroups.Clear();
            visitedGroups.Clear();
            throw;
        }
    }

    private static XElement BuildGroup(PwGroup group, DocumentBudget budget, EntrySearchFields fields)
    {
        var result = new XElement("Group");
        AddGroupFields(result, group.Name, group.Notes, group, budget, fields);
        return result;
    }

    private static void AddGroupFields(XElement result, string? name, string? notes, PwGroup? group,
        DocumentBudget budget, EntrySearchFields fields)
    {
        if (fields.HasFlag(EntrySearchFields.Uuids))
            result.Add(Text(budget, "UUID", Convert.ToBase64String(GuidRfc4122.ToBytes(group?.KeePassUuid ?? group?.Id ?? Guid.Empty))));
        if ((fields & (EntrySearchFields.GroupNames | EntrySearchFields.GroupPaths)) != 0)
            result.Add(Text(budget, "Name", name));
        if (fields.HasFlag(EntrySearchFields.GroupNotes)) result.Add(Text(budget, "Notes", notes));
        if (group == null) return;
        if (fields.HasFlag(EntrySearchFields.Icons))
        {
            result.Add(Text(budget, "IconID", group.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (group.CustomIconUuid != Guid.Empty)
                result.Add(Text(budget, "CustomIconUUID", Convert.ToBase64String(GuidRfc4122.ToBytes(group.CustomIconUuid))));
        }
        if (fields.HasFlag(EntrySearchFields.Dates))
        {
            result.Add(new XElement("Times",
                Text(budget, "CreationTime", Date(group.CreatedAt)),
                Text(budget, "LastModificationTime", Date(group.UpdatedAt)),
                Text(budget, "LastAccessTime", Date(group.LastAccessAt ?? group.UpdatedAt)),
                Text(budget, "ExpiryTime", Date(group.ExpiryDate ?? group.UpdatedAt)),
                Text(budget, "Expires", (group.ExpiryDate.HasValue).ToString()),
                Text(budget, "UsageCount", group.UsageCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                Text(budget, "LocationChanged", Date(group.LocationChangedAt ?? group.UpdatedAt))));
        }
        if (fields.HasFlag(EntrySearchFields.Tags) && !string.IsNullOrEmpty(group.Tags))
            result.Add(Text(budget, "Tags", group.Tags));
        if (fields.HasFlag(EntrySearchFields.GroupSettings))
        {
            result.Add(Text(budget, "IsExpanded", XmlConvert.ToString(group.IsExpanded)));
            result.Add(Text(budget, "DefaultAutoTypeSequence", group.DefaultAutoTypeSequence));
            result.Add(Text(budget, "EnableAutoType", Rule(group.EnableAutoType)));
            result.Add(Text(budget, "EnableSearching", Rule(group.EnableSearching)));
        }
        if (fields.HasFlag(EntrySearchFields.GroupCustomData) && group.CustomData.Count > 0)
        {
            var data = new XElement("CustomData");
            foreach (var (key, value) in group.CustomData)
                data.Add(new XElement("Item", Text(budget, "Key", key), Text(budget, "Value", value)));
            result.Add(data);
        }
    }

    private static XElement BuildEntry(PwEntry entry, DocumentBudget budget, EntrySearchFields fields)
    {
        if (fields.HasFlag(EntrySearchFields.History) && entry.History.Count > MaximumHistoryEntries)
            throw new ArgumentException("XPath history exceeds the bounded entry limit.");
        if ((fields & (EntrySearchFields.CustomNames | EntrySearchFields.CustomValues | EntrySearchFields.ProtectedCustomValues)) != 0 &&
            entry.CustomFields.Count > MaximumCustomFields)
            throw new ArgumentException("XPath custom fields exceed the bounded entry limit.");
        var result = new XElement("Entry");
        if (fields.HasFlag(EntrySearchFields.Uuids))
            result.Add(Text(budget, "UUID", Convert.ToBase64String(GuidRfc4122.ToBytes(entry.KeePassUuid ?? entry.Id))));
        if (fields.HasFlag(EntrySearchFields.Icons))
        {
            result.Add(Text(budget, "IconID", entry.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (entry.CustomIconUuid != Guid.Empty)
                result.Add(Text(budget, "CustomIconUUID", Convert.ToBase64String(GuidRfc4122.ToBytes(entry.CustomIconUuid))));
        }
        if (fields.HasFlag(EntrySearchFields.Colors))
        {
            result.Add(Text(budget, "ForegroundColor", entry.ForegroundColor));
            result.Add(Text(budget, "BackgroundColor", entry.BackgroundColor));
        }
        if (fields.HasFlag(EntrySearchFields.OverrideUrl)) result.Add(Text(budget, "OverrideURL", entry.OverrideUrl));
        if (fields.HasFlag(EntrySearchFields.Tags)) result.Add(Text(budget, "Tags", entry.Tags));
        AddStringField(result, budget, fields, EntrySearchFields.Title, "Title", entry.Title);
        AddStringField(result, budget, fields, EntrySearchFields.UserName, "UserName", entry.UserName);
        AddStringField(result, budget, fields, EntrySearchFields.Password, "Password", entry.Password);
        AddStringField(result, budget, fields, EntrySearchFields.Url, "URL", entry.Url);
        AddStringField(result, budget, fields, EntrySearchFields.Notes, "Notes", entry.Notes);
        if (fields.HasFlag(EntrySearchFields.Dates))
        {
            result.Add(new XElement("Times",
                Text(budget, "CreationTime", Date(entry.CreatedAt)),
                Text(budget, "LastModificationTime", Date(entry.UpdatedAt)),
                Text(budget, "LastAccessTime", Date(entry.LastAccessAt)),
                Text(budget, "UsageCount", entry.UsageCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                Text(budget, "Expires", entry.ExpiryDate.HasValue.ToString()),
                Text(budget, "ExpiryTime", entry.ExpiryDate.HasValue ? Date(entry.ExpiryDate.Value) : string.Empty),
                Text(budget, "LocationChanged", entry.LocationChangedAt.HasValue ? Date(entry.LocationChangedAt.Value) : string.Empty)));
        }
        if (fields.HasFlag(EntrySearchFields.History))
            result.Add(new XElement("History", entry.History.Take(MaximumHistoryEntries).Select(history => BuildHistoryEntry(history, budget))));
        if ((fields & (EntrySearchFields.AttachmentNames | EntrySearchFields.AttachmentContents)) != 0)
        {
            foreach (var attachment in entry.Attachments)
            {
                var binary = new XElement("Binary");
                if (fields.HasFlag(EntrySearchFields.AttachmentNames)) binary.Add(Text(budget, "Key", attachment.FileName));
                if (fields.HasFlag(EntrySearchFields.AttachmentContents))
                {
                    if (attachment.Data.Length > EntrySearchMatcher.MaximumAttachmentSearchBytes)
                        throw new ArgumentException("XPath attachment content exceeds the bounded search limit.");
                    binary.Add(Text(budget, "Value", Convert.ToBase64String(attachment.Data)));
                }
                result.Add(binary);
            }
        }
        if ((fields & (EntrySearchFields.CustomNames | EntrySearchFields.CustomValues | EntrySearchFields.ProtectedCustomValues)) != 0)
        {
            foreach (var field in entry.CustomFields.Take(MaximumCustomFields))
            {
                var custom = new XElement("String");
                if (fields.HasFlag(EntrySearchFields.CustomNames)) custom.Add(Text(budget, "Key", field.Key));
                bool includeValue = field.IsProtected
                    ? fields.HasFlag(EntrySearchFields.ProtectedCustomValues)
                    : fields.HasFlag(EntrySearchFields.CustomValues);
                if (includeValue) custom.Add(Text(budget, "Value", field.Value));
                if (custom.HasElements) result.Add(custom);
            }
        }
        if (fields.HasFlag(EntrySearchFields.EntryCustomData) && entry.CustomData.Count > 0)
        {
            var data = new XElement("CustomData");
            foreach (var (key, value) in entry.CustomData)
                data.Add(new XElement("Item", Text(budget, "Key", key), Text(budget, "Value", value)));
            result.Add(data);
        }
        return result;
    }

    private static XElement BuildHistoryEntry(PwEntryHistory history, DocumentBudget budget) => new("Entry",
        new XElement("String", Text(budget, "Key", "Title"), Text(budget, "Value", history.Title)),
        new XElement("String", Text(budget, "Key", "UserName"), Text(budget, "Value", history.UserName)),
        new XElement("String", Text(budget, "Key", "Password"), Text(budget, "Value", history.Password)),
        new XElement("String", Text(budget, "Key", "URL"), Text(budget, "Value", history.Url)),
        new XElement("String", Text(budget, "Key", "Notes"), Text(budget, "Value", history.Notes)),
        new XElement("Times", Text(budget, "LastModificationTime", Date(history.SavedAt))));

    private sealed class DocumentBudget
    {
        private int _remaining;
        private int _values;

        public DocumentBudget(int maximumTextLength, int maximumValues)
        {
            _remaining = maximumTextLength;
            _values = maximumValues;
        }

        public void Charge(int length)
        {
            if (--_values < 0 || length > _remaining)
                throw new ArgumentException("XPath search data exceeds the bounded document limit.");
            _remaining -= length;
        }
    }

    private static void AddStringField(XElement entry, DocumentBudget budget, EntrySearchFields fields,
        EntrySearchFields flag, string key, string? value)
    {
        if (!fields.HasFlag(flag)) return;
        entry.Add(new XElement("String", Text(budget, "Key", key), Text(budget, "Value", value)));
    }

    private static string Date(DateTime value) => XmlConvert.ToString(value.ToUniversalTime(), XmlDateTimeSerializationMode.Utc);
    private static string Rule(bool? value) => value.HasValue ? (value.Value ? "True" : "False") : "Null";

    private static XElement Text(DocumentBudget budget, string name, string? value)
    {
        value ??= string.Empty;
        if (value.Length > MaximumValueLength)
            throw new ArgumentException("An XPath field exceeds the per-value document limit.");
        budget.Charge(value.Length);
        return new XElement(name, value);
    }
}
