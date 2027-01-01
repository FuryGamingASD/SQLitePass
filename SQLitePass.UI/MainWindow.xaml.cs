using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using SQLitePass.BrowserIntegration.Services;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI
{
    public partial class MainWindow : Window
    {
        private static MainWindow? _desktopIntegrationOwner;
        private static readonly System.Threading.SemaphoreSlim BrowserFillPipeGate = new(1, 1);
        private static BrowserDirectFillPipeServer? _browserFillPipeServer;
        private static MainWindow? _browserFillPipeOwner;
        private SqliteStorageProvider _storage;
        private CryptoEngine _crypto;
        private VaultMetadata _metadata;

        private readonly ObservableCollection<PwGroup> _rootGroups = new();
        private readonly ObservableCollection<PwEntry> _visibleEntries = new();
        private ICollectionView _entriesView;

        private PwGroup? _selectedGroup;
        private PwEntry? _selectedEntry;

        private readonly ClipboardCoordinator _clipboardCoordinator;
        private System.Windows.Point _dragStartPoint;
        private System.Windows.Point _groupDragStartPoint;
        private PwGroup? _dragCandidateGroup;
        private EntryDragField? _dragField;
        private TreeViewDropAdorner? _dropAdorner;

        private SystemTrayCoordinator? _trayCoordinator;
        private GlobalHotkeyCoordinator? _hotkeyCoordinator;
        private InactivityLockCoordinator? _inactivityCoordinator;

        private bool _previewPasswordRevealed = false;
        private bool _showPasswordColumn = false;
        private bool _isExplicitShutdown = false;

        private bool _isLocked = false;
        private bool _isLocking = false;
        private bool _isPerformingAutoType = false;
        private readonly Converters.CustomIconImageConverter _customIconImageConverter;
        private readonly Converters.CustomIconVisibilityConverter _customIconVisibilityConverter;
        private System.Threading.CancellationTokenSource _autoTypeCancellation = new();
        private PwEntry? _pendingAutoTypeEntry;
        private int _sessionGeneration;
        private bool _unlockPromptOpen;
        private bool _browserFillCloseAfterStopPending;
        private bool _browserFillStopComplete;
        private Window? _ownedBrowserFillDialog;
        private bool _refreshing;
        private bool _refreshAgain;
        private Guid? _entryToSelectAfterRefresh;
        private CancellationTokenSource? _refreshCancellation;

        private readonly bool _ownsSession;
        private VaultFileSessionLease? _sessionLease;
        internal SqliteStorageProvider MergeStorage => _storage;
        internal CryptoEngine MergeCrypto => _crypto;
        internal Guid? MergeVaultId => _isLocked ? null : _metadata.VaultId;
        internal string MergePath => _storage.FilePath;
        public MainWindow(SqliteStorageProvider storage, CryptoEngine crypto, VaultMetadata metadata) : this(storage, crypto, metadata, true, null) { }
        internal MainWindow(SqliteStorageProvider storage, CryptoEngine crypto, VaultMetadata metadata, bool enableDesktopIntegration)
            : this(storage, crypto, metadata, enableDesktopIntegration, null) { }
        internal MainWindow(SqliteStorageProvider storage, CryptoEngine crypto, VaultMetadata metadata,
            bool enableDesktopIntegration, VaultFileSessionLease? sessionLease)
        {
            _ownsSession = enableDesktopIntegration;
            InitializeComponent();
            InitializeKeePassImportProfiles();
            _customIconImageConverter = (Converters.CustomIconImageConverter)Resources["CustomIconImageConverter"];
            _customIconVisibilityConverter = (Converters.CustomIconVisibilityConverter)Resources["CustomIconVisibilityConverter"];
            InitializeSensitiveReveals();
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _crypto = crypto ?? throw new ArgumentNullException(nameof(crypto));
            _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            _sessionLease = sessionLease;
            if (_sessionLease is { } lease)
            {
                _storage.BindSessionLease(lease);
                _storage.SessionFileReplaced += StorageSessionFileReplaced;
            }
            UpdateVaultTitle();
            _customIconImageConverter.SetCatalog(_metadata.CustomIcons);
            _customIconVisibilityConverter.SetCatalog(_metadata.CustomIcons);
            InitializeViewPreferences();

            _clipboardCoordinator = ClipboardCoordinator.Shared;

            TvGroups.ItemsSource = _rootGroups;

            _entriesView = CollectionViewSource.GetDefaultView(_visibleEntries);
            _entriesView.Filter = FilterEntry;
            DgEntries.ItemsSource = _entriesView;
            InitializeEntryBrowsing();
            InitializeExternalChangeMonitoring();

            UpdateBackupStatus();
            _storage.BackupStatusChanged += StorageBackupStatusChanged;

            if (enableDesktopIntegration)
            {
            _trayCoordinator = new SystemTrayCoordinator(
                ShowAndRestoreWindow,
                () => Dispatcher.Invoke(() => BtnPasswordGenerator_Click(this, new RoutedEventArgs())),
                () => Dispatcher.Invoke(() => BtnLock_Click(this, new RoutedEventArgs())),
                () => Dispatcher.Invoke(MenuExit_Click, this, new RoutedEventArgs())
            );

            _inactivityCoordinator = new InactivityLockCoordinator(
                () => Dispatcher.Invoke(() => LockVault(userInitiated: false)),
                () => !_isLocked && !_isLocking
            );
            }

            if (enableDesktopIntegration) Loaded += MainWindow_Loaded;
            Activated += MainWindow_Activated;
            StateChanged += MainWindow_StateChanged;
            Closing += MainWindow_Closing;
        }

        internal void ShowAndRestoreWindow()
        {
            if (_isLocked)
            {
                PromptUnlock();
                return;
            }

            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (!_ownsSession)
            {
                _isLocked = true; _sessionGeneration++; _refreshAgain = false;
                _refreshCancellation?.Cancel();
                HideRevealedSecrets(); CloseSensitiveDialogs();
                ResetEntryBrowsing();
                foreach (var entry in _visibleEntries) entry.ClearSecrets();
                _visibleEntries.Clear(); _storage.BackupStatusChanged -= StorageBackupStatusChanged;
                _storage.SessionFileReplaced -= StorageSessionFileReplaced;
                if (ReferenceEquals(_desktopIntegrationOwner, this)) ReleaseDesktopIntegrationOwnership(); return;
            }
            if (!_isExplicitShutdown)
            {
                var settings = AppSettingsManager.Load();
                if (settings.CloseToTray)
                {
                    e.Cancel = true;
                    if (settings.AutoLockOnMinimize) LockVault(userInitiated: false);
                    Hide();
                    _trayCoordinator?.ShowBalloonTip("SQLitePass", LocalizationManager.GetString("TrayStillRunning"), Hardcodet.Wpf.TaskbarNotification.BalloonIcon.Info);
                    return;
                }
            }

            if (ReferenceEquals(_browserFillPipeOwner, this) && _browserFillPipeServer != null && !_browserFillStopComplete)
            {
                e.Cancel = true;
                if (!_browserFillCloseAfterStopPending)
                {
                    _browserFillCloseAfterStopPending = true;
                    _ = CloseAfterBrowserFillPipeStopsAsync();
                }
                return;
            }

            StopExternalChangeMonitoring();
            _isLocked = true; _sessionGeneration++; _refreshAgain = false; ResetEntryBrowsing();
            HideRevealedSecrets(); CloseSensitiveDialogs();
            _autoTypeCancellation.Cancel(); _importCancellation?.Cancel(); _historyMaintenanceCancellation?.Cancel(); _refreshCancellation?.Cancel(); _entryDetailsCancellation?.Cancel(); _exportCancellation?.Cancel(); _remoteTransferCancellation?.Cancel(); FlushViewPreferences();
            _storage.BackupStatusChanged -= StorageBackupStatusChanged;
            _storage.SessionFileReplaced -= StorageSessionFileReplaced;
            foreach (var entry in _visibleEntries) entry.ClearSecrets();
            _storage.Dispose();
            _sessionLease?.Dispose(); _sessionLease = null;
            _inactivityCoordinator?.Dispose();
            if (ReferenceEquals(_desktopIntegrationOwner, this))
            {
                _clipboardCoordinator.Dispose();
                ReleaseDesktopIntegrationOwnership();
            }
            _trayCoordinator?.Dispose();
            _trayCoordinator = null;
        }

        private void UpdateVaultTitle()
        {
            string applicationTitle = LocalizationManager.GetString("AppTitle");
            Title = string.IsNullOrWhiteSpace(_metadata.VaultName)
                ? applicationTitle
                : $"{_metadata.VaultName} - {applicationTitle}";
        }

        protected override void OnClosed(EventArgs e)
        {
            _previewReveal.Dispose(); _columnReveal.Dispose();
            if (ReferenceEquals(_desktopIntegrationOwner, this)) ReleaseDesktopIntegrationOwnership();
            base.OnClosed(e);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (_isLocked && !_isLocking && !_isPerformingAutoType && !_switchingVault)
            {
                PromptUnlock();
                return;
            }
            ActivateDesktopIntegrationOwnership();
        }

        private void MainWindow_Activated(object? sender, EventArgs e) => ActivateDesktopIntegrationOwnership();

        private void ActivateDesktopIntegrationOwnership()
        {
            if (!_ownsSession || _isLocked || _isLocking || !IsLoaded) return;
            if (_desktopIntegrationOwner is { } previous && !ReferenceEquals(previous, this))
                previous.ReleaseDesktopIntegrationOwnership();
            _desktopIntegrationOwner = this;
            _clipboardCoordinator.SetStatusCallback(message =>
            {
                if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished) TxtStatusClipboard.Text = message;
            });
            _hotkeyCoordinator ??= new GlobalHotkeyCoordinator(this, (foregroundWin, winTitle) =>
            {
                Dispatcher.Invoke(() => HandleGlobalAutoType(foregroundWin, winTitle));
            }, () => TxtOperationStatus.Text = LocalizationManager.GetString("HotkeyUnavailableStatus"));
            _ = StartBrowserFillPipeServerAsync();
        }

        private void ReleaseDesktopIntegrationOwnership()
        {
            if (!ReferenceEquals(_desktopIntegrationOwner, this)) return;
            _hotkeyCoordinator?.Dispose();
            _hotkeyCoordinator = null;
            _clipboardCoordinator.SetStatusCallback(_ => { });
            _desktopIntegrationOwner = null;
            _ = StopBrowserFillPipeServerAsync(this);
        }

        private static bool IsBrowserFillOwner(MainWindow window) =>
            ReferenceEquals(_desktopIntegrationOwner, window) && !window._isLocked && !window._isLocking &&
            ReferenceEquals(_browserFillPipeOwner, window);

        private async Task StartBrowserFillPipeServerAsync()
        {
            await BrowserFillPipeGate.WaitAsync();
            try
            {
                if (!_ownsSession || _isLocked || _isLocking || !IsLoaded ||
                    !ReferenceEquals(_desktopIntegrationOwner, this)) return;
                if (ReferenceEquals(_browserFillPipeOwner, this) && _browserFillPipeServer != null) return;

                BrowserDirectFillPipeServer? previous = _browserFillPipeServer;
                _browserFillPipeServer = null;
                _browserFillPipeOwner = null;
                if (previous != null) await previous.DisposeAsync();
                if (_isLocked || _isLocking || !IsLoaded || !ReferenceEquals(_desktopIntegrationOwner, this)) return;

                _browserFillPipeServer = new BrowserDirectFillPipeServer(HandleBrowserFillRequestAsync);
                _browserFillPipeOwner = this;
            }
            finally { BrowserFillPipeGate.Release(); }
        }

        private static async Task StopBrowserFillPipeServerAsync(MainWindow owner)
        {
            await BrowserFillPipeGate.WaitAsync();
            try
            {
                if (!ReferenceEquals(_browserFillPipeOwner, owner)) return;
                BrowserDirectFillPipeServer? server = _browserFillPipeServer;
                _browserFillPipeServer = null;
                _browserFillPipeOwner = null;
                if (server != null) await server.DisposeAsync();
            }
            finally { BrowserFillPipeGate.Release(); }
        }

        private async Task CloseAfterBrowserFillPipeStopsAsync()
        {
            await StopBrowserFillPipeServerAsync(this);
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            await Dispatcher.InvokeAsync(() =>
            {
                _browserFillStopComplete = true;
                Close();
            });
        }

        private const int MaximumGlobalAutoTypeCandidates = 100;
        private sealed record AutoTypeVaultSession(MainWindow Window, SqliteStorageProvider Storage, CryptoEngine Crypto, int Generation);

        private async void HandleGlobalAutoType(IntPtr foregroundWin, string winTitle,
            AutoTypeCandidate? preselectedCandidate = null, string? vaultContext = null)
        {
            if (_isLocked || _isLocking || _isPerformingAutoType || foregroundWin == new WindowInteropHelper(this).Handle) return;
            uint foregroundProcessId = AutoTypeService.GetWindowProcessId(foregroundWin);
            if (foregroundProcessId == 0)
            {
                TxtOperationStatus.Text = LocalizationManager.GetString("AutoTypeStopped");
                return;
            }
            int generation = _sessionGeneration;
            var storage = _storage; var crypto = _crypto; var pending = _pendingAutoTypeEntry;
            _pendingAutoTypeEntry = null;
            _isPerformingAutoType = true;
            _autoTypeCancellation.Dispose(); _autoTypeCancellation = new();
            var cancellation = _autoTypeCancellation;
            AutoTypeEntryContext? confirmedContext = null;
            try
            {
                string targetProcessName = AutoTypeService.GetWindowProcessName(foregroundProcessId);
                if (preselectedCandidate == null && pending == null)
                {
                    var sources = new List<(AutoTypeVaultSession Session, string VaultLabel, AutoTypeCandidateChoices Choices)>();
                    foreach (MainWindow window in Application.Current?.Windows.OfType<MainWindow>() ?? [])
                    {
                        if (!window._ownsSession || window._isLocked || window._isLocking) continue;
                        int windowGeneration = window._sessionGeneration;
                        SqliteStorageProvider windowStorage = window._storage;
                        CryptoEngine windowCrypto = window._crypto;
                        string label = AutoTypeCandidatePresentation.Title(new AutoTypeCandidate(Guid.Empty, 1,
                            Path.GetFullPath(windowStorage.FilePath)));
                        var windowChoices = await windowStorage.FindAutoTypeChoicesAsync(windowCrypto, winTitle,
                            cancellationToken: cancellation.Token);
                        if (window._isLocked || window._isLocking || windowGeneration != window._sessionGeneration ||
                            !ReferenceEquals(windowStorage, window._storage) || !ReferenceEquals(windowCrypto, window._crypto)) continue;
                        sources.Add((new(window, windowStorage, windowCrypto, windowGeneration), label, windowChoices));
                    }
                    if (_isLocked || generation != _sessionGeneration) return;
                    if (!AutoTypeService.IsForegroundTarget(foregroundWin, winTitle, foregroundProcessId))
                    {
                        TxtOperationStatus.Text = LocalizationManager.GetString("AutoTypeStopped");
                        return;
                    }
                    AutoTypeCandidateAggregation<AutoTypeVaultSession> aggregate = AutoTypeCandidateAggregator.Combine(sources,
                        MaximumGlobalAutoTypeCandidates);
                    if (aggregate.TooMany)
                    {
                        MessageBox.Show(this, LocalizationManager.GetString("AutoTypeTooManyMatches"),
                            LocalizationManager.GetString("MenuAutoType"), MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                    IReadOnlyList<AutoTypeSessionCandidate<AutoTypeVaultSession>> globalMatches = aggregate.Candidates;
                    if (globalMatches.Count == 0)
                    {
                        MessageBox.Show(this, LocalizationManager.GetString("AutoTypeNoUniqueMatch"),
                            LocalizationManager.GetString("MenuAutoType"), MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }

                    AutoTypeSessionCandidate<AutoTypeVaultSession> selectedMatch = globalMatches[0];
                    if (globalMatches.Count > 1)
                    {
                        string FormatGlobalCandidate(AutoTypeCandidate candidate)
                        {
                            var match = globalMatches.First(item => ReferenceEquals(item.Candidate, candidate));
                            return $"{match.VaultLabel} · {AutoTypeCandidatePresentation.Label(candidate)}";
                        }
                        var picker = new AutoTypeCandidateDialog(globalMatches.Select(match => match.Candidate).ToArray(),
                            formatCandidate: FormatGlobalCandidate) { Owner = this };
                        if (picker.ShowDialog() != true || picker.Result is not { } choice || _isLocked || generation != _sessionGeneration) return;
                        AutoTypeSessionCandidate<AutoTypeVaultSession>? match = globalMatches.FirstOrDefault(item => ReferenceEquals(item.Candidate, choice));
                        if (match == null) return;
                        selectedMatch = match;
                    }

                    AutoTypeVaultSession selectedSession = selectedMatch.Session;
                    if (selectedSession.Window._isLocked || selectedSession.Window._isLocking ||
                        selectedSession.Generation != selectedSession.Window._sessionGeneration ||
                        !ReferenceEquals(selectedSession.Storage, selectedSession.Window._storage) ||
                        !ReferenceEquals(selectedSession.Crypto, selectedSession.Window._crypto))
                    {
                        TxtOperationStatus.Text = LocalizationManager.GetString("AutoTypeEntryUnavailable");
                        return;
                    }
                    if (!ReferenceEquals(selectedSession.Window, this))
                    {
                        selectedSession.Window.ShowAndRestoreWindow();
                        selectedSession.Window.HandleGlobalAutoType(foregroundWin, winTitle,
                            selectedMatch.Candidate, selectedMatch.VaultLabel);
                        return;
                    }
                    preselectedCandidate = selectedMatch.Candidate;
                    vaultContext = selectedMatch.VaultLabel;
                }

                var choices = await storage.FindAutoTypeChoicesAsync(crypto, winTitle,
                    preselectedCandidate?.Id ?? pending?.Id, preselectedCandidate?.Revision ?? pending?.Revision, cancellation.Token);
                if (_isLocked || generation != _sessionGeneration) return;
                if (preselectedCandidate == null && !AutoTypeService.IsForegroundTarget(foregroundWin, winTitle, foregroundProcessId))
                {
                    TxtOperationStatus.Text = LocalizationManager.GetString("AutoTypeStopped");
                    return;
                }
                if (choices.TooMany || choices.Candidates.Count == 0)
                {
                    MessageBox.Show(this, LocalizationManager.GetString(choices.TooMany ? "AutoTypeTooManyMatches" : "AutoTypeNoUniqueMatch"),
                        LocalizationManager.GetString("MenuAutoType"), MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                AutoTypeCandidate? selected = preselectedCandidate == null
                    ? choices.Candidates[0]
                    : choices.Candidates.FirstOrDefault(candidate => candidate.Id == preselectedCandidate.Id &&
                        candidate.Revision == preselectedCandidate.Revision);
                if (selected == null)
                {
                    TxtOperationStatus.Text = LocalizationManager.GetString("AutoTypeEntryUnavailable");
                    return;
                }
                if (choices.Candidates.Count > 1 && preselectedCandidate == null)
                {
                    var picker = new AutoTypeCandidateDialog(choices.Candidates) { Owner = this };
                    if (picker.ShowDialog() != true || picker.Result is not { } choice || _isLocked || generation != _sessionGeneration) return;
                    selected = choice;
                }
                string selectedLabel = choices.Candidates.Count > 1 ? AutoTypeCandidatePresentation.Label(selected) : AutoTypeCandidatePresentation.Title(selected);
                if (!string.IsNullOrWhiteSpace(vaultContext)) selectedLabel = $"{vaultContext} · {selectedLabel}";
                if (preselectedCandidate == null && !AutoTypeService.IsForegroundTarget(foregroundWin, winTitle, foregroundProcessId))
                {
                    TxtOperationStatus.Text = LocalizationManager.GetString("AutoTypeStopped");
                    return;
                }
                if (new AutoTypeConfirmDialog(selectedLabel, winTitle, targetProcessName) { Owner = this }.ShowDialog() != true || _isLocked || generation != _sessionGeneration) return;
                await WaitForAutoTypeTargetAsync(foregroundWin, winTitle, foregroundProcessId, generation, cancellation.Token);
                // A confirmation must not authorize credentials from a revision changed meanwhile.
                confirmedContext = await storage.LoadAutoTypeEntryContextAsync(selected.Id, selected.Revision, crypto, cancellation.Token);
                if (_isLocked || generation != _sessionGeneration) return;
                var autoTypeInput = new WindowsAutoTypeInput(allowActivation: false,
                    clipboardOwner: new WindowInteropHelper(this).Handle);
                await AutoTypeService.ExecuteAutoTypeAsync(confirmedContext, foregroundWin, 250, cancellation.Token,
                    input: autoTypeInput, expectedTitle: winTitle, expectedProcessId: foregroundProcessId,
                    pickChars: async (request, pickerToken) =>
                    {
                        var picker = new AutoTypePickCharsDialog(request) { Owner = this };
                        if (picker.ShowDialog() != true || picker.Result is not { } result) return null;
                        long started = Stopwatch.GetTimestamp();
                        while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(12))
                        {
                            pickerToken.ThrowIfCancellationRequested();
                            if (_isLocked || generation != _sessionGeneration) throw new OperationCanceledException();
                            if (AutoTypeService.IsForegroundTarget(foregroundWin, winTitle, foregroundProcessId)) return result;
                            await Task.Delay(100, pickerToken);
                        }
                        throw new TimeoutException();
                    },
                    pickField: async (request, pickerToken) =>
                    {
                        var picker = new AutoTypePickFieldDialog(request) { Owner = this };
                        if (picker.ShowDialog() != true || picker.Result is not { } result) return null;
                        long started = Stopwatch.GetTimestamp();
                        while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(12))
                        {
                            pickerToken.ThrowIfCancellationRequested();
                            if (_isLocked || generation != _sessionGeneration) throw new OperationCanceledException();
                            if (AutoTypeService.IsForegroundTarget(foregroundWin, winTitle, foregroundProcessId)) return result;
                            await Task.Delay(100, pickerToken);
                        }
                        throw new TimeoutException();
                    },
                    readClipboard: clipboardToken =>
                    {
                        clipboardToken.ThrowIfCancellationRequested();
                        try { return Task.FromResult<string?>(Clipboard.GetText()); }
                        catch (ExternalException) { return Task.FromResult<string?>(null); }
                    },
                    writeClipboard: (text, clipboardToken) =>
                    {
                        clipboardToken.ThrowIfCancellationRequested();
                        return Task.FromResult(ClipboardCoordinator.Shared.TryCopyWithAutoClear(
                            text, LocalizationManager.GetString("ClipboardText")));
                    }, encryptPassword: WindowsPasswordEncryption.EncryptAsync,
                    runCommand: (request, commandToken) => AutoTypeCommandRunner.RunAsync(request,
                        AppSettingsManager.Load().AutoTypeCommandAllowlist,
                        (commandRequest, confirmToken) =>
                        {
                            confirmToken.ThrowIfCancellationRequested();
                            bool accepted = new AutoTypeConfirmDialog(commandRequest.EntryTitle, "CMD", commandRequest.ExecutablePath)
                            { Owner = this }.ShowDialog() == true;
                            return Task.FromResult(accepted);
                        }, commandToken));
            }
            catch (OperationCanceledException)
            {
                if (!_isLocked && generation == _sessionGeneration) TxtOperationStatus.Text = LocalizationManager.GetString("AutoTypeStopped");
            }
            catch (Exception exception)
            {
                if (!_isLocked && generation == _sessionGeneration) MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("AutoTypeStopped"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                confirmedContext?.Dispose();
                _isPerformingAutoType = false;
            }
        }

        private async Task WaitForAutoTypeTargetAsync(IntPtr foregroundWin, string winTitle, uint foregroundProcessId,
            int generation, CancellationToken token)
        {
            long started = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(12))
            {
                token.ThrowIfCancellationRequested();
                if (_isLocked || _isLocking || generation != _sessionGeneration) throw new OperationCanceledException();
                if (AutoTypeService.IsForegroundTarget(foregroundWin, winTitle, foregroundProcessId))
                {
                    await Task.Delay(350, token);
                    if (AutoTypeService.IsForegroundTarget(foregroundWin, winTitle, foregroundProcessId)) return;
                }
                await Task.Delay(100, token);
            }
            throw new TimeoutException();
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            var settings = AppSettingsManager.Load();

            if (WindowState == WindowState.Minimized)
            {
                // Minimizing the vault must stop active typing even when the user has
                // disabled lock-on-minimize. The input API targets the global keyboard
                // stream, so a minimized owner is never allowed to keep typing.
                if (_isPerformingAutoType) _autoTypeCancellation.Cancel();

                if (settings.AutoLockOnMinimize)
                {
                    LockVault(userInitiated: false);
                }

                if (settings.MinimizeToTray)
                {
                    Hide();
                }
            }
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            ActivateDesktopIntegrationOwnership();
            var settings = AppSettingsManager.Load();
            Topmost = settings.AlwaysOnTop;
            WindowSecurityService.ApplyProtection(this, settings.ProtectScreenCapture);

            if (settings.ShowPasswordColumnDefault)
            {
                MenuTogglePasswords_Click(this, new RoutedEventArgs());
            }

            await RefreshDataAsync();
            StartExternalChangeMonitoring();
            await DispatchVaultOpenedTriggerAsync();

            await Task.Delay(3000);
            if (!_isLocked) await UpdateService.CheckForUpdatesAsync(silent: true);
        }

        private async Task RefreshDataAsync() => await RefreshEntryPageAsync(resetPage: true);

        private bool FilterEntry(object item) => !_isLocked && item is PwEntry;

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => ScheduleEntryQuery(debounce: true);

        private void TvGroups_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            Guid? old = _selectedGroup?.Id;
            _selectedGroup = e.NewValue as PwGroup;
            if (!_refreshing && old != _selectedGroup?.Id) ScheduleEntryQuery(debounce: false);
        }

        private void TvGroups_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F2)
            {
                if (_selectedGroup != null && !VaultOperationHandler.IsRecycleBinGroup(_selectedGroup))
                {
                    MenuRenameGroup_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
            }
        }

        private void DgEntries_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedEntry = DgEntries.SelectedItem as PwEntry;
            UpdateEntrySelectionCommands();
            UpdatePreviewPanel();
            UpdateStatusCounts();
        }

        private void DgEntries_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            int selectedCount = DgEntries.SelectedItems.Count;
            var selectedEntries = DgEntries.SelectedItems.OfType<PwEntry>().ToArray();
            bool hasSelection = selectedCount > 0;
            bool singleSelection = selectedCount == 1;
            bool inTrash = hasSelection && selectedEntries.All(IsInTrash);
            bool containsTrash = selectedEntries.Any(IsInTrash);

            CmCopyUser.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.UserName);
            CmCopyPassword.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.Password);
            CmCopyTitle.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.Title);
            CmCopyUrl.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.Url);
            CmCopyNotes.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.Notes);
            CmCopyCustomField.IsEnabled = singleSelection && !inTrash;
            CmOpenUrl.IsEnabled = singleSelection && !inTrash && !string.IsNullOrWhiteSpace(_selectedEntry?.Url);
            CmAutoType.IsEnabled = singleSelection && !inTrash && (!string.IsNullOrWhiteSpace(_selectedEntry?.UserName) || !string.IsNullOrWhiteSpace(_selectedEntry?.Password));

            CmCopyUser.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmCopyPassword.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmCopyTitle.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmCopyUrl.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmCopyNotes.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmCopyCustomField.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmOpenUrl.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmAutoType.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmSep1.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmEdit.Visibility = singleSelection ? Visibility.Visible : Visibility.Collapsed;
            CmBatchEdit.Visibility = selectedCount > 1 ? Visibility.Visible : Visibility.Collapsed;
            CmBatchEdit.IsEnabled = selectedCount > 1 && !_storage.IsReadOnly && !containsTrash;
            CmDuplicate.Visibility = singleSelection ? Visibility.Visible : Visibility.Collapsed;
            CmMoveSelectedEntries.Visibility = hasSelection && !inTrash ? Visibility.Visible : Visibility.Collapsed;
            CmMoveSelectedEntries.IsEnabled = hasSelection && !inTrash;
            CmMoveSelectedEntries.Header = LocalizationManager.GetString("MoveSelectedEntries");
            CmDelete.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            CmDelete.Header = LocalizationManager.GetString(selectedCount > 1
                ? inTrash ? "DeleteSelectedEntries" : "MoveSelectedEntriesToTrash"
                : "MenuDeleteEntry");
            CmRestore.Visibility = inTrash ? Visibility.Visible : Visibility.Collapsed;
            CmRestore.Header = LocalizationManager.GetString(selectedCount > 1 ? "RestoreSelectedEntries" : "RestoreEntry");
            CmSep2.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateEntrySelectionCommands()
        {
            bool canWrite = !_storage.IsReadOnly && !_externalChangePending;
            int count = DgEntries.SelectedItems.Count;
            var selectedEntries = DgEntries.SelectedItems.OfType<PwEntry>().ToArray();
            bool hasSelection = count > 0;
            bool singleSelection = count == 1;
            bool inTrash = hasSelection && selectedEntries.All(IsInTrash);
            bool containsTrash = selectedEntries.Any(IsInTrash);
            MenuEditEntryCommand.IsEnabled = MenuDuplicateEntryCommand.IsEnabled = BtnEditToolbar.IsEnabled = singleSelection && canWrite;
            MenuBatchEditEntries.IsEnabled = count > 1 && canWrite && !containsTrash;
            MenuBatchEditGroups.IsEnabled = canWrite && FlattenGroups(_rootGroups)
                .Any(item => !item.Group.IsRoot && !item.Group.IsRecycleBin && !item.Group.IsEntryTemplatesGroup);
            MenuDeleteEntryCommand.IsEnabled = hasSelection && canWrite;
            MenuMoveSelectedEntries.IsEnabled = hasSelection && !inTrash && canWrite;
            MenuRestoreSelectedEntries.IsEnabled = inTrash && canWrite;
            MenuDeleteEntryCommand.Header = LocalizationManager.GetString(count > 1
                ? inTrash ? "DeleteSelectedEntries" : "MoveSelectedEntriesToTrash"
                : "MenuDeleteEntry");
            MenuRestoreSelectedEntries.Header = LocalizationManager.GetString(count > 1 ? "RestoreSelectedEntries" : "RestoreEntry");
            MenuMoveSelectedEntries.Header = LocalizationManager.GetString("MoveSelectedEntries");
            BtnCopyUserToolbar.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.UserName);
            BtnCopyPasswordToolbar.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.Password);
            BtnOpenUrlToolbar.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.Url) && !inTrash;
            BtnPreviewCopyUsername.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.UserName);
            BtnPreviewReveal.IsEnabled = singleSelection && !inTrash && !string.IsNullOrEmpty(_selectedEntry?.Password);
            BtnPreviewCopyPassword.IsEnabled = singleSelection && !string.IsNullOrWhiteSpace(_selectedEntry?.Password);
            PrevUrl.IsEnabled = singleSelection && !inTrash && !string.IsNullOrWhiteSpace(_selectedEntry?.Url);
            bool canAutoType = singleSelection && !inTrash && _selectedEntry != null &&
                (!string.IsNullOrWhiteSpace(_selectedEntry.UserName) || !string.IsNullOrWhiteSpace(_selectedEntry.Password));
            BtnAutoTypeToolbar.IsEnabled = MenuAutoTypeCommand.IsEnabled = canAutoType;
        }

        private void UpdateStatusCounts()
        {
            UpdateEntryPager();
        }

        private void UpdatePreviewPanel()
        {
            _previewReveal.Hide();
            if (_selectedEntry == null)
            {
                PrevTitle.Text = PrevUserName.Text = PrevPassword.Text = PrevUrl.Text = PrevNotes.Text = PrevModified.Text = string.Empty;
                GridEntryPreview.Visibility = Visibility.Collapsed;
                return;
            }

            GridEntryPreview.Visibility = Visibility.Visible;
            PrevTitle.Text = UiText.Preview(_selectedEntry.Title);
            PrevUserName.Text = UiText.Preview(_selectedEntry.UserName, 512);
            _previewPasswordRevealed = false;
            PrevPassword.Text = new string('•', Math.Min(_selectedEntry.Password.Length, 14));

            bool scored = _selectedEntry.Password.Length <= UiText.MaximumScoredPasswordLength;
            double entropy = scored ? PasswordGenerator.EstimateQualityBits(_selectedEntry.Password) : 0;
            PrevPbQuality.Value = Math.Min(entropy, 128); PrevPbQuality.Visibility = scored ? Visibility.Visible : Visibility.Collapsed;
            PrevEntropyText.Text = scored ? LocalizationManager.GetString("QualityScore", entropy) : LocalizationManager.GetString("QualityNotEstimated");

            PrevUrl.Text = UiText.Preview(_selectedEntry.Url, 512);
            PrevModified.Text = _selectedEntry.UpdatedAt.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture);
            PrevNotes.Text = string.IsNullOrEmpty(_selectedEntry.Notes) ? LocalizationManager.GetString("NoNotes") : UiText.Preview(_selectedEntry.Notes, 16384);
        }

        private void BtnPreviewTogglePassword_Click(object sender, RoutedEventArgs e)
        {
            if (DgEntries.SelectedItems.Count != 1 || _selectedEntry == null || IsInTrash(_selectedEntry)) return;
            _previewReveal.Toggle();
        }

        private async void PrevUrl_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (DgEntries.SelectedItems.Count != 1 || _selectedEntry == null || IsInTrash(_selectedEntry)) return;
            await OpenSelectedUrlAsync();
        }

        private void DgEntries_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (DgEntries.SelectedItems.Count != 1 || _selectedEntry == null) return;

            var depObj = e.OriginalSource as DependencyObject;
            while (depObj != null && depObj is not DataGridCell && depObj is not DataGrid)
            {
                depObj = System.Windows.Media.VisualTreeHelper.GetParent(depObj);
            }

            if (depObj is DataGridCell cell)
            {
                string? header = cell.Column.SortMemberPath;
                if (string.Equals(header, "Password", StringComparison.OrdinalIgnoreCase))
                {
                    BtnCopyPassword_Click(sender, e);
                    e.Handled = true;
                    return;
                }
                else if (string.Equals(header, "UserName", StringComparison.OrdinalIgnoreCase))
                {
                    BtnCopyUsername_Click(sender, e);
                    e.Handled = true;
                    return;
                }
                else if (string.Equals(header, "URL", StringComparison.OrdinalIgnoreCase))
                {
                    BtnOpenUrl_Click(sender, e);
                    e.Handled = true;
                    return;
                }
            }

            BtnEditEntry_Click(sender, e);
        }

        private void DgEntries_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && !_isLocked && !_isLocking)
            {
                DgEntries.SelectAll();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Delete)
            {
                if (_selectedEntry != null)
                {
                    BtnDeleteEntry_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Enter && DgEntries.SelectedItems.Count == 1)
            {
                if (_selectedEntry != null)
                {
                    BtnEditEntry_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
            }
        }

        #region Drag and Drop (Entries to Groups)

        private void DgEntries_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _dragStartPoint = e.GetPosition(null);
            _dragField = null;
            var depObj = e.OriginalSource as DependencyObject;
            while (depObj != null && depObj is not DataGridCell && depObj is not DataGrid)
                depObj = System.Windows.Media.VisualTreeHelper.GetParent(depObj);
            if (depObj is DataGridCell cell)
            {
                _dragField = cell.Column.SortMemberPath?.ToUpperInvariant() switch
                {
                    "TITLE" => EntryDragField.Title,
                    "USERNAME" => EntryDragField.UserName,
                    "PASSWORD" => EntryDragField.Password,
                    "URL" => EntryDragField.Url,
                    "NOTES" => EntryDragField.Notes,
                    _ => null
                };
            }
        }

        private void DgEntries_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed && DgEntries.SelectedItems.Count == 1 && _selectedEntry != null)
            {
                System.Windows.Point currentPoint = e.GetPosition(null);
                System.Windows.Vector diff = _dragStartPoint - currentPoint;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    try
                    {
                        var data = new DataObject("SQLitePass.EntryId", _selectedEntry.Id.ToString());
                        if (_dragField is { } field && EntryFieldDrag.TryGetValue(_selectedEntry, field, _showPasswordColumn, out var value))
                        {
                            data.SetData(DataFormats.UnicodeText, value);
                            data.SetData(DataFormats.Text, value);
                            data.SetData("SQLitePass.EntryField", field.ToString());
                        }
                        DragDrop.DoDragDrop(DgEntries, data, DragDropEffects.Copy | DragDropEffects.Move);
                    }
                    finally
                    {
                        _dragField = null;
                        ClearDropAdorner();
                    }
                }
            }
        }

        private void TvGroups_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _groupDragStartPoint = e.GetPosition(null);
            _dragCandidateGroup = GetGroupByHitTest(e.GetPosition(TvGroups));
        }

        private void TvGroups_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed && _dragCandidateGroup != null)
            {
                System.Windows.Point currentPoint = e.GetPosition(null);
                System.Windows.Vector diff = _groupDragStartPoint - currentPoint;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    // Do not allow dragging the main vault root group or Cestino
                    if (_dragCandidateGroup.IsRoot)
                        return;
                    if (VaultOperationHandler.IsRecycleBinGroup(_dragCandidateGroup))
                        return;

                    try
                    {
                        DragDrop.DoDragDrop(TvGroups, new DataObject("SQLitePass.GroupId", _dragCandidateGroup.Id.ToString()), DragDropEffects.Move);
                    }
                    finally
                    {
                        _dragCandidateGroup = null;
                        ClearDropAdorner();
                    }
                }
            }
        }

        private void TvGroups_PreviewDragOver(object sender, DragEventArgs e)
        {
            var adorner = EnsureDropAdorner();

            if (ReadDraggedEntry(e) != null)
            {
                var (targetGroup, targetHeader) = GetGroupAndHeaderFromHitTest(e.GetPosition(TvGroups));

                if (targetGroup != null && targetHeader != null && targetHeader.ActualHeight > 0)
                {
                    Point p = targetHeader.TranslatePoint(new Point(0, 0), TvGroups);
                    double w = Math.Max(targetHeader.ActualWidth, TvGroups.ActualWidth - p.X - 16);
                    double h = targetHeader.ActualHeight;

                    // Highlight the target folder that will become the parent of this entry
                    adorner?.UpdateTarget(new Rect(p.X, p.Y, w, h), DropPosition.Inside);
                    e.Effects = DragDropEffects.Move;
                    e.Handled = true;
                    return;
                }
                else
                {
                    adorner?.Clear();
                    e.Effects = DragDropEffects.None;
                    e.Handled = true;
                    return;
                }
            }
            else if (ReadDraggedGroup(e) != null)
            {
                if (ReadDraggedGroup(e) is PwGroup draggedGroup)
                {
                    Point mousePt = e.GetPosition(TvGroups);
                    var (targetGroup, targetHeader) = GetGroupAndHeaderFromHitTest(mousePt);

                    if (targetGroup == null || targetHeader == null || targetHeader.ActualHeight <= 0)
                    {
                        // Hovering empty tree space -> allowed (moves to root)
                        adorner?.Clear();
                        e.Effects = DragDropEffects.Move;
                        e.Handled = true;
                        return;
                    }

                    // Cannot drop group onto itself or its descendants
                    if (targetGroup.Id == draggedGroup.Id || IsDescendantOf(targetGroup, draggedGroup))
                    {
                        adorner?.Clear();
                        e.Effects = DragDropEffects.None;
                        e.Handled = true;
                        return;
                    }

                    bool isRoot = targetGroup.IsRoot;
                    bool isTrash = VaultOperationHandler.IsRecycleBinGroup(targetGroup);

                    Point p = targetHeader.TranslatePoint(new Point(0, 0), TvGroups);
                    double w = Math.Max(targetHeader.ActualWidth, TvGroups.ActualWidth - p.X - 16);
                    double h = targetHeader.ActualHeight;
                    double relY = (mousePt.Y - p.Y) / h;

                    DropPosition pos;
                    if (relY < 0.28 && !isRoot)
                    {
                        pos = DropPosition.Before;
                    }
                    else if (relY > 0.72 && !isRoot)
                    {
                        pos = DropPosition.After;
                    }
                    else
                    {
                        pos = DropPosition.Inside;
                    }

                    // Cestino is unique and cannot have child subgroups!
                    if (pos == DropPosition.Inside && isTrash)
                    {
                        adorner?.Clear();
                        e.Effects = DragDropEffects.None;
                        e.Handled = true;
                        return;
                    }

                    adorner?.UpdateTarget(new Rect(p.X, p.Y, w, h), pos);
                    e.Effects = DragDropEffects.Move;
                    e.Handled = true;
                    return;
                }
            }

            adorner?.Clear();
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void TvGroups_DragLeave(object sender, DragEventArgs e)
        {
            // Only clear when the mouse has actually exited the TvGroups control boundaries
            var pos = e.GetPosition(TvGroups);
            if (pos.X < 0 || pos.Y < 0 || pos.X >= TvGroups.ActualWidth || pos.Y >= TvGroups.ActualHeight)
            {
                ClearDropAdorner();
            }
        }

        private async void TvGroups_Drop(object sender, DragEventArgs e)
        {
            int generation = _sessionGeneration;
            if (_isLocked || _isLocking) return;
            ClearDropAdorner();

            if (ReadDraggedEntry(e) is PwEntry draggedEntry)
            {
                var (targetGroup, _) = GetGroupAndHeaderFromHitTest(e.GetPosition(TvGroups));

                if (targetGroup != null && draggedEntry.GroupId != targetGroup.Id)
                {
                    try
                    {
                        long revision = await _storage.MoveEntryAsync(draggedEntry.Id, draggedEntry.Revision, targetGroup.Id, _crypto);
                        if (_isLocked || generation != _sessionGeneration) return;
                        draggedEntry.GroupId = targetGroup.Id; draggedEntry.Revision = revision;
                        await RefreshDataAsync();
                        if (_isLocked || generation != _sessionGeneration) return;

                        if (VaultOperationHandler.IsRecycleBinGroup(targetGroup))
                        {
                            TxtOperationStatus.Text = LocalizationManager.GetString("EntryTrashed");
                        }
                        else
                        {
                            TxtOperationStatus.Text = LocalizationManager.GetString("OperationComplete");
                        }
                        AppLogger.LogInfo("Vault organization updated.");
                    }
                    catch (Exception ex)
                    {
                        _ = RefreshDataAsync();
                    AppLogger.LogError("Drag & drop move entry failed", ex);
                        ShowGroupError(ex, generation);
                    }
                }
            }
            else if (ReadDraggedGroup(e) is PwGroup draggedGroup)
            {
                Point mousePt = e.GetPosition(TvGroups);
                var (targetGroup, targetHeader) = GetGroupAndHeaderFromHitTest(mousePt);

                // Drop onto empty area -> Move to root
                if (targetGroup == null || targetHeader == null)
                {
                    var rootParent = _rootGroups.FirstOrDefault(g => g.IsRoot);
                    if (rootParent != null && draggedGroup.ParentId != rootParent.Id && draggedGroup.Id != rootParent.Id)
                    {
                        await MoveGroupInsideAsync(draggedGroup, rootParent);
                        if (_isLocked || generation != _sessionGeneration) return;
                    }
                    return;
                }

                // Prevent dropping onto self or descendant
                if (targetGroup.Id == draggedGroup.Id || IsDescendantOf(targetGroup, draggedGroup))
                    return;

                bool isRoot = targetGroup.IsRoot;
                bool isTrash = VaultOperationHandler.IsRecycleBinGroup(targetGroup);

                double h = targetHeader.ActualHeight > 0 ? targetHeader.ActualHeight : 26;
                Point p = targetHeader.TranslatePoint(new Point(0, 0), TvGroups);
                double relY = (mousePt.Y - p.Y) / h;

                if (relY < 0.28 && !isRoot)
                {
                    // Insert BEFORE target
                    await MoveGroupRelativeAsync(draggedGroup, targetGroup, insertBefore: true);
                    if (_isLocked || generation != _sessionGeneration) return;
                }
                else if (relY > 0.72 && !isRoot)
                {
                    // Insert AFTER target
                    await MoveGroupRelativeAsync(draggedGroup, targetGroup, insertBefore: false);
                    if (_isLocked || generation != _sessionGeneration) return;
                }
                else
                {
                    // Move INSIDE target
                    if (isTrash)
                    {
                        MessageBox.Show(LocalizationManager.GetString("FolderNoChildren"), LocalizationManager.GetString("WarningTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                    await MoveGroupInsideAsync(draggedGroup, targetGroup);
                    if (_isLocked || generation != _sessionGeneration) return;
                }
            }
        }

        private static bool IsDescendantOf(PwGroup candidate, PwGroup root)
        {
            if (candidate.Id == root.Id) return true;
            foreach (var child in root.Children)
            {
                if (IsDescendantOf(candidate, child)) return true;
            }
            return false;
        }

        private ObservableCollection<PwGroup>? FindGroupParentCollection(PwGroup group)
        {
            if (_rootGroups.Contains(group))
                return _rootGroups;

            return FindInCollectionRecursive(_rootGroups, group);
        }

        private static ObservableCollection<PwGroup>? FindInCollectionRecursive(IEnumerable<PwGroup> groups, PwGroup target)
        {
            foreach (var g in groups)
            {
                if (g.Children.Contains(target))
                    return g.Children;

                var inSub = FindInCollectionRecursive(g.Children, target);
                if (inSub != null) return inSub;
            }
            return null;
        }

        private PwGroup? GetGroupByHitTest(System.Windows.Point point)
        {
            var hit = System.Windows.Media.VisualTreeHelper.HitTest(TvGroups, point);
            if (hit == null) return null;

            DependencyObject? current = hit.VisualHit;
            while (current != null && current != TvGroups)
            {
                if (current is TreeViewItem tvi && tvi.DataContext is PwGroup group)
                {
                    return group;
                }
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private TreeViewItem? GetTreeViewItemFromHitTest(System.Windows.Point point)
        {
            var hit = System.Windows.Media.VisualTreeHelper.HitTest(TvGroups, point);
            if (hit == null) return null;

            DependencyObject? current = hit.VisualHit;
            while (current != null && current != TvGroups)
            {
                if (current is TreeViewItem tvi)
                {
                    return tvi;
                }
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private (PwGroup? group, FrameworkElement? rowHeader) GetGroupAndHeaderFromHitTest(System.Windows.Point point)
        {
            var res = HitTestGroupAndHeader(point);
            if (res.group != null) return res;

            // Tolerance check for 1-3px gaps/margins between TreeView items to prevent flickering
            res = HitTestGroupAndHeader(new System.Windows.Point(point.X, Math.Max(0, point.Y - 3)));
            if (res.group != null) return res;

            res = HitTestGroupAndHeader(new System.Windows.Point(point.X, point.Y + 3));
            if (res.group != null) return res;

            return (null, null);
        }

        private (PwGroup? group, FrameworkElement? rowHeader) HitTestGroupAndHeader(System.Windows.Point point)
        {
            var hit = System.Windows.Media.VisualTreeHelper.HitTest(TvGroups, point);
            if (hit == null) return (null, null);

            DependencyObject? current = hit.VisualHit;
            FrameworkElement? foundHeader = null;

            while (current != null && current != TvGroups)
            {
                if (current is FrameworkElement fe && fe.Name == "GroupRowBorder")
                {
                    foundHeader = fe;
                }

                if (current is TreeViewItem tvi && tvi.DataContext is PwGroup group)
                {
                    if (foundHeader == null)
                    {
                        foundHeader = FindVisualChildByName<FrameworkElement>(tvi, "GroupRowBorder")
                                      ?? FindVisualChildByName<FrameworkElement>(tvi, "Bd")
                                      ?? (FrameworkElement)tvi;
                    }
                    return (group, foundHeader);
                }
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }

            return (null, null);
        }

        private static T? FindVisualChildByName<T>(DependencyObject parent, string name) where T : FrameworkElement
        {
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T fe && fe.Name == name)
                    return fe;

                var res = FindVisualChildByName<T>(child, name);
                if (res != null) return res;
            }
            return null;
        }

        private TreeViewDropAdorner? EnsureDropAdorner()
        {
            if (_dropAdorner != null) return _dropAdorner;

            var layer = System.Windows.Documents.AdornerLayer.GetAdornerLayer(TvGroups);
            if (layer != null)
            {
                _dropAdorner = new TreeViewDropAdorner(TvGroups);
                layer.Add(_dropAdorner);
            }
            return _dropAdorner;
        }

        private void ClearDropAdorner()
        {
            _dropAdorner?.Clear();
        }

        private void TvGroups_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            bool isTrash = _selectedGroup != null && VaultOperationHandler.IsRecycleBinGroup(_selectedGroup);
            bool isRoot = _selectedGroup != null && _selectedGroup.IsRoot;

            CmAddSubgroup.IsEnabled = !isTrash;
            CmRenameGroup.IsEnabled = !isTrash && !isRoot;
            CmTemplatesGroup.IsEnabled = !isTrash && !isRoot;
            CmDeleteGroup.IsEnabled = !isTrash && !isRoot;
            CmRestoreGroup.Visibility = isTrash && _selectedGroup?.Id != _metadata.RecycleBinGroupId ? Visibility.Visible : Visibility.Collapsed;
            CmMoveGroupUp.IsEnabled = !isTrash && !isRoot;
            CmMoveGroupDown.IsEnabled = !isTrash && !isRoot;
            CmMoveGroupToRoot.IsEnabled = !isTrash && !isRoot;
            CmEmptyTrash.Visibility = isTrash && _selectedGroup?.Id == _metadata.RecycleBinGroupId ? Visibility.Visible : Visibility.Collapsed;
            CmTreeSep3.Visibility = CmEmptyTrash.Visibility;
        }

        #endregion

        #region Actions

        private async void BtnDeleteEntry_Click(object sender, RoutedEventArgs e)
        {
            var selectedEntries = DgEntries.SelectedItems.OfType<PwEntry>().ToArray();
            if (selectedEntries.Length > 1)
            {
                await DeleteSelectedEntriesBatchAsync(selectedEntries);
                return;
            }
            int generation = _sessionGeneration;
            if (_isLocked || _isLocking) return;
            if (_selectedEntry == null) return;

            try
            {
                var deletedEntry = _selectedEntry;
                int index = _visibleEntries.IndexOf(deletedEntry);
                Guid? adjacent = index + 1 < _visibleEntries.Count ? _visibleEntries[index + 1].Id : index > 0 ? _visibleEntries[index - 1].Id : null;
                var (movedToTrash, permanentlyDeleted) = await VaultOperationHandler.DeleteOrTrashEntryAsync(
                    deletedEntry, _storage, _crypto, _rootGroups, this);
                if (_isLocked || generation != _sessionGeneration) return;

                if (movedToTrash || permanentlyDeleted)
                {
                    _entryToSelectAfterRefresh = adjacent;
                    DgEntries.SelectedItem = null; deletedEntry.ClearSecrets();
                    await RefreshDataAsync();
                    if (!_isLocked && generation == _sessionGeneration) TxtOperationStatus.Text = LocalizationManager.GetString(movedToTrash ? "EntryTrashed" : "EntryDeleted");
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Delete/Trash entry failed", ex);
                MessageBox.Show(SQLitePass.UI.Services.UiErrorMessages.GetText(ex), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void MenuEmptyTrash_Click(object sender, RoutedEventArgs e)
        {
            int generation = _sessionGeneration;
            if (_isLocked || _isLocking) return;
            try
            {
                int count = await VaultOperationHandler.EmptyRecycleBinAsync(_storage, _crypto, _rootGroups, this);
                if (count > 0)
                {
                    if (_isLocked || generation != _sessionGeneration) return;
                    await RefreshDataAsync();
                    if (_isLocked || generation != _sessionGeneration) return;
                    TxtOperationStatus.Text = LocalizationManager.GetString("TrashCleared", count);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Empty trash failed", ex);
                MessageBox.Show(SQLitePass.UI.Services.UiErrorMessages.GetText(ex), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnAddGroup_Click(object sender, RoutedEventArgs e)
        {
            int generation = _sessionGeneration;
            if (_isLocked || _isLocking) return;
            if (_selectedGroup != null && VaultOperationHandler.IsRecycleBinGroup(_selectedGroup))
            {
                MessageBox.Show(LocalizationManager.GetString("FolderNoChildren"), LocalizationManager.GetString("WarningTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Guid? parentId = _selectedGroup?.Id ?? _metadata.RootGroupId;
            var dlg = new GroupEditDialog(customIcons: _metadata.CustomIcons) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                string groupNotes = dlg.TakeGroupNotes();
                if (_isLocked || generation != _sessionGeneration) return;
                var newGroup = new PwGroup
                {
                    Name = dlg.GroupName,
                    ParentId = parentId,
                    Notes = groupNotes,
                    Tags = dlg.GroupTags,
                    CustomIconUuid = dlg.CustomIconUuid ?? Guid.Empty
                };

                try
                {
                    await _storage.SaveGroupAsync(newGroup, _crypto);
                    if (_isLocked || generation != _sessionGeneration) return;
                    await RefreshDataAsync();
                }
                catch (Exception ex)
                {
                    ShowGroupError(ex, generation);
                }
            }
        }

        private async void MenuRenameGroup_Click(object sender, RoutedEventArgs e)
        {
            int generation = _sessionGeneration;
            if (_isLocked || _isLocking) return;
            if (_selectedGroup == null) return;
            if (VaultOperationHandler.IsRecycleBinGroup(_selectedGroup))
            {
                MessageBox.Show(LocalizationManager.GetString("ProtectedGroup"), LocalizationManager.GetString("WarningTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var selected = _selectedGroup;
            var dlg = new GroupEditDialog(selected.Name, selected.DefaultAutoTypeSequence,
                selected.EnableAutoType, selected.EnableSearching, selected.Notes, selected.Tags, _metadata.CustomIcons,
                selected.CustomIconUuid == Guid.Empty ? null : selected.CustomIconUuid) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                string groupNotes = dlg.TakeGroupNotes();
                if (_isLocked || generation != _sessionGeneration) return;
                var draft = selected.DeepClone(); draft.Name = dlg.GroupName; draft.DefaultAutoTypeSequence = dlg.DefaultAutoTypeSequence;
                draft.Notes = groupNotes;
                draft.Tags = dlg.GroupTags;
                draft.EnableAutoType = dlg.EnableAutoType; draft.EnableSearching = dlg.EnableSearching;
                draft.CustomIconUuid = dlg.CustomIconUuid ?? Guid.Empty;
                try
                {
                    await _storage.SaveGroupAsync(draft, _crypto);
                    if (_isLocked || generation != _sessionGeneration) return;
                    await RefreshDataAsync();
                }
                catch (Exception ex)
                {
                    ShowGroupError(ex, generation);
                }
            }
        }

        private async void MenuDeleteGroup_Click(object sender, RoutedEventArgs e)
        {
            int generation = _sessionGeneration;
            if (_isLocked || _isLocking) return;
            if (_selectedGroup == null) return;

            if (_selectedGroup.IsRoot)
            {
                MessageBox.Show(LocalizationManager.GetString("ProtectedGroup"), LocalizationManager.GetString("WarningTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (VaultOperationHandler.IsRecycleBinGroup(_selectedGroup))
            {
                MessageBox.Show(LocalizationManager.GetString("ProtectedGroup"), LocalizationManager.GetString("WarningTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var selected = _selectedGroup;
            if (MessageBox.Show(LocalizationManager.GetString("FolderTrashConfirm"), LocalizationManager.GetString("MenuDeleteGroup"), MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try
                {
                    if (_isLocked || generation != _sessionGeneration) return;
                    await _storage.TrashGroupAsync(selected.Id, _crypto);
                    if (_isLocked || generation != _sessionGeneration) return;
                    await RefreshDataAsync();
                    if (_isLocked || generation != _sessionGeneration) return;
                }
                catch (Exception ex)
                {
                    ShowGroupError(ex, generation);
                }
            }
        }

        private void BtnCopyUsername_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || _isLocking || DgEntries.SelectedItems.Count != 1) return;
            if (_selectedEntry != null && !string.IsNullOrEmpty(_selectedEntry.UserName))
            {
                _clipboardCoordinator.CopyWithAutoClear(_selectedEntry.UserName, LocalizationManager.GetString("ColUserName"));
            }
        }

        private void BtnCopyPassword_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || _isLocking || DgEntries.SelectedItems.Count != 1) return;
            if (_selectedEntry != null && !string.IsNullOrEmpty(_selectedEntry.Password))
            {
                _clipboardCoordinator.CopyWithAutoClear(_selectedEntry.Password, LocalizationManager.GetString("ColPassword"));
            }
        }

        private void BtnCopyTitle_Click(object sender, RoutedEventArgs e) => CopyEntryField(_selectedEntry?.Title, "TbCopyTitle");

        private void BtnCopyUrl_Click(object sender, RoutedEventArgs e) => CopyEntryField(_selectedEntry?.Url, "TbCopyUrl");

        private void BtnCopyNotes_Click(object sender, RoutedEventArgs e) => CopyEntryField(_selectedEntry?.Notes, "TbCopyNotes");

        private void CopyEntryField(string? value, string descriptionKey)
        {
            if (_isLocked || _isLocking || DgEntries.SelectedItems.Count != 1 || string.IsNullOrEmpty(value)) return;
            _clipboardCoordinator.CopyWithAutoClear(value, LocalizationManager.GetString(descriptionKey));
        }

        private async void BtnCopyCustomField_Click(object sender, RoutedEventArgs e) =>
            await CopyCustomFieldAsync(fields =>
            {
                var dialog = new CustomFieldCopyDialog(fields) { Owner = this };
                return dialog.ShowDialog() == true ? dialog.ResultKey : null;
            }, value => _clipboardCoordinator.CopyWithAutoClear(value,
                LocalizationManager.GetString("CopyCustomFieldLabel")));

        internal async Task CopyCustomFieldAsync(Func<IReadOnlyList<EntryCustomFieldName>, string?> selectField,
            Action<string> copyValue)
        {
            ArgumentNullException.ThrowIfNull(selectField);
            ArgumentNullException.ThrowIfNull(copyValue);
            if (_isLocked || _isLocking || DgEntries.SelectedItems.Count != 1 ||
                _selectedEntry is not { } entry || IsInTrash(entry)) return;
            int generation = _sessionGeneration;
            try
            {
                IReadOnlyList<EntryCustomFieldName> fields = await _storage.LoadEntryCustomFieldNamesAsync(
                    entry.Id, _crypto, entry.Revision);
                if (_isLocked || _isLocking || generation != _sessionGeneration || _selectedEntry?.Id != entry.Id || fields.Count == 0) return;
                string? key = selectField(fields);
                if (key == null || !fields.Any(field => string.Equals(field.Key, key, StringComparison.Ordinal)) ||
                    _isLocked || _isLocking || generation != _sessionGeneration || _selectedEntry?.Id != entry.Id) return;

                using EntryCustomFieldValue selected = await _storage.LoadEntryCustomFieldValueAsync(
                    entry.Id, key, _crypto, entry.Revision);
                if (_isLocked || _isLocking || generation != _sessionGeneration || _selectedEntry?.Id != entry.Id ||
                    selected.Value.Length == 0) return;
                copyValue(selected.Value);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                if (!_isLocked && !_isLocking && generation == _sessionGeneration)
                    MessageBox.Show(this, UiErrorMessages.GetText(error), LocalizationManager.GetString("OperationFailed"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnClearClipboard_Click(object sender, RoutedEventArgs e)
        {
            if (ReferenceEquals(_desktopIntegrationOwner, this)) _clipboardCoordinator.ClearImmediately();
        }

        private async void BtnOpenUrl_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || _isLocking || DgEntries.SelectedItems.Count != 1 || _selectedEntry is { } selected && IsInTrash(selected)) return;
            await OpenSelectedUrlAsync();
        }

        private async Task OpenSelectedUrlAsync()
        {
            if (_isLocked || _isLocking || _entryCommandBusy || _selectedEntry is not { } selected || IsInTrash(selected)) return;
            _entryCommandBusy = true;
            int generation = _sessionGeneration;
            try
            {
                var resolution = await _storage.ResolveEntryUrlAsync(selected.Id, selected.Revision, _crypto,
                    schemeOverrides: AppSettingsManager.Load().UrlSchemeOverrides);
                if (_isLocked || _isLocking || generation != _sessionGeneration) return;
                EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
                    (uri, _) =>
                    {
                        var confirmation = new UrlOverrideConfirmationDialog(uri,
                            AppSettingsManager.Load().ProtectScreenCapture) { Owner = this };
                        return Task.FromResult(confirmation.ShowDialog() == true);
                    },
                    () => !_isLocked && !_isLocking && generation == _sessionGeneration &&
                        _selectedEntry is { } current && current.Id == selected.Id && current.Revision == selected.Revision,
                    (uri, _) => Task.FromResult(Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }) is not null));
                if (result == EntryUrlLaunchResult.LaunchFailed && !_isLocked && generation == _sessionGeneration)
                    MessageBox.Show(this, LocalizationManager.GetString("OperationFailed"), LocalizationManager.GetString("LblOverrideUrl"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                if (!_isLocked && generation == _sessionGeneration)
                    MessageBox.Show(this, UiErrorMessages.GetText(ex), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { _entryCommandBusy = false; }
        }

        private void BtnAutoType_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || DgEntries.SelectedItems.Count != 1 || _selectedEntry == null || !_selectedEntry.AutoTypeEnabled || IsInTrash(_selectedEntry)) return;
            if (_hotkeyCoordinator?.IsRegistered != true)
            {
                MessageBox.Show(this, LocalizationManager.GetString("HotkeyUnavailableMessage"), LocalizationManager.GetString("AutoTypeUnavailable"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _pendingAutoTypeEntry = _selectedEntry;
            MessageBox.Show(this, LocalizationManager.GetString("AutoTypePrepare"), LocalizationManager.GetString("MenuAutoType"), MessageBoxButton.OK, MessageBoxImage.Information);
            WindowState = WindowState.Minimized;
        }

        private void BtnPasswordGenerator_Click(object sender, RoutedEventArgs e)
        {
            var gen = new PasswordGeneratorDialog { Owner = this };
            gen.ShowDialog();
        }

        private async void MenuChangeMasterPassword_Click(object sender, RoutedEventArgs e)
        {
            int generation = _sessionGeneration;
            if (_isLocked || _isLocking || _remoteTransferCancellation is not null) return;
            await ChangeMasterPasswordAsync(generation, refreshAfterChange: true);
        }

        internal async Task<bool> EnforceMasterKeyChangePolicyAsync()
        {
            var state = KeePassMasterKeyChangePolicy.Evaluate(
                _metadata.KeePassMasterKeyChangeRec,
                _metadata.KeePassMasterKeyChangeForce,
                _metadata.KeePassMasterKeyChangeForceOnce,
                _metadata.KeePassMasterKeyChanged,
                DateTime.UtcNow);
            if (state == MasterKeyChangeState.Current) return true;

            bool required = state == MasterKeyChangeState.Required;
            if (!required && MessageBox.Show(this,
                    LocalizationManager.GetString("MasterKeyChangeRecommended"),
                    LocalizationManager.GetString("MasterChangeTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes)
                return true;

            bool changed = await ChangeMasterPasswordAsync(_sessionGeneration, refreshAfterChange: false);
            if (!changed && required)
                MessageBox.Show(this, LocalizationManager.GetString("MasterKeyChangeRequired"),
                    LocalizationManager.GetString("MasterChangeTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return !required || changed;
        }

        internal async Task DiscardSessionAfterRequiredKeyChangeAsync()
        {
            StopExternalChangeMonitoring();
            _isLocked = true;
            _isLocking = true;
            _sessionGeneration++;
            ResetEntryBrowsing();
            HideRevealedSecrets();
            CloseSensitiveDialogs();
            foreach (var entry in _visibleEntries) entry.ClearSecrets();
            foreach (var group in _rootGroups) group.ClearNotes();
            foreach (var icon in _metadata.CustomIcons) icon.Clear();
            _metadata.CustomIcons.Clear();
            _visibleEntries.Clear();
            _rootGroups.Clear();
            _storage.BackupStatusChanged -= StorageBackupStatusChanged;
            _storage.SessionFileReplaced -= StorageSessionFileReplaced;
            try
            {
                await StopBrowserFillPipeServerAsync(this);
                await _storage.CloseAsync();
            }
            finally
            {
                _storage.Dispose();
                _crypto.Dispose();
                _sessionLease?.Dispose(); _sessionLease = null;
                _isLocking = false;
            }
        }

        internal void CloseAfterRequiredKeyChangeFailure()
        {
            _isExplicitShutdown = true;
            Close();
        }

        private async Task<bool> ChangeMasterPasswordAsync(int generation, bool refreshAfterChange)
        {
            if (_isLocked || _isLocking || _remoteTransferCancellation is not null) return false;
            var dlg = new ChangeMasterPasswordDialog(_crypto, _metadata) { Owner = this };
            if (dlg.ShowDialog() == true && dlg.NewCrypto != null)
            {
                try
                {
                    var oldCrypto = _crypto;
                    var newCrypto = dlg.NewCrypto;

                    await _storage.ChangeMasterKeyAsync(
                        oldCrypto,
                        newCrypto,
                        dlg.NewSaltBase64,
                        dlg.SelectedKdfParameters.Iterations,
                        dlg.SelectedKdfParameters.MemoryKb,
                        dlg.SelectedKdfParameters.Parallelism,
                        dlg.EncryptUsernameUrl,
                        dlg.UsesKeyFile
                    );

                    if (_isLocked || generation != _sessionGeneration)
                    {
                        newCrypto.Dispose();
                        return false;
                    }

                    // Update memory state
                    if (_isLocked) { newCrypto.Dispose(); return false; }
                    _crypto = newCrypto;
                    _metadata = await _storage.LoadVaultMetadataAsync() ?? throw new InvalidDataException("Header mancante dopo il cambio chiave.");
                    _metadata.DefaultUserName = await _storage.LoadDefaultUserNameAsync();
                    oldCrypto.Dispose();

                    // Refresh in-memory data
                    if (refreshAfterChange) await RefreshDataAsync();
                    if (_isLocked || generation != _sessionGeneration) return false;

                    MessageBox.Show(this, LocalizationManager.GetString("CredentialChanged"), LocalizationManager.GetString("MasterChangeTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                    return true;
                }
                catch (Exception ex)
                {
                    if (!ReferenceEquals(_crypto, dlg.NewCrypto)) dlg.NewCrypto.Dispose();
                    AppLogger.LogError("Failed to change master password", ex);
                    ShowGroupError(ex, generation);
                    return false;
                }
            }
            return false;
        }

        private async void MenuSettings_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || _isLocking) return;
            int generation = _sessionGeneration; var storage = _storage;
            var dlg = new SettingsDialog { Owner = this };
            if (dlg.ShowDialog() == true && !_isLocked && generation == _sessionGeneration)
            {
                var settings = AppSettingsManager.Load();
                Topmost = settings.AlwaysOnTop;
                foreach (Window window in Application.Current.Windows) WindowSecurityService.ApplyProtection(window, settings.ProtectScreenCapture);
                await storage.ConfigureBackupAsync(settings.EnableDualFileBackup, settings.SecondaryBackupDir);
                if (_isLocked || generation != _sessionGeneration) return;
                UpdateBackupStatus();
            }
        }

        private async void MenuVaultDefaults_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || _isLocking) return;
            int generation = _sessionGeneration;
            try
            {
                using var settingsSnapshot = await _storage.LoadVaultDefaultsSnapshotAsync(_crypto);
                if (_isLocked || generation != _sessionGeneration) return;
                var dialog = new VaultDefaultsDialog(settingsSnapshot.DefaultUserName, settingsSnapshot.RootGroup,
                    settingsSnapshot.HistoryMaxItems, settingsSnapshot.HistoryMaxSize,
                    settingsSnapshot.Description, settingsSnapshot.DatabaseName, settingsSnapshot.UseKeePassHistorySize,
                    settingsSnapshot.MasterKeyChangeRec, settingsSnapshot.MasterKeyChangeForce,
                    settingsSnapshot.MasterKeyChangeForceOnce, settingsSnapshot.MaintenanceHistoryDays,
                    settingsSnapshot.DatabaseColor, settingsSnapshot.MemoryProtection) { Owner = this };
                if (dialog.ShowDialog() != true || _isLocked || generation != _sessionGeneration) return;
                await _storage.SaveVaultDefaultsAsync(dialog.DefaultUserName,
                    dialog.RootDraft ?? throw new InvalidOperationException("Impostazioni predefinite mancanti."), _crypto,
                    historyMaxItems: dialog.HistoryMaxItems, historyMaxSize: dialog.HistoryMaxSize,
                    description: dialog.DatabaseDescription, vaultName: dialog.DatabaseName,
                    masterKeyChangeRec: dialog.MasterKeyChangeRec,
                    masterKeyChangeForce: dialog.MasterKeyChangeForce,
                    masterKeyChangeForceOnce: dialog.MasterKeyChangeForceOnce,
                    maintenanceHistoryDays: dialog.KeePassMaintenanceHistoryDays,
                    databaseColor: dialog.KeePassDatabaseColor,
                    memoryProtection: dialog.KeePassMemoryProtection,
                    expectedSnapshotStamp: settingsSnapshot.SnapshotStamp);
                if (_isLocked || generation != _sessionGeneration) return;
                _metadata.DefaultUserName = dialog.DefaultUserName;
                _metadata.Description = dialog.DatabaseDescription;
                _metadata.VaultName = dialog.DatabaseName;
                UpdateVaultTitle();
                _metadata.HistoryMaxItems = VaultMetadata.NormalizeHistoryMaxItems(dialog.HistoryMaxItems);
                _metadata.HistoryMaxSize = VaultMetadata.NormalizeHistoryMaxSize(dialog.HistoryMaxSize);
                _metadata.KeePassMasterKeyChangeRec = dialog.MasterKeyChangeRec < 0 ? null : dialog.MasterKeyChangeRec;
                _metadata.KeePassMasterKeyChangeForce = dialog.MasterKeyChangeForce < 0 ? null : dialog.MasterKeyChangeForce;
                _metadata.KeePassMasterKeyChangeForceOnce = dialog.MasterKeyChangeForceOnce;
                _metadata.KeePassMaintenanceHistoryDays = dialog.KeePassMaintenanceHistoryDays;
                _metadata.KeePassDatabaseColor = string.IsNullOrEmpty(dialog.KeePassDatabaseColor) ? null : dialog.KeePassDatabaseColor;
                _metadata.KeePassMemoryProtection = dialog.KeePassMemoryProtection;
                if (_metadata.KeePassMasterKeyChanged == null &&
                    (dialog.MasterKeyChangeRec >= 0 || dialog.MasterKeyChangeForce >= 0 || dialog.MasterKeyChangeForceOnce))
                    _metadata.KeePassMasterKeyChanged = DateTime.UtcNow;
                await RefreshDataAsync();
                if (_isLocked || generation != _sessionGeneration) return;
                TxtOperationStatus.Text = LocalizationManager.GetString("VaultDefaultsSaved");
            }
            catch (Exception error)
            {
                AppLogger.LogError("Could not save vault defaults", error);
                ShowGroupError(error, generation);
            }
        }

        private void BtnLock_Click(object sender, RoutedEventArgs e)
        {
            LockVault(userInitiated: true);
        }

        private Task _lockCompletion = Task.CompletedTask;
        private void LockVault(bool userInitiated)
        {
            if (_isLocked || _isLocking) return;
            _lockCompletion = LockVaultAsync(userInitiated);
        }

        internal async Task LockForApplicationAsync()
        {
            LockVault(userInitiated: false);
            await _lockCompletion;
        }

        internal static async Task LockVaultSessionsAsync(IEnumerable<MainWindow> windows)
        {
            foreach (MainWindow window in windows.ToArray()) await window.LockForApplicationAsync();
        }

        private async Task LockVaultAsync(bool userInitiated)
        {
            if (_isLocked || _isLocking) return;
            StopExternalChangeMonitoring();
            _isLocking = true; _isLocked = true; _sessionGeneration++; ResetEntryBrowsing();
            CancelPendingTriggerDispatch();
            Title = LocalizationManager.GetString("AppTitle");
            HideRevealedSecrets();
            _autoTypeCancellation.Cancel(); _importCancellation?.Cancel(); _historyMaintenanceCancellation?.Cancel(); _refreshCancellation?.Cancel(); _entryDetailsCancellation?.Cancel(); _exportCancellation?.Cancel(); _remoteTransferCancellation?.Cancel();
            _pendingAutoTypeEntry = null; _entryToSelectAfterRefresh = null; _refreshAgain = false;
            try
            {
                CloseSensitiveDialogs();
                foreach (var entry in _visibleEntries) entry.ClearSecrets();
                foreach (var group in _rootGroups) group.ClearNotes();
                _visibleEntries.Clear(); _rootGroups.Clear(); _selectedEntry = null; _selectedGroup = null;
                _dragCandidateGroup = null; ClearDropAdorner();
                UpdatePreviewPanel(); TxtSearch.Clear();
                if (ReferenceEquals(_desktopIntegrationOwner, this)) _clipboardCoordinator.ClearImmediately();
                TxtStatusClipboard.Text = TxtOperationStatus.Text = string.Empty;
                _showPasswordColumn = false;
                ColPassword.Binding = new Binding("Password") { Converter = (IValueConverter)Resources["PasswordMaskConverter"] };
                SetVaultSurfaceEnabled(false);
                LockedOverlay.IsEnabled = false;
                _storage.BackupStatusChanged -= StorageBackupStatusChanged;
                _storage.SessionFileReplaced -= StorageSessionFileReplaced;
                FlushViewPreferences();
                await StopBrowserFillPipeServerAsync(this);
                await _storage.CloseAsync();
                _sessionLease?.Dispose(); _sessionLease = null;
                ReleaseDesktopIntegrationOwnership();
            }
            finally { _isLocking = false; LockedOverlay.IsEnabled = true; }
            if (userInitiated) PromptUnlock();
        }

        private async void PromptUnlock(string? previousVaultPath = null)
        {
            if (!_isLocked || _isLocking || _unlockPromptOpen) return;
            _unlockPromptOpen = true;
            var login = new LoginWindow(previousVaultPath);
            if (IsVisible && WindowState != WindowState.Minimized)
            {
                login.Owner = this;
            }

            bool? result;
            try { result = login.ShowDialog(); }
            finally { _unlockPromptOpen = false; }
            if (result == true && login.AuthenticatedCrypto != null && login.StorageProvider != null && login.Metadata != null)
            {
                var previousCrypto = _crypto;
                _storage = login.StorageProvider;
                _crypto = login.AuthenticatedCrypto;
                _metadata = login.Metadata;
                _triggerSessionId = Guid.NewGuid();
                int unlockedGeneration = _sessionGeneration;
                _sessionLease = login.TakeSessionLease();
                if (_sessionLease is { } lease)
                {
                    _storage.BindSessionLease(lease);
                    _storage.SessionFileReplaced += StorageSessionFileReplaced;
                }
                if (!ReferenceEquals(previousCrypto, _crypto)) previousCrypto.Dispose();
                _isLocked = false;
                if (!await EnforceMasterKeyChangePolicyAsync())
                {
                    await DiscardSessionAfterRequiredKeyChangeAsync();
                    var lockedSettings = AppSettingsManager.Load();
                    if (lockedSettings.MinimizeToTray) Hide();
                    else WindowState = WindowState.Minimized;
                    return;
                }
                if (_viewPreferencesClosing)
                {
                    _viewPreferencesClosing = false;
                    _entryColumnWidthsLoaded = false;
                    _entryColumnWidths = [200, 160, 140, 210, 300, 135];
                    LoadEntryColumnWidths(null, new RoutedEventArgs());
                }
                StartExternalChangeMonitoring();
                UpdateVaultTitle();
                SetVaultSurfaceEnabled(true);
                UpdateBackupStatus();
            _storage.BackupStatusChanged += StorageBackupStatusChanged;

                Show();
                WindowState = WindowState.Normal;
                Activate();
                ActivateDesktopIntegrationOwnership();
                await RefreshDataAsync();
                if (!_isLocked && unlockedGeneration == _sessionGeneration) await DispatchVaultOpenedTriggerAsync();
            }
            else
            {
                // User cancelled or closed the unlock dialog: stay safely locked in tray or minimized
                var settings = AppSettingsManager.Load();
                if (settings.MinimizeToTray)
                {
                    Hide();
                }
                else
                {
                    WindowState = WindowState.Minimized;
                }
            }
        }

        private void MenuTogglePasswords_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || _isLocking) return;
            _columnReveal.Toggle();
        }

        private async void MenuRefresh_Click(object sender, RoutedEventArgs e)
        {
            if (_isLocked || _isLocking) return;
            await RefreshDataAsync();
        }

        private void MenuToggleTheme_Click(object sender, RoutedEventArgs e)
        {
            try { var settings = AppSettingsManager.Update(s => s.DarkMode = !s.DarkMode); ThemeManager.ApplyTheme(settings.DarkMode); }
            catch (IOException ex) { MessageBox.Show(this, SQLitePass.UI.Services.UiErrorMessages.GetText(ex), LocalizationManager.GetString("ThemeSaveFailed"), MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private async void MenuCheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            await UpdateService.CheckForUpdatesAsync(silent: false, beforeRestart: async () => { LockVault(userInitiated: false); await _lockCompletion; });
        }

        private void MenuAbout_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(this, LocalizationManager.GetString("AboutText", System.Reflection.Assembly.GetExecutingAssembly().GetName().Version!), LocalizationManager.GetString("AppTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            _isExplicitShutdown = true;
            Close();
            System.Windows.Application.Current.Shutdown();
        }

        internal void ExitForUpdateOrUninstall() =>
            MenuExit_Click(this, new RoutedEventArgs());

        #endregion
    }
}
