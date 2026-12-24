using System.Runtime.InteropServices;
using SQLitePass.Core.Services;
using static SQLitePass.Desktop.Services.X11AutoTypeNative;

namespace SQLitePass.Desktop.Services;

/// <summary>Best-effort X11 global Ctrl+Alt+A registration. Wayland and remote displays are rejected.</summary>
internal sealed class X11GlobalAutoTypeHotkey : IDisposable
{
    private const uint AnyModifier = 1u << 15;
    private const uint ControlMask = 1u << 2;
    private const uint AltMask = 1u << 3;
    private const uint LockMask = 1u << 1;
    private const uint NumLockMask = 1u << 4;
    private const int KeyPress = 2;
    private readonly Action _trigger;
    private readonly IntPtr _display;
    private readonly nuint _root;
    private readonly int _keycode;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stopped = new(false);
    private volatile bool _stopping;

    private X11GlobalAutoTypeHotkey(IntPtr display, nuint root, int keycode, Action trigger)
    {
        _display = display;
        _root = root;
        _keycode = keycode;
        _trigger = trigger;
        _thread = new Thread(Run) { IsBackground = true, Name = "SQLitePass X11 Auto-Type hotkey" };
        _thread.Start();
    }

    internal static X11GlobalAutoTypeHotkey? TryRegister(Action trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        if (!OperatingSystem.IsLinux()) return null;
        string? displayName = Environment.GetEnvironmentVariable("DISPLAY");
        if (displayName == null || !(displayName.StartsWith(':') || displayName.StartsWith("unix:", StringComparison.Ordinal))) return null;

        IntPtr display = IntPtr.Zero;
        try
        {
            display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero) return null;
            nuint root = XDefaultRootWindow(display);
            int keycode = XKeysymToKeycode(display, 0x41);
            if (root == 0 || keycode == 0 || XGrabKey(display, keycode, AnyModifier, root, ownerEvents: 1, pointerMode: 1, keyboardMode: 1) == 0)
                return null;
            XFlush(display);
            var result = new X11GlobalAutoTypeHotkey(display, root, keycode, trigger);
            display = IntPtr.Zero;
            return result;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (display != IntPtr.Zero) XCloseDisplay(display);
        }
    }

    internal static bool IsExpectedState(uint state) =>
        (state & ~(LockMask | NumLockMask)) == (ControlMask | AltMask);

    private void Run()
    {
        IntPtr message = Marshal.AllocHGlobal(96);
        try
        {
            while (!_stopping)
            {
                if (XPending(_display) == 0)
                {
                    Thread.Sleep(25);
                    continue;
                }

                XNextEvent(_display, message);
                if (Marshal.ReadInt32(message, 0) != KeyPress ||
                    (uint)Marshal.ReadInt32(message, 84) != (uint)_keycode ||
                    !IsExpectedState((uint)Marshal.ReadInt32(message, 80))) continue;

                try { _trigger(); }
                catch (Exception error) { AppLogger.LogError("X11 Auto-Type hotkey callback failed.", error); }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(message);
            XUngrabKey(_display, _keycode, AnyModifier, _root);
            XFlush(_display);
            XCloseDisplay(_display);
            _stopped.Set();
        }
    }

    public void Dispose()
    {
        if (_stopping) return;
        _stopping = true;
        if (!_stopped.IsSet && !ReferenceEquals(Thread.CurrentThread, _thread)) _stopped.Wait(TimeSpan.FromSeconds(2));
        _stopped.Dispose();
    }
}
