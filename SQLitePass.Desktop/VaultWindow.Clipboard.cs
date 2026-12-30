using Avalonia.Interactivity;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private SessionClipboard? _clipboard;

    internal SessionClipboard? NativeClipboard => _clipboard;

    private void InitializeClipboard()
    {
        try
        {
            _clipboard = SessionClipboard.Create(this);
            if (_clipboard != null) _clipboard.Expired += ClipboardExpired;
        }
        catch (Exception error) { AppLogger.LogError("The desktop clipboard is unavailable", error); }
        UpdateVaultCommands();
    }

    private async void CopyUser_Click(object? sender, RoutedEventArgs e) => await CopyEntryFieldAsync(password: false);
    private async void CopyPassword_Click(object? sender, RoutedEventArgs e) => await CopyEntryFieldAsync(password: true);
    private async void CopyTitle_Click(object? sender, RoutedEventArgs e) => await CopyEntryFieldAsync(EntryClipboardField.Title);
    private async void CopyUrl_Click(object? sender, RoutedEventArgs e) => await CopyEntryFieldAsync(EntryClipboardField.Url);
    private async void CopyNotes_Click(object? sender, RoutedEventArgs e) => await CopyEntryFieldAsync(EntryClipboardField.Notes);
    private async void CopyCustomField_Click(object? sender, RoutedEventArgs e) => await CopyCustomFieldAsync();
    private async void ShowTimeOtp_Click(object? sender, RoutedEventArgs e) => await ShowTimeOtpAsync();
    private async void CopyTimeOtp_Click(object? sender, RoutedEventArgs e) => await CopyTimeOtpAsync();
    private async void ShowHmacOtp_Click(object? sender, RoutedEventArgs e) => await ShowHmacOtpAsync();
    private async void CopyHmacOtp_Click(object? sender, RoutedEventArgs e) => await CopyHmacOtpAsync();

    private Task ShowTimeOtpAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin ||
            Entries.SelectedItem is not EntryRow row) return;
        var entry = await session.Storage.LoadTimeOtpEntryAsync(row.Id, row.Revision, session.Crypto, token);
        try
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) return;
            await ShowOwnedAsync(new TimeOtpDisplayDialog(entry, Text, CopyTimeOtpCodeAsync));
        }
        finally { entry.ClearSecrets(); }
    });

    private Task CopyTimeOtpAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _clipboard is not { } clipboard || _query.OnlyRecycleBin ||
            Entries.SelectedItem is not EntryRow row) return;
        var entry = await session.Storage.LoadTimeOtpEntryAsync(row.Id, row.Revision, session.Crypto, token);
        TimeOtpCode otp;
        try { otp = TimeOtpService.Generate(entry); }
        catch (InvalidDataException)
        {
            StatusText.Text = Text("TimeOtpUnavailable");
            return;
        }
        finally { entry.ClearSecrets(); }
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_session, session)) return;
        ClipboardStatus.Text = await CopyTimeOtpCodeAsync(otp, token);
    });

    private async Task<string> CopyTimeOtpCodeAsync(TimeOtpCode otp, CancellationToken token)
    {
        if (_clipboard is not { } clipboard) return Text("ClipboardBusy");
        int configuredSeconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
        TimeSpan timeout = TimeSpan.FromSeconds(Math.Min(configuredSeconds, otp.TimeUntilExpiry.TotalSeconds));
        bool copied = await clipboard.CopyAsync(otp.Value, timeout, token);
        token.ThrowIfCancellationRequested();
        int seconds = Math.Max(1, (int)Math.Ceiling(timeout.TotalSeconds));
        return copied ? Text("ClipboardCopiedFor", Text("TimeOtpCodeLabel"), seconds) : ClipboardCopyFailureText(clipboard);
    }

    private Task ShowHmacOtpAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _query.OnlyRecycleBin || Entries.SelectedItem is not EntryRow row) return;
        if (session.Storage.IsReadOnly) { StatusText.Text = Text("HmacOtpCounterUnavailable"); return; }
        HmacOtpStoredCode generated;
        try { generated = await session.Storage.GenerateHmacOtpAsync(row.Id, row.Revision, session.Crypto, token); }
        catch (InvalidDataException) { StatusText.Text = Text("HmacOtpUnavailable"); return; }
        string code = generated.Value;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) return;
            await RefreshEntryQueryAsync(session, _query, token, (row.Id, generated.Revision));
            if (!ReferenceEquals(_session, session)) return;
            await ShowOwnedAsync(new HmacOtpDisplayDialog(code, Text, CopyHmacOtpCodeAsync));
        }
        finally { code = string.Empty; }
    });

    private Task CopyHmacOtpAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || _clipboard == null || _query.OnlyRecycleBin ||
            Entries.SelectedItem is not EntryRow row) return;
        if (session.Storage.IsReadOnly) { StatusText.Text = Text("HmacOtpCounterUnavailable"); return; }
        HmacOtpStoredCode generated;
        try { generated = await session.Storage.GenerateHmacOtpAsync(row.Id, row.Revision, session.Crypto, token); }
        catch (InvalidDataException) { StatusText.Text = Text("HmacOtpUnavailable"); return; }
        string code = generated.Value;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) return;
            await RefreshEntryQueryAsync(session, _query, token, (row.Id, generated.Revision));
            if (!ReferenceEquals(_session, session)) return;
            ClipboardStatus.Text = await CopyHmacOtpCodeAsync(code, token);
        }
        finally { code = string.Empty; }
    });

    private async Task<string> CopyHmacOtpCodeAsync(string code, CancellationToken token)
    {
        if (_clipboard is not { } clipboard) return Text("ClipboardBusy");
        int seconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
        bool copied = await clipboard.CopyAsync(code, TimeSpan.FromSeconds(seconds), token);
        token.ThrowIfCancellationRequested();
        return copied ? Text("ClipboardCopiedFor", Text("HmacOtpCodeLabel"), seconds) : ClipboardCopyFailureText(clipboard);
    }

    private Task CopyEntryFieldAsync(bool password, EntryRow? target = null) => RunOperationAsync(async token =>
    {
        var row = target ?? Entries.SelectedItem as EntryRow;
        if (_session is not { } session || _clipboard is not { } clipboard || _query.OnlyRecycleBin || row == null) return;
        string value = password
            ? await session.Storage.LoadEntryPasswordAsync(row.Id, session.Crypto, row.Revision, token)
            : await session.Storage.LoadEntryUserNameAsync(row.Id, session.Crypto, row.Revision, token);
        try
        {
            token.ThrowIfCancellationRequested();
            if (value.Length == 0 || !ReferenceEquals(_session, session)) return;
            int seconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
            bool copied = await clipboard.CopyAsync(value, TimeSpan.FromSeconds(seconds), token);
            token.ThrowIfCancellationRequested();
            ClipboardStatus.Text = copied ? Text("ClipboardCopiedFor", Text(password ? "ColPassword" : "ColUserName"), seconds) : ClipboardCopyFailureText(clipboard);
        }
        finally { value = string.Empty; }
    });

    private enum EntryClipboardField { Title, Url, Notes }

    private Task CopyEntryFieldAsync(EntryClipboardField field, EntryRow? target = null) => RunOperationAsync(async token =>
    {
        var row = target ?? Entries.SelectedItem as EntryRow;
        if (_clipboard is not { } clipboard || _query.OnlyRecycleBin || row == null) return;
        string value = field switch
        {
            EntryClipboardField.Title => row.Title,
            EntryClipboardField.Url => row.Url,
            EntryClipboardField.Notes => row.Notes,
            _ => string.Empty
        };
        try
        {
            token.ThrowIfCancellationRequested();
            if (value.Length == 0) return;
            int seconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
            bool copied = await clipboard.CopyAsync(value, TimeSpan.FromSeconds(seconds), token);
            token.ThrowIfCancellationRequested();
            string label = field switch
            {
                EntryClipboardField.Title => "TbCopyTitle",
                EntryClipboardField.Url => "TbCopyUrl",
                EntryClipboardField.Notes => "TbCopyNotes",
                _ => "ClipboardText"
            };
            ClipboardStatus.Text = copied ? Text("ClipboardCopiedFor", Text(label), seconds) : ClipboardCopyFailureText(clipboard);
        }
        finally { value = string.Empty; }
    });

    private Task CopyCustomFieldAsync(EntryRow? target = null) =>
        CopyCustomFieldAsync(target, SelectCustomFieldAsync);

    internal Task CopyCustomFieldAsync(EntryRow? target,
        Func<IReadOnlyList<EntryCustomFieldName>, CancellationToken, Task<string?>> selectField) =>
        RunOperationAsync(async token =>
        {
            ArgumentNullException.ThrowIfNull(selectField);
            var row = target ?? Entries.SelectedItem as EntryRow;
            if (_session is not { } session || _clipboard is not { } clipboard || _query.OnlyRecycleBin || row == null) return;

            IReadOnlyList<EntryCustomFieldName> fields = await session.Storage.LoadEntryCustomFieldNamesAsync(
                row.Id, session.Crypto, row.Revision, token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) return;
            if (fields.Count == 0)
            {
                StatusText.Text = Text("CopyCustomFieldNone");
                return;
            }

            string? key = await selectField(fields, token);
            token.ThrowIfCancellationRequested();
            if (key == null || !ReferenceEquals(_session, session) || _query.OnlyRecycleBin ||
                !fields.Any(field => string.Equals(field.Key, key, StringComparison.Ordinal))) return;

            using EntryCustomFieldValue selected = await session.Storage.LoadEntryCustomFieldValueAsync(
                row.Id, key, session.Crypto, row.Revision, token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session) || _query.OnlyRecycleBin || selected.Value.Length == 0) return;
            int seconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
            bool copied = await clipboard.CopyAsync(selected.Value, TimeSpan.FromSeconds(seconds), token);
            token.ThrowIfCancellationRequested();
            ClipboardStatus.Text = copied
                ? Text("ClipboardCopiedFor", Text("CopyCustomFieldLabel"), seconds)
                : ClipboardCopyFailureText(clipboard);
        });

    private async Task<string?> SelectCustomFieldAsync(IReadOnlyList<EntryCustomFieldName> fields, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var dialog = new CustomFieldCopyDialog(fields, key => Text(key));
        if (!await ShowOwnedAsync(dialog)) return null;
        token.ThrowIfCancellationRequested();
        return dialog.ResultKey;
    }

    private async void ClearClipboard_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async _ =>
    {
        if (_clipboard is { } clipboard) PresentClipboardClear(await clipboard.ClearAsync());
    });

    private async void PasswordGenerator_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        await ShowOwnedAsync(CreatePasswordGenerator(token, allowUse: false));
    });

    private PasswordGeneratorDialog CreatePasswordGenerator(CancellationToken token, bool allowUse, string? previousPassword = null)
    {
        var dialog = new PasswordGeneratorDialog(Text, _clipboard is { } clipboard ? async password =>
        {
            try
            {
                int seconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
                bool copied = await clipboard.CopyAsync(password, TimeSpan.FromSeconds(seconds), token);
                token.ThrowIfCancellationRequested();
                return copied ? Text("ClipboardCopiedFor", Text("GenResult").TrimEnd(' ', ':'), seconds) : ClipboardCopyFailureText(clipboard);
            }
            finally { password = string.Empty; }
        } : null, allowUse, previousPassword: previousPassword);
        if (allowUse) ProtectDialog(dialog);
        return dialog;
    }

    private void ClipboardExpired(ClipboardClearResult result)
    {
        if (!_closing && _session != null && _operation == null) PresentClipboardClear(result);
    }

    private void PresentClipboardClear(ClipboardClearResult result)
    {
        if (result == ClipboardClearResult.Cleared) ClipboardStatus.Text = Text("ClipboardCleared");
        if (result == ClipboardClearResult.Busy) ClipboardStatus.Text = Text("ClipboardClearFailed");
    }

    private string ClipboardCopyFailureText(SessionClipboard clipboard) => clipboard.CopyBlockedReason switch
    {
        ClipboardCopyBlockedReason.WindowsClipboardSyncEnabled => Text("ClipboardSyncBlocked"),
        ClipboardCopyBlockedReason.LinuxClipboardManagerActive => Text("ClipboardManagerBlocked"),
        ClipboardCopyBlockedReason.SecureWindowsClipboardUnavailable => Text("ClipboardSecurityUnavailable"),
        _ => Text("ClipboardBusy")
    };
}
