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
    private bool _cancelledForLock;
    private CancellationTokenSource? _calibrationCancellation;

    public KdfSettingsDialog(MasterKey masterKey, KdfParameters? initialParameters = null, bool existingVault = false)
    {
        _masterKey = masterKey;
        initialParameters ??= new KdfParameters();
        initialParameters.Validate();
        InitializeComponent();
        Closing += (_, args) => { if (_isCalibrating) args.Cancel = true; };
        TxtDescription.Text = LocalizationManager.GetString(existingVault ? "KdfExistingVaultDescription" : "KdfSettingsDescription");
        TxtIterationsLabel.Text = LocalizationManager.GetString("KdfIterationsLabel");
        TxtMemoryLabel.Text = LocalizationManager.GetString("KdfMemoryLabel");
        TxtParallelismLabel.Text = LocalizationManager.GetString("KdfParallelismLabel");
        TxtTargetLabel.Text = LocalizationManager.GetString("KdfTargetLabel");
        AutomationProperties.SetName(TxtIterations, TxtIterationsLabel.Text);
        AutomationProperties.SetName(TxtMemoryMiB, TxtMemoryLabel.Text);
        AutomationProperties.SetName(TxtParallelism, TxtParallelismLabel.Text);
        AutomationProperties.SetName(TxtTargetMilliseconds, TxtTargetLabel.Text);
        TxtIterations.Text = initialParameters.Iterations.ToString(CultureInfo.InvariantCulture);
        TxtMemoryMiB.Text = (initialParameters.MemoryKb / 1024).ToString(CultureInfo.InvariantCulture);
        TxtParallelism.Text = initialParameters.Parallelism.ToString(CultureInfo.InvariantCulture);
    }

    public KdfParameters Parameters { get; private set; } = new();

    internal void CancelForLock()
    {
        _cancelledForLock = true;
        _isCalibrating = false;
        _calibrationCancellation?.Cancel();
        Close();
    }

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
        using var cancellation = new CancellationTokenSource();
        _calibrationCancellation = cancellation;
        TxtIterations.IsEnabled = TxtMemoryMiB.IsEnabled = TxtParallelism.IsEnabled = TxtTargetMilliseconds.IsEnabled = false;
        BtnCancel.IsEnabled = BtnCalibrate.IsEnabled = BtnApply.IsEnabled = false;
        TxtStatus.Text = LocalizationManager.GetString("KdfCalibrating");
        TxtStatus.Visibility = Visibility.Visible;
        try
        {
            KdfCalibrationResult result = await KdfCalibrationService.CalibrateAsync(
                _masterKey, memoryKb, parallelism, targetMilliseconds, cancellation.Token);
            TxtIterations.Text = result.Parameters.Iterations.ToString(CultureInfo.InvariantCulture);
            TxtStatus.Text = LocalizationManager.GetString("KdfCalibrationSummary",
                result.Parameters.Iterations, Math.Round(result.EstimatedDuration.TotalMilliseconds), targetMilliseconds);
            if (result.MaximumIterationsReached)
                TxtStatus.Text += " " + LocalizationManager.GetString("KdfCalibrationLimitReached");
            TxtStatus.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException) when (_cancelledForLock) { }
        catch (Exception)
        {
            TxtStatus.Text = LocalizationManager.GetString("KdfCalibrationFailed");
        }
        finally
        {
            if (ReferenceEquals(_calibrationCancellation, cancellation)) _calibrationCancellation = null;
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
