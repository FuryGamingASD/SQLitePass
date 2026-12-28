using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private async void MenuRestoreGroup_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _groupCommandBusy || _storage.IsReadOnly ||
            _selectedGroup is not { IsRecycleBin: true } group || group.Id == _metadata.RecycleBinGroupId) return;
        var dialog = new Dialogs.RestoreEntryDialog(GroupPaths(), _metadata.RootGroupId,
            "RestoreFolder", "RestoreFolderDestination", "RestoreFolder") { Owner = this };
        int generation = _sessionGeneration;
        if (dialog.ShowDialog() != true || dialog.DestinationId is not { } destination || _isLocked || generation != _sessionGeneration) return;
        _groupCommandBusy = true;
        try
        {
            await _storage.RestoreGroupAsync(group.Id, group.Revision, destination, _crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            _selectedGroup = null;
            await RefreshDataAsync();
        }
        catch (Exception ex) { ShowGroupError(ex, generation); }
        finally { _groupCommandBusy = false; }
    }

    private async void MenuBatchEditGroups_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _groupCommandBusy || _storage.IsReadOnly) return;
        var choices = FlattenGroups(_rootGroups)
            .Where(item => !item.Group.IsRoot && !item.Group.IsRecycleBin && !item.Group.IsEntryTemplatesGroup)
            .Select(item => new Dialogs.GroupBatchChoice(item.Group, item.Path)).ToArray();
        if (choices.Length == 0) return;
        var dialog = new Dialogs.GroupBatchEditDialog(choices, _metadata.CustomIcons) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Options is not { } options) return;
        var selected = choices.Where(item => dialog.SelectedGroupIds.Contains(item.Group.Id)).Select(item => item.Group).ToArray();
        if (selected.Length == 0) return;
        int generation = _sessionGeneration;
        _groupCommandBusy = true;
        try
        {
            await _storage.SaveGroupsBatchAsync(selected.Select(options.ApplyTo), _crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            await RefreshDataAsync();
        }
        catch (Exception ex) { ShowGroupError(ex, generation); }
        finally { _groupCommandBusy = false; }
    }

    private static IEnumerable<(PwGroup Group, string Path)> FlattenGroups(IEnumerable<PwGroup> groups, string? parentPath = null)
    {
        foreach (var group in groups)
        {
            string path = parentPath == null ? group.Name : parentPath + " / " + group.Name;
            yield return (group, path);
            foreach (var child in FlattenGroups(group.Children, path)) yield return child;
        }
    }

    private bool _groupCommandBusy;
    private async Task MoveGroupInsideAsync(PwGroup group, PwGroup target)
    {
        if (_isLocked || _isLocking || _groupCommandBusy) return;
        if (target.IsRecycleBin || group.IsRoot || group.IsRecycleBin) return;
        _groupCommandBusy = true; int generation = _sessionGeneration;
        var storage = _storage; var crypto = _crypto;
        try
        {
            var draft = group.DeepClone(); draft.ParentId = target.Id;
            draft.SortOrder = target.Children.Count == 0 ? 0 : checked(target.Children.Max(child => child.SortOrder) + 1);
            await storage.SaveGroupAsync(draft, crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            await RefreshDataAsync();
        }
        catch (Exception ex) { ShowGroupError(ex, generation); }
        finally { _groupCommandBusy = false; }
    }

    private async Task MoveGroupRelativeAsync(PwGroup group, PwGroup reference, bool insertBefore)
    {
        if (_isLocked || _isLocking || _groupCommandBusy || group.Id == reference.Id || group.IsRoot || group.IsRecycleBin) return;
        var siblings = FindGroupParentCollection(reference); if (siblings == null) return;
        _groupCommandBusy = true; int generation = _sessionGeneration;
        var storage = _storage; var crypto = _crypto;
        try
        {
            var drafts = siblings.Where(item => item.Id != group.Id).Select(item => item.DeepClone()).ToList();
            int index = drafts.FindIndex(item => item.Id == reference.Id); if (index < 0) return;
            var moved = group.DeepClone(); moved.ParentId = reference.ParentId; drafts.Insert(insertBefore ? index : index + 1, moved);
            for (int i = 0; i < drafts.Count; i++) drafts[i].SortOrder = i;
            await storage.SaveGroupsBatchAsync(drafts, crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            await RefreshDataAsync();
        }
        catch (Exception ex) { ShowGroupError(ex, generation); }
        finally { _groupCommandBusy = false; }
    }

    private async void MenuMoveGroupUp_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _selectedGroup is not { } selected) return;
        var siblings = FindGroupParentCollection(selected); int index = siblings?.IndexOf(selected) ?? -1;
        if (index > 0) await MoveGroupRelativeAsync(selected, siblings![index - 1], true);
    }

    private async void MenuMoveGroupDown_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _selectedGroup is not { } selected) return;
        var siblings = FindGroupParentCollection(selected); int index = siblings?.IndexOf(selected) ?? -1;
        if (siblings != null && index >= 0 && index < siblings.Count - 1) await MoveGroupRelativeAsync(selected, siblings[index + 1], false);
    }

    private async void MenuMoveGroupToRoot_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _selectedGroup is not { } selected) return;
        var root = _rootGroups.FirstOrDefault(group => group.IsRoot); if (root == null || selected.IsRoot || selected.IsRecycleBin) return;
        if (selected.ParentId == root.Id) { TxtOperationStatus.Text = LocalizationManager.GetString("FolderAtRoot"); return; }
        await MoveGroupInsideAsync(selected, root);
    }

    private void ShowGroupError(Exception exception, int generation)
    {
        if (!_isLocked && generation == _sessionGeneration) MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
