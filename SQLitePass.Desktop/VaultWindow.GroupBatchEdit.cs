using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void BatchEditGroups_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (_session is not { Storage.IsReadOnly: false } session) return;
        var choices = FolderChoices.Where(choice => choice.Folder is { IsRoot: false, IsRecycleBin: false, IsEntryTemplatesGroup: false })
            .Select(choice => new GroupBatchChoice(choice.Folder!, choice.Name)).ToArray();
        if (choices.Length == 0) return;
        var dialog = new GroupBatchEditWindow(choices, Text, session.Metadata.CustomIcons);
        if (!await ShowOwnedAsync(dialog) || dialog.Options is not { } options) return;
        token.ThrowIfCancellationRequested();
        var selected = choices.Where(choice => dialog.SelectedGroupIds.Contains(choice.Group.Id)).Select(choice => choice.Group).ToArray();
        if (selected.Length == 0) return;
        await session.Storage.SaveGroupsBatchAsync(selected.Select(options.ApplyTo), session.Crypto);
        await ReloadFolderAsync(session, SelectedFolder?.Id, token);
    });
}
