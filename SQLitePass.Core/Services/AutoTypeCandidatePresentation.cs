using System.Globalization;
using System.Text;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static class AutoTypeCandidatePresentation
{
    private static string Visible(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var result = new StringBuilder();
        foreach (var rune in value.EnumerateRunes().Take(128))
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                result.Append(' ');
            else result.Append(rune.ToString());
        }
        return result.ToString().Trim();
    }

    public static string Label(AutoTypeCandidate candidate) =>
        string.Join(" · ", new[] { Visible(candidate.Title), Visible(candidate.UserName), candidate.Id.ToString("N") }
            .Where(part => part.Length > 0));

    public static string Title(AutoTypeCandidate candidate) => Visible(candidate.Title);
}
