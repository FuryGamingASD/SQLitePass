using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

// KeePass exposes XPath over its XML 2.x representation. SQLitePass evaluates a
// bounded, in-memory representation of one entry and its direct group context;
// no document() resolver, external URI, or custom extension function is enabled.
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
        _expression = XPathExpression.Compile(text);
    }

    public bool Matches(PwEntry entry, string? groupName, string? groupNotes)
    {
        ArgumentNullException.ThrowIfNull(entry);
        XDocument document = BuildDocument(entry, groupName, groupNotes);
        if (document.Descendants().Sum(element => element.Value.Length) > MaximumDocumentTextLength)
            throw new ArgumentException("XPath search data exceeds the bounded document limit.");

        XPathNavigator navigator = document.CreateNavigator();
        object result;
        try { result = navigator.Evaluate(_expression); }
        catch (Exception ex) when (ex is XPathException or InvalidOperationException)
        { throw new ArgumentException("Invalid or unsupported XPath expression.", ex); }
        return result switch
        {
            bool value => value,
            double value => value != 0 && !double.IsNaN(value),
            string value => value.Length != 0,
            XPathNodeIterator nodes => nodes.MoveNext(),
            _ => false
        };
    }

    private static XDocument BuildDocument(PwEntry entry, string? groupName, string? groupNotes)
    {
        var group = new XElement("Group",
            Text("Name", groupName), Text("Notes", groupNotes),
            BuildEntry(entry));
        return new XDocument(new XElement("KeePassFile", new XElement("Root", group)));
    }

    private static XElement BuildEntry(PwEntry entry)
    {
        var result = new XElement("Entry",
            Text("UUID", entry.Id.ToString("N")),
            Text("IconID", entry.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Text("Tags", entry.Tags),
            new XElement("String", Text("Key", "Title"), Text("Value", entry.Title)),
            new XElement("String", Text("Key", "UserName"), Text("Value", entry.UserName)),
            new XElement("String", Text("Key", "Password"), Text("Value", entry.Password)),
            new XElement("String", Text("Key", "URL"), Text("Value", entry.Url)),
            new XElement("String", Text("Key", "Notes"), Text("Value", entry.Notes)),
            new XElement("String", Text("Key", "OverrideURL"), Text("Value", entry.OverrideUrl)),
            new XElement("Times",
                Text("CreationTime", entry.CreatedAt.ToUniversalTime().ToString("O")),
                Text("LastModificationTime", entry.UpdatedAt.ToUniversalTime().ToString("O")),
                Text("LastAccessTime", entry.LastAccessAt.ToUniversalTime().ToString("O")),
                Text("UsageCount", entry.UsageCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                Text("Expires", (entry.ExpiryDate.HasValue).ToString()),
                Text("ExpiryTime", entry.ExpiryDate?.ToUniversalTime().ToString("O")),
                Text("LocationChanged", entry.LocationChangedAt?.ToUniversalTime().ToString("O"))),
            new XElement("History", entry.History.Take(MaximumHistoryEntries).Select(BuildHistoryEntry)),
            entry.Attachments.Select(attachment => new XElement("Binary",
                Text("Key", attachment.FileName), Text("Value", string.Empty))));

        foreach (var field in entry.CustomFields.Take(MaximumCustomFields))
            result.Add(new XElement("String", Text("Key", field.Key), Text("Value", field.Value)));
        return result;
    }

    private static XElement BuildHistoryEntry(PwEntryHistory history) => new("Entry",
        new XElement("String", Text("Key", "Title"), Text("Value", history.Title)),
        new XElement("String", Text("Key", "UserName"), Text("Value", history.UserName)),
        new XElement("String", Text("Key", "Password"), Text("Value", history.Password)),
        new XElement("String", Text("Key", "URL"), Text("Value", history.Url)),
        new XElement("String", Text("Key", "Notes"), Text("Value", history.Notes)),
        new XElement("Times", Text("LastModificationTime", history.SavedAt.ToUniversalTime().ToString("O"))));

    private static XElement Text(string name, string? value) => new(name, Bound(value));

    private static string Bound(string? value)
    {
        value ??= string.Empty;
        return value.Length <= MaximumValueLength ? value : value[..MaximumValueLength];
    }
}
