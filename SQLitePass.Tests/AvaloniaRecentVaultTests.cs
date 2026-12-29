using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;
using SQLitePass.UI.Services;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    [Fact]
    public async Task WebDavTransferDialogValidatesHttpsAndClearsPasswordControl()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new VaultWindow(new AppSettings { Language = "en" }, useNativeSession: false);
            owner.Show();
            try
            {
                MenuItem transfer = owner.FindControl<MenuItem>("WebDavVaultTransferCommand")!;
                Assert.Equal("WebDAV vault transfer...", transfer.Header);
                Assert.Equal("WebDAV vault transfer...", owner.FindControl<Button>("WebDavOpenVault")!.Content);
                var dialog = new WebDavVaultTransferDialog(key => key);
                Task<bool> dialogResult = dialog.ShowDialog<bool>(owner);
                await Task.Yield();
                TextBox url = dialog.FindControl<TextBox>("WebDavResourceUrl")!;
                TextBox password = dialog.FindControl<TextBox>("WebDavPassword")!;
                url.Text = "https://user:secret@dav.invalid/vault.kpd";
                password.Text = "synthetic-webdav-dialog-password";
                dialog.FindControl<Button>("WebDavUploadCurrent")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(dialog.FindControl<TextBlock>("WebDavTransferValidation")!.IsVisible);

                url.Text = "https://dav.invalid/vault.kpd";
                dialog.FindControl<Button>("WebDavUploadCurrent")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(await dialogResult.WaitAsync(timeout.Token));
                Assert.Equal(string.Empty, password.Text);
                WebDavTransferRequest request = dialog.TakeRequest()!;
                Assert.Equal(WebDavTransferAction.UploadCurrentVault, request.Action);
                Assert.Equal("https://dav.invalid/vault.kpd", request.ResourceUrl);
                Assert.Equal("synthetic-webdav-dialog-password", request.Password);

                var loginDialog = new WebDavVaultTransferDialog(key => key, allowUpload: false);
                Assert.Null(loginDialog.FindControl<Button>("WebDavUploadCurrent"));
                Assert.NotNull(loginDialog.FindControl<Button>("WebDavDownloadCopy"));
            }
            finally { await CloseWindowAsync(owner, timeout.Token); }
        }, timeout.Token);
    }

    [Fact]
    public async Task ExternalIntegrityFailureKeepsTheAffectedSessionReadOnly()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-external-integrity-").FullName;
        string path = Path.Combine(directory, "vault.kpd");
        const string password = "Synthetic-external-integrity-key";
        var settings = new AppSettings { Language = "en", EnableDualFileBackup = false };
        using var master = new MasterKey(password);
        try
        {
            Guid entryId;
            await using (var seed = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                Guid group = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(item => item.Name == "General").Id;
                var entry = new PwEntry { GroupId = group, Title = "integrity baseline", Password = "synthetic-integrity-value" };
                await seed.Storage.SaveEntryAsync(entry, seed.Crypto);
                entryId = entry.Id;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("VaultPath")!.Text = path;
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();
                    using (var connection = new Microsoft.Data.Sqlite.SqliteConnection(
                        new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
                    {
                        connection.Open();
                        using var command = connection.CreateCommand();
                        command.CommandText = "UPDATE sp_entries SET payload=zeroblob(length(payload)) WHERE id=$entryId";
                        command.Parameters.AddWithValue("$entryId", entryId.ToString());
                        Assert.Equal(1, command.ExecuteNonQuery());
                    }

                    TextBlock status = window.FindControl<TextBlock>("StatusText")!;
                    while (status.Text != "The changed vault failed its authenticated integrity check. Editing is disabled. Preserve the file and recover from a verified backup before continuing.")
                        await Task.Delay(20, timeout.Token);
                    Assert.True(window.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.False(window.FindControl<MenuItem>("EditEntryCommand")!.IsEnabled);
                    Assert.Empty(window.OwnedWindows);
                }
                finally
                {
                    await window.LockVaultAsync();
                    await CloseWindowAsync(window, timeout.Token);
                }
            }, timeout.Token);
        }
        finally
        {
            await DeleteTemporaryVaultDirectoryAsync(directory, "SQLitePass-external-integrity-");
        }
    }

    [Fact]
    public async Task ReplacedVaultFileLocksOnlyTheWindowThatOwnsItsLease()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-replaced-vault-").FullName;
        string firstPath = Path.Combine(directory, "first.kpd");
        string secondPath = Path.Combine(directory, "second.kpd");
        string replacementPath = Path.Combine(directory, "replacement.kpd");
        const string firstPassword = "Synthetic-replaced-first-key";
        const string secondPassword = "Synthetic-replaced-second-key";
        var settings = new AppSettings { Language = "en", EnableDualFileBackup = false };
        using var firstMaster = new MasterKey(firstPassword);
        using var secondMaster = new MasterKey(secondPassword);
        try
        {
            await using (var seed = await VaultSession.CreateAsync(firstPath, firstMaster, settings, "General", "Recycle bin"))
            {
                Guid group = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(item => item.Name == "General").Id;
                await seed.Storage.SaveEntryAsync(new PwEntry { GroupId = group, Title = "first lease entry" }, seed.Crypto);
            }
            await using (var seed = await VaultSession.CreateAsync(secondPath, secondMaster, settings, "General", "Recycle bin"))
            {
                Guid group = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(item => item.Name == "General").Id;
                await seed.Storage.SaveEntryAsync(new PwEntry { GroupId = group, Title = "second lease entry" }, seed.Crypto);
            }
            File.Copy(firstPath, replacementPath);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var first = new VaultWindow(settings, useNativeSession: false);
                var second = new VaultWindow(settings, useNativeSession: false);
                first.Show();
                second.Show();
                try
                {
                    first.FindControl<TextBox>("VaultPath")!.Text = firstPath;
                    first.FindControl<TextBox>("MasterPassword")!.Text = firstPassword;
                    second.FindControl<TextBox>("VaultPath")!.Text = secondPath;
                    second.FindControl<TextBox>("MasterPassword")!.Text = secondPassword;
                    await first.OpenVaultAsync();
                    await second.OpenVaultAsync();
                    File.Move(replacementPath, firstPath, overwrite: true);
                    TextBlock status = first.FindControl<TextBlock>("StatusText")!;
                    while (status.Text != "The vault file at this path was replaced while it was open. This session was locked. Reopen the current file before continuing.")
                        await Task.Delay(20, timeout.Token);
                    Assert.False(first.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.True(second.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.Equal("second lease entry", Assert.Single(second.FindControl<ListBox>("Entries")!.Items.OfType<EntryRow>()).Title);
                }
                finally
                {
                    await first.LockVaultAsync();
                    await second.LockVaultAsync();
                    await CloseWindowAsync(first, timeout.Token);
                    await CloseWindowAsync(second, timeout.Token);
                }
            }, timeout.Token);
        }
        finally
        {
            await DeleteTemporaryVaultDirectoryAsync(directory, "SQLitePass-replaced-vault-");
        }
    }

    [Fact]
    public async Task ExternalVaultChangePromptIsBoundToItsWindowAndReloadsOnlyThatSession()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-external-change-").FullName;
        string firstPath = Path.Combine(directory, "first.kpd");
        string secondPath = Path.Combine(directory, "second.kpd");
        const string firstPassword = "Synthetic-external-first-key";
        const string secondPassword = "Synthetic-external-second-key";
        var settings = new AppSettings { Language = "en", EnableDualFileBackup = false };
        using var firstMaster = new MasterKey(firstPassword);
        using var secondMaster = new MasterKey(secondPassword);
        Guid firstEntryId;
        try
        {
            await using (var seed = await VaultSession.CreateAsync(firstPath, firstMaster, settings, "General", "Recycle bin"))
            {
                Guid group = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(item => item.Name == "General").Id;
                var entry = new PwEntry { GroupId = group, Title = "first baseline", Password = "synthetic-first-value" };
                await seed.Storage.SaveEntryAsync(entry, seed.Crypto);
                firstEntryId = entry.Id;
            }
            await using (var seed = await VaultSession.CreateAsync(secondPath, secondMaster, settings, "General", "Recycle bin"))
            {
                Guid group = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(item => item.Name == "General").Id;
                await seed.Storage.SaveEntryAsync(new PwEntry { GroupId = group, Title = "second baseline" }, seed.Crypto);
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var first = new VaultWindow(settings, useNativeSession: false);
                var second = new VaultWindow(settings, useNativeSession: false);
                first.Show();
                second.Show();
                try
                {
                    first.FindControl<TextBox>("VaultPath")!.Text = firstPath;
                    first.FindControl<TextBox>("MasterPassword")!.Text = firstPassword;
                    second.FindControl<TextBox>("VaultPath")!.Text = secondPath;
                    second.FindControl<TextBox>("MasterPassword")!.Text = secondPassword;
                    await first.OpenVaultAsync();
                    await second.OpenVaultAsync();
                    File.SetLastWriteTimeUtc(firstPath, DateTime.UtcNow.AddMinutes(-2));
                    await Task.Delay(TimeSpan.FromMilliseconds(900), timeout.Token);
                    Assert.Empty(first.OwnedWindows);
                    Assert.Empty(second.OwnedWindows);

                    using var metadataProbe = new SqliteStorageProvider(firstPath, false);
                    var metadata = (await metadataProbe.LoadVaultMetadataAsync())!;
                    using var writer = new SqliteStorageProvider(firstPath, false);
                    using var writerCrypto = CryptoEngine.FromMasterKey(firstMaster,
                        Convert.FromBase64String(metadata.SaltBase64), metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
                    await writer.AuthenticateAsync(writerCrypto);
                    var changed = await writer.LoadEntryAsync(firstEntryId, writerCrypto);
                    changed.Title = "first external revision";
                    try { await writer.SaveEntryAsync(changed, writerCrypto); }
                    finally { changed.ClearSecrets(); }
                    var writerCheck = await writer.LoadEntryAsync(firstEntryId, writerCrypto);
                    try { Assert.Equal("first external revision", writerCheck.Title); }
                    finally { writerCheck.ClearSecrets(); }

                    var wait = Task.Delay(Timeout.Infinite, timeout.Token);
                    var dialog = await FindDialogAsync<Window>(first, wait, timeout.Token);
                    await Task.Delay(TimeSpan.FromMilliseconds(900), timeout.Token);
                    Assert.Single(first.OwnedWindows);
                    Assert.Empty(second.OwnedWindows);
                    Assert.Equal("second baseline", Assert.Single(second.FindControl<ListBox>("Entries")!.Items.OfType<EntryRow>()).Title);

                    await first.LockVaultAsync();
                    Assert.Empty(first.OwnedWindows);
                    first.FindControl<TextBox>("MasterPassword")!.Text = firstPassword;
                    await first.OpenVaultAsync();
                    ListBox firstEntries = first.FindControl<ListBox>("Entries")!;
                    while (firstEntries.Items.OfType<EntryRow>().SingleOrDefault()?.Title != "first external revision")
                        await Task.Delay(10, timeout.Token);
                    Assert.Equal("first external revision", Assert.Single(firstEntries.Items.OfType<EntryRow>()).Title);
                    Assert.Equal("second baseline", Assert.Single(second.FindControl<ListBox>("Entries")!.Items.OfType<EntryRow>()).Title);

                    var secondChange = await writer.LoadEntryAsync(firstEntryId, writerCrypto);
                    secondChange.Title = "second external revision";
                    try { await writer.SaveEntryAsync(secondChange, writerCrypto); }
                    finally { secondChange.ClearSecrets(); }
                    dialog = await FindDialogAsync<Window>(first, wait, timeout.Token);
                    Assert.Empty(second.OwnedWindows);
                    var keep = dialog.GetLogicalDescendants().OfType<Button>().Single(button => Equals(button.Content, "Keep current view"));
                    keep.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal("first external revision", Assert.Single(firstEntries.Items.OfType<EntryRow>()).Title);
                    await first.SearchAsync();
                    while (firstEntries.Items.OfType<EntryRow>().SingleOrDefault()?.Title != "second external revision")
                        await Task.Delay(10, timeout.Token);
                    Assert.Equal("second external revision", Assert.Single(firstEntries.Items.OfType<EntryRow>()).Title);
                }
                finally
                {
                    await first.LockVaultAsync();
                    await second.LockVaultAsync();
                    await using (var afterLock = await VaultSession.OpenAsync(firstPath, firstMaster, settings, () => Task.FromResult(false)))
                    {
                        Assert.NotNull(afterLock);
                        var afterLockEntry = await afterLock.Storage.LoadEntryAsync(firstEntryId, afterLock.Crypto);
                        try { Assert.Equal("first external revision", afterLockEntry.Title); }
                        finally { afterLockEntry.ClearSecrets(); }
                    }
                    await CloseWindowAsync(first, timeout.Token);
                    await CloseWindowAsync(second, timeout.Token);
                }
            }, timeout.Token);
        }
        finally
        {
            await DeleteTemporaryVaultDirectoryAsync(directory, "SQLitePass-external-change-");
        }
    }

    [Fact]
    public async Task StaleEditorOffersReloadOrKeepsTheDraftWithoutOverwritingExternalChanges()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-stale-editor-").FullName;
        string path = Path.Combine(directory, "vault.kpd");
        const string password = "Synthetic-stale-editor-key";
        var settings = new AppSettings { Language = "en", EnableDualFileBackup = false };
        using var master = new MasterKey(password);
        Guid entryId;
        try
        {
            await using (var seed = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle bin"))
            {
                Guid group = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(item => item.Name == "General").Id;
                var entry = new PwEntry { GroupId = group, Title = "editor baseline", Password = "synthetic-editor-value" };
                await seed.Storage.SaveEntryAsync(entry, seed.Crypto);
                entryId = entry.Id;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false);
                window.Show();
                try
                {
                    window.FindControl<TextBox>("VaultPath")!.Text = path;
                    window.FindControl<TextBox>("MasterPassword")!.Text = password;
                    await window.OpenVaultAsync();
                    var row = Assert.Single(window.FindControl<ListBox>("Entries")!.Items.OfType<EntryRow>());
                    var editing = window.OpenEditorAsync(row);
                    var editor = await FindDialogAsync<EntryEditor>(window, editing, timeout.Token);
                    editor.FindControl<TextBox>("EntryTitle")!.Text = "local unsaved draft";

                    using var metadataProbe = new SqliteStorageProvider(path, false);
                    var metadata = (await metadataProbe.LoadVaultMetadataAsync())!;
                    using var writer = new SqliteStorageProvider(path, false);
                    using var writerCrypto = CryptoEngine.FromMasterKey(master,
                        Convert.FromBase64String(metadata.SaltBase64), metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
                    await writer.AuthenticateAsync(writerCrypto);
                    var external = await writer.LoadEntryAsync(entryId, writerCrypto);
                    external.Title = "external latest revision";
                    external.Notes = "external note";
                    try { await writer.SaveEntryAsync(external, writerCrypto); }
                    finally { external.ClearSecrets(); }

                    editor.Save_Click(null, new RoutedEventArgs());
                    var conflict = await FindDialogAsync<Window>(window, editing, timeout.Token);
                    var keep = conflict.GetLogicalDescendants().OfType<Button>().Single(button => Equals(button.Content, "Keep editing"));
                    keep.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    editor = await FindDialogAsync<EntryEditor>(window, editing, timeout.Token);
                    Assert.Equal("local unsaved draft", editor.FindControl<TextBox>("EntryTitle")!.Text);

                    var newerExternal = await writer.LoadEntryAsync(entryId, writerCrypto);
                    newerExternal.Title = "second external latest revision";
                    try { await writer.SaveEntryAsync(newerExternal, writerCrypto); }
                    finally { newerExternal.ClearSecrets(); }

                    editor.Save_Click(null, new RoutedEventArgs());
                    conflict = await FindDialogAsync<Window>(window, editing, timeout.Token);
                    var reload = conflict.GetLogicalDescendants().OfType<Button>().Single(button => Equals(button.Content, "Reload"));
                    reload.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await editing.WaitAsync(timeout.Token);

                    var latestRow = Assert.Single(window.FindControl<ListBox>("Entries")!.Items.OfType<EntryRow>());
                    Assert.Equal("second external latest revision", latestRow.Title);
                    Assert.NotEqual("local unsaved draft", latestRow.Title);
                }
                finally
                {
                    await window.LockVaultAsync();
                    await CloseWindowAsync(window, timeout.Token);
                }
            }, timeout.Token);
        }
        finally
        {
            await DeleteTemporaryVaultDirectoryAsync(directory, "SQLitePass-stale-editor-");
        }
    }

    [Fact]
    public async Task TwoWindowsKeepSameVaultAndEntryIdentifiersBoundToTheirOwnFiles()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-multi-vault-").FullName;
        string firstPath = Path.Combine(directory, "first.kpd");
        string secondPath = Path.Combine(directory, "second.kpd");
        const string firstPassword = "Synthetic-multi-vault-first-key";
        const string secondPassword = "Synthetic-multi-vault-second-key";
        var settings = new AppSettings { Language = "en", EnableDualFileBackup = false };
        var ids = (Vault: Guid.NewGuid(), Root: Guid.NewGuid(), General: Guid.NewGuid(), Trash: Guid.NewGuid(), Entry: Guid.NewGuid());
        using var firstMaster = new MasterKey(firstPassword);
        using var secondMaster = new MasterKey(secondPassword);
        try
        {
            await CreateCollisionVaultAsync(firstPath, firstMaster, settings, ids, "first-window-title", "synthetic-first-secret");
            await CreateCollisionVaultAsync(secondPath, secondMaster, settings, ids, "second-window-title", "synthetic-second-secret");

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var first = new VaultWindow(settings, useNativeSession: false);
                var second = new VaultWindow(settings, useNativeSession: false);
                first.Show();
                second.Show();
                try
                {
                    first.FindControl<TextBox>("VaultPath")!.Text = firstPath;
                    first.FindControl<TextBox>("MasterPassword")!.Text = firstPassword;
                    second.FindControl<TextBox>("VaultPath")!.Text = secondPath;
                    second.FindControl<TextBox>("MasterPassword")!.Text = secondPassword;

                    await first.OpenVaultAsync();
                    second.FindControl<TextBox>("VaultPath")!.Text = firstPath;
                    second.FindControl<TextBox>("MasterPassword")!.Text = firstPassword;
                    await second.OpenVaultAsync();
                    Assert.False(second.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.Contains("already open", second.FindControl<TextBlock>("StatusText")!.Text!, StringComparison.OrdinalIgnoreCase);

                    second.FindControl<TextBox>("VaultPath")!.Text = secondPath;
                    second.FindControl<TextBox>("MasterPassword")!.Text = secondPassword;
                    await second.OpenVaultAsync();

                    var firstRow = Assert.Single(first.FindControl<ListBox>("Entries")!.Items.OfType<EntryRow>());
                    var secondRow = Assert.Single(second.FindControl<ListBox>("Entries")!.Items.OfType<EntryRow>());
                    Assert.Equal(ids.Entry, firstRow.Id);
                    Assert.Equal(firstRow.Id, secondRow.Id);
                    Assert.Equal(firstRow.Revision, secondRow.Revision);
                    Assert.Equal("first-window-title", firstRow.Title);
                    Assert.Equal("second-window-title", secondRow.Title);

                    await first.LockVaultAsync();
                    using (VaultFileSessionLease released = VaultFileSessionLease.Acquire(firstPath))
                        Assert.Equal(Path.GetFullPath(firstPath), released.Identity);
                    Assert.True(second.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.Equal("second-window-title", secondRow.Title);

                    await VaultWindow.LockVaultSessionsAsync([first, second]);
                    Assert.False(first.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.False(second.FindControl<Grid>("VaultPanel")!.IsVisible);
                }
                finally
                {
                    await first.LockVaultAsync();
                    await second.LockVaultAsync();
                    await CloseWindowAsync(first, timeout.Token);
                    await CloseWindowAsync(second, timeout.Token);
                }
            }, timeout.Token);
        }
        finally
        {
            string resolved = Path.GetFullPath(directory);
            if (!string.Equals(Path.GetDirectoryName(resolved), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-multi-vault-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            for (int attempt = 0; Directory.Exists(resolved); attempt++)
            {
                try { Directory.Delete(resolved, recursive: true); }
                catch (IOException) when (attempt < 10) { await Task.Delay(100 * (attempt + 1)); }
            }
        }
    }

    private static async Task CreateCollisionVaultAsync(string path, MasterKey master, AppSettings settings,
        (Guid Vault, Guid Root, Guid General, Guid Trash, Guid Entry) ids, string title, string password)
    {
        byte[] salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        using var crypto = CryptoEngine.FromMasterKey(master, salt, 3, 64 * 1024, 2);
        var metadata = new VaultMetadata
        {
            VaultId = ids.Vault,
            VaultName = Path.GetFileNameWithoutExtension(path),
            SaltBase64 = Convert.ToBase64String(salt),
            VerificationCanary = crypto.GenerateCanaryToken(),
            KdfIterations = 3,
            KdfMemoryKb = 64 * 1024,
            KdfParallelism = 2
        };
        var root = new PwGroup { Id = ids.Root, Name = metadata.VaultName, IsRoot = true };
        var general = new PwGroup { Id = ids.General, ParentId = ids.Root, Name = "General" };
        var trash = new PwGroup { Id = ids.Trash, ParentId = ids.Root, Name = "Recycle bin", IconIndex = 43, IsRecycleBin = true };
        var entry = new PwEntry { Id = ids.Entry, GroupId = ids.General, Title = title, UserName = "synthetic-user", Password = password };
        using var provider = await SqliteStorageProvider.CreateVaultAsync(path, metadata, crypto, [root, general, trash], [entry],
            settings.EnableDualFileBackup, settings.SecondaryBackupDir);
        await provider.CloseAsync();
    }

    private static async Task CloseWindowAsync(VaultWindow window, CancellationToken token)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(token);
    }

    [Fact]
    public async Task SwitchingVaultLocksAndClearsThePreviousSessionBeforeOpeningAnother()
    {
        var directory = Directory.CreateTempSubdirectory("SQLitePass-switch-");
        string first = Path.Combine(directory.FullName, "first.kpd");
        string second = Path.Combine(directory.FullName, "second.kpd");
        var settings = new AppSettings
        {
            Language = "en", RecentVaults = [first, second], LastOpenedVaultPath = first, EnableDualFileBackup = false
        };
        using var firstKey = new MasterKey("Synthetic-first-switch-key");
        using var secondKey = new MasterKey("Synthetic-second-switch-key");
        try
        {
            await using (var vault = await VaultSession.CreateAsync(first, firstKey, settings, "General", "Recycle bin"))
            {
                var general = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(group => group.Name == "General");
                await vault.Storage.SaveEntriesBatchAsync([
                    new SQLitePass.Core.Models.PwEntry { GroupId = general.Id, Title = "Synthetic first entry", Password = "synthetic-first-value" }
                ], vault.Crypto);
            }
            await using (var vault = await VaultSession.CreateAsync(second, secondKey, settings, "General", "Recycle bin")) { }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var window = new VaultWindow(settings, useNativeSession: false);
                window.Show();
                try
                {
                    var password = window.FindControl<TextBox>("MasterPassword")!;
                    var path = window.FindControl<TextBox>("VaultPath")!;
                    var entries = window.FindControl<ListBox>("Entries")!;
                    password.Text = "Synthetic-first-switch-key";
                    await window.OpenVaultAsync();
                    var row = Assert.Single(entries.Items.OfType<EntryRow>());
                    row.SetRevealedPassword("synthetic-first-value");
                    password.Text = "synthetic-stale-input";

                    await window.SwitchVaultAsync();
                    Assert.True(window.FindControl<Grid>("UnlockPanel")!.IsVisible);
                    Assert.False(window.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.Empty(entries.Items);
                    Assert.Empty(row.Title);
                    Assert.False(row.TryGetRevealedPassword(out _));
                    Assert.True(string.IsNullOrEmpty(password.Text));
                    Assert.Equal(second, path.Text);

                    password.Text = "Synthetic-second-switch-key";
                    await window.OpenVaultAsync();
                    Assert.True(window.FindControl<Grid>("VaultPanel")!.IsVisible);
                    Assert.Empty(entries.Items);
                    Assert.Equal(second, settings.LastOpenedVaultPath);
                    await using var reopened = await VaultSession.OpenAsync(first, firstKey, settings, () => Task.FromResult(false));
                    Assert.NotNull(reopened);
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
            string resolved = Path.GetFullPath(directory.FullName);
            if (!string.Equals(Path.GetDirectoryName(resolved), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-switch-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            for (int attempt = 0; Directory.Exists(resolved); attempt++)
            {
                try { Directory.Delete(resolved, recursive: true); }
                catch (IOException) when (attempt < 10) { await Task.Delay(100 * (attempt + 1)); }
            }
        }
    }

    [Fact]
    public async Task RecentVaultDialogStagesCancelsConfirmsAndAppliesChanges()
    {
        var settings = new AppSettings
        {
            Language = "en", RecentVaults = ["first.kpd", "second.kpd"], LastOpenedVaultPath = "first.kpd"
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var window = new VaultWindow(settings, useNativeSession: false);
            window.Show();
            try
            {
                var operation = window.ManageRecentVaultsAsync();
                var dialog = await FindDialogAsync<RecentVaultsDialog>(window, operation, timeout.Token);
                var list = Control<ListBox>(dialog, "Paths");
                list.SelectedIndex = 0;
                Click(dialog, "Remove");
                Assert.Single(list.Items);
                Assert.Equal(2, settings.RecentVaults.Count);
                Click(dialog, "Cancel");
                await operation;
                Assert.Equal(2, settings.RecentVaults.Count);

                operation = window.ManageRecentVaultsAsync();
                dialog = await FindDialogAsync<RecentVaultsDialog>(window, operation, timeout.Token);
                list = Control<ListBox>(dialog, "Paths");
                list.SelectedIndex = 0;
                Click(dialog, "Remove");
                Click(dialog, "Save");
                await operation;
                Assert.Equal(["second.kpd"], settings.RecentVaults);
                Assert.Equal("second.kpd", window.FindControl<TextBox>("VaultPath")!.Text);

                operation = window.ManageRecentVaultsAsync();
                dialog = await FindDialogAsync<RecentVaultsDialog>(window, operation, timeout.Token);
                list = Control<ListBox>(dialog, "Paths");
                Click(dialog, "Clear");
                Assert.Single(list.Items);
                Click(dialog, "DismissClear");
                Assert.Single(list.Items);
                Click(dialog, "Clear");
                Click(dialog, "ConfirmClear");
                Assert.Empty(list.Items);
                Click(dialog, "Save");
                await operation;
                Assert.Empty(settings.RecentVaults);
                Assert.Null(settings.LastOpenedVaultPath);
                Assert.False(window.FindControl<Button>("ManageRecentVaultsButton")!.IsEnabled);
            }
            finally { window.Close(); }
        }, timeout.Token);

        static T Control<T>(Window window, string name) where T : Control =>
            window.GetLogicalDescendants().OfType<T>().Single(control => control.Name == name);
        static void Click(Window window, string name) =>
            Control<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
