using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Crypto;

namespace SQLitePass.Desktop;

public sealed partial class KdfSettingsWindow : Window
{
    private readonly MasterKey? _masterKey;
    private readonly Func<string, object[], string> _text;
    private bool _isCalibrating;

    public KdfSettingsWindow() : this(null, (key, _) => key, initialize: true) { }

    public KdfSettingsWindow(MasterKey masterKey, Func<string, object[], string> text)
        : this(masterKey, text, initialize: true) { }

    private KdfSettingsWindow(MasterKey? masterKey, Func<string, object[], string> text, bool initialize)
    {
        _masterKey = masterKey;
        _text = text;
        InitializeComponent();
        Closing += (_, args) => { if (_isCalibrating) args.Cancel = true; };
        Title = Heading.Text = text("KdfSettingsTitle", []);
        AutomationProperties.SetName(this, Heading.Text);
        Description.Text = text("KdfSettingsDescription", []);
        IterationsLabel.Text = text("KdfIterationsLabel", []);
        MemoryLabel.Text = text("KdfMemoryLabel", []);
        ParallelismLabel.Text = text("KdfParallelismLabel", []);
        TargetLabel.Text = text("KdfTargetLabel", []);
        Cancel.Content = text("Cancel", []);
        Calibrate.Content = text("KdfCalibrate", []);
        Apply.Content = text("Save", []);
        AutomationProperties.SetName(Iterations, IterationsLabel.Text);
        AutomationProperties.SetName(MemoryMiB, MemoryLabel.Text);
        AutomationProperties.SetName(Parallelism, ParallelismLabel.Text);
        AutomationProperties.SetName(TargetMilliseconds, TargetLabel.Text);
    }

    public KdfParameters Parameters { get; private set; } = new();

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        if (!TryRead(out KdfParameters parameters)) return;
        Parameters = parameters;
        Close(true);
    }

    private async void Calibrate_Click(object? sender, RoutedEventArgs e)
    {
        if (_masterKey is null)
        {
            Status.Text = _text("KdfCalibrationFailed", []);
            Status.IsVisible = true;
            return;
        }
        if (!TryReadCalibrationInputs(out int memoryKb, out int parallelism, out int targetMilliseconds)) return;
        _isCalibrating = true;
        Iterations.IsEnabled = MemoryMiB.IsEnabled = Parallelism.IsEnabled = TargetMilliseconds.IsEnabled = false;
        Cancel.IsEnabled = Calibrate.IsEnabled = Apply.IsEnabled = false;
        Status.Text = _text("KdfCalibrating", []);
        Status.IsVisible = true;
        try
        {
            KdfCalibrationResult result = await KdfCalibrationService.CalibrateAsync(
                _masterKey, memoryKb, parallelism, targetMilliseconds);
            Iterations.Text = result.Parameters.Iterations.ToString(CultureInfo.InvariantCulture);
            Status.Text = _text("KdfCalibrationSummary", [result.Parameters.Iterations,
                Math.Round(result.EstimatedDuration.TotalMilliseconds), targetMilliseconds]);
            if (result.MaximumIterationsReached)
                Status.Text += " " + _text("KdfCalibrationLimitReached", []);
            Status.IsVisible = true;
        }
        catch (Exception)
        {
            Status.Text = _text("KdfCalibrationFailed", []);
        }
        finally
        {
            _isCalibrating = false;
            if (IsVisible)
            {
                Iterations.IsEnabled = MemoryMiB.IsEnabled = Parallelism.IsEnabled = TargetMilliseconds.IsEnabled = true;
                Cancel.IsEnabled = Calibrate.IsEnabled = Apply.IsEnabled = true;
            }
        }
    }

    private bool TryRead(out KdfParameters parameters)
    {
        parameters = new KdfParameters();
        if (!int.TryParse(Iterations.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int iterations) ||
            !TryReadCalibrationInputs(out int memoryKb, out int parallelism, out _) ||
            iterations is < 1 or > CryptoEngine.MaximumKdfIterations)
        {
            Validation.Text = _text("KdfSettingsInvalid", []);
            Validation.IsVisible = true;
            return false;
        }

        parameters = new KdfParameters(iterations, memoryKb, parallelism);
        try { parameters.Validate(); }
        catch (InvalidDataException)
        {
            Validation.Text = _text("KdfSettingsInvalid", []);
            Validation.IsVisible = true;
            return false;
        }
        Validation.IsVisible = false;
        return true;
    }

    private bool TryReadCalibrationInputs(out int memoryKb, out int parallelism, out int targetMilliseconds)
    {
        memoryKb = parallelism = targetMilliseconds = 0;
        bool valid = int.TryParse(MemoryMiB.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int memoryMiB) &&
            memoryMiB is >= 8 and <= 512 &&
            int.TryParse(Parallelism.Text, NumberStyles.None, CultureInfo.InvariantCulture, out parallelism) &&
            parallelism is >= 1 and <= CryptoEngine.MaximumKdfParallelism &&
            int.TryParse(TargetMilliseconds.Text, NumberStyles.None, CultureInfo.InvariantCulture, out targetMilliseconds) &&
            targetMilliseconds is >= KdfCalibrationService.MinimumTargetMilliseconds and <= KdfCalibrationService.MaximumTargetMilliseconds;
        if (valid)
        {
            memoryKb = checked(memoryMiB * 1024);
            valid = memoryKb >= 8 * parallelism;
        }
        if (valid) return true;

        Validation.Text = _text("KdfSettingsInvalid", []);
        Validation.IsVisible = true;
        return false;
    }
}
