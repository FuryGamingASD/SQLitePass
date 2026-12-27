using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SQLitePass.Core.Database;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private bool _autoTypeAvailable;
    private bool _autoTypeInProgress;
    private IDisposable? _autoTypeHotkey;

    private void InitializeAutoType()
    {
        using var linuxInput = OperatingSystem.IsLinux() ? X11AutoTypeInput.TryCreate() : null;
        _autoTypeAvailable = OperatingSystem.IsWindows() || linuxInput != null;
        PropertyChanged += (_, change) =>
        {
            if ((change.Property == WindowStateProperty && WindowState == WindowState.Minimized) ||
                (change.Property == IsVisibleProperty && !IsVisible)) StopAutoType();
        };
        UpdateVaultCommands();
    }

    private void StopAutoType()
    {
        if (!_autoTypeInProgress) return;
        _operation?.Cancel();
        _ownedDialog?.Close(false);
    }

    private async void AutoTypeEntry_Click(object? sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is EntryRow row) await RunOperationAsync(token => AutoTypeEntryAsync(row, token), canCancel: true);
    }

    private void RegisterGlobalAutoType()
    {
        if (_machinePolicy.DisableAutoType || _desktopSession == null) return;
        _autoTypeHotkey = OperatingSystem.IsWindows()
            ? WindowsAutoTypeHotkey.TryRegister(this, GlobalAutoTypePressed)
            : OperatingSystem.IsLinux() ? X11GlobalAutoTypeHotkey.TryRegister(GlobalAutoTypePressed) : null;
        if (_autoTypeHotkey == null) StatusText.Text = Text("HotkeyUnavailableStatus");
    }

    private void GlobalAutoTypePressed()
    {
        if (_machinePolicy.DisableAutoType || _session is not { } session || _systemLocked || _closing || _operation != null) return;
        using var x11Input = OperatingSystem.IsLinux() ? X11AutoTypeInput.TryCreate(Clipboard) : null;
        IAutoTypeInput? input = OperatingSystem.IsWindows()
            ? new WindowsAutoTypeInput(allowActivation: false, clipboardOwner: TryGetPlatformHandle()?.Handle ?? IntPtr.Zero)
            : x11Input;
        if (input == null) return;
        if (ReadAutoTypeTarget(input) is not { } target) return;
        Dispatcher.UIThread.Post(async () =>
        {
            if (!ReferenceEquals(_session, session)) return;
            await RunOperationAsync(token => AutoTypeEntryAsync(null, token, target), canCancel: true);
        });
    }

    internal Task AutoTypeEntryAsync(EntryRow? row, CancellationToken token) => AutoTypeEntryAsync(row, token, capturedTarget: null);

    private async Task AutoTypeEntryAsync(EntryRow? row, CancellationToken token, AutoTypeTarget? capturedTarget)
    {
        if (_machinePolicy.DisableAutoType)
        {
            StatusText.Text = Text("MachinePolicyAutoTypeDisabled");
            return;
        }
        if (_session is not { } session || (row != null && _query.OnlyRecycleBin)) return;
        using var linuxInput = OperatingSystem.IsLinux() ? X11AutoTypeInput.TryCreate(Clipboard) : null;
        IAutoTypeInput? input = OperatingSystem.IsWindows()
            ? new WindowsAutoTypeInput(allowActivation: false, clipboardOwner: TryGetPlatformHandle()?.Handle ?? IntPtr.Zero)
            : linuxInput;
        if (input == null)
        {
            StatusText.Text = Text("AutoTypeStopped");
            return;
        }

        _autoTypeInProgress = true;
        if (capturedTarget == null) StatusText.Text = Text("AutoTypeSelectDestination");
        try
        {
            var target = capturedTarget ?? await WaitForAutoTypeTargetAsync(input, expected: null, token);
            var choices = await session.Storage.FindAutoTypeChoicesAsync(session.Crypto, target.Title, row?.Id, row?.Revision, token);
            if (choices.TooMany || choices.Candidates.Count == 0)
            {
                if (capturedTarget != null) ShowFromTray();
                StatusText.Text = Text(choices.TooMany ? "AutoTypeTooManyMatches" : row == null ? "AutoTypeGlobalNoUniqueMatch" : "AutoTypeEntryUnavailable");
                return;
            }

            token.ThrowIfCancellationRequested();
            if (ReadAutoTypeTarget(input) != target) throw new OperationCanceledException();
            var entry = choices.Candidates[0];
            string process = $"{AutoTypeService.GetWindowProcessName(target.ProcessId)} ({target.ProcessId})";
            ShowFromTray();
            if (choices.Candidates.Count > 1)
            {
                var picker = new AutoTypeCandidateDialog(choices.Candidates, key => Text(key));
                if (!await ShowOwnedAsync(picker) || picker.Result is not { } choice || _session != session) return;
                entry = choice;
            }
            string entryLabel = choices.Candidates.Count > 1 ? AutoTypeCandidatePresentation.Label(entry) : VisibleAutoTypeTitle(entry.Title);
            bool accepted = await ConfirmAsync(Text("AutoTypeConfirmTitle"),
                Text("AutoTypeConfirmText", entryLabel, VisibleAutoTypeTitle(target.Title), process)
                + "\n\n" + Text("AutoTypeReturnToDestination"), acceptLabel: Text("AutoTypeConfirmAction"));
            if (!accepted)
            {
                StatusText.Text = Text("AutoTypeStopped");
                return;
            }
            token.ThrowIfCancellationRequested();
            StatusText.Text = Text("AutoTypeReturnToDestination");
            await WaitForAutoTypeTargetAsync(input, target, token);

            using var plan = await session.Storage.LoadAutoTypeExecutionPlanAsync(
                entry.Id, entry.Revision, target.Title, session.Crypto, token, _loadPasswordGeneratorProfiles());
            var confirmed = plan.Entry;
            long currentRevision = confirmed.Revision;
            try
            {
                if (session.Storage.IsReadOnly && plan.RequiresHmacOtp)
                {
                    StatusText.Text = Text("HmacOtpCounterUnavailable");
                    return;
                }
                await AutoTypeService.ExecuteAutoTypeAsync(plan, target.Handle, 250, token, input, target.Title,
                    target.ProcessId, async generationToken =>
                    {
                        HmacOtpStoredCode generated = await session.Storage.GenerateHmacOtpAsync(
                            confirmed.Id, currentRevision, session.Crypto, generationToken);
                        currentRevision = generated.Revision;
                        return generated.Value;
                    }, pickChars: async (request, pickerToken) =>
                    {
                        ShowFromTray();
                        var picker = new AutoTypePickCharsDialog(request, key => Text(key));
                        if (!await ShowOwnedAsync(picker) || picker.Result is not { } result) return null;
                        await WaitForAutoTypeTargetAsync(input, target, pickerToken);
                        return result;
                    }, pickField: async (request, pickerToken) =>
                    {
                        ShowFromTray();
                        var picker = new AutoTypePickFieldDialog(request, key => Text(key));
                        if (!await ShowOwnedAsync(picker) || picker.Result is not { } result) return null;
                        await WaitForAutoTypeTargetAsync(input, target, pickerToken);
                        return result;
                    }, readClipboard: async clipboardToken =>
                    {
                        clipboardToken.ThrowIfCancellationRequested();
                        return Clipboard == null ? null : await Clipboard.TryGetTextAsync();
                    }, writeClipboard: async (text, clipboardToken) =>
                    {
                        if (_clipboard is not { } clipboard || text.Length == 0) return false;
                        int seconds = Math.Clamp(_settings.ClipboardClearSeconds, 3, 300);
                        bool copied = await clipboard.CopyAsync(text, TimeSpan.FromSeconds(seconds), clipboardToken);
                        clipboardToken.ThrowIfCancellationRequested();
                        return copied;
                    }, encryptPassword: WindowsPasswordEncryption.EncryptAsync,
                    runCommand: (request, commandToken) => AutoTypeCommandRunner.RunAsync(request,
                        AppSettingsManager.Load().AutoTypeCommandAllowlist,
                        async (commandRequest, confirmToken) =>
                        {
                            confirmToken.ThrowIfCancellationRequested();
                            return await ConfirmAsync(Text("AutoTypeConfirmTitle"),
                                Text("AutoTypeConfirmText", commandRequest.EntryTitle, "CMD", commandRequest.ExecutablePath),
                                acceptLabel: Text("AutoTypeConfirmAction"));
                        }, commandToken));
                StatusText.Text = "";
            }
            finally
            {
                if (currentRevision != confirmed.Revision && ReferenceEquals(_session, session))
                    await RefreshEntryQueryAsync(session, _query, CancellationToken.None);
            }
        }
        catch (Exception ex) when ((ex is OperationCanceledException && !token.IsCancellationRequested) ||
            ex is Win32Exception or ArgumentException or TimeoutException or AutoTypeLayoutException or AutoTypeClipboardException or AutoTypePasswordEncryptionException or AutoTypeCommandException)
        {
            StatusText.Text = Text(ex is AutoTypeLayoutException ? "AutoTypeUnsupportedLayout" : "AutoTypeStopped");
        }
        finally { _autoTypeInProgress = false; }
    }

    private async Task<AutoTypeTarget> WaitForAutoTypeTargetAsync(IAutoTypeInput input, AutoTypeTarget? expected, CancellationToken token)
    {
        long start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(12))
        {
            token.ThrowIfCancellationRequested();
            if (WindowState == WindowState.Minimized || !IsVisible) throw new OperationCanceledException();
            var target = ReadAutoTypeTarget(input);
            if (target != null && (expected == null || target == expected))
            {
                await Task.Delay(350, token);
                if (ReadAutoTypeTarget(input) == target) return target;
            }
            await Task.Delay(100, token);
        }
        throw new TimeoutException();
    }

    private static AutoTypeTarget? ReadAutoTypeTarget(IAutoTypeInput input)
    {
        IntPtr window = input.ForegroundWindow;
        if (window == IntPtr.Zero) return null;
        uint pid = input.ProcessId(window);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        string title = input.WindowTitle(window);
        return !string.IsNullOrWhiteSpace(title) && input.ForegroundWindow == window && input.ProcessId(window) == pid
            ? new AutoTypeTarget(window, title, pid) : null;
    }

    private static string VisibleAutoTypeTitle(string title) =>
        string.Concat(title.Take(240).Select(character => char.IsControl(character) ||
            char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format ? ' ' : character));

    private sealed record AutoTypeTarget(IntPtr Handle, string Title, uint ProcessId);
}
