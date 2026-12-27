using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Automation;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    [Fact]
    public async Task GroupBatchEditDialogReturnsOnlyExplicitlySelectedProperties()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var group = new PwGroup { Name = "Synthetic group" };
            var dialog = new GroupBatchEditWindow([new GroupBatchChoice(group, "Synthetic / Group")], (key, _) => key, []);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            var list = dialog.FindControl<ListBox>("GroupList")!;
            Assert.Equal(1, list.ItemCount);
            Assert.Equal("GroupBatchEditTitle", AutomationProperties.GetName(dialog));
            Assert.IsType<CheckBox>(list.Items[0]).IsChecked = true;
            dialog.FindControl<CheckBox>("NameApply")!.IsChecked = true;
            dialog.FindControl<TextBox>("GroupName")!.Text = "Renamed group";
            dialog.FindControl<CheckBox>("TagsApply")!.IsChecked = true;
            dialog.FindControl<TextBox>("Tags")!.Text = "finance;work";
            dialog.FindControl<CheckBox>("IconIndexApply")!.IsChecked = true;
            dialog.FindControl<TextBox>("IconIndex")!.Text = "68";
            dialog.FindControl<CheckBox>("ExpiryApply")!.IsChecked = true;
            dialog.FindControl<CheckBox>("ExpiryEnabled")!.IsChecked = true;
            dialog.FindControl<DatePicker>("ExpiryDate")!.SelectedDate = new DateTimeOffset(2027, 6, 15, 0, 0, 0, TimeSpan.Zero);
            dialog.FindControl<Button>("Apply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation.WaitAsync(timeout.Token));
            Assert.True(dialog.Options?.ApplyIconIndex == true);
            Assert.Equal(68, dialog.Options?.IconIndex);
            Assert.True(dialog.Options?.ApplyName == true);
            Assert.Equal("Renamed group", dialog.Options?.Name);
            Assert.True(dialog.Options?.ApplyTags == true);
            Assert.Equal("finance;work", dialog.Options?.Tags);
            Assert.True(dialog.Options?.ApplyExpiryDate == true);
            Assert.Equal(new DateTime(2027, 6, 15), dialog.Options?.ExpiryDate);
            Assert.False(dialog.Options?.ApplyNotes == true);
            Assert.False(dialog.Options?.ApplyIsExpanded == true);
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task CustomIconMaintenanceDialogListsOnlyUnusedIconsAndReturnsSelection()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            Guid unused = Guid.NewGuid();
            var dialog = new CustomIconMaintenanceWindow(new CustomIconMaintenanceReport([
                new(unused, "Synthetic unused icon", null, 0),
                new(Guid.NewGuid(), "Synthetic referenced icon", null, 1)]), (key, _) => key);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            Assert.Equal(1, dialog.FindControl<ListBox>("IconList")!.ItemCount);
            var item = Assert.IsType<CheckBox>(dialog.FindControl<ListBox>("IconList")!.Items[0]);
            item.IsChecked = true;
            dialog.FindControl<Button>("Remove")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation.WaitAsync(timeout.Token));
            Assert.Equal(CustomIconMaintenanceAction.RemoveSelected, dialog.Action);
            Assert.Equal([unused], dialog.SelectedUuids);
            owner.Close();
        }, timeout.Token);
    }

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
