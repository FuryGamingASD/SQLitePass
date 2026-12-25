using System.Text;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class ImportExportService
{
    private const string CodeWalletSeparator = "*---------------------------------------------------";
    private const int CodeWalletMaximumFieldLength = 1_048_576;
    private const int CodeWalletMaximumCustomFields = 256;

    /// <summary>
    /// Imports KeePass's CodeWallet TXT interchange format.
    /// KeePass writes this legacy format as UTF-16LE records delimited by a fixed separator.
    /// </summary>
    public static List<PwEntry> ImportFromCodeWalletTxt(string content, Guid defaultGroupId)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > 32 * 1024 * 1024) throw new InvalidDataException("Il file CodeWallet supera 32 MB.");

        var result = new List<PwEntry>();
        PwEntry? current = null;
        bool inTitle = false;
        string? currentField = null;
        var title = new StringBuilder();

        try
        {
            string normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            foreach (string line in normalized.Split('\n'))
            {
                if (line == CodeWalletSeparator)
                {
                    if (inTitle)
                    {
                        current!.Title = title.ToString();
                        inTitle = false;
                        currentField = null;
                    }
                    else
                    {
                        if (current != null) FinishCodeWalletEntry(result, current);
                        current = NewCodeWalletEntry(defaultGroupId);
                        title.Clear();
                        inTitle = true;
                        currentField = null;
                    }
                    continue;
                }

                if (current == null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    throw new InvalidDataException("Il file CodeWallet deve iniziare con il separatore KeePass.");
                }

                if (inTitle)
                {
                    AppendBounded(title, line, "titolo");
                    if (title.Length > 0 && title[^1] != '\n') title.Append('\n');
                    continue;
                }

                int delimiter = line.IndexOf(": ", StringComparison.Ordinal);
                if (delimiter >= 0)
                {
                    currentField = line[..delimiter].Trim();
                    if (currentField.Length == 0) throw new InvalidDataException("Il file CodeWallet contiene un nome campo vuoto.");
                    ValidateCodeWalletFieldName(currentField);
                    ApplyCodeWalletField(current, currentField, line[(delimiter + 2)..], append: false);
                }
                else if (currentField != null)
                {
                    ApplyCodeWalletField(current, currentField, line, append: true);
                }
                else if (!string.IsNullOrWhiteSpace(line))
                {
                    throw new InvalidDataException("Il file CodeWallet contiene testo fuori da un campo.");
                }
            }

            if (current != null) FinishCodeWalletEntry(result, current);
            if (result.Count == 0) throw new InvalidDataException("Il file CodeWallet non contiene record riconoscibili.");
            return result;
        }
        catch
        {
            if (current != null && !result.Contains(current)) current.ClearSecrets();
            foreach (PwEntry entry in result) entry.ClearSecrets();
            result.Clear();
            throw;
        }
    }

    private static PwEntry NewCodeWalletEntry(Guid defaultGroupId) => new()
    {
        GroupId = defaultGroupId,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    private static void FinishCodeWalletEntry(List<PwEntry> result, PwEntry entry)
    {
        entry.Title = entry.Title.TrimEnd('\n');
        entry.UserName = entry.UserName.TrimEnd('\n');
        entry.Password = entry.Password.TrimEnd('\n');
        entry.Url = entry.Url.TrimEnd('\n');
        entry.Notes = entry.Notes.TrimEnd('\n');
        foreach (PwCustomField field in entry.CustomFields) field.Value = field.Value.TrimEnd('\n');
        if (entry.Title.Length == 0) entry.Title = "CodeWallet entry";
        if (result.Count >= 100_000) throw new InvalidDataException("Il file CodeWallet contiene troppe voci.");
        result.Add(entry);
    }

    private static void ApplyCodeWalletField(PwEntry entry, string fieldName, string value, bool append)
    {
        string normalized = NormalizeCodeWalletFieldName(fieldName);
        if (normalized is "title" or "name")
        {
            if (!append) entry.Title = value;
            else entry.Title = AppendCodeWalletValue(entry.Title, value, "titolo");
            ValidateCodeWalletValue(entry.Title, "titolo");
            return;
        }

        if (normalized is "username" or "user name" or "user" or "login" or "login name" or "email")
        {
            entry.UserName = append ? AppendCodeWalletValue(entry.UserName, value, "nome utente") : value;
            ValidateCodeWalletValue(entry.UserName, "nome utente");
            return;
        }
        if (normalized is "password" or "pass" or "pwd")
        {
            entry.Password = append ? AppendCodeWalletValue(entry.Password, value, "password") : value;
            ValidateCodeWalletValue(entry.Password, "password");
            return;
        }
        if (normalized is "url" or "website" or "web site" or "uri")
        {
            entry.Url = append ? AppendCodeWalletValue(entry.Url, value, "URL") : value;
            ValidateCodeWalletValue(entry.Url, "URL");
            return;
        }
        if (normalized is "notes" or "note" or "comments" or "comment")
        {
            entry.Notes = append ? AppendCodeWalletValue(entry.Notes, value, "note") : value;
            ValidateCodeWalletValue(entry.Notes, "note");
            return;
        }

        PwCustomField? existing = entry.CustomFields.FirstOrDefault(field => field.Key.Equals(fieldName, StringComparison.Ordinal));
        if (existing == null)
        {
            if (entry.CustomFields.Count >= CodeWalletMaximumCustomFields)
                throw new InvalidDataException("Il record CodeWallet contiene troppi campi personalizzati.");
            existing = new PwCustomField { EntryId = entry.Id, Key = fieldName, IsProtected = true };
            entry.CustomFields.Add(existing);
        }
        existing.Value = append ? AppendCodeWalletValue(existing.Value, value, "campo personalizzato") : value;
        ValidateCodeWalletValue(existing.Value, "campo personalizzato");
    }

    private static string AppendCodeWalletValue(string existing, string value, string field) =>
        existing.Length == 0 ? value : existing + "\n" + value;

    private static string NormalizeCodeWalletFieldName(string value) =>
        string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private static void ValidateCodeWalletFieldName(string value)
    {
        if (value.Length > 256 || value.Any(char.IsControl)) throw new InvalidDataException("Il nome campo CodeWallet non è valido.");
    }

    private static void ValidateCodeWalletValue(string value, string field)
    {
        if (value.Length > CodeWalletMaximumFieldLength || value.Any(character => character is '\0' or '\uFFFD'))
            throw new InvalidDataException($"Il campo CodeWallet {field} non è valido.");
    }

    private static void AppendBounded(StringBuilder builder, string value, string field)
    {
        if (builder.Length + value.Length + 1 > CodeWalletMaximumFieldLength)
            throw new InvalidDataException($"Il campo CodeWallet {field} supera il limite consentito.");
        builder.Append(value);
    }

    private static string DecodeCodeWalletText(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length % 2 != 0) throw new InvalidDataException("Il file CodeWallet deve usare UTF-16LE.");
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            throw new InvalidDataException("Il file CodeWallet deve usare UTF-16LE, non UTF-16BE.");
        int offset = bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE ? 2 : 0;
        try
        {
            string text = new UnicodeEncoding(false, false, true).GetString(bytes, offset, bytes.Length - offset).TrimStart('\uFEFF');
            if (text.Contains('\0') || !text.Contains(CodeWalletSeparator, StringComparison.Ordinal))
                throw new InvalidDataException("Il file CodeWallet non contiene testo UTF-16LE riconoscibile.");
            return text;
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Il file CodeWallet contiene UTF-16LE non valido.", exception);
        }
    }
}
