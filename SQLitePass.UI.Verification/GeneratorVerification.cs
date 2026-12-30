using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Verification;

internal static class GeneratorVerification
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var elapsed = Stopwatch.StartNew();
        while (!condition())
        {
            if (elapsed.Elapsed > TimeSpan.FromSeconds(15))
                throw new TimeoutException("Synthetic generator verification timed out.");
            await Task.Delay(50);
        }
    }

    public static async Task<object> VerifyAsync()
    {
        // The verifier sets SQLitePass.SettingsDirectory to a fresh temporary directory.
        var previousContext = SynchronizationContext.Current;
        var dialog = new PasswordGeneratorDialog();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dialog.Dispatcher));
        try
        {
            var previewPasswords = dialog.FindName("LstPreviewPasswords").As<ListBox>();
            await WaitForAsync(() => previewPasswords.Items.Count > 1);
            Require(previewPasswords.Items.Count <= PasswordGeneratorPreview.MaximumPasswordCount,
                "The WPF password preview exceeded the shared result limit.");
            var previewText = previewPasswords.Items[^1] as string ??
                throw new InvalidDataException("The WPF password preview did not contain text results.");
            previewPasswords.SelectedIndex = previewPasswords.Items.Count - 1;
            Require(dialog.ResultPassword == previewText, "Selecting a WPF preview did not select that exact password.");
            Require(dialog.FindName("TxtAverageEntropy").As<TextBlock>().Text.Length > 0,
                "The WPF password preview did not show the shared average quality estimate.");

            dialog.FindName("ChkPattern").As<CheckBox>().IsChecked = true;
            dialog.FindName("TxtPattern").As<TextBox>().Text = "H{12}";
            dialog.FindName("ChkUnique").As<CheckBox>().IsChecked = true;
            await WaitForAsync(() => dialog.ResultPassword.Length == 12);
            Require(dialog.ResultPassword.Distinct().Count() == 12, "Unique pattern characters were not respected.");
            dialog.FindName("ProfileName").As<TextBox>().Text = "Synthetic verifier";
            dialog.FindName("ChkAutomatic").As<CheckBox>().IsChecked = true;
            dialog.FindName("BtnSaveProfile").As<Button>().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var profile = AppSettingsManager.GetPasswordGeneratorProfiles().Single(p => p.Name == "Synthetic verifier");
            Require(profile.UseForNewEntries && profile.Options.UsePattern && profile.Options.Pattern == "H{12}" &&
                profile.Options.EachCharacterAtMostOnce, "WPF profile did not preserve generator options.");
            dialog.FindName("TxtPattern").As<TextBox>().Text = "{";
            Require(dialog.ResultPassword.Length == 0 && previewPasswords.Items.Count == 0,
                "A stale WPF password or preview remained usable after editing.");
            await Task.Delay(500);
            Require(dialog.ResultPassword.Length == 0 && previewPasswords.Items.Count == 0,
                "An invalid pattern produced a password or preview.");
            dialog.FindName("ProfileSelector").As<ComboBox>().SelectedIndex = -1;
            dialog.FindName("ProfileSelector").As<ComboBox>().SelectedIndex = 0;
            Require(dialog.FindName("TxtPattern").As<TextBox>().Text == "H{12}" &&
                dialog.FindName("ChkUnique").As<CheckBox>().IsChecked == true, "Profile selection did not restore options.");
            await WaitForAsync(() => dialog.ResultPassword.Length == 12);
            dialog.FindName("BtnDeleteProfile").As<Button>().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!AppSettingsManager.GetPasswordGeneratorProfiles().Any(p => p.Name == "Synthetic verifier"),
                "Profile deletion did not persist.");
            int profilesBeforeDerivation = AppSettingsManager.GetPasswordGeneratorProfiles().Count;
            var derivedDialog = new PasswordGeneratorDialog("A1");
            try
            {
                Require(object.Equals(derivedDialog.FindName("ProfileSelector").As<ComboBox>().SelectedValue,
                        LocalizationManager.GetString("GenDeriveFromPrevious")) &&
                    derivedDialog.FindName("ProfileName").As<TextBox>().Text.Length == 0 &&
                    derivedDialog.FindName("ChkAutomatic").As<CheckBox>().IsChecked == false &&
                    derivedDialog.FindName("SliderLength").As<Slider>().Minimum == 1,
                    "WPF did not select a non-persistent profile derived from the previous password.");
                await WaitForAsync(() => derivedDialog.ResultPassword.Length == 2);
                Require(AppSettingsManager.GetPasswordGeneratorProfiles().Count == profilesBeforeDerivation,
                    "The derived generator profile was persisted without an explicit save.");
            }
            finally { derivedDialog.Close(); }
            return new { SyntheticOnly = true, SettingsIsolated = true, WindowsShown = false,
                ProfileRoundTrip = true, AutomaticDefault = true, InvalidPatternRejected = true,
                StalePasswordCleared = true, MultiplePreviewSelection = true, PreviewBounded = true,
                SharedQualityEstimate = true, DerivedPreviousPasswordProfile = true,
                DerivedProfileWasNotPersisted = true };
        }
        finally
        {
            dialog.Close();
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    private static T As<T>(this object value) where T : class =>
        value as T ?? throw new InvalidDataException("A generator control was not found.");
}
