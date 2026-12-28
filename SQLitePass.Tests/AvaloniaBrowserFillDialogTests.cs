using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    [Fact]
    public async Task BrowserFillDialogRequiresAChoiceForMultipleCandidatesAndReturnsOnlyTheChosenEntry()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            string Text(string key, object[] args) => key + (args.Length == 0 ? "" : ":" + string.Join("|", args));
            var owner = new Window();
            owner.Show();
            var first = new BrowserEntryCandidate(Guid.NewGuid(), 2, "Synthetic first", "first-user", "Work");
            var second = new BrowserEntryCandidate(Guid.NewGuid(), 4, "Synthetic second", "second-user", "Personal");
            var dialog = new BrowserFillDialog("https://example.com", [first, second], Text);
            Task<bool> opening = dialog.ShowDialog<bool>(owner);
            try
            {
                var entries = dialog.FindControl<ComboBox>("Entries")!;
                var continueButton = dialog.FindControl<Button>("ContinueButton")!;
                Assert.Equal(-1, entries.SelectedIndex);
                Assert.False(continueButton.IsEnabled);
                entries.SelectedIndex = 1;
                Assert.True(continueButton.IsEnabled);
                continueButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(await opening);
                Assert.Equal(second, dialog.Result);
            }
            finally
            {
                if (!opening.IsCompleted) dialog.Close(false);
                owner.Close();
            }
            return true;
        }, timeout.Token);
    }
}
