using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Automation;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    [Fact]
    public async Task HistoryMaintenanceDialogDefaultsValidatesAndAcceptsAge()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var dialog = new HistoryMaintenanceWindow((key, _) => key);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            Assert.Equal(365, dialog.DaysValue);
            Assert.Equal("HistoryMaintenanceTitle", AutomationProperties.GetName(dialog));

            dialog.FindControl<TextBox>("Days")!.Text = "0";
            dialog.FindControl<Button>("Run")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(dialog.FindControl<TextBlock>("Validation")!.IsVisible);

            dialog.FindControl<TextBox>("Days")!.Text = "30";
            dialog.FindControl<Button>("Run")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation.WaitAsync(timeout.Token));
            Assert.Equal(30, dialog.DaysValue);
            owner.Close();
        }, timeout.Token);
    }
}
