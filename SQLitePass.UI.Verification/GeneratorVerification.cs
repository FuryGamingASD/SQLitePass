using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;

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
            Require(dialog.ResultPassword.Length == 0, "A stale password remained usable after editing.");
            await Task.Delay(500);
            Require(dialog.ResultPassword.Length == 0, "Invalid pattern produced a password.");
            dialog.FindName("ProfileSelector").As<ComboBox>().SelectedIndex = -1;
            dialog.FindName("ProfileSelector").As<ComboBox>().SelectedIndex = 0;
            Require(dialog.FindName("TxtPattern").As<TextBox>().Text == "H{12}" &&
                dialog.FindName("ChkUnique").As<CheckBox>().IsChecked == true, "Profile selection did not restore options.");
            await WaitForAsync(() => dialog.ResultPassword.Length == 12);
            dialog.FindName("BtnDeleteProfile").As<Button>().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!AppSettingsManager.GetPasswordGeneratorProfiles().Any(p => p.Name == "Synthetic verifier"),
                "Profile deletion did not persist.");
            return new { SyntheticOnly = true, SettingsIsolated = true, WindowsShown = false,
                ProfileRoundTrip = true, AutomaticDefault = true, InvalidPatternRejected = true, StalePasswordCleared = true };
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
