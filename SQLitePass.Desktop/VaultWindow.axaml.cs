using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.Media.Imaging;
using Microsoft.Data.Sqlite;
using SQLitePass.BrowserIntegration.Services;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;
using SQLitePass.UI.Controls;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

internal sealed class EntryRow(Guid id, long revision, string title, string userName, bool hasPassword,
    string url, string notes, string updated, Bitmap? customIconImage = null) : INotifyPropertyChanged
{
    private string _title = title;
    private string _userName = userName;
    private string _url = url;
    private string _notes = notes;
    private string? _revealedPassword;

    public Guid Id { get; } = id;
    public long Revision { get; } = revision;
    public string Title => _title;
    public string UserName => _userName;
    public bool HasPassword { get; } = hasPassword;
    public string Url => _url;
    public string Notes => _notes;
    public string Updated { get; } = updated;
    public Bitmap? CustomIconImage { get; private set; } = customIconImage;
    public bool HasCustomIcon => CustomIconImage != null;
    public bool ShowFallbackIcon => !HasCustomIcon;
    internal void ClearCustomIconImage()
    {
        CustomIconImage?.Dispose();
        CustomIconImage = null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public AppIconKind Icon => AppIconLabels.Entry(Title);
    public string PasswordMask => HasPassword ? "••••••••" : "";
    public string DisplayPassword => _revealedPassword ?? PasswordMask;

    internal bool TryGetRevealedPassword(out string password)
    {
        password = _revealedPassword ?? string.Empty;
        return password.Length > 0;
    }

    internal void ClearRevealedPassword() => SetRevealedPassword(null);

    public void SetRevealedPassword(string? password)
    {
        if (_revealedPassword == password) return;
        _revealedPassword = password;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayPassword)));
    }

    internal void ClearSensitiveValues()
    {
        CustomIconImage?.Dispose();
        CustomIconImage = null;
        _title = _userName = _url = _notes = string.Empty;
        _revealedPassword = null;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UserName)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Url)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Notes)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayPassword)));
    }
}
internal sealed class GroupChoice(PwGroup? folder, string name)
{
    public PwGroup? Folder { get; } = folder;
    public string Name { get; } = name;
    public Guid? Id => Folder?.Id;
    public bool IsRecycleBin => Folder?.IsRecycleBin == true;
    public string Caption => Folder?.IsEntryTemplatesGroup == true ? "★ " + Folder.Name : Folder?.Name ?? Name;
    public AppIconKind Icon => IsRecycleBin ? AppIconKind.Trash :
        Folder?.IsRoot == true ? AppIconKind.Shield : AppIconLabels.Group(Caption);
    public Bitmap? CustomIconImage { get; internal set; }
    public bool HasCustomIcon => CustomIconImage != null;
    public bool ShowFallbackIcon => !HasCustomIcon;
    internal void ClearCustomIconImage()
    {
        CustomIconImage?.Dispose();
        CustomIconImage = null;
    }
    public IReadOnlyList<GroupChoice> Children { get; set; } = [];
    public Action<Guid, bool>? ExpansionChanged { get; set; }
    private bool _expanded;

    public bool Expanded
    {
        get => _expanded;
        set
        {
            if (_expanded == value) return;
            _expanded = value;
            if (Id is { } id) ExpansionChanged?.Invoke(id, value);
        }
    }

    public override string ToString() => Name;
}

public sealed partial class VaultWindow : Window
{
    private const int MaximumBatchSelection = 100_000;
    private static readonly FilePickerFileType VaultFileType = new("SQLitePass") { Patterns = ["*.kpd", "*.db"] };
    private static readonly SemaphoreSlim BrowserPipeGate = new(1, 1);
    private static BrowserDirectFillPipeServer? SharedBrowserFillPipeServer;
    private static VaultWindow? SharedBrowserFillPipeOwner;
    private static VaultWindow? AutoTypeHotkeyOwner;
    private AppSettings _settings;
    private readonly string _language;
    private readonly DispatcherTimer _idleTimer;
    private readonly IDesktopSession? _desktopSession;
    private readonly Func<IReadOnlyList<PasswordGeneratorProfile>> _loadPasswordGeneratorProfiles;
    private VaultSession? _session;
    private VaultFileSessionLease? _sessionLease;
    private int _sessionGeneration;
    private Guid _triggerSessionId;
    private CancellationTokenSource? _triggerDispatchCancellation;
    private CancellationTokenSource? _operation;
    private TaskCompletionSource? _operationFinished;
    private Window? _ownedDialog;
    private EntryPageQuery _query = new();
    private string? _shownPageStamp;
    private EntryPageCursor? _previous;
    private EntryPageCursor? _next;
    private readonly Dictionary<Guid, long> _batchSelection = [];
    private EntryPageQuery? _selectionQuery;
    private string? _selectionSnapshotStamp;
    private bool _restoringEntrySelection;
    private bool _closing;
    private bool _permitClose;
    private bool _minimized;
    private bool _systemLocked;
    private bool _canCancelOperation;
    private readonly MachinePolicyState _machinePolicy;
    private long _lastInput = Stopwatch.GetTimestamp();

    internal VaultSession? CurrentSession => _session;
    internal string MergeText(string key) => Text(key);

    public VaultWindow() : this(new AppSettings()) { }

    public VaultWindow(AppSettings settings, bool useNativeSession = false) : this(settings, useNativeSession, null, null, null) { }

    internal VaultWindow(AppSettings settings, bool useNativeSession, SessionClipboard? clipboard,
        MachinePolicyState? machinePolicy = null,
        Func<IReadOnlyList<PasswordGeneratorProfile>>? loadPasswordGeneratorProfiles = null)
    {
        _clipboard = clipboard;
        _machinePolicy = machinePolicy ?? MachinePolicyState.Unmanaged;
        _loadPasswordGeneratorProfiles = loadPasswordGeneratorProfiles ?? AppSettingsManager.GetPasswordGeneratorProfiles;
        _settings = settings;
        _language = TranslationCatalog.ResolveLanguage(settings.Language, CultureInfo.CurrentUICulture);
        InitializeComponent();
        Topmost = settings.AlwaysOnTop;

        VaultPathLabel.Text = Text("LoginDatabaseFile");
        WebDavOpenVault.Content = Text("WebDavVaultTransfer");
        VaultPath.Text = settings.LastOpenedVaultPath ?? settings.RecentVaults.FirstOrDefault();
        BrowseVault.Content = BrowseKeyFile.Content = Text("Browse");
        PasswordLabel.Text = Text("LoginMasterPassword");
        KeyFileLabel.Text = Text("LoginUseKeyFile");
        Unlock.Content = Text("LoginUnlock");
        NewVault.Content = Text("LoginNewVault");
        ImportKdbxLabel.Text = Text("KdbxImportAction");
        RestoreBackupLabel.Text = Text("LoginRestoreBackup");
        LoginGeneratorLabel.Text = Text("GeneratorTitle");
        LoginCheckUpdatesLabel.Text = Text("MenuCheckUpdates").Replace("_", "", StringComparison.Ordinal);
        SearchBox.PlaceholderText = Text("SearchPlaceholder");
        InitializeBrowseOptions();
        SetVaultCommandLabels();
        InitializeWorkspace(useNativeSession);
        InitializeExternalChangeMonitoring();
        Avalonia.Automation.AutomationProperties.SetName(Entries, Text("EntriesList"));
        Avalonia.Automation.AutomationProperties.SetName(Groups, Text("FoldersAndGroups"));
        PreviousPage.Content = Text("PreviousEntryPage");
        NextPage.Content = Text("NextEntryPage");
        ClearEntrySelection.Content = Text("ClearEntrySelection");
        ClearEntrySelection.IsVisible = SelectionCount.IsVisible = false;
        CancelOperation.Content = Text("Cancel");
        if (useNativeSession) _desktopSession = DesktopSession.Create(OnSystemLockStateChanged);
        ProtectDialog(this);
        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _idleTimer.Tick += IdleTimer_Tick;
        Opened += (_, _) => MasterPassword.Focus();
        Opened += (_, _) => Dispatcher.UIThread.Post(RefreshWindowsTaskbarIcon, DispatcherPriority.Background);
        Opened += (_, _) => _idleTimer.Start();
        if (useNativeSession) Opened += (_, _) =>
        {
            if (_nativeIntegrationsStarted) return;
            _nativeIntegrationsStarted = true;
            InitializeClipboard();
            InitializeTray();
            InitializeAutoType();
        };
        if (!_machinePolicy.IsValid)
        {
            StatusText.Text = Text("MachinePolicyInvalid");
            Unlock.IsEnabled = NewVault.IsEnabled = RestoreBackup.IsEnabled = WebDavOpenVault.IsEnabled = false;
        }
        Closed += (_, _) =>
        {
            _idleTimer.Stop();
            _ = ReleaseDesktopIntegrationOwnershipAsync();
            _desktopSession?.Dispose();
            _clipboard?.Dispose();
            _tray?.Dispose();
        };
        Activated += (_, _) => OnVaultWindowActivated();
    }

    internal void ProtectDialog(Window window)
    {
        _desktopSession?.Protect(window, _settings.ProtectScreenCapture);
        window.AddHandler(KeyDownEvent, (_, _) => ResetIdleTime(), RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(PointerPressedEvent, (_, _) => ResetIdleTime(), RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(PointerWheelChangedEvent, (_, _) => ResetIdleTime(), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void ResetIdleTime() => _lastInput = Stopwatch.GetTimestamp();

    private async void IdleTimer_Tick(object? sender, EventArgs e) => await CheckDesktopIdleAsync(Stopwatch.GetElapsedTime(_lastInput));

    internal async Task CheckDesktopIdleAsync(TimeSpan elapsed)
    {
        if (_closing || _systemLocked) return;
        bool minimized = WindowState == WindowState.Minimized;
        bool justMinimized = minimized && !_minimized;
        bool lockOnMinimize = justMinimized && _machinePolicy.LockOnMinimize(_settings.AutoLockOnMinimize);
        _minimized = minimized;
        int effectiveMinutes = _machinePolicy.EffectiveAutoLockMinutes(_settings.AutoLockMinutes);
        bool idle = effectiveMinutes > 0 && elapsed >= TimeSpan.FromMinutes(effectiveMinutes);
        if ((idle || lockOnMinimize) && (_session != null || _operation != null)) await LockVaultAsync();
        if (justMinimized && _settings.MinimizeToTray && WindowState == WindowState.Minimized) HideInTray();
    }

    private void OnSystemLockStateChanged(bool locked) => Dispatcher.UIThread.Post(async () =>
        await ApplySystemLockStateAsync(locked));

    internal async Task ApplySystemLockStateAsync(bool locked)
    {
        if (_closing) return;
        _systemLocked = locked;
        if (locked) StopAutoType();
        if (locked && (_session == null || _machinePolicy.LockOnSessionLock(_settings.AutoLockOnWindowsLock))) await LockVaultAsync();
        if (!locked) ResetIdleTime();
        UpdateControls();
    }

    private string Text(string key, params object[] args) => TranslationCatalog.Format(_language, key, CultureInfo.CurrentCulture, args);

    private void UpdateVaultPresentation(string vaultName)
    {
        string applicationTitle = Text("AppTitle");
        string displayName = string.IsNullOrWhiteSpace(vaultName) ? applicationTitle : vaultName;
        WorkspaceTitle.Text = displayName;
        Title = displayName.Equals(applicationTitle, StringComparison.Ordinal)
            ? applicationTitle
            : $"{displayName} - {applicationTitle}";
    }

    private async void BrowseVault_Click(object? sender, RoutedEventArgs e) => await PickFileAsync(VaultPath, [VaultFileType]);
    private async void BrowseKeyFile_Click(object? sender, RoutedEventArgs e) => await PickFileAsync(KeyFilePath, [FilePickerFileTypes.All]);

    private Task PickFileAsync(TextBox target, IReadOnlyList<FilePickerFileType> filters) => RunOperationAsync(async token =>
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = filters });
        token.ThrowIfCancellationRequested();
        if (files.Count != 0) target.Text = RequireLocalFile(files[0]);
    });

    private static string RequireLocalFile(IStorageFile file) => file.TryGetLocalPath()
        ?? throw new ArgumentException("A local file is required.");

    private async void Unlock_Click(object? sender, RoutedEventArgs e) => await OpenVaultAsync();

    private void OpenAnotherVaultWindow_Click(object? sender, RoutedEventArgs e)
    {
        if (Avalonia.Application.Current is App app) app.OpenAdditionalVaultWindow();
    }

    private async void MergeVaultCopies_Click(object? sender, RoutedEventArgs e)
    {
        if (_session is null || Avalonia.Application.Current is not App app) return;
        VaultWindow[] sameVault = app.GetOpenVaultWindows()
            .Where(window => window.CurrentSession?.Metadata.VaultId == _session.Metadata.VaultId).ToArray();
        if (sameVault.Length < 3)
        {
            StatusText.Text = Text("VaultMergeNeedThreeOpen");
            return;
        }

        var dialog = new VaultMergeDialog(this, sameVault, MergeText);
        bool? merged = await dialog.ShowDialog<bool>(this);
        if (merged == true && _session is { } session)
            await RunOperationAsync(token => LoadPageAsync(session, _query, null, token));
    }

    internal static async Task LockVaultSessionsAsync(IEnumerable<VaultWindow> windows)
    {
        foreach (VaultWindow window in windows.ToArray()) await window.LockVaultAsync();
    }

    internal Task OpenVaultAsync() => RunOperationAsync(async token =>
    {
        if (!_machinePolicy.CanOpenVault)
        {
            StatusText.Text = Text("MachinePolicyInvalid");
            return;
        }
        string path = VaultPath.Text?.Trim() ?? "";
        if (!File.Exists(path))
        {
            StatusText.Text = Text("SelectExistingVault");
            return;
        }

        using var master = await ReadCredentialAsync(token);
        await OpenVaultPathAsync(path, master, token);
    });

    private async Task OpenVaultPathAsync(string path, MasterKey master, CancellationToken token)
    {
        if (!File.Exists(path))
        {
            StatusText.Text = Text("SelectExistingVault");
            return;
        }
        VaultFileSessionLease? lease = VaultFileSessionLease.Acquire(path);
        try
        {
            var session = await VaultSession.OpenAsync(path, master, _settings,
                () => ConfirmAsync(Text("UpgradeFormatTitle"), Text("UpgradeFormatConfirm")), token);
            if (session != null)
            {
                _sessionLease = lease;
                lease = null;
                VaultPath.Text = path;
                await PresentSessionAsync(session, token);
            }
        }
        finally { lease?.Dispose(); }
    }

    private async void NewVault_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (!_machinePolicy.CanOpenVault)
        {
            StatusText.Text = Text("MachinePolicyInvalid");
            return;
        }
        string password = MasterPassword.Text ?? "";
        if (password.Length != 0 && !await ConfirmAsync(Text("ConfirmNewVaultTitle"), Text("ConfirmMasterPassword"), password)) return;
        token.ThrowIfCancellationRequested();
        using var master = await ReadCredentialAsync(token);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "PasswordVault.kpd",
            DefaultExtension = "kpd",
            FileTypeChoices = [new FilePickerFileType("SQLitePass") { Patterns = ["*.kpd"] }]
        });
        token.ThrowIfCancellationRequested();
        if (file == null) return;
        string path = RequireLocalFile(file);
        var kdfDialog = new KdfSettingsWindow(master, Text);
        if (!await ShowOwnedAsync(kdfDialog)) return;
        token.ThrowIfCancellationRequested();
        VaultFileSessionLease? lease = VaultFileSessionLease.Acquire(path);
        try
        {
            var session = await VaultSession.CreateAsync(path, master, _settings, Text("DefaultGeneralGroup"),
                Text("RecycleBin"), token, kdfDialog.Parameters);
            lease.RefreshPhysicalIdentity();
            _sessionLease = lease;
            lease = null;
            VaultPath.Text = path;
            await PresentSessionAsync(session, token);
        }
        finally { lease?.Dispose(); }
    });

    private Task<MasterKey> ReadCredentialAsync(CancellationToken token)
    {
        string password = MasterPassword.Text ?? "";
        string? path = KeyFilePath.Text?.Trim();
        HideLoginPassword();
        MasterPassword.Clear();
        return Task.Run(() => string.IsNullOrEmpty(path) ? new MasterKey(password) : MasterKey.FromFile(password, path), token);
    }

    private async Task PresentSessionAsync(VaultSession session, CancellationToken token)
    {
        try
        {
            _sessionLease ??= VaultFileSessionLease.Acquire(session.Storage.FilePath);
            session.Storage.BindSessionLease(_sessionLease);
            session.Storage.SessionFileReplaced += SessionFileReplaced;
            token.ThrowIfCancellationRequested();
            var keyChangeState = KeePassMasterKeyChangePolicy.Evaluate(
                session.Metadata.KeePassMasterKeyChangeRec,
                session.Metadata.KeePassMasterKeyChangeForce,
                session.Metadata.KeePassMasterKeyChangeForceOnce,
                session.Metadata.KeePassMasterKeyChanged,
                DateTime.UtcNow);
            if (keyChangeState == MasterKeyChangeState.Required)
            {
                if (!await ChangeCredentialForSessionAsync(session, token, refreshPage: false))
                {
                    StatusText.Text = Text("MasterKeyChangeRequired");
                    return;
                }
            }
            else if (keyChangeState == MasterKeyChangeState.Recommended &&
                     await ConfirmAsync(Text("MasterChangeTitle"), Text("MasterKeyChangeRecommended"),
                         acceptLabel: Text("MasterKeyChangeNow")))
            {
                await ChangeCredentialForSessionAsync(session, token, refreshPage: false);
            }

            _query = new EntryPageQuery();
            await LoadPageAsync(session, _query, null, token);
            token.ThrowIfCancellationRequested();
            _session = session;
            _triggerSessionId = Guid.NewGuid();
            _sessionGeneration++;
            await StartBrowserFillPipeServerAsync();
            UpdateVaultPresentation(session.Metadata.VaultName);
            LoadEntryColumnWidths(session.Metadata.VaultId);
            session.Storage.BackupStatusChanged += OnBackupStatusChanged;
            UpdateBackupStatus();
            ResetIdleTime();
            await RememberVaultPathAsync();
            UnlockPanel.IsVisible = false;
            VaultPanel.IsVisible = true;
            EnterVaultLayout();
            RegisterGlobalAutoType();
            SearchBox.Focus();
            if (_settings.ShowPasswordColumnDefault) await RevealPasswordColumnPageAsync(token);
            StartExternalChangeMonitoring(session);
            _ = DispatchVaultOpenedTriggerAsync(session);
        }
        finally
        {
            if (!ReferenceEquals(_session, session))
            {
                if (_sessionLease is { } unusedLease) { _sessionLease = null; unusedLease.Dispose(); }
                session.Storage.SessionFileReplaced -= SessionFileReplaced;
                await session.DisposeAsync();
            }
        }
    }

    private async void Search_Click(object? sender, RoutedEventArgs e) => await SearchAsync();

    private async void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await SearchAsync();
    }

    internal Task SearchAsync() => RunOperationAsync(async token =>
    {
        _searchTimer.Stop();
        if (_session == null) return;
        await RefreshEntryQueryAsync(_session, ReadBrowseOptions(_query), token);
    });

    private async void Group_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Groups.SelectedItem is not GroupChoice group) return;
        // Loading the selected folder replaces the group rows, including the pointer's drag source.
        if (_pendingWorkspaceDrag?.Row is PwGroup pressed && pressed.Id == group.Id) return;
        await SelectGroupAsync(group);
    }

    internal Task SelectGroupAsync(GroupChoice group) => RunOperationAsync(async token =>
    {
        if (_session == null) return;
        var advanced = group.Id == null && _query.AdvancedSearch != null
            ? _query.AdvancedSearch with { Scope = EntrySearchScope.AllActive } : _query.AdvancedSearch;
        var query = ReadBrowseOptions(_query with { GroupId = group.Id, OnlyRecycleBin = group.IsRecycleBin, AdvancedSearch = advanced });
        try
        {
            await LoadPageAsync(_session, query, null, token);
            _query = query;
        }
        catch
        {
            if (!token.IsCancellationRequested)
                Groups.SelectedItem = FolderChoices.FirstOrDefault(choice => choice.Id == _query.GroupId);
            throw;
        }
    });

    private async void PreviousPage_Click(object? sender, RoutedEventArgs e) => await TurnPageAsync(_previous);
    private async void NextPage_Click(object? sender, RoutedEventArgs e) => await TurnPageAsync(_next);

    internal Task TurnPageAsync(EntryPageCursor? cursor) => RunOperationAsync(async token =>
    {
        if (_session == null || cursor == null) return;
        try { await LoadPageAsync(_session, _query, cursor, token); }
        catch (VaultPageChangedException)
        {
            await RefreshEntryQueryAsync(_session, _query, token);
            StatusText.Text = Text("EntryPageChanged");
        }
    });

    private async Task LoadPageAsync(VaultSession session, EntryPageQuery query, EntryPageCursor? cursor, CancellationToken token,
        (Guid Id, long Revision)? reselectAfterWrite = null)
    {
        if (query.AdvancedSearch == null)
        {
            try { QuickEntrySearch.Validate(query.SearchText); }
            catch (ArgumentException)
            {
                ClearInvalidSearchResults();
                return;
            }
        }
        var storageQuery = query.GroupId.HasValue && query.GroupId == RootFolderId &&
            query.AdvancedSearch?.Scope != EntrySearchScope.CurrentGroup ? query with { GroupId = null } : query;
        VaultEntryPage page;
        try { page = await session.Storage.LoadEntryGridPageAsync(session.Crypto, storageQuery, cursor, token); }
        catch (ArgumentException) when (query.AdvancedSearch?.Mode == EntrySearchMode.XPath)
        {
            ClearInvalidSearchResults();
            return;
        }
        bool groupsTransferred = false;
        try
        {
            token.ThrowIfCancellationRequested();
            bool queryChanged = _selectionQuery != null && _selectionQuery != query;
            bool snapshotChanged = _selectionSnapshotStamp != null && _selectionSnapshotStamp != page.SnapshotStamp;
            if (queryChanged || snapshotChanged)
                _batchSelection.Clear();
            _selectionQuery = query;
            _selectionSnapshotStamp = page.SnapshotStamp;
            SetGroupChoices(page.Groups, query.GroupId, _sessionLease?.LocalPreferenceId ?? session.Metadata.VaultId);
            groupsTransferred = true;
            HideColumnPasswords();
            var rows = page.Entries.Select(entry => new EntryRow(entry.Id, entry.Revision, entry.Title, entry.UserName,
                entry.HasPassword, entry.Url, NotePreview(entry.Notes),
                entry.UpdatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
                CustomIconPreview.TryDecode(session.Metadata.CustomIcons.FirstOrDefault(icon => icon.Uuid == entry.CustomIconUuid)?.Data))).ToArray();
            if (!queryChanged && reselectAfterWrite is { } written &&
                rows.Any(row => row.Id == written.Id && row.Revision == written.Revision))
                _batchSelection[written.Id] = written.Revision;
            var oldRows = Entries.Items.OfType<EntryRow>().ToArray();
            _restoringEntrySelection = true;
            try
            {
                Entries.ItemsSource = rows;
                foreach (var row in rows)
                    if (_batchSelection.ContainsKey(row.Id)) Entries.SelectedItems?.Add(row);
            }
            finally { _restoringEntrySelection = false; }
            foreach (var oldRow in oldRows) oldRow.ClearSensitiveValues();
            EmptyEntryPanel.IsVisible = rows.Length == 0;
            UpdateEntryPreview();
            EntryCount.Text = Text("EntriesPageRange", page.FirstIndex, page.Entries.Count == 0 ? 0 : page.FirstIndex + page.Entries.Count - 1, page.MatchedCount);
            _shownPageStamp = page.SnapshotStamp;
            _externalChangePending = false;
            _previous = page.PreviousCursor;
            _next = page.NextCursor;
            UpdateSelectionCount();
        }
        finally
        {
            foreach (var entry in page.Entries) entry.ClearSecrets();
            if (!groupsTransferred)
                foreach (PwGroup group in page.Groups) group.ClearNotes();
        }
    }

    private void ClearInvalidSearchResults()
    {
        var previousRows = Entries.Items.OfType<EntryRow>().ToArray();
        _restoringEntrySelection = true;
        try { Entries.ItemsSource = Array.Empty<EntryRow>(); }
        finally { _restoringEntrySelection = false; }
        foreach (var row in previousRows) row.ClearSensitiveValues();
        _batchSelection.Clear(); _selectionQuery = null; _selectionSnapshotStamp = null;
        _previous = _next = null;
        EmptyEntryPanel.IsVisible = true;
        UpdateEntryPreview(); UpdateSelectionCount(); UpdateVaultCommands();
        StatusText.Text = Text("AdvancedSearchInvalid");
    }

    private void Entries_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_restoringEntrySelection)
        {
            foreach (var row in e.AddedItems.OfType<EntryRow>()) _batchSelection[row.Id] = row.Revision;
            foreach (var row in e.RemovedItems.OfType<EntryRow>()) _batchSelection.Remove(row.Id);
        }
        UpdateEntryPreview();
        UpdateVaultCommands();
        UpdateSelectionCount();
    }

    private void ClearEntrySelection_Click(object? sender, RoutedEventArgs e) => ClearBatchSelection();

    private void ClearBatchSelection()
    {
        _batchSelection.Clear();
        _restoringEntrySelection = true;
        try { Entries.SelectedItems?.Clear(); }
        finally { _restoringEntrySelection = false; }
        UpdateEntryPreview();
        UpdateVaultCommands();
        UpdateSelectionCount();
    }

    private void UpdateSelectionCount()
    {
        int count = _batchSelection.Count;
        SelectionCount.Text = count == 0 ? "" : count > MaximumBatchSelection
            ? Text("SelectedEntriesLimitExceeded", MaximumBatchSelection)
            : Text("SelectedEntriesCount", count);
        SelectionCount.IsVisible = count > 0;
        ClearEntrySelection.IsVisible = count > 0;
        ClearEntrySelection.IsEnabled = count > 0 && _operation == null;
    }

    private async void AddEntry_Click(object? sender, RoutedEventArgs e) => await OpenEditorAsync(null);

    private async void EditEntry_Click(object? sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is EntryRow row) await OpenSelectedEntryAsync(row);
    }

    private async void EditSelectedEntries_Click(object? sender, RoutedEventArgs e) => await EditSelectedEntriesAsync();

    internal Task EditSelectedEntriesAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { Storage.IsReadOnly: false } session || _query.OnlyRecycleBin) return;
        var selected = _batchSelection.ToArray();
        if (selected.Length < 2) return;

        var entries = new List<PwEntry>(selected.Length);
        BatchEntryEditor? editor = null;
        try
        {
            foreach (var (id, revision) in selected)
            {
                token.ThrowIfCancellationRequested();
                entries.Add(await session.Storage.LoadEntryAsync(id, session.Crypto, revision, token));
            }
            token.ThrowIfCancellationRequested();
            if (_session != session) return;

            editor = new BatchEntryEditor(entries.Count, Text, session.Metadata.CustomIcons,
                entries[0].AutoTypeAssociations, entries);
            if (!await ShowOwnedAsync(editor)) return;
            token.ThrowIfCancellationRequested();
            var patch = editor.TakePatch();
            if (patch == null) return;
            var changed = EntryBatchEdit.Apply(entries, patch);
            if (changed.Count == 0) return;
            token.ThrowIfCancellationRequested();
            await session.Storage.SaveEntriesBatchAsync(changed, session.Crypto);
            token.ThrowIfCancellationRequested();
            if (_session != session) return;
            ClearBatchSelection();
            await LoadPageAsync(session, _query, null, token);
            StatusText.Text = Text("EntriesBatchEdited", changed.Count);
        }
        finally
        {
            editor?.ClearSensitiveValues();
            foreach (var entry in entries) entry.ClearSecrets();
        }
    });

    internal Task OpenEditorAsync(EntryRow? row) => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin) return;
        EntryEditDraft draft;
        if (row == null)
        {
            var groupId = _query.GroupId ?? RootFolderId ?? throw new VaultConflictException("A vault root is required.");
            draft = EntryDraftFactory.CreateNew(groupId, Text("NewEntryDefault"), session.Metadata.DefaultUserName,
                _loadPasswordGeneratorProfiles(), session.Metadata.KeePassMemoryProtection ?? PwStandardFieldProtection.Password);
        }
        else
            draft = await session.Storage.OpenEntryDraftAsync(row.Id, session.Crypto, row.Revision, token);
        using (draft)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var editor = new EntryEditor(draft, Text, session.Storage.FilePath,
                    previousPassword => CreatePasswordGenerator(token, allowUse: true, previousPassword), machinePolicy: _machinePolicy,
                    customIcons: session.Metadata.CustomIcons);
                var saved = await ShowOwnedAsync(editor);
                await editor.WaitForOperationsAsync();
                token.ThrowIfCancellationRequested();
                if (!saved) return;
                try
                {
                    if (!await draft.PrepareForSaveAsync(token)) return;
                    token.ThrowIfCancellationRequested();
                    await session.Storage.SaveEntryAsync(draft.Current, session.Crypto);
                    break;
                }
                catch (VaultConflictException)
                {
                    bool reload = await ConfirmAsync(Text("VaultChangedTitle"), Text("EntryChangedReloadOrKeep"),
                        acceptLabel: Text("ReloadVault"), cancelLabel: Text("KeepEditing"));
                    if (reload) break;
                }
            }
        }
        await LoadPageAsync(session, _query, null, token);
    });

    private async void LockVault_Click(object? sender, RoutedEventArgs e) => await LockVaultAsync();

    private async void LockAllVaults_Click(object? sender, RoutedEventArgs e)
    {
        if (Avalonia.Application.Current is App app) await app.LockAllVaultWindowsAsync();
        else await LockVaultAsync();
    }

    private bool _switchingVault;
    private async void SwitchVault_Click(object? sender, RoutedEventArgs e) => await SwitchVaultAsync();

    internal async Task SwitchVaultAsync()
    {
        if (_session == null || _operation != null || _closing || _systemLocked || _switchingVault) return;
        _switchingVault = true;
        string? current = VaultPath.Text;
        try
        {
            await LockVaultAsync();
            if (_closing || _systemLocked || _session != null) return;
            VaultPath.Text = RecentVaultHistory.FindAlternative(_settings.RecentVaults, current) ?? string.Empty;
            UpdateRecentVaults();
            MasterPassword.Focus();
        }
        finally { _switchingVault = false; }
    }

    internal async Task<bool> LockAfterUnexpectedErrorAsync()
    {
        bool hadVault = _session != null && !_closing;
        await LockVaultAsync();
        if (hadVault) StatusText.Text = Text("ErrorUnexpected");
        return hadVault;
    }

    internal async Task LockVaultAsync()
    {
        StopExternalChangeMonitoring();
        _triggerDispatchCancellation?.Cancel();
        _pendingWorkspaceDrag = null;
        SetDropIndicator(null, null);
        HidePasswordReveals();
        _searchTimer.Stop();
        _autoTypeHotkey?.Dispose();
        _autoTypeHotkey = null;
        var finished = _operationFinished?.Task;
        _operation?.Cancel();
        if (_ownedDialog is EntryEditor editor) editor.CloseForVaultLock();
        else if (_ownedDialog is BatchEntryEditor batchEditor) batchEditor.CancelForLock();
        else _ownedDialog?.Close(false);
        var session = _session;
        _session = null;
        _triggerSessionId = Guid.Empty;
        _sessionGeneration++;
        UpdateControls();
        UpdateVaultPresentation(Text("AppTitle"));
        _batchSelection.Clear();
        _selectionQuery = null;
        _selectionSnapshotStamp = null;
        UpdateSelectionCount();
        VaultPanel.IsVisible = false;
        ClipboardStatus.Text = "";
        FolderPath.Text = EntryCount.Text = BackupStatus.Text = SearchBox.Text = MasterPassword.Text = KeyFilePath.Text = "";
        UseKeyFile.IsChecked = false;
        var oldRows = Entries.Items.OfType<EntryRow>().ToArray();
        Entries.ItemsSource = null;
        Entries.SelectedItem = null;
        foreach (var oldRow in oldRows) oldRow.ClearSensitiveValues();
        Groups.ItemsSource = null;
        foreach (GroupChoice choice in FolderChoices)
        {
            choice.Folder?.ClearNotes();
            choice.ClearCustomIconImage();
        }
        FolderChoices = [];
        UpdateEntryPreview();
        ResetBrowseOptions();
        _shownPageStamp = null;
        _previous = _next = null;
        var clipboardClear = _clipboard?.ClearAsync();
        if (session != null)
        {
            session.Storage.BackupStatusChanged -= OnBackupStatusChanged;
            session.Storage.SessionFileReplaced -= SessionFileReplaced;
            await session.DisposeAsync();
        }
        if (_sessionLease is { } sessionLease) { _sessionLease = null; sessionLease.Dispose(); }
        await ReleaseDesktopIntegrationOwnershipAsync();
        if (finished != null) await finished;
        var clipboardResult = clipboardClear == null ? ClipboardClearResult.Replaced : await clipboardClear;
        UnlockPanel.IsVisible = true;
        StatusText.Text = clipboardResult == ClipboardClearResult.Busy ? Text("VaultLocked") + " · " + Text("ClipboardClearFailed") : Text("VaultLocked");
        if (!_closing)
        {
            await LeaveVaultLayoutAsync();
            MasterPassword.Focus();
        }
    }

    private async Task DispatchVaultOpenedTriggerAsync(VaultSession session)
    {
        _triggerDispatchCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _triggerDispatchCancellation = cancellation;
        int generation = _sessionGeneration;
        Guid vaultId = session.Metadata.VaultId;
        Guid scopeId = _sessionLease?.LocalPreferenceId ?? vaultId;
        bool IsCurrent() => !_closing && _session != null && ReferenceEquals(_session, session) &&
            generation == _sessionGeneration && _session.Metadata.VaultId == vaultId &&
            (_sessionLease?.IsCurrentFileIdentity ?? true);
        try
        {
            VaultTriggerDispatchResult result = await AppSettingsManager.CreateVaultTriggerAutomationService()
                .DispatchVaultOpenedAsync(scopeId, vaultId, _triggerSessionId,
                    token => session.Storage.CountActiveEntriesForExtensionAsync(session.Crypto, token),
                    IsCurrent,
                    () => { if (IsCurrent()) StatusText.Text = Text("TriggerGenericNotice"); },
                    cancellation.Token);
            if (result.Status == VaultTriggerDispatchStatus.AuditUnavailable && IsCurrent())
                StatusText.Text = Text(result.ActionsDispatched == 0
                    ? "TriggerRulesAuditUnavailable" : "TriggerRulesAuditIncomplete");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            if (IsCurrent()) StatusText.Text = Text("TriggerRulesAuditUnavailable");
        }
        finally
        {
            if (ReferenceEquals(_triggerDispatchCancellation, cancellation)) _triggerDispatchCancellation = null;
            cancellation.Dispose();
        }
    }

    private void SessionFileReplaced(object? sender, EventArgs e)
    {
        VaultSession? session = _session;
        int generation = _sessionGeneration;
        Dispatcher.UIThread.Post(async () =>
        {
            if (_closing || session == null || !ReferenceEquals(sender, session.Storage) ||
                !ReferenceEquals(_session, session) || generation != _sessionGeneration) return;
            await LockVaultAsync();
            if (!_closing) StatusText.Text = Text("VaultFileReplaced");
        });
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_permitClose) return;
        if (e.CloseReason == WindowCloseReason.WindowClosing && !_exitRequested && _settings.CloseToTray && _tray?.CanHide == true)
        {
            e.Cancel = true;
            if (_machinePolicy.LockOnMinimize(_settings.AutoLockOnMinimize)) await LockVaultAsync();
            if (HideInTray()) return;
            // The tray host may have disappeared while the vault was locking.
            _exitRequested = true;
            await Task.Yield();
            Close();
            return;
        }
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        await LockVaultAsync();
        await FlushWorkspacePreferencesAsync();
        await SaveWindowSizeAsync(this);
        _permitClose = true;
        // Avoid reentering the native Closing callback when no operation was pending.
        await Task.Yield();
        Close();
    }

    private void CancelOperation_Click(object? sender, RoutedEventArgs e)
    {
        _operation?.Cancel();
        CancelOperation.IsEnabled = false;
    }

    internal async Task RunOperationAsync(Func<CancellationToken, Task> action, bool canCancel = false)
    {
        if (_operation != null || _closing || _systemLocked) return;
        using var operation = new CancellationTokenSource();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _operation = operation;
        _operationFinished = finished;
        _canCancelOperation = canCancel;
        UpdateControls();
        StatusText.Text = "";
        try { await action(operation.Token); }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            if (_session != null && !_closing) StatusText.Text = Text("ErrorCancelled");
        }
        catch (FileNotFoundException ex)
        {
            string fileName = string.IsNullOrWhiteSpace(ex.FileName) ? string.Empty : Path.GetFileName(ex.FileName);
            StatusText.Text = fileName.Length == 0 ? Text("ErrorMissingFile") : Text("ErrorMissingFileNamed", fileName);
            AppLogger.LogError("Required file unavailable", ex);
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Operation did not complete", ex);
            StatusText.Text = Text(ex switch
            {
                UnauthorizedAccessException => "ErrorAccess",
                CryptographicException => "ErrorCredential",
                NotSupportedException => "ErrorUnsupportedFormat",
                FileNotFoundException or DirectoryNotFoundException => "ErrorMissingFile",
                InvalidDataException or FormatException => "ErrorIntegrity",
                VaultConflictException => "ErrorConflict",
                VaultAlreadyOpenException => "VaultAlreadyOpen",
                ExtensionSandboxUnavailableException => "ExtensionClientSandboxUnavailable",
                TimeoutException => "ExtensionClientTimeout",
                SqliteException or IOException => "ErrorStorage",
                ArgumentException => "ErrorInvalidInput",
                _ => "ErrorUnexpected"
            });
        }
        finally
        {
            _operation = null;
            _operationFinished = null;
            _canCancelOperation = false;
            UpdateControls();
            UpdateBackupStatus();
            finished.SetResult();
        }
    }

    private void UpdateControls()
    {
        bool idle = _operation == null && !_closing && !_systemLocked;
        UnlockPanel.IsEnabled = GroupPanel.IsEnabled = VaultMenu.IsEnabled = VaultToolbar.IsEnabled = Entries.IsEnabled = idle;
        Unlock.IsEnabled = NewVault.IsEnabled = RestoreBackup.IsEnabled = idle && _machinePolicy.CanOpenVault;
        QueryPanel.IsEnabled = idle || _liveSearch && !_closing && !_systemLocked;
        EntryPreview.IsEnabled = idle;
        CancelOperation.IsVisible = _canCancelOperation && !_closing && !_systemLocked;
        CancelOperation.IsEnabled = _operation?.IsCancellationRequested == false;
        LabelAction(Search, _query.OnlyRecycleBin ? "SearchRecycleBinScope" : "SearchActiveScope");
        UpdateVaultCommands();
        UpdateSelectionCount();
        PreviousPage.IsEnabled = idle && _previous != null;
        NextPage.IsEnabled = idle && _next != null;
    }

    internal Task<bool> ConfirmOverrideUrlAsync(Uri destination) => ConfirmAsync(Text("LblOverrideUrl"),
        Text("UrlOverrideConfirm", destination.GetLeftPart(UriPartial.Authority)),
        urlPreview: EntryUrlLaunchPolicy.GetOverrideConfirmationPreview(destination));

    private async Task<bool> ConfirmAsync(string title, string message, string? password = null, string? acceptLabel = null,
        string? cancelLabel = null, string? urlPreview = null)
    {
        var label = new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var contents = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 12, Children = { label } };
        var dialog = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = contents
        };
        TextBox? preview = null;
        if (urlPreview != null)
        {
            var previewLabel = new TextBlock { Text = Text("LblOverrideUrl") };
            preview = new TextBox
            {
                Text = urlPreview,
                IsReadOnly = true,
                IsUndoEnabled = false,
                AcceptsReturn = true,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                MaxHeight = 120
            };
            ScrollViewer.SetVerticalScrollBarVisibility(preview, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            Avalonia.Automation.AutomationProperties.SetName(preview, Text("LblOverrideUrl"));
            contents.Children.Add(previewLabel);
            contents.Children.Add(preview);
        }
        TextBox? confirmation = null;
        var validation = new TextBlock { IsVisible = false, Text = Text("PasswordMismatch") };
        if (password != null)
        {
            confirmation = new TextBox { PasswordChar = '●', IsUndoEnabled = false };
            Avalonia.Automation.AutomationProperties.SetLabeledBy(confirmation, label);
            contents.Children.Add(confirmation);
            contents.Children.Add(validation);
            dialog.Opened += (_, _) => confirmation.Focus();
        }

        var accept = new Button { Content = acceptLabel ?? Text("Ok"), IsDefault = password != null };
        var cancel = new Button { Content = cancelLabel ?? Text("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => dialog.Close(false);
        accept.Click += (_, _) =>
        {
            if (password != null && !string.Equals(password, confirmation?.Text, StringComparison.Ordinal))
            {
                validation.IsVisible = true;
                return;
            }
            dialog.Close(true);
        };
        contents.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { accept, cancel } });
        try { return await ShowOwnedAsync(dialog); }
        finally { confirmation?.Clear(); if (preview is not null) preview.Text = string.Empty; }
    }

    private async Task<bool> ShowOwnedAsync(Window dialog)
    {
        ProtectDialog(dialog);
        PrepareWindowSize(dialog);
        _ownedDialog = dialog;
        try { return await dialog.ShowDialog<bool>(this); }
        finally
        {
            _ownedDialog = null;
            await SaveWindowSizeAsync(dialog);
        }
    }
}
