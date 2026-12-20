using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class HmacOtpSettingsDialog : Window
{
    private static readonly string[] SecretFields =
    [
        "HmacOtp-Secret",
        "HmacOtp-Secret-Hex",
        "HmacOtp-Secret-Base32",
        "HmacOtp-Secret-Base64"
    ];

    private readonly Func<string, object[], string> _text;
    private PwCustomField[]? _acceptedFields;
    private bool _initializing = true;
    private bool _secretRevealed;
    private bool _accepted;
    private string _lastCode = "";

    public HmacOtpSettingsDialog() : this(new PwEntry(), (key, _) => key) { }

    internal HmacOtpSettingsDialog(PwEntry entry, Func<string, object[], string> text)
    {
        _text = text;
        InitializeComponent();
        Title = text("HmacOtpSettingsTitle", []);
        SecretEncodingLabel.Text = text("TimeOtpEncoding", []);
        SecretLabel.Text = text("TimeOtpSecret", []);
        CounterLabel.Text = text("HmacOtpCounter", []);
        PreviewLabel.Text = text("HmacOtpPreview", []);
        PreviewNote.Text = text("HmacOtpPreviewNote", []);
        OtpAuthUriLabel.Text = text("OtpAuthUriLabel", []);
        ImportOtpAuthUri.Content = text("ImportOtpAuth", []);
        ScanOtpAuthQr.Content = text("OtpAuthScanQr", []);
        Reveal.Content = text("TimeOtpRevealSecret", []);
        Save.Content = text("Save", []);
        Cancel.Content = text("Cancel", []);
        SecretEncoding.ItemsSource = SecretFields;

        var existingSecret = entry.CustomFields.FirstOrDefault(field => IsSecretField(field.Key));
        SecretEncoding.SelectedItem = SecretFields.FirstOrDefault(field =>
            field.Equals(existingSecret?.Key, StringComparison.OrdinalIgnoreCase)) ?? SecretFields[2];
        Secret.Text = existingSecret?.Value ?? "";
        Counter.Text = entry.CustomFields.FirstOrDefault(field =>
            field.Key.Equals("HmacOtp-Counter", StringComparison.OrdinalIgnoreCase))?.Value ?? "0";

        Secret.TextChanged += (_, _) => UpdatePreview();
        SecretEncoding.SelectionChanged += (_, _) => UpdatePreview();
        Counter.TextChanged += (_, _) => UpdatePreview();
        OtpAuthUri.TextChanged += (_, _) => OtpAuthStatus.IsVisible = false;
        Opened += (_, _) => UpdatePreview();
        Closed += (_, _) =>
        {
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
        PwCustomField[] fields = _acceptedFields ?? throw new InvalidOperationException("HOTP settings were not accepted.");
        _acceptedFields = null;
        return fields;
    }

    internal void DiscardFields() => ClearAcceptedFields();

    private static bool IsSecretField(string key) => SecretFields.Contains(key, StringComparer.OrdinalIgnoreCase);

    private PwCustomField[] BuildFields()
    {
        if (SecretEncoding.SelectedItem is not string secretField || Secret.Text is not { Length: > 0 } secret)
            throw new InvalidDataException(_text("HmacOtpSecretRequired", []));
        if (!ulong.TryParse(Counter.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong counter) ||
            counter == ulong.MaxValue)
            throw new InvalidDataException(_text("HmacOtpInvalidSettings", []));

        return
        [
            new PwCustomField { Key = secretField, Value = secret, IsProtected = true },
            new PwCustomField { Key = "HmacOtp-Counter", Value = counter.ToString(CultureInfo.InvariantCulture) }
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
            HmacOtpGeneration generated = HmacOtpService.GenerateNext(preview);
            if (!string.Equals(_lastCode, generated.Value, StringComparison.Ordinal))
            {
                _lastCode = generated.Value;
                PreviewCode.Text = generated.Value;
            }
            Validation.IsVisible = false;
        }
        catch (InvalidDataException error)
        {
            _lastCode = "";
            PreviewCode.Text = "";
            Validation.Text = error.Message == _text("HmacOtpSecretRequired", [])
                ? error.Message
                : _text("HmacOtpInvalidSettings", []);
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
            if (imported.Kind != OtpAuthKind.CounterBased) throw new InvalidDataException("The URI is not HOTP.");
            _initializing = true;
            SecretEncoding.SelectedItem = "HmacOtp-Secret-Base32";
            Secret.Text = imported.Base32Secret;
            Counter.Text = imported.Counter.ToString(CultureInfo.InvariantCulture);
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
            _ = HmacOtpService.GenerateNext(preview);
            _accepted = true;
            Close(true);
        }
        catch (InvalidDataException error)
        {
            ClearAcceptedFields();
            Validation.Text = error.Message == _text("HmacOtpSecretRequired", [])
                ? error.Message
                : _text("HmacOtpInvalidSettings", []);
            Validation.IsVisible = true;
        }
        finally { preview?.ClearSecrets(); }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        ClearAcceptedFields();
        Close(false);
    }

    private void ClearAcceptedFields()
    {
        if (_acceptedFields == null) return;
        foreach (var field in _acceptedFields) field.Value = "";
        _acceptedFields = null;
    }
}
