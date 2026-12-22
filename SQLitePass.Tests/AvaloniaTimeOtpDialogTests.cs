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
                dialog.FindControl<TextBox>("Secret")!.Text = TestOtpData.Base32Secret;
                dialog.Save_Click(null, new RoutedEventArgs());
                await configuring;

                Assert.Equal("preserved", draft.Current.CustomFields.Single(field => field.Key == "Unrelated").Value);
                Assert.DoesNotContain(draft.Current.CustomFields, field => field.Key == "TimeOtp-Secret-Hex");
                var secret = Assert.Single(draft.Current.CustomFields, field => field.Key == "TimeOtp-Secret-Base32");
                Assert.True(secret.IsProtected);
                Assert.Equal(TestOtpData.Base32Secret, secret.Value);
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
                "TimeOtpClockWarning" => "Check automatic time synchronization.",
                _ => key
            };

            var owner = new Window();
            owner.Show();
            var dialog = new TimeOtpSettingsDialog(new PwEntry(), Text);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<TextBox>("Secret")!.Text = TestOtpData.Base32Secret;
            dialog.FindControl<NumericUpDown>("Length")!.Value = 8;
            dialog.FindControl<NumericUpDown>("Period")!.Value = 60;
            dialog.FindControl<ComboBox>("Algorithm")!.SelectedItem = "HMAC-SHA-256";
            Assert.Matches("^\\d{8}$", dialog.FindControl<TextBlock>("PreviewCode")!.Text!);
            Assert.Contains("s", dialog.FindControl<TextBlock>("Countdown")!.Text!, StringComparison.Ordinal);
            Assert.Equal("Check automatic time synchronization.", dialog.FindControl<TextBlock>("ClockWarning")!.Text);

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
    public async Task TimeOtpSettingsDialogImportsOtpauthTotpUriIntoKeePassFields()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            string Text(string key, object[] args) => key;
            var owner = new Window();
            owner.Show();
            var dialog = new TimeOtpSettingsDialog(new PwEntry(), Text);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<TextBox>("OtpAuthUri")!.Text =
                $"otpauth://totp/Example%3Aalice?secret={TestOtpData.Base32Secret}&issuer=Example&algorithm=SHA512&digits=8&period=45";
            dialog.FindControl<Button>("ImportOtpAuthUri")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal("TimeOtp-Secret-Base32", dialog.FindControl<ComboBox>("SecretEncoding")!.SelectedItem);
            Assert.Equal(8m, dialog.FindControl<NumericUpDown>("Length")!.Value);
            Assert.Equal(45m, dialog.FindControl<NumericUpDown>("Period")!.Value);
            Assert.Equal("HMAC-SHA-512", dialog.FindControl<ComboBox>("Algorithm")!.SelectedItem);
            Assert.Matches("^\\d{8}$", dialog.FindControl<TextBlock>("PreviewCode")!.Text!);
            Assert.Empty(dialog.FindControl<TextBox>("OtpAuthUri")!.Text!);
            Assert.Equal("OtpAuthImportSucceeded", dialog.FindControl<TextBlock>("OtpAuthStatus")!.Text);

            dialog.Close(false);
            Assert.False(await operation);
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task HmacOtpSettingsDialogPreviewsWithoutAdvancingAndReturnsProtectedFields()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            string Text(string key, object[] args) => key switch
            {
                "HmacOtpSecretRequired" => "A secret is required.",
                "HmacOtpInvalidSettings" => "The secret or counter is invalid.",
                _ => key
            };

            var source = new PwEntry();
            source.CustomFields.Add(new PwCustomField
            {
                Key = "hmacotp-secret", Value = TestOtpData.Utf8Secret, IsProtected = true
            });
            source.CustomFields.Add(new PwCustomField { Key = "HmacOtp-Counter", Value = "4" });
            var owner = new Window();
            owner.Show();
            var dialog = new HmacOtpSettingsDialog(source, Text);
            Assert.Equal("HmacOtp-Secret", dialog.FindControl<ComboBox>("SecretEncoding")!.SelectedItem);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<ComboBox>("SecretEncoding")!.SelectedItem = "HmacOtp-Secret-Base32";
            dialog.FindControl<TextBox>("Secret")!.Text = TestOtpData.Base32Secret;
            var code = dialog.FindControl<TextBlock>("PreviewCode")!;
            Assert.Equal(HmacCodeForCounter(4), code.Text);
            dialog.FindControl<TextBox>("Counter")!.Text = "5";
            Assert.Equal(HmacCodeForCounter(5), code.Text);

            dialog.Save_Click(null, new RoutedEventArgs());
            Assert.True(await operation);
            PwCustomField[] fields = dialog.TakeFields();
            Assert.Equal("5", fields.Single(field => field.Key == "HmacOtp-Counter").Value);
            Assert.False(fields.Single(field => field.Key == "HmacOtp-Counter").IsProtected);
            Assert.True(fields.Single(field => field.Key == "HmacOtp-Secret-Base32").IsProtected);
            Assert.Equal(TestOtpData.Base32Secret, fields.Single(field => field.IsProtected).Value);
            Assert.Equal("4", source.CustomFields.Single(field => field.Key == "HmacOtp-Counter").Value);
            Assert.Empty(dialog.FindControl<TextBox>("Secret")!.Text!);
            foreach (var field in fields) field.Value = "";
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task HmacOtpSettingsDialogImportsOtpauthHotpUriAndCounter()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            string Text(string key, object[] args) => key;
            var owner = new Window();
            owner.Show();
            var dialog = new HmacOtpSettingsDialog(new PwEntry(), Text);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<TextBox>("OtpAuthUri")!.Text =
                $"otpauth://hotp/Example%3Aalice?secret={TestOtpData.Base32Secret}&issuer=Example&counter=9";
            dialog.FindControl<Button>("ImportOtpAuthUri")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal("HmacOtp-Secret-Base32", dialog.FindControl<ComboBox>("SecretEncoding")!.SelectedItem);
            Assert.Equal("9", dialog.FindControl<TextBox>("Counter")!.Text);
            Assert.Equal(HmacCodeForCounter(9), dialog.FindControl<TextBlock>("PreviewCode")!.Text);
            Assert.Empty(dialog.FindControl<TextBox>("OtpAuthUri")!.Text!);
            Assert.Equal("OtpAuthImportSucceeded", dialog.FindControl<TextBlock>("OtpAuthStatus")!.Text);

            dialog.Close(false);
            Assert.False(await operation);
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task EntryEditorConfiguresHmacOtpAndPreservesOtherOtpAndCustomFields()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            string Text(string key, object[] args) => key switch
            {
                "HmacOtpSecretRequired" => "A secret is required.",
                "HmacOtpInvalidSettings" => "The secret or counter is invalid.",
                _ => key
            };

            var source = new PwEntry { Title = "HOTP entry" };
            source.CustomFields.Add(new PwCustomField
            {
                EntryId = source.Id, Key = "Unrelated", Value = "preserved", IsProtected = true
            });
            source.CustomFields.Add(new PwCustomField
            {
                EntryId = source.Id, Key = "TimeOtp-Secret-Hex", Value = "313233", IsProtected = true
            });
            source.CustomFields.Add(new PwCustomField
            {
                EntryId = source.Id, Key = "HmacOtp-Secret-Hex", Value = "313233", IsProtected = true
            });
            source.CustomFields.Add(new PwCustomField { EntryId = source.Id, Key = "HmacOtp-Counter", Value = "3" });
            using var draft = EntryEditDraft.Create(source);
            var editor = new EntryEditor(draft, Text);
            editor.Show();
            try
            {
                Task configuring = editor.ConfigureHmacOtpAsync();
                var dialog = await FindDialogAsync<HmacOtpSettingsDialog>(editor, configuring, timeout.Token);
                dialog.FindControl<ComboBox>("SecretEncoding")!.SelectedItem = "HmacOtp-Secret-Base32";
                dialog.FindControl<TextBox>("Secret")!.Text = TestOtpData.Base32Secret;
                dialog.FindControl<TextBox>("Counter")!.Text = "0";
                dialog.Save_Click(null, new RoutedEventArgs());
                await configuring;

                Assert.Equal("preserved", draft.Current.CustomFields.Single(field => field.Key == "Unrelated").Value);
                Assert.Contains(draft.Current.CustomFields, field => field.Key == "TimeOtp-Secret-Hex");
                Assert.DoesNotContain(draft.Current.CustomFields, field => field.Key == "HmacOtp-Secret-Hex");
                var secret = Assert.Single(draft.Current.CustomFields, field => field.Key == "HmacOtp-Secret-Base32");
                Assert.True(secret.IsProtected);
                Assert.Equal(TestOtpData.Base32Secret, secret.Value);
                Assert.Equal("0", draft.Current.CustomFields.Single(field => field.Key == "HmacOtp-Counter").Value);
                Assert.Equal(4, draft.Current.CustomFields.Count);
            }
            finally { editor.Close(); }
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
                Key = "TimeOtp-Secret-Base32", Value = TestOtpData.Base32Secret, IsProtected = true
            });
            TimeOtpCode? copied = null;
            var dialog = new TimeOtpDisplayDialog(entry, (key, _) => key,
                (otp, _) => { copied = otp; return Task.FromResult("Copied"); });
            dialog.Show();
            var code = dialog.FindControl<TextBlock>("Code")!;
            await WaitForOtpDialogAsync(() => System.Text.RegularExpressions.Regex.IsMatch(code.Text ?? "", "^\\d{6}$"), timeout.Token);
            Assert.Contains("s", dialog.FindControl<TextBlock>("Countdown")!.Text!, StringComparison.Ordinal);
            Assert.Equal("TimeOtpClockWarning", dialog.FindControl<TextBlock>("ClockWarning")!.Text);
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

    private static string HmacCodeForCounter(ulong counter)
    {
        var entry = new PwEntry();
        entry.CustomFields.Add(new PwCustomField
        {
            Key = "HmacOtp-Secret-Base32", Value = TestOtpData.Base32Secret, IsProtected = true
        });
        entry.CustomFields.Add(new PwCustomField
        {
            Key = "HmacOtp-Counter", Value = counter.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });
        try { return HmacOtpService.GenerateNext(entry).Value; }
        finally { entry.ClearSecrets(); }
    }
}
