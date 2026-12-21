using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private CancellationTokenSource? _historyMaintenanceCancellation;

    private async void MenuHistoryMaintenance_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _historyMaintenanceCancellation != null ||
            _importCancellation != null || _exportCancellation != null || _storage.IsReadOnly) return;
        int generation = _sessionGeneration;
        var storage = _storage;
        var crypto = _crypto;
        var dialog = new HistoryMaintenanceDialog { Owner = this };
        if (dialog.ShowDialog() != true || _isLocked || _isLocking || generation != _sessionGeneration) return;

        using var cancellation = new CancellationTokenSource();
        _historyMaintenanceCancellation = cancellation;
        OperationProgressDialog? progressWindow = null;
        try
        {
            progressWindow = new OperationProgressDialog(cancellation, maintainingHistory: true) { Owner = this };
            progressWindow.Show();
            var progress = new Progress<HistoryMaintenanceProgress>(value =>
            {
                if (!_isLocked && generation == _sessionGeneration && !cancellation.IsCancellationRequested)
                    progressWindow.ReportHistoryMaintenance(value);
            });
            HistoryMaintenanceResult result = await storage.DeleteHistoryOlderThanDaysAsync(
                dialog.DaysValue, crypto, cancellation.Token, progress);
            if (_isLocked || generation != _sessionGeneration) return;
            await RefreshDataAsync();
            if (_isLocked || generation != _sessionGeneration) return;
            MessageBox.Show(this,
                LocalizationManager.GetString("HistoryMaintenanceCompleted", result.RevisionsRemoved,
                    result.EntriesChanged, result.DaysRetained),
                LocalizationManager.GetString("HistoryMaintenanceTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration)
                TxtOperationStatus.Text = LocalizationManager.GetString("ErrorCancelled");
        }
        catch (Exception exception)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception),
                    LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            progressWindow?.Complete();
            if (ReferenceEquals(_historyMaintenanceCancellation, cancellation)) _historyMaintenanceCancellation = null;
        }
    }
}
