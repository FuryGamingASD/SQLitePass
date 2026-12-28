using System.Collections.ObjectModel;

namespace SQLitePass.Core.Services;

/// <summary>Changes to the local recent-vault list. Vault files are never accessed.</summary>
public sealed record RecentVaultChanges(IReadOnlyList<string> Removed, bool ClearAll = false);

public static class RecentVaultHistory
{
    public const int MaximumEntries = 10;
    public static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static List<string> Normalize(IEnumerable<string>? paths) => (paths ?? [])
        .Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(PathComparer).Take(MaximumEntries).ToList();

    public static string? FindAlternative(IEnumerable<string>? paths, string? current) =>
        Normalize(paths).FirstOrDefault(path => !PathComparer.Equals(path, current));

    public static void Record(AppSettings settings, string path)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(path)) return;
        settings.RecentVaults = Normalize(new[] { path }.Concat(settings.RecentVaults ?? []));
        settings.LastOpenedVaultPath = path;
    }

    public static string ResolveSelection(string? current, RecentVaultChanges changes, AppSettings updated)
    {
        if (changes.ClearAll) return string.Empty;
        if (current != null && changes.Removed.Contains(current, PathComparer))
            return updated.LastOpenedVaultPath ?? string.Empty;
        return current ?? string.Empty;
    }

    public static void Apply(AppSettings settings, RecentVaultChanges changes)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(changes.Removed);
        if (changes.ClearAll)
        {
            settings.RecentVaults = [];
            settings.LastOpenedVaultPath = null;
            return;
        }
        var removed = changes.Removed.Where(path => !string.IsNullOrWhiteSpace(path)).ToHashSet(PathComparer);
        settings.RecentVaults = Normalize(settings.RecentVaults).Where(path => !removed.Contains(path)).ToList();
        if (settings.LastOpenedVaultPath != null && removed.Contains(settings.LastOpenedVaultPath))
            settings.LastOpenedVaultPath = settings.RecentVaults.FirstOrDefault();
    }
}

/// <summary>Stages changes so cancelling a dialog leaves preferences untouched.</summary>
public sealed class RecentVaultEditSession
{
    private readonly List<string> _original;
    private readonly ObservableCollection<string> _items;
    private bool _clearAll;

    public RecentVaultEditSession(IEnumerable<string>? paths)
    {
        _original = RecentVaultHistory.Normalize(paths);
        _items = new ObservableCollection<string>(_original);
        Items = new ReadOnlyObservableCollection<string>(_items);
    }

    public ReadOnlyObservableCollection<string> Items { get; }
    public bool HasChanges => _clearAll || _items.Count != _original.Count;

    public void Remove(string path)
    {
        string? match = _items.FirstOrDefault(item => RecentVaultHistory.PathComparer.Equals(item, path));
        if (match != null) _items.Remove(match);
    }

    public void Clear()
    {
        _clearAll = true;
        _items.Clear();
    }

    public RecentVaultChanges GetChanges() => new(_original.Except(_items, RecentVaultHistory.PathComparer).ToArray(), _clearAll);
}
