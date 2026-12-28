using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using DgNet.Keepass;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

// KeePass exposes XPath over its XML 2.x representation. SQLitePass evaluates a
// bounded, in-memory representation of one entry and its ancestor group chain;
// no document() resolver or external URI is enabled. Only the KeePass functions are available.
internal sealed class EntryXPathMatcher
{
    private const int MaximumValueLength = 1_048_576;
    private const int MaximumDocumentTextLength = 8 * 1_048_576;
    private const int MaximumHistoryEntries = 256;
    private const int MaximumCustomFields = 256;
    private readonly XPathExpression _expression;

    public EntryXPathMatcher(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new XPathException("XPath expression cannot be empty.");
        _expression = XPathExpression.Compile(text, new EntryXPathContext());
    }

    public bool Matches(PwEntry entry, string? groupName, string? groupNotes,
        IReadOnlyDictionary<Guid, PwGroup>? groupsById = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        XDocument document = BuildDocument(entry, groupName, groupNotes, groupsById);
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
        IReadOnlyDictionary<Guid, PwGroup>? groupsById)
    {
        var budget = new DocumentBudget();
        var root = new XElement("Root");
        XElement parent = root;
        if (groupsById == null)
        {
            var group = new XElement("Group", Text(budget, "Name", groupName), Text(budget, "Notes", groupNotes));
            parent.Add(group);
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
                var node = BuildGroup(group, budget);
                parent.Add(node);
                parent = node;
            }
        }
        parent.Add(BuildEntry(entry, budget));
        return new XDocument(new XElement("KeePassFile", root));
    }

    private static XElement BuildGroup(PwGroup group, DocumentBudget budget)
    {
        static string Date(DateTime value) => XmlConvert.ToString(value.ToUniversalTime(), XmlDateTimeSerializationMode.Utc);
        static string Rule(bool? value) => value.HasValue ? (value.Value ? "True" : "False") : "Null";
        var result = new XElement("Group",
            Text(budget, "UUID", Convert.ToBase64String(GuidRfc4122.ToBytes(group.KeePassUuid ?? group.Id))),
            Text(budget, "Name", group.Name), Text(budget, "Notes", group.Notes),
            Text(budget, "IconID", group.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new XElement("Times",
                Text(budget, "CreationTime", Date(group.CreatedAt)), Text(budget, "LastModificationTime", Date(group.UpdatedAt)),
                Text(budget, "LastAccessTime", Date(group.LastAccessAt ?? group.UpdatedAt)),
                Text(budget, "ExpiryTime", Date(group.ExpiryDate ?? group.UpdatedAt)),
                Text(budget, "Expires", (group.ExpiryDate.HasValue).ToString()),
                Text(budget, "UsageCount", group.UsageCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                Text(budget, "LocationChanged", Date(group.LocationChangedAt ?? group.UpdatedAt))),
            Text(budget, "IsExpanded", XmlConvert.ToString(group.IsExpanded)),
            Text(budget, "DefaultAutoTypeSequence", group.DefaultAutoTypeSequence),
            Text(budget, "EnableAutoType", Rule(group.EnableAutoType)), Text(budget, "EnableSearching", Rule(group.EnableSearching)));
        if (!string.IsNullOrEmpty(group.Tags)) result.Add(Text(budget, "Tags", group.Tags));
        if (group.CustomIconUuid != Guid.Empty)
            result.Add(Text(budget, "CustomIconUUID", Convert.ToBase64String(GuidRfc4122.ToBytes(group.CustomIconUuid))));
        if (group.CustomData.Count > 0)
        {
            var data = new XElement("CustomData");
            foreach (var (key, value) in group.CustomData)
                data.Add(new XElement("Item", Text(budget, "Key", key), Text(budget, "Value", value)));
            result.Add(data);
        }
        return result;
    }

    private static XElement BuildEntry(PwEntry entry, DocumentBudget budget)
    {
        var result = new XElement("Entry",
            Text(budget, "UUID", Convert.ToBase64String(GuidRfc4122.ToBytes(entry.KeePassUuid ?? entry.Id))),
            Text(budget, "IconID", entry.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Text(budget, "ForegroundColor", entry.ForegroundColor),
            Text(budget, "BackgroundColor", entry.BackgroundColor),
            Text(budget, "OverrideURL", entry.OverrideUrl),
            Text(budget, "Tags", entry.Tags),
            new XElement("String", Text(budget, "Key", "Title"), Text(budget, "Value", entry.Title)),
            new XElement("String", Text(budget, "Key", "UserName"), Text(budget, "Value", entry.UserName)),
            new XElement("String", Text(budget, "Key", "Password"), Text(budget, "Value", entry.Password)),
            new XElement("String", Text(budget, "Key", "URL"), Text(budget, "Value", entry.Url)),
            new XElement("String", Text(budget, "Key", "Notes"), Text(budget, "Value", entry.Notes)),
            new XElement("Times",
                Text(budget, "CreationTime", entry.CreatedAt.ToUniversalTime().ToString("O")),
                Text(budget, "LastModificationTime", entry.UpdatedAt.ToUniversalTime().ToString("O")),
                Text(budget, "LastAccessTime", entry.LastAccessAt.ToUniversalTime().ToString("O")),
                Text(budget, "UsageCount", entry.UsageCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                Text(budget, "Expires", (entry.ExpiryDate.HasValue).ToString()),
                Text(budget, "ExpiryTime", entry.ExpiryDate?.ToUniversalTime().ToString("O")),
                Text(budget, "LocationChanged", entry.LocationChangedAt?.ToUniversalTime().ToString("O"))),
            new XElement("History", entry.History.Take(MaximumHistoryEntries).Select(history => BuildHistoryEntry(history, budget))),
            entry.Attachments.Select(attachment => new XElement("Binary",
                Text(budget, "Key", attachment.FileName), Text(budget, "Value", string.Empty))));

        if (entry.CustomIconUuid != Guid.Empty)
            result.Add(Text(budget, "CustomIconUUID", Convert.ToBase64String(GuidRfc4122.ToBytes(entry.CustomIconUuid))));

        foreach (var field in entry.CustomFields.Take(MaximumCustomFields))
            result.Add(new XElement("String", Text(budget, "Key", field.Key), Text(budget, "Value", field.Value)));
        return result;
    }

    private static XElement BuildHistoryEntry(PwEntryHistory history, DocumentBudget budget) => new("Entry",
        new XElement("String", Text(budget, "Key", "Title"), Text(budget, "Value", history.Title)),
        new XElement("String", Text(budget, "Key", "UserName"), Text(budget, "Value", history.UserName)),
        new XElement("String", Text(budget, "Key", "Password"), Text(budget, "Value", history.Password)),
        new XElement("String", Text(budget, "Key", "URL"), Text(budget, "Value", history.Url)),
        new XElement("String", Text(budget, "Key", "Notes"), Text(budget, "Value", history.Notes)),
        new XElement("Times", Text(budget, "LastModificationTime", history.SavedAt.ToUniversalTime().ToString("O"))));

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

    private static XElement Text(DocumentBudget budget, string name, string? value)
    {
        value ??= string.Empty;
        if (value.Length > MaximumValueLength) value = value[..MaximumValueLength];
        budget.Charge(value.Length);
        return new XElement(name, value);
    }
}
