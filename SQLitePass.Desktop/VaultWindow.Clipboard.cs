using Avalonia.Interactivity;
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
    private async void CopyTimeOtp_Click(object? sender, RoutedEventArgs e) => await CopyTimeOtpAsync();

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
        string code = otp.Value;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) return;
            int configuredSeconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
            TimeSpan timeout = TimeSpan.FromSeconds(Math.Min(configuredSeconds, otp.TimeUntilExpiry.TotalSeconds));
            bool copied = await clipboard.CopyAsync(code, timeout, token);
            token.ThrowIfCancellationRequested();
            int seconds = Math.Max(1, (int)Math.Ceiling(timeout.TotalSeconds));
            ClipboardStatus.Text = copied ? Text("ClipboardCopiedFor", Text("TimeOtpCodeLabel"), seconds) : ClipboardCopyFailureText(clipboard);
        }
        finally { code = string.Empty; }
    });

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

    private async void ClearClipboard_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async _ =>
    {
        if (_clipboard is { } clipboard) PresentClipboardClear(await clipboard.ClearAsync());
    });

    private async void PasswordGenerator_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        await ShowOwnedAsync(CreatePasswordGenerator(token, allowUse: false));
    });

    private PasswordGeneratorDialog CreatePasswordGenerator(CancellationToken token, bool allowUse)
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
        } : null, allowUse);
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
