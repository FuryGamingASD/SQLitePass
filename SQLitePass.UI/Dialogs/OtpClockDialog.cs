using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class OtpClockDialog : Window
{
    private readonly OtpClockComparison _comparison = new();
    private OtpClockComparison.Sample? _sample;

    internal OtpClockDialog()
    {
        string T(string key, params object[] args) => LocalizationManager.GetString(key, args);
        Title = T("OtpClockTitle");
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        SetResourceReference(ForegroundProperty, "TextPrimary");
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);

        var panel = new StackPanel { Margin = new Thickness(20) };
        TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        Button Button(string text) => new() { Content = text, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 8) };
        panel.Children.Add(Label(T("OtpClockInstructions")));
        var capture = Button(T("OtpClockCapture"));
        capture.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(capture);
        var captured = Label("");
        captured.Visibility = Visibility.Collapsed;
        panel.Children.Add(captured);
        var referenceLabel = Label(T("OtpClockReference"));
        panel.Children.Add(referenceLabel);
        var reference = new TextBox { MaxLength = 24, Margin = new Thickness(0, 0, 0, 8), IsUndoEnabled = false };
        System.Windows.Automation.AutomationProperties.SetLabeledBy(reference, referenceLabel);
        panel.Children.Add(reference);
        var uncertaintyLabel = Label(T("OtpClockUncertainty"));
        panel.Children.Add(uncertaintyLabel);
        var uncertainty = new TextBox { MaxLength = 5, Text = "1000", Margin = new Thickness(0, 0, 0, 8), IsUndoEnabled = false };
        System.Windows.Automation.AutomationProperties.SetLabeledBy(uncertainty, uncertaintyLabel);
        panel.Children.Add(uncertainty);
        var result = Label("");
        result.Visibility = Visibility.Collapsed;
        panel.Children.Add(result);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var compare = Button(T("OtpClockCompare"));
        compare.IsEnabled = false;
        var close = Button(T("Close"));
        close.IsCancel = true;
        buttons.Children.Add(compare);
        buttons.Children.Add(close);
        panel.Children.Add(buttons);
        Content = panel;

        void Show(string message) { result.Text = message; result.Visibility = Visibility.Visible; }
        capture.Click += (_, _) =>
        {
            _sample = null;
            compare.IsEnabled = false;
            captured.Visibility = Visibility.Collapsed;
            try
            {
                _sample = _comparison.Capture();
                captured.Text = T("OtpClockCaptured", _sample.LocalUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
                captured.Visibility = Visibility.Visible;
                compare.IsEnabled = true;
                result.Visibility = Visibility.Collapsed;
            }
            catch (InvalidOperationException) { Show(T("OtpClockExpired")); }
        };
        compare.Click += (_, _) =>
        {
            if (_sample is not { } sample) return;
            if (!OtpClockComparison.TryParseUncertainty(uncertainty.Text, out TimeSpan error))
            {
                Show(T("OtpClockInvalid"));
                return;
            }
            try
            {
                var (offset, bound) = OtpClockComparison.FormatResult(_comparison.Compare(sample, reference.Text, error), CultureInfo.CurrentCulture);
                Show(T("OtpClockResult", offset, bound));
            }
            catch (FormatException) { Show(T("OtpClockInvalid")); }
            catch (InvalidOperationException)
            {
                _sample = null;
                compare.IsEnabled = false;
                Show(T("OtpClockExpired"));
            }
        };
        Closed += (_, _) => { _sample = null; reference.Clear(); uncertainty.Clear(); };
    }
}
