using System.IO;
using System.Windows;
using System.Windows.Threading;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private readonly DispatcherTimer _externalChangeTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private FileSystemWatcher? _externalChangeWatcher;
    private string? _knownSnapshotStamp;
    private bool _externalChangePending;

    private void InitializeExternalChangeMonitoring()
    {
        _externalChangeTimer.Tick += ExternalChangeTimer_Tick;
        Closed += (_, _) => StopExternalChangeMonitoring();
    }

    private void StartExternalChangeMonitoring()
    {
        StopExternalChangeMonitoring();
        if (!_ownsSession) return;
        string? directory = Path.GetDirectoryName(_storage.FilePath);
        if (string.IsNullOrEmpty(directory)) return;
        _externalChangePending = false;
        _externalChangeWatcher = new FileSystemWatcher(directory)
        {
            Filter = "*",
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true
        };
        _externalChangeWatcher.Changed += ExternalVaultFileChanged;
        _externalChangeWatcher.Created += ExternalVaultFileChanged;
        _externalChangeWatcher.Deleted += ExternalVaultFileChanged;
        _externalChangeWatcher.Renamed += ExternalVaultFileRenamed;
        _externalChangeWatcher.Error += ExternalVaultWatcherError;
    }

    private void StopExternalChangeMonitoring()
    {
        _externalChangeTimer.Stop();
        _externalChangeWatcher?.Dispose();
        _externalChangeWatcher = null;
        _externalChangePending = false;
        _knownSnapshotStamp = null;
    }

    private void ExternalVaultFileChanged(object? sender, FileSystemEventArgs e) => QueueExternalChangeCheck(e.FullPath);
    private void ExternalVaultFileRenamed(object? sender, RenamedEventArgs e) => QueueExternalChangeCheck(e.FullPath);

    private void ExternalVaultWatcherError(object? sender, ErrorEventArgs e)
    {
        if (_isLocked) return;
        AppLogger.LogError("Vault file change monitoring stopped", e.GetException());
        Dispatcher.BeginInvoke(() => TxtOperationStatus.Text = LocalizationManager.GetString("VaultChangeMonitoringUnavailable"));
    }

    private void QueueExternalChangeCheck(string path)
    {
        if (_isLocked || !_ownsSession || !IsVaultFileArtifact(path, _storage.FilePath)) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_isLocked || _externalChangePending) return;
            _externalChangeTimer.Stop();
            _externalChangeTimer.Start();
        });
    }

    private static bool IsVaultFileArtifact(string path, string vaultPath)
    {
        string full = Path.GetFullPath(path);
        string vault = Path.GetFullPath(vaultPath);
        return full.Equals(vault, StringComparison.OrdinalIgnoreCase) ||
            full.Equals(vault + "-wal", StringComparison.OrdinalIgnoreCase) ||
            full.Equals(vault + "-shm", StringComparison.OrdinalIgnoreCase);
    }

    private async void ExternalChangeTimer_Tick(object? sender, EventArgs e)
    {
        _externalChangeTimer.Stop();
        if (_isLocked || _externalChangePending || _knownSnapshotStamp is not { Length: > 0 } known) return;
        if (_refreshing || _entryCommandBusy || _groupCommandBusy || _isPerformingAutoType)
        {
            _externalChangeTimer.Start();
            return;
        }
        try
        {
            string current = await _storage.LoadSnapshotStampAsync();
            if (_isLocked || current == known) return;
            _externalChangePending = true;
            TxtOperationStatus.Text = LocalizationManager.GetString("VaultChangedExternally");
            MessageBoxResult choice = MessageBox.Show(this,
                LocalizationManager.GetString("VaultChangedConfirm"),
                LocalizationManager.GetString("VaultChangedTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (choice == MessageBoxResult.Yes && !_isLocked)
            {
                _externalChangePending = false;
                await RefreshDataAsync();
            }
        }
        catch (Exception error)
        {
            AppLogger.LogError("Could not inspect an externally changed vault", error);
            UpdateBackupStatus();
        }
    }
}
