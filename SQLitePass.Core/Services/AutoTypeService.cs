using System.Diagnostics;
using System.Globalization;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public interface IAutoTypeInput
{
    IntPtr ForegroundWindow { get; }
    string WindowTitle(IntPtr window);
    uint ProcessId(IntPtr window);
    void Prepare(IReadOnlyList<AutoTypeStep> steps) { }
    bool Activate(IntPtr window);
    void Character(char character);
    void Key(ushort key);
}

public sealed record AutoTypeStep
{
    private string _text;

    public AutoTypeStep(string Text = "", ushort Key = 0, int DelayMilliseconds = 0)
    {
        _text = Text;
        this.Key = Key;
        this.DelayMilliseconds = DelayMilliseconds;
    }

    public string Text { get => _text; init => _text = value; }
    public ushort Key { get; init; }
    public int DelayMilliseconds { get; init; }
    internal bool GenerateTimeOtpOnExecution { get; init; }
    internal bool GenerateHmacOtpOnExecution { get; init; }

    internal void ClearSensitiveText() => _text = string.Empty;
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
    public static IReadOnlyList<AutoTypeStep> Parse(PwEntry entry, string? groupNotes = null)
    {
        return ParseSteps(entry, groupNotes: groupNotes);
    }

    public static IReadOnlyList<AutoTypeStep> Parse(PwEntry entry, string? groupNotes, string? groupName, string? groupPath) =>
        ParseSteps(entry, groupNotes: groupNotes, groupName: groupName, groupPath: groupPath);

    public static void ValidateSequence(PwEntry entry)
    {
        var steps = ParseSteps(entry, groupNotes: string.Empty);
        ClearSteps(steps);
        new AutoTypeWindowMatcher().Validate(entry.AutoTypeAssociations,
            pattern => ExpandWindowPattern(pattern, entry, string.Empty, string.Empty, string.Empty,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, validateOnly: true));
        foreach (var association in entry.AutoTypeAssociations)
        {
            steps = ParseSteps(entry, sequenceOverride: association.Sequence, groupNotes: string.Empty);
            ClearSteps(steps);
        }
    }

    public static string ResolveSequence(PwEntry entry, string windowTitle, string? inheritedGroupSequence = null)
    {
        return ResolveSequence(entry, windowTitle, inheritedGroupSequence, string.Empty, string.Empty, string.Empty);
    }

    public static string ResolveSequence(PwEntry entry, string windowTitle, string? inheritedGroupSequence,
        string? groupNotes, string? groupName, string? groupPath)
    {
        DateTimeOffset localNow = DateTimeOffset.Now;
        DateTimeOffset utcNow = localNow.ToUniversalTime();
        string? sequence = new AutoTypeWindowMatcher().FirstMatch(entry.AutoTypeAssociations, windowTitle,
            pattern => ExpandWindowPattern(pattern, entry, groupNotes, groupName, groupPath, localNow, utcNow))?.Sequence;
        if (!string.IsNullOrWhiteSpace(sequence)) return sequence;
        if (!string.IsNullOrWhiteSpace(entry.AutoTypeSequence)) return entry.AutoTypeSequence;
        return string.IsNullOrWhiteSpace(inheritedGroupSequence) ? "{USERNAME}{TAB}{PASSWORD}{ENTER}" : inheritedGroupSequence;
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
        var result = new System.Text.StringBuilder(Math.Min(pattern.Length, 4096));
        int scan = 0;
        while (scan < pattern.Length)
        {
            int open = pattern.IndexOf('{', scan);
            if (open < 0)
            {
                result.Append(pattern, scan, pattern.Length - scan);
                break;
            }
            result.Append(pattern, scan, open - scan);
            int close = pattern.IndexOf('}', open + 1);
            if (close < 0)
            {
                result.Append(pattern, open, pattern.Length - open);
                break;
            }

            ReadOnlySpan<char> token = pattern.AsSpan(open, close - open + 1);
            if (IsWindowPlaceholder(token))
            {
                if (validateOnly) result.Append('x');
                else if (TryExpandWindowPlaceholder(token, entry, groupNotes, groupName, groupPath, localNow, utcNow,
                    out string expanded)) result.Append(expanded);
                else throw new InvalidDataException("Segnaposto Auto-Type finestra non supportato.");
            }
            else result.Append(pattern, open, close - open + 1);

            scan = close + 1;
            if (result.Length > 4096) throw new InvalidDataException("Filtro finestra Auto-Type troppo lungo dopo l’espansione.");
        }
        if (result.Length > 4096) throw new InvalidDataException("Filtro finestra Auto-Type troppo lungo dopo l’espansione.");
        return result.ToString();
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

    private static List<AutoTypeStep> ParseSteps(PwEntry entry, bool deferTimeOtp = false, string? sequenceOverride = null,
        string? groupNotes = null, string? groupName = null, string? groupPath = null)
    {
        if (!entry.AutoTypeEnabled) throw new InvalidOperationException("Auto-Type disabilitato per questa voce.");
        string configured = sequenceOverride ?? entry.AutoTypeSequence;
        string sequence = string.IsNullOrWhiteSpace(configured) ? "{USERNAME}{TAB}{PASSWORD}{ENTER}" : configured;
        if (sequence.Length > 4096) throw new InvalidDataException("Sequenza Auto-Type troppo lunga.");
        DateTimeOffset localNow = DateTimeOffset.Now;
        DateTimeOffset utcNow = localNow.ToUniversalTime();
        var steps = new List<AutoTypeStep>();
        try
        {
            int literalStart = 0;
            int scan = 0;
            while (scan < sequence.Length)
            {
                int open = sequence.IndexOf('{', scan);
                if (open < 0) break;
                int close = sequence.IndexOf('}', open + 1);
                if (close < 0) break;
                if (close == open + 1)
                {
                    scan = open + 1;
                    continue;
                }

                if (open > literalStart) steps.Add(new(Text: sequence[literalStart..open]));
                ReadOnlySpan<char> token = sequence.AsSpan(open, close - open + 1);
                if (token.Equals("{USERNAME}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: entry.UserName));
                else if (token.Equals("{PASSWORD}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: entry.Password));
                else if (token.Equals("{TITLE}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: entry.Title));
                else if (token.Equals("{URL}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: entry.Url));
                else if (token.Equals("{UUID}", StringComparison.OrdinalIgnoreCase))
                    // KeePass hex-encodes the raw 16-byte UUID payload.
                    steps.Add(new(Text: Convert.ToHexString(entry.Id.ToByteArray())));
                else if (token.Equals("{NOTES}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: entry.Notes));
                else if (token.Equals("{GROUP}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: groupName ?? string.Empty));
                else if (token.Equals("{GROUP_PATH}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: groupPath ?? string.Empty));
                else if (token.Equals("{GROUP_NOTES}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Text: groupNotes ?? string.Empty));
                else if (TryExpandDateTime(token, localNow, utcNow, out string dateTime)) steps.Add(new(Text: dateTime));
                else if (TryExpandUrlComponent(token, entry.Url, out string urlComponent)) steps.Add(new(Text: urlComponent));
                else if (token.Equals("{TIMEOTP}", StringComparison.OrdinalIgnoreCase))
                    steps.Add(deferTimeOtp
                        ? new AutoTypeStep(Text: "0123456789") { GenerateTimeOtpOnExecution = true }
                        : new(Text: TimeOtpService.Generate(entry).Value));
                else if (token.Equals("{HMACOTP}", StringComparison.OrdinalIgnoreCase))
                {
                    HmacOtpService.ValidateConfiguration(entry);
                    steps.Add(new AutoTypeStep(Text: "0123456789") { GenerateHmacOtpOnExecution = true });
                }
                else if (token.Equals("{TAB}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Key: 9));
                else if (token.Equals("{ENTER}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Key: 13));
                else if (token.Equals("{SPACE}", StringComparison.OrdinalIgnoreCase)) steps.Add(new(Key: 32));
                else if (token.StartsWith("{S:", StringComparison.OrdinalIgnoreCase))
                {
                    string name = token[3..^1].ToString();
                    var field = entry.CustomFields.SingleOrDefault(f => string.Equals(f.Key, name, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException("Campo personalizzato Auto-Type non trovato.");
                    steps.Add(new(Text: field.Value));
                }
                else if (token.StartsWith("{DELAY ", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(token[7..^1], out int delay) && delay is > 0 and <= 10000)
                    steps.Add(new(DelayMilliseconds: delay));
                else throw new InvalidDataException("Segnaposto Auto-Type non supportato.");

                scan = literalStart = close + 1;
            }

            if (literalStart < sequence.Length) steps.Add(new(Text: sequence[literalStart..]));
            if (steps.Sum(s => s.Text.Length) > 4096 || steps.Sum(s => s.DelayMilliseconds) > 30000)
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
        string? inheritedGroupSequence = null, string? groupNotes = null) =>
        ExecuteAutoTypeCoreAsync(entry, targetWindow, initialDelayMs, cancellationToken, input, expectedTitle,
            expectedProcessId, generateHmacOtp, inheritedGroupSequence, groupNotes, null, null);

    public static Task ExecuteAutoTypeAsync(AutoTypeEntryContext context, IntPtr targetWindow, int initialDelayMs = 500,
        CancellationToken cancellationToken = default, IAutoTypeInput? input = null, string? expectedTitle = null,
        uint? expectedProcessId = null, Func<CancellationToken, Task<string>>? generateHmacOtp = null,
        string? inheritedGroupSequence = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ExecuteAutoTypeCoreAsync(context.Entry, targetWindow, initialDelayMs, cancellationToken, input,
            expectedTitle, expectedProcessId, generateHmacOtp, inheritedGroupSequence,
            context.GroupNotes, context.GroupName, context.GroupPath);
    }

    private static async Task ExecuteAutoTypeCoreAsync(PwEntry? entry, IntPtr targetWindow, int initialDelayMs,
        CancellationToken cancellationToken, IAutoTypeInput? input, string? expectedTitle,
        uint? expectedProcessId, Func<CancellationToken, Task<string>>? generateHmacOtp,
        string? inheritedGroupSequence, string? groupNotes, string? groupName, string? groupPath)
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
        var steps = ParseSteps(entry, deferTimeOtp: true, sequenceOverride: ResolveSequence(entry, expectedTitle,
            inheritedGroupSequence, groupNotes, groupName, groupPath),
            groupNotes: groupNotes, groupName: groupName, groupPath: groupPath);
        try
        {
            input.Prepare(steps);
            cancellationToken.ThrowIfCancellationRequested();
            if (!input.Activate(targetWindow)) throw new InvalidOperationException("Impossibile attivare il destinatario.");
            await Task.Delay(Math.Clamp(initialDelayMs, 0, 5000), cancellationToken).ConfigureAwait(false);
            void VerifyTarget()
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (input.ForegroundWindow != targetWindow || input.WindowTitle(targetWindow) != expectedTitle ||
                    input.ProcessId(targetWindow) != expectedProcessId)
                    throw new OperationCanceledException("Auto-Type interrotto: il destinatario è cambiato.");
            }
            foreach (var step in steps)
            {
                VerifyTarget();
                if (step.GenerateHmacOtpOnExecution)
                {
                    if (generateHmacOtp == null)
                        throw new InvalidOperationException("HMAC-based OTP generation requires an atomic counter store.");
                    step.SetSensitiveText(await generateHmacOtp(cancellationToken).ConfigureAwait(false));
                }
                if (step.GenerateTimeOtpOnExecution) step.SetSensitiveText(TimeOtpService.Generate(entry).Value);
                VerifyTarget();
                for (int index = 0; index < step.Text.Length; index++)
                {
                    char character = step.Text[index];
                    VerifyTarget(); input.Character(character); VerifyTarget();
                    await Task.Delay(10, cancellationToken).ConfigureAwait(false);
                }
                if (step.Key != 0) { VerifyTarget(); input.Key(step.Key); VerifyTarget(); }
                await Task.Delay(step.DelayMilliseconds > 0 ? step.DelayMilliseconds : 30, cancellationToken).ConfigureAwait(false);
                VerifyTarget();
            }
        }
        finally { ClearSteps(steps); }
    }

}
