using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop.Services;

internal static class NativeAutoTypeVerification
{
    private const string DestinationTitle = "SQLitePass Auto-Type verification target";
    private const string UserName = "SyntheticUser42";
    private const string Password = "Synthetic!@#€93";

    internal static async Task SeedShortcutEntryAsync(VaultSession seed, Guid folder)
    {
        var entry = new PwEntry
        {
            Title = DestinationTitle, GroupId = folder, UserName = UserName, Password = Password,
            AutoTypeEnabled = true, AutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}"
        };
        try { await seed.Storage.SaveEntryAsync(entry, seed.Crypto); }
        finally { entry.ClearSecrets(); }
    }

    [SupportedOSPlatform("windows")]
    internal static async Task VerifyGlobalShortcutAsync(VaultWindow window, string directory, CancellationToken token)
    {
        string path = Path.Combine(directory, "autotype-shortcut.txt");
        using var peer = StartPeer(path, "complete");
        try
        {
            var input = new WindowsAutoTypeInput();
            IntPtr target = await WaitForPeerAsync(input, peer, path, token);
            if (input.ForegroundWindow != target) throw new InvalidOperationException("The shortcut target lost focus.");
            keybd_event(0x11, 0, 0, IntPtr.Zero);
            keybd_event(0x12, 0, 0, IntPtr.Zero);
            keybd_event(0x41, 0, 0, IntPtr.Zero);
            keybd_event(0x41, 0, 2, IntPtr.Zero);
            keybd_event(0x12, 0, 2, IntPtr.Zero);
            keybd_event(0x11, 0, 2, IntPtr.Zero);

            while (window.OwnedWindows.Count == 0) await Task.Delay(45, token);
            var dialog = window.OwnedWindows.Single();
            if (File.Exists(path) || !dialog.GetLogicalDescendants().OfType<TextBlock>().Any(label => label.Text?.Contains(DestinationTitle) == true))
                throw new InvalidOperationException("The shortcut did not ask for confirmation of the synthetic destination.");
            dialog.GetLogicalDescendants().OfType<Button>().Single(button => !button.IsCancel)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            while (input.ForegroundWindow != target)
            {
                input.Activate(target);
                await Task.Delay(45, token);
            }
            if (await ReadResultAsync(path, token) != UserName + "\n" + Password)
                throw new InvalidOperationException("Global Auto-Type did not send the verified synthetic sequence.");
            Console.WriteLine("Verified Windows Ctrl+Alt+A, destination confirmation and native Auto-Type into the verification peer.");
        }
        finally { await StopPeerAsync(peer, CancellationToken.None); }
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scanCode, uint flags, IntPtr extraInfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    internal static Window CreatePeerWindow(string path, string scenario)
    {
        var username = new TextBox { TabIndex = 0 };
        var password = new TextBox { TabIndex = 1 };
        var target = new Window
        {
            Title = DestinationTitle, Width = 400, Height = 180,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { username, password } }
        };
        bool readinessPublished = false;
        void PublishReadinessWhenFocused()
        {
            if (readinessPublished || !target.IsActive || !username.IsFocused) return;
            string readinessPath = path + ".ready";
            string temporaryReadinessPath = readinessPath + ".tmp";
            File.WriteAllText(temporaryReadinessPath, "username-focused");
            File.Move(temporaryReadinessPath, readinessPath, overwrite: true);
            readinessPublished = true;
        }

        target.Activated += (_, _) => PublishReadinessWhenFocused();
        username.GotFocus += (_, _) => PublishReadinessWhenFocused();
        target.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            target.Activate();
            username.Focus();
            PublishReadinessWhenFocused();
        }, DispatcherPriority.Background);

        void SaveResult()
        {
            SaveText(username.Text + "\n" + password.Text);
        }

        void SaveText(string text)
        {
            string incoming = path + ".tmp";
            File.WriteAllText(incoming, text);
            File.Move(incoming, path, overwrite: true);
        }

        if (scenario == "focus-change") username.TextChanged += (_, _) =>
        {
            if (string.IsNullOrEmpty(username.Text)) return;
            target.Hide();
            SaveResult();
        };
        else if (scenario == "observe-paste")
        {
            bool observed = false;
            username.TextChanged += (_, _) =>
            {
                if (observed || string.IsNullOrEmpty(username.Text)) return;
                observed = true;
                File.WriteAllText(path + ".pasted", "synthetic paste received");
            };
        }
        else if (scenario == "enter-alias")
        {
            int enters = 0;
            target.AddHandler(InputElement.KeyDownEvent, (_, args) =>
            {
                if (args.Key != Key.Enter) return;
                args.Handled = true;
                if (++enters == 2) SaveResult();
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
        else if (scenario == "modifiers")
        {
            var receivedKeys = new List<string>();
            target.AddHandler(InputElement.KeyDownEvent, (_, args) =>
            {
                if (args.Key == Key.Enter) { SaveText(string.Join("\n", receivedKeys)); return; }
                if (args.Key is not (Key.A or Key.B or Key.F7 or Key.F8 or Key.F9)) return;
                string flags = ((args.KeyModifiers & KeyModifiers.Control) != 0 ? "C" : "") +
                    ((args.KeyModifiers & KeyModifiers.Alt) != 0 ? "A" : "") +
                    ((args.KeyModifiers & KeyModifiers.Shift) != 0 ? "S" : "");
                receivedKeys.Add(args.Key + ":" + flags);
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
        else if (scenario == "keys")
        {
            var receivedKeys = new List<string>();
            target.AddHandler(InputElement.KeyDownEvent, (_, args) =>
            {
                if (args.Key == Key.Enter) SaveText(string.Join("\n", receivedKeys));
                else receivedKeys.Add(args.Key.ToString());
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
        else target.AddHandler(InputElement.KeyDownEvent, (_, args) =>
        {
            if (args.Key == Key.Enter) SaveResult();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        return target;
    }

    internal static async Task VerifyAsync(Window ownerWindow)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var directory = new DirectoryInfo((string)AppContext.GetData("SQLitePass.SettingsDirectory")!);
        using var linuxInput = OperatingSystem.IsLinux() ? X11AutoTypeInput.TryCreate(ownerWindow.Clipboard) : null;
        IAutoTypeInput input = OperatingSystem.IsWindows()
            ? new WindowsAutoTypeInput(allowActivation: false, clipboardOwner: ownerWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero) :
            linuxInput ?? throw new InvalidOperationException("The isolated desktop lacks an X11 Auto-Type adapter.");

        string completeResult = Path.Combine(directory.FullName, "autotype-complete.txt");
        using (var peer = StartPeer(completeResult, "complete"))
        {
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, completeResult, timeout.Token);
                if (linuxInput != null)
                {
                    await ExpectAbortAsync<AutoTypeLayoutException>(async () =>
                        await SendAsync(new PwEntry { AutoTypeSequence = "Prefix🙂" }, target, peer));
                }

                await SendAsync(new PwEntry { UserName = UserName, Password = Password, AutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}" }, target, peer);
                if (await ReadResultAsync(completeResult, timeout.Token) != UserName + "\n" + Password)
                    throw new InvalidOperationException("Auto-Type did not enter the full synthetic sequence into the two fields.");
            }
            finally { await StopPeerAsync(peer, timeout.Token); }
        }

        string keyResult = Path.Combine(directory.FullName, "autotype-special-keys.txt");
        string[] expectedKeyNames =
        ["Back", "Tab", "Left", "Right", "Up", "Down", "Home", "End", "Insert", "Delete", "PageUp", "PageDown", "Escape", "F1", "F2"];
        using (var peer = StartPeer(keyResult, "keys"))
        {
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, keyResult, timeout.Token);
                await SendAsync(new PwEntry
                {
                    AutoTypeSequence = "{BACKSPACE}{TAB}{LEFT}{RIGHT}{UP}{DOWN}{HOME}{END}{INSERT}{DELETE}{PGUP}{PGDN}{ESC}{F1}{DELAY=25}{F2}{ENTER}"
                }, target, peer);
                if (await ReadResultAsync(keyResult, timeout.Token) != string.Join("\n", expectedKeyNames))
                    throw new InvalidOperationException("Auto-Type did not send the expected KeePass special-key sequence to the native target.");
            }
            finally { await StopPeerAsync(peer, timeout.Token); }
        }
        Console.WriteLine("Verified native KeePass special Auto-Type keys through a separate process.");

        string modifierResult = Path.Combine(directory.FullName, "autotype-modifiers.txt");
        using (var peer = StartPeer(modifierResult, "modifiers"))
        {
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, modifierResult, timeout.Token);
                await SendAsync(new PwEntry
                {
                    AutoTypeUseKeePassModifiers = true,
                    AutoTypeSequence = "^a%b+{F7}^+({F8}{F9}){ENTER}"
                }, target, peer);
                if (await ReadResultAsync(modifierResult, timeout.Token) != "A:C\nB:A\nF7:S\nF8:CS\nF9:CS")
                    throw new InvalidOperationException("Auto-Type did not send the expected native modifier chords.");
            }
            finally { await StopPeerAsync(peer, timeout.Token); }
        }
        Console.WriteLine("Verified native KeePass Auto-Type modifier chords through a separate process.");

        string aliasResult = Path.Combine(directory.FullName, "autotype-enter-alias.txt");
        using (var peer = StartPeer(aliasResult, "enter-alias"))
        {
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, aliasResult, timeout.Token);
                await SendAsync(new PwEntry { AutoTypeUseKeePassEnterAlias = true, AutoTypeSequence = "a~b~" }, target, peer);
                if (await ReadResultAsync(aliasResult, timeout.Token) != "ab\n")
                    throw new InvalidOperationException("Auto-Type did not send the KeePass Enter aliases.");
            }
            finally { await StopPeerAsync(peer, timeout.Token); }
        }
        Console.WriteLine("Verified native KeePass Auto-Type Enter aliases through a separate process.");

        string abortResult = Path.Combine(directory.FullName, "autotype-focus-change.txt");
        using (var peer = StartPeer(abortResult, "focus-change"))
        {
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, abortResult, timeout.Token);
                await ExpectAbortAsync<OperationCanceledException>(async () =>
                    await SendAsync(new PwEntry { AutoTypeSequence = "Z{DELAY 500}MustNotType" }, target, peer));
                if (await ReadResultAsync(abortResult, timeout.Token) != "Z\n")
                    throw new InvalidOperationException("Auto-Type did not stop after the destination lost focus.");
            }
            finally { await StopPeerAsync(peer, timeout.Token); }
        }

        Console.WriteLine("Verified native Auto-Type into a separate process and abort on focus loss.");

        string obfuscatedResult = Path.Combine(directory.FullName, "autotype-two-channel.txt");
        using (var peer = StartPeer(obfuscatedResult, "complete"))
        {
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, obfuscatedResult, timeout.Token);
                var probe = new NativeAutoTypeProbeInput(input);
                await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
                {
                    UserName = UserName, Password = Password,
                    AutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}",
                    AutoTypeDataTransferObfuscation = 1
                }, target, 250, timeout.Token, probe, DestinationTitle, (uint)peer.Id);
                string obfuscatedText = await ReadResultAsync(obfuscatedResult, timeout.Token);
                if (obfuscatedText != UserName + "\n" + Password)
                    throw new InvalidOperationException($"Two-channel Auto-Type did not enter the synthetic sequence into both fields. Received '{obfuscatedText.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)}'.");
                if (probe.SuccessfulSets < 2 || probe.Pastes != probe.SuccessfulSets || probe.Clears != probe.Pastes ||
                    (linuxInput != null && !linuxInput.ClipboardTransferSessionStarted))
                    throw new InvalidOperationException("Two-channel Auto-Type did not use and clear the native clipboard for both fields.");
                if (OperatingSystem.IsLinux())
                {
                    using var clipboardProbe = ownerWindow.Clipboard == null ? null : X11SensitiveClipboard.TryCreate(ownerWindow.Clipboard);
                    if (clipboardProbe == null || clipboardProbe.CurrentClipboardOwner != 0)
                        throw new InvalidOperationException("Linux two-channel Auto-Type did not leave the clipboard selection empty.");
                }
                if (OperatingSystem.IsWindows() && ownerWindow.Clipboard != null &&
                    (await ownerWindow.Clipboard.TryGetTextAsync())?.Contains(Password, StringComparison.Ordinal) == true)
                    throw new InvalidOperationException("Two-channel Auto-Type left the synthetic password in the clipboard.");
            }
            finally { await StopPeerAsync(peer, timeout.Token); }
        }

        if (OperatingSystem.IsWindows())
        {
            await NativeClipboardVerification.SetWindowsPriorTextAsync(timeout.Token);
            try
            {
                await VerifyWindowsRestoreAsync();
                await VerifyReplacementAsync(duringPaste: false);
                await VerifyReplacementAsync(duringPaste: true);
            }
            finally { await NativeClipboardVerification.ClearWindowsProbeClipboardAsync(CancellationToken.None); }
        }
        else
        {
            await VerifyReplacementAsync(duringPaste: false);
            await VerifyReplacementAsync(duringPaste: true);
        }
        Console.WriteLine("Verified native two-channel Auto-Type, fallback and external clipboard replacement.");

        async Task VerifyWindowsRestoreAsync()
        {
            string path = Path.Combine(directory.FullName, "autotype-restored.txt");
            if (await NativeClipboardVerification.ReadFromPeerAsync(timeout.Token) != NativeClipboardVerification.PriorText)
                throw new InvalidOperationException("Could not seed the synthetic Windows clipboard before starting the native target.");
            using var peer = StartPeer(path, "complete");
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, path, timeout.Token);
                var probe = new NativeAutoTypeProbeInput(input);
                await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
                {
                    UserName = UserName, Password = Password,
                    AutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}", AutoTypeDataTransferObfuscation = 1
                }, target, 250, timeout.Token, probe, DestinationTitle, (uint)peer.Id);
                string actualText = await ReadResultAsync(path, timeout.Token);
                if (probe.SuccessfulSets != 2 || probe.Pastes != 2 || probe.Clears != 2 || actualText != UserName + "\n" + Password)
                    throw new InvalidOperationException($"Windows two-channel Auto-Type verification failed. Clipboard sets={probe.SuccessfulSets}, pastes={probe.Pastes}, clears={probe.Clears}, receivedChars={actualText.Length}. {DescribePeer(input, target, peer, path)}");
                string restoredClipboard = await NativeClipboardVerification.ReadFromPeerAsync(timeout.Token);
                if (restoredClipboard != NativeClipboardVerification.PriorText)
                    throw new InvalidOperationException($"Two-channel Auto-Type failed to restore the prior Windows clipboard text. RestoredChars={restoredClipboard.Length}. {DescribePeer(input, target, peer, path)}");
            }
            finally { await StopPeerAsync(peer, CancellationToken.None); }
        }

        async Task VerifyReplacementAsync(bool duringPaste)
        {
            string path = Path.Combine(directory.FullName, duringPaste ? "autotype-replaced-during.txt" : "autotype-replaced-before.txt");
            using var peer = StartPeer(path, duringPaste ? "observe-paste" : "complete");
            Process? clipboardPeer = null;
            try
            {
                IntPtr target = await WaitForPeerAsync(input, peer, path, timeout.Token);
                void ReplaceClipboard()
                {
                    if (clipboardPeer != null) throw new InvalidOperationException("Unexpected repeated clipboard replacement.");
                    if (duringPaste)
                        WaitForPasteSignalAsync(path + ".pasted", timeout.Token).GetAwaiter().GetResult();
                    clipboardPeer = NativeClipboardVerification.ReplaceFromPeerAsync(timeout.Token).GetAwaiter().GetResult();
                    WaitForExternalClipboardAsync(timeout.Token).GetAwaiter().GetResult();
                }
                var probe = new NativeAutoTypeProbeInput(input,
                    afterSet: duringPaste ? null : ReplaceClipboard,
                    afterPaste: duringPaste ? ReplaceClipboard : null);
                var entry = new PwEntry
                {
                    UserName = UserName, Password = Password,
                    AutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}", AutoTypeDataTransferObfuscation = 1
                };
                if (duringPaste)
                {
                    await ExpectAbortAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
                        entry, target, 250, timeout.Token, probe, DestinationTitle, (uint)peer.Id));
                    if (probe.SuccessfulSets != 1 || probe.Pastes != 1 || File.Exists(path))
                        throw new InvalidOperationException("Two-channel Auto-Type continued after a clipboard replacement during paste.");
                }
                else
                {
                    await AutoTypeService.ExecuteAutoTypeAsync(entry, target, 250, timeout.Token, probe, DestinationTitle, (uint)peer.Id);
                    if (probe.SuccessfulSets != 1 || probe.Pastes != 0 || await ReadResultAsync(path, timeout.Token) != UserName + "\n" + Password)
                        throw new InvalidOperationException("Two-channel Auto-Type did not fall back after a clipboard replacement.");
                }
                await WaitForExternalClipboardAsync(timeout.Token);
            }
            finally
            {
                await NativeClipboardVerification.StopPeerAsync(clipboardPeer);
                clipboardPeer?.Dispose();
                await StopPeerAsync(peer, CancellationToken.None);
            }
        }

        Task SendAsync(PwEntry entry, IntPtr target, Process peer) => AutoTypeService.ExecuteAutoTypeAsync(entry, target, 250,
            timeout.Token, input, DestinationTitle, (uint)peer.Id);
    }

    private static async Task WaitForPasteSignalAsync(string path, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        while (!File.Exists(path)) await Task.Delay(30, deadline.Token).ConfigureAwait(false);
    }

    private static async Task WaitForExternalClipboardAsync(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        while (await NativeClipboardVerification.ReadFromPeerAsync(deadline.Token).ConfigureAwait(false) !=
            NativeClipboardVerification.ReplacementText)
            await Task.Delay(50, deadline.Token).ConfigureAwait(false);
    }

    private static async Task ExpectAbortAsync<TException>(Func<Task> send) where TException : Exception
    {
        try { await send(); }
        catch (TException) { return; }
        throw new InvalidOperationException("Auto-Type proceeded when it should have stopped.");
    }

    private static Process StartPeer(string result, string scenario)
    {
        File.Delete(result + ".ready");
        File.Delete(result + ".ready.tmp");
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add("--verify-autotype-peer");
        start.ArgumentList.Add(result);
        start.ArgumentList.Add(scenario);
        return Process.Start(start) ?? throw new InvalidOperationException("Cannot start the Auto-Type verification peer.");
    }

    private static async Task StopPeerAsync(Process peer, CancellationToken token)
    {
        if (!peer.HasExited) peer.Kill(entireProcessTree: true);
        await peer.WaitForExitAsync(token);
    }

    private static async Task<IntPtr> WaitForPeerAsync(IAutoTypeInput input, Process peer, string resultPath, CancellationToken token)
    {
        string readinessPath = resultPath + ".ready";
        using var focusDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        focusDeadline.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            while (!peer.HasExited)
            {
                IntPtr window = input.ForegroundWindow;
                if (window != IntPtr.Zero && input.ProcessId(window) == peer.Id &&
                    input.WindowTitle(window) == DestinationTitle && File.Exists(readinessPath)) return window;
                if (OperatingSystem.IsWindows() && window != IntPtr.Zero &&
                    input.ProcessId(window) == (uint)Environment.ProcessId)
                {
                    peer.Refresh();
                    if (peer.MainWindowHandle != IntPtr.Zero)
                    {
                        _ = AllowSetForegroundWindow((uint)peer.Id);
                        _ = SetForegroundWindow(peer.MainWindowHandle);
                    }
                }
                await Task.Delay(50, focusDeadline.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"Auto-Type did not observe the focused username field in the foreground verification window. {DescribePeer(input, peer.MainWindowHandle, peer, resultPath)}");
        }
        throw new InvalidOperationException("The Auto-Type verification peer exited before accepting focus.");
    }

    private static string DescribePeer(IAutoTypeInput input, IntPtr target, Process peer, string resultPath)
    {
        IntPtr foreground = input.ForegroundWindow;
        uint foregroundPid = foreground == IntPtr.Zero ? 0 : input.ProcessId(foreground);
        string foregroundTitle = foreground == IntPtr.Zero ? "" : input.WindowTitle(foreground);
        bool usernameFocusReady = File.Exists(resultPath + ".ready");
        return $"targetHandle=0x{target.ToInt64():X}, peerPid={peer.Id}, foregroundHandle=0x{foreground.ToInt64():X}, foregroundPid={foregroundPid}, foregroundTitle='{foregroundTitle}', usernameFocusReady={usernameFocusReady}";
    }

    private static async Task<string> ReadResultAsync(string path, CancellationToken token)
    {
        using var resultDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        resultDeadline.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            while (!File.Exists(path)) await Task.Delay(50, resultDeadline.Token);
            return await File.ReadAllTextAsync(path, resultDeadline.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("The Auto-Type verification peer did not acknowledge the sequence.");
        }
    }
}
