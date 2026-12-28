using Avalonia.Interactivity;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void OtpClock_Click(object? sender, RoutedEventArgs e) =>
        await ShowOwnedAsync(new OtpClockDialog(Text));
}
