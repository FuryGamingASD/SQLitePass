using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

[Collection("Avalonia headless")]
public sealed partial class AvaloniaVaultTests
{
    private sealed class HeadlessStartup
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    [Fact]
    public async Task OverrideUrlConfirmationPreviewsExactDestinationAndClearsAfterBothChoices()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var window = new VaultWindow(new AppSettings { Language = "en" }, useNativeSession: false, clipboard: null);
            window.Show();
            try
            {
                var destination = new Uri("http://127.0.0.1:51328/override/verify?marker=synthetic");
                async Task<bool> VerifyDecisionAsync(bool accept)
                {
                    Task<bool> operation = window.ConfirmOverrideUrlAsync(destination);
                    Window dialog = await FindDialogAsync<Window>(window, operation, timeout.Token);
                    TextBox preview = Assert.Single(dialog.GetLogicalDescendants().OfType<TextBox>());
                    Assert.True(preview.IsReadOnly);
                    Assert.Equal(destination.AbsoluteUri, preview.Text);
                    Button button = dialog.GetLogicalDescendants().OfType<Button>().Single(candidate =>
                        candidate.IsCancel == !accept);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(accept, await operation.WaitAsync(timeout.Token));
                    Assert.True(string.IsNullOrEmpty(preview.Text));
                    return true;
                }

                Assert.True(await VerifyDecisionAsync(accept: false));
                Assert.True(await VerifyDecisionAsync(accept: true));
            }
            finally { window.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task EntryEditorCanChangeTheKeePassAttachmentProtectionMarker()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var source = new PwEntry { Title = "Synthetic attachment marker" };
            source.Attachments.Add(new PwAttachment { EntryId = source.Id, FileName = "synthetic.bin", Data = [1, 2, 3] });
            source.Attachments.Add(new PwAttachment { EntryId = source.Id, FileName = "synthetic-protected.bin", Data = [4, 5, 6], IsProtected = true });
            using var draft = EntryEditDraft.Create(source);
            source.ClearSecrets();
            PwAttachment attachment = Assert.Single(draft.Current.Attachments);
            var editor = new EntryEditor(draft, (key, _) => key);
            Task<bool> operation = editor.ShowDialog<bool>(owner);
            editor.FindControl<ListBox>("Attachments")!.SelectedItem = attachment;
            var protection = editor.FindControl<CheckBox>("ProtectAttachment")!;
            Assert.True(protection.IsEnabled);
            Assert.False(protection.IsChecked);
            protection.IsChecked = true;
            Assert.True(attachment.IsProtected);
            var attachments = editor.FindControl<ListBox>("Attachments")!;
            var existingProtected = editor.FindControl<CheckBox>("ProtectAttachment")!;
            attachments.SelectedIndex = 1;
            Assert.True(existingProtected.IsChecked);
            existingProtected.IsChecked = false;
            attachments.SelectedIndex = 0;
            Assert.True(existingProtected.IsChecked);
            editor.FindControl<Button>("Save")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation.WaitAsync(timeout.Token));
            Assert.Equal(new[] { true, false }, draft.Current.Attachments.Select(item => item.IsProtected));
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task NewEntryUsesTheConfiguredAutomaticPasswordProfileWithoutSavingIt()
    {
        const string password = "Synthetic-auto-entry-profile!";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-auto-entry-");
        string path = Path.Combine(directory.FullName, "automatic.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        using var master = new MasterKey(password);
        try
        {
            await using (var vault = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin")) { }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var profile = new PasswordGeneratorProfile
                {
                    Name = "Automatic",
                    UseForNewEntries = true,
                    Options = new PasswordGeneratorOptions { UsePattern = true, Pattern = "H{12}" }
                };
                var window = new VaultWindow(settings, useNativeSession: false, clipboard: null,
                    loadPasswordGeneratorProfiles: () => [profile]);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();
                    Task savingDefaults = window.OpenVaultDefaultsAsync();
                    var defaults = await FindDialogAsync<VaultDefaultsWindow>(window, savingDefaults, timeout.Token);
                    defaults.FindControl<TextBox>("DatabaseName")!.Text = "Synthetic Avalonia database";
                    defaults.FindControl<TextBox>("DefaultUserName")!.Text = "synthetic-default-user";
                    defaults.FindControl<TextBox>("DatabaseDescription")!.Text = "Synthetic Avalonia database description";
                    defaults.FindControl<TextBox>("AutoTypeSequence")!.Text = "{USERNAME}{TAB}{PASSWORD}{ENTER}";
                    defaults.FindControl<TextBox>("HistoryMaxItems")!.Text = "3";
                    defaults.FindControl<TextBox>("HistoryMaxSizeMiB")!.Text = "1.5";
                    defaults.FindControl<TextBox>("MaintenanceHistoryDays")!.Text = "42";
                    defaults.FindControl<TextBox>("DatabaseColor")!.Text = "#123456";
                    defaults.FindControl<CheckBox>("ProtectTitle")!.IsChecked = true;
                    defaults.FindControl<CheckBox>("ProtectUserName")!.IsChecked = false;
                    defaults.FindControl<CheckBox>("ProtectPassword")!.IsChecked = true;
                    defaults.FindControl<CheckBox>("ProtectUrl")!.IsChecked = false;
                    defaults.FindControl<CheckBox>("ProtectNotes")!.IsChecked = false;
                    defaults.FindControl<TextBox>("MasterKeyChangeRec")!.Text = "30";
                    defaults.FindControl<TextBox>("MasterKeyChangeForce")!.Text = "90";
                    defaults.FindControl<CheckBox>("MasterKeyChangeForceOnce")!.IsChecked = true;
                    defaults.FindControl<ComboBox>("AutoTypeRule")!.SelectedIndex = 2;
                    defaults.FindControl<ComboBox>("SearchRule")!.SelectedIndex = 1;
                    defaults.FindControl<Button>("Save")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await savingDefaults;
                    Assert.False(defaults.RootDraft?.EnableAutoType);
                    Assert.True(defaults.RootDraft?.EnableSearching);
                    Assert.Equal("{USERNAME}{TAB}{PASSWORD}{ENTER}", defaults.RootDraft?.DefaultAutoTypeSequence);
                    Assert.Equal("Vault defaults saved.", window.FindControl<TextBlock>("StatusText")!.Text);
                    var root = window.FolderChoices.Single(choice => choice.Folder?.IsRoot == true).Folder!;
                    Assert.Equal("{USERNAME}{TAB}{PASSWORD}{ENTER}", root.DefaultAutoTypeSequence);
                    Assert.False(root.EnableAutoType);
                    Assert.True(root.EnableSearching);
                    await using (var persisted = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false)))
                    {
                        Assert.NotNull(persisted);
                        Assert.Equal("Synthetic Avalonia database", persisted!.Metadata.VaultName);
                        Assert.Equal("synthetic-default-user", persisted.Metadata.DefaultUserName);
                        Assert.Equal("Synthetic Avalonia database description", persisted.Metadata.Description);
                        Assert.Equal(3, persisted.Metadata.EffectiveHistoryMaxItems);
                        Assert.Equal(1_572_864L, persisted.Metadata.EffectiveHistoryMaxSize);
                        Assert.Equal(30, persisted.Metadata.KeePassMasterKeyChangeRec);
                        Assert.Equal(90, persisted.Metadata.KeePassMasterKeyChangeForce);
                        Assert.True(persisted.Metadata.KeePassMasterKeyChangeForceOnce);
                        Assert.Equal(42, persisted.Metadata.KeePassMaintenanceHistoryDays);
                        Assert.Equal("#123456", persisted.Metadata.KeePassDatabaseColor);
                        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password,
                            persisted.Metadata.KeePassMemoryProtection);
                        var persistedRoot = (await persisted.Storage.LoadAllGroupsAsync(persisted.Crypto)).Single(item => item.IsRoot);
                        Assert.Equal("{USERNAME}{TAB}{PASSWORD}{ENTER}", persistedRoot.DefaultAutoTypeSequence);
                    }
                    Task creating = window.OpenEditorAsync(null);
                    var editor = await FindDialogAsync<EntryEditor>(window, creating, timeout.Token);
                    string generated = editor.FindControl<TextBox>("Password")!.Text!;
                    Assert.Equal("synthetic-default-user", editor.FindControl<TextBox>("UserName")!.Text);
                    Assert.Equal(12, generated.Length);
                    Assert.All(generated, character => Assert.Contains(character, "0123456789ABCDEF"));
                    Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password,
                        editor.StandardFieldProtectionDraft);
                    editor.FindControl<Button>("Cancel")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await creating;
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
            }, timeout.Token);

            await using var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false));
            Assert.NotNull(reopened);
            Assert.Empty(await reopened!.Storage.LoadEntriesAsync(null, reopened.Crypto));

        }
        finally
        {
            string resolved = Path.GetFullPath(directory.FullName);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-auto-entry-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }

    [Fact]
    public async Task RequiredMasterKeyChangeKeepsVaultLockedWhenRotationIsCancelled()
    {
        const string password = "Synthetic-required-key-change";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-key-policy-");
        string path = Path.Combine(directory.FullName, "policy.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        using var master = new MasterKey(password);
        try
        {
            await using (var seed = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                await seed.Storage.SaveMasterKeyChangePolicyAsync(-1, -1, forceOnce: true, crypto: seed.Crypto);
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false, clipboard: null);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    Task opening = window.OpenVaultAsync();
                    var dialog = await FindDialogAsync<CredentialChangeDialog>(window, opening, timeout.Token);
                    while (!dialog.IsVisible) await Task.Delay(10, timeout.Token);
                    dialog.FindControl<Button>("CancelAction")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await opening;
                    bool visible = window.FindControl<Grid>("VaultPanel")!.IsVisible;
                    Assert.False(visible);
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
            }, timeout.Token);

            await using var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false));
            Assert.NotNull(reopened);
            Assert.True(reopened!.Metadata.KeePassMasterKeyChangeForceOnce);
        }
        finally
        {
            string resolved = Path.GetFullPath(directory.FullName);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-key-policy-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }

    [Fact]
    public async Task RequiredMasterKeyChangeRotatesCredentialBeforeUnlockingVault()
    {
        const string password = "Synthetic-required-key-change-original";
        const string replacementPassword = "Synthetic-required-key-change-replacement";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-key-policy-success-");
        string path = Path.Combine(directory.FullName, "policy.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        void AssertVaultFileReleased(string stage)
        {
            try
            {
                using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException error)
            {
                throw new Xunit.Sdk.XunitException($"The vault file remained open after {stage}: {error.Message}");
            }
        }
        async Task AssertVaultFileEventuallyReleasedAsync(string stage)
        {
            IOException? lastError = null;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                try
                {
                    using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    return;
                }
                catch (IOException error)
                {
                    lastError = error;
                    await Task.Delay(50);
                }
            }
            throw new Xunit.Sdk.XunitException($"The vault file remained open after {stage}: {lastError?.Message}");
        }
        using var master = new MasterKey(password);
        try
        {
            await using (var seed = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
                await seed.Storage.SaveMasterKeyChangePolicyAsync(-1, -1, forceOnce: true, crypto: seed.Crypto);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await using (var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup)))
            {
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false, clipboard: null);
                window.Show();
                try
                {
                    var passwordBox = window.FindControl<TextBox>("MasterPassword")!;
                    var vaultPanel = window.FindControl<Grid>("VaultPanel")!;
                    passwordBox.Text = password;
                    Task opening = window.OpenVaultAsync();
                    var dialog = await FindDialogAsync<CredentialChangeDialog>(window, opening, timeout.Token);
                    while (!dialog.IsVisible) await Task.Delay(10, timeout.Token);
                    dialog.FindControl<TextBox>("CurrentPassword")!.Text = password;
                    dialog.FindControl<TextBox>("ReplacementPassword")!.Text = replacementPassword;
                    dialog.FindControl<TextBox>("ConfirmationPassword")!.Text = replacementPassword;
                    dialog.Save_Click(null, new RoutedEventArgs());
                    await opening;
                    Assert.True(vaultPanel.IsVisible);

                    await window.LockVaultAsync();
                    AssertVaultFileReleased("locking after the required rotation");
                    passwordBox.Text = replacementPassword;
                    await window.OpenVaultAsync();
                    Assert.True(vaultPanel.IsVisible);
                    await window.LockVaultAsync();
                    AssertVaultFileReleased("locking after reopening with the replacement credential");
                    using (var replacementCheck = new MasterKey(replacementPassword))
                    {
                        await using var reopened = await VaultSession.OpenAsync(path, replacementCheck, settings,
                            () => Task.FromResult(false));
                        Assert.False(reopened!.Metadata.KeePassMasterKeyChangeForceOnce);
                    }
                    AssertVaultFileReleased("disposing the independent verification session");
                    passwordBox.Text = password;
                    await window.OpenVaultAsync();
                    Assert.False(vaultPanel.IsVisible);
                    AssertVaultFileReleased("rejecting the old credential");
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
                AssertVaultFileReleased("closing the desktop window after credential rejection");
                }, timeout.Token);
            }
            await AssertVaultFileEventuallyReleasedAsync("disposing the headless application session");

        }
        finally
        {
            string resolved = Path.GetFullPath(directory.FullName);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-key-policy-success-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }

    [Fact]
    public async Task SharedDesktopMovesTrashesAndRestoresMultipleSelectedEntries()
    {
        const string password = "Synthetic-batch-actions-password";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-batch-");
        string path = Path.Combine(directory.FullName, "batch.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        Guid[] originalIds = [];
        try
        {
            using var master = new MasterKey(password);
            await using (var vault = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                var general = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(group => group.Name == "General");
                await vault.Storage.SaveEntriesBatchAsync([
                    new PwEntry { GroupId = general.Id, Title = "Synthetic batch one", Password = "sample-one" },
                    new PwEntry { GroupId = general.Id, Title = "Synthetic batch two", Password = "sample-two" }
                ], vault.Crypto);
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false);
                var entries = window.FindControl<ListBox>("Entries")!;
                GroupChoice Folder(string name) => window.FolderChoices.Single(choice => choice.Folder?.Name == name);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();
                    await NameFolderAsync(window, "Work", rename: false, timeout.Token);
                    await window.SelectGroupAsync(Folder("General"));
                    var selected = entries.Items.OfType<EntryRow>().ToArray();
                    Assert.Equal(2, selected.Length);
                    originalIds = selected.Select(row => row.Id).ToArray();
                    var selectedItems = entries.SelectedItems ?? throw new InvalidOperationException("The multiple-selection collection is unavailable.");
                    selectedItems.Add(selected[0]);
                    selectedItems.Add(selected[1]);
                    Assert.Equal(2, selectedItems.Count);
                    Assert.False(window.FindControl<MenuItem>("EditEntryCommand")!.IsEnabled);
                    Assert.False(window.FindControl<MenuItem>("DuplicateEntry")!.IsEnabled);
                    Assert.False(window.FindControl<MenuItem>("CopyPassword")!.IsEnabled);
                    Assert.True(window.FindControl<MenuItem>("MoveEntryCommand")!.IsEnabled);

                    await ChooseFolderAsync(window, window.MoveEntriesBatchAsync(selected, restore: false), "Work", timeout.Token);
                    await window.SelectGroupAsync(Folder("Work"));
                    var moved = entries.Items.OfType<EntryRow>().ToArray();
                    Assert.Equal(2, moved.Length);

                    await ConfirmAsync(window, window.DeleteEntriesBatchAsync(moved), accept: true, timeout.Token);
                    await window.SelectGroupAsync(Folder("Recycle bin"));
                    var trashed = entries.Items.OfType<EntryRow>().ToArray();
                    Assert.Equal(2, trashed.Length);

                    await ChooseFolderAsync(window, window.MoveEntriesBatchAsync(trashed, restore: true), "General", timeout.Token);
                    await window.SelectGroupAsync(Folder("General"));
                    Assert.Equal(2, entries.Items.Count);
                    Assert.Equal(originalIds.Order(), entries.Items.OfType<EntryRow>().Select(row => row.Id).Order());

                    var restoredRows = entries.Items.OfType<EntryRow>().ToArray();
                    var restoredSelection = entries.SelectedItems ?? throw new InvalidOperationException("The multiple-selection collection is unavailable.");
                    restoredSelection.Clear();
                    foreach (var row in restoredRows) restoredSelection.Add(row);
                    await ConfirmAsync(window, window.DeleteEntriesBatchAsync(restoredRows), accept: true, timeout.Token);
                    await window.SelectGroupAsync(Folder("Recycle bin"));
                    var finalTrash = entries.Items.OfType<EntryRow>().ToArray();
                    Assert.Equal(2, finalTrash.Length);
                    await ConfirmAsync(window, window.DeleteEntriesBatchAsync(finalTrash), accept: true, timeout.Token);
                    Assert.Empty(entries.Items);
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
                return true;
            }, timeout.Token);
            await using var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false));
            Assert.NotNull(reopened);
            var restored = await reopened.Storage.LoadSnapshotAsync(reopened.Crypto, includeDetails: false);
            try
            {
                Assert.Empty(restored.Entries);
            }
            finally { foreach (var entry in restored.Entries) entry.ClearSecrets(); }
        }
        finally
        {
            string resolved = Path.GetFullPath(directory.FullName);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-batch-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid batch-operation test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }

    [Fact]
    public async Task SharedDesktopBatchEditorAppliesCheckedFieldsAndPreservesMixedValuesAndDetails()
    {
        const string password = "Synthetic-batch-editor-password";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-batch-edit-");
        string path = Path.Combine(directory.FullName, "batch-edit.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        Guid batchIconUuid = Guid.NewGuid();
        try
        {
            using var master = new MasterKey(password);
            await using (var seed = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                var general = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(group => group.Name == "General");
                var batchIcon = new PwCustomIcon { Uuid = batchIconUuid, Name = "Batch icon", Data = [137, 80, 78, 71] };
                await seed.Storage.SaveCustomIconsAsync([batchIcon]);
                var first = new PwEntry { GroupId = general.Id, Title = "Before one", UserName = "alice", Password = "first-secret", AutoTypeEnabled = false };
                first.CustomFields.Add(new PwCustomField { Key = "Recovery", Value = "protected detail", IsProtected = true });
                first.Attachments.Add(new PwAttachment { FileName = "fixture.bin", Data = [7, 8, 9] });
                first.History.Add(first.CreateHistorySnapshot());
                var second = new PwEntry { GroupId = general.Id, Title = "Before two", UserName = "bob", Password = "second-secret", AutoTypeEnabled = true };
                second.CustomFields.Add(new PwCustomField { Key = "Recovery", Value = "public detail", IsProtected = false });
                second.History.Add(second.CreateHistorySnapshot());
                await seed.Storage.SaveEntriesBatchAsync([first, second], seed.Crypto);
                first.ClearSecrets(); second.ClearSecrets();
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();
                    var entries = window.FindControl<ListBox>("Entries")!;
                    var rows = entries.Items.OfType<EntryRow>().ToArray();
                    Assert.Equal(2, rows.Length);
                    var selected = entries.SelectedItems!;
                    selected.Add(rows[0]); selected.Add(rows[1]);
                    Assert.True(window.FindControl<MenuItem>("BatchEditEntriesCommand")!.IsEnabled);

                    Task editing = window.EditSelectedEntriesAsync();
                    var editor = await FindDialogAsync<BatchEntryEditor>(window, editing, timeout.Token);
                    Assert.Contains("2", editor.FindControl<TextBlock>("Summary")!.Text);
                    Assert.False(editor.FindControl<TextBox>("TitleValue")!.IsEnabled);
                    editor.FindControl<CheckBox>("ApplyTitle")!.IsChecked = true;
                    editor.FindControl<TextBox>("TitleValue")!.Text = "Shared title";
                    editor.FindControl<CheckBox>("ApplyPassword")!.IsChecked = true;
                    editor.FindControl<TextBox>("PasswordValue")!.Text = "";
                    Assert.True(editor.FindControl<TextBox>("PasswordValue")!.IsEnabled);
                    var passwordCopy = new RoutedEventArgs(TextBox.CopyingToClipboardEvent);
                    editor.FindControl<TextBox>("PasswordValue")!.RaiseEvent(passwordCopy);
                    Assert.True(passwordCopy.Handled);
                    editor.FindControl<CheckBox>("ApplyOverrideUrl")!.IsChecked = true;
                    editor.FindControl<TextBox>("OverrideUrlValue")!.Text = "https://alternate.example/{URL:HOST}";
                    editor.FindControl<CheckBox>("ApplyIcon")!.IsChecked = true;
                    editor.FindControl<ComboBox>("IconIndexValue")!.SelectedIndex = 12;
                    editor.FindControl<CheckBox>("ApplyCustomIcon")!.IsChecked = true;
                    editor.FindControl<ComboBox>("CustomIconValue")!.SelectedIndex = 1;
                    editor.FindControl<CheckBox>("ApplyForegroundColor")!.IsChecked = true;
                    editor.FindControl<TextBox>("ForegroundColorValue")!.Text = "#123456";
                    editor.FindControl<CheckBox>("ApplyBackgroundColor")!.IsChecked = true;
                    editor.FindControl<TextBox>("BackgroundColorValue")!.Text = "";
                    editor.FindControl<CheckBox>("ApplyStandardFieldProtection")!.IsChecked = true;
                    editor.FindControl<CheckBox>("ProtectTitleValue")!.IsChecked = true;
                    editor.FindControl<CheckBox>("ProtectPasswordValue")!.IsChecked = true;
                    editor.FindControl<CheckBox>("ProtectUrlValue")!.IsChecked = true;
                    editor.FindControl<CheckBox>("ApplyAutoTypeAssociations")!.IsChecked = true;
                    editor.FindControl<Button>("EditAutoTypeAssociations")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var associationDialog = await FindDialogAsync<AutoTypeAssociationsDialog>(editor, editing, timeout.Token);
                    associationDialog.GetLogicalDescendants().OfType<Button>()
                        .Single(button => Equals(button.Content, "AutoTypeAddAssociation"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    associationDialog.GetLogicalDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "WindowPattern").Text = "Portal*";
                    associationDialog.GetLogicalDescendants().OfType<TextBox>().Single(textBox => textBox.Name == "WindowSequence").Text = "{PASSWORD}{ENTER}";
                    associationDialog.GetLogicalDescendants().OfType<Button>()
                        .Single(button => Equals(button.Content, "Ok"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    editor.FindControl<CheckBox>("ApplyAutoTypeTwoChannel")!.IsChecked = true;
                    editor.FindControl<CheckBox>("AutoTypeTwoChannelValue")!.IsChecked = true;
                    editor.FindControl<CheckBox>("ApplyAutoTypeModifiers")!.IsChecked = true;
                    editor.FindControl<CheckBox>("AutoTypeModifiersValue")!.IsChecked = true;
                    editor.FindControl<CheckBox>("ApplyAutoTypeEnterAlias")!.IsChecked = true;
                    editor.FindControl<CheckBox>("AutoTypeEnterAliasValue")!.IsChecked = true;
                    editor.FindControl<CheckBox>("ApplyCustomField")!.IsChecked = true;
                    editor.FindControl<TextBox>("CustomFieldKey")!.Text = "Recovery";
                    var customFieldValue = editor.FindControl<TextBox>("CustomFieldValue")!;
                    customFieldValue.Text = "shared recovery detail";
                    editor.FindControl<CheckBox>("ProtectExistingCustomField")!.IsChecked = true;
                    Assert.True(editor.FindControl<CheckBox>("ApplyCustomField")!.IsChecked == true);
                    Assert.Equal("shared recovery detail", customFieldValue.Text);
                    Assert.True(editor.FindControl<StackPanel>("CustomFieldEditor")!.IsEnabled);
                    Assert.Equal("Recovery", editor.FindControl<TextBox>("CustomFieldKey")!.Text);
                    Assert.Equal(0, editor.FindControl<ComboBox>("CustomFieldAction")!.SelectedIndex);
                    Assert.True(editor.FindControl<Button>("Apply")!.IsEnabled);
                    EntryBatchEditPatch? submittedPatch = null;
                    editor.Closing += (_, _) => submittedPatch = editor.Patch;
                    var customFieldCopy = new RoutedEventArgs(TextBox.CopyingToClipboardEvent);
                    customFieldValue.RaiseEvent(customFieldCopy);
                    Assert.True(customFieldCopy.Handled);
                    editor.FindControl<CheckBox>("ApplyExpiry")!.IsChecked = true;
                    var expiryEnabled = editor.FindControl<CheckBox>("ExpiryEnabledValue")!;
                    expiryEnabled.IsChecked = true;
                    var expiryPicker = editor.FindControl<DatePicker>("ExpiryDateValue")!;
                    expiryPicker.SelectedDate = null;
                    Assert.False(editor.FindControl<Button>("Apply")!.IsEnabled);
                    var expiryDate = new DateTime(2027, 6, 15);
                    expiryPicker.SelectedDate = new DateTimeOffset(expiryDate, TimeSpan.Zero);
                    Assert.True(editor.FindControl<StackPanel>("ExpiryEditor")!.IsEnabled);
                    Assert.True(expiryEnabled.IsEnabled);
                    Assert.True(expiryPicker.IsEnabled);
                    Assert.True(editor.FindControl<Button>("Apply")!.IsEnabled);
                    EntryBatchExpiryChange? submittedExpiry = null;
                    editor.Closing += (_, _) => submittedExpiry = editor.Patch?.ExpiryChange;
                    editor.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal("Recovery", submittedPatch?.CustomFieldChange?.Key);
                    Assert.Equal("shared recovery detail", submittedPatch?.CustomFieldChange?.Value);
                    Assert.Equal(EntryBatchCustomFieldAction.SetOrAdd, submittedPatch?.CustomFieldChange?.Action);
                    Assert.True(submittedPatch?.CustomFieldChange?.ProtectExistingField);
                    Assert.Equal("https://alternate.example/{URL:HOST}", submittedPatch?.OverrideUrl);
                    Assert.Equal(12, submittedPatch?.IconIndex);
                    Assert.Equal(batchIconUuid, submittedPatch?.CustomIconUuid);
                    Assert.Equal("#123456", submittedPatch?.ForegroundColor);
                    Assert.Equal(string.Empty, submittedPatch?.BackgroundColor);
                    Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password | PwStandardFieldProtection.Url,
                        submittedPatch?.StandardFieldProtection);
                    Assert.Equal("Portal*", Assert.Single(submittedPatch?.AutoTypeAssociations ?? []).Window);
                    Assert.Equal("{PASSWORD}{ENTER}", Assert.Single(submittedPatch?.AutoTypeAssociations ?? []).Sequence);
                    Assert.True(submittedPatch?.AutoTypeTwoChannel);
                    Assert.True(submittedPatch?.AutoTypeUseKeePassModifiers);
                    Assert.True(submittedPatch?.AutoTypeUseKeePassEnterAlias);
                    Assert.Equal(expiryDate, submittedExpiry?.ExpiryDate);
                    await editing;
                    Assert.Empty(editor.FindControl<TextBox>("PasswordValue")!.Text!);
                    Assert.Empty(editor.FindControl<TextBox>("CustomFieldValue")!.Text!);
                    Assert.Equal("Updated 2 entries.", window.FindControl<TextBlock>("StatusText")!.Text);
                    Assert.All(entries.Items.OfType<EntryRow>(), row => Assert.Equal("Shared title", row.Title));

                    var refreshedRows = entries.Items.OfType<EntryRow>().ToArray();
                    entries.SelectedItems!.Add(refreshedRows[0]);
                    entries.SelectedItems.Add(refreshedRows[1]);
                    Task clearing = window.EditSelectedEntriesAsync();
                    var clearEditor = await FindDialogAsync<BatchEntryEditor>(window, clearing, timeout.Token);
                    clearEditor.FindControl<CheckBox>("ApplyExpiry")!.IsChecked = true;
                    Assert.False(clearEditor.FindControl<CheckBox>("ExpiryEnabledValue")!.IsChecked == true);
                    Assert.True(clearEditor.FindControl<Button>("Apply")!.IsEnabled);
                    EntryBatchExpiryChange? clearedExpiry = null;
                    clearEditor.Closing += (_, _) => clearedExpiry = clearEditor.Patch?.ExpiryChange;
                    clearEditor.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await clearing;
                    Assert.NotNull(clearedExpiry);
                    Assert.Null(clearedExpiry!.ExpiryDate);
                }
                finally
                {
                    await window.LockVaultAsync();
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
            }, timeout.Token);

        }
        finally
        {
            await DeleteTemporaryVaultDirectoryAsync(directory.FullName, "SQLitePass-batch-edit-");
        }
    }


    [Fact]
    public async Task SharedDesktopBatchEditorKeepsSelectionAcrossPages()
    {
        const string password = "Synthetic-cross-page-selection";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-cross-page-");
        string path = Path.Combine(directory.FullName, "cross-page.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        try
        {
            using var master = new MasterKey(password);
            await using (var seed = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                var general = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(group => group.Name == "General");
                var entries = Enumerable.Range(0, 201)
                    .Select(index => new PwEntry { GroupId = general.Id, Title = $"Entry {index:D3}" })
                    .ToArray();
                await seed.Storage.SaveEntriesBatchAsync(entries, seed.Crypto);
                foreach (var entry in entries) entry.ClearSecrets();
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();
                    var entries = window.FindControl<ListBox>("Entries")!;
                    Assert.Equal(200, entries.Items.Count);
                    entries.RaiseEvent(new KeyEventArgs
                    {
                        RoutedEvent = InputElement.KeyDownEvent,
                        Key = Key.A,
                        KeyModifiers = KeyModifiers.Control
                    });
                    Assert.Equal(200, entries.SelectedItems!.Count);
                    window.FindControl<Button>("ClearEntrySelection")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Empty(entries.SelectedItems);
                    var firstPageEntry = Assert.IsType<EntryRow>(entries.Items[0]);
                    entries.SelectedItems!.Add(firstPageEntry);
                    Assert.Equal("1 selected", window.FindControl<TextBlock>("SelectionCount")!.Text);

                    var nextPage = window.FindControl<Button>("NextPage")!;
                    Assert.True(nextPage.IsEnabled);
                    nextPage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (entries.Items.Count != 1) await Task.Delay(10, timeout.Token);
                    Assert.Equal("1 selected", window.FindControl<TextBlock>("SelectionCount")!.Text);
                    entries.RaiseEvent(new KeyEventArgs
                    {
                        RoutedEvent = InputElement.KeyDownEvent,
                        Key = Key.A,
                        KeyModifiers = KeyModifiers.Control
                    });
                    Assert.Equal("2 selected", window.FindControl<TextBlock>("SelectionCount")!.Text);
                    Assert.True(window.FindControl<MenuItem>("BatchEditEntriesCommand")!.IsEnabled);

                    Task editing = window.EditSelectedEntriesAsync();
                    var editor = await FindDialogAsync<BatchEntryEditor>(window, editing, timeout.Token);
                    Assert.Contains("2", editor.FindControl<TextBlock>("Summary")!.Text);
                    editor.FindControl<CheckBox>("ApplyTitle")!.IsChecked = true;
                    editor.FindControl<TextBox>("TitleValue")!.Text = "Shared cross-page title";
                    editor.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await editing;
                    Assert.Equal("Updated 2 entries.", window.FindControl<TextBlock>("StatusText")!.Text);
                    Assert.Equal("", window.FindControl<TextBlock>("SelectionCount")!.Text);
                    Assert.False(window.FindControl<MenuItem>("BatchEditEntriesCommand")!.IsEnabled);

                    entries.SelectedItems!.Add(Assert.IsType<EntryRow>(entries.Items[0]));
                    window.FindControl<TextBox>("SearchBox")!.Text = "Entry 150";
                    await window.SearchAsync();
                    Assert.Single(entries.Items);
                    Assert.Equal("", window.FindControl<TextBlock>("SelectionCount")!.Text);
                    entries.SelectedItems!.Add(Assert.IsType<EntryRow>(entries.Items[0]));
                    var clearSelection = window.FindControl<Button>("ClearEntrySelection")!;
                    Assert.True(clearSelection.IsVisible);
                    clearSelection.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.False(clearSelection.IsVisible);
                    Assert.Empty(entries.SelectedItems);
                    var selected = Assert.IsType<EntryRow>(entries.Items[0]);
                    entries.SelectedItems!.Add(selected);
                    using (var external = new SqliteStorageProvider(path, enableBackup: false))
                    {
                        var metadata = (await external.LoadVaultMetadataAsync())!;
                        using var crypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64),
                            metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
                        var changed = await external.LoadEntryAsync(selected.Id, crypto);
                        try { changed.Notes = "synthetic concurrent update"; await external.SaveEntryAsync(changed, crypto); }
                        finally { changed.ClearSecrets(); }
                    }
                    await window.SearchAsync();
                    Assert.Empty(entries.SelectedItems);
                    Assert.Equal("", window.FindControl<TextBlock>("SelectionCount")!.Text);
                }
                finally
                {
                    await window.LockVaultAsync();
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
            }, timeout.Token);
        }
        finally
        {
            await DeleteTemporaryVaultDirectoryAsync(directory.FullName, "SQLitePass-cross-page-");
        }
    }


    [Fact]
    public async Task SharedDesktopRejectsBadCredentialsAndClearsThePageOnLock()
    {
        const string password = "Synthetic-only-Passphrase-2026!";
        string directory = Directory.CreateTempSubdirectory("SQLitePass-Avalonia-").FullName;
        string path = Path.Combine(directory, "synthetic.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        Guid editedEntryId = Guid.Empty;
        try
        {
            using var master = new MasterKey(password);
            await using (var vault = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                var group = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(item => item.Name == "General");
                await vault.Storage.SaveEntriesBatchAsync([
                    new PwEntry { GroupId = group.Id, Title = "Synthetic mail", UserName = "mail-user", Password = "sample-mail", ExpiryDate = DateTime.Today.AddDays(-1) },
                    new PwEntry { GroupId = group.Id, Title = "Synthetic portal", UserName = "portal-user", Password = "sample-portal", Tags = "demo" },
                    new PwEntry { GroupId = vault.Metadata.RecycleBinGroupId!.Value, Title = "Synthetic deleted entry" }
                ], vault.Crypto);
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings);
                var passwordBox = window.FindControl<TextBox>("MasterPassword")!;
                var vaultPanel = window.FindControl<Grid>("VaultPanel")!;
                var entryList = window.FindControl<ListBox>("Entries")!;
                window.Show();
                try
                {
                    passwordBox.Text = "incorrect synthetic password";
                    await window.OpenVaultAsync();
                    Assert.False(vaultPanel.IsVisible);
                    Assert.Contains("credential", window.FindControl<TextBlock>("StatusText")!.Text!, StringComparison.OrdinalIgnoreCase);
                    Assert.True(string.IsNullOrEmpty(passwordBox.Text));

                    passwordBox.Text = password;
                    await window.OpenVaultAsync();
                    Assert.True(vaultPanel.IsVisible);
                    Assert.Equal(2, entryList.Items.Count);
                    var groups = window.FindControl<TreeView>("Groups")!;
                    var replacedRows = entryList.Items.OfType<EntryRow>().ToArray();
                    await window.SelectGroupAsync(window.FolderChoices.Single(item => item.Folder?.IsRoot == true));
                    Assert.Equal(2, entryList.Items.Count);
                    Assert.All(replacedRows, row => Assert.True(string.IsNullOrEmpty(row.Title) &&
                        string.IsNullOrEmpty(row.UserName) && string.IsNullOrEmpty(row.Url) && string.IsNullOrEmpty(row.Notes)));
                    var tag = window.FindControl<TextBox>("TagFilter")!;
                    tag.Text = "de";
                    await window.SearchAsync();
                    Assert.Empty(entryList.Items);
                    tag.Text = "DEMO";
                    await window.SearchAsync();
                    Assert.Equal("Synthetic portal", Assert.IsType<EntryRow>(Assert.Single(entryList.Items)).Title);
                    tag.Clear();
                    var expiry = window.FindControl<ComboBox>("ExpiryFilter")!;
                    expiry.SelectedIndex = 1;
                    while (entryList.Items.OfType<EntryRow>().SingleOrDefault()?.Title != "Synthetic mail")
                        await Task.Delay(10, timeout.Token);
                    expiry.SelectedIndex = 0;
                    while (entryList.Items.Count != 2) await Task.Delay(10, timeout.Token);
                    await window.SelectGroupAsync(window.FolderChoices.Single(item => item.IsRecycleBin));
                    Assert.Equal("Synthetic deleted entry", Assert.IsType<EntryRow>(Assert.Single(entryList.Items)).Title);
                    await window.SelectGroupAsync(window.FolderChoices.Single(item => !item.Id.HasValue));
                    Assert.Equal(2, entryList.Items.Count);
                    var quickSearch = window.FindControl<TextBox>("SearchBox")!;
                    quickSearch.Text = "//^Synthetic portal$//";
                    await window.SearchAsync();
                    Assert.Equal("Synthetic portal", Assert.IsType<EntryRow>(Assert.Single(entryList.Items)).Title);
                    quickSearch.Text = "//[//";
                    await window.SearchAsync();
                    Assert.Empty(entryList.Items);
                    Assert.Equal("Check the selected fields and expression. Lookarounds and backreferences are unsupported.",
                        window.FindControl<TextBlock>("StatusText")!.Text);
                    quickSearch.Clear();
                    await window.SearchAsync();
                    Assert.Equal(2, entryList.Items.Count);
                    window.FindControl<Button>("AdvancedSearch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var invalidXPath = await FindDialogAsync<AdvancedSearchDialog>(window, Task.Delay(Timeout.Infinite, timeout.Token), timeout.Token);
                    invalidXPath.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "SearchExpression").Text = "//Entry[kp:matches('a', '[')]";
                    invalidXPath.GetVisualDescendants().OfType<ComboBox>().First().SelectedIndex = 2;
                    invalidXPath.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Apply search"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (window.FindControl<TextBlock>("StatusText")!.Text != "Check the selected fields and expression. Lookarounds and backreferences are unsupported.")
                        await Task.Delay(10, timeout.Token);
                    Assert.Empty(entryList.Items);
                    window.FindControl<Button>("ResetFilters")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (entryList.Items.Count != 2 || !entryList.IsEnabled) await Task.Delay(10, timeout.Token);
                    window.FindControl<Button>("AdvancedSearch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var searchDialog = await FindDialogAsync<AdvancedSearchDialog>(window, Task.Delay(Timeout.Infinite, timeout.Token), timeout.Token);
                    var searchFields = searchDialog.GetVisualDescendants().OfType<CheckBox>().Select(box => box.Content?.ToString()).ToArray();
                    Assert.Contains("Direct parent group name", searchFields);
                    Assert.Contains("Group path", searchFields);
                    Assert.Contains("Entry UUID", searchFields);
                    Assert.Contains("Entry and inherited tags", searchFields);
                    Assert.Contains("Entry and group icons", searchFields);
                    Assert.Contains("Entry foreground and background colors", searchFields);
                    Assert.Contains("Entry and group timestamps", searchFields);
                    Assert.Contains("URL override", searchFields);
                    Assert.Contains("Entry custom metadata", searchFields);
                    Assert.Contains("Group custom metadata", searchFields);
                    Assert.Contains("Group Auto-Type and search settings", searchFields);
                    var searchInput = searchDialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "SearchExpression");
                    searchInput.Text = "^Synthetic mail$";
                    searchDialog.GetVisualDescendants().OfType<ComboBox>().First().SelectedIndex = 1;
                    searchDialog.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Apply search"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (entryList.Items.Count != 1 || entryList.Items.OfType<EntryRow>().FirstOrDefault()?.Title != "Synthetic mail")
                        await Task.Delay(10, timeout.Token);
                    Assert.True(window.FindControl<TextBox>("SearchBox")!.IsReadOnly);
                    window.FindControl<Button>("ResetFilters")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (entryList.Items.Count != 2 || !entryList.IsEnabled) await Task.Delay(10, timeout.Token);
                    Assert.False(window.FindControl<TextBox>("SearchBox")!.IsReadOnly);
                    window.FindControl<TextBox>("SearchBox")!.Text = "portal";
                    await window.SearchAsync();
                    var row = Assert.IsType<EntryRow>(Assert.Single(entryList.Items));
                    Assert.Equal("Synthetic portal", row.Title);
                    editedEntryId = row.Id;

                    var editing = window.OpenEditorAsync(row);
                    var editor = await FindDialogAsync<EntryEditor>(window, editing, timeout.Token);
                    editor.FindControl<TextBox>("UserName")!.Text = "edited-portal-user";
                    editor.Save_Click(null, new Avalonia.Interactivity.RoutedEventArgs());
                    await editing;
                    Assert.Equal("edited-portal-user", Assert.IsType<EntryRow>(Assert.Single(entryList.Items)).UserName);
                    Assert.True(string.IsNullOrEmpty(editor.FindControl<TextBox>("Password")!.Text));

                    row = Assert.IsType<EntryRow>(Assert.Single(entryList.Items));
                    editing = window.OpenEditorAsync(row);
                    editor = await FindDialogAsync<EntryEditor>(window, editing, timeout.Token);
                    editor.FindControl<TextBox>("UserName")!.Text = "discarded-user";

                    entryList.SelectedItems!.Add(row);
                    Assert.Equal("1 selected", window.FindControl<TextBlock>("SelectionCount")!.Text);
                    var lockedRows = entryList.Items.OfType<EntryRow>().ToArray();
                    await window.LockVaultAsync();
                    await editing;
                    Assert.All(lockedRows, row => Assert.True(string.IsNullOrEmpty(row.Title) &&
                        string.IsNullOrEmpty(row.UserName) && string.IsNullOrEmpty(row.Url) && string.IsNullOrEmpty(row.Notes)));
                    Assert.False(vaultPanel.IsVisible);
                    Assert.False(editor.IsVisible);
                    Assert.Empty(entryList.Items);
                    Assert.Empty(entryList.SelectedItems);
                    Assert.Equal("", window.FindControl<TextBlock>("SelectionCount")!.Text);
                    Assert.Empty(groups.Items);
                    Assert.True(string.IsNullOrEmpty(passwordBox.Text));
                    Assert.True(string.IsNullOrEmpty(window.FindControl<TextBox>("SearchBox")!.Text));
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
                return true;
            }, timeout.Token);

            await using var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false));
            Assert.NotNull(reopened);
            var saved = await reopened.Storage.LoadEntryAsync(editedEntryId, reopened.Crypto);
            try
            {
                Assert.Equal("edited-portal-user", saved.UserName);
                Assert.Equal("portal-user", Assert.Single(saved.History).UserName);
            }
            finally { saved.ClearSecrets(); }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task SharedDesktopMovesFolderEntriesToTrashAndRestoresThemToTheChosenDestination()
    {
        const string password = "Synthetic-folder-workflow!";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-Avalonia-");
        string path = Path.Combine(directory.FullName, "folders.kpd");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        Guid entryId;
        try
        {
            using var master = new MasterKey(password);
            await using (var vault = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                var general = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(folder => folder.Name == "General");
                var entry = new PwEntry { GroupId = general.Id, Title = "Synthetic entry", Password = "test-only" };
                entryId = entry.Id;
                try { await vault.Storage.SaveEntryAsync(entry, vault.Crypto); }
                finally { entry.ClearSecrets(); }
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings);
                var groups = window.FindControl<TreeView>("Groups")!;
                var entries = window.FindControl<ListBox>("Entries")!;
                GroupChoice Folder(string name) => window.FolderChoices.Single(choice => choice.Folder?.Name == name);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();

                    await NameFolderAsync(window, "Archive", false, timeout.Token,
                        groupNotes: "synthetic Avalonia group notes", groupTags: "finance;work");
                    Assert.Equal("synthetic Avalonia group notes", Folder("Archive").Folder!.Notes);
                    Assert.Equal("finance;work", Folder("Archive").Folder!.Tags);
                    await NameFolderAsync(window, "Projects", false, timeout.Token);
                    await NameFolderAsync(window, "Work", true, timeout.Token, "{USERNAME}{ENTER}", false, true);
                    Assert.Equal("{USERNAME}{ENTER}", Folder("Work").Folder!.DefaultAutoTypeSequence);
                    Assert.False(Folder("Work").Folder!.EnableAutoType);
                    Assert.True(Folder("Work").Folder!.EnableSearching);
                    Assert.Equal(Folder("Archive").Id, Folder("Work").Folder!.ParentId);
                    await ChooseFolderAsync(window, window.MoveFolderAsync(), "General", timeout.Token);
                    Assert.Equal(Folder("General").Id, Folder("Work").Folder!.ParentId);
                    await ChooseFolderAsync(window, window.MoveFolderAsync(), "Archive", timeout.Token);
                    await window.SelectGroupAsync(Folder("Archive"));
                    await NameFolderAsync(window, "Inbox", false, timeout.Token);
                    await window.ReorderFolderAsync(moveDown: false);
                    Assert.True(Folder("Archive").Children.First().Id == Folder("Inbox").Id);

                    await window.SelectGroupAsync(Folder("General"));
                    var entry = Assert.IsType<EntryRow>(Assert.Single(entries.Items));
                    await window.DuplicateEntryAsync(entry);
                    var copy = entries.Items.OfType<EntryRow>().Single(row => row.Title == "Synthetic entry - Copy");
                    Assert.NotEqual(entry.Id, copy.Id);
                    await ChooseFolderAsync(window, window.MoveEntryAsync(entry, restore: false), "Work", timeout.Token);
                    Assert.Equal(entryId, Assert.IsType<EntryRow>(Assert.Single(entries.Items)).Id);

                    await window.SelectGroupAsync(Folder("Archive"));
                    await ConfirmAsync(window, window.DeleteFolderAsync(), false, timeout.Token);
                    Assert.NotNull(Folder("Work"));
                    await ConfirmAsync(window, window.DeleteFolderAsync(), true, timeout.Token);
                    Assert.True(Folder("Archive").Folder!.IsRecycleBin);
                    Assert.True(Folder("Work").Folder!.IsRecycleBin);
                    Assert.True(Folder("Inbox").Folder!.IsRecycleBin);

                    await window.SelectGroupAsync(Folder("Recycle bin"));
                    var recoverable = Assert.IsType<EntryRow>(Assert.Single(entries.Items));
                    Assert.Equal(entryId, recoverable.Id);
                    await ChooseFolderAsync(window, window.MoveEntryAsync(recoverable, restore: true), "General", timeout.Token);
                    var restored = entries.Items.OfType<EntryRow>().Single(row => row.Id == entryId);
                    await window.SelectGroupAsync(Folder("Archive"));
                    await ChooseFolderAsync(window, window.RestoreFolderAsync(), "General", timeout.Token);
                    Assert.False(Folder("Archive").Folder!.IsRecycleBin);
                    Assert.False(Folder("Work").Folder!.IsRecycleBin);
                    await window.DeleteEntryAsync(copy);
                    await window.SelectGroupAsync(Folder("Recycle bin"));
                    Assert.Equal(copy.Id, Assert.IsType<EntryRow>(Assert.Single(entries.Items)).Id);
                    await ConfirmAsync(window, window.EmptyRecycleBinAsync(), true, timeout.Token);
                    Assert.Empty(entries.Items);
                    Assert.True(restored.Revision > entry.Revision);
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
                return true;
            }, timeout.Token);

            await using var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false));
            Assert.NotNull(reopened);
            var saved = await reopened.Storage.LoadEntryAsync(entryId, reopened.Crypto);
            try
            {
                Assert.Equal("test-only", saved.Password);
                Assert.Equal("General", (await reopened.Storage.LoadAllGroupsAsync(reopened.Crypto)).Single(folder => folder.Id == saved.GroupId).Name);
            }
            finally { saved.ClearSecrets(); }
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task NameFolderAsync(VaultWindow window, string name, bool rename, CancellationToken token,
        string? defaultAutoTypeSequence = null, bool? enableAutoType = null, bool? enableSearching = null,
        string? groupNotes = null, string? groupTags = null)
    {
        var operation = window.OpenFolderEditorAsync(rename);
        var dialog = await FindDialogAsync<FolderDialog>(window, operation, token);
        dialog.FindControl<TextBox>("FolderName")!.Text = name;
        if (defaultAutoTypeSequence != null)
            dialog.FindControl<TextBox>("DefaultAutoTypeSequence")!.Text = defaultAutoTypeSequence;
        if (groupNotes != null)
            dialog.FindControl<TextBox>("GroupNotes")!.Text = groupNotes;
        if (groupTags != null)
            dialog.FindControl<TextBox>("GroupTags")!.Text = groupTags;
        if (enableAutoType.HasValue)
            dialog.FindControl<ComboBox>("GroupAutoTypeRule")!.SelectedIndex = enableAutoType.Value ? 1 : 2;
        if (enableSearching.HasValue)
            dialog.FindControl<ComboBox>("GroupSearchRule")!.SelectedIndex = enableSearching.Value ? 1 : 2;
        dialog.Accept_Click(null, new RoutedEventArgs());
        await operation;
    }

    [Fact]
    public async Task SharedDesktopRotatesToKeyFileOnlyAndRecoversAnEarlierBackupIntoANewVault()
    {
        const string password = "Test-only-credential-@#€";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-Avalonia-");
        string path = Path.Combine(directory.FullName, "credential.kpd");
        string earlier = Path.Combine(directory.FullName, "earlier.kpd");
        string recovered = Path.Combine(directory.FullName, "recovered.kpd");
        string keyFile = Path.Combine(directory.FullName, "synthetic.key");
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = true };
        try
        {
            File.WriteAllBytes(keyFile, Enumerable.Repeat((byte)0x42, 32).ToArray());
            using var initial = new MasterKey(password);
            await using (var vault = await VaultSession.CreateAsync(path, initial, settings, "General", "Recycle bin"))
            {
                var entry = new PwEntry { Title = "Recovery fixture", GroupId = vault.Metadata.RootGroupId!.Value, Password = "sample-data" };
                try { await vault.Storage.SaveEntryAsync(entry, vault.Crypto); }
                finally { entry.ClearSecrets(); }
                File.Copy(vault.Storage.BackupFilePath, earlier + ".backup");
            }
            byte[] originalBackup = File.ReadAllBytes(earlier + ".backup");

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings);
                var vaultPath = window.FindControl<TextBox>("VaultPath")!;
                var passwordBox = window.FindControl<TextBox>("MasterPassword")!;
                var keyFileBox = window.FindControl<TextBox>("KeyFilePath")!;
                var status = window.FindControl<TextBlock>("StatusText")!;
                var vaultPanel = window.FindControl<Grid>("VaultPanel")!;
                window.Show();
                try
                {
                    passwordBox.Text = password;
                    await window.OpenVaultAsync();
                    Assert.True(vaultPanel.IsVisible);

                    var rotation = window.ChangeCredentialAsync();
                    var dialog = await FindDialogAsync<CredentialChangeDialog>(window, rotation, timeout.Token);
                    dialog.FindControl<TextBox>("CurrentPassword")!.Text = "incorrect";
                    dialog.FindControl<TextBox>("ReplacementFile")!.Text = keyFile;
                    dialog.FindControl<TextBox>("ReplacementPassword")!.Text = "mismatch";
                    dialog.Save_Click(null, new RoutedEventArgs());
                    Assert.True(dialog.FindControl<TextBlock>("ValidationMessage")!.IsVisible);
                    dialog.FindControl<TextBox>("ReplacementPassword")!.Clear();
                    dialog.Save_Click(null, new RoutedEventArgs());
                    await rotation;
                    Assert.Contains("incorrect", status.Text, StringComparison.OrdinalIgnoreCase);

                    rotation = window.ChangeCredentialAsync();
                    dialog = await FindDialogAsync<CredentialChangeDialog>(window, rotation, timeout.Token);
                    dialog.FindControl<TextBox>("CurrentPassword")!.Text = password;
                    dialog.FindControl<TextBox>("ReplacementFile")!.Text = keyFile;
                    dialog.FindControl<Button>("KdfAction")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    KdfSettingsWindow? kdfDialog = null;
                    while (kdfDialog is null)
                    {
                        kdfDialog = dialog.OwnedWindows.OfType<KdfSettingsWindow>().SingleOrDefault();
                        if (rotation.IsCompleted) throw new InvalidOperationException("Credential dialog closed before KDF settings were shown.");
                        await Task.Delay(10, timeout.Token);
                    }
                    kdfDialog.FindControl<TextBox>("Iterations")!.Text = "2";
                    kdfDialog.FindControl<TextBox>("MemoryMiB")!.Text = "8";
                    kdfDialog.FindControl<TextBox>("Parallelism")!.Text = "1";
                    kdfDialog.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (dialog.SelectedKdfParameters != new KdfParameters(2, 8192, 1))
                        await Task.Delay(10, timeout.Token);
                    Assert.Equal(new KdfParameters(2, 8192, 1), dialog.SelectedKdfParameters);
                    dialog.Save_Click(null, new RoutedEventArgs());
                    await rotation;
                    Assert.Contains("credential was updated", status.Text, StringComparison.OrdinalIgnoreCase);
                    Assert.Empty(dialog.FindControl<TextBox>("CurrentPassword")!.Text ?? "");
                    await window.LockVaultAsync();

                    using (var replacement = MasterKey.FromFile("", keyFile))
                    {
                        await using var reopened = await VaultSession.OpenAsync(path, replacement, settings, () => Task.FromResult(true));
                        Assert.NotNull(reopened);
                        Assert.Equal(new KdfParameters(2, 8192, 1), new KdfParameters(reopened.Metadata.KdfIterations,
                            reopened.Metadata.KdfMemoryKb, reopened.Metadata.KdfParallelism));
                    }

                    passwordBox.Text = password;
                    await window.OpenVaultAsync();
                    Assert.False(vaultPanel.IsVisible);
                    keyFileBox.Text = keyFile;
                    await window.OpenVaultAsync();
                    Assert.True(vaultPanel.IsVisible);
                    await window.LockVaultAsync();

                    vaultPath.Text = earlier;
                    passwordBox.Text = "incorrect";
                    await ConfirmAsync(window, window.RecoverBackupAsync(_ => Task.FromResult<string?>(recovered)), true, timeout.Token);
                    Assert.False(File.Exists(recovered));
                    passwordBox.Text = password;
                    await ConfirmAsync(window, window.RecoverBackupAsync(_ => Task.FromResult<string?>(recovered)), true, timeout.Token);
                    Assert.Equal(recovered, vaultPath.Text);
                    Assert.True(File.Exists(recovered));
                    Assert.False(File.Exists(earlier));
                    Assert.Equal(originalBackup, File.ReadAllBytes(earlier + ".backup"));
                    Assert.Empty(Directory.EnumerateDirectories(directory.FullName, ".sqlitepass-recovery-*"));
                    passwordBox.Text = password;
                    await window.OpenVaultAsync();
                    Assert.True(vaultPanel.IsVisible);
                    Assert.Equal("Recovery fixture", Assert.IsType<EntryRow>(Assert.Single(window.FindControl<ListBox>("Entries")!.Items)).Title);
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
                return true;
            }, timeout.Token);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task LockingCredentialDialogClosesItsKdfChildAndClearsReplacementSecret()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var dialog = new CredentialChangeDialog((key, _) => key, false, new KdfParameters(1, 8192, 1));
            try
            {
                Task<bool> operation = dialog.ShowDialog<bool>(owner);
                dialog.FindControl<TextBox>("ReplacementPassword")!.Text = "synthetic-replacement-password";
                dialog.FindControl<TextBox>("ConfirmationPassword")!.Text = "synthetic-replacement-password";
                dialog.FindControl<Button>("KdfAction")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var child = await FindDialogAsync<KdfSettingsWindow>(dialog, operation, timeout.Token);

                dialog.Close(false);

                Assert.False(await operation.WaitAsync(timeout.Token));
                Assert.False(child.IsVisible);
                Assert.Equal(new KdfParameters(1, 8192, 1), dialog.SelectedKdfParameters);
                Assert.Empty(dialog.FindControl<TextBox>("ReplacementPassword")!.Text ?? "");
                Assert.Empty(dialog.FindControl<TextBox>("ConfirmationPassword")!.Text ?? "");
            }
            finally { dialog.Close(false); owner.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task SharedDesktopImportsSupportedFormatsAndExportsCsvXmlAndKdbx()
    {
        const string password = "Synthetic-transfer-workflow!";
        var directory = Directory.CreateTempSubdirectory("SQLitePass-Avalonia-");
        string path = Path.Combine(directory.FullName, "transfer.kpd");
        string export = Path.Combine(directory.FullName, "export.csv");
        string xmlExport = Path.Combine(directory.FullName, "export.xml");
        string xml1Export = Path.Combine(directory.FullName, "export-keepass1.xml");
        string kdbxExport = Path.Combine(directory.FullName, "export.kdbx");
        const string kdbxPassword = "Synthetic-KDBX-export-password!";
        var settings = new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false };
        try
        {
            (VaultImportFormat Format, string Name, string Content)[] sources =
            [
                (VaultImportFormat.KeePassCsv, "keepass.csv", "Group,Title,Username,Password,URL,Notes\nAccounts,Imported KeePass,fixture,keepass-test,https://example.invalid,test\n"),
                (VaultImportFormat.BitwardenJson, "bitwarden.json", """{"items":[{"type":1,"name":"Imported Bitwarden","login":{"username":"fixture","password":"bitwarden-test"}}]}"""),
                (VaultImportFormat.BrowserCsv, "browser.csv", "name,url,username,password\nImported Browser,https://example.invalid,fixture,browser-test\n")
            ];
            foreach (var source in sources) File.WriteAllText(Path.Combine(directory.FullName, source.Name), source.Content);
            using var initial = new MasterKey(password);
            await using (var vault = await VaultSession.CreateAsync(path, initial, settings, "General", "Recycle bin"))
            {
                var deleted = new PwEntry { Title = "Trashed fixture", Password = "excluded", GroupId = vault.Metadata.RecycleBinGroupId!.Value };
                try { await vault.Storage.SaveEntryAsync(deleted, vault.Crypto); }
                finally { deleted.ClearSecrets(); }
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings);
                var entries = window.FindControl<ListBox>("Entries")!;
                window.Show();
                try
                {
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();
                    Assert.Empty(entries.Items);

                    var rejected = window.ImportVaultFileAsync(sources[0].Format, _ => Task.FromResult<string?>(Path.Combine(directory.FullName, sources[0].Name)));
                    await ConfirmAsync(window, rejected, false, timeout.Token);
                    Assert.Empty(entries.Items);

                    foreach (var source in sources)
                    {
                        var import = window.ImportVaultFileAsync(source.Format, _ => Task.FromResult<string?>(Path.Combine(directory.FullName, source.Name)));
                        await ConfirmAsync(window, import, true, timeout.Token);
                        Assert.Contains("Imported 1 entries", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
                    }
                    var scope = window.FolderChoices.Single(choice => choice.Id == null);
                    await window.SelectGroupAsync(scope);
                    Assert.Equal(3, entries.Items.Count);

                    await ConfirmAsync(window, window.ExportVaultFileAsync(() => Task.FromResult<string?>(export)), false, timeout.Token);
                    Assert.False(File.Exists(export));
                    var acceptedCsvExport = window.ExportVaultFileAsync(() => Task.FromResult<string?>(export));
                    var csvConfirm = await FindDialogAsync<Window>(window, acceptedCsvExport, timeout.Token);
                    csvConfirm.GetLogicalDescendants().OfType<Button>().Single(button => Equals(button.Content, "OK"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var csvOptions = await FindDialogAsync<CsvExportOptionsWindow>(window, acceptedCsvExport, timeout.Token);
                    csvOptions.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await acceptedCsvExport;
                    var decoded = await ImportExportService.ImportFromFileAsync(export, VaultImportFormat.KeePassCsv, Guid.NewGuid(), timeout.Token);
                    try
                    {
                        Assert.Equal(new[] { "bitwarden-test", "browser-test", "keepass-test" }, decoded.Select(item => item.Password).Order());
                        Assert.DoesNotContain(decoded, item => item.Title == "Trashed fixture");
                    }
                    finally { foreach (var item in decoded) item.ClearSecrets(); }

                    var rejectedXmlExport = window.ExportKeePassXmlVaultAsync(() => Task.FromResult<string?>(xmlExport));
                    await ConfirmAsync(window, rejectedXmlExport, false, timeout.Token);
                    Assert.False(File.Exists(xmlExport));
                    var acceptedXmlExport = window.ExportKeePassXmlVaultAsync(() => Task.FromResult<string?>(xmlExport));
                    await ConfirmAsync(window, acceptedXmlExport, true, timeout.Token);
                    Assert.Contains("export.xml", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
                    var decodedXml = await ImportExportService.ImportFromFileAsync(xmlExport, VaultImportFormat.KeePassXml, Guid.NewGuid(), timeout.Token);
                    try
                    {
                        Assert.Equal(3, decodedXml.Count);
                        Assert.DoesNotContain(decodedXml, item => item.Title == "Trashed fixture");
                    }
                    finally { foreach (var item in decodedXml) item.ClearSecrets(); }

                    var rejectedXml1Export = window.ExportKeePassXml1VaultAsync(() => Task.FromResult<string?>(xml1Export));
                    await ConfirmAsync(window, rejectedXml1Export, false, timeout.Token);
                    Assert.False(File.Exists(xml1Export));
                    var acceptedXml1Export = window.ExportKeePassXml1VaultAsync(() => Task.FromResult<string?>(xml1Export));
                    await ConfirmAsync(window, acceptedXml1Export, true, timeout.Token);
                    Assert.Contains("export-keepass1.xml", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
                    var decodedXml1 = await ImportExportService.ImportFromFileAsync(xml1Export, VaultImportFormat.KeePassXml1, Guid.NewGuid(), timeout.Token);
                    try
                    {
                        Assert.Equal(3, decodedXml1.Count);
                        Assert.DoesNotContain(decodedXml1, item => item.Title == "Trashed fixture");
                    }
                    finally { foreach (var item in decodedXml1) item.ClearSecrets(); }

                    var rejectedKdbxExport = window.ExportKdbxVaultAsync(
                        () => Task.FromResult<string?>(kdbxExport),
                        () => Task.FromResult<KdbxCredentialResult?>(new KdbxCredentialResult(kdbxPassword, null)));
                    await ConfirmAsync(window, rejectedKdbxExport, false, timeout.Token);
                    Assert.False(File.Exists(kdbxExport));

                    var acceptedKdbxExport = window.ExportKdbxVaultAsync(
                        () => Task.FromResult<string?>(kdbxExport),
                        () => Task.FromResult<KdbxCredentialResult?>(new KdbxCredentialResult(kdbxPassword, null)));
                    await ConfirmAsync(window, acceptedKdbxExport, true, timeout.Token);
                    Assert.Contains("export.kdbx", window.FindControl<TextBlock>("StatusText")!.Text, StringComparison.Ordinal);
                    using var exported = new DgNet.Keepass.Database(kdbxExport, kdbxPassword);
                    exported.Open();
                    Assert.Equal("4.1", exported.Version.ToString());
                    Assert.Equal("excluded", exported.FindEntry("Trashed fixture")!.Password);
                }
                finally
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(timeout.Token);
                }
                return true;
            }, timeout.Token);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task KdbxExportCredentialsRequireMatchingPasswordConfirmation()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var window = new VaultWindow(new AppSettings { Language = "en" });
            window.Show();
            KdbxCredentialDialog? dialog = null;
            try
            {
                var operation = window.CollectKdbxExportCredentialsAsync();
                dialog = await FindDialogAsync<KdbxCredentialDialog>(window, operation, timeout.Token);
                var password = dialog.GetLogicalDescendants().OfType<TextBox>().Single(control => control.Name == "KdbxCredentialPassword");
                var confirmation = dialog.GetLogicalDescendants().OfType<TextBox>().Single(control => control.Name == "KdbxCredentialPasswordConfirmation");
                var validation = dialog.GetLogicalDescendants().OfType<TextBlock>().Single(control => control.Name == "KdbxCredentialValidation");
                password.Text = "synthetic-export-password";
                confirmation.Text = "mismatched-password";
                var accept = dialog.GetLogicalDescendants().OfType<Button>().Single(button => Equals(button.Content, "Continue"));
                accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(validation.IsVisible);
                Assert.False(operation.IsCompleted);

                confirmation.Text = "synthetic-export-password";
                accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var credentials = await operation.WaitAsync(timeout.Token);
                Assert.NotNull(credentials);
                Assert.Equal("synthetic-export-password", credentials!.Password);
                Assert.Null(credentials.KeyFilePath);
            }
            finally
            {
                dialog?.Close();
                window.Close();
            }
            return true;
        }, timeout.Token);
    }

    private static async Task ChooseFolderAsync(VaultWindow window, Task operation, string name, CancellationToken token)
    {
        var dialog = await FindDialogAsync<FolderDialog>(window, operation, token);
        var destinations = dialog.FindControl<ComboBox>("FolderDestination")!;
        destinations.SelectedItem = destinations.Items.OfType<GroupChoice>().Single(choice => choice.Folder?.Name == name);
        dialog.Accept_Click(null, new RoutedEventArgs());
        await operation;
    }

    private static async Task ConfirmAsync(Window window, Task operation, bool accept, CancellationToken token)
    {
        var dialog = await FindDialogAsync<Window>(window, operation, token);
        var button = dialog.GetLogicalDescendants().OfType<Button>().Single(button => Equals(button.Content, accept ? "OK" : "Cancel"));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await operation;
    }

    private static async Task DeleteTemporaryVaultDirectoryAsync(string directory, string expectedPrefix)
    {
        string resolved = Path.GetFullPath(directory);
        string temporaryRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(resolved).StartsWith(expectedPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid temporary vault test cleanup path.");

        IOException? cleanupError = null;
        for (int attempt = 0; attempt < 60 && Directory.Exists(resolved); attempt++)
        {
            try
            {
                Directory.Delete(resolved, recursive: true);
                cleanupError = null;
                break;
            }
            catch (IOException ex) when (attempt < 59)
            {
                cleanupError = ex;
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }
        }
        if (Directory.Exists(resolved) && cleanupError != null) throw cleanupError;
    }

    [Fact]
    public async Task AutoTypeCandidatePickerRequiresAnExplicitFilteredSelection()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window(); owner.Show();
            var alice = new AutoTypeCandidate(Guid.NewGuid(), 1, "Account") { UserName = "alice" };
            var bob = new AutoTypeCandidate(Guid.NewGuid(), 2, "Account") { UserName = "bob" };
            var dialog = new AutoTypeCandidateDialog([alice, bob], key => key);
            try
            {
                var operation = dialog.ShowDialog<bool>(owner);
                var filter = dialog.GetLogicalDescendants().OfType<TextBox>().Single(b => b.Name == "CandidateFilter");
                var list = dialog.GetLogicalDescendants().OfType<ListBox>().Single(b => b.Name == "CandidateList");
                var accept = dialog.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "AutoTypeChooseAction"));
                Assert.False(accept.IsEnabled);
                filter.Text = "bob";
                while (list.Items.Count != 1) await Task.Delay(10, timeout.Token);
                Assert.Single(list.Items);
                list.SelectedIndex = 0;
                Assert.True(accept.IsEnabled);
                accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(await operation.WaitAsync(timeout.Token));
                Assert.Equal(bob, dialog.Result);
            }
            finally { dialog.Close(); owner.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task AutoTypeAssociationDialogValidatesAndPreservesOrder()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window(); owner.Show();
            var dialog = new AutoTypeAssociationsDialog([new() { Window = "First*", Sequence = "{USERNAME}" }], key => key);
            try
            {
                var operation = dialog.ShowDialog<bool>(owner);
                var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToArray();
                buttons.Single(b => Equals(b.Content, "AutoTypeAddAssociation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var filters = dialog.GetLogicalDescendants().OfType<TextBox>().Where(box => box.Name == "WindowPattern").ToArray();
                var sequences = dialog.GetLogicalDescendants().OfType<TextBox>().Where(box => box.Name == "WindowSequence").ToArray();
                Assert.Equal(2, filters.Length);
                var apply = buttons.Single(b => Equals(b.Content, "Ok"));
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(operation.IsCompleted);
                filters[1].Text = "Second*"; sequences[1].Text = "{PASSWORD}";
                var ups = dialog.GetLogicalDescendants().OfType<Button>().Where(b => Equals(b.Content, "AutoTypeMoveUp")).ToArray();
                ups[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(await operation.WaitAsync(timeout.Token));
                Assert.Equal(new[] { "Second*", "First*" }, dialog.Result!.Select(a => a.Window));
                Assert.Equal("{PASSWORD}", dialog.Result![0].Sequence);
            }
            finally { dialog.Close(); owner.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task AutoTypeAssociationDialogRejectsInvalidDraftSequenceBeforeAccepting()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window(); owner.Show();
            var entry = new PwEntry { AutoTypeSequence = "{USERNAME}" };
            var dialog = new AutoTypeAssociationsDialog([], key => key,
                values => AutoTypeService.ValidateWindowAssociations(entry, values));
            try
            {
                var operation = dialog.ShowDialog<bool>(owner);
                var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToArray();
                buttons.Single(b => Equals(b.Content, "AutoTypeAddAssociation")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var filter = dialog.GetLogicalDescendants().OfType<TextBox>().Single(box => box.Name == "WindowPattern");
                var sequence = dialog.GetLogicalDescendants().OfType<TextBox>().Single(box => box.Name == "WindowSequence");
                filter.Text = "Portal"; sequence.Text = "{UNKNOWN}";
                var apply = buttons.Single(b => Equals(b.Content, "Ok"));
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(operation.IsCompleted);
                sequence.Text = "{PASSWORD}";
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(await operation.WaitAsync(timeout.Token));
                Assert.Equal("Portal", Assert.Single(dialog.Result!).Window);
            }
            finally { dialog.Close(); owner.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task GenericCsvDialogSuggestsSettingsMasksSamplesAndReturnsMapping()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlitepass-generic-ui-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(path, "Title;Username;Password\nSynthetic;alice;secret-value\n");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var owner = new Window(); owner.Show();
                var dialog = new GenericCsvDialog(path, key => key);
                try
                {
                    Task<GenericCsvSelection?> operation = dialog.ShowDialog<GenericCsvSelection?>(owner);
                    var preview = dialog.GetLogicalDescendants().OfType<Button>().Single(control => control.Name == "GenericCsvPreview");
                    while (!preview.IsEnabled) await Task.Delay(10, timeout.Token);
                    var separator = dialog.GetLogicalDescendants().OfType<TextBox>().Single(control => control.Name == "GenericCsvSeparator");
                    Assert.Equal(";", separator.Text);
                    preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var finish = dialog.GetLogicalDescendants().OfType<Button>().Single(control => control.Name == "GenericCsvFinish");
                    while (!finish.IsEnabled) await Task.Delay(10, timeout.Token);
                    Assert.DoesNotContain(dialog.GetLogicalDescendants().OfType<TextBlock>(), control => control.Text?.Contains("secret-value") == true);
                    finish.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    GenericCsvSelection? selection = await operation.WaitAsync(timeout.Token);
                    Assert.NotNull(selection);
                    Assert.Equal(new[] { GenericCsvField.Title, GenericCsvField.UserName, GenericCsvField.Password }, selection!.Columns.Select(column => column.Field));
                    Assert.Equal(';', selection.Options.Separator);
                    Assert.Equal(64, selection.Fingerprint.Length);
                }
                finally { dialog.Close(); owner.Close(); }
                return true;
            }, timeout.Token);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task CsvExportOptionsDialogReturnsOnlySelectedOptionalColumns()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window(); owner.Show();
            var dialog = new CsvExportOptionsWindow(key => key);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<CheckBox>("IncludeGroup")!.IsChecked = false;
            dialog.FindControl<CheckBox>("IncludeNotes")!.IsChecked = false;
            dialog.FindControl<CheckBox>("IncludeCustomFields")!.IsChecked = true;
            dialog.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation.WaitAsync(timeout.Token));
            Assert.False(dialog.Options.IncludeGroupPath);
            Assert.True(dialog.Options.IncludeUrl);
            Assert.False(dialog.Options.IncludeNotes);
            Assert.True(dialog.Options.IncludeCustomFields);
            owner.Close();
        }, timeout.Token);
    }

    private static async Task<T> FindDialogAsync<T>(Window owner, Task operation, CancellationToken token) where T : Window
    {
        while (true)
        {
            if (owner.OwnedWindows.OfType<T>().SingleOrDefault() is { } dialog) return dialog;
            if (operation.IsCompleted)
            {
                string status = owner.FindControl<TextBlock>("StatusText")?.Text ?? string.Empty;
                throw new InvalidOperationException($"The operation ended before opening its dialog. Owner status: {status}");
            }
            await Task.Delay(10, token);
        }
    }
}
