using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI.Verification;

internal static class UrlOverrideConfirmationVerification
{
    private const uint WdaMonitor = 1;
    private const uint WdaExcludeFromCapture = 0x11;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);

    internal static Task<object> VerifyAsync()
    {
        var destination = new Uri("http://127.0.0.1:51327/override/verify?marker=synthetic");
        bool? protectedConfirmation = VerifyDialog(destination, protectScreenCapture: true, accept: true,
            out bool protectedPreviewExact, out bool protectedAffinity, out bool protectedPreviewCleared);
        bool? cancelledConfirmation = VerifyDialog(destination, protectScreenCapture: false, accept: false,
            out bool cancelledPreviewExact, out bool unprotectedAffinity, out bool cancelledPreviewCleared);

        if (protectedConfirmation != true || cancelledConfirmation != false ||
            !protectedPreviewExact || !cancelledPreviewExact || !protectedAffinity || !unprotectedAffinity ||
            !protectedPreviewCleared || !cancelledPreviewCleared)
            throw new InvalidDataException("The synthetic WPF URL override confirmation failed preview, decision, capture-protection or cleanup checks.");

        return Task.FromResult<object>(new
        {
            SyntheticOnly = true,
            ConfirmedTargetPreviewed = protectedPreviewExact,
            ConfirmedDialogAccepted = protectedConfirmation == true,
            CancelledTargetPreviewed = cancelledPreviewExact,
            CancelledDialogRejected = cancelledConfirmation == false,
            ProtectedPreviewAffinityEnabled = protectedAffinity,
            UnprotectedPreviewAffinityDisabled = unprotectedAffinity,
            PreviewClearedOnClose = protectedPreviewCleared && cancelledPreviewCleared
        });
    }

    private static bool? VerifyDialog(Uri destination, bool protectScreenCapture, bool accept,
        out bool previewExact, out bool affinityCorrect, out bool previewCleared)
    {
        var dialog = new UrlOverrideConfirmationDialog(destination, protectScreenCapture);
        Exception? failure = null;
        bool observedPreviewExact = false;
        bool observedAffinityCorrect = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            if (!dialog.IsVisible) return;
            timer.Stop();
            try
            {
                observedPreviewExact = string.Equals(dialog.PreviewTextBox.Text, destination.AbsoluteUri, StringComparison.Ordinal);
                IntPtr handle = new WindowInteropHelper(dialog).Handle;
                if (!GetWindowDisplayAffinity(handle, out uint affinity))
                    throw new InvalidOperationException("Could not read the URL override dialog capture-affinity flag.");
                observedAffinityCorrect = protectScreenCapture
                    ? affinity is WdaMonitor or WdaExcludeFromCapture
                    : affinity == 0;
                if (!observedPreviewExact || !observedAffinityCorrect)
                    throw new InvalidDataException("The URL override dialog did not preserve the exact preview and requested capture-affinity setting.");
                (accept ? dialog.OpenButton : dialog.CancelButton).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            catch (Exception error)
            {
                failure = error;
                if (dialog.IsVisible) dialog.Close();
            }
        };

        timer.Start();
        bool? result;
        try { result = dialog.ShowDialog(); }
        finally { timer.Stop(); }
        previewExact = observedPreviewExact;
        affinityCorrect = observedAffinityCorrect;
        previewCleared = dialog.PreviewTextBox.Text.Length == 0;
        if (failure != null) throw new InvalidOperationException("The synthetic WPF URL override confirmation probe failed.", failure);
        if (!previewCleared) throw new InvalidDataException("The WPF URL override preview remained in the closed dialog.");
        return result;
    }
}
