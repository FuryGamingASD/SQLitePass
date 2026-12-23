namespace SQLitePass.Core.Services;

public enum AutoTypeCommandWindowStyle
{
    Normal,
    Hidden,
    Minimized,
    Maximized
}

public sealed record AutoTypeCommandSpec(string ExecutablePath, string Arguments, bool WaitForExit,
    bool CaptureOutput, AutoTypeCommandWindowStyle WindowStyle);

/// <summary>Validates the direct-process subset of KeePass CMD without invoking a shell.</summary>
public static class AutoTypeCommandPolicy
{
    public const int MaximumExecutablePathLength = 1024;
    public const int MaximumArgumentsLength = 4096;
    public const int MaximumOutputLength = 65536;
    public const int MaximumAllowlistEntries = 32;
    public const int MaximumAllowlistTextLength = 32768;

    public static IReadOnlyList<string> NormalizeAllowlist(IEnumerable<string>? paths)
    {
        if (paths is null) return [];
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var result = new List<string>(MaximumAllowlistEntries);
        foreach (string? candidate in paths)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            if (result.Count == MaximumAllowlistEntries) break;
            string path = candidate.Trim();
            if (path.Length > MaximumExecutablePathLength || !Path.IsPathFullyQualified(path)) continue;
            try { path = Path.GetFullPath(path); }
            catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { continue; }
            if (!result.Contains(path, comparer)) result.Add(path);
        }
        return result;
    }

    public static IReadOnlyList<string> ParseAllowlistText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        if (text.Length > MaximumAllowlistTextLength)
            throw new ArgumentException("L'allowlist degli eseguibili è troppo lunga.", nameof(text));

        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var candidates = new List<string>(lines.Length);
        foreach (string line in lines)
        {
            string value = line.Trim();
            if (value.Length == 0) continue;
            if (value.Length > MaximumExecutablePathLength || !Path.IsPathFullyQualified(value))
                throw new ArgumentException("Ogni eseguibile deve essere un percorso assoluto valido.", nameof(text));
            candidates.Add(value);
        }

        if (candidates.Count > MaximumAllowlistEntries)
            throw new ArgumentException($"Sono consentiti al massimo {MaximumAllowlistEntries} eseguibili.", nameof(text));
        return NormalizeAllowlist(candidates);
    }

    public static bool IsAllowed(string executablePath, IEnumerable<string> allowlist)
    {
        ArgumentNullException.ThrowIfNull(executablePath);
        ArgumentNullException.ThrowIfNull(allowlist);
        string normalized;
        try { normalized = Path.GetFullPath(executablePath); }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { return false; }
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        return NormalizeAllowlist(allowlist).Contains(normalized, comparer);
    }

    public static AutoTypeCommandSpec Parse(string commandLine, string options)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(options);
        if (commandLine.Length is 0 or > MaximumExecutablePathLength + MaximumArgumentsLength)
            throw new AutoTypeSyntaxException("CMD: riga di comando vuota o troppo lunga.");
        (string executable, string arguments) = SplitCommandLine(commandLine);
        bool wait = true, capture = true;
        AutoTypeCommandWindowStyle style = AutoTypeCommandWindowStyle.Normal;
        string method = "C";
        if (options.Length > 1024) throw new AutoTypeSyntaxException("CMD: opzioni troppo lunghe.");
        foreach (string rawOption in options.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int equals = rawOption.IndexOf('=');
            if (equals <= 0 || equals == rawOption.Length - 1 || rawOption.IndexOf('=', equals + 1) >= 0)
                throw new AutoTypeSyntaxException("CMD: opzione non valida.");
            string name = rawOption[..equals].Trim().ToUpperInvariant();
            string value = rawOption[(equals + 1)..].Trim();
            switch (name)
            {
                case "M": method = value.ToUpperInvariant(); break;
                case "O": capture = ParseBoolean(value, "O"); break;
                case "W": wait = ParseBoolean(value, "W"); break;
                case "WS":
                    style = value.ToUpperInvariant() switch
                    {
                        "N" => AutoTypeCommandWindowStyle.Normal,
                        "H" => AutoTypeCommandWindowStyle.Hidden,
                        "MIN" => AutoTypeCommandWindowStyle.Minimized,
                        "MAX" => AutoTypeCommandWindowStyle.Maximized,
                        _ => throw new AutoTypeSyntaxException("CMD: stile finestra non valido.")
                    };
                    break;
                default: throw new AutoTypeSyntaxException("CMD: opzione non supportata.");
            }
        }
        if (method != "C") throw new AutoTypeSyntaxException("CMD: solo M=C senza shell è supportato.");
        if (!wait) throw new AutoTypeSyntaxException("CMD: W=0 non è supportato perché il processo deve restare sotto il timeout e la cancellazione di Auto-Type.");
        return new AutoTypeCommandSpec(executable, arguments, wait, capture, style);
    }

    private static bool ParseBoolean(string value, string name) => value switch
    {
        "0" => false,
        "1" => true,
        _ => throw new AutoTypeSyntaxException($"CMD: valore {name} non valido.")
    };

    private static (string Executable, string Arguments) SplitCommandLine(string commandLine)
    {
        string text = commandLine.Trim();
        if (text.Length == 0) throw new AutoTypeSyntaxException("CMD: eseguibile mancante.");
        string executable;
        int next;
        if (text[0] == '"')
        {
            int close = text.IndexOf('"', 1);
            if (close <= 1) throw new AutoTypeSyntaxException("CMD: percorso eseguibile quotato non valido.");
            executable = text[1..close]; next = close + 1;
        }
        else
        {
            next = text.IndexOfAny([' ', '\t']);
            if (next < 0) next = text.Length;
            executable = text[..next];
        }
        if (!Path.IsPathFullyQualified(executable) || executable.Length > MaximumExecutablePathLength)
            throw new AutoTypeSyntaxException("CMD: l'eseguibile deve essere un percorso assoluto.");
        try { executable = Path.GetFullPath(executable); }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        { throw new AutoTypeSyntaxException("CMD: percorso eseguibile non valido."); }
        string arguments = text[next..].TrimStart();
        if (arguments.Length > MaximumArgumentsLength) throw new AutoTypeSyntaxException("CMD: argomenti troppo lunghi.");
        return (executable, arguments);
    }
}
