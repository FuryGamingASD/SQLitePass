using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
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
