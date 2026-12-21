using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Automation;
using SQLitePass.Core.Crypto;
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

    [Fact]
    public async Task KdfSettingsDialogValidatesAndReturnsParametersForANewVault()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            using var master = new MasterKey("synthetic-kdf-dialog-password");
            var owner = new Window();
            owner.Show();
            var dialog = new KdfSettingsWindow(master, (key, _) => key);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            Assert.Equal(new KdfParameters(), dialog.Parameters);

            dialog.FindControl<TextBox>("Iterations")!.Text = "0";
            dialog.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(dialog.FindControl<TextBlock>("Validation")!.IsVisible);

            dialog.FindControl<TextBox>("Iterations")!.Text = "5";
            dialog.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation.WaitAsync(timeout.Token));
            Assert.Equal(new KdfParameters(5, 64 * 1024, 2), dialog.Parameters);
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task KdfSettingsDialogRunsLocalCalibrationBeforeApplyingParameters()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            using var master = new MasterKey("synthetic-kdf-calibration-ui-password");
            var owner = new Window();
            owner.Show();
            var dialog = new KdfSettingsWindow(master, (key, _) => key);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<TextBox>("MemoryMiB")!.Text = "8";
            dialog.FindControl<TextBox>("Parallelism")!.Text = "1";
            dialog.FindControl<TextBox>("TargetMilliseconds")!.Text = "100";
            dialog.FindControl<Button>("Calibrate")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            var status = dialog.FindControl<TextBlock>("Status")!;
            while (status.Text == "KdfCalibrating" && DateTime.UtcNow < deadline)
                await Task.Delay(20, timeout.Token);

            Assert.StartsWith("KdfCalibrationSummary", status.Text);
            Assert.InRange(int.Parse(dialog.FindControl<TextBox>("Iterations")!.Text!),
                1, CryptoEngine.MaximumKdfIterations);
            dialog.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation.WaitAsync(timeout.Token));
            Assert.Equal(8192, dialog.Parameters.MemoryKb);
            Assert.Equal(1, dialog.Parameters.Parallelism);
            owner.Close();
        }, timeout.Token);
    }
}
