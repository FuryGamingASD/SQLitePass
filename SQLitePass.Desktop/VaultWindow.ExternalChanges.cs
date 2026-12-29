using System.IO;
using Avalonia.Threading;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private readonly DispatcherTimer _externalChangeTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private FileSystemWatcher? _externalChangeWatcher;
    private bool _externalChangePending;

    private void InitializeExternalChangeMonitoring()
    {
        _externalChangeTimer.Tick += ExternalChangeTimer_Tick;
        Closed += (_, _) => StopExternalChangeMonitoring();
    }

    private void StartExternalChangeMonitoring(VaultSession session)
    {
        StopExternalChangeMonitoring();
        int generation = _sessionGeneration;
        string vaultPath = session.Storage.FilePath;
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
        _externalChangeWatcher.Changed += (_, args) => QueueExternalChangeCheck(args.FullPath, session, generation, vaultPath);
        _externalChangeWatcher.Created += (_, args) => QueueExternalChangeCheck(args.FullPath, session, generation, vaultPath);
        _externalChangeWatcher.Deleted += (_, args) => QueueExternalChangeCheck(args.FullPath, session, generation, vaultPath);
        _externalChangeWatcher.Renamed += (_, args) => QueueExternalChangeCheck(args.FullPath, session, generation, vaultPath);
        _externalChangeWatcher.Error += (_, args) => ExternalVaultWatcherError(args, session, generation);
    }

    private void StopExternalChangeMonitoring()
    {
        _externalChangeTimer.Stop();
        if (_externalChangeWatcher is not { } watcher) return;
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
        _externalChangeWatcher = null;
        _externalChangePending = false;
    }

    private void ExternalVaultWatcherError(ErrorEventArgs e, VaultSession session, int generation)
    {
        if (_closing || !ReferenceEquals(_session, session) || generation != _sessionGeneration) return;
        AppLogger.LogError("Vault file change monitoring stopped", e.GetException());
        Dispatcher.UIThread.Post(() =>
        {
            if (!_closing && ReferenceEquals(_session, session) && generation == _sessionGeneration)
                StatusText.Text = Text("VaultChangeMonitoringUnavailable");
        });
    }

    private void QueueExternalChangeCheck(string path, VaultSession session, int generation, string vaultPath)
    {
        if (_closing || !ReferenceEquals(_session, session) || generation != _sessionGeneration || !IsVaultFileArtifact(path, vaultPath)) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_closing || !ReferenceEquals(_session, session) || generation != _sessionGeneration || _externalChangePending) return;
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
        if (_closing || _session is not { } session || _externalChangePending) return;
        int generation = _sessionGeneration;
        if (_operation != null)
        {
            _externalChangeTimer.Start();
            return;
        }
        if (_shownPageStamp is not { Length: > 0 } shown) return;
        try
        {
            if (_sessionLease is { IsCurrentFileIdentity: false })
            {
                await LockVaultAsync();
                if (!_closing) StatusText.Text = Text("VaultFileReplaced");
                return;
            }
            string current = await session.Storage.LoadSnapshotStampAsync();
            if (!ReferenceEquals(_session, session) || generation != _sessionGeneration) return;
            if (_sessionLease is { IsCurrentFileIdentity: false })
            {
                await LockVaultAsync();
                if (!_closing) StatusText.Text = Text("VaultFileReplaced");
                return;
            }
            if (current == shown) return;
            _externalChangePending = true;
            UpdateControls();
            StatusText.Text = Text("VaultChangedExternally");
            bool reload = await ConfirmAsync(Text("VaultChangedTitle"), Text("VaultChangedConfirm"),
                acceptLabel: Text("ReloadVault"), cancelLabel: Text("KeepCurrentView"));
            if (!ReferenceEquals(_session, session) || generation != _sessionGeneration || _closing) return;
            if (_sessionLease is { IsCurrentFileIdentity: false })
            {
                await LockVaultAsync();
                if (!_closing) StatusText.Text = Text("VaultFileReplaced");
                return;
            }
            if (reload && ReferenceEquals(_session, session) && generation == _sessionGeneration && !_closing)
            {
                _externalChangePending = false;
                await SearchAsync();
            }
        }
        catch (InvalidDataException error)
        {
            if (!_closing && ReferenceEquals(_session, session) && generation == _sessionGeneration)
            {
                _externalChangePending = true;
                UpdateControls();
                StatusText.Text = Text("VaultIntegrityChanged");
            }
            AppLogger.LogError("Could not authenticate an externally changed vault", error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            if (!_closing && ReferenceEquals(_session, session) && generation == _sessionGeneration)
                StatusText.Text = Text("VaultChangeMonitoringUnavailable");
            AppLogger.LogError("Could not inspect an externally changed vault", error);
        }
        finally
        {
            if (!_closing && ReferenceEquals(_session, session) && generation == _sessionGeneration) UpdateControls();
        }
    }
}
