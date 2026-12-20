using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class HmacOtpDisplayDialog : Window
{
    private string _code;
    private readonly Func<string, object[], string> _text;
    private readonly Func<string, CancellationToken, Task<string>> _copy;
    private bool _copying;

    public HmacOtpDisplayDialog() : this("", (key, _) => key, (_, _) => Task.FromResult("")) { }

    internal HmacOtpDisplayDialog(string code, Func<string, object[], string> text,
        Func<string, CancellationToken, Task<string>> copy)
    {
        _code = code;
        _text = text;
        _copy = copy;
        InitializeComponent();
        Title = text("HmacOtpShowTitle", []);
        TitleText.Text = text("HmacOtpShowTitle", []);
        Code.Text = code;
        Copy.Content = text("Copy", []);
        CloseButton.Content = text("Close", []);
        Closed += (_, _) => { _code = ""; Code.Text = ""; };
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (_copying || _code.Length == 0) return;
        _copying = true;
        Copy.IsEnabled = false;
        try
        {
            Status.Text = await _copy(_code, CancellationToken.None);
            Status.IsVisible = true;
        }
        catch (Exception error)
        {
            AppLogger.LogError("Unable to copy the HMAC-based code", error);
            Status.Text = _text("ClipboardBusy", []);
            Status.IsVisible = true;
        }
        finally
        {
            _copying = false;
            Copy.IsEnabled = _code.Length > 0;
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
