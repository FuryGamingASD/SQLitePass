using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private async void BtnMoveSelectedEntries_Click(object sender, RoutedEventArgs e) =>
        await MoveSelectedEntriesAsync(restore: false);

    private async Task MoveSelectedEntriesAsync(bool restore)
    {
        var selected = DgEntries.SelectedItems.OfType<PwEntry>().ToArray();
        bool allInTrash = selected.Length > 0 && selected.All(IsInTrash);
        bool anyInTrash = selected.Any(IsInTrash);
        if (_isLocked || _isLocking || selected.Length == 0 || (restore ? !allInTrash : anyInTrash)) return;
        int generation = _sessionGeneration;
        try
        {
            var destinations = GroupPaths();
            if (_metadata.RecycleBinGroupId is { } trash) destinations.Remove(trash);
            var dialog = new RestoreEntryDialog(destinations, _metadata.RootGroupId,
                restore ? "RestoreSelectedEntries" : "MoveSelectedEntries",
                restore ? "RestoreDestination" : "MoveDestination",
                restore ? "RestoreSelectedEntries" : "Ok") { Owner = this };
            if (dialog.ShowDialog() != true || _isLocked || generation != _sessionGeneration || dialog.DestinationId is not { } destination) return;
            var revisions = selected.ToDictionary(entry => entry.Id, entry => entry.Revision);
            if (restore) await _storage.RestoreEntriesBatchAsync(revisions, destination, _crypto);
            else await _storage.MoveEntriesBatchAsync(revisions, destination, _crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            DgEntries.SelectedItems.Clear();
            _selectedGroup = null;
            await RefreshDataAsync();
            if (!_isLocked && generation == _sessionGeneration && restore)
                TxtOperationStatus.Text = LocalizationManager.GetString("EntriesRestored", selected.Length);
        }
        catch (Exception exception)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task DeleteSelectedEntriesBatchAsync(PwEntry[] selected)
    {
        if (_isLocked || _isLocking || selected.Length < 2) return;
        int generation = _sessionGeneration;
        bool fromTrash = selected.All(IsInTrash);
        string title = LocalizationManager.GetString(fromTrash ? "DeleteSelectedEntries" : "MoveSelectedEntriesToTrash");
        string message = LocalizationManager.GetString(fromTrash ? "BatchPermanentDeleteConfirm" : "BatchTrashConfirm", selected.Length);
        if (MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            var revisions = selected.ToDictionary(entry => entry.Id, entry => entry.Revision);
            if (fromTrash) await _storage.DeleteEntriesBatchAsync(revisions);
            else await _storage.TrashEntriesBatchAsync(revisions, LocalizationManager.GetString("RecycleBin"), _crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            DgEntries.SelectedItems.Clear();
            await RefreshDataAsync();
            if (!_isLocked && generation == _sessionGeneration)
                TxtOperationStatus.Text = LocalizationManager.GetString(fromTrash ? "EntriesDeleted" : "EntriesTrashed", selected.Length);
        }
        catch (Exception exception)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
