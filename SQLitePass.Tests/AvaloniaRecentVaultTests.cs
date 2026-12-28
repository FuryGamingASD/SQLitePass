using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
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
