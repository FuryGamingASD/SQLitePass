using System.IO;
using System.Windows;
using Microsoft.Win32;
using SQLitePass.Core.Models;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private static IReadOnlyDictionary<VaultPrintFields, string> PrintLabels() => new Dictionary<VaultPrintFields, string>
    {
        [VaultPrintFields.Group] = LocalizationManager.GetString("PrintFieldGroup"), [VaultPrintFields.Title] = LocalizationManager.GetString("ColTitle"),
        [VaultPrintFields.UserName] = LocalizationManager.GetString("ColUserName"), [VaultPrintFields.Password] = LocalizationManager.GetString("ColPassword"),
        [VaultPrintFields.Url] = LocalizationManager.GetString("ColUrl"), [VaultPrintFields.Notes] = LocalizationManager.GetString("ColNotes"),
        [VaultPrintFields.Tags] = LocalizationManager.GetString("PrintFieldTags"), [VaultPrintFields.UpdatedAt] = LocalizationManager.GetString("ColUpdatedAt")
    };

    private async void MenuPrintReport_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking) return;
        var selectedIds = DgEntries.SelectedItems.OfType<PwEntry>().Select(entry => entry.Id).ToHashSet();
        var optionsDialog = new PrintReportOptionsDialog(_selectedGroup?.Id, selectedIds) { Owner = this };
        if (optionsDialog.ShowDialog() != true || optionsDialog.Options is not { } options || _isLocked) return;
        int generation = _sessionGeneration;
        try
        {
            var snapshot = await _storage.LoadSnapshotAsync(_crypto, includeDetails: true);
            try
            {
                if (_isLocked || generation != _sessionGeneration) return;
                using var document = VaultPrintReportService.Render(snapshot, options, PrintLabels());
                var preview = new PrintReportPreviewWindow(document) { Owner = this };
                preview.ShowDialog();
            }
            finally
            {
                foreach (var entry in snapshot.Entries) entry.ClearSecrets();
                snapshot.Entries.Clear();
                snapshot.Groups.Clear();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void MenuExportReport_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking) return;
        var selectedIds = DgEntries.SelectedItems.OfType<PwEntry>().Select(entry => entry.Id).ToHashSet();
        var optionsDialog = new PrintReportOptionsDialog(_selectedGroup?.Id, selectedIds) { Owner = this };
        if (optionsDialog.ShowDialog() != true || optionsDialog.Options is not { } options || _isLocked) return;
        var file = new SaveFileDialog { Title = LocalizationManager.GetString("PrintReportExportTitle"), Filter = "Text (*.txt)|*.txt|HTML (*.html)|*.html", DefaultExt = ".txt", AddExtension = true, FileName = "SQLitePass_Report.txt" };
        if (file.ShowDialog(this) != true) return;
        int generation = _sessionGeneration;
        try
        {
            var snapshot = await _storage.LoadSnapshotAsync(_crypto, includeDetails: true);
            try
            {
                if (_isLocked || generation != _sessionGeneration) return;
                string destination = Path.GetFullPath(file.FileName);
                bool html = Path.GetExtension(destination).Equals(".html", StringComparison.OrdinalIgnoreCase);
                using var document = VaultPrintReportService.Render(snapshot, options, PrintLabels());
                await VaultPrintReportService.WriteFileAsync(destination, document, html);
                MessageBox.Show(this, LocalizationManager.GetString("PrintReportExportCompleted", Path.GetFileName(destination)),
                    LocalizationManager.GetString("PrintReportExportTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally { foreach (var entry in snapshot.Entries) entry.ClearSecrets(); snapshot.Entries.Clear(); snapshot.Groups.Clear(); }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
