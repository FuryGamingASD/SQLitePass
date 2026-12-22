using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private async void MenuTemplatesGroup_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _selectedGroup is not { IsRoot: false, IsRecycleBin: false } group) return;
        int generation = _sessionGeneration;
        var storage = _storage; var crypto = _crypto;
        try
        {
            var groups = await storage.LoadAllGroupsAsync(crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            var previous = groups.SingleOrDefault(g => g.IsEntryTemplatesGroup);
            bool clear = previous?.Id == group.Id;
            if (MessageBox.Show(this, LocalizationManager.GetString(clear ? "TemplateClearConfirm" : "TemplateSetConfirm"),
                LocalizationManager.GetString("TemplateSetGroup"), MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            await storage.SetEntryTemplatesGroupAsync(clear ? null : group.Id, clear ? null : group.Revision, previous?.Id, crypto);
            if (!_isLocked && generation == _sessionGeneration) await RefreshDataAsync();
        }
        catch (Exception ex) { if (!_isLocked && generation == _sessionGeneration) ShowGroupError(ex, generation); }
    }

    private async void BtnAddFromTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _entryCommandBusy) return;
        _entryCommandBusy = true; int generation = _sessionGeneration;
        var storage = _storage; var crypto = _crypto;
        Guid destination = _selectedGroup?.Id ?? _metadata.RootGroupId ?? Guid.Empty;
        using var cancellation = new CancellationTokenSource(); _entryDetailsCancellation = cancellation;
        try
        {
            var choices = await storage.ListEntryTemplatesAsync(crypto, cancellation.Token);
            if (_isLocked || generation != _sessionGeneration) return;
            if (choices.Count == 0)
            {
                MessageBox.Show(this, LocalizationManager.GetString("TemplateNone"), LocalizationManager.GetString("TemplateChooseEntry"));
                return;
            }
            var picker = new AutoTypeCandidateDialog(choices, templates: true) { Owner = this };
            if (picker.ShowDialog() != true || picker.Result is not { } choice) return;
            using var draft = await storage.OpenTemplateDraftAsync(choice.Id, choice.Revision, destination, crypto, cancellation.Token);
            if (_isLocked || generation != _sessionGeneration) return;
            var editor = new EntryEditDialog(draft, _metadata.CustomIcons) { Owner = this };
            if (editor.ShowDialog() != true || _isLocked || generation != _sessionGeneration || draft.IsSaveRequired != true) return;
            await storage.SaveEntryAsync(draft.Current, crypto);
            if (_isLocked || generation != _sessionGeneration) return;
            _entryToSelectAfterRefresh = draft.Current.Id; ClearAdvancedSearch(); TxtSearch.Clear(); await RefreshDataAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(ex), LocalizationManager.GetString("EntrySaveFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (ReferenceEquals(_entryDetailsCancellation, cancellation)) _entryDetailsCancellation = null;
            _entryCommandBusy = false;
        }
    }
}
