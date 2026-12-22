using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void TemplatesFolder_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (_session is not { Storage.IsReadOnly: false } session ||
            SelectedFolder is not { IsRoot: false, IsRecycleBin: false } group) return;
        var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
        token.ThrowIfCancellationRequested();
        var previous = groups.SingleOrDefault(g => g.IsEntryTemplatesGroup);
        bool clear = previous?.Id == group.Id;
        if (!await ConfirmAsync(Text("TemplateSetGroup"), Text(clear ? "TemplateClearConfirm" : "TemplateSetConfirm"))) return;
        token.ThrowIfCancellationRequested();
        await session.Storage.SetEntryTemplatesGroupAsync(clear ? null : group.Id, clear ? null : group.Revision, previous?.Id, session.Crypto);
        await ReloadFolderAsync(session, group.Id, token);
    });

    private async void AddFromTemplate_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin) return;
        Guid destination = _query.GroupId ?? RootFolderId ?? throw new VaultConflictException("A vault root is required.");
        var choices = await session.Storage.ListEntryTemplatesAsync(session.Crypto, token);
        token.ThrowIfCancellationRequested();
        if (choices.Count == 0)
        {
            StatusText.Text = Text("TemplateNone");
            return;
        }
        var picker = new AutoTypeCandidateDialog(choices, key => Text(key), templates: true);
        if (!await ShowOwnedAsync(picker) || picker.Result is not { } choice) return;
        using var draft = await session.Storage.OpenTemplateDraftAsync(choice.Id, choice.Revision, destination, session.Crypto, token);
        token.ThrowIfCancellationRequested();
        var editor = new EntryEditor(draft, Text, session.Storage.FilePath,
            previousPassword => CreatePasswordGenerator(token, allowUse: true, previousPassword), machinePolicy: _machinePolicy,
            customIcons: session.Metadata.CustomIcons);
        bool saved = await ShowOwnedAsync(editor);
        await editor.WaitForOperationsAsync();
        token.ThrowIfCancellationRequested();
        if (!saved || !await draft.PrepareForSaveAsync(token)) return;
        token.ThrowIfCancellationRequested();
        await session.Storage.SaveEntryAsync(draft.Current, session.Crypto);
        await LoadPageAsync(session, _query, null, token);
    });
}
