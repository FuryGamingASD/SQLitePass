using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace SQLitePass.Desktop.Services;

// Runs exclusively in a verification desktop, using synthetic clipboard data.
internal static class NativeClipboardVerification
{
    private const string InitialText = "SQLitePass WinRT protected clipboard fixture Ω";
    internal const string ReplacementText = "Synthetic clipboard from another application";
    internal const string PriorText = "SQLitePass synthetic prior clipboard";
    private static bool InspectWindowsHistory => OperatingSystem.IsWindows() &&
        Environment.GetEnvironmentVariable("SQLITEPASS_VERIFY_WINDOWS_CLIPBOARD_HISTORY") == "1";
    private static bool UseWaylandPeer => OperatingSystem.IsLinux() &&
        Environment.GetEnvironmentVariable("SQLITEPASS_VERIFY_WAYLAND_CLIPBOARD") == "1";

    internal static async Task VerifyAsync(VaultWindow window)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(InspectWindowsHistory ? 120 : 32));
        var token = timeout.Token;
        var clipboard = window.NativeClipboard ?? throw new InvalidOperationException("Native clipboard backend unavailable.");
        var read = window.Clipboard ?? throw new InvalidOperationException("Native clipboard reader unavailable.");
        var expired = new TaskCompletionSource<ClipboardClearResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnExpired(ClipboardClearResult result) => expired.TrySetResult(result);
        clipboard.Expired += OnExpired;
        try
        {
            if (!await clipboard.CopyAsync(InitialText, TimeSpan.FromSeconds(InspectWindowsHistory ? 100 : 18), token))
                throw new InvalidOperationException("The native clipboard rejected a synthetic copy.");
            string copied = await ReadFromPeerAsync(token);
            while (UseWaylandPeer && copied.Length == 0)
            {
                await Task.Delay(40, token);
                copied = await ReadFromPeerAsync(token);
            }
            if (copied != InitialText)
                throw new InvalidOperationException("An external process did not receive the copied text intact.");
            await VerifyPrivacyFormatsAsync(window, token);
            if (InspectWindowsHistory)
            {
                window.FindControl<TextBlock>("LoginSubtitle")!.Text =
                    "Clipboard fixture active for 75 seconds. Press Win+V on both Windows PCs and look for: " + InitialText;
                Console.WriteLine("Windows history probe active for 75 seconds. Check Win+V on both signed-in test PCs for the synthetic fixture.");
                await Task.Delay(TimeSpan.FromSeconds(75), token);
            }
            clipboard.ShortenTimeout(TimeSpan.FromSeconds(6));
            var result = await expired.Task.WaitAsync(TimeSpan.FromSeconds(8), token);
            if (result != ClipboardClearResult.Cleared)
                throw new InvalidOperationException($"The session clipboard did not clear at its deadline. Result: {result}.");
            if (!string.IsNullOrEmpty(await read.TryGetTextAsync()))
                throw new InvalidOperationException("The native clipboard still held text after the deadline.");
            await VerifyWaylandPeerClearedAsync(token);
        }
        finally { clipboard.Expired -= OnExpired; }

        if (!await clipboard.CopyAsync(InitialText, TimeSpan.FromSeconds(30), token))
            throw new InvalidOperationException("Could not seed the clipboard replacement test.");
        using var peer = await ReplaceFromPeerAsync(token);
        try
        {
            while (await read.TryGetTextAsync() != ReplacementText)
                await Task.Delay(40, token);
            if (await clipboard.ClearAsync() != ClipboardClearResult.Replaced || await read.TryGetTextAsync() != ReplacementText)
                throw new InvalidOperationException("An external clipboard replacement was not preserved.");
        }
        finally { await StopPeerAsync(peer); }

        if (!await clipboard.CopyAsync(InitialText, TimeSpan.FromSeconds(30), token))
            throw new InvalidOperationException("Could not seed the vault-lock clipboard test.");
        await window.LockVaultAsync();
        if (!string.IsNullOrEmpty(await read.TryGetTextAsync()))
            throw new InvalidOperationException("Locking the vault did not clear its clipboard item.");
        await VerifyWaylandPeerClearedAsync(token);
        Console.WriteLine("Verified native clipboard round-trip, privacy controls, shortened expiry, replacement and vault lock.");
        if (UseWaylandPeer) Console.WriteLine("Verified clipboard round-trip and clearing between XWayland and a Wayland-native peer.");
    }

#if WINDOWS
    [System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763")]
    internal static async Task<bool> VerifyWindowsClipboardSyncGuardAsync(VaultWindow window)
    {
        bool roamingEnabled = WindowsSensitiveClipboard.IsClipboardRoamingEnabledForCurrentUser();
        bool historyEnabled = WindowsSensitiveClipboard.IsClipboardHistoryEnabledForCurrentUser();
        var expectedReason = roamingEnabled
            ? ClipboardCopyBlockedReason.WindowsClipboardSyncEnabled
            : WindowsSensitiveClipboard.IsClipboardPrivacyUnreliableOnCurrentBuild() && historyEnabled
                ? ClipboardCopyBlockedReason.SecureWindowsClipboardUnavailable
                : ClipboardCopyBlockedReason.None;
        if (expectedReason == ClipboardCopyBlockedReason.None)
            throw new InvalidOperationException("The clipboard guard probe requires clipboard roaming or history to be enabled on a privacy-unverified build.");
        var clipboard = window.NativeClipboard ?? throw new InvalidOperationException("Native clipboard backend unavailable.");
        uint sequenceBefore = WindowsSensitiveClipboard.GetClipboardSequenceNumberForVerification();
        bool copied = await clipboard.CopyAsync("SQLitePass clipboard sync guard fixture", TimeSpan.FromSeconds(30));
        uint sequenceAfter = WindowsSensitiveClipboard.GetClipboardSequenceNumberForVerification();
        if (copied || clipboard.CopyBlockedReason != expectedReason || sequenceBefore != sequenceAfter)
            throw new InvalidOperationException("The Windows clipboard sync guard did not block the copy without changing the clipboard.");
        Console.WriteLine($"Verified Windows clipboard guard blocks copy (roaming enabled: {roamingEnabled}; history enabled: {historyEnabled}; reason: {expectedReason}) without modifying the clipboard.");
        return true;
    }
#else
    internal static Task<bool> VerifyWindowsClipboardSyncGuardAsync(VaultWindow window) =>
        Task.FromException<bool>(new PlatformNotSupportedException("The Windows clipboard sync guard requires the Windows target framework."));
#endif

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    internal static async Task<bool> VerifyLinuxClipboardManagerGuardAsync(VaultWindow window)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("The clipboard-manager guard requires Linux.");
        var clipboard = window.NativeClipboard ?? throw new InvalidOperationException("Native clipboard backend unavailable.");
        if (!await clipboard.HasX11ClipboardManagerAsync())
            throw new InvalidOperationException("The clipboard-manager guard probe requires an X11 clipboard manager.");
        nuint ownerBefore = clipboard.CurrentX11ClipboardOwner;
        bool copied = await clipboard.CopyAsync("SQLitePass Linux clipboard-manager guard fixture", TimeSpan.FromSeconds(30));
        nuint ownerAfter = clipboard.CurrentX11ClipboardOwner;
        if (copied || clipboard.CopyBlockedReason != ClipboardCopyBlockedReason.LinuxClipboardManagerActive || ownerBefore != ownerAfter)
            throw new InvalidOperationException("The X11 clipboard-manager guard did not block the copy without changing the selection owner.");
        Console.WriteLine("Verified the X11 clipboard-manager guard blocks a credential copy without changing the clipboard owner.");
        return true;
    }

    private static async Task VerifyWaylandPeerClearedAsync(CancellationToken token)
    {
        if (!UseWaylandPeer) return;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        while ((await ReadFromPeerAsync(deadline.Token)).Length != 0) await Task.Delay(40, deadline.Token);
    }

    private static async Task VerifyPrivacyFormatsAsync(VaultWindow window, CancellationToken token)
    {
        if (OperatingSystem.IsWindows())
        {
#if WINDOWS
            // TryCopyAsync fails closed unless Windows accepted both opt-outs via SetContentWithOptions.
#else
            using var backend = WindowsSensitiveClipboard.Create(window.TryGetPlatformHandle()!.Handle);
            if (!backend.UsesPrivacyFormats()) throw new InvalidOperationException("Windows clipboard privacy formats were missing.");
#endif
        }
        else
        {
            string targets = await RunPeerAsync("xclip", ["-selection", "clipboard", "-target", "TARGETS", "-out"], token);
            if (!targets.Split('\n', StringSplitOptions.TrimEntries).Contains("x-kde-passwordManagerHint", StringComparer.Ordinal))
                throw new InvalidOperationException("The X11 clipboard did not advertise the sensitive-data hint.");
        }
    }

    internal static Task<string> ReadFromPeerAsync(CancellationToken token)
    {
        if (OperatingSystem.IsWindows())
            return RunPeerAsync("pwsh", ["-NoLogo", "-NoProfile", "-NonInteractive", "-STA", "-Command", "[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false); [Console]::Write((Get-Clipboard -Raw))"], token);
        if (UseWaylandPeer) return RunPeerAsync("wl-paste", ["--no-newline", "--type", "text"], token, allowEmptySelection: true);
        return RunPeerAsync("xclip", ["-selection", "clipboard", "-out"], token);
    }

    internal static async Task<Process?> ReplaceFromPeerAsync(CancellationToken token)
    {
        if (OperatingSystem.IsWindows())
        {
            await RunPeerAsync("pwsh", ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", "Set-Clipboard -Value 'Synthetic clipboard from another application'"], token);
            return null;
        }

        var start = UseWaylandPeer
            ? Peer("wl-copy", ["--foreground", "--type", "text/plain;charset=utf-8"])
            : Peer("xclip", ["-selection", "clipboard", "-in", "-quiet"]);
        start.RedirectStandardInput = true;
        start.StandardInputEncoding = new UTF8Encoding(false);
        var process = Process.Start(start) ?? throw new InvalidOperationException("Could not run the X11 clipboard peer.");
        try
        {
            await process.StandardInput.WriteAsync(ReplacementText.AsMemory(), token);
            process.StandardInput.Close();
            return process;
        }
        catch
        {
            await StopPeerAsync(process);
            process.Dispose();
            throw;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static async Task SetWindowsPriorTextAsync(CancellationToken token) =>
        _ = await RunPeerAsync("pwsh", ["-NoLogo", "-NoProfile", "-NonInteractive", "-STA", "-Command",
            "Set-Clipboard -Value 'SQLitePass synthetic prior clipboard'"], token);

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static async Task ClearWindowsProbeClipboardAsync(CancellationToken token) =>
        _ = await RunPeerAsync("pwsh", ["-NoLogo", "-NoProfile", "-NonInteractive", "-STA", "-Command",
            "Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.Clipboard]::Clear()"], token);

    private static async Task<string> RunPeerAsync(string executable, string[] arguments, CancellationToken token, bool allowEmptySelection = false)
    {
        var start = Peer(executable, arguments);
        start.RedirectStandardOutput = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        start.RedirectStandardError = true;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the external clipboard probe.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(token);
            var errors = process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            if (process.ExitCode != 0)
            {
                string error = (await errors).Trim();
                if (allowEmptySelection && process.ExitCode == 1 && error.EndsWith("Nothing is copied", StringComparison.Ordinal)) return "";
                throw new InvalidOperationException($"The external clipboard probe {executable} returned {process.ExitCode}. {error}");
            }
            return await output;
        }
        finally { await StopPeerAsync(process); }
    }

    private static ProcessStartInfo Peer(string executable, string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        return start;
    }

    internal static async Task StopPeerAsync(Process? process)
    {
        if (process == null || process.HasExited) return;
        try { process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) when (process.HasExited) { }
        await process.WaitForExitAsync();
    }
}
