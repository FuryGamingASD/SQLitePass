using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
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
