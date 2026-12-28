using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>One explicitly reviewed record from a user-selected source application.</summary>
public sealed class AssistedImportRecord : IDisposable
{
    public string Title { get; set; } = "";
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string Url { get; set; } = "";
    public string AlternateUrl { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Group { get; set; } = "";
    public void Dispose() => (Title, UserName, Password, Url, AlternateUrl, Notes, Group) = ("", "", "", "", "", "", "");
}

public static partial class KeePassImportProfiles
{
    /// <summary>Builds a disposable import plan. No vault writes occur here.</summary>
    public static VaultFileImportPlan CreateAssistedPlan(VaultImportFormat format,
        IEnumerable<AssistedImportRecord> records, Guid destination, CancellationToken token = default)
    {
        if (!IsFileless(format)) throw new ArgumentOutOfRangeException(nameof(format));
        var entries = new List<PwEntry>();
        var groups = new Dictionary<string, VaultImportGroup>(StringComparer.Ordinal);
        try
        {
            foreach (var record in records)
            {
                token.ThrowIfCancellationRequested();
                CheckCount(entries.Count + 1);
                foreach (string value in new[] { record.Title, record.UserName, record.Password, record.Url,
                    record.AlternateUrl, record.Notes, record.Group })
                    if (value.Length > 65536) throw new InvalidDataException("Campo di importazione troppo lungo.");
                if (string.IsNullOrWhiteSpace(record.Title)) throw new InvalidDataException("Titolo obbligatorio.");
                string group = format == VaultImportFormat.SteganosUi
                    ? (string.IsNullOrWhiteSpace(record.Group) ? "Steganos" : record.Group) : "";
                if (group.Length > 512 || group.Any(char.IsControl)) throw new InvalidDataException("Gruppo non valido.");
                string[] path = group.Length == 0 ? [] : [group];
                if (group.Length > 0) groups.TryAdd(group, new VaultImportGroup(path));
                var entry = NewEntry(destination, path);
                entries.Add(entry);
                SetField(entry, "Title", record.Title);
                SetField(entry, "UserName", record.UserName);
                SetField(entry, "Password", record.Password);
                SetField(entry, "Url", record.Url.Length > 0 ? record.Url : record.AlternateUrl);
                SetField(entry, "Notes", record.Notes);
            }
            if (entries.Count == 0) throw new InvalidDataException("Nessuna voce da importare.");
            return new VaultFileImportPlan(entries, groups: groups.Values.ToArray());
        }
        catch
        {
            foreach (var entry in entries) entry.ClearSecrets();
            throw;
        }
    }
}
