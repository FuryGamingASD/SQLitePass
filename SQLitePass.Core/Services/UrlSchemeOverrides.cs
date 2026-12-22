namespace SQLitePass.Core.Services;

public sealed record UrlSchemeOverride(string Scheme, string Template, bool Enabled);

/// <summary>Parses local URL scheme settings, one rule per line.</summary>
public static class UrlSchemeOverrides
{
    public const int MaximumSettingsLength = 65_536;

    public static IReadOnlyList<UrlSchemeOverride> Parse(string? settings)
    {
        if (string.IsNullOrWhiteSpace(settings)) return [];
        if (settings.Length > MaximumSettingsLength) throw InvalidSettings();
        var rules = new List<UrlSchemeOverride>();
        var schemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in settings.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            bool enabled = !line.StartsWith('#');
            if (!enabled) line = line[1..].TrimStart();
            int separator = line.IndexOf('=');
            if (separator <= 0) throw InvalidSettings();
            string scheme = line[..separator].Trim();
            string template = line[(separator + 1)..].Trim();
            if (!Uri.CheckSchemeName(scheme) || scheme.Length > 64 || !schemes.Add(scheme) ||
                template.Length == 0 || template.Length > EntryUrlService.MaximumTemplateLength ||
                template.Any(char.IsControl) || rules.Count >= 64)
                throw InvalidSettings();
            rules.Add(new(scheme.ToLowerInvariant(), template, enabled));
        }
        return rules;
    }

    internal static string? Match(string url, IReadOnlyList<UrlSchemeOverride> rules)
    {
        if (rules.Count == 0 || string.IsNullOrWhiteSpace(url)) return null;
        string source = url.Trim();
        int colon = source.IndexOf(':');
        string scheme = "https";
        if (colon > 0 && Uri.CheckSchemeName(source[..colon]) &&
            (source.AsSpan(colon + 1).StartsWith("//", StringComparison.Ordinal) ||
             colon + 1 < source.Length && !char.IsDigit(source[colon + 1])))
            scheme = source[..colon];
        return rules.FirstOrDefault(rule => rule.Enabled && string.Equals(rule.Scheme, scheme, StringComparison.OrdinalIgnoreCase))?.Template;
    }

    private static ArgumentException InvalidSettings() =>
        new("Invalid URL scheme overrides. Use one unique scheme = template rule per line.", "settings");
}
