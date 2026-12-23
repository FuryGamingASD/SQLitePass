using System.IO;
using System.Windows;
using Microsoft.Win32;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private CancellationTokenSource? _exportCancellation;

    private async void MenuExportKeePassXml_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _exportCancellation != null) return;
        int generation = _sessionGeneration;
        if (MessageBox.Show(this, LocalizationManager.GetString("KeePassXmlExportWarning"), LocalizationManager.GetString("KeePassXmlExportTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes ||
            _isLocked || generation != _sessionGeneration) return;
        var file = new SaveFileDialog
        {
            Title = LocalizationManager.GetString("KeePassXmlExportDestination"), Filter = "XML (*.xml)|*.xml",
            DefaultExt = ".xml", AddExtension = true, FileName = "SQLitePass_Export.xml"
        };
        if (file.ShowDialog(this) != true || _isLocked || generation != _sessionGeneration) return;
        using var cancellation = new CancellationTokenSource(); _exportCancellation = cancellation;
        OperationProgressDialog? progressWindow = null;
        var storage = _storage; var crypto = _crypto;
        try
        {
            string destination = Path.GetFullPath(file.FileName), vault = Path.GetFullPath(_storage.FilePath);
            if (!Path.GetExtension(destination).Equals(".xml", StringComparison.OrdinalIgnoreCase) ||
                destination.Equals(vault, StringComparison.OrdinalIgnoreCase) || destination.StartsWith(vault + ".", StringComparison.OrdinalIgnoreCase) ||
                destination.Equals(vault + "-wal", StringComparison.OrdinalIgnoreCase) || destination.Equals(vault + "-shm", StringComparison.OrdinalIgnoreCase))
                throw new UserInputException("KeePassXmlExportChooseFile");
            progressWindow = new OperationProgressDialog(cancellation, exporting: true) { Owner = this }; progressWindow.Show();
            var progress = new Progress<VaultReadProgress>(value =>
            {
                if (!_isLocked && generation == _sessionGeneration && !cancellation.IsCancellationRequested)
                    progressWindow.ReportExport(value.Completed);
            });
            await storage.ExportKeePassXmlAsync(destination, crypto, cancellation.Token, progress);
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, LocalizationManager.GetString("KeePassXmlExportCompleted", Path.GetFileName(destination)),
                    LocalizationManager.GetString("KeePassXmlExportTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration) TxtOperationStatus.Text = LocalizationManager.GetString("ErrorCancelled");
        }
        catch (Exception exception)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            progressWindow?.Complete();
            if (ReferenceEquals(_exportCancellation, cancellation)) _exportCancellation = null;
        }
    }

    private async void MenuExportKeePassXml1_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _exportCancellation != null) return;
        int generation = _sessionGeneration;
        if (MessageBox.Show(this, LocalizationManager.GetString("KeePassXml1ExportWarning"), LocalizationManager.GetString("KeePassXml1ExportTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes ||
            _isLocked || generation != _sessionGeneration) return;
        var file = new SaveFileDialog
        {
            Title = LocalizationManager.GetString("KeePassXml1ExportDestination"), Filter = "XML (*.xml)|*.xml",
            DefaultExt = ".xml", AddExtension = true, FileName = "SQLitePass_Export_KeePass1.xml"
        };
        if (file.ShowDialog(this) != true || _isLocked || generation != _sessionGeneration) return;
        using var cancellation = new CancellationTokenSource(); _exportCancellation = cancellation;
        OperationProgressDialog? progressWindow = null;
        var storage = _storage; var crypto = _crypto;
        try
        {
            string destination = Path.GetFullPath(file.FileName), vault = Path.GetFullPath(_storage.FilePath);
            if (!Path.GetExtension(destination).Equals(".xml", StringComparison.OrdinalIgnoreCase) ||
                destination.Equals(vault, StringComparison.OrdinalIgnoreCase) || destination.StartsWith(vault + ".", StringComparison.OrdinalIgnoreCase) ||
                destination.Equals(vault + "-wal", StringComparison.OrdinalIgnoreCase) || destination.Equals(vault + "-shm", StringComparison.OrdinalIgnoreCase))
                throw new UserInputException("KeePassXml1ExportChooseFile");
            progressWindow = new OperationProgressDialog(cancellation, exporting: true) { Owner = this }; progressWindow.Show();
            var progress = new Progress<VaultReadProgress>(value =>
            {
                if (!_isLocked && generation == _sessionGeneration && !cancellation.IsCancellationRequested)
                    progressWindow.ReportExport(value.Completed);
            });
            await storage.ExportKeePassXml1Async(destination, crypto, cancellation.Token, progress);
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, LocalizationManager.GetString("KeePassXml1ExportCompleted", Path.GetFileName(destination)),
                    LocalizationManager.GetString("KeePassXml1ExportTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration) TxtOperationStatus.Text = LocalizationManager.GetString("ErrorCancelled");
        }
        catch (Exception exception)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            progressWindow?.Complete();
            if (ReferenceEquals(_exportCancellation, cancellation)) _exportCancellation = null;
        }
    }

    private async void MenuExportCsv_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _exportCancellation != null) return;
        int generation = _sessionGeneration;
        if (MessageBox.Show(this, LocalizationManager.GetString("ExportWarning"), LocalizationManager.GetString("ExportTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes ||
            _isLocked || generation != _sessionGeneration) return;
        var optionsDialog = new CsvExportOptionsDialog { Owner = this };
        if (optionsDialog.ShowDialog() != true || _isLocked || generation != _sessionGeneration) return;
        KeePassCsvExportOptions exportOptions = optionsDialog.Options;
        var file = new SaveFileDialog { Title = LocalizationManager.GetString("ExportTitle"), Filter = "CSV (*.csv)|*.csv", DefaultExt = ".csv", AddExtension = true, FileName = "SQLitePass_Export.csv" };
        if (file.ShowDialog(this) != true || _isLocked || generation != _sessionGeneration) return;
        using var cancellation = new CancellationTokenSource(); _exportCancellation = cancellation;
        OperationProgressDialog? progressWindow = null;
        var storage = _storage; var crypto = _crypto;
        try
        {
            string destination = Path.GetFullPath(file.FileName), vault = Path.GetFullPath(_storage.FilePath);
            if (!Path.GetExtension(destination).Equals(".csv", StringComparison.OrdinalIgnoreCase) ||
                destination.Equals(vault, StringComparison.OrdinalIgnoreCase) || destination.StartsWith(vault + ".", StringComparison.OrdinalIgnoreCase) ||
                destination.Equals(vault + "-wal", StringComparison.OrdinalIgnoreCase) || destination.Equals(vault + "-shm", StringComparison.OrdinalIgnoreCase))
                throw new UserInputException("ExportChooseCsv");
            progressWindow = new OperationProgressDialog(cancellation, exporting: true) { Owner = this }; progressWindow.Show();
            var progress = new Progress<int>(count =>
            {
                if (!_isLocked && generation == _sessionGeneration && !cancellation.IsCancellationRequested) progressWindow.ReportExport(count);
            });
            await storage.ExportCsvAsync(destination, crypto, cancellation.Token, progress, exportOptions);
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, LocalizationManager.GetString("ExportCompleted"), LocalizationManager.GetString("ExportTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration) TxtOperationStatus.Text = LocalizationManager.GetString("ErrorCancelled");
        }
        catch (Exception exception)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            progressWindow?.Complete();
            if (ReferenceEquals(_exportCancellation, cancellation)) _exportCancellation = null;
        }
    }
}
