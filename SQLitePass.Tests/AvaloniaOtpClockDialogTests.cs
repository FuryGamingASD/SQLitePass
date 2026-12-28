using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    private sealed class OtpComparisonClock : TimeProvider
    {
        internal DateTimeOffset Utc = DateTimeOffset.Parse("2026-01-01T12:00:00Z");
        internal long Stamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Stamp;
        public override DateTimeOffset GetUtcNow() => Utc;
        internal void Advance(TimeSpan amount) { Utc += amount; Stamp += amount.Ticks; }
    }

    [Fact]
    public async Task CaptureCompareValidateAndExpireWithoutVaultAccess()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            string Text(string key, object[] args) => key + (args.Length == 0 ? "" : ":" + string.Join("|", args));
            var clock = new OtpComparisonClock();
            var owner = new Window();
            owner.Show();
            var dialog = new OtpClockDialog(Text, new OtpClockComparison(clock));
            Task<bool> opening = dialog.ShowDialog<bool>(owner);
            try
            {
                var compare = dialog.FindControl<Button>("Compare")!;
                var result = dialog.FindControl<TextBlock>("Result")!;
                Assert.False(compare.IsEnabled);
                dialog.Capture_Click(null, new RoutedEventArgs());
                Assert.True(compare.IsEnabled);
                Assert.Contains("2026-01-01T12:00:00.000Z", dialog.FindControl<TextBlock>("Captured")!.Text);
                dialog.FindControl<TextBox>("Reference")!.Text = "2026-01-01T12:00:02Z";
                dialog.FindControl<TextBox>("Uncertainty")!.Text = "60001";
                dialog.Compare_Click(null, new RoutedEventArgs());
                Assert.Equal("OtpClockInvalid", result.Text);
                dialog.FindControl<TextBox>("Uncertainty")!.Text = "1000";
                dialog.Compare_Click(null, new RoutedEventArgs());
                Assert.StartsWith("OtpClockResult:", result.Text);
                clock.Advance(TimeSpan.FromMinutes(6));
                dialog.Compare_Click(null, new RoutedEventArgs());
                Assert.Equal("OtpClockExpired", result.Text);
                Assert.False(compare.IsEnabled);
                dialog.Capture_Click(null, new RoutedEventArgs());
                Assert.True(compare.IsEnabled);
            }
            finally { dialog.Close(); await opening; owner.Close(); }
        }, timeout.Token);
    }
}
