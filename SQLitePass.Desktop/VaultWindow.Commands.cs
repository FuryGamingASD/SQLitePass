using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void TriggerRules_Click(object? sender, RoutedEventArgs e)
    {
        if (_session is not { } session) return;
        Guid vaultId = session.Metadata.VaultId;
        Guid scopeId = _sessionLease?.LocalPreferenceId ?? vaultId;
        int generation = _sessionGeneration;
        try
        {
            var dialog = new VaultTriggerRulesWindow(AppSettingsManager.CreateVaultTriggerAutomationService(),
                scopeId, vaultId, key => Text(key),
                cancellationToken => session.Storage.CountActiveEntriesForExtensionAsync(session.Crypto, cancellationToken));
            if (!await ShowOwnedAsync(dialog) || generation != _sessionGeneration || !ReferenceEquals(_session, session)) return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException)
        { StatusText.Text = Text("TriggerRulesSaveFailed"); }
    }

    internal IReadOnlyList<GroupChoice> FolderChoices { get; private set; } = [];
    private PwGroup? SelectedFolder => (Groups.SelectedItem as GroupChoice)?.Folder;
    private Guid? RootFolderId => FolderChoices.FirstOrDefault(choice => choice.Folder?.IsRoot == true)?.Id;

    private void SetVaultCommandLabels()
    {
        FileMenu.Header = Text("MenuFile");
        NewEntryCommand.Header = Text("MenuAddEntry");
        TemplateEntryCommand.Header = Text("TemplateNewEntry");
        NewFolderCommand.Header = Text("MenuAddGroup");
        LockCommand.Header = Text("MenuLockVault");
        LockAllVaultsCommand.Header = Text("MenuLockAllVaults");
        SwitchVaultCommand.Header = Text("MenuSwitchVault");
        OpenAnotherVaultCommand.Header = Text("OpenVaultInNewWindow");
        MergeVaultCopiesCommand.Header = Text("VaultMergeCopies");
        WebDavVaultTransferCommand.Header = Text("WebDavVaultTransfer");
        EditEntryCommand.Header = Text("MenuEditEntry");
        BatchEditEntriesCommand.Header = Text("BatchEditEntries");
        ChangeCredential.Header = Text("MenuChangeMasterPassword");
        ImportKeePass.Header = Text("MenuImportCsv");
        ImportOtherKeePassFormats.Header = Text("MenuImportOtherKeePassFormats");
        ImportOtherKeePassFormats.Items.Clear();
        foreach (VaultImportFormat format in KeePassImportProfiles.Formats
#if WINDOWS
            .Concat(KeePassImportProfiles.FilelessFormats)
#endif
        )
        {
            var item = new MenuItem { Header = KeePassImportProfiles.DisplayName(format) };
            item.Click += async (_, _) => await ImportVaultFileAsync(format, PickImportPathAsync);
            ImportOtherKeePassFormats.Items.Add(item);
        }
        ImportCodeWalletTxt.Header = Text("MenuImportCodeWalletTxt");
        ImportPasswordSafeXml.Header = Text("MenuImportPasswordSafeXml");
        ImportGenericCsv.Header = Text("MenuImportGenericCsv");
        ImportOnePasswordPro.Header = Text("MenuImportOnePasswordPro");
        ImportKeePassXml.Header = Text("MenuImportKeePassXml");
        ImportKeePassXml1.Header = Text("MenuImportKeePassXml1");
        ImportBitwarden.Header = Text("MenuImportBitwardenJson");
        ImportEnpass.Header = Text("MenuImportEnpassJson");
        ImportMozillaBookmarks.Header = Text("MenuImportMozillaBookmarksJson");
        ImportFirefoxPasswordExporter.Header = Text("MenuImportFirefoxPasswordExporterCsv");
        ImportBrowser.Header = Text("MenuImportBrowserCsv");
        ImportLastPass.Header = Text("MenuImportLastPassCsv");
        ImportOnePassword.Header = Text("MenuImportOnePasswordCsv");
        ImportDashlane.Header = Text("MenuImportDashlaneCsv");
        ImportKeeper.Header = Text("MenuImportKeeperCsv");
        ImportNortonIdentitySafe.Header = Text("MenuImportNortonIdentitySafeCsv");
        ExportCsv.Header = Text("MenuExportCsv");
        ExportKeePassXml.Header = Text("MenuExportKeePassXml");
        ExportKeePassXml1.Header = Text("MenuExportKeePassXml1");
        PrintReportCommand.Header = Text("MenuPrintReport");
        ExportReportCommand.Header = Text("MenuExportReport");
        ExportKdbx.Header = Text("MenuExportKdbx");
        ClearClipboard.Header = Text("MenuClearClipboard");
        PasswordGeneratorCommand.Header = Text("MenuPasswordGenerator");
        HistoryMaintenanceCommand.Header = Text("HistoryMaintenanceTitle");
        CustomIconMaintenanceCommand.Header = Text("CustomIconMaintenanceTitle");
        TriggerRulesCommand.Header = Text("TriggerRulesMenu");
        ExtensionClientCommand.Header = Text("ExtensionClientMenu");
        BrowserFillCommand.Header = Text("BrowserFillMenu");
        CheckUpdates.Header = Text("MenuCheckUpdates");
        SettingsCommand.Header = Text("MenuSettings");
        ExitApplication.Header = Text("MenuExit");
        FolderMenu.Header = Text("FoldersAndGroups");
        CreateFolder.Header = Text("MenuAddGroup");
        RenameFolder.Header = Text("MenuRenameGroup");
        TemplatesFolder.Header = Text("TemplateSetGroup");
        BatchEditGroupsCommand.Header = Text("GroupBatchEditTitle");
        MoveFolder.Header = Text("MoveFolderToFolder");
        MoveFolderUp.Header = Text("MenuMoveGroupUp");
        MoveFolderDown.Header = Text("MenuMoveGroupDown");
        MoveFolderToRoot.Header = Text("MenuMoveGroupToRoot");
        RestoreFolder.Header = Text("RestoreFolder");
        DeleteFolder.Header = Text("MenuDeleteGroup");
        EntryMenu.Header = Text("MenuEdit");
        ViewMenu.Header = Text("MenuView");
        ToolsMenu.Header = Text("MenuTools");
        OtpClockCommand.Header = Text("OtpClockTitle");
        ThemeCommand.Header = Text("MenuToggleTheme");
        PasswordColumnCommand.Header = Text("MenuTogglePasswords");
        RefreshCommand.Header = Text("MenuRefresh");
        AboutCommand.Header = Text("MenuAbout");
        OpenUrlCommand.Header = Text("TbOpenUrl");
        CopyUser.Header = Text("TbCopyUser");
        CopyPassword.Header = Text("TbCopyPassword");
        CopyTitle.Header = Text("TbCopyTitle");
        CopyUrl.Header = Text("TbCopyUrl");
        CopyNotes.Header = Text("TbCopyNotes");
        CopyCustomField.Header = Text("CopyCustomField");
        ShowTimeOtp.Header = Text("ShowTimeOtp");
        CopyTimeOtp.Header = Text("CopyTimeOtp");
        ShowHmacOtp.Header = Text("ShowHmacOtp");
        CopyHmacOtp.Header = Text("CopyHmacOtp");
        AutoTypeEntry.Header = Text("MenuAutoType");
        DuplicateEntry.Header = Text("MenuDuplicateEntry");
        MoveEntryCommand.Header = Text("MoveEntryToFolder");
        DeleteEntry.Header = Text("MenuDeleteEntry");
        RestoreEntry.Header = Text("RestoreEntry");
        EmptyRecycleBin.Header = Text("MenuEmptyTrash");
    }

    private void UpdateVaultCommands()
    {
        var folder = SelectedFolder;
        bool writable = _session is { Storage.IsReadOnly: false } && !_externalChangePending;
        var selected = Entries.SelectedItem as EntryRow;
        var selectedRows = Entries.SelectedItems?.OfType<EntryRow>().ToArray() ?? [];
        int selectedCount = _batchSelection.Count;
        bool validBatchSelection = selectedCount is > 0 and <= MaximumBatchSelection;
        bool oneEntry = selectedRows.Length == 1 && selected != null && selectedCount == 1;
        bool multipleEntries = selectedCount > 1;
        ChangeCredential.IsEnabled = writable;
        WebDavVaultTransferCommand.IsEnabled = _session is not null;
        ExtensionClientCommand.IsEnabled = _session is not null && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux());
        ClearClipboard.IsEnabled = _clipboard != null;
        HistoryMaintenanceCommand.IsEnabled = writable;
        CustomIconMaintenanceCommand.IsEnabled = writable;
        TriggerRulesCommand.IsEnabled = _session is not null;
        bool canCopy = _clipboard != null && oneEntry && !_query.OnlyRecycleBin;
        CopyUser.IsEnabled = ToolbarCopyUser.IsEnabled = canCopy && !string.IsNullOrEmpty(selected?.UserName);
        CopyPassword.IsEnabled = ToolbarCopyPassword.IsEnabled = PreviewCopyPassword.IsEnabled = canCopy && selected!.HasPassword;
        CopyTitle.IsEnabled = canCopy && !string.IsNullOrEmpty(selected?.Title);
        CopyUrl.IsEnabled = canCopy && !string.IsNullOrEmpty(selected?.Url);
        CopyNotes.IsEnabled = canCopy && !string.IsNullOrEmpty(selected?.Notes);
        CopyCustomField.IsEnabled = canCopy;
        ShowTimeOtp.IsEnabled = _session != null && oneEntry && !_query.OnlyRecycleBin;
        CopyTimeOtp.IsEnabled = canCopy;
        bool canGenerateHmacOtp = _session is { Storage.IsReadOnly: false } && oneEntry && !_query.OnlyRecycleBin;
        ShowHmacOtp.IsEnabled = canGenerateHmacOtp;
        CopyHmacOtp.IsEnabled = canCopy && _session is { Storage.IsReadOnly: false };
        AutoTypeEntry.IsEnabled = ToolbarAutoType.IsEnabled = _autoTypeAvailable && !_machinePolicy.DisableAutoType && oneEntry && !_query.OnlyRecycleBin;
        OpenUrlCommand.IsEnabled = ToolbarOpenUrl.IsEnabled = oneEntry && !string.IsNullOrWhiteSpace(selected?.Url) && !_query.OnlyRecycleBin;
        PreviewEstimateQuality.IsEnabled = PreviewReveal.IsEnabled = oneEntry && selected?.HasPassword == true && !_query.OnlyRecycleBin;
        ImportOtherKeePassFormats.IsEnabled = writable;
        ImportKeePass.IsEnabled = ImportCodeWalletTxt.IsEnabled = ImportPasswordSafeXml.IsEnabled = ImportGenericCsv.IsEnabled = ImportOnePasswordPro.IsEnabled = ImportKeePassXml.IsEnabled = ImportKeePassXml1.IsEnabled = ImportBitwarden.IsEnabled = ImportEnpass.IsEnabled = ImportMozillaBookmarks.IsEnabled = ImportFirefoxPasswordExporter.IsEnabled = ImportBrowser.IsEnabled = ImportLastPass.IsEnabled = ImportOnePassword.IsEnabled = ImportDashlane.IsEnabled = ImportKeeper.IsEnabled = ImportNortonIdentitySafe.IsEnabled = writable;
        ExportCsv.IsEnabled = ExportKeePassXml.IsEnabled = ExportKeePassXml1.IsEnabled = ExportKdbx.IsEnabled = PrintReportCommand.IsEnabled = ExportReportCommand.IsEnabled = _session != null && !_machinePolicy.DisableExport;
        bool editableFolder = writable && folder is { IsRoot: false, IsRecycleBin: false };
        CreateFolder.IsEnabled = NewFolderCommand.IsEnabled = SidebarAddFolder.IsEnabled = writable && !_query.OnlyRecycleBin;
        RenameFolder.IsEnabled = writable && folder is { IsRecycleBin: false };
        TemplatesFolder.IsEnabled = writable && folder is { IsRoot: false, IsRecycleBin: false };
        BatchEditGroupsCommand.IsEnabled = writable && FolderChoices.Any(choice => choice.Folder is { IsRoot: false, IsRecycleBin: false, IsEntryTemplatesGroup: false });
        MoveFolder.IsEnabled = DeleteFolder.IsEnabled = editableFolder;
        MoveFolderUp.IsEnabled = MoveFolderDown.IsEnabled = editableFolder;
        MoveFolderToRoot.IsEnabled = editableFolder && folder?.ParentId != RootFolderId;
        RestoreFolder.IsEnabled = writable && folder is { IsRecycleBin: true } && folder.Id != _session?.Metadata.RecycleBinGroupId;
        RestoreFolder.IsVisible = folder is { IsRecycleBin: true } && folder.Id != _session?.Metadata.RecycleBinGroupId;
        AddEntry.IsEnabled = NewEntryCommand.IsEnabled = writable && !_query.OnlyRecycleBin;
        TemplateEntryCommand.IsEnabled = NewEntryCommand.IsEnabled;
        EmptyNewEntry.IsVisible = NewEntryCommand.IsEnabled;
        EmptyNewEntry.IsEnabled = NewEntryCommand.IsEnabled && _operation == null;
        EditEntry.IsEnabled = EditEntryCommand.IsEnabled = oneEntry;
        BatchEditEntriesCommand.IsEnabled = writable && validBatchSelection && multipleEntries && !_query.OnlyRecycleBin;
        DuplicateEntry.IsEnabled = writable && oneEntry && !_query.OnlyRecycleBin;
        MoveEntryCommand.Header = Text(multipleEntries ? "MoveSelectedEntries" : "MoveEntryToFolder");
        RestoreEntry.Header = Text(multipleEntries ? "RestoreSelectedEntries" : "RestoreEntry");
        DeleteEntry.Header = Text(multipleEntries
            ? _query.OnlyRecycleBin ? "DeleteSelectedEntries" : "MoveSelectedEntriesToTrash"
            : "MenuDeleteEntry");
        MoveEntryCommand.IsEnabled = writable && validBatchSelection && !_query.OnlyRecycleBin;
        PasswordColumnCommand.IsEnabled = _session != null && !_query.OnlyRecycleBin;
        DeleteEntry.IsEnabled = ToolbarDelete.IsEnabled = writable && validBatchSelection;
        RestoreEntry.IsEnabled = writable && validBatchSelection && _query.OnlyRecycleBin;
        EmptyRecycleBin.IsEnabled = writable && _query.OnlyRecycleBin && _query.GroupId == _session?.Metadata.RecycleBinGroupId;
    }

    private async void MoveFolderToRoot_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (_session is not { Storage.IsReadOnly: false } session ||
            SelectedFolder is not { IsRoot: false, IsRecycleBin: false } folder || RootFolderId is not { } root ||
            folder.ParentId == root) return;
        await session.Storage.MoveGroupAsync(folder.Id, folder.Revision, root, session.Crypto);
        token.ThrowIfCancellationRequested();
        await ReloadFolderAsync(session, folder.Id, token);
    });

    private async void CreateFolder_Click(object? sender, RoutedEventArgs e) => await OpenFolderEditorAsync(rename: false);
    private async void RenameFolder_Click(object? sender, RoutedEventArgs e) => await OpenFolderEditorAsync(rename: true);

    internal Task OpenFolderEditorAsync(bool rename) => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin) return;
        var current = SelectedFolder;
        if (rename && current == null) return;
        var editor = new FolderDialog(Text, rename ? current!.Name : null,
            rename ? current!.DefaultAutoTypeSequence : null,
            rename ? current!.EnableAutoType : null, rename ? current!.EnableSearching : null,
            rename ? current!.Notes : null, rename ? current!.Tags : null, session.Metadata.CustomIcons,
            rename && current!.CustomIconUuid != Guid.Empty ? current!.CustomIconUuid : null);
        if (!await ShowOwnedAsync(editor)) return;
        token.ThrowIfCancellationRequested();
        string groupNotes = editor.TakeGroupNotes();

        var group = rename ? current!.DeepClone() : new PwGroup { ParentId = current?.Id ?? RootFolderId };
        group.Name = editor.ResultName;
        group.DefaultAutoTypeSequence = editor.ResultDefaultAutoTypeSequence;
        group.EnableAutoType = editor.ResultEnableAutoType;
        group.EnableSearching = editor.ResultEnableSearching;
        group.Notes = groupNotes;
        group.Tags = editor.ResultGroupTags;
        group.CustomIconUuid = editor.ResultCustomIconUuid ?? Guid.Empty;
        await session.Storage.SaveGroupAsync(group, session.Crypto);
        await ReloadFolderAsync(session, group.Id, token);
    });

    private async void MoveFolder_Click(object? sender, RoutedEventArgs e) => await MoveFolderAsync();
    private async void MoveFolderUp_Click(object? sender, RoutedEventArgs e) => await ReorderFolderAsync(moveDown: false);
    private async void MoveFolderDown_Click(object? sender, RoutedEventArgs e) => await ReorderFolderAsync(moveDown: true);
    private async void DeleteFolder_Click(object? sender, RoutedEventArgs e) => await DeleteFolderAsync();
    private async void RestoreFolder_Click(object? sender, RoutedEventArgs e) => await RestoreFolderAsync();
    internal Task RestoreFolderAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { Storage.IsReadOnly: false } session ||
            SelectedFolder is not { IsRecycleBin: true } group || group.Id == session.Metadata.RecycleBinGroupId) return;
        var choices = FolderChoices.Where(choice => choice.Folder is { IsRecycleBin: false }).ToArray();
        if (await ChooseDestinationAsync(choices, "RestoreFolder", "RestoreFolderDestination") is not { } destination) return;
        token.ThrowIfCancellationRequested();
        await session.Storage.RestoreGroupAsync(group.Id, group.Revision, destination, session.Crypto);
        await ReloadFolderAsync(session, destination, token);
    });

    internal Task MoveFolderAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || SelectedFolder is not { IsRoot: false, IsRecycleBin: false } group) return;
        var choices = FolderChoices.Where(choice => choice.Folder is { IsRecycleBin: false }).ToArray();
        var excluded = choices.Where(choice => choice.Folder!.ParentId.HasValue).ToLookup(choice => choice.Folder!.ParentId!.Value);
        var descendants = new List<Guid> { group.Id };
        for (int counter = 0; counter < descendants.Count; counter++)
            descendants.AddRange(excluded[descendants[counter]].Select(choice => choice.Id!.Value));
        var subtree = descendants.ToHashSet();
        var destinations = choices.Where(choice => !subtree.Contains(choice.Id!.Value) && choice.Id != group.ParentId).ToArray();
        if (await ChooseDestinationAsync(destinations, "MoveFolderToFolder", "MoveDestination") is not { } destination) return;
        token.ThrowIfCancellationRequested();
        await session.Storage.MoveGroupAsync(group.Id, group.Revision, destination, session.Crypto);
        await ReloadFolderAsync(session, group.Id, token);
    });

    internal Task ReorderFolderAsync(bool moveDown) => RunOperationAsync(async token =>
    {
        if (_session is not { } session || SelectedFolder is not { IsRoot: false, IsRecycleBin: false } group) return;
        await session.Storage.ReorderGroupAsync(group.Id, group.Revision, moveDown, session.Crypto);
        await ReloadFolderAsync(session, group.Id, token);
    });

    internal Task DeleteFolderAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || SelectedFolder is not { IsRoot: false, IsRecycleBin: false } group) return;
        if (!await ConfirmAsync(Text("MenuDeleteGroup"), Text("FolderTrashConfirm"))) return;
        token.ThrowIfCancellationRequested();
        await session.Storage.TrashGroupAsync(group.Id, group.Revision, Text("RecycleBin"), session.Crypto);
        await ReloadFolderAsync(session, group.ParentId, token);
    });

    private async void DuplicateEntry_Click(object? sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is EntryRow row) await DuplicateEntryAsync(row);
    }

    internal Task DuplicateEntryAsync(EntryRow row) => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin) return;
        var source = await session.Storage.LoadEntryAsync(row.Id, session.Crypto, row.Revision, token);
        PwEntry? copy = null;
        try
        {
            copy = await Task.Run(() => source.DeepClone(newIdentity: true), token);
            copy.Title += Text("EntryCopySuffix");
            token.ThrowIfCancellationRequested();
            await session.Storage.SaveEntryAsync(copy, session.Crypto);
        }
        finally
        {
            source.ClearSecrets();
            copy?.ClearSecrets();
        }
        await LoadPageAsync(session, _query, null, token);
    });

    private async void MoveEntry_Click(object? sender, RoutedEventArgs e)
    {
        var selected = _batchSelection.ToDictionary(item => item.Key, item => item.Value);
        if (selected.Count > 1 || (Entries.SelectedItem is not EntryRow && selected.Count == 1))
            await MoveEntriesBatchAsync(selected, restore: false);
        else if (Entries.SelectedItem is EntryRow row) await MoveEntryAsync(row, restore: false);
    }

    private async void RestoreEntry_Click(object? sender, RoutedEventArgs e)
    {
        var selected = _batchSelection.ToDictionary(item => item.Key, item => item.Value);
        if (selected.Count > 1 || (Entries.SelectedItem is not EntryRow && selected.Count == 1))
            await MoveEntriesBatchAsync(selected, restore: true);
        else if (Entries.SelectedItem is EntryRow row) await MoveEntryAsync(row, restore: true);
    }

    internal Task MoveEntryAsync(EntryRow row, bool restore) => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin != restore) return;
        var destinations = FolderChoices.Where(choice => choice.Folder is { IsRecycleBin: false }).ToArray();
        var destination = await ChooseDestinationAsync(destinations, restore ? "RestoreEntry" : "MoveEntryToFolder",
            restore ? "RestoreDestination" : "MoveDestination");
        if (!destination.HasValue) return;
        token.ThrowIfCancellationRequested();
        if (restore) await session.Storage.RestoreEntryAsync(row.Id, row.Revision, destination.Value, session.Crypto);
        else await session.Storage.MoveEntryAsync(row.Id, row.Revision, destination.Value, session.Crypto);
        ClearBatchSelection();
        await ReloadFolderAsync(session, destination, token);
        if (restore) StatusText.Text = Text("EntryRestored");
    });

    private async void DeleteEntry_Click(object? sender, RoutedEventArgs e)
    {
        var selected = _batchSelection.ToDictionary(item => item.Key, item => item.Value);
        if (selected.Count > 1 || (Entries.SelectedItem is not EntryRow && selected.Count == 1))
            await DeleteEntriesBatchAsync(selected);
        else if (Entries.SelectedItem is EntryRow row) await DeleteEntryAsync(row);
    }

    internal Task MoveEntriesBatchAsync(IReadOnlyDictionary<Guid, long> selected, bool restore) => RunOperationAsync(async token =>
    {
        if (_session is not { Storage.IsReadOnly: false } session || selected.Count < 1 || _query.OnlyRecycleBin != restore) return;
        var choices = FolderChoices.Where(choice => choice.Folder is { IsRecycleBin: false }).ToArray();
        var destination = await ChooseDestinationAsync(choices, restore ? "RestoreSelectedEntries" : "MoveSelectedEntries",
            restore ? "RestoreDestination" : "MoveDestination");
        if (!destination.HasValue) return;
        token.ThrowIfCancellationRequested();
        if (restore) await session.Storage.RestoreEntriesBatchAsync(selected, destination.Value, session.Crypto);
        else await session.Storage.MoveEntriesBatchAsync(selected, destination.Value, session.Crypto);
        ClearBatchSelection();
        await LoadPageAsync(session, _query with { GroupId = destination, OnlyRecycleBin = false, SearchText = "" }, null, token);
        SearchBox.Clear();
        if (restore) StatusText.Text = Text("EntriesRestored", selected.Count);
    });

    internal Task MoveEntriesBatchAsync(IReadOnlyList<EntryRow> rows, bool restore) =>
        MoveEntriesBatchAsync(rows.ToDictionary(row => row.Id, row => row.Revision), restore);

    internal Task DeleteEntriesBatchAsync(IReadOnlyDictionary<Guid, long> selected) => RunOperationAsync(async token =>
    {
        if (_session is not { Storage.IsReadOnly: false } session || selected.Count < 1) return;
        if (_query.OnlyRecycleBin)
        {
            if (!await ConfirmAsync(Text("DeleteSelectedEntries"), Text("BatchPermanentDeleteConfirm", selected.Count))) return;
            token.ThrowIfCancellationRequested();
            await session.Storage.DeleteEntriesBatchAsync(selected);
            ClearBatchSelection();
            await LoadPageAsync(session, _query, null, token);
            StatusText.Text = Text("EntriesDeleted", selected.Count);
        }
        else
        {
            if (!await ConfirmAsync(Text("MoveSelectedEntriesToTrash"), Text("BatchTrashConfirm", selected.Count))) return;
            token.ThrowIfCancellationRequested();
            await session.Storage.TrashEntriesBatchAsync(selected, Text("RecycleBin"), session.Crypto);
            ClearBatchSelection();
            await LoadPageAsync(session, _query, null, token);
            StatusText.Text = Text("EntriesTrashed", selected.Count);
        }
    });

    internal Task DeleteEntriesBatchAsync(IReadOnlyList<EntryRow> rows) =>
        DeleteEntriesBatchAsync(rows.ToDictionary(row => row.Id, row => row.Revision));

    internal Task DeleteEntryAsync(EntryRow row) => RunOperationAsync(async token =>
    {
        if (_session is not { } session) return;
        if (_query.OnlyRecycleBin)
        {
            if (!await ConfirmAsync(Text("Delete"), Text("TrashPermanentConfirm"))) return;
            token.ThrowIfCancellationRequested();
            await session.Storage.DeleteEntryAsync(row.Id, row.Revision);
        }
        else await session.Storage.TrashEntryAsync(row.Id, row.Revision, Text("RecycleBin"), session.Crypto);
        ClearBatchSelection();
        await LoadPageAsync(session, _query, null, token);
        StatusText.Text = Text(_query.OnlyRecycleBin ? "EntryDeleted" : "EntryTrashed");
    });

    private async void EmptyRecycleBin_Click(object? sender, RoutedEventArgs e) => await EmptyRecycleBinAsync();

    internal Task EmptyRecycleBinAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || !_query.OnlyRecycleBin || _query.GroupId != session.Metadata.RecycleBinGroupId) return;
        var contents = await session.Storage.LoadRecycleBinContentsAsync(session.Crypto, token);
        if (contents.Count == 0)
        {
            StatusText.Text = Text("TrashEmpty");
            return;
        }
        if (!await ConfirmAsync(Text("MenuEmptyTrash"), Text("TrashEmptyItemsConfirm", contents.Count))) return;
        token.ThrowIfCancellationRequested();
        await session.Storage.EmptyRecycleBinAsync(contents, session.Crypto, token);
        ClearBatchSelection();
        await LoadPageAsync(session, _query, null, token);
        StatusText.Text = Text("TrashCleared", contents.Count);
    });

    private async Task<Guid?> ChooseDestinationAsync(GroupChoice[] choices, string title, string label)
    {
        if (choices.Length == 0) return null;
        var dialog = new FolderDialog(Text, title, label, choices);
        return await ShowOwnedAsync(dialog) ? dialog.Destination : null;
    }

    private async Task ReloadFolderAsync(VaultSession session, Guid? folder, CancellationToken token)
    {
        ClearAdvancedSearch();
        await RefreshEntryQueryAsync(session, _query with { GroupId = folder, OnlyRecycleBin = false, SearchText = "" }, token);
        SearchBox.Clear();
    }
}
