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
        int generation = _sessionGeneration;
        string vaultPath = _storage.FilePath;
        string? directory = Path.GetDirectoryName(vaultPath);
        if (string.IsNullOrEmpty(directory)) return;
        _externalChangePending = false;
        _externalChangeWatcher = new FileSystemWatcher(directory)
        {
            Filter = "*",
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true
        };
        _externalChangeWatcher.Changed += (_, args) => QueueExternalChangeCheck(args.FullPath, generation, vaultPath);
        _externalChangeWatcher.Created += (_, args) => QueueExternalChangeCheck(args.FullPath, generation, vaultPath);
        _externalChangeWatcher.Deleted += (_, args) => QueueExternalChangeCheck(args.FullPath, generation, vaultPath);
        _externalChangeWatcher.Renamed += (_, args) => QueueExternalChangeCheck(args.FullPath, generation, vaultPath);
        _externalChangeWatcher.Error += (_, args) => ExternalVaultWatcherError(args, generation);
    }

    private void StopExternalChangeMonitoring()
    {
        _externalChangeTimer.Stop();
        _externalChangeWatcher?.Dispose();
        _externalChangeWatcher = null;
        _externalChangePending = false;
        _knownSnapshotStamp = null;
    }

    private void ExternalVaultWatcherError(ErrorEventArgs e, int generation)
    {
        if (_isLocked || generation != _sessionGeneration) return;
        AppLogger.LogError("Vault file change monitoring stopped", e.GetException());
        Dispatcher.BeginInvoke(() =>
        {
            if (!_isLocked && generation == _sessionGeneration)
                TxtOperationStatus.Text = LocalizationManager.GetString("VaultChangeMonitoringUnavailable");
        });
    }

    private void QueueExternalChangeCheck(string path, int generation, string vaultPath)
    {
        if (_isLocked || !_ownsSession || generation != _sessionGeneration || !IsVaultFileArtifact(path, vaultPath)) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_isLocked || generation != _sessionGeneration || _externalChangePending) return;
            _externalChangeTimer.Stop();
            _externalChangeTimer.Start();
        });
    }

    private static bool IsVaultFileArtifact(string path, string vaultPath)
    {
        string full = Path.GetFullPath(path);
        string vault = Path.GetFullPath(vaultPath);
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return full.Equals(vault, comparison) || full.Equals(vault + "-wal", comparison) || full.Equals(vault + "-shm", comparison);
    }

    private async void ExternalChangeTimer_Tick(object? sender, EventArgs e)
    {
        _externalChangeTimer.Stop();
        if (_isLocked || _externalChangePending || _knownSnapshotStamp is not { Length: > 0 } known) return;
        int generation = _sessionGeneration;
        var storage = _storage;
        if (_refreshing || _entryCommandBusy || _groupCommandBusy || _isPerformingAutoType)
        {
            _externalChangeTimer.Start();
            return;
        }
        try
        {
            if (_sessionLease is { IsCurrentFileIdentity: false })
            {
                LockVault(userInitiated: false);
                await _lockCompletion;
                if (IsLoaded) TxtOperationStatus.Text = LocalizationManager.GetString("VaultFileReplaced");
                return;
            }
            string current = await storage.LoadSnapshotStampAsync();
            if (_isLocked || generation != _sessionGeneration || !ReferenceEquals(storage, _storage)) return;
            if (_sessionLease is { IsCurrentFileIdentity: false })
            {
                LockVault(userInitiated: false);
                await _lockCompletion;
                if (IsLoaded) TxtOperationStatus.Text = LocalizationManager.GetString("VaultFileReplaced");
                return;
            }
            if (current == known) return;
            _externalChangePending = true;
            TxtOperationStatus.Text = LocalizationManager.GetString("VaultChangedExternally");
            UpdateEntrySelectionCommands();
            MessageBoxResult choice = MessageBox.Show(this,
                LocalizationManager.GetString("VaultChangedConfirm") + Environment.NewLine + Environment.NewLine +
                    LocalizationManager.GetString("VaultChangedWpfChoice"),
                LocalizationManager.GetString("VaultChangedTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (_isLocked || generation != _sessionGeneration || !ReferenceEquals(storage, _storage)) return;
            if (_sessionLease is { IsCurrentFileIdentity: false })
            {
                LockVault(userInitiated: false);
                await _lockCompletion;
                if (IsLoaded) TxtOperationStatus.Text = LocalizationManager.GetString("VaultFileReplaced");
                return;
            }
            if (choice == MessageBoxResult.Yes && !_isLocked && generation == _sessionGeneration && ReferenceEquals(storage, _storage))
            {
                _externalChangePending = false;
                await RefreshDataAsync();
            }
        }
        catch (InvalidDataException error)
        {
            if (!_isLocked && generation == _sessionGeneration && ReferenceEquals(storage, _storage))
            {
                _externalChangePending = true;
                TxtOperationStatus.Text = LocalizationManager.GetString("VaultIntegrityChanged");
                UpdateEntrySelectionCommands();
                UpdateBackupStatus();
            }
            AppLogger.LogError("Could not authenticate an externally changed vault", error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            AppLogger.LogError("Could not inspect an externally changed vault", error);
            if (!_isLocked && generation == _sessionGeneration && ReferenceEquals(storage, _storage))
                TxtOperationStatus.Text = LocalizationManager.GetString("VaultChangeMonitoringUnavailable");
        }
    }
}
