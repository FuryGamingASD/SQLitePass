using System.Text.RegularExpressions;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed class AutoTypeWindowMatcher
{
    public const int MaximumAssociations = 64;
    private readonly Dictionary<string, Regex> _patterns = new(StringComparer.Ordinal);

    public bool Matches(string pattern, string title)
        => MatchesCore(pattern, title, allowLiteralBraces: false);

    private bool MatchesCore(string pattern, string title, bool allowLiteralBraces)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > (allowLiteralBraces ? 4096 : 1024) || title.Length > 4096)
            throw new InvalidDataException("Filtro finestra Auto-Type non valido.");
        if (!_patterns.TryGetValue(pattern, out var regex))
        {
            bool expression = pattern.Length >= 4 && pattern.StartsWith("//", StringComparison.Ordinal) && pattern.EndsWith("//", StringComparison.Ordinal);
            if (!allowLiteralBraces && !expression && (pattern.Contains('{') || pattern.Contains('}')))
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

    private static void ValidateRawPattern(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 1024)
            throw new InvalidDataException("Filtro finestra Auto-Type non valido.");
    }

    public void Validate(IReadOnlyList<AutoTypeWindowAssociation> associations)
        => Validate(associations, compilePattern: null);

    public void Validate(IReadOnlyList<AutoTypeWindowAssociation> associations, Func<string, string>? compilePattern)
    {
        if (associations.Count > MaximumAssociations) throw new InvalidDataException("Troppe associazioni Auto-Type.");
        foreach (var association in associations)
        {
            ValidateRawPattern(association.Window);
            string pattern = compilePattern?.Invoke(association.Window) ?? association.Window;
            if (compilePattern is not null && string.IsNullOrWhiteSpace(pattern)) continue;
            _ = MatchesCore(pattern, string.Empty, allowLiteralBraces: compilePattern is not null);
        }
    }

    public AutoTypeWindowAssociation? FirstMatch(IReadOnlyList<AutoTypeWindowAssociation> associations, string title)
        => FirstMatch(associations, title, compilePattern: null);

    public AutoTypeWindowAssociation? FirstMatch(IReadOnlyList<AutoTypeWindowAssociation> associations, string title,
        Func<string, string>? compilePattern)
    {
        if (associations.Count > MaximumAssociations) throw new InvalidDataException("Troppe associazioni Auto-Type.");
        foreach (var association in associations)
        {
            ValidateRawPattern(association.Window);
            string pattern = compilePattern?.Invoke(association.Window) ?? association.Window;
            if (!string.IsNullOrWhiteSpace(pattern) && MatchesCore(pattern, title, allowLiteralBraces: compilePattern is not null)) return association;
        }
        return null;
    }
}
