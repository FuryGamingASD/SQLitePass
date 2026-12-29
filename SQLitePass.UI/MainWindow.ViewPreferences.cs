using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private Guid LocalPreferencesId => _sessionLease?.LocalPreferenceId ?? _metadata.VaultId;
    private readonly Dictionary<string, bool> _groupExpansion = new();
    private readonly Dictionary<string, bool> _pendingGroupExpansion = new();
    private readonly DispatcherTimer _groupExpansionTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly DispatcherTimer _entryColumnWidthTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private Task _groupExpansionSave = Task.CompletedTask;
    private Task _entryColumnWidthSave = Task.CompletedTask;
    private bool _viewPreferencesClosing;
    private bool _entryColumnWidthsLoaded;
    private bool _entryColumnWidthsApplying;
    private double[] _entryColumnWidths = [200, 160, 140, 210, 300, 135];
    private double[]? _pendingEntryColumnWidths;

    private void InitializeViewPreferences()
    {
        foreach (var pair in AppSettingsManager.Load().GroupExpansion) _groupExpansion[pair.Key] = pair.Value;
        _groupExpansionTimer.Tick += SaveGroupExpansion_Tick;
        _entryColumnWidthTimer.Tick += SaveEntryColumnWidths_Tick;
        DgEntries.Loaded += LoadEntryColumnWidths;
        DgEntries.LayoutUpdated += EntryColumns_LayoutUpdated;
    }

    private void LoadEntryColumnWidths(object? sender, RoutedEventArgs e)
    {
        DgEntries.Loaded -= LoadEntryColumnWidths;
        string key = LocalPreferencesId.ToString("N");
        var storedWidths = AppSettingsManager.Load().EntryColumnWidths;
        if ((!storedWidths.TryGetValue(key, out var saved) || saved is not { Length: 6 }) && key != _metadata.VaultId.ToString("N"))
            storedWidths.TryGetValue(_metadata.VaultId.ToString("N"), out saved);
        if (saved is { Length: 6 })
            _entryColumnWidths = NormalizeEntryColumnWidths(saved);
        else _entryColumnWidths = NormalizeEntryColumnWidths(_entryColumnWidths);

        ApplyEntryColumnWidths();
        _entryColumnWidthsLoaded = true;
    }

    private static double[] NormalizeEntryColumnWidths(IReadOnlyList<double> widths)
    {
        if (widths.Count != 6 || widths.Any(width => !double.IsFinite(width) || width <= 0))
            return [1d / 6, 1d / 6, 1d / 6, 1d / 6, 1d / 6, 1d / 6];

        double total = widths.Sum();
        if (!double.IsFinite(total) || total <= 0) return [1d / 6, 1d / 6, 1d / 6, 1d / 6, 1d / 6, 1d / 6];
        return widths.Select(width => width / total).ToArray();
    }

    private void ApplyEntryColumnWidths()
    {
        if (DgEntries.Columns.Count != 6) return;
        _entryColumnWidthsApplying = true;
        try
        {
            double[] normalized = NormalizeEntryColumnWidths(_entryColumnWidths);
            for (int i = 0; i < normalized.Length; i++)
                DgEntries.Columns[i].Width = new DataGridLength(normalized[i], DataGridLengthUnitType.Star);
            _entryColumnWidths = normalized;
        }
        finally { _entryColumnWidthsApplying = false; }
    }

    private void EntryColumns_LayoutUpdated(object? sender, EventArgs e)
    {
        if (!_entryColumnWidthsLoaded || _entryColumnWidthsApplying || _isLocked || _viewPreferencesClosing || DgEntries.Columns.Count != 6) return;
        double[] actual = DgEntries.Columns.Select(column => column.ActualWidth).ToArray();
        if (actual.Any(width => !double.IsFinite(width) || width <= 0)) return;
        double[] normalized = NormalizeEntryColumnWidths(actual);
        if (normalized.Zip(_entryColumnWidths, (current, previous) => Math.Abs(current - previous)).Any(delta => delta > 0.01))
        {
            _entryColumnWidths = normalized;
            _pendingEntryColumnWidths = (double[])normalized.Clone();
            _entryColumnWidthTimer.Stop(); _entryColumnWidthTimer.Start();
        }
    }

    private async void SaveEntryColumnWidths_Tick(object? sender, EventArgs e)
    {
        _entryColumnWidthTimer.Stop();
        if (_viewPreferencesClosing || _pendingEntryColumnWidths is not { } pending) return;
        if (!_entryColumnWidthSave.IsCompleted) { _entryColumnWidthTimer.Start(); return; }
        string key = LocalPreferencesId.ToString("N");
        double[] values = (double[])pending.Clone();
        try
        {
            _entryColumnWidthSave = Task.Run(() => AppSettingsManager.Update(settings => settings.EntryColumnWidths[key] = values));
            await _entryColumnWidthSave;
            if (_pendingEntryColumnWidths != null && _pendingEntryColumnWidths.SequenceEqual(values)) _pendingEntryColumnWidths = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLogger.LogWarning("Larghezze delle colonne non salvate.");
            if (!_isLocked && !_viewPreferencesClosing) TxtOperationStatus.Text = LocalizationManager.GetString("ColumnWidthSaveWarning");
        }
        if (!_viewPreferencesClosing && _pendingEntryColumnWidths != null) _entryColumnWidthTimer.Start();
    }

    private void ApplyGroupExpansion(IEnumerable<PwGroup> groups, Guid vaultId)
    {
        foreach (var group in groups)
        {
            string key = $"{vaultId:N}/{group.Id:N}";
            if (!_groupExpansion.TryGetValue(key, out bool expanded) && vaultId != _metadata.VaultId)
                _groupExpansion.TryGetValue($"{_metadata.VaultId:N}/{group.Id:N}", out expanded);
            if (_groupExpansion.ContainsKey(key) || vaultId != _metadata.VaultId && _groupExpansion.ContainsKey($"{_metadata.VaultId:N}/{group.Id:N}"))
                group.IsExpanded = expanded;
        }
    }

    private void GroupExpansionChanged(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _refreshing || _viewPreferencesClosing || e.OriginalSource is not TreeViewItem item || item.DataContext is not PwGroup group) return;
        string key = $"{LocalPreferencesId:N}/{group.Id:N}";
        _groupExpansion[key] = item.IsExpanded; _pendingGroupExpansion[key] = item.IsExpanded;
        _groupExpansionTimer.Stop(); _groupExpansionTimer.Start();
    }

    private static void PersistExpansion(Dictionary<string, bool> values) => AppSettingsManager.Update(settings =>
    {
        foreach (var (key, value) in values)
        { settings.GroupExpansion.Remove(key); settings.GroupExpansion[key] = value; }
    });

    private async void SaveGroupExpansion_Tick(object? sender, EventArgs e)
    {
        _groupExpansionTimer.Stop();
        if (_viewPreferencesClosing || _pendingGroupExpansion.Count == 0) return;
        if (!_groupExpansionSave.IsCompleted) { _groupExpansionTimer.Start(); return; }
        var values = new Dictionary<string, bool>(_pendingGroupExpansion);
        bool saved = false;
        try
        {
            _groupExpansionSave = Task.Run(() => PersistExpansion(values));
            await _groupExpansionSave; saved = true;
            foreach (var (key, value) in values)
                if (_pendingGroupExpansion.TryGetValue(key, out bool pending) && pending == value) _pendingGroupExpansion.Remove(key);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            AppLogger.LogWarning("Stato di espansione delle cartelle non salvato.");
            if (!_isLocked && !_viewPreferencesClosing) TxtOperationStatus.Text = LocalizationManager.GetString("FolderStateSaveWarning");
        }
        if (saved && !_viewPreferencesClosing && _pendingGroupExpansion.Count > 0) _groupExpansionTimer.Start();
    }

    private void FlushViewPreferences()
    {
        _viewPreferencesClosing = true; _groupExpansionTimer.Stop();
        _entryColumnWidthTimer.Stop();
        try { _groupExpansionSave.GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { AppLogger.LogWarning("Salvataggio dello stato cartelle non completato."); }
        if (_pendingGroupExpansion.Count > 0)
        {
            try { PersistExpansion(new(_pendingGroupExpansion)); _pendingGroupExpansion.Clear(); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { AppLogger.LogWarning("Stato delle cartelle non salvato alla chiusura."); }
        }

        try
        {
            _entryColumnWidthSave.GetAwaiter().GetResult();
            if (_pendingEntryColumnWidths is { } pending)
            {
                string key = LocalPreferencesId.ToString("N");
                AppSettingsManager.Update(settings => settings.EntryColumnWidths[key] = (double[])pending.Clone());
                _pendingEntryColumnWidths = null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLogger.LogWarning("Larghezze delle colonne non salvate alla chiusura."); }
    }
}
