using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public interface IAutoTypeInput
{
    IntPtr ForegroundWindow { get; }
    string WindowTitle(IntPtr window);
    uint ProcessId(IntPtr window);
    void Prepare(IReadOnlyList<AutoTypeStep> steps) { }
    int ClipboardPasteProcessingDelayMilliseconds => 100;
    IAutoTypeClipboardSession? BeginClipboardTransfer() => null;
    bool Activate(IntPtr window);
    IntPtr ActivateWindowByTitle(string title) => throw new PlatformNotSupportedException("Window-title activation is unavailable.");
    void Beep(int frequency, int durationMilliseconds) => throw new PlatformNotSupportedException("Beep output is unavailable.");
    void Character(char character);
    void Key(ushort key);
    void VirtualKey(ushort key, AutoTypeVirtualKeyFlags flags)
    {
        if ((flags & (AutoTypeVirtualKeyFlags.KeyDown | AutoTypeVirtualKeyFlags.KeyUp)) != 0)
            throw new PlatformNotSupportedException("Virtual-key hold/release is unavailable.");
        Key(key);
    }
    void ModifiedCharacter(char character, AutoTypeModifiers modifiers) =>
        throw new PlatformNotSupportedException("Modified Auto-Type input is unavailable.");
    void ModifiedKey(ushort key, AutoTypeModifiers modifiers) =>
        throw new PlatformNotSupportedException("Modified Auto-Type input is unavailable.");
    void PasteFromClipboard() => throw new PlatformNotSupportedException("Clipboard paste is unavailable for this Auto-Type input.");
}

public enum AutoTypePickCharsConversion
{
    None,
    DownArrow
}

/// <summary>Secret-free metadata and a temporary source buffer for a PICKCHARS dialog.</summary>
public sealed class AutoTypePickCharsRequest : IDisposable
{
    private char[] _source;

    internal AutoTypePickCharsRequest(string entryTitle, string fieldName, string source, int? count, bool hide,
        string cacheKey, AutoTypePickCharsConversion conversion, int conversionOffset, string conversionFormat)
    {
        EntryTitle = entryTitle;
        FieldName = fieldName;
        _source = source.ToCharArray();
        Count = count;
        Hide = hide;
        CacheKey = cacheKey;
        Conversion = conversion;
        ConversionOffset = conversionOffset;
        ConversionFormat = conversionFormat;
    }

    public string EntryTitle { get; }
    public string FieldName { get; }
    public ReadOnlySpan<char> Source => _source;
    public int? Count { get; }
    public bool Hide { get; }
    public AutoTypePickCharsConversion Conversion { get; }
    public int ConversionOffset { get; }
    public string ConversionFormat { get; }
    internal string CacheKey { get; }

    public void Dispose()
    {
        Array.Clear(_source, 0, _source.Length);
        _source = [];
    }
}

/// <summary>A temporary, clearable selection returned by a PICKCHARS adapter.</summary>
public sealed class AutoTypePickCharsResult : IDisposable
{
    private char[] _characters;

    private AutoTypePickCharsResult(char[] characters) => _characters = characters;

    public static AutoTypePickCharsResult FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new AutoTypePickCharsResult(text.ToCharArray());
    }

    internal ReadOnlySpan<char> Characters => _characters;

    public void Dispose()
    {
        Array.Clear(_characters, 0, _characters.Length);
        _characters = [];
    }
}

public sealed record AutoTypePickFieldOption(string Id, string DisplayName);

/// <summary>Non-secret field choices presented by a PICKFIELD adapter.</summary>
public sealed class AutoTypePickFieldRequest
{
    internal AutoTypePickFieldRequest(string entryTitle, IReadOnlyList<AutoTypePickFieldOption> options)
    {
        EntryTitle = entryTitle;
        Options = options;
    }

    public string EntryTitle { get; }
    public IReadOnlyList<AutoTypePickFieldOption> Options { get; }
}

public sealed class AutoTypeClipboardException : InvalidOperationException
{
    public AutoTypeClipboardException(string message) : base(message) { }
}

public sealed class AutoTypePasswordEncryptionException : InvalidOperationException
{
    public AutoTypePasswordEncryptionException(string message) : base(message) { }
}

public sealed class AutoTypeCommandException : InvalidOperationException
{
    public AutoTypeCommandException(string message) : base(message) { }
}

public sealed class AutoTypeCommandRequest : IDisposable
{
    private char[] _executablePath;
    private char[] _arguments;

    internal AutoTypeCommandRequest(string entryTitle, AutoTypeCommandSpec spec)
    {
        EntryTitle = entryTitle;
        _executablePath = spec.ExecutablePath.ToCharArray();
        _arguments = spec.Arguments.ToCharArray();
        WaitForExit = spec.WaitForExit;
        CaptureOutput = spec.CaptureOutput;
        WindowStyle = spec.WindowStyle;
    }

    public string EntryTitle { get; }
    public string ExecutablePath => new(_executablePath);
    public string Arguments => new(_arguments);
    public bool WaitForExit { get; }
    public bool CaptureOutput { get; }
    public AutoTypeCommandWindowStyle WindowStyle { get; }

    public void Dispose()
    {
        Array.Clear(_executablePath, 0, _executablePath.Length);
        Array.Clear(_arguments, 0, _arguments.Length);
        _executablePath = [];
        _arguments = [];
    }
}

[Flags]
public enum AutoTypeModifiers { None = 0, Shift = 1, Control = 2, Alt = 4 }

[Flags]
public enum AutoTypeVirtualKeyFlags { None = 0, Extended = 1, NonExtended = 2, KeyDown = 4, KeyUp = 8 }

public interface IAutoTypeClipboardSession : IDisposable
{
    bool TrySetText(ReadOnlySpan<char> text);
    bool IsCurrentTransfer() => true;
    void ClearTransient();
}

public sealed record AutoTypeStep
{
    private string _text;
    private string _clipboardText = string.Empty;
    private string _commandExecutablePath = string.Empty;
    private string _commandArguments = string.Empty;

    public AutoTypeStep(string Text = "", ushort Key = 0, int DelayMilliseconds = 0)
    {
        _text = Text;
        this.Key = Key;
        this.DelayMilliseconds = DelayMilliseconds;
    }

    public string Text { get => _text; init => _text = value; }
    public ushort Key { get; init; }
    public int DelayMilliseconds { get; init; }
    internal int KeypressDelayMilliseconds { get; set; } = 10;
    public AutoTypeModifiers GroupModifiers { get; internal set; }
    public AutoTypeModifiers FirstModifiers { get; internal set; }
    internal int RepeatCount { get; init; } = 1;
    internal bool IsVirtualKey { get; init; }
    internal AutoTypeVirtualKeyFlags VirtualKeyFlags { get; init; }
    internal bool IsAppActivate { get; init; }
    internal bool IsBeep { get; init; }
    internal int BeepFrequency { get; init; }
    internal int BeepDurationMilliseconds { get; init; }
    internal bool GenerateTimeOtpOnExecution { get; init; }
    internal bool GenerateHmacOtpOnExecution { get; init; }
    internal bool IsPickChars { get; init; }
    internal string PickCharsField { get; init; } = string.Empty;
    internal string PickCharsCacheKey { get; init; } = string.Empty;
    internal int? PickCharsCount { get; init; }
    internal bool PickCharsHide { get; init; }
    internal AutoTypePickCharsConversion PickCharsConversion { get; init; }
    internal int PickCharsConversionOffset { get; init; }
    internal string PickCharsConversionFormat { get; init; } = string.Empty;
    internal bool IsPickField { get; init; }
    internal bool IsClipboardGet { get; init; }
    internal bool IsClipboardSet { get; init; }
    internal bool GenerateEncryptedPasswordOnExecution { get; init; }
    internal bool IsCommand { get; init; }
    internal bool CommandWaitForExit { get; private set; }
    internal bool CommandCaptureOutput { get; private set; }
    internal AutoTypeCommandWindowStyle CommandWindowStyle { get; private set; }

    internal string ClipboardText => _clipboardText;
    internal AutoTypeCommandRequest CreateCommandRequest(string entryTitle) => new(entryTitle,
        new AutoTypeCommandSpec(_commandExecutablePath, _commandArguments, CommandWaitForExit, CommandCaptureOutput, CommandWindowStyle));
    internal void SetCommand(AutoTypeCommandSpec spec)
    {
        _commandExecutablePath = spec.ExecutablePath;
        _commandArguments = spec.Arguments;
        CommandWaitForExit = spec.WaitForExit;
        CommandCaptureOutput = spec.CaptureOutput;
        CommandWindowStyle = spec.WindowStyle;
    }
    internal void SetClipboardText(string text) => _clipboardText = text;
    internal void ClearSensitiveText()
    {
        _text = string.Empty;
        _clipboardText = string.Empty;
        _commandExecutablePath = string.Empty;
        _commandArguments = string.Empty;
    }
    internal void SetSensitiveText(string text) => _text = text;

    public void Deconstruct(out string Text, out ushort Key, out int DelayMilliseconds)
    {
        Text = this.Text;
        Key = this.Key;
        DelayMilliseconds = this.DelayMilliseconds;
    }
}

public static class AutoTypeService
{
    internal const ushort LeftKey = 0x25;
    internal const ushort RightKey = 0x27;
    private const ushort BackspaceKey = 0x08;
    private const ushort SelectAllKey = 0x41;
    private const int MaximumKeyRepeatCount = 1000;
    private const int MaximumRepeatedKeyPresses = 4096;
    private const int MaximumVirtualKeyEvents = 4096;
    private const int MaximumAppActivateTitleLength = 512;
    private const int MaximumBeepDurationMilliseconds = 30000;
    private const int DefaultKeypressDelayMilliseconds = 10;
    private const int MaximumKeypressDelayMilliseconds = 10000;
    private const int MaximumAdditionalSequenceDelayMilliseconds = 30000;
    private const int MaximumPickCharsCount = 4096;
    private const int MaximumPickCharsFormatLength = 32;
    private const int MaximumPickCharsKeyPresses = 4096;
    private const ushort DownKey = 0x28;
    // Cross-platform input adapters use Windows virtual-key values as the shared key identifiers.
    private static readonly Dictionary<string, ushort> SpecialAutoTypeKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TAB"] = 0x09, ["ENTER"] = 0x0D, ["UP"] = 0x26, ["DOWN"] = 0x28,
        ["LEFT"] = 0x25, ["RIGHT"] = 0x27, ["INSERT"] = 0x2D, ["INS"] = 0x2D,
        ["DELETE"] = 0x2E, ["DEL"] = 0x2E, ["HOME"] = 0x24, ["END"] = 0x23,
        ["PGUP"] = 0x21, ["PGDN"] = 0x22, ["SPACE"] = 0x20, ["BACKSPACE"] = 0x08,
        ["BS"] = 0x08, ["BKSP"] = 0x08, ["BREAK"] = 0x03, ["CAPSLOCK"] = 0x14,
        ["ESC"] = 0x1B, ["WIN"] = 0x5B, ["LWIN"] = 0x5B, ["RWIN"] = 0x5C,
        ["APPS"] = 0x5D, ["HELP"] = 0x2F, ["NUMLOCK"] = 0x90, ["PRTSC"] = 0x2C,
        ["SCROLLLOCK"] = 0x91, ["ADD"] = 0x6B, ["SUBTRACT"] = 0x6D,
        ["MULTIPLY"] = 0x6A, ["DIVIDE"] = 0x6F
    };
    private readonly record struct ReferenceKey(char WantedField, char SearchField, string SearchText);

    private sealed class SprCompilationState
    {
        public HashSet<ReferenceKey> ActiveReferences { get; } = [];
    }

    public static IReadOnlyList<AutoTypeStep> Parse(PwEntry entry, string? groupNotes = null)
    {
        return ParseSteps(entry, groupNotes: groupNotes);
    }

    public static IReadOnlyList<AutoTypeStep> Parse(PwEntry entry, string? groupNotes, string? groupName, string? groupPath) =>
        ParseSteps(entry, groupNotes: groupNotes, groupName: groupName, groupPath: groupPath);

    public static IReadOnlyList<AutoTypeStep> Parse(PwEntry entry, string? groupNotes, string? groupName,
        string? groupPath, IReadOnlyList<PasswordGeneratorProfile>? passwordProfiles) =>
        ParseSteps(entry, groupNotes: groupNotes, groupName: groupName, groupPath: groupPath,
            passwordProfiles: passwordProfiles);

    public static void ValidateSequence(PwEntry entry)
    {
        var steps = ParseSteps(entry, groupNotes: string.Empty, validateOnly: true);
        ClearSteps(steps);
        ValidateWindowAssociations(entry, entry.AutoTypeAssociations);
    }

    /// <summary>
    /// Validates window filters and per-window sequences before an editor commits them.
    /// The caller can validate a draft association list without replacing the entry's stored list.
    /// </summary>
    public static void ValidateWindowAssociations(PwEntry entry, IReadOnlyList<AutoTypeWindowAssociation> associations)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(associations);
        new AutoTypeWindowMatcher().Validate(associations,
            pattern => ExpandWindowPattern(pattern, entry, string.Empty, string.Empty, string.Empty,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, validateOnly: true));
        foreach (var association in associations)
        {
            var associationSteps = ParseSteps(entry, sequenceOverride: association.Sequence, groupNotes: string.Empty, validateOnly: true);
            ClearSteps(associationSteps);
        }
    }

    /// <summary>Validates one association list against every selected entry without mutating any entry.</summary>
    public static void ValidateWindowAssociations(IReadOnlyList<PwEntry> entries,
        IReadOnlyList<AutoTypeWindowAssociation> associations)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(associations);
        foreach (var entry in entries)
        {
            if (entry.AutoTypeEnabled)
            {
                ValidateWindowAssociations(entry, associations);
                continue;
            }

            PwEntry validationCopy = entry.DeepClone();
            try
            {
                validationCopy.AutoTypeEnabled = true;
                ValidateWindowAssociations(validationCopy, associations);
            }
            finally { validationCopy.ClearSecrets(); }
        }
    }

    public static string ResolveSequence(PwEntry entry, string windowTitle, string? inheritedGroupSequence = null)
    {
        return ResolveSequence(entry, windowTitle, inheritedGroupSequence, string.Empty, string.Empty, string.Empty);
    }

    public static string ResolveSequence(PwEntry entry, string windowTitle, string? inheritedGroupSequence,
        string? groupNotes, string? groupName, string? groupPath)
        => ResolveSequenceCore(entry, windowTitle, inheritedGroupSequence, groupNotes, groupName, groupPath, null);

    internal static string ResolveSequence(PwEntry entry, string windowTitle, string? inheritedGroupSequence,
        string? groupNotes, string? groupName, string? groupPath,
        Func<char, string, AutoTypeReferenceTarget?> referenceResolver)
    {
        ArgumentNullException.ThrowIfNull(referenceResolver);
        return ResolveSequenceCore(entry, windowTitle, inheritedGroupSequence, groupNotes, groupName, groupPath, referenceResolver);
    }

    private static string ResolveSequenceCore(PwEntry entry, string windowTitle, string? inheritedGroupSequence,
        string? groupNotes, string? groupName, string? groupPath,
        Func<char, string, AutoTypeReferenceTarget?>? referenceResolver)
    {
        DateTimeOffset localNow = DateTimeOffset.Now;
        DateTimeOffset utcNow = localNow.ToUniversalTime();
        string? sequence = new AutoTypeWindowMatcher().FirstMatch(entry.AutoTypeAssociations, windowTitle,
            referenceResolver == null
                ? pattern => ExpandWindowPattern(pattern, entry, groupNotes, groupName, groupPath, localNow, utcNow)
                : pattern => ExpandWindowPattern(pattern, entry, groupNotes, groupName, groupPath, localNow, utcNow, referenceResolver))?.Sequence;
        if (!string.IsNullOrWhiteSpace(sequence)) return sequence;
        if (!string.IsNullOrWhiteSpace(entry.AutoTypeSequence)) return entry.AutoTypeSequence;
        return string.IsNullOrWhiteSpace(inheritedGroupSequence) ? "{USERNAME}{TAB}{PASSWORD}{ENTER}" : inheritedGroupSequence;
    }

    internal static AutoTypeExecutionPlan CreateExecutionPlan(PwEntry entry, string windowTitle,
        string? inheritedGroupSequence, string? groupNotes, string? groupName, string? groupPath,
        Func<char, string, AutoTypeReferenceTarget?> referenceResolver,
        IReadOnlyList<PasswordGeneratorProfile>? passwordProfiles = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(referenceResolver);
        string sequence = ResolveSequence(entry, windowTitle, inheritedGroupSequence,
            groupNotes, groupName, groupPath, referenceResolver);
        List<AutoTypeStep> steps = ParseSteps(entry, deferTimeOtp: true, sequenceOverride: sequence,
            groupNotes: groupNotes, groupName: groupName, groupPath: groupPath,
            validateOnly: false, referenceResolver: referenceResolver, passwordProfiles: passwordProfiles);
        return new AutoTypeExecutionPlan(entry, steps);
    }

    internal static bool WindowPatternsRequireSensitiveEntry(PwEntry entry)
    {
        static bool RequiresSensitiveValue(string? pattern) => pattern?.Contains("{PASSWORD}", StringComparison.OrdinalIgnoreCase) == true ||
            pattern?.Contains("{NOTES}", StringComparison.OrdinalIgnoreCase) == true ||
            pattern?.Contains("{S:", StringComparison.OrdinalIgnoreCase) == true;

        return RequiresSensitiveValue(entry.Title) || RequiresSensitiveValue(entry.Url) ||
            entry.AutoTypeAssociations.Any(association => RequiresSensitiveValue(association.Window));
    }

    internal static string ExpandWindowPattern(string pattern, PwEntry entry, string? groupNotes, string? groupName,
        string? groupPath, DateTimeOffset localNow, DateTimeOffset utcNow, bool validateOnly = false)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(entry);
        if (pattern.Length > 1024) throw new InvalidDataException("Filtro finestra Auto-Type non valido.");
        return CompileSprText(pattern, entry, groupNotes, groupName, groupPath, localNow, utcNow,
            expandEntryFields: true, validateOnly: validateOnly, referenceResolver: null, state: new SprCompilationState());
    }

    internal static string ExpandWindowPattern(string pattern, PwEntry entry, string? groupNotes, string? groupName,
        string? groupPath, DateTimeOffset localNow, DateTimeOffset utcNow,
        Func<char, string, AutoTypeReferenceTarget?> referenceResolver)
    {
        ArgumentNullException.ThrowIfNull(referenceResolver);
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(entry);
        if (pattern.Length > 1024) throw new InvalidDataException("Filtro finestra Auto-Type non valido.");
        return CompileSprText(pattern, entry, groupNotes, groupName, groupPath, localNow, utcNow,
            expandEntryFields: true, validateOnly: false, referenceResolver: referenceResolver, state: new SprCompilationState());
    }

    internal static string ExpandUrlTemplate(string template, PwEntry entry, DateTimeOffset now,
        string? groupName, string? groupPath, string? groupNotes,
        Func<char, string, AutoTypeReferenceTarget?>? referenceResolver) =>
        CompileSprText(template, entry, groupNotes, groupName, groupPath, now, now.ToUniversalTime(),
            expandEntryFields: true, validateOnly: false, referenceResolver: referenceResolver, state: new SprCompilationState());

    private static string CompileSprText(string text, PwEntry entry, string? groupNotes, string? groupName,
        string? groupPath, DateTimeOffset localNow, DateTimeOffset utcNow, bool expandEntryFields,
        bool validateOnly, Func<char, string, AutoTypeReferenceTarget?>? referenceResolver,
        SprCompilationState state, int depth = 0)
    {
        if (depth > 12) throw new AutoTypeReferenceException("Espansione ricorsiva dei placeholder Auto-Type troppo profonda.");
        string environmentExpanded = ExpandEnvironmentVariables(text, Environment.GetEnvironmentVariable);
        var result = new StringBuilder(Math.Min(environmentExpanded.Length, 4096));
        int scan = 0;
        while (scan < environmentExpanded.Length)
        {
            int open = environmentExpanded.IndexOf('{', scan);
            if (open < 0)
            {
                AppendBounded(result, environmentExpanded.AsSpan(scan), 4096);
                break;
            }
            AppendBounded(result, environmentExpanded.AsSpan(scan, open - scan), 4096);
            int close = FindPlaceholderClose(environmentExpanded, open);
            if (close < 0)
            {
                if (environmentExpanded.AsSpan(open).StartsWith("{C:", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Placeholder Auto-Type C malformato.");
                AppendBounded(result, environmentExpanded.AsSpan(open), 4096);
                break;
            }

            ReadOnlySpan<char> token = environmentExpanded.AsSpan(open, close - open + 1);
            if (TryExpandCommentPlaceholder(token, out _))
            {
                // KeePass comments are removed from the compiled value.
            }
            else if (TryCompileTextTransformation(token, entry, groupNotes, groupName, groupPath, localNow, utcNow,
                validateOnly, referenceResolver, state, depth, out string transformed))
                AppendBounded(result, transformed.AsSpan(), 4096);
            else if (TryExpandFieldReference(token, entry, groupNotes, groupName, groupPath, localNow, utcNow,
                validateOnly, referenceResolver, state, depth, out string referenced))
                AppendBounded(result, referenced.AsSpan(), 4096);
            else if (IsWindowPlaceholder(token))
            {
                if (!expandEntryFields) AppendBounded(result, token, 4096);
                else if (validateOnly) AppendBounded(result, "x", 4096);
                else if (TryExpandWindowPlaceholder(token, entry, groupNotes, groupName, groupPath, localNow, utcNow,
                    out string expanded)) AppendBounded(result, expanded.AsSpan(), 4096);
                else throw new InvalidDataException("Segnaposto KeePass non supportato.");
            }
            else AppendBounded(result, token, 4096);

            scan = close + 1;
        }
        return result.ToString();
    }

    private static int FindPlaceholderClose(string text, int open)
    {
        int nested = 0;
        for (int i = open + 1; i < text.Length; i++)
        {
            if (text[i] == '{') nested++;
            else if (text[i] == '}')
            {
                if (nested == 0) return i;
                nested--;
            }
        }
        return -1;
    }

    private static void AppendBounded(StringBuilder destination, ReadOnlySpan<char> text, int maximumLength)
    {
        if (text.Length > maximumLength - destination.Length)
            throw new InvalidDataException("Testo Auto-Type troppo lungo dopo l’espansione.");
        destination.Append(text);
    }

    internal static string ExpandEnvironmentVariables(string text, Func<string, string?> getVariable)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(getVariable);
        var result = new StringBuilder(Math.Min(text.Length, 4096));
        int scan = 0;
        while (scan < text.Length)
        {
            int open = text.IndexOf('%', scan);
            if (open < 0)
            {
                AppendBounded(result, text.AsSpan(scan), 4096);
                break;
            }
            int close = text.IndexOf('%', open + 1);
            if (close <= open + 1)
            {
                AppendBounded(result, text.AsSpan(scan, open - scan + 1), 4096);
                scan = open + 1;
                continue;
            }

            AppendBounded(result, text.AsSpan(scan, open - scan), 4096);
            string name = text[(open + 1)..close];
            string? value = name.Length <= 256 ? getVariable(name) : null;
            if (value is null) AppendBounded(result, text.AsSpan(open, close - open + 1), 4096);
            else AppendBounded(result, value.AsSpan(), 4096);
            scan = close + 1;
        }
        return result.ToString();
    }

    private static bool TryCompileTextTransformation(ReadOnlySpan<char> token, PwEntry entry, string? groupNotes,
        string? groupName, string? groupPath, DateTimeOffset localNow, DateTimeOffset utcNow, bool validateOnly,
        Func<char, string, AutoTypeReferenceTarget?>? referenceResolver, SprCompilationState state,
        int depth, out string value)
    {
        if (token.StartsWith("{T-CONV:", StringComparison.OrdinalIgnoreCase))
        {
            string[] parameters = ParseDelimitedPlaceholder(token, "{T-CONV:", parameterCount: 2);
            string input = CompileSprText(parameters[0], entry, groupNotes, groupName, groupPath, localNow, utcNow,
                expandEntryFields: true, validateOnly: validateOnly, referenceResolver: referenceResolver,
                state: state, depth: depth + 1);
            string conversion = CompileSprText(parameters[1], entry, groupNotes, groupName, groupPath, localNow, utcNow,
                expandEntryFields: true, validateOnly: validateOnly, referenceResolver: referenceResolver,
                state: state, depth: depth + 1);
            value = ConvertPlaceholderText(input, conversion);
            return true;
        }
        if (token.StartsWith("{T-REPLACE-RX:", StringComparison.OrdinalIgnoreCase))
        {
            string[] parameters = ParseDelimitedPlaceholder(token, "{T-REPLACE-RX:", parameterCount: 3);
            string input = CompileSprText(parameters[0], entry, groupNotes, groupName, groupPath, localNow, utcNow,
                expandEntryFields: true, validateOnly: validateOnly, referenceResolver: referenceResolver,
                state: state, depth: depth + 1);
            string search = CompileSprText(parameters[1], entry, groupNotes, groupName, groupPath, localNow, utcNow,
                expandEntryFields: true, validateOnly: validateOnly, referenceResolver: referenceResolver,
                state: state, depth: depth + 1);
            string replacement = CompileSprText(parameters[2], entry, groupNotes, groupName, groupPath, localNow, utcNow,
                expandEntryFields: true, validateOnly: validateOnly, referenceResolver: referenceResolver,
                state: state, depth: depth + 1);
            try { value = Regex.Replace(input, search, replacement, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
            catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
            { throw new InvalidDataException("Trasformazione regex Auto-Type non valida o scaduta.", ex); }
            if (value.Length > 4096) throw new InvalidDataException("Testo Auto-Type troppo lungo dopo la trasformazione.");
            return true;
        }
        value = string.Empty;
        return false;
    }

    private static bool TryExpandCommentPlaceholder(ReadOnlySpan<char> token, out string value)
    {
        value = string.Empty;
        if (!token.StartsWith("{C:", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Length < 4 || token[^1] != '}')
            throw new InvalidDataException("Placeholder Auto-Type C malformato.");
        return true;
    }

    private static bool TryExpandNewPasswordPlaceholder(ReadOnlySpan<char> token, PwEntry entry,
        IReadOnlyList<PasswordGeneratorProfile>? profiles, ref bool resolved, ref string? generated,
        out string value)
    {
        value = string.Empty;
        if (!token.StartsWith("{NEWPASSWORD", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Equals("{NEWPASSWORD}", StringComparison.OrdinalIgnoreCase))
        {
            if (!resolved) ResolveNewPassword(entry, profileName: null, pattern: null, randomlyPermute: false,
                profiles, ref resolved, ref generated);
            value = generated!;
            return true;
        }

        if (!token.StartsWith("{NEWPASSWORD:", StringComparison.OrdinalIgnoreCase) || token[^1] != '}' ||
            token.Length < 16)
            throw new AutoTypeSyntaxException("Placeholder NEWPASSWORD malformato.");

        char separator = token[13];
        if (separator is '{' or '}' || char.IsControl(separator))
            throw new AutoTypeSyntaxException("Separatore NEWPASSWORD non valido.");
        ReadOnlySpan<char> body = token[14..^1];
        if (body.Length == 0 || body[^1] != separator)
            throw new AutoTypeSyntaxException("Placeholder NEWPASSWORD senza separatore finale.");

        var parts = new List<string>();
        int start = 0;
        for (int index = 0; index < body.Length; index++)
        {
            if (body[index] != separator) continue;
            parts.Add(body[start..index].ToString());
            start = index + 1;
        }
        if (parts.Count == 0 || parts[0].Length is < 1 or > 64)
            throw new AutoTypeSyntaxException("Profilo NEWPASSWORD non valido.");

        string? profileName = parts[0];
        string? pattern = null;
        bool randomlyPermute = false;
        if (string.Equals(profileName, "#", StringComparison.Ordinal))
        {
            if (parts.Count is < 2 or > 3 || parts[1].Length is < 1 or > 4096)
                throw new AutoTypeSyntaxException("Pattern NEWPASSWORD non valido.");
            pattern = parts[1];
            if (parts.Count == 3)
            {
                if (!parts[2].Equals("R=1", StringComparison.OrdinalIgnoreCase) &&
                    !parts[2].Equals("R=0", StringComparison.OrdinalIgnoreCase))
                    throw new AutoTypeSyntaxException("Opzione NEWPASSWORD non valida.");
                randomlyPermute = parts[2].EndsWith("1", StringComparison.Ordinal);
            }
        }
        else if (parts.Count != 1)
            throw new AutoTypeSyntaxException("Parametri NEWPASSWORD non validi.");

        if (!resolved) ResolveNewPassword(entry, profileName, pattern, randomlyPermute,
            profiles, ref resolved, ref generated);
        value = generated!;
        return true;
    }

    private static void ResolveNewPassword(PwEntry entry, string? profileName, string? pattern,
        bool randomlyPermute, IReadOnlyList<PasswordGeneratorProfile>? profiles, ref bool resolved,
        ref string? generated)
    {
        PasswordGeneratorOptions options;
        if (pattern is not null)
        {
            options = new PasswordGeneratorOptions
            {
                UsePattern = true,
                Pattern = pattern,
                RandomlyPermutePattern = randomlyPermute
            };
        }
        else if (string.Equals(profileName, "~", StringComparison.Ordinal))
        {
            if (!PasswordGenerator.TryDeriveOptionsFromPreviousPassword(entry.Password, out options))
                throw new AutoTypeSyntaxException("Non è possibile derivare il profilo NEWPASSWORD dalla password corrente.");
        }
        else
        {
            PasswordGeneratorProfile? selected = profileName is null
                ? profiles?.LastOrDefault(candidate => candidate.UseForNewEntries)
                : profiles?.LastOrDefault(candidate => string.Equals(candidate.Name, profileName, StringComparison.OrdinalIgnoreCase)) ??
                    profiles?.LastOrDefault(candidate => candidate.UseForNewEntries);
            options = selected?.Options.Copy() ?? new PasswordGeneratorOptions();
        }

        try { generated = PasswordGenerator.Generate(options); }
        catch (ArgumentException error)
        {
            throw new AutoTypeSyntaxException($"Profilo NEWPASSWORD non valido: {error.Message}");
        }
        if (generated.Length > 4096)
            throw new AutoTypeSyntaxException("Password NEWPASSWORD troppo lunga.");
        resolved = true;
    }

    private static bool TryExpandFieldReference(ReadOnlySpan<char> token, PwEntry currentEntry, string? groupNotes,
        string? groupName, string? groupPath, DateTimeOffset localNow, DateTimeOffset utcNow, bool validateOnly,
        Func<char, string, AutoTypeReferenceTarget?>? referenceResolver, SprCompilationState state,
        int depth, out string value)
    {
        value = string.Empty;
        if (!token.StartsWith("{REF:", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Length < 11 || token[^1] != '}' || token[6] != '@' || token[8] != ':')
            throw new AutoTypeReferenceException("Riferimento KeePass malformato.");

        char wantedField = char.ToUpperInvariant(token[5]);
        char searchField = char.ToUpperInvariant(token[7]);
        if (wantedField is not ('T' or 'U' or 'P' or 'A' or 'N' or 'I') ||
            searchField is not ('T' or 'U' or 'P' or 'A' or 'N' or 'I' or 'O'))
            throw new AutoTypeReferenceException("Campo del riferimento KeePass non supportato.");

        string searchText = CompileSprText(token[9..^1].ToString(), currentEntry, groupNotes, groupName, groupPath,
            localNow, utcNow, expandEntryFields: true, validateOnly: validateOnly,
            referenceResolver: referenceResolver, state: state, depth: depth + 1);
        if (referenceResolver == null)
        {
            if (!validateOnly) throw new AutoTypeReferenceException("La risoluzione di {REF:...} richiede il contesto del vault.");
            value = token.ToString();
            return true;
        }

        var key = new ReferenceKey(wantedField, searchField, searchText);
        if (!state.ActiveReferences.Add(key))
            throw new AutoTypeReferenceException("Riferimento KeePass ricorsivo.");
        try
        {
            using AutoTypeReferenceTarget? target = referenceResolver(searchField, searchText);
            if (target == null)
            {
                if (validateOnly) { value = token.ToString(); return true; }
                throw new AutoTypeReferenceException("Riferimento KeePass non risolto.");
            }

            string referencedField = wantedField switch
            {
                'T' => target.Entry.Title,
                'U' => target.Entry.UserName,
                'P' => target.Entry.Password,
                'A' => target.Entry.Url,
                'N' => target.Entry.Notes,
                'I' => Convert.ToHexString(target.Entry.Id.ToByteArray()),
                _ => throw new AutoTypeReferenceException("Campo del riferimento KeePass non supportato.")
            };
            value = CompileSprText(referencedField ?? string.Empty, target.Entry,
                target.GroupNotes, target.GroupName, target.GroupPath, localNow, utcNow,
                expandEntryFields: true, validateOnly: validateOnly,
                referenceResolver: referenceResolver, state: state, depth: depth + 1);
            return true;
        }
        finally { state.ActiveReferences.Remove(key); }
    }

    private static string[] ParseDelimitedPlaceholder(ReadOnlySpan<char> token, string prefix, int parameterCount)
    {
        if (!token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || token.Length <= prefix.Length + 1 || token[^1] != '}')
            throw new InvalidDataException("Trasformazione Auto-Type malformata.");
        char separator = token[prefix.Length];
        if (separator is '{' or '}' || char.IsControl(separator))
            throw new InvalidDataException("Separatore trasformazione Auto-Type non valido.");
        ReadOnlySpan<char> body = token[(prefix.Length + 1)..^1];
        var parameters = new List<string>(parameterCount);
        int start = 0;
        for (int i = 0; i < body.Length; i++)
        {
            if (body[i] != separator) continue;
            parameters.Add(body[start..i].ToString());
            start = i + 1;
        }
        if (start != body.Length || parameters.Count != parameterCount)
            throw new InvalidDataException("Parametri trasformazione Auto-Type non validi.");
        return parameters.ToArray();
    }

    private static string ConvertPlaceholderText(string text, string conversion) => conversion.Trim().ToUpperInvariant() switch
    {
        "UPPER" or "U" => text.ToUpperInvariant(),
        "LOWER" or "L" => text.ToLowerInvariant(),
        "BASE64" => EncodeText(text, base64: true),
        "HEX" => EncodeText(text, base64: false),
        "URI" => Uri.EscapeDataString(text),
        "URI-DEC" => Uri.UnescapeDataString(text),
        "RAW" => text,
        _ => throw new InvalidDataException("Tipo trasformazione Auto-Type non supportato.")
    };

    private static string EncodeText(string text, bool base64)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        try { return base64 ? Convert.ToBase64String(bytes) : Convert.ToHexString(bytes); }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
    }

    private static bool IsWindowPlaceholder(ReadOnlySpan<char> token) =>
        token.Equals("{TITLE}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{USERNAME}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{PASSWORD}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{NOTES}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{UUID}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{GROUP}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{GROUP_PATH}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{GROUP_NOTES}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{GROUP_SEL}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{GROUP_SEL_PATH}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{GROUP_SEL_NOTES}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{EDGE}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{FIREFOX}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{GOOGLECHROME}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{INTERNETEXPLORER}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{OPERA}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{SAFARI}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{APPDIR}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{ENV_DIRSEP}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{ENV_APPDATA}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{ENV_LOCALAPPDATA}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{ENV_PROGRAMFILES}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{ENV_PROGRAMFILES_X86}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{ENV_USERPROFILE}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{ENV_WINDIR}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DB_PATH}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DB_DIR}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DB_NAME}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DB_BASENAME}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DB_EXT}", StringComparison.OrdinalIgnoreCase) ||
        token.StartsWith("{S:", StringComparison.OrdinalIgnoreCase) && token.Length > 4 ||
        IsDateTimePlaceholder(token) || IsUrlPlaceholder(token);

    private static bool IsDateTimePlaceholder(ReadOnlySpan<char> token) =>
        token.Equals("{DT_SIMPLE}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_YEAR}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_MONTH}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_DAY}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_HOUR}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_MINUTE}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_SECOND}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_UTC_SIMPLE}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_UTC_YEAR}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_UTC_MONTH}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_UTC_DAY}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_UTC_HOUR}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_UTC_MINUTE}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{DT_UTC_SECOND}", StringComparison.OrdinalIgnoreCase);

    private static bool IsUrlPlaceholder(ReadOnlySpan<char> token) =>
        token.Equals("{URL:RMVSCM}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:SCM}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:HOST}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:PORT}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:PATH}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:QUERY}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:USERINFO}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:USERNAME}", StringComparison.OrdinalIgnoreCase) ||
        token.Equals("{URL:PASSWORD}", StringComparison.OrdinalIgnoreCase);

    private static bool TryExpandWindowPlaceholder(ReadOnlySpan<char> token, PwEntry entry, string? groupNotes,
        string? groupName, string? groupPath, DateTimeOffset localNow, DateTimeOffset utcNow, out string value)
    {
        if (token.Equals("{TITLE}", StringComparison.OrdinalIgnoreCase)) value = entry.Title;
        else if (token.Equals("{USERNAME}", StringComparison.OrdinalIgnoreCase)) value = entry.UserName;
        else if (token.Equals("{PASSWORD}", StringComparison.OrdinalIgnoreCase)) value = entry.Password;
        else if (token.Equals("{URL}", StringComparison.OrdinalIgnoreCase)) value = entry.Url;
        else if (token.Equals("{NOTES}", StringComparison.OrdinalIgnoreCase)) value = entry.Notes;
        else if (token.Equals("{UUID}", StringComparison.OrdinalIgnoreCase)) value = Convert.ToHexString(entry.Id.ToByteArray());
        else if (token.Equals("{GROUP}", StringComparison.OrdinalIgnoreCase)) value = groupName ?? string.Empty;
        else if (token.Equals("{GROUP_PATH}", StringComparison.OrdinalIgnoreCase)) value = groupPath ?? string.Empty;
        else if (token.Equals("{GROUP_NOTES}", StringComparison.OrdinalIgnoreCase)) value = groupNotes ?? string.Empty;
        else if (token.Equals("{GROUP_SEL}", StringComparison.OrdinalIgnoreCase)) value = groupName ?? string.Empty;
        else if (token.Equals("{GROUP_SEL_PATH}", StringComparison.OrdinalIgnoreCase)) value = groupPath ?? string.Empty;
        else if (token.Equals("{GROUP_SEL_NOTES}", StringComparison.OrdinalIgnoreCase)) value = groupNotes ?? string.Empty;
        else if (TryExpandSystemPlaceholder(token, entry, out value)) return true;
        else if (token.StartsWith("{S:", StringComparison.OrdinalIgnoreCase))
        {
            string name = token[3..^1].ToString();
            value = entry.CustomFields.FirstOrDefault(field => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
        }
        else if (TryExpandDateTime(token, localNow, utcNow, out value)) return true;
        else if (TryExpandUrlComponent(token, entry.Url, out value)) return true;
        else { value = string.Empty; return false; }
        return true;
    }

    private static bool TryExpandSystemPlaceholder(ReadOnlySpan<char> token, PwEntry entry, out string value)
    {
        if (TryExpandBrowserPlaceholder(token, out value)) return true;
        if (token.Equals("{APPDIR}", StringComparison.OrdinalIgnoreCase))
        {
            value = AppContext.BaseDirectory;
            if (value.Length > 4096) throw new InvalidDataException("Placeholder Auto-Type troppo lungo dopo l’espansione.");
            return true;
        }
        if (token.Equals("{ENV_DIRSEP}", StringComparison.OrdinalIgnoreCase))
        {
            value = Path.DirectorySeparatorChar.ToString();
            return true;
        }
        if (token.Equals("{ENV_APPDATA}", StringComparison.OrdinalIgnoreCase))
        {
            value = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return ValidateSystemPlaceholderValue(value);
        }
        if (token.Equals("{ENV_LOCALAPPDATA}", StringComparison.OrdinalIgnoreCase))
        {
            value = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return ValidateSystemPlaceholderValue(value);
        }
        if (token.Equals("{ENV_PROGRAMFILES}", StringComparison.OrdinalIgnoreCase))
        {
            value = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return ValidateSystemPlaceholderValue(value);
        }
        if (token.Equals("{ENV_PROGRAMFILES_X86}", StringComparison.OrdinalIgnoreCase))
        {
            value = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ??
                Environment.GetEnvironmentVariable("ProgramFiles") ?? string.Empty;
            return ValidateSystemPlaceholderValue(value);
        }
        if (token.Equals("{ENV_USERPROFILE}", StringComparison.OrdinalIgnoreCase))
        {
            value = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return ValidateSystemPlaceholderValue(value);
        }
        if (token.Equals("{ENV_WINDIR}", StringComparison.OrdinalIgnoreCase))
        {
            value = Environment.GetEnvironmentVariable("WINDIR") ??
                Environment.GetEnvironmentVariable("windir") ?? string.Empty;
            return ValidateSystemPlaceholderValue(value);
        }
        if (token.Equals("{DB_PATH}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DB_DIR}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DB_NAME}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DB_BASENAME}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DB_EXT}", StringComparison.OrdinalIgnoreCase))
        {
            string path = entry.SourceDatabasePath ?? string.Empty;
            value = token.Equals("{DB_PATH}", StringComparison.OrdinalIgnoreCase) ? path :
                token.Equals("{DB_DIR}", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path) ?? string.Empty :
                token.Equals("{DB_NAME}", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(path) :
                token.Equals("{DB_BASENAME}", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) :
                Path.GetExtension(path);
            if (value.Length > 4096) throw new InvalidDataException("Placeholder Auto-Type troppo lungo dopo l’espansione.");
            return true;
        }
        value = string.Empty;
        return false;
    }

    private static bool TryExpandBrowserPlaceholder(ReadOnlySpan<char> token, out string value)
    {
        string? browser = token.ToString().ToUpperInvariant() switch
        {
            "{EDGE}" => "edge",
            "{FIREFOX}" => "firefox",
            "{GOOGLECHROME}" => "chrome",
            "{INTERNETEXPLORER}" => "internet-explorer",
            "{OPERA}" => "opera",
            "{SAFARI}" => "safari",
            _ => null
        };
        if (browser == null)
        {
            value = string.Empty;
            return false;
        }

        value = FindBrowserExecutable(browser);
        return true;
    }

    private static string FindBrowserExecutable(string browser)
    {
        var candidates = new List<string>(16);
        if (OperatingSystem.IsWindows())
        {
            string programFiles = Environment.GetEnvironmentVariable("ProgramFiles") ?? string.Empty;
            string programFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? string.Empty;
            string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ??
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string relative = browser switch
            {
                "edge" => Path.Combine("Microsoft", "Edge", "Application", "msedge.exe"),
                "firefox" => Path.Combine("Mozilla Firefox", "firefox.exe"),
                "chrome" => Path.Combine("Google", "Chrome", "Application", "chrome.exe"),
                "internet-explorer" => Path.Combine("Internet Explorer", "iexplore.exe"),
                "opera" => Path.Combine("Opera", "launcher.exe"),
                "safari" => Path.Combine("Safari", "Safari.exe"),
                _ => string.Empty
            };
            AddBrowserCandidate(candidates, programFiles, relative);
            AddBrowserCandidate(candidates, programFilesX86, relative);
            AddBrowserCandidate(candidates, localAppData, browser switch
            {
                "edge" => Path.Combine("Microsoft", "Edge", "Application", "msedge.exe"),
                "firefox" => Path.Combine("Mozilla Firefox", "firefox.exe"),
                "chrome" => Path.Combine("Google", "Chrome", "Application", "chrome.exe"),
                "opera" => Path.Combine("Programs", "Opera", "launcher.exe"),
                _ => string.Empty
            });
        }
        else if (OperatingSystem.IsMacOS())
        {
            string[] macPaths = browser switch
            {
                "edge" => ["/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge"],
                "firefox" => ["/Applications/Firefox.app/Contents/MacOS/firefox"],
                "chrome" => ["/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
                    "/Applications/Chromium.app/Contents/MacOS/Chromium"],
                "opera" => ["/Applications/Opera.app/Contents/MacOS/Opera"],
                "safari" => ["/Applications/Safari.app/Contents/MacOS/Safari"],
                _ => []
            };
            foreach (string path in macPaths) candidates.Add(path);
        }
        else
        {
            string[] unixPaths = browser switch
            {
                "edge" => ["/usr/bin/microsoft-edge", "/usr/bin/microsoft-edge-stable"],
                "firefox" => ["/usr/bin/firefox"],
                "chrome" => ["/usr/bin/google-chrome", "/usr/bin/google-chrome-stable", "/usr/bin/chromium",
                    "/usr/bin/chromium-browser"],
                "opera" => ["/usr/bin/opera"],
                _ => []
            };
            foreach (string path in unixPaths) candidates.Add(path);
            string[] pathDirectories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string[] commands = browser switch
            {
                "edge" => ["microsoft-edge", "microsoft-edge-stable"],
                "firefox" => ["firefox"],
                "chrome" => ["google-chrome", "google-chrome-stable", "chromium", "chromium-browser"],
                "opera" => ["opera"],
                _ => []
            };
            foreach (string directory in pathDirectories)
                foreach (string command in commands) AddBrowserCandidate(candidates, directory, command);
        }

        foreach (string candidate in candidates)
        {
            try
            {
                string fullPath = Path.GetFullPath(candidate);
                if (fullPath.Length <= 4096 && File.Exists(fullPath)) return fullPath;
            }
            catch (ArgumentException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return string.Empty;
    }

    private static void AddBrowserCandidate(List<string> candidates, string directory, string relativePath)
    {
        if (!string.IsNullOrWhiteSpace(directory) && !string.IsNullOrWhiteSpace(relativePath))
            candidates.Add(Path.Combine(directory, relativePath));
    }

    private static bool ValidateSystemPlaceholderValue(string value)
    {
        if (value.Length > 4096) throw new InvalidDataException("Placeholder Auto-Type troppo lungo dopo l’espansione.");
        return true;
    }

    private static List<AutoTypeStep> ParseSteps(PwEntry entry, bool deferTimeOtp = false, string? sequenceOverride = null,
        string? groupNotes = null, string? groupName = null, string? groupPath = null, bool validateOnly = false,
        Func<char, string, AutoTypeReferenceTarget?>? referenceResolver = null,
        IReadOnlyList<PasswordGeneratorProfile>? passwordProfiles = null)
    {
        if (!entry.AutoTypeEnabled) throw new InvalidOperationException("Auto-Type disabilitato per questa voce.");
        string configured = sequenceOverride ?? entry.AutoTypeSequence;
        string sequence = string.IsNullOrWhiteSpace(configured) ? "{USERNAME}{TAB}{PASSWORD}{ENTER}" : configured;
        if (sequence.Length > 4096) throw new InvalidDataException("Sequenza Auto-Type troppo lunga.");
        DateTimeOffset localNow = DateTimeOffset.Now;
        DateTimeOffset utcNow = localNow.ToUniversalTime();
        var state = new SprCompilationState();
        var steps = new List<AutoTypeStep>();
        int repeatedKeyPresses = 0;
        int virtualKeyEvents = 0;
        var heldVirtualKeys = new HashSet<ushort>();
        int keypressDelayMilliseconds = DefaultKeypressDelayMilliseconds;
        AutoTypeModifiers pendingModifiers = AutoTypeModifiers.None;
        AutoTypeModifiers groupModifiers = AutoTypeModifiers.None;
        var modifierGroups = new Stack<AutoTypeModifiers>();
        bool newPasswordResolved = false;
        string? generatedNewPassword = null;
        void AddStep(AutoTypeStep step)
        {
            step.KeypressDelayMilliseconds = keypressDelayMilliseconds;
            if (step.DelayMilliseconds == 0)
            {
                step.GroupModifiers = groupModifiers;
                step.FirstModifiers = pendingModifiers;
                pendingModifiers = AutoTypeModifiers.None;
            }
            steps.Add(step);
        }
        try
        {
            int literalStart = 0;
            int scan = 0;
            void FlushLiteral(int end)
            {
                if (end > literalStart) AddStep(new(Text: sequence[literalStart..end]));
            }
            while (scan < sequence.Length)
            {
                char current = sequence[scan];
                if (current == '%')
                {
                    int variableClose = sequence.IndexOf('%', scan + 1);
                    if (variableClose > scan + 1 && variableClose - scan <= 257)
                    {
                        string variableName = sequence[(scan + 1)..variableClose];
                        string? variableValue = IsEnvironmentVariableName(variableName, entry.AutoTypeUseKeePassModifiers)
                            ? Environment.GetEnvironmentVariable(variableName) : null;
                        if (variableValue != null)
                        {
                            FlushLiteral(scan);
                            AddStep(new(Text: variableValue));
                            scan = literalStart = variableClose + 1;
                            continue;
                        }
                    }
                }
                if (current == '~' && entry.AutoTypeUseKeePassEnterAlias)
                {
                    FlushLiteral(scan);
                    AddStep(new(Key: 0x0d));
                    scan = literalStart = scan + 1;
                    continue;
                }
                if (entry.AutoTypeUseKeePassModifiers)
                {
                    AutoTypeModifiers modifier = current switch
                    {
                        '+' => AutoTypeModifiers.Shift,
                        '^' => AutoTypeModifiers.Control,
                        '%' => AutoTypeModifiers.Alt,
                        _ => AutoTypeModifiers.None
                    };
                    if (modifier != AutoTypeModifiers.None)
                    {
                        FlushLiteral(scan);
                        pendingModifiers |= modifier;
                        scan = literalStart = scan + 1;
                        continue;
                    }
                    if (current == '(' && pendingModifiers != AutoTypeModifiers.None)
                    {
                        if (modifierGroups.Count >= 12) throw new AutoTypeSyntaxException("Gruppi modificatori Auto-Type troppo annidati.");
                        FlushLiteral(scan);
                        modifierGroups.Push(groupModifiers);
                        groupModifiers |= pendingModifiers;
                        pendingModifiers = AutoTypeModifiers.None;
                        scan = literalStart = scan + 1;
                        continue;
                    }
                    if (current == ')' && modifierGroups.Count != 0)
                    {
                        if (pendingModifiers != AutoTypeModifiers.None) throw new AutoTypeSyntaxException("Modificatore Auto-Type senza tasto.");
                        FlushLiteral(scan);
                        groupModifiers = modifierGroups.Pop();
                        scan = literalStart = scan + 1;
                        continue;
                    }
                    if (current == ')' && pendingModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("Parentesi Auto-Type senza gruppo.");
                    if (pendingModifiers != AutoTypeModifiers.None && current != '{')
                    {
                        FlushLiteral(scan);
                        AddStep(new(Text: current.ToString()));
                        scan = literalStart = scan + 1;
                        continue;
                    }
                }
                if (current != '{')
                {
                    scan++;
                    continue;
                }
                int open = scan;
                int close = sequence.AsSpan(open).StartsWith("{}}", StringComparison.Ordinal) ||
                    sequence.AsSpan(open).StartsWith("{{}", StringComparison.Ordinal)
                    ? open + 2 : FindPlaceholderClose(sequence, open);
                if (close < 0)
                {
                    if (sequence.AsSpan(open).StartsWith("{C:", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Placeholder Auto-Type C malformato.");
                    break;
                }
                if (close == open + 1)
                {
                    scan = open + 1;
                    continue;
                }

                FlushLiteral(open);
                ReadOnlySpan<char> token = sequence.AsSpan(open, close - open + 1);
                if (pendingModifiers != AutoTypeModifiers.None && token.StartsWith("{DELAY", StringComparison.OrdinalIgnoreCase))
                    throw new AutoTypeSyntaxException("Un modificatore Auto-Type richiede un tasto o un campo.");
                if (TryExpandCommentPlaceholder(token, out _))
                {
                    // KeePass comments are removed from the compiled sequence.
                }
                else if (TryExpandNewPasswordPlaceholder(token, entry, passwordProfiles,
                    ref newPasswordResolved, ref generatedNewPassword, out string newPassword))
                    AddStep(new(Text: newPassword));
                else if (TryCompileTextTransformation(token, entry, groupNotes, groupName, groupPath, localNow, utcNow,
                    validateOnly, referenceResolver, state, depth: 0, out string transformed)) AddStep(new(Text: transformed));
                else if (TryExpandFieldReference(token, entry, groupNotes, groupName, groupPath, localNow, utcNow,
                    validateOnly, referenceResolver, state, depth: 0, out string referenced)) AddStep(new(Text: referenced));
                else if (token.Equals("{USERNAME}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: entry.UserName));
                else if (token.Equals("{PASSWORD}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: entry.Password));
                else if (token.Equals("{PASSWORD_ENC}", StringComparison.OrdinalIgnoreCase))
                    AddStep(new AutoTypeStep { GenerateEncryptedPasswordOnExecution = true });
                else if (token.Equals("{TITLE}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: entry.Title));
                else if (token.Equals("{URL}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: entry.Url));
                else if (token.Equals("{UUID}", StringComparison.OrdinalIgnoreCase))
                    // KeePass hex-encodes the raw 16-byte UUID payload.
                    AddStep(new(Text: Convert.ToHexString(entry.Id.ToByteArray())));
                else if (token.Equals("{NOTES}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: entry.Notes));
                else if (token.Equals("{GROUP}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: groupName ?? string.Empty));
                else if (token.Equals("{GROUP_PATH}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: groupPath ?? string.Empty));
                else if (token.Equals("{GROUP_NOTES}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: groupNotes ?? string.Empty));
                else if (token.Equals("{GROUP_SEL}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: groupName ?? string.Empty));
                else if (token.Equals("{GROUP_SEL_PATH}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: groupPath ?? string.Empty));
                else if (token.Equals("{GROUP_SEL_NOTES}", StringComparison.OrdinalIgnoreCase)) AddStep(new(Text: groupNotes ?? string.Empty));
                else if (TryExpandSystemPlaceholder(token, entry, out string systemValue)) AddStep(new(Text: systemValue));
                else if (TryExpandDateTime(token, localNow, utcNow, out string dateTime)) AddStep(new(Text: dateTime));
                else if (TryExpandUrlComponent(token, entry.Url, out string urlComponent)) AddStep(new(Text: urlComponent));
                else if (token.Equals("{TIMEOTP}", StringComparison.OrdinalIgnoreCase))
                    AddStep(deferTimeOtp
                        ? new AutoTypeStep(Text: "0123456789") { GenerateTimeOtpOnExecution = true }
                        : new(Text: TimeOtpService.Generate(entry).Value));
                else if (token.Equals("{HMACOTP}", StringComparison.OrdinalIgnoreCase))
                {
                    HmacOtpService.ValidateConfiguration(entry);
                    AddStep(new AutoTypeStep(Text: "0123456789") { GenerateHmacOtpOnExecution = true });
                }
                else if (TryParsePickChars(token, out string pickField, out string pickCacheKey, out int? pickCount,
                    out bool pickHide, out AutoTypePickCharsConversion pickConversion, out int pickOffset,
                    out string pickFormat))
                {
                    if (pendingModifiers != AutoTypeModifiers.None || groupModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("PICKCHARS non può essere combinato con modificatori Auto-Type.");
                    AddStep(new AutoTypeStep
                    {
                        IsPickChars = true,
                        PickCharsField = pickField,
                        PickCharsCacheKey = pickCacheKey,
                        PickCharsCount = pickCount,
                        PickCharsHide = pickHide,
                        PickCharsConversion = pickConversion,
                        PickCharsConversionOffset = pickOffset,
                        PickCharsConversionFormat = pickFormat
                    });
                }
                else if (TryParsePickField(token))
                {
                    if (pendingModifiers != AutoTypeModifiers.None || groupModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("PICKFIELD non può essere combinato con modificatori Auto-Type.");
                    AddStep(new AutoTypeStep { IsPickField = true });
                }
                else if (TryParseClipboardPlaceholder(token, out bool clipboardSet, out string clipboardTemplate))
                {
                    if (pendingModifiers != AutoTypeModifiers.None || groupModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("I placeholder CLIPBOARD non possono essere combinati con modificatori Auto-Type.");
                    if (!clipboardSet)
                    {
                        AddStep(new AutoTypeStep { IsClipboardGet = true });
                    }
                    else
                    {
                        string compiledClipboardText = CompileSprText(clipboardTemplate, entry, groupNotes, groupName, groupPath,
                            localNow, utcNow, expandEntryFields: true, validateOnly, referenceResolver, state);
                        var clipboardStep = new AutoTypeStep { IsClipboardSet = true };
                        clipboardStep.SetClipboardText(compiledClipboardText);
                        AddStep(clipboardStep);
                    }
                }
                else if (TryParseCommandPlaceholder(token, out string commandLine, out string commandOptions))
                {
                    if (pendingModifiers != AutoTypeModifiers.None || groupModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("CMD non può essere combinato con modificatori Auto-Type.");
                    string compiledCommandLine = CompileSprText(commandLine, entry, groupNotes, groupName, groupPath,
                        localNow, utcNow, expandEntryFields: true, validateOnly, referenceResolver, state);
                    string compiledCommandOptions = CompileSprText(commandOptions, entry, groupNotes, groupName, groupPath,
                        localNow, utcNow, expandEntryFields: true, validateOnly, referenceResolver, state);
                    var commandStep = new AutoTypeStep { IsCommand = true };
                    commandStep.SetCommand(AutoTypeCommandPolicy.Parse(compiledCommandLine, compiledCommandOptions));
                    AddStep(commandStep);
                }
                else if (TryExpandSpecialCharacter(token, out string escapedCharacter)) AddStep(new(Text: escapedCharacter));
                else if (token.StartsWith("{S:", StringComparison.OrdinalIgnoreCase))
                {
                    string name = token[3..^1].ToString();
                    string? field = entry.CustomFields.SingleOrDefault(f => string.Equals(f.Key, name, StringComparison.OrdinalIgnoreCase))?.Value;
                    AddStep(new(Text: field ?? string.Empty));
                }
                else if (TryParseSpecialAutoTypeKey(token, out ushort specialKey, out int repeatCount))
                {
                    repeatedKeyPresses += repeatCount;
                    if (repeatedKeyPresses > MaximumRepeatedKeyPresses)
                        throw new InvalidDataException("La sequenza Auto-Type contiene troppe pressioni di tasto ripetute.");
                    AddStep(new AutoTypeStep(Key: specialKey) { RepeatCount = repeatCount });
                }
                else if (token.Equals("{CLEARFIELD}", StringComparison.OrdinalIgnoreCase))
                {
                    if (pendingModifiers != AutoTypeModifiers.None || groupModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("Il comando CLEARFIELD non può essere combinato con modificatori Auto-Type.");

                    // KeePass clears a single-line edit control by selecting all text and
                    // pressing Backspace. Reuse the existing key/modifier execution path.
                    pendingModifiers = AutoTypeModifiers.Control;
                    AddStep(new AutoTypeStep(Key: SelectAllKey));
                    AddStep(new AutoTypeStep(Key: BackspaceKey));
                }
                else if (TryParseVirtualKey(token, out ushort virtualKey, out AutoTypeVirtualKeyFlags virtualKeyFlags))
                {
                    if (pendingModifiers != AutoTypeModifiers.None || groupModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("VKEY non può essere combinato con modificatori Auto-Type; usare +, ^ o %.");
                    if (virtualKey is 0x10 or 0x11 or 0x12)
                        throw new InvalidDataException("VKEY non può modificare lo stato di Shift, Ctrl o Alt.");
                    bool keyDown = (virtualKeyFlags & AutoTypeVirtualKeyFlags.KeyDown) != 0;
                    bool keyUp = (virtualKeyFlags & AutoTypeVirtualKeyFlags.KeyUp) != 0;
                    if (keyDown && !heldVirtualKeys.Add(virtualKey))
                        throw new InvalidDataException("VKEY tiene già premuto questo tasto.");
                    if (keyUp && !heldVirtualKeys.Remove(virtualKey))
                        throw new InvalidDataException("VKEY rilascia un tasto non premuto.");
                    if (++virtualKeyEvents > MaximumVirtualKeyEvents)
                        throw new InvalidDataException("La sequenza Auto-Type contiene troppi comandi VKEY.");
                    AddStep(new AutoTypeStep(Key: virtualKey) { IsVirtualKey = true, VirtualKeyFlags = virtualKeyFlags });
                }
                else if (TryParseAppActivate(token, out string appActivateTitle))
                {
                    if (pendingModifiers != AutoTypeModifiers.None || groupModifiers != AutoTypeModifiers.None)
                        throw new AutoTypeSyntaxException("APPACTIVATE non può essere combinato con modificatori Auto-Type.");
                    AddStep(new AutoTypeStep(Text: appActivateTitle) { IsAppActivate = true });
                }
                else if (TryParseBeep(token, out int beepFrequency, out int beepDurationMilliseconds))
                {
                    AddStep(new AutoTypeStep
                    {
                        IsBeep = true,
                        BeepFrequency = beepFrequency,
                        BeepDurationMilliseconds = beepDurationMilliseconds
                    });
                }
                else if (token.StartsWith("{DELAY=", StringComparison.OrdinalIgnoreCase))
                {
                    if (!int.TryParse(token[7..^1], NumberStyles.None, CultureInfo.InvariantCulture, out int keypressDelay) ||
                        keypressDelay is < 0 or > MaximumKeypressDelayMilliseconds)
                        throw new InvalidDataException("Il ritardo predefinito Auto-Type non è valido.");
                    keypressDelayMilliseconds = keypressDelay;
                }
                else if (token.StartsWith("{DELAY ", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(token[7..^1], NumberStyles.None, CultureInfo.InvariantCulture, out int delay) &&
                    delay is > 0 and <= MaximumKeypressDelayMilliseconds)
                    AddStep(new(DelayMilliseconds: delay));
                else if (entry.AutoTypeUseKeePassModifiers)
                    throw new AutoTypeSyntaxException("Segnaposto Auto-Type non supportato.");
                else throw new InvalidDataException("Segnaposto Auto-Type non supportato.");

                scan = literalStart = close + 1;
            }

            if (pendingModifiers != AutoTypeModifiers.None || modifierGroups.Count != 0)
                throw new AutoTypeSyntaxException("Gruppo o modificatore Auto-Type incompleto.");
            if (heldVirtualKeys.Count != 0)
                throw new InvalidDataException("La sequenza Auto-Type non rilascia tutti i tasti VKEY premuti.");
            FlushLiteral(sequence.Length);
            long configuredKeypressDelay = steps.Sum(step =>
                (long)Math.Max(0, step.KeypressDelayMilliseconds - DefaultKeypressDelayMilliseconds) *
                ((entry.AutoTypeDataTransferObfuscation == 0 ? 1L : 2L) * step.Text.Length +
                 (step.Key == 0 ? 0 : step.RepeatCount)));
            long explicitDelay = steps.Sum(step => (long)step.DelayMilliseconds);
            if (steps.Sum(s => s.Text.Length) > 4096 ||
                explicitDelay + configuredKeypressDelay > MaximumAdditionalSequenceDelayMilliseconds)
                throw new InvalidDataException("La sequenza Auto-Type supera i limiti di durata o lunghezza.");
            return steps;
        }
        catch
        {
            ClearSteps(steps);
            throw;
        }
    }

    private static void ClearSteps(List<AutoTypeStep> steps)
    {
        foreach (var step in steps) step.ClearSensitiveText();
        steps.Clear();
    }

    private static bool TryParsePickChars(ReadOnlySpan<char> token, out string field, out string cacheKey,
        out int? count, out bool hide, out AutoTypePickCharsConversion conversion, out int conversionOffset,
        out string conversionFormat)
    {
        field = "Password";
        cacheKey = string.Empty;
        count = null;
        hide = true;
        conversion = AutoTypePickCharsConversion.None;
        conversionOffset = 0;
        conversionFormat = string.Empty;
        if (!token.StartsWith("{PICKCHARS", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Length < 11 || token[^1] != '}' ||
            (token.Length > 11 && token[10] != ':'))
            throw new AutoTypeSyntaxException("Placeholder PICKCHARS malformato.");
        if (token.Length == 11) return true;

        string body = token[11..^1].ToString();
        if (body.Length == 0 || body.Any(char.IsControl))
            throw new AutoTypeSyntaxException("Parametri PICKCHARS non validi.");
        string[] parts = body.Split(':');
        int optionStart = 0;
        if (!parts[0].Contains('=', StringComparison.Ordinal))
        {
            field = parts[0].Trim();
            optionStart = 1;
            if (field.Length is 0 or > 256)
                throw new AutoTypeSyntaxException("Campo PICKCHARS non valido.");
        }

        var normalized = new StringBuilder("{PICKCHARS:", body.Length + 12);
        normalized.Append(field.ToUpperInvariant());
        for (int index = optionStart; index < parts.Length; index++) normalized.Append(':').Append(parts[index].Trim().ToUpperInvariant());
        cacheKey = normalized.ToString();
        string? id = null;
        for (int index = optionStart; index < parts.Length; index++)
        {
            foreach (string option in parts[index].Split(',', StringSplitOptions.TrimEntries))
            {
                if (option.Length == 0) throw new AutoTypeSyntaxException("Opzione PICKCHARS vuota.");
                int separator = option.IndexOf('=');
                if (separator <= 0 || separator == option.Length - 1)
                    throw new AutoTypeSyntaxException("Opzione PICKCHARS non valida.");
                string name = option[..separator].Trim();
                string value = option[(separator + 1)..].Trim();
                switch (name.ToUpperInvariant())
                {
                    case "ID":
                        if (value.Length is 0 or > 64 || !value.All(char.IsLetterOrDigit))
                            throw new AutoTypeSyntaxException("ID PICKCHARS non valido.");
                        id = value;
                        break;
                    case "C":
                    case "COUNT":
                        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsedCount) ||
                            parsedCount is < 1 or > MaximumPickCharsCount)
                            throw new AutoTypeSyntaxException("Conteggio PICKCHARS non valido.");
                        count = parsedCount;
                        break;
                    case "HIDE":
                        if (!bool.TryParse(value, out hide))
                            throw new AutoTypeSyntaxException("Opzione Hide PICKCHARS non valida.");
                        break;
                    case "CONV":
                        if (!value.Equals("D", StringComparison.OrdinalIgnoreCase))
                            throw new AutoTypeSyntaxException("Conversione PICKCHARS non supportata.");
                        conversion = AutoTypePickCharsConversion.DownArrow;
                        break;
                    case "CONV-OFFSET":
                        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out conversionOffset) ||
                            conversionOffset is < 0 or > MaximumPickCharsCount)
                            throw new AutoTypeSyntaxException("Conv-Offset PICKCHARS non valido.");
                        break;
                    case "CONV-FMT":
                        if (value.Length is 0 or > MaximumPickCharsFormatLength ||
                            value.Any(character => character is not ('0' or '1' or 'A' or 'a' or '?')))
                            throw new AutoTypeSyntaxException("Conv-Fmt PICKCHARS non valido.");
                        conversionFormat = value;
                        break;
                    default:
                        throw new AutoTypeSyntaxException("Opzione PICKCHARS non supportata.");
                }
            }
        }
        if (conversion == AutoTypePickCharsConversion.None && (conversionOffset != 0 || conversionFormat.Length != 0))
            throw new AutoTypeSyntaxException("Conv-Offset e Conv-Fmt richiedono Conv=D.");
        if (conversion == AutoTypePickCharsConversion.DownArrow && conversionFormat.Length == 0)
            conversionFormat = "0A";
        if (id != null) cacheKey = "ID:" + id.ToUpperInvariant();
        return true;
    }

    private static bool TryParsePickField(ReadOnlySpan<char> token)
    {
        if (!token.StartsWith("{PICKFIELD", StringComparison.OrdinalIgnoreCase)) return false;
        if (!token.Equals("{PICKFIELD}", StringComparison.OrdinalIgnoreCase))
            throw new AutoTypeSyntaxException("Placeholder PICKFIELD malformato.");
        return true;
    }

    private static bool TryParseClipboardPlaceholder(ReadOnlySpan<char> token, out bool clipboardSet, out string template)
    {
        clipboardSet = false;
        template = string.Empty;
        if (token.Equals("{CLIPBOARD}", StringComparison.OrdinalIgnoreCase)) return true;
        if (!token.StartsWith("{CLIPBOARD", StringComparison.OrdinalIgnoreCase)) return false;

        const string prefix = "{CLIPBOARD-SET:";
        if (!token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || token.Length < prefix.Length + 3 || token[^1] != '}')
            throw new AutoTypeSyntaxException("Placeholder CLIPBOARD malformato.");
        char separator = token[prefix.Length];
        if (separator is '{' or '}' || char.IsControl(separator) || token[^2] != separator)
            throw new AutoTypeSyntaxException("Separatore CLIPBOARD non valido.");
        ReadOnlySpan<char> body = token[(prefix.Length + 1)..^2];
        if (body.IndexOf(separator) >= 0)
            throw new AutoTypeSyntaxException("Il separatore CLIPBOARD non può comparire nel testo.");
        clipboardSet = true;
        template = body.ToString();
        return true;
    }

    private static bool TryParseCommandPlaceholder(ReadOnlySpan<char> token, out string commandLine, out string options)
    {
        commandLine = string.Empty;
        options = string.Empty;
        if (!token.StartsWith("{CMD", StringComparison.OrdinalIgnoreCase)) return false;
        const string prefix = "{CMD:";
        if (!token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || token.Length < prefix.Length + 3 || token[^1] != '}')
            throw new AutoTypeSyntaxException("Placeholder CMD malformato.");
        char separator = token[prefix.Length];
        if (separator is '{' or '}' || char.IsControl(separator) || token[^2] != separator)
            throw new AutoTypeSyntaxException("Separatore CMD non valido.");
        ReadOnlySpan<char> body = token[(prefix.Length + 1)..^2];
        int split = body.IndexOf(separator);
        if (split <= 0 || body[(split + 1)..].IndexOf(separator) >= 0)
            throw new AutoTypeSyntaxException("Placeholder CMD richiede CommandLine e Options separati.");
        commandLine = body[..split].ToString();
        options = body[(split + 1)..].ToString();
        return true;
    }

    private static string ResolvePickCharsField(PwEntry entry, string field)
    {
        if (field.Equals("TITLE", StringComparison.OrdinalIgnoreCase)) return entry.Title;
        if (field.Equals("USERNAME", StringComparison.OrdinalIgnoreCase)) return entry.UserName;
        if (field.Equals("PASSWORD", StringComparison.OrdinalIgnoreCase)) return entry.Password;
        if (field.Equals("URL", StringComparison.OrdinalIgnoreCase)) return entry.Url;
        if (field.Equals("NOTES", StringComparison.OrdinalIgnoreCase)) return entry.Notes;
        return entry.CustomFields.FirstOrDefault(candidate => string.Equals(candidate.Key, field, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
    }

    private static IReadOnlyList<AutoTypePickFieldOption> GetPickFieldOptions(PwEntry entry)
    {
        var options = new List<AutoTypePickFieldOption>
        {
            new("TITLE", "Title"), new("USERNAME", "UserName"), new("PASSWORD", "Password"),
            new("URL", "URL"), new("NOTES", "Notes")
        };
        for (int index = 0; index < entry.CustomFields.Count; index++)
        {
            string name = entry.CustomFields[index].Key;
            options.Add(new AutoTypePickFieldOption($"CUSTOM:{index}", string.IsNullOrWhiteSpace(name) ? "Custom field" : name));
        }
        return options;
    }

    private static string ResolvePickFieldValue(PwEntry entry, string fieldId)
    {
        if (fieldId.Equals("TITLE", StringComparison.Ordinal)) return entry.Title;
        if (fieldId.Equals("USERNAME", StringComparison.Ordinal)) return entry.UserName;
        if (fieldId.Equals("PASSWORD", StringComparison.Ordinal)) return entry.Password;
        if (fieldId.Equals("URL", StringComparison.Ordinal)) return entry.Url;
        if (fieldId.Equals("NOTES", StringComparison.Ordinal)) return entry.Notes;
        if (fieldId.StartsWith("CUSTOM:", StringComparison.Ordinal) &&
            int.TryParse(fieldId[7..], NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
            index >= 0 && index < entry.CustomFields.Count)
            return entry.CustomFields[index].Value;
        throw new ArgumentException("Il campo selezionato per PICKFIELD non è disponibile.");
    }

    private static int PickCharsDownArrowCount(char character, string format, int offset)
    {
        bool hasUpper = format.Contains('A');
        bool hasLower = format.Contains('a');
        int position = 0;
        foreach (char category in format)
        {
            if (category == '?') { position++; continue; }
            if (category == '0' || category == '1')
            {
                for (int index = 0; index < 10; index++)
                {
                    char candidate = category == '0' ? (char)('0' + index) : index == 9 ? '0' : (char)('1' + index);
                    if (character == candidate) return checked(position + index + offset);
                }
                position += 10;
            }
            else if (category == 'A' || category == 'a')
            {
                if (hasUpper && hasLower)
                {
                    if (category == 'A' && character is >= 'A' and <= 'Z')
                        return checked(position + character - 'A' + offset);
                    if (category == 'a' && character is >= 'a' and <= 'z')
                        return checked(position + character - 'a' + offset);
                }
                else
                {
                    char normalized = char.ToUpperInvariant(character);
                    if (normalized is >= 'A' and <= 'Z')
                        return checked(position + normalized - 'A' + offset);
                }
                position += 26;
            }
        }
        throw new ArgumentException("Un carattere selezionato non è rappresentato dal formato della combo PICKCHARS.");
    }

    private static bool IsEnvironmentVariableName(string name, bool modifierSyntax) =>
        name.IndexOfAny(['=', '\0']) < 0 &&
        (!modifierSyntax || name.IndexOfAny(['{', '}', '+', '^', '(', ')']) < 0);

    // Keep group defaults available to KeePass while preserving each entry's syntax.
    internal static string ExportDefaultSequence(PwEntry entry, string? inheritedGroupSequence)
    {
        string sequence = entry.AutoTypeSequence;
        if (string.IsNullOrWhiteSpace(sequence) && !string.IsNullOrWhiteSpace(inheritedGroupSequence))
        {
            string converted = EscapeLegacyKeysForKeePass(inheritedGroupSequence,
                entry.AutoTypeUseKeePassModifiers, entry.AutoTypeUseKeePassEnterAlias);
            // KeePass always interprets the group sequence with KeePass syntax. Override
            // it for entries whose inherited sequence contains legacy literal keys.
            if (!string.Equals(converted, inheritedGroupSequence, StringComparison.Ordinal)) return converted;
        }
        return EscapeLegacyKeysForKeePass(sequence, entry.AutoTypeUseKeePassModifiers, entry.AutoTypeUseKeePassEnterAlias);
    }

    // Escape literal keys in older entry sequences for KeePass's key syntax.
    internal static string EscapeLegacyKeysForKeePass(string sequence, bool useModifiers, bool useEnterAlias)
    {
        var result = new StringBuilder(sequence.Length);
        for (int index = 0; index < sequence.Length; index++)
        {
            char current = sequence[index];
            if (current == '{')
            {
                int close = sequence.AsSpan(index).StartsWith("{{}", StringComparison.Ordinal) ||
                    sequence.AsSpan(index).StartsWith("{}}", StringComparison.Ordinal)
                    ? index + 2 : FindPlaceholderClose(sequence, index);
                if (close >= index)
                {
                    result.Append(sequence, index, close - index + 1);
                    index = close;
                    continue;
                }
            }
            if (current == '%')
            {
                int close = sequence.IndexOf('%', index + 1);
                if (close > index + 1 && close - index <= 257 &&
                    IsEnvironmentVariableName(sequence[(index + 1)..close], modifierSyntax: false) &&
                    Environment.GetEnvironmentVariable(sequence[(index + 1)..close]) != null)
                {
                    result.Append(sequence, index, close - index + 1);
                    index = close;
                    continue;
                }
            }
            if ((!useModifiers && current is ('+' or '^' or '%')) || (!useEnterAlias && current == '~'))
                result.Append('{').Append(current).Append('}');
            else result.Append(current);
        }
        return result.ToString();
    }

    private static bool TryParseSpecialAutoTypeKey(ReadOnlySpan<char> token, out ushort key, out int repeatCount)
    {
        key = 0;
        repeatCount = 1;
        if (token.Length < 3 || token[0] != '{' || token[^1] != '}') return false;

        ReadOnlySpan<char> contents = token[1..^1];
        int separator = contents.LastIndexOf(' ');
        ReadOnlySpan<char> name = separator < 0 ? contents : contents[..separator];
        if (!SpecialAutoTypeKeys.TryGetValue(name.ToString(), out key))
        {
            if (name.Length is >= 2 and <= 3 && (name[0] is 'F' or 'f') &&
                int.TryParse(name[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int functionKey) && functionKey is >= 1 and <= 16)
                key = (ushort)(0x70 + functionKey - 1);
            else if (name.Length == 7 && name.StartsWith("NUMPAD", StringComparison.OrdinalIgnoreCase) && name[6] is >= '0' and <= '9')
                key = (ushort)(0x60 + name[6] - '0');
            else return false;
        }

        if (separator >= 0)
        {
            if (!int.TryParse(contents[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out repeatCount) ||
                repeatCount is < 1 or > MaximumKeyRepeatCount)
                throw new InvalidDataException("Il numero di ripetizioni del tasto Auto-Type non è valido.");
        }
        return true;
    }

    private static bool TryParseVirtualKey(ReadOnlySpan<char> token, out ushort key, out AutoTypeVirtualKeyFlags flags)
    {
        key = 0;
        flags = AutoTypeVirtualKeyFlags.None;
        if (!token.StartsWith("{VKEY", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Length < 8 || token[^1] != '}' || token[5] != ' ')
            throw new InvalidDataException("Comando VKEY malformato.");

        string body = token[6..^1].ToString();
        string[] parts = body.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 1 or > 2 || !ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out key) ||
            key is 0 or > 0xFF)
            throw new InvalidDataException("Codice virtuale VKEY non valido.");
        if (parts.Length == 2)
        {
            foreach (char flag in parts[1])
            {
                AutoTypeVirtualKeyFlags parsed = char.ToUpperInvariant(flag) switch
                {
                    'E' => AutoTypeVirtualKeyFlags.Extended,
                    'N' => AutoTypeVirtualKeyFlags.NonExtended,
                    'D' => AutoTypeVirtualKeyFlags.KeyDown,
                    'U' => AutoTypeVirtualKeyFlags.KeyUp,
                    _ => throw new InvalidDataException("Flag VKEY non valido.")
                };
                if ((flags & parsed) != 0 ||
                    (parsed == AutoTypeVirtualKeyFlags.Extended && (flags & AutoTypeVirtualKeyFlags.NonExtended) != 0) ||
                    (parsed == AutoTypeVirtualKeyFlags.NonExtended && (flags & AutoTypeVirtualKeyFlags.Extended) != 0) ||
                    (parsed == AutoTypeVirtualKeyFlags.KeyDown && (flags & AutoTypeVirtualKeyFlags.KeyUp) != 0) ||
                    (parsed == AutoTypeVirtualKeyFlags.KeyUp && (flags & AutoTypeVirtualKeyFlags.KeyDown) != 0))
                    throw new InvalidDataException("Flag VKEY duplicato o incompatibile.");
                flags |= parsed;
            }
        }
        return true;
    }

    private static bool TryParseAppActivate(ReadOnlySpan<char> token, out string title)
    {
        title = string.Empty;
        if (!token.StartsWith("{APPACTIVATE", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Length < 15 || token[^1] != '}' || token[12] != ' ')
            throw new InvalidDataException("Comando APPACTIVATE malformato.");
        title = token[13..^1].ToString();
        if (title.Length is 0 or > MaximumAppActivateTitleLength || title.Any(char.IsControl) || string.IsNullOrWhiteSpace(title))
            throw new InvalidDataException("Titolo APPACTIVATE non valido.");
        return true;
    }

    private static bool TryParseBeep(ReadOnlySpan<char> token, out int frequency, out int durationMilliseconds)
    {
        frequency = 0;
        durationMilliseconds = 0;
        if (!token.StartsWith("{BEEP", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Length < 8 || token[^1] != '}' || token[5] != ' ')
            throw new InvalidDataException("Comando BEEP malformato.");
        string[] parts = token[6..^1].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out frequency) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out durationMilliseconds) ||
            frequency is < 37 or > 32767 || durationMilliseconds is < 0 or > MaximumBeepDurationMilliseconds)
            throw new InvalidDataException("Parametri BEEP non validi.");
        return true;
    }

    private static bool TryExpandSpecialCharacter(ReadOnlySpan<char> token, out string value)
    {
        if (token.Equals("{+}", StringComparison.Ordinal)) value = "+";
        else if (token.Equals("{%}", StringComparison.Ordinal)) value = "%";
        else if (token.Equals("{^}", StringComparison.Ordinal)) value = "^";
        else if (token.Equals("{~}", StringComparison.Ordinal)) value = "~";
        else if (token.Equals("{(}", StringComparison.Ordinal)) value = "(";
        else if (token.Equals("{)}", StringComparison.Ordinal)) value = ")";
        else if (token.Equals("{[}", StringComparison.Ordinal)) value = "[";
        else if (token.Equals("{]}", StringComparison.Ordinal)) value = "]";
        else if (token.Equals("{{}", StringComparison.Ordinal)) value = "{";
        else if (token.Equals("{}}", StringComparison.Ordinal)) value = "}";
        else value = string.Empty;
        return value.Length != 0;
    }

    private static bool TryExpandDateTime(ReadOnlySpan<char> token, DateTimeOffset localNow, DateTimeOffset utcNow,
        out string value)
    {
        DateTimeOffset time = token.StartsWith("{DT_UTC_", StringComparison.OrdinalIgnoreCase) ? utcNow : localNow;
        string format;
        if (token.Equals("{DT_SIMPLE}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DT_UTC_SIMPLE}", StringComparison.OrdinalIgnoreCase)) format = "yyyyMMddHHmmss";
        else if (token.Equals("{DT_YEAR}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DT_UTC_YEAR}", StringComparison.OrdinalIgnoreCase)) format = "yyyy";
        else if (token.Equals("{DT_MONTH}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DT_UTC_MONTH}", StringComparison.OrdinalIgnoreCase)) format = "MM";
        else if (token.Equals("{DT_DAY}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DT_UTC_DAY}", StringComparison.OrdinalIgnoreCase)) format = "dd";
        else if (token.Equals("{DT_HOUR}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DT_UTC_HOUR}", StringComparison.OrdinalIgnoreCase)) format = "HH";
        else if (token.Equals("{DT_MINUTE}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DT_UTC_MINUTE}", StringComparison.OrdinalIgnoreCase)) format = "mm";
        else if (token.Equals("{DT_SECOND}", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("{DT_UTC_SECOND}", StringComparison.OrdinalIgnoreCase)) format = "ss";
        else
        {
            value = string.Empty;
            return false;
        }

        value = time.ToString(format, CultureInfo.InvariantCulture);
        return true;
    }

    private static bool TryExpandUrlComponent(ReadOnlySpan<char> token, string? url, out string value)
    {
        value = string.Empty;
        string source = url ?? string.Empty;
        if (token.Equals("{URL:RMVSCM}", StringComparison.OrdinalIgnoreCase))
        {
            int schemeEnd = source.IndexOf(':');
            if (schemeEnd < 0) { value = source; return true; }
            int contentStart = schemeEnd + 1;
            if (source.Length > contentStart + 1 && source[contentStart] == '/' && source[contentStart + 1] == '/')
                contentStart += 2;
            value = source[contentStart..];
            return true;
        }
        if (token.Equals("{URL:SCM}", StringComparison.OrdinalIgnoreCase))
        {
            int schemeEnd = source.IndexOf(':');
            if (schemeEnd > 0) value = source[..schemeEnd];
            return true;
        }

        bool host = token.Equals("{URL:HOST}", StringComparison.OrdinalIgnoreCase);
        bool port = token.Equals("{URL:PORT}", StringComparison.OrdinalIgnoreCase);
        bool path = token.Equals("{URL:PATH}", StringComparison.OrdinalIgnoreCase);
        bool query = token.Equals("{URL:QUERY}", StringComparison.OrdinalIgnoreCase);
        bool userInfo = token.Equals("{URL:USERINFO}", StringComparison.OrdinalIgnoreCase);
        bool userName = token.Equals("{URL:USERNAME}", StringComparison.OrdinalIgnoreCase);
        bool password = token.Equals("{URL:PASSWORD}", StringComparison.OrdinalIgnoreCase);
        if (!host && !port && !path && !query && !userInfo && !userName && !password) return false;

        // KeePass uses .NET Uri for these components and returns empty text for invalid or relative URLs.
        try
        {
            var uri = new Uri(source);
            if (host) value = uri.Host;
            else if (port) value = uri.Port.ToString(CultureInfo.InvariantCulture);
            else if (path) value = uri.AbsolutePath;
            else if (query) value = uri.Query;
            else
            {
                value = uri.UserInfo;
                if (userName)
                {
                    int separator = value.IndexOf(':');
                    if (separator >= 0) value = value[..separator];
                }
                else if (password)
                {
                    int separator = value.IndexOf(':');
                    value = separator < 0 ? string.Empty : value[(separator + 1)..];
                }
            }
        }
        catch (Exception exception) when (exception is UriFormatException or InvalidOperationException)
        {
            value = string.Empty;
        }
        return true;
    }

    public static IntPtr CaptureForegroundWindow() => OperatingSystem.IsWindows() ? WindowsAutoTypeInput.GetForegroundWindow() : IntPtr.Zero;
    public static uint GetWindowProcessId(IntPtr window) => OperatingSystem.IsWindows() ? WindowsAutoTypeInput.GetWindowProcessId(window) : 0;
    public static string GetWindowProcessName(uint processId)
    {
        if (processId == 0 || processId > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(processId));
        using var process = Process.GetProcessById((int)processId);
        return process.ProcessName;
    }

    public static bool IsForegroundTarget(IntPtr targetWindow, string expectedTitle, uint expectedProcessId)
    {
        if (!OperatingSystem.IsWindows() || targetWindow == IntPtr.Zero || expectedProcessId == 0) return false;
        var input = new WindowsAutoTypeInput(allowActivation: false);
        return input.ForegroundWindow == targetWindow && input.ProcessId(targetWindow) == expectedProcessId &&
            input.WindowTitle(targetWindow) == expectedTitle;
    }

    public static Task ExecuteAutoTypeAsync(PwEntry? entry, IntPtr targetWindow, int initialDelayMs = 500,
        CancellationToken cancellationToken = default, IAutoTypeInput? input = null, string? expectedTitle = null,
        uint? expectedProcessId = null, Func<CancellationToken, Task<string>>? generateHmacOtp = null,
        string? inheritedGroupSequence = null, string? groupNotes = null,
        Func<AutoTypePickCharsRequest, CancellationToken, Task<AutoTypePickCharsResult?>>? pickChars = null,
        Func<AutoTypePickFieldRequest, CancellationToken, Task<string?>>? pickField = null,
        Func<CancellationToken, Task<string?>>? readClipboard = null,
        Func<string, CancellationToken, Task<bool>>? writeClipboard = null,
        Func<string, CancellationToken, Task<string?>>? encryptPassword = null,
        Func<AutoTypeCommandRequest, CancellationToken, Task<string?>>? runCommand = null) =>
        ExecuteAutoTypeCoreAsync(entry, targetWindow, initialDelayMs, cancellationToken, input, expectedTitle,
            expectedProcessId, generateHmacOtp, inheritedGroupSequence, groupNotes, null, null, null, pickChars, pickField,
            readClipboard, writeClipboard, encryptPassword, runCommand);

    public static Task ExecuteAutoTypeAsync(AutoTypeEntryContext context, IntPtr targetWindow, int initialDelayMs = 500,
        CancellationToken cancellationToken = default, IAutoTypeInput? input = null, string? expectedTitle = null,
        uint? expectedProcessId = null, Func<CancellationToken, Task<string>>? generateHmacOtp = null,
        string? inheritedGroupSequence = null,
        Func<AutoTypePickCharsRequest, CancellationToken, Task<AutoTypePickCharsResult?>>? pickChars = null,
        Func<AutoTypePickFieldRequest, CancellationToken, Task<string?>>? pickField = null,
        Func<CancellationToken, Task<string?>>? readClipboard = null,
        Func<string, CancellationToken, Task<bool>>? writeClipboard = null,
        Func<string, CancellationToken, Task<string?>>? encryptPassword = null,
        Func<AutoTypeCommandRequest, CancellationToken, Task<string?>>? runCommand = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ExecuteAutoTypeCoreAsync(context.Entry, targetWindow, initialDelayMs, cancellationToken, input,
            expectedTitle, expectedProcessId, generateHmacOtp, inheritedGroupSequence,
            context.GroupNotes, context.GroupName, context.GroupPath, null, pickChars, pickField, readClipboard, writeClipboard,
            encryptPassword, runCommand);
    }

    public static Task ExecuteAutoTypeAsync(AutoTypeExecutionPlan plan, IntPtr targetWindow, int initialDelayMs = 500,
        CancellationToken cancellationToken = default, IAutoTypeInput? input = null, string? expectedTitle = null,
        uint? expectedProcessId = null, Func<CancellationToken, Task<string>>? generateHmacOtp = null,
        Func<AutoTypePickCharsRequest, CancellationToken, Task<AutoTypePickCharsResult?>>? pickChars = null,
        Func<AutoTypePickFieldRequest, CancellationToken, Task<string?>>? pickField = null,
        Func<CancellationToken, Task<string?>>? readClipboard = null,
        Func<string, CancellationToken, Task<bool>>? writeClipboard = null,
        Func<string, CancellationToken, Task<string?>>? encryptPassword = null,
        Func<AutoTypeCommandRequest, CancellationToken, Task<string?>>? runCommand = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return ExecuteAutoTypeCoreAsync(plan.Entry, targetWindow, initialDelayMs, cancellationToken, input,
            expectedTitle, expectedProcessId, generateHmacOtp, inheritedGroupSequence: null,
            groupNotes: null, groupName: null, groupPath: null, plan.Steps, pickChars, pickField, readClipboard, writeClipboard,
            encryptPassword, runCommand);
    }

    private static async Task ExecuteAutoTypeCoreAsync(PwEntry? entry, IntPtr targetWindow, int initialDelayMs,
        CancellationToken cancellationToken, IAutoTypeInput? input, string? expectedTitle,
        uint? expectedProcessId, Func<CancellationToken, Task<string>>? generateHmacOtp,
        string? inheritedGroupSequence, string? groupNotes, string? groupName, string? groupPath,
        List<AutoTypeStep>? precompiledSteps,
        Func<AutoTypePickCharsRequest, CancellationToken, Task<AutoTypePickCharsResult?>>? pickChars,
        Func<AutoTypePickFieldRequest, CancellationToken, Task<string?>>? pickField,
        Func<CancellationToken, Task<string?>>? readClipboard,
        Func<string, CancellationToken, Task<bool>>? writeClipboard,
        Func<string, CancellationToken, Task<string?>>? encryptPassword,
        Func<AutoTypeCommandRequest, CancellationToken, Task<string?>>? runCommand)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (targetWindow == IntPtr.Zero) throw new InvalidOperationException("Selezionare esplicitamente una finestra destinataria.");
        input ??= OperatingSystem.IsWindows() ? new WindowsAutoTypeInput() : throw new PlatformNotSupportedException();
        cancellationToken.ThrowIfCancellationRequested();
        expectedTitle ??= input.WindowTitle(targetWindow);
        expectedProcessId ??= input.ProcessId(targetWindow);
        if (expectedProcessId == 0) throw new InvalidOperationException("La finestra destinataria non è più disponibile.");
        if (input.ProcessId(targetWindow) != expectedProcessId || input.WindowTitle(targetWindow) != expectedTitle)
            throw new OperationCanceledException("Auto-Type interrotto: il destinatario è cambiato.");
        List<AutoTypeStep> steps = precompiledSteps ?? ParseSteps(entry, deferTimeOtp: true,
            sequenceOverride: ResolveSequence(entry, expectedTitle, inheritedGroupSequence, groupNotes, groupName, groupPath),
            groupNotes: groupNotes, groupName: groupName, groupPath: groupPath);
        var heldVirtualKeys = new Dictionary<ushort, AutoTypeVirtualKeyFlags>();
        var pickedCharacters = new Dictionary<string, AutoTypePickCharsResult>(StringComparer.OrdinalIgnoreCase);
        IntPtr activeWindow = targetWindow;
        int totalBeepDurationMilliseconds = 0;
        int totalPickCharsKeyPresses = 0;
        try
        {
            input.Prepare(steps);
            cancellationToken.ThrowIfCancellationRequested();
            if (!input.Activate(targetWindow)) throw new InvalidOperationException("Impossibile attivare il destinatario.");
            await Task.Delay(Math.Clamp(initialDelayMs, 0, 5000), cancellationToken).ConfigureAwait(false);
            using IAutoTypeClipboardSession? clipboard = entry.AutoTypeDataTransferObfuscation != 0
                ? input.BeginClipboardTransfer() : null;
            void VerifyTarget()
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (input.ForegroundWindow != activeWindow || input.WindowTitle(activeWindow) != expectedTitle ||
                    input.ProcessId(activeWindow) != expectedProcessId)
                    throw new OperationCanceledException("Auto-Type interrotto: il destinatario è cambiato.");
            }
            async Task SendCharacter(char character, int keypressDelayMilliseconds, AutoTypeModifiers modifiers = AutoTypeModifiers.None)
            {
                VerifyTarget();
                if (modifiers == AutoTypeModifiers.None) input.Character(character);
                else input.ModifiedCharacter(character, modifiers);
                VerifyTarget();
                if (keypressDelayMilliseconds > 0)
                    await Task.Delay(keypressDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            }
            async Task SendKey(ushort key, int keypressDelayMilliseconds, AutoTypeModifiers modifiers = AutoTypeModifiers.None)
            {
                VerifyTarget();
                if (modifiers == AutoTypeModifiers.None) input.Key(key);
                else input.ModifiedKey(key, modifiers);
                VerifyTarget();
                if (keypressDelayMilliseconds > 0)
                    await Task.Delay(keypressDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            }
            async Task SendVirtualKey(ushort key, AutoTypeVirtualKeyFlags flags, int keypressDelayMilliseconds)
            {
                VerifyTarget();
                input.VirtualKey(key, flags);
                bool keyDown = (flags & AutoTypeVirtualKeyFlags.KeyDown) != 0;
                bool keyUp = (flags & AutoTypeVirtualKeyFlags.KeyUp) != 0;
                if (keyDown) heldVirtualKeys[key] = flags & (AutoTypeVirtualKeyFlags.Extended | AutoTypeVirtualKeyFlags.NonExtended);
                if (keyUp) heldVirtualKeys.Remove(key);
                VerifyTarget();
                if (keypressDelayMilliseconds > 0)
                    await Task.Delay(keypressDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            }
            void ActivateWindow(string title)
            {
                VerifyTarget();
                IntPtr window = input.ActivateWindowByTitle(title);
                if (window == IntPtr.Zero)
                    throw new InvalidOperationException("Impossibile attivare la finestra APPACTIVATE richiesta.");
                uint processId = input.ProcessId(window);
                string windowTitle = input.WindowTitle(window);
                if (processId == 0 || windowTitle.Length == 0)
                    throw new InvalidOperationException("La finestra APPACTIVATE non è più disponibile.");
                activeWindow = window;
                expectedTitle = windowTitle;
                expectedProcessId = processId;
                VerifyTarget();
            }
            foreach (var step in steps)
            {
                VerifyTarget();
                if (step.IsAppActivate)
                {
                    ActivateWindow(step.Text);
                    if (step.DelayMilliseconds > 0)
                        await Task.Delay(step.DelayMilliseconds, cancellationToken).ConfigureAwait(false);
                    VerifyTarget();
                    continue;
                }
                if (step.IsBeep)
                {
                    totalBeepDurationMilliseconds = checked(totalBeepDurationMilliseconds + step.BeepDurationMilliseconds);
                    if (totalBeepDurationMilliseconds > MaximumBeepDurationMilliseconds)
                        throw new InvalidDataException("La sequenza Auto-Type contiene troppa durata BEEP.");
                    input.Beep(step.BeepFrequency, step.BeepDurationMilliseconds);
                    VerifyTarget();
                    continue;
                }
                if (step.IsPickChars)
                {
                    if (!pickedCharacters.TryGetValue(step.PickCharsCacheKey, out AutoTypePickCharsResult? picked))
                    {
                        if (pickChars == null)
                            throw new InvalidOperationException("PICKCHARS richiede un adattatore UI.");
                        string source = ResolvePickCharsField(entry, step.PickCharsField);
                        using var request = new AutoTypePickCharsRequest(entry.Title, step.PickCharsField, source,
                            step.PickCharsCount, step.PickCharsHide, step.PickCharsCacheKey, step.PickCharsConversion,
                            step.PickCharsConversionOffset, step.PickCharsConversionFormat);
                        VerifyTarget();
                        picked = await pickChars(request, cancellationToken).ConfigureAwait(false);
                        if (picked == null) throw new OperationCanceledException("PICKCHARS annullato.");
                        pickedCharacters.Add(step.PickCharsCacheKey, picked);
                        VerifyTarget();
                    }
                    if (picked.Characters.Length > MaximumPickCharsCount ||
                        (step.PickCharsCount.HasValue && picked.Characters.Length != step.PickCharsCount.Value))
                        throw new ArgumentException("Il numero di caratteri selezionati per PICKCHARS non è valido.");

                    char[] selectedCharacters = picked.Characters.ToArray();
                    try
                    {
                        if (step.PickCharsConversion == AutoTypePickCharsConversion.DownArrow)
                        {
                            foreach (char character in selectedCharacters)
                            {
                                int presses = PickCharsDownArrowCount(character, step.PickCharsConversionFormat,
                                    step.PickCharsConversionOffset);
                                totalPickCharsKeyPresses = checked(totalPickCharsKeyPresses + presses);
                                if (totalPickCharsKeyPresses > MaximumPickCharsKeyPresses)
                                    throw new InvalidDataException("La sequenza PICKCHARS contiene troppe pressioni di tasto.");
                                for (int repeat = 0; repeat < presses; repeat++)
                                    await SendKey(DownKey, step.KeypressDelayMilliseconds,
                                        step.GroupModifiers | step.FirstModifiers).ConfigureAwait(false);
                            }
                        }
                        else
                        {
                            for (int index = 0; index < selectedCharacters.Length; index++)
                                await SendCharacter(selectedCharacters[index], step.KeypressDelayMilliseconds,
                                    step.GroupModifiers | (index == 0 ? step.FirstModifiers : AutoTypeModifiers.None)).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        Array.Clear(selectedCharacters, 0, selectedCharacters.Length);
                    }
                    if (step.DelayMilliseconds > 0)
                        await Task.Delay(step.DelayMilliseconds, cancellationToken).ConfigureAwait(false);
                    VerifyTarget();
                    continue;
                }
                if (step.IsPickField)
                {
                    if (pickField == null)
                        throw new InvalidOperationException("PICKFIELD richiede un adattatore UI.");
                    var request = new AutoTypePickFieldRequest(entry.Title, GetPickFieldOptions(entry));
                    VerifyTarget();
                    string? fieldId = await pickField(request, cancellationToken).ConfigureAwait(false);
                    if (fieldId == null) throw new OperationCanceledException("PICKFIELD annullato.");
                    if (!request.Options.Any(option => string.Equals(option.Id, fieldId, StringComparison.Ordinal)))
                        throw new ArgumentException("Il campo selezionato per PICKFIELD non è disponibile.");
                    step.SetSensitiveText(ResolvePickFieldValue(entry, fieldId));
                    VerifyTarget();
                }
                if (step.IsClipboardSet)
                {
                    if (writeClipboard == null)
                        throw new AutoTypeClipboardException("CLIPBOARD-SET richiede un adattatore clipboard.");
                    VerifyTarget();
                    if (!await writeClipboard(step.ClipboardText, cancellationToken).ConfigureAwait(false))
                        throw new AutoTypeClipboardException("CLIPBOARD-SET non ha potuto aggiornare la clipboard.");
                    VerifyTarget();
                    continue;
                }
                if (step.IsClipboardGet)
                {
                    if (readClipboard == null)
                        throw new AutoTypeClipboardException("CLIPBOARD richiede un adattatore clipboard.");
                    VerifyTarget();
                    string? clipboardText = await readClipboard(cancellationToken).ConfigureAwait(false);
                    if (clipboardText == null)
                        throw new AutoTypeClipboardException("CLIPBOARD non è disponibile.");
                    step.SetSensitiveText(clipboardText);
                    input.Prepare(steps);
                    VerifyTarget();
                }
                if (step.GenerateEncryptedPasswordOnExecution)
                {
                    if (encryptPassword == null)
                        throw new AutoTypePasswordEncryptionException("PASSWORD_ENC richiede un adapter DPAPI Windows.");
                    VerifyTarget();
                    string? encryptedPassword = await encryptPassword(entry.Password, cancellationToken).ConfigureAwait(false);
                    if (encryptedPassword == null)
                        throw new AutoTypePasswordEncryptionException("PASSWORD_ENC non è disponibile per questo utente o sistema.");
                    step.SetSensitiveText(encryptedPassword);
                    input.Prepare(steps);
                    VerifyTarget();
                }
                if (step.IsCommand)
                {
                    if (runCommand == null)
                        throw new AutoTypeCommandException("CMD richiede un adapter di processo esplicito.");
                    VerifyTarget();
                    using var request = step.CreateCommandRequest(entry.Title);
                    using var commandCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    try
                    {
                        Task<string?> commandTask = runCommand(request, commandCancellation.Token);
                        while (!commandTask.IsCompleted)
                        {
                            VerifyTarget();
                            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
                        }
                        string? output = await commandTask.ConfigureAwait(false);
                        VerifyTarget();
                        if (step.CommandCaptureOutput)
                        {
                            if (output == null) throw new AutoTypeCommandException("CMD non ha prodotto un output disponibile.");
                            output = output.TrimEnd('\r', '\n');
                            if (output.Length > AutoTypeCommandPolicy.MaximumOutputLength)
                                throw new AutoTypeCommandException("CMD ha prodotto un output troppo lungo.");
                            step.SetSensitiveText(output);
                            input.Prepare(steps);
                            VerifyTarget();
                        }
                        else continue;
                    }
                    catch
                    {
                        commandCancellation.Cancel();
                        throw;
                    }
                }
                if (step.GenerateHmacOtpOnExecution)
                {
                    if (generateHmacOtp == null)
                        throw new InvalidOperationException("HMAC-based OTP generation requires an atomic counter store.");
                    step.SetSensitiveText(await generateHmacOtp(cancellationToken).ConfigureAwait(false));
                }
                if (step.GenerateTimeOtpOnExecution) step.SetSensitiveText(TimeOtpService.Generate(entry).Value);
                VerifyTarget();
                AutoTypeModifiers CharacterModifiers(int index) => step.GroupModifiers |
                    (index == 0 ? step.FirstModifiers : AutoTypeModifiers.None);
                if (clipboard == null || step.GroupModifiers != AutoTypeModifiers.None || step.FirstModifiers != AutoTypeModifiers.None)
                {
                    for (int index = 0; index < step.Text.Length; index++)
                        await SendCharacter(step.Text[index], step.KeypressDelayMilliseconds, CharacterModifiers(index)).ConfigureAwait(false);
                }
                else
                {
                    int index = 0;
                    while (index < step.Text.Length)
                    {
                        if (!IsClipboardSafe(step.Text[index]))
                        {
                            await SendCharacter(step.Text[index++], step.KeypressDelayMilliseconds).ConfigureAwait(false);
                            continue;
                        }

                        int start = index;
                        while (index < step.Text.Length && IsClipboardSafe(step.Text[index])) index++;
                        int length = index - start;
                        using AutoTypeObfuscationSplit? split = AutoTypeObfuscationSplit.Create(step.Text.AsSpan(start, length));
                        if (split == null || !clipboard.TrySetText(split.ClipboardText.AsSpan()) || !clipboard.IsCurrentTransfer())
                        {
                            for (int current = start; current < index; current++)
                                await SendCharacter(step.Text[current], step.KeypressDelayMilliseconds).ConfigureAwait(false);
                            continue;
                        }

                        try
                        {
                            VerifyTarget();
                            input.PasteFromClipboard();
                            VerifyTarget();
                            await Task.Delay(Math.Clamp(input.ClipboardPasteProcessingDelayMilliseconds, 0, 1000), cancellationToken).ConfigureAwait(false);
                            VerifyTarget();
                            if (!clipboard.IsCurrentTransfer())
                                throw new OperationCanceledException("Auto-Type interrotto: la clipboard è cambiata durante l’incolla.");
                        }
                        finally { clipboard.ClearTransient(); }

                        for (int left = 0; left < split.ClipboardText.Length; left++)
                            await SendKey(LeftKey, step.KeypressDelayMilliseconds).ConfigureAwait(false);
                        for (int current = 0; current < length; current++)
                        {
                            if (split.ClipboardMask[current]) await SendKey(RightKey, step.KeypressDelayMilliseconds).ConfigureAwait(false);
                            else await SendCharacter(step.Text[start + current], step.KeypressDelayMilliseconds).ConfigureAwait(false);
                        }
                    }
                }
                if (step.IsVirtualKey)
                {
                    await SendVirtualKey(step.Key, step.VirtualKeyFlags, step.KeypressDelayMilliseconds).ConfigureAwait(false);
                }
                else if (step.Key != 0)
                {
                    for (int repeat = 0; repeat < step.RepeatCount; repeat++)
                        await SendKey(step.Key, step.KeypressDelayMilliseconds, step.GroupModifiers | step.FirstModifiers).ConfigureAwait(false);
                }
                if (step.DelayMilliseconds > 0)
                    await Task.Delay(step.DelayMilliseconds, cancellationToken).ConfigureAwait(false);
                VerifyTarget();
            }
        }
        finally
        {
            foreach (var (key, flags) in heldVirtualKeys.Reverse())
            {
                try { input.VirtualKey(key, flags | AutoTypeVirtualKeyFlags.KeyUp); }
                catch { /* Best-effort release after cancellation or target loss. */ }
            }
            foreach (AutoTypePickCharsResult picked in pickedCharacters.Values) picked.Dispose();
            pickedCharacters.Clear();
            ClearSteps(steps);
        }

        static bool IsClipboardSafe(char character) =>
            !char.IsWhiteSpace(character) && !char.IsControl(character) && !char.IsSurrogate(character) &&
            character is not ('{' or '}' or '(' or ')' or '+' or '^' or '%');
    }

}
