using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class OtpClockDialog : Window
{
    private readonly OtpClockComparison _comparison;
    private readonly Func<string, object[], string> _text;
    private OtpClockComparison.Sample? _sample;

    public OtpClockDialog() : this((key, _) => key) { }

    internal OtpClockDialog(Func<string, object[], string> text, OtpClockComparison? comparison = null)
    {
        _text = text;
        _comparison = comparison ?? new();
        InitializeComponent();
        Title = text("OtpClockTitle", []);
        Instructions.Text = text("OtpClockInstructions", []);
        Capture.Content = text("OtpClockCapture", []);
        ReferenceLabel.Text = text("OtpClockReference", []);
        UncertaintyLabel.Text = text("OtpClockUncertainty", []);
        Compare.Content = text("OtpClockCompare", []);
        CloseButton.Content = text("Close", []);
        Closed += (_, _) => { _sample = null; Reference.Clear(); Uncertainty.Clear(); };
    }

    internal void Capture_Click(object? sender, RoutedEventArgs e)
    {
        _sample = null;
        Compare.IsEnabled = false;
        Captured.IsVisible = false;
        try
        {
            _sample = _comparison.Capture();
            Captured.Text = _text("OtpClockCaptured", [_sample.LocalUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)]);
            Captured.IsVisible = true;
            Compare.IsEnabled = true;
            Result.IsVisible = false;
        }
        catch (InvalidOperationException) { ShowResult("OtpClockExpired"); }
    }

    internal void Compare_Click(object? sender, RoutedEventArgs e)
    {
        if (_sample is not { } sample) return;
        if (!OtpClockComparison.TryParseUncertainty(Uncertainty.Text, out TimeSpan uncertainty))
        {
            ShowResult("OtpClockInvalid");
            return;
        }
        try
        {
            var result = _comparison.Compare(sample, Reference.Text ?? "", uncertainty);
            var (offset, error) = OtpClockComparison.FormatResult(result, CultureInfo.CurrentCulture);
            Result.Text = _text("OtpClockResult", [offset, error]);
            Result.IsVisible = true;
        }
        catch (FormatException) { ShowResult("OtpClockInvalid"); }
        catch (InvalidOperationException)
        {
            _sample = null;
            Compare.IsEnabled = false;
            ShowResult("OtpClockExpired");
        }
    }

    private void ShowResult(string key) { Result.Text = _text(key, []); Result.IsVisible = true; }
    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
