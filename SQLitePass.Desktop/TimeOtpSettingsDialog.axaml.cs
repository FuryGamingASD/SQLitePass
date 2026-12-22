using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class TimeOtpSettingsDialog : Window
{
    private static readonly string[] SecretFields =
    [
        "TimeOtp-Secret",
        "TimeOtp-Secret-Hex",
        "TimeOtp-Secret-Base32",
        "TimeOtp-Secret-Base64"
    ];
    private static readonly string[] Algorithms = ["HMAC-SHA-1", "HMAC-SHA-256", "HMAC-SHA-512"];

    private readonly Func<string, object[], string> _text;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private PwCustomField[]? _acceptedFields;
    private bool _initializing = true;
    private bool _secretRevealed;
    private bool _accepted;
    private string _lastCode = "";
    private long _lastSeconds = -1;

    public TimeOtpSettingsDialog() : this(new PwEntry(), (key, _) => key) { }

    internal TimeOtpSettingsDialog(PwEntry entry, Func<string, object[], string> text)
    {
        _text = text;
        InitializeComponent();
        Title = text("TimeOtpSettingsTitle", []);
        SecretEncodingLabel.Text = text("TimeOtpEncoding", []);
        SecretLabel.Text = text("TimeOtpSecret", []);
        LengthLabel.Text = text("TimeOtpLength", []);
        PeriodLabel.Text = text("TimeOtpPeriod", []);
        AlgorithmLabel.Text = text("TimeOtpAlgorithm", []);
        PreviewLabel.Text = text("TimeOtpPreview", []);
        ClockWarning.Text = text("TimeOtpClockWarning", []);
        OtpAuthUriLabel.Text = text("OtpAuthUriLabel", []);
        ImportOtpAuthUri.Content = text("ImportOtpAuth", []);
        ScanOtpAuthQr.Content = text("OtpAuthScanQr", []);
        Reveal.Content = text("TimeOtpRevealSecret", []);
        Save.Content = text("Save", []);
        Cancel.Content = text("Cancel", []);
        SecretEncoding.ItemsSource = SecretFields;
        Algorithm.ItemsSource = Algorithms;

        var existingSecret = entry.CustomFields.FirstOrDefault(field => IsSecretField(field.Key));
        SecretEncoding.SelectedItem = SecretFields.FirstOrDefault(field =>
            field.Equals(existingSecret?.Key, StringComparison.OrdinalIgnoreCase)) ?? SecretFields[2];
        Secret.Text = existingSecret?.Value ?? "";
        Length.Value = ParseOptionalInteger(entry, "TimeOtp-Length", 6, 1, 8);
        Period.Value = ParseOptionalUnsignedInteger(entry, "TimeOtp-Period", 30);
        string? configuredAlgorithm = ReadOptional(entry, "TimeOtp-Algorithm");
        Algorithm.SelectedItem = Algorithms.Contains(configuredAlgorithm, StringComparer.Ordinal)
            ? configuredAlgorithm
            : Algorithms[0];

        Secret.TextChanged += (_, _) => UpdatePreview();
        SecretEncoding.SelectionChanged += (_, _) => UpdatePreview();
        Length.ValueChanged += (_, _) => UpdatePreview();
        Period.ValueChanged += (_, _) => UpdatePreview();
        Algorithm.SelectionChanged += (_, _) => UpdatePreview();
        OtpAuthUri.TextChanged += (_, _) => OtpAuthStatus.IsVisible = false;
        _timer.Tick += (_, _) => UpdatePreview();
        Opened += (_, _) => { UpdatePreview(); _timer.Start(); };
        Closed += (_, _) =>
        {
            _timer.Stop();
            Secret.Clear();
            OtpAuthUri.Clear();
            PreviewCode.Text = "";
            _lastCode = "";
            if (!_accepted) ClearAcceptedFields();
        };

        _initializing = false;
        UpdatePreview();
    }

    internal PwCustomField[] TakeFields()
    {
        PwCustomField[] fields = _acceptedFields ?? throw new InvalidOperationException("OTP settings were not accepted.");
        _acceptedFields = null;
        return fields;
    }

    private static bool IsSecretField(string key) => SecretFields.Contains(key, StringComparer.OrdinalIgnoreCase);

    private static string? ReadOptional(PwEntry entry, string key) => entry.CustomFields
        .FirstOrDefault(field => field.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value.Trim();

    private static decimal ParseOptionalInteger(PwEntry entry, string key, int fallback, int minimum, int maximum) =>
        int.TryParse(ReadOptional(entry, key), NumberStyles.None, CultureInfo.InvariantCulture, out int value) &&
        value >= minimum && value <= maximum ? value : fallback;

    private static decimal ParseOptionalUnsignedInteger(PwEntry entry, string key, uint fallback) =>
        uint.TryParse(ReadOptional(entry, key), NumberStyles.None, CultureInfo.InvariantCulture, out uint value) && value != 0
            ? value
            : fallback;

    private PwCustomField[] BuildFields()
    {
        if (SecretEncoding.SelectedItem is not string secretField || Secret.Text is not { Length: > 0 } secret)
            throw new InvalidDataException(_text("TimeOtpSecretRequired", []));

        return
        [
            new PwCustomField { Key = secretField, Value = secret, IsProtected = true },
            new PwCustomField { Key = "TimeOtp-Length", Value = ((int)(Length.Value ?? 6)).ToString(CultureInfo.InvariantCulture) },
            new PwCustomField { Key = "TimeOtp-Period", Value = ((uint)(Period.Value ?? 30)).ToString(CultureInfo.InvariantCulture) },
            new PwCustomField { Key = "TimeOtp-Algorithm", Value = Algorithm.SelectedItem as string ?? Algorithms[0] }
        ];
    }

    private PwEntry CreatePreviewEntry()
    {
        var preview = new PwEntry();
        foreach (var field in BuildFields()) preview.CustomFields.Add(field);
        return preview;
    }

    private void UpdatePreview()
    {
        if (_initializing || !IsVisible) return;
        PwEntry? preview = null;
        try
        {
            preview = CreatePreviewEntry();
            TimeOtpCode code = TimeOtpService.Generate(preview);
            if (!string.Equals(_lastCode, code.Value, StringComparison.Ordinal))
            {
                _lastCode = code.Value;
                PreviewCode.Text = code.Value;
            }
            long seconds = Math.Max(0, (long)Math.Ceiling(code.TimeUntilExpiry.TotalSeconds));
            if (_lastSeconds != seconds)
            {
                _lastSeconds = seconds;
                Countdown.Text = _text("TimeOtpCountdown", [seconds]);
            }
            Validation.IsVisible = false;
        }
        catch (InvalidDataException error)
        {
            _lastCode = "";
            _lastSeconds = -1;
            PreviewCode.Text = "";
            Countdown.Text = "";
            Validation.Text = error.Message == _text("TimeOtpSecretRequired", [])
                ? error.Message
                : _text("TimeOtpInvalidSettings", []);
            Validation.IsVisible = true;
        }
        finally { preview?.ClearSecrets(); }
    }

    private void Reveal_Click(object? sender, RoutedEventArgs e)
    {
        _secretRevealed = !_secretRevealed;
        Secret.PasswordChar = _secretRevealed ? '\0' : '●';
        Reveal.Content = _text(_secretRevealed ? "TimeOtpHideSecret" : "TimeOtpRevealSecret", []);
    }

    private void ImportOtpAuthUri_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            OtpAuthSettings imported = OtpAuthUriParser.Parse(OtpAuthUri.Text ?? "");
            if (imported.Kind != OtpAuthKind.TimeBased) throw new InvalidDataException("The URI is not TOTP.");
            _initializing = true;
            SecretEncoding.SelectedItem = "TimeOtp-Secret-Base32";
            Secret.Text = imported.Base32Secret;
            Length.Value = imported.Digits;
            Period.Value = imported.PeriodSeconds;
            Algorithm.SelectedItem = imported.KeePassAlgorithm;
            _initializing = false;
            OtpAuthUri.Clear();
            OtpAuthStatus.Text = _text("OtpAuthImportSucceeded", []);
            OtpAuthStatus.IsVisible = true;
            UpdatePreview();
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException)
        {
            _initializing = false;
            OtpAuthStatus.Text = _text("OtpAuthImportFailed", []);
            OtpAuthStatus.IsVisible = true;
        }
    }

    private async void ScanOtpAuthQr_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            string? decoded = await OtpQrImageDecoder.PickAndDecodeAsync(StorageProvider,
                _text("OtpAuthScanQr", []), _text("OtpAuthQrImageType", []));
            if (decoded is null || !IsVisible) return;
            OtpAuthUri.Text = decoded;
            ImportOtpAuthUri_Click(sender, e);
            OtpAuthUri.Clear();
        }
        catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            OtpAuthUri.Clear();
            OtpAuthStatus.Text = _text("OtpAuthScanFailed", []);
            OtpAuthStatus.IsVisible = true;
        }
    }

    internal void Save_Click(object? sender, RoutedEventArgs e)
    {
        PwEntry? preview = null;
        ClearAcceptedFields();
        try
        {
            _acceptedFields = BuildFields();
            preview = CreatePreviewEntry();
            _ = TimeOtpService.Generate(preview);
            _accepted = true;
            Close(true);
        }
        catch (InvalidDataException error)
        {
            ClearAcceptedFields();
            Validation.Text = error.Message == _text("TimeOtpSecretRequired", [])
                ? error.Message
                : _text("TimeOtpInvalidSettings", []);
            Validation.IsVisible = true;
        }
        finally { preview?.ClearSecrets(); }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        ClearAcceptedFields();
        Close(false);
    }

    internal void DiscardFields() => ClearAcceptedFields();

    private void ClearAcceptedFields()
    {
        if (_acceptedFields == null) return;
        foreach (var field in _acceptedFields) field.Value = "";
        _acceptedFields = null;
    }
}
