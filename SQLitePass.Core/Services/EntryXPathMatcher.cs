using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using DgNet.Keepass;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

// KeePass exposes XPath over its XML 2.x representation. SQLitePass evaluates a
// bounded, in-memory representation of one entry and its direct group context;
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

    public bool Matches(PwEntry entry, string? groupName, string? groupNotes)
    {
        ArgumentNullException.ThrowIfNull(entry);
        XDocument document = BuildDocument(entry, groupName, groupNotes);
        XPathNavigator navigator = document.CreateNavigator();
        try
        {
            object result = navigator.Evaluate(_expression);
            return result switch
            {
                bool value => value,
                double value => value != 0 && !double.IsNaN(value),
                string value => value.Length != 0,
                XPathNodeIterator nodes => nodes.MoveNext(),
                _ => false
            };
        }
        catch (Exception ex) when (ex is XPathException or InvalidOperationException or ArgumentException or NotSupportedException)
        { throw new ArgumentException("Invalid or unsupported XPath expression."); }
    }

    private static XDocument BuildDocument(PwEntry entry, string? groupName, string? groupNotes)
    {
        var budget = new DocumentBudget();
        var group = new XElement("Group",
            Text(budget, "Name", groupName), Text(budget, "Notes", groupNotes),
            BuildEntry(entry, budget));
        return new XDocument(new XElement("KeePassFile", new XElement("Root", group)));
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
