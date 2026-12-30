using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using DgNet.Keepass;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

// KeePass exposes XPath over its full XML 2.x document. SQLitePass keeps its
// search contract bounded to one entry and its ancestor chain, and includes
// sensitive or potentially large subtrees only when the user selects them.
internal sealed class EntryXPathMatcher
{
    private const int MaximumValueLength = 6 * 1024 * 1024;
    private const int MaximumDocumentTextLength = 8 * 1024 * 1024;
    private const int MaximumHistoryEntries = 256;
    private const int MaximumCustomFields = 256;
    private readonly EntrySearchFields _fields;
    private readonly XPathExpression _expression;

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
        XDocument document = BuildDocument(entry, groupName, groupNotes, groupsById, _fields);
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
        IReadOnlyDictionary<Guid, PwGroup>? groupsById, EntrySearchFields fields)
    {
        var budget = new DocumentBudget();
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
        private int _remaining = MaximumDocumentTextLength;
        private int _values = 16_384;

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
