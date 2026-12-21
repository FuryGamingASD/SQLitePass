using System.Runtime.InteropServices;
using System.Net.Sockets;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using SQLitePass.Core.Services;
using Tmds.DBus.Protocol;

namespace SQLitePass.Desktop.Services;

internal sealed class X11SensitiveClipboard : ISensitiveClipboard
{
    private static readonly DataFormat<string> SensitiveHint = DataFormat.CreateStringPlatformFormat("x-kde-passwordManagerHint");
    private readonly IClipboard _clipboard;
    private readonly IntPtr _display;
    private readonly nuint _selection;
    private readonly nuint _clipboardManagerSelection;
    private bool _disposed;
    public ClipboardCopyBlockedReason CopyBlockedReason { get; private set; }

    private X11SensitiveClipboard(IClipboard clipboard, IntPtr display)
    {
        _clipboard = clipboard;
        _display = display;
        _selection = XInternAtom(display, "CLIPBOARD", 0);
        _clipboardManagerSelection = XInternAtom(display, "CLIPBOARD_MANAGER", 0);
    }

    internal async Task<bool> IsClipboardManagerActiveAsync()
    {
        if (_clipboardManagerSelection != 0 && XGetSelectionOwner(_display, _clipboardManagerSelection) != 0) return true;
        if (DBusAddress.Session is not { Length: > 0 } sessionAddress) return false;
        try
        {
            using var bus = new DBusConnection(sessionAddress);
            await bus.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(700));
            string[] services = await bus.ListServicesAsync().WaitAsync(TimeSpan.FromMilliseconds(700));
            return services.Contains("org.xfce.clipman", StringComparer.Ordinal);
        }
        catch (Exception error) when (error is DBusExceptionBase or TimeoutException or IOException or SocketException or ObjectDisposedException or ArgumentException)
        {
            return true;
        }
    }
    internal nuint CurrentClipboardOwner => XGetSelectionOwner(_display, _selection);

    internal static X11AutoTypeClipboardSession? TryCreateAutoTypeSession(IClipboard clipboard)
    {
        // The interface is synchronous. Avoid blocking Avalonia's dispatcher on the asynchronous D-Bus probe.
        if (Dispatcher.UIThread.CheckAccess()) return null;
        var backend = TryCreate(clipboard);
        if (backend == null) return null;
        try
        {
            // X11 cannot snapshot arbitrary clipboard targets or atomically compare-and-set a selection.
            // TCATO therefore only starts when the selection is empty and no manager can retain it.
            bool managerActive = backend.IsClipboardManagerActiveAsync().GetAwaiter().GetResult();
            bool syntheticProbe = AppContext.GetData("SQLitePass.AllowLinuxClipboardManagerProbe") is true;
            if (backend.CurrentClipboardOwner != 0 || (managerActive && !syntheticProbe))
            {
                backend.Dispose();
                return null;
            }
            return new X11AutoTypeClipboardSession(backend);
        }
        catch
        {
            backend.Dispose();
            return null;
        }
    }

    internal async ValueTask<bool> IsCurrentTransferAsync(IClipboardLease lease)
    {
        if (_disposed || lease is not X11Lease x11Lease || !ReferenceEquals(x11Lease.Clipboard, this)) return false;
        return XGetSelectionOwner(_display, _selection) == x11Lease.Owner &&
            ReferenceEquals(await _clipboard.TryGetInProcessDataAsync(), x11Lease.Transfer);
    }

    internal static X11SensitiveClipboard? TryCreate(IClipboard clipboard)
    {
        var display = XOpenDisplay(IntPtr.Zero);
        return display == IntPtr.Zero ? null : new X11SensitiveClipboard(clipboard, display);
    }

    public async ValueTask<IClipboardLease?> TryCopyAsync(string text)
    {
        CopyBlockedReason = ClipboardCopyBlockedReason.None;
        if (_disposed || text.Contains('\0')) return null;
        if (await IsClipboardManagerActiveAsync() && AppContext.GetData("SQLitePass.AllowLinuxClipboardManagerProbe") is not true)
        {
            CopyBlockedReason = ClipboardCopyBlockedReason.LinuxClipboardManagerActive;
            return null;
        }
        var item = DataTransferItem.CreateText(text);
        // A non-text format prevents Avalonia from persisting the selection in an X11 clipboard manager.
        item.Set(SensitiveHint, "secret");
        var transfer = new DataTransfer();
        transfer.Add(item);
        await _clipboard.SetDataAsync(transfer);

        nuint owner = XGetSelectionOwner(_display, _selection);
        if (owner == 0 || !ReferenceEquals(await _clipboard.TryGetInProcessDataAsync(), transfer)) return null;
        return new X11Lease(this, owner, transfer);
    }

    private async ValueTask<ClipboardClearResult> ClearAsync(nuint expectedOwner, IAsyncDataTransfer transfer)
    {
        if (_disposed || !ReferenceEquals(await _clipboard.TryGetInProcessDataAsync(), transfer))
            return ClipboardClearResult.Replaced;

        // X11 has no compare-and-clear request. Serialize these requests on the same connection,
        // and never await or call Avalonia while the server is grabbed.
        XGrabServer(_display);
        try
        {
            if (XGetSelectionOwner(_display, _selection) != expectedOwner) return ClipboardClearResult.Replaced;
            XSetSelectionOwner(_display, _selection, 0, 0);
            return ClipboardClearResult.Cleared;
        }
        finally
        {
            XUngrabServer(_display);
            XFlush(_display);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        XCloseDisplay(_display);
    }

    private sealed class X11Lease(X11SensitiveClipboard clipboard, nuint owner, IAsyncDataTransfer transfer) : IClipboardLease
    {
        internal X11SensitiveClipboard Clipboard => clipboard;
        internal nuint Owner => owner;
        internal IAsyncDataTransfer Transfer => transfer;
        public ValueTask<ClipboardClearResult> TryClearAsync() => clipboard.ClearAsync(owner, transfer);
    }

    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern nuint XInternAtom(IntPtr display, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int onlyIfExists);
    [DllImport("libX11.so.6")] private static extern nuint XGetSelectionOwner(IntPtr display, nuint selection);
    [DllImport("libX11.so.6")] private static extern int XSetSelectionOwner(IntPtr display, nuint selection, nuint owner, nuint time);
    [DllImport("libX11.so.6")] private static extern int XGrabServer(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XUngrabServer(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XFlush(IntPtr display);
}

internal sealed class X11AutoTypeClipboardSession(X11SensitiveClipboard clipboard) : IAutoTypeClipboardSession
{
    private IClipboardLease? _lease;
    private bool _invalid;
    private bool _disposed;

    public bool TrySetText(ReadOnlySpan<char> text)
    {
        if (_disposed || _invalid || _lease != null || text.Length < 2 || text.Contains('\0')) return false;
        if (clipboard.CurrentClipboardOwner != 0)
        {
            _invalid = true;
            return false;
        }

        try
        {
            string value = text.ToString();
            _lease = RunOnClipboardThread(() => clipboard.TryCopyAsync(value).AsTask());
            if (_lease != null) return true;
        }
        catch (Exception error) when (error is DBusExceptionBase or TimeoutException or IOException or SocketException or
            ObjectDisposedException or ArgumentException or InvalidOperationException)
        {
        }

        _invalid = true;
        return false;
    }

    public bool IsCurrentTransfer()
    {
        if (_disposed || _invalid || _lease is not { } lease) return false;
        try { return RunOnClipboardThread(() => clipboard.IsCurrentTransferAsync(lease).AsTask()); }
        catch (Exception error) when (error is DBusExceptionBase or TimeoutException or IOException or SocketException or
            ObjectDisposedException or ArgumentException or InvalidOperationException)
        {
            _invalid = true;
            return false;
        }
    }

    public void ClearTransient()
    {
        if (_disposed || _lease is not { } lease) return;
        try
        {
            ClipboardClearResult result = RunOnClipboardThread(() => lease.TryClearAsync().AsTask());
            _lease = null;
            if (result != ClipboardClearResult.Cleared) _invalid = true;
        }
        catch (Exception error) when (error is DBusExceptionBase or TimeoutException or IOException or SocketException or
            ObjectDisposedException or ArgumentException or InvalidOperationException)
        {
            _invalid = true;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        ClearTransient();
        _disposed = true;
        clipboard.Dispose();
    }

    private static T RunOnClipboardThread<T>(Func<Task<T>> operation)
    {
        if (Dispatcher.UIThread.CheckAccess())
            throw new InvalidOperationException("Synchronous Auto-Type clipboard work cannot run on the UI thread.");
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try { completion.TrySetResult(await operation()); }
            catch (Exception error) { completion.TrySetException(error); }
        });
        return completion.Task.GetAwaiter().GetResult();
    }
}
