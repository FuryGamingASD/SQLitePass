using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>Interprets the quick search box independently of advanced search settings.</summary>
public static class QuickEntrySearch
{
    public static (string Text, EntrySearchOptions Options) Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 4096) throw new ArgumentException("Search text is too long.", nameof(text));
        text = text.Trim();
        bool regex = text.Length >= 4 && text.StartsWith("//", StringComparison.Ordinal) &&
            text.EndsWith("//", StringComparison.Ordinal);
        return (regex ? text[2..^2] : text, new EntrySearchOptions(Mode: regex ? EntrySearchMode.RegularExpression : EntrySearchMode.Simple));
    }

    public static void Validate(string text)
    {
        var (expression, options) = Parse(text);
        EntrySearchValidation.Validate(expression, options);
    }
}
