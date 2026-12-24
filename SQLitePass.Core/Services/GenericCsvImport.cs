using System.Security.Cryptography;
using System.Text;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public enum GenericCsvEncoding { Utf8, Utf16LittleEndian, Utf16BigEndian, Windows1252 }
public enum GenericCsvField { Ignore, Title, UserName, Password, Url, Notes, Group, Custom }
public enum GenericCsvProfile { None, OnePasswordProTsv }

public sealed record GenericCsvOptions(
    GenericCsvEncoding Encoding = GenericCsvEncoding.Utf8,
    char Separator = ',',
    char? Qualifier = '"',
    bool BackslashEscapes = false,
    bool HasHeader = true,
    char GroupSeparator = '/');

public sealed record GenericCsvColumn(GenericCsvField Field, string? CustomName = null);
public sealed record GenericCsvPreview(IReadOnlyList<string> Columns, IReadOnlyList<string> Sample, int RecordCount, string Fingerprint);
public sealed record GenericCsvSelection(GenericCsvOptions Options, IReadOnlyList<GenericCsvColumn> Columns, string Fingerprint);

public static partial class ImportExportService
{
    /// <summary>
    /// Applies the documented low-level 1PW/1Password Pro export settings.
    /// Field meanings remain an explicit user mapping because the source format
    /// requires the original field order and does not publish a stable order.
    /// </summary>
    public static GenericCsvOptions ApplyGenericCsvProfile(GenericCsvOptions detected, GenericCsvProfile profile) => profile switch
    {
        GenericCsvProfile.None => detected,
        GenericCsvProfile.OnePasswordProTsv => detected with
        {
            Separator = '\t',
            Qualifier = '"',
            BackslashEscapes = false,
            HasHeader = false
        },
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };

    public static Task<GenericCsvOptions> SuggestGenericCsvOptionsAsync(string path, CancellationToken token = default) => Task.Run(() =>
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 32L * 1024 * 1024) throw new InvalidDataException("Il CSV supera 32 MiB.");
        byte[] bytes = new byte[(int)Math.Min(stream.Length, 65536)];
        try
        {
            stream.ReadExactly(bytes); token.ThrowIfCancellationRequested();
            GenericCsvEncoding encoding;
            int offset;
            if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE })) { encoding = GenericCsvEncoding.Utf16LittleEndian; offset = 2; }
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF })) { encoding = GenericCsvEncoding.Utf16BigEndian; offset = 2; }
            else { encoding = GenericCsvEncoding.Utf8; offset = bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? 3 : 0; }
            Encoding decoder = encoding switch
            {
                GenericCsvEncoding.Utf16LittleEndian => new UnicodeEncoding(false, false, true),
                GenericCsvEncoding.Utf16BigEndian => new UnicodeEncoding(true, false, true),
                _ => new UTF8Encoding(false, true)
            };
            string sample;
            try
            {
                char[] chars = new char[decoder.GetMaxCharCount(bytes.Length)];
                try
                {
                    int count = decoder.GetDecoder().GetChars(bytes, offset, bytes.Length - offset, chars, 0, flush: stream.Length <= bytes.Length);
                    sample = new string(chars, 0, count);
                }
                finally { Array.Clear(chars); }
            }
            catch (DecoderFallbackException) when (encoding == GenericCsvEncoding.Utf8)
            {
                encoding = GenericCsvEncoding.Windows1252;
                sample = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes, offset, bytes.Length - offset);
            }
            char qualifier = sample.TrimStart().StartsWith('\'') ? '\'' : '"';
            char[] candidates = [',', ';', '\t', '|'];
            var counts = candidates.ToDictionary(c => c, _ => 0);
            bool quoted = false;
            for (int i = 0; i < sample.Length; i++)
            {
                char c = sample[i];
                if (c == qualifier)
                {
                    if (quoted && i + 1 < sample.Length && sample[i + 1] == qualifier) { i++; continue; }
                    quoted = !quoted;
                }
                else if (!quoted && c is '\r' or '\n') break;
                else if (!quoted && counts.ContainsKey(c)) counts[c]++;
            }
            char separator = candidates.OrderByDescending(c => counts[c]).First();
            var options = new GenericCsvOptions(encoding, separator, qualifier);
            // Header detection uses recognized field names. The user can override every suggestion.
            string firstLine = sample.Split(['\r', '\n'], 2)[0];
            bool header = false;
            try { header = ParseGenericCsv(firstLine, options).FirstOrDefault()?.Any(name => GuessGenericCsvField(name) != GenericCsvField.Ignore) == true; }
            catch (InvalidDataException) { }
            return options with { HasHeader = header };
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }, token);

    public static Task<GenericCsvPreview> PreviewGenericCsvAsync(string path, GenericCsvOptions options, CancellationToken token = default) =>
        Task.Run(() =>
        {
            List<List<string>> rows = ReadGenericCsvFile(path, options, token, out string fingerprint);
            if (rows.Count == 0) return new GenericCsvPreview([], [], 0, fingerprint);
            if (rows.Count - (options.HasHeader ? 1 : 0) > 100_000) throw new InvalidDataException("Il CSV supera 100.000 record.");
            int width = rows[0].Count;
            if (rows.Any(row => row.Count != width)) throw new InvalidDataException("Il CSV contiene record con un numero diverso di colonne.");
            string[] columns = options.HasHeader ? rows[0].ToArray() : Enumerable.Range(1, width).Select(i => $"{i}").ToArray();
            int start = options.HasHeader ? 1 : 0;
            string[] sample = rows.Count > start ? rows[start].ToArray() : [];
            return new GenericCsvPreview(columns, sample, rows.Count - start, fingerprint);
        }, token);

    public static Task<List<PwEntry>> ImportGenericCsvAsync(string path, GenericCsvOptions options,
        IReadOnlyList<GenericCsvColumn> columns, Guid destination, CancellationToken token = default, string? expectedFingerprint = null) => Task.Run(() =>
    {
        List<List<string>> rows = ReadGenericCsvFile(path, options, token, out string fingerprint);
        if (expectedFingerprint is not null && !string.Equals(expectedFingerprint, fingerprint, StringComparison.Ordinal))
            throw new InvalidDataException("Il file CSV è cambiato dopo l’anteprima. Ripetere l’operazione.");
        var result = new List<PwEntry>();
        try
        {
            if (rows.Count == 0) return result;
            if (rows.Count - (options.HasHeader ? 1 : 0) > 100_000) throw new InvalidDataException("Il CSV supera 100.000 record.");
            int width = rows[0].Count;
            ValidateGenericCsvColumns(columns, width);

            for (int r = options.HasHeader ? 1 : 0; r < rows.Count; r++)
            {
                token.ThrowIfCancellationRequested();
                List<string> row = rows[r];
                if (row.Count != width) throw new InvalidDataException($"CSV: numero di colonne non valido al record {r + 1}.");
                var entry = new PwEntry { GroupId = destination };
                try
                {
                    for (int c = 0; c < width; c++)
                    {
                        string value = row[c];
                        GenericCsvColumn column = columns[c];
                        switch (column.Field)
                        {
                            case GenericCsvField.Title: entry.Title = value; break;
                            case GenericCsvField.UserName: entry.UserName = value; break;
                            case GenericCsvField.Password: entry.Password = value; break;
                            case GenericCsvField.Url: entry.Url = value; break;
                            case GenericCsvField.Notes: entry.Notes = value; break;
                            case GenericCsvField.Group:
                                string[] segments = value.Split(options.GroupSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                                if (segments.Length > 63 || segments.Any(segment => segment.Length > 256 || segment.Any(char.IsControl)))
                                    throw new InvalidDataException($"CSV: percorso cartella non valido al record {r + 1}.");
                                entry.SourceGroupSegments = segments;
                                break;
                            case GenericCsvField.Custom:
                                entry.CustomFields.Add(new PwCustomField { EntryId = entry.Id, Key = column.CustomName!.Trim(), Value = value, IsProtected = true });
                                break;
                        }
                    }
                    result.Add(entry);
                }
                catch { entry.ClearSecrets(); throw; }
            }
            return result;
        }
        catch
        {
            foreach (PwEntry entry in result) entry.ClearSecrets();
            throw;
        }
    }, token);

    public static void ValidateGenericCsvColumns(IReadOnlyList<GenericCsvColumn> columns, int width)
    {
        if (columns.Count != width) throw new InvalidDataException("La mappatura deve contenere una voce per ogni colonna CSV.");
        if (!columns.Any(column => column.Field == GenericCsvField.Title))
            throw new InvalidDataException("Associa almeno una colonna al titolo.");
        var standard = new HashSet<GenericCsvField>();
        var custom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GenericCsvColumn column in columns)
        {
            if (!Enum.IsDefined(column.Field)) throw new InvalidDataException("Tipo di campo CSV non valido.");
            if (column.Field == GenericCsvField.Ignore) continue;
            if (column.Field == GenericCsvField.Custom)
            {
                if (string.IsNullOrWhiteSpace(column.CustomName) || column.CustomName.Length > 256 || !custom.Add(column.CustomName.Trim()) ||
                    new[] { "Title", "UserName", "Password", "URL", "Notes" }.Contains(column.CustomName.Trim(), StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException("Il nome del campo personalizzato CSV è vuoto, duplicato o riservato.");
            }
            else if (!standard.Add(column.Field)) throw new InvalidDataException("Un campo CSV standard è associato a più colonne.");
        }
    }

    public static GenericCsvField GuessGenericCsvField(string header) => NormalizeCsvHeader(header) switch
    {
        "title" or "name" or "account" => GenericCsvField.Title,
        "username" or "user name" or "login name" or "login" or "user" or "email" => GenericCsvField.UserName,
        "password" or "pwd" or "pass" => GenericCsvField.Password,
        "url" or "web site" or "website" or "uri" or "site" => GenericCsvField.Url,
        "notes" or "comments" or "comment" => GenericCsvField.Notes,
        "group" or "folder" or "group path" or "folder path" => GenericCsvField.Group,
        _ => GenericCsvField.Ignore
    };

    public static GenericCsvOptions CreateGenericCsvOptions(int encodingIndex, string? separator, string? qualifier,
        bool backslashEscapes, bool hasHeader, string? groupSeparator)
    {
        static char Character(string? value, string label)
        {
            if (value == "\\t") return '\t';
            if (value?.Length == 1) return value[0];
            throw new InvalidDataException($"{label}: inserire un solo carattere oppure \\t.");
        }
        if (!Enum.IsDefined(typeof(GenericCsvEncoding), encodingIndex)) throw new InvalidDataException("Codifica CSV non supportata.");
        return new GenericCsvOptions((GenericCsvEncoding)encodingIndex, Character(separator, "Separatore"),
            string.IsNullOrEmpty(qualifier) ? null : Character(qualifier, "Qualificatore"), backslashEscapes, hasHeader,
            Character(groupSeparator, "Separatore gruppi"));
    }

    private static List<List<string>> ReadGenericCsvFile(string path, GenericCsvOptions options, CancellationToken token, out string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Separator is '\r' or '\n' or '\0' || options.Qualifier is '\r' or '\n' or '\0' ||
            options.Qualifier == options.Separator || options.GroupSeparator is '\r' or '\n' or '\0' ||
            options.BackslashEscapes && (options.Separator == '\\' || options.Qualifier == '\\'))
            throw new InvalidDataException("Separatore o qualificatore CSV non valido.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 32L * 1024 * 1024) throw new InvalidDataException("Il CSV supera 32 MiB.");
        byte[] bytes = new byte[(int)stream.Length];
        try
        {
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Il file CSV è cambiato durante la lettura.");
            token.ThrowIfCancellationRequested();
            fingerprint = Convert.ToHexString(SHA256.HashData(bytes));
            Encoding encoding = options.Encoding switch
            {
                GenericCsvEncoding.Utf8 => new UTF8Encoding(false, true),
                GenericCsvEncoding.Utf16LittleEndian => new UnicodeEncoding(false, false, true),
                GenericCsvEncoding.Utf16BigEndian => new UnicodeEncoding(true, false, true),
                GenericCsvEncoding.Windows1252 => CodePagesEncodingProvider.Instance.GetEncoding(1252,
                    EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!,
                _ => throw new InvalidDataException("Codifica CSV non supportata.")
            };
            byte[] preamble = options.Encoding switch
            {
                GenericCsvEncoding.Utf8 => [0xEF, 0xBB, 0xBF],
                GenericCsvEncoding.Utf16LittleEndian => [0xFF, 0xFE],
                GenericCsvEncoding.Utf16BigEndian => [0xFE, 0xFF],
                _ => []
            };
            int offset = preamble.Length > 0 && bytes.AsSpan().StartsWith(preamble) ? preamble.Length : 0;
            string text;
            try { text = encoding.GetString(bytes, offset, bytes.Length - offset); }
            catch (DecoderFallbackException error) { throw new InvalidDataException("Il CSV non è valido nella codifica selezionata.", error); }
            return ParseGenericCsv(text, options, token);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static List<List<string>> ParseGenericCsv(string input, GenericCsvOptions options, CancellationToken token = default)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false, closed = false, started = false;
        int cellCount = 0;
        void EndField()
        {
            row.Add(field.ToString()); field.Clear(); closed = false; started = false;
            if (row.Count > 256) throw new InvalidDataException("Il CSV supera 256 colonne.");
            if (++cellCount > 1_000_000) throw new InvalidDataException("Il CSV supera 1.000.000 di celle.");
        }
        void EndRow()
        {
            EndField();
            if (row.Count > 1 || row[0].Length != 0) rows.Add(row);
            row = [];
            if (rows.Count > 100001) throw new InvalidDataException("Il CSV supera 100.000 record.");
        }
        for (int i = 0; i < input.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            char ch = input[i];
            if (options.BackslashEscapes && ch == '\\' && i + 1 < input.Length && !closed)
            {
                char next = input[i + 1];
                if (next == '\\' || next == options.Separator || next == options.Qualifier || next is 'n' or 'r' or 't')
                {
                    field.Append(next == options.Separator || next == options.Qualifier || next == '\\'
                        ? next : next switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => next });
                    i++; started = true;
                }
                else { field.Append(ch); started = true; }
            }
            else if (quoted)
            {
                if (ch == options.Qualifier)
                {
                    if (i + 1 < input.Length && input[i + 1] == options.Qualifier) { field.Append(ch); i++; }
                    else { quoted = false; closed = true; }
                }
                else field.Append(ch);
            }
            else if (ch == options.Separator) EndField();
            else if (ch is '\r' or '\n')
            {
                if (ch == '\r' && i + 1 < input.Length && input[i + 1] == '\n') i++;
                EndRow();
            }
            else if (ch == options.Qualifier && !started && !closed) { quoted = true; started = true; }
            else if (closed || ch == options.Qualifier) throw new InvalidDataException("Il CSV contiene qualificatori non validi.");
            else { field.Append(ch); started = true; }
            if (field.Length > 1024 * 1024) throw new InvalidDataException("Un campo CSV supera 1 MiB di caratteri.");
        }
        if (quoted) throw new InvalidDataException("Il CSV contiene un campo con qualificatore non chiuso.");
        if (started || closed || row.Count > 0) EndRow();
        return rows;
    }
}
