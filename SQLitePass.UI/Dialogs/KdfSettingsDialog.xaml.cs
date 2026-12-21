using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using SQLitePass.Core.Crypto;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class KdfSettingsDialog : Window
{
    private readonly MasterKey _masterKey;
    private bool _isCalibrating;

    public KdfSettingsDialog(MasterKey masterKey)
    {
        _masterKey = masterKey;
        InitializeComponent();
        Closing += (_, args) => { if (_isCalibrating) args.Cancel = true; };
        TxtDescription.Text = LocalizationManager.GetString("KdfSettingsDescription");
        TxtIterationsLabel.Text = LocalizationManager.GetString("KdfIterationsLabel");
        TxtMemoryLabel.Text = LocalizationManager.GetString("KdfMemoryLabel");
        TxtParallelismLabel.Text = LocalizationManager.GetString("KdfParallelismLabel");
        TxtTargetLabel.Text = LocalizationManager.GetString("KdfTargetLabel");
        AutomationProperties.SetName(TxtIterations, TxtIterationsLabel.Text);
        AutomationProperties.SetName(TxtMemoryMiB, TxtMemoryLabel.Text);
        AutomationProperties.SetName(TxtParallelism, TxtParallelismLabel.Text);
        AutomationProperties.SetName(TxtTargetMilliseconds, TxtTargetLabel.Text);
    }

    public KdfParameters Parameters { get; private set; } = new();

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!TryRead(out KdfParameters parameters)) return;
        Parameters = parameters;
        DialogResult = true;
    }

    private async void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadCalibrationInputs(out int memoryKb, out int parallelism, out int targetMilliseconds)) return;
        _isCalibrating = true;
        TxtIterations.IsEnabled = TxtMemoryMiB.IsEnabled = TxtParallelism.IsEnabled = TxtTargetMilliseconds.IsEnabled = false;
        BtnCancel.IsEnabled = BtnCalibrate.IsEnabled = BtnApply.IsEnabled = false;
        TxtStatus.Text = LocalizationManager.GetString("KdfCalibrating");
        TxtStatus.Visibility = Visibility.Visible;
        try
        {
            KdfCalibrationResult result = await KdfCalibrationService.CalibrateAsync(
                _masterKey, memoryKb, parallelism, targetMilliseconds);
            TxtIterations.Text = result.Parameters.Iterations.ToString(CultureInfo.InvariantCulture);
            TxtStatus.Text = LocalizationManager.GetString("KdfCalibrationSummary",
                result.Parameters.Iterations, Math.Round(result.EstimatedDuration.TotalMilliseconds), targetMilliseconds);
            if (result.MaximumIterationsReached)
                TxtStatus.Text += " " + LocalizationManager.GetString("KdfCalibrationLimitReached");
            TxtStatus.Visibility = Visibility.Visible;
        }
        catch (Exception)
        {
            TxtStatus.Text = LocalizationManager.GetString("KdfCalibrationFailed");
        }
        finally
        {
            _isCalibrating = false;
            if (IsLoaded)
            {
                TxtIterations.IsEnabled = TxtMemoryMiB.IsEnabled = TxtParallelism.IsEnabled = TxtTargetMilliseconds.IsEnabled = true;
                BtnCancel.IsEnabled = BtnCalibrate.IsEnabled = BtnApply.IsEnabled = true;
            }
        }
    }

    private bool TryRead(out KdfParameters parameters)
    {
        parameters = new KdfParameters();
        if (!int.TryParse(TxtIterations.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int iterations) ||
            !TryReadCalibrationInputs(out int memoryKb, out int parallelism, out _) ||
            iterations is < 1 or > CryptoEngine.MaximumKdfIterations)
        {
            TxtValidation.Text = LocalizationManager.GetString("KdfSettingsInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            return false;
        }

        parameters = new KdfParameters(iterations, memoryKb, parallelism);
        try { parameters.Validate(); }
        catch (InvalidDataException)
        {
            TxtValidation.Text = LocalizationManager.GetString("KdfSettingsInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            return false;
        }
        TxtValidation.Visibility = Visibility.Collapsed;
        return true;
    }

    private bool TryReadCalibrationInputs(out int memoryKb, out int parallelism, out int targetMilliseconds)
    {
        memoryKb = parallelism = targetMilliseconds = 0;
        bool valid = int.TryParse(TxtMemoryMiB.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int memoryMiB) &&
            memoryMiB is >= 8 and <= 512 &&
            int.TryParse(TxtParallelism.Text, NumberStyles.None, CultureInfo.InvariantCulture, out parallelism) &&
            parallelism is >= 1 and <= CryptoEngine.MaximumKdfParallelism &&
            int.TryParse(TxtTargetMilliseconds.Text, NumberStyles.None, CultureInfo.InvariantCulture, out targetMilliseconds) &&
            targetMilliseconds is >= KdfCalibrationService.MinimumTargetMilliseconds and <= KdfCalibrationService.MaximumTargetMilliseconds;
        if (valid)
        {
            memoryKb = checked(memoryMiB * 1024);
            valid = memoryKb >= 8 * parallelism;
        }
        if (valid) return true;

        TxtValidation.Text = LocalizationManager.GetString("KdfSettingsInvalid");
        TxtValidation.Visibility = Visibility.Visible;
        return false;
    }
}
