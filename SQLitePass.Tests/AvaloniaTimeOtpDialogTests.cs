using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    [Fact]
    public async Task EntryEditorConfiguresTimeOtpAndPreservesUnrelatedCustomFields()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var source = new PwEntry { Title = "TOTP entry" };
            source.CustomFields.Add(new PwCustomField
            {
                EntryId = source.Id, Key = "Unrelated", Value = "preserved", IsProtected = true
            });
            source.CustomFields.Add(new PwCustomField
            {
                EntryId = source.Id, Key = "TimeOtp-Secret-Hex", Value = "313233", IsProtected = true
            });
            using var draft = EntryEditDraft.Create(source);
            var editor = new EntryEditor(draft, (key, _) => key);
            editor.Show();
            try
            {
                Task configuring = editor.ConfigureTimeOtpAsync();
                var dialog = await FindDialogAsync<TimeOtpSettingsDialog>(editor, configuring, timeout.Token);
                dialog.FindControl<ComboBox>("SecretEncoding")!.SelectedItem = "TimeOtp-Secret-Base32";
                dialog.FindControl<TextBox>("Secret")!.Text = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
                dialog.Save_Click(null, new RoutedEventArgs());
                await configuring;

                Assert.Equal("preserved", draft.Current.CustomFields.Single(field => field.Key == "Unrelated").Value);
                Assert.DoesNotContain(draft.Current.CustomFields, field => field.Key == "TimeOtp-Secret-Hex");
                var secret = Assert.Single(draft.Current.CustomFields, field => field.Key == "TimeOtp-Secret-Base32");
                Assert.True(secret.IsProtected);
                Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", secret.Value);
                Assert.Equal(5, draft.Current.CustomFields.Count);
            }
            finally { editor.Close(); }
        }, timeout.Token);
    }

    [Fact]
    public async Task TimeOtpSettingsDialogPreviewsAndReturnsProtectedKeePassFields()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            string Text(string key, object[] args) => key switch
            {
                "TimeOtpSecretRequired" => "A secret is required.",
                "TimeOtpInvalidSettings" => "Invalid OTP settings.",
                "TimeOtpCountdown" => $"New code in {args[0]} s",
                _ => key
            };

            var owner = new Window();
            owner.Show();
            var dialog = new TimeOtpSettingsDialog(new PwEntry(), Text);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<TextBox>("Secret")!.Text = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
            dialog.FindControl<NumericUpDown>("Length")!.Value = 8;
            dialog.FindControl<NumericUpDown>("Period")!.Value = 60;
            dialog.FindControl<ComboBox>("Algorithm")!.SelectedItem = "HMAC-SHA-256";
            Assert.Matches("^\\d{8}$", dialog.FindControl<TextBlock>("PreviewCode")!.Text!);
            Assert.Contains("s", dialog.FindControl<TextBlock>("Countdown")!.Text!, StringComparison.Ordinal);

            dialog.Save_Click(null, new RoutedEventArgs());
            Assert.True(await operation);
            PwCustomField[] fields = dialog.TakeFields();
            Assert.Equal(4, fields.Length);
            Assert.True(fields.Single(field => field.Key == "TimeOtp-Secret-Base32").IsProtected);
            Assert.Equal("8", fields.Single(field => field.Key == "TimeOtp-Length").Value);
            Assert.Equal("60", fields.Single(field => field.Key == "TimeOtp-Period").Value);
            Assert.Equal("HMAC-SHA-256", fields.Single(field => field.Key == "TimeOtp-Algorithm").Value);
            Assert.Empty(dialog.FindControl<TextBox>("Secret")!.Text!);
            owner.Close();
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task TimeOtpDisplayDialogRefreshesCodeCopiesItAndClearsItsEntry()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var entry = new PwEntry();
            entry.CustomFields.Add(new PwCustomField
            {
                Key = "TimeOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", IsProtected = true
            });
            TimeOtpCode? copied = null;
            var dialog = new TimeOtpDisplayDialog(entry, (key, _) => key,
                (otp, _) => { copied = otp; return Task.FromResult("Copied"); });
            dialog.Show();
            var code = dialog.FindControl<TextBlock>("Code")!;
            await WaitForOtpDialogAsync(() => System.Text.RegularExpressions.Regex.IsMatch(code.Text ?? "", "^\\d{6}$"), timeout.Token);
            Assert.Contains("s", dialog.FindControl<TextBlock>("Countdown")!.Text!, StringComparison.Ordinal);
            dialog.FindControl<Button>("Copy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitForOtpDialogAsync(() => copied.HasValue, timeout.Token);
            Assert.Equal(code.Text, copied!.Value.Value);
            Assert.Equal("Copied", dialog.FindControl<TextBlock>("Status")!.Text);

            dialog.FindControl<Button>("CloseButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(entry.CustomFields[0].Value);
        }, timeout.Token);
    }

    [Fact]
    public async Task HmacOtpDisplayDialogCopiesTheGeneratedCodeAndClearsItsControl()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            string? copied = null;
            var dialog = new HmacOtpDisplayDialog("755224", (key, _) => key,
                (code, _) => { copied = code; return Task.FromResult("Copied"); });
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            Assert.Equal("755224", dialog.FindControl<TextBlock>("Code")!.Text);
            dialog.FindControl<Button>("Copy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitForOtpDialogAsync(() => copied != null, timeout.Token);
            Assert.Equal("755224", copied);
            Assert.Equal("Copied", dialog.FindControl<TextBlock>("Status")!.Text);
            dialog.FindControl<Button>("CloseButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await operation;
            Assert.Empty(dialog.FindControl<TextBlock>("Code")!.Text!);
            owner.Close();
        }, timeout.Token);
    }

    private static async Task WaitForOtpDialogAsync(Func<bool> condition, CancellationToken token)
    {
        while (!condition()) await Task.Delay(20, token);
    }
}
