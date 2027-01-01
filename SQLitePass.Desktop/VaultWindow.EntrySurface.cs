using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;
using SQLitePass.UI.Controls;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private static string NotePreview(string notes) => notes.Length > 240 ? notes[..240] : notes;

    private async void EntryTitle_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: EntryRow row }) return;
        e.Handled = true;
        await OpenSelectedEntryAsync(row);
    }

    private async void EntryUser_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: EntryRow row }) return;
        e.Handled = true;
        await CopyEntryFieldAsync(password: false, row);
    }

    private async void EntryPassword_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: EntryRow row }) return;
        e.Handled = true;
        await CopyEntryFieldAsync(password: true, row);
    }

    private async void EntryUrl_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: EntryRow row }) return;
        e.Handled = true;
        await OpenEntryUrlAsync(row);
    }

    private async void Entries_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control && _session != null && _operation == null)
        {
            Entries.SelectAll();
            e.Handled = true;
            return;
        }
        if (Entries.SelectedItem is not EntryRow row) return;
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                await OpenSelectedEntryAsync(row);
                break;
            case Key.Delete when DeleteEntry.IsEnabled:
                e.Handled = true;
                DeleteEntry_Click(sender, e);
                break;
        }
    }

    private Task OpenSelectedEntryAsync(EntryRow row) =>
        _session is { Storage.IsReadOnly: false } && !_query.OnlyRecycleBin
            ? OpenEditorAsync(row)
            : RunOperationAsync(async token =>
            {
                if (_session is not { } session) return;
                using var draft = await session.Storage.OpenEntryDraftAsync(row.Id, session.Crypto, row.Revision, token);
                token.ThrowIfCancellationRequested();
                var editor = new EntryEditor(draft, Text, session.Storage.FilePath, readOnly: true, customIcons: session.Metadata.CustomIcons);
                await ShowOwnedAsync(editor);
                await editor.WaitForOperationsAsync();
            });

    private async void OpenUrl_Click(object? sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is EntryRow row) await OpenEntryUrlAsync(row);
    }

    private Task OpenEntryUrlAsync(EntryRow row) => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin) return;
        var resolution = await session.Storage.ResolveEntryUrlAsync(row.Id, row.Revision, session.Crypto, token, _settings.UrlSchemeOverrides);
        EntryUrlLaunchResult result = await EntryUrlLaunchPolicy.TryLaunchAsync(resolution,
            (uri, _) => ConfirmOverrideUrlAsync(uri),
            () => !_closing && !_systemLocked && ReferenceEquals(_session, session) &&
                Entries.SelectedItem is EntryRow current && current.Id == row.Id && current.Revision == row.Revision,
            async (uri, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return await Launcher.LaunchUriAsync(uri);
            }, token);
        if (result == EntryUrlLaunchResult.LaunchFailed && !_closing && !_systemLocked)
            StatusText.Text = Text("ErrorUnexpected");
    });

    private void UpdateEntryPreview()
    {
        if (EntryPreview == null) return;
        HidePreviewPassword();
        var selected = Entries.SelectedItem as EntryRow;
        EntryPreview.IsVisible = selected != null;
        PreviewTitle.Text = selected?.Title;
        PreviewUser.Text = selected?.UserName;
        PreviewUrl.Text = selected?.Url;
        PreviewSecret.Text = selected?.PasswordMask;
        SetPreviewQuality(null);
    }

    private void SetPreviewQuality(double? score)
    {
        PreviewQuality.IsVisible = score.HasValue;
        PreviewQuality.Value = Math.Min(score ?? 0, 128);
        string? quality = score.HasValue ? Text("QualityScore", score.Value) : null;
        ToolTip.SetTip(PreviewQuality, quality);
        Avalonia.Automation.AutomationProperties.SetName(PreviewQuality, quality);
    }

    private async void PreviewEstimateQuality_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin ||
            Entries.SelectedItem is not EntryRow { HasPassword: true } row) return;

        SetPreviewQuality(null);
        string password = await session.Storage.LoadEntryPasswordAsync(row.Id, session.Crypto, row.Revision, token);
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_session, session) || !ReferenceEquals(Entries.SelectedItem, row)) return;
        if (password.Length > PasswordGenerator.MaximumQualityEstimateLength)
            StatusText.Text = Text("QualityNotEstimated");
        else if (password.Length > 0)
            SetPreviewQuality(PasswordGenerator.EstimateQualityBits(password));
    });

    private async void PreviewReveal_Click(object? sender, RoutedEventArgs e)
    {
        if (_previewRevealTimer.IsEnabled)
        {
            HidePreviewPassword();
            return;
        }
        await RunOperationAsync(async token =>
        {
            if (_session is not { } session || _query.OnlyRecycleBin ||
                Entries.SelectedItem is not EntryRow { HasPassword: true } row) return;
            int request = ++_previewRequest;
            string password = await session.Storage.LoadEntryPasswordAsync(row.Id, session.Crypto, row.Revision, token);
            token.ThrowIfCancellationRequested();
            if (request != _previewRequest || !ReferenceEquals(_session, session) || !ReferenceEquals(Entries.SelectedItem, row)) return;
            PreviewSecret.Text = password;
            row.SetRevealedPassword(password);
            PreviewRevealIcon.Kind = AppIconKind.EyeOff;
            LabelAction(PreviewReveal, "HidePassword");
            _previewRevealTimer.Start();
        });
    }

    private void HidePreviewPassword()
    {
        ++_previewRequest;
        _previewRevealTimer.Stop();
        if (Entries.SelectedItem is EntryRow row) row.ClearRevealedPassword();
        PreviewSecret.Text = (Entries.SelectedItem as EntryRow)?.PasswordMask;
        PreviewRevealIcon.Kind = AppIconKind.Eye;
        LabelAction(PreviewReveal, "ShowPassword");
    }
}
