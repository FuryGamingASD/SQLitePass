using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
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
                var labels = new Dictionary<VaultPrintFields, string>
                {
                    [VaultPrintFields.Group] = LocalizationManager.GetString("PrintFieldGroup"),
                    [VaultPrintFields.Title] = LocalizationManager.GetString("ColTitle"),
                    [VaultPrintFields.UserName] = LocalizationManager.GetString("ColUserName"),
                    [VaultPrintFields.Password] = LocalizationManager.GetString("ColPassword"),
                    [VaultPrintFields.Url] = LocalizationManager.GetString("ColUrl"),
                    [VaultPrintFields.Notes] = LocalizationManager.GetString("ColNotes"),
                    [VaultPrintFields.Tags] = LocalizationManager.GetString("PrintFieldTags"),
                    [VaultPrintFields.UpdatedAt] = LocalizationManager.GetString("ColUpdatedAt")
                };
                using var document = VaultPrintReportService.Render(snapshot, options, labels);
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
}
