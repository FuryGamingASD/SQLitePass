using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class TimeOtpDisplayDialog : Window
{
    private readonly PwEntry _entry;
    private readonly Func<string, object[], string> _text;
    private readonly Func<TimeOtpCode, CancellationToken, Task<string>> _copy;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private TimeOtpCode? _current;
    private bool _copying;
    private string _lastCode = "";
    private long _lastSeconds = -1;

    public TimeOtpDisplayDialog() : this(new PwEntry(), (key, _) => key, (_, _) => Task.FromResult("")) { }

    internal TimeOtpDisplayDialog(PwEntry entry, Func<string, object[], string> text,
        Func<TimeOtpCode, CancellationToken, Task<string>> copy)
    {
        _entry = entry;
        _text = text;
        _copy = copy;
        InitializeComponent();
        Title = text("TimeOtpShowTitle", []);
        TitleText.Text = text("TimeOtpShowTitle", []);
        ClockWarning.Text = text("TimeOtpClockWarning", []);
        Copy.Content = text("Copy", []);
        CloseButton.Content = text("Close", []);
        _timer.Tick += (_, _) => UpdateCode();
        Opened += (_, _) => { UpdateCode(); _timer.Start(); };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _entry.ClearSecrets();
            _current = null;
            Code.Text = "";
            _lastCode = "";
        };
    }

    private void UpdateCode()
    {
        try
        {
            TimeOtpCode otp = TimeOtpService.Generate(_entry);
            _current = otp;
            if (!string.Equals(_lastCode, otp.Value, StringComparison.Ordinal))
            {
                _lastCode = otp.Value;
                Code.Text = otp.Value;
                Status.IsVisible = false;
            }
            long seconds = Math.Max(0, (long)Math.Ceiling(otp.TimeUntilExpiry.TotalSeconds));
            if (seconds != _lastSeconds)
            {
                _lastSeconds = seconds;
                Countdown.Text = _text("TimeOtpCountdown", [seconds]);
            }
            Copy.IsEnabled = !_copying;
        }
        catch (InvalidDataException)
        {
            _current = null;
            _lastCode = "";
            _lastSeconds = -1;
            Code.Text = "";
            Countdown.Text = "";
            Status.Text = _text("TimeOtpUnavailable", []);
            Status.IsVisible = true;
            Copy.IsEnabled = false;
        }
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (_copying || _current is not { } otp) return;
        _copying = true;
        Copy.IsEnabled = false;
        try
        {
            Status.Text = await _copy(otp, CancellationToken.None);
            Status.IsVisible = true;
        }
        catch (Exception error)
        {
            AppLogger.LogError("Unable to copy the time-based code", error);
            Status.Text = _text("ClipboardBusy", []);
            Status.IsVisible = true;
        }
        finally
        {
            _copying = false;
            Copy.IsEnabled = _current.HasValue;
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
