using System.Text.RegularExpressions;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class AutoTypeWindowMatcher
{
    public const int MaximumAssociations = 64;
    private readonly Dictionary<string, Regex> _patterns = new(StringComparer.Ordinal);

    public bool Matches(string pattern, string title)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 1024 || title.Length > 4096)
            throw new InvalidDataException("Filtro finestra Auto-Type non valido.");
        if (!_patterns.TryGetValue(pattern, out var regex))
        {
            bool expression = pattern.Length >= 4 && pattern.StartsWith("//", StringComparison.Ordinal) && pattern.EndsWith("//", StringComparison.Ordinal);
            if (!expression && (pattern.Contains('{') || pattern.Contains('}')))
                throw new InvalidDataException("I segnaposto nei filtri finestra non sono supportati.");
            string source = expression ? pattern[2..^2] : @"\A" + Regex.Escape(pattern).Replace(@"\*", ".*") + @"\z";
            try
            {
                regex = new Regex(source, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
                    TimeSpan.FromMilliseconds(100));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            { throw new InvalidDataException("Espressione finestra Auto-Type non supportata.", ex); }
            if (_patterns.Count < 256) _patterns.Add(pattern, regex);
        }
        try { return regex.IsMatch(title); }
        catch (RegexMatchTimeoutException ex) { throw new InvalidOperationException("Filtro finestra Auto-Type scaduto.", ex); }
    }

    public void Validate(IReadOnlyList<AutoTypeWindowAssociation> associations)
    {
        if (associations.Count > MaximumAssociations) throw new InvalidDataException("Troppe associazioni Auto-Type.");
        foreach (var association in associations) _ = Matches(association.Window, "");
    }

    public AutoTypeWindowAssociation? FirstMatch(IReadOnlyList<AutoTypeWindowAssociation> associations, string title)
    {
        if (associations.Count > MaximumAssociations) throw new InvalidDataException("Troppe associazioni Auto-Type.");
        foreach (var association in associations)
            if (Matches(association.Window, title)) return association;
        return null;
    }
}
