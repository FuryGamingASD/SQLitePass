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
        string? directory = Path.GetDirectoryName(session.Storage.FilePath);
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
        if (_externalChangeWatcher is not { } watcher) return;
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
        _externalChangeWatcher = null;
        _externalChangePending = false;
    }

    private void ExternalVaultFileChanged(object? sender, FileSystemEventArgs e) => QueueExternalChangeCheck(e.FullPath);
    private void ExternalVaultFileRenamed(object? sender, RenamedEventArgs e) => QueueExternalChangeCheck(e.FullPath);

    private void ExternalVaultWatcherError(object? sender, ErrorEventArgs e)
    {
        if (_closing) return;
        AppLogger.LogError("Vault file change monitoring stopped", e.GetException());
        Dispatcher.UIThread.Post(() => StatusText.Text = Text("VaultChangeMonitoringUnavailable"));
    }

    private void QueueExternalChangeCheck(string path)
    {
        var session = _session;
        if (_closing || session == null || !IsVaultFileArtifact(path, session.Storage.FilePath)) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_closing || _session == null || _externalChangePending) return;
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
        if (_closing || _session is not { } session || _externalChangePending) return;
        if (_operation != null)
        {
            _externalChangeTimer.Start();
            return;
        }
        if (_shownPageStamp is not { Length: > 0 } shown) return;
        try
        {
            string current = await session.Storage.LoadSnapshotStampAsync();
            if (!ReferenceEquals(_session, session) || current == shown) return;
            _externalChangePending = true;
            UpdateControls();
            StatusText.Text = Text("VaultChangedExternally");
            bool reload = await ConfirmAsync(Text("VaultChangedTitle"), Text("VaultChangedConfirm"));
            if (reload && ReferenceEquals(_session, session) && !_closing)
            {
                _externalChangePending = false;
                await SearchAsync();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            if (!_closing) AppLogger.LogError("Could not inspect an externally changed vault", error);
        }
        finally
        {
            if (!_closing && _session != null) UpdateControls();
        }
    }
}
