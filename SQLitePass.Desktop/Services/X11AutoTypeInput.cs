using System.Runtime.InteropServices;
using Avalonia.Input.Platform;
using SQLitePass.Core.Services;
using static SQLitePass.Desktop.Services.X11AutoTypeNative;

namespace SQLitePass.Desktop.Services;

internal sealed class X11AutoTypeInput : IAutoTypeInput, IDisposable
{
    private const uint CoreKeyboard = 0x100;
    private const uint ShiftMask = 1;
    private const uint KeyboardMapEvents = 3; // XkbNewKeyboardNotifyMask | XkbMapNotifyMask
    private const uint ControlLeft = 0xffe3;
    private const uint ShiftLeft = 0xffe1;
    private const uint LevelThreeShift = 0xfe03;
    private const uint NumLock = 0xff7f;
    private readonly IntPtr _display;
    private readonly X11AutoTypeWindows _windows;
    private readonly IClipboard? _clipboard;
    private TypingPlan _plan = new([], []);
    private Target? _target;
    private uint _keyboardState;
    internal bool ClipboardTransferSessionStarted { get; private set; }
    public int ClipboardPasteProcessingDelayMilliseconds => 500;

    private X11AutoTypeInput(IntPtr display, IClipboard? clipboard)
    {
        _display = display;
        _clipboard = clipboard;
        _windows = new X11AutoTypeWindows(display);
    }

    internal static X11AutoTypeInput? TryCreate(IClipboard? clipboard = null)
    {
        // A remote X server cannot provide a trustworthy local process ID.
        string? displayName = Environment.GetEnvironmentVariable("DISPLAY");
        if (displayName == null || !(displayName.StartsWith(':') || displayName.StartsWith("unix:", StringComparison.Ordinal))) return null;
        IntPtr display = IntPtr.Zero;
        try
        {
            if (xkb_keysym_to_utf32('A') != 'A') return null;
            display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero || XTestQueryExtension(display, out _, out _, out _, out _) == 0 ||
                XResQueryExtension(display, out _, out _) == 0 || XResQueryVersion(display, out int major, out int minor) == 0 ||
                major < 1 || (major == 1 && minor < 2) || XkbSelectEvents(display, CoreKeyboard, KeyboardMapEvents, KeyboardMapEvents) == 0)
                return null;

            var input = new X11AutoTypeInput(display, clipboard);
            display = IntPtr.Zero;
            return input;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally { if (display != IntPtr.Zero) XCloseDisplay(display); }
    }

    public IntPtr ForegroundWindow => (IntPtr)_windows.ForegroundWindow;
    public string WindowTitle(IntPtr window) => _windows.GetTitle((uint)window);
    public uint ProcessId(IntPtr window) => _windows.GetProcessId((uint)window);

    public bool Activate(IntPtr window)
    {
        uint id = (uint)window;
        if (_windows.ForegroundWindow != id) return false;
        uint pid = _windows.GetProcessId(id);
        string title = _windows.GetTitle(id);
        if (pid == 0 || string.IsNullOrWhiteSpace(title)) return false;
        _target = new Target(id, pid, title);
        return true;
    }

    public void Prepare(IReadOnlyList<AutoTypeStep> steps)
    {
        RefreshKeyboardMap();
        _keyboardState = ReadKeyboardState();
        var wantedCharacters = steps.SelectMany(step => step.Text).ToHashSet();
        var wantedKeys = steps.Where(step => step.Key != 0).Select(step => step.Key)
            .Concat(new ushort[] { 0x25, 0x27 }).ToHashSet();
        _plan = BuildPlan(wantedCharacters, wantedKeys);
        AutoTypeModifiers modifiers = steps.Aggregate(AutoTypeModifiers.None, (all, step) => all | step.GroupModifiers | step.FirstModifiers);
        foreach (var (flag, symbol) in new[] { (AutoTypeModifiers.Shift, ShiftLeft), (AutoTypeModifiers.Control, ControlLeft), (AutoTypeModifiers.Alt, 0xffe9u) })
            if ((modifiers & flag) != 0 && XKeysymToKeycode(_display, symbol) == 0)
                throw new AutoTypeLayoutException("The active X11 keymap cannot produce the requested modifier.");
    }

    private TypingPlan BuildPlan(IReadOnlySet<char> wantedCharacters, IReadOnlySet<ushort> wantedKeys)
    {
        XDisplayKeycodes(_display, out int min, out int max);
        byte shiftCode = XKeysymToKeycode(_display, ShiftLeft);
        byte levelThreeCode = XKeysymToKeycode(_display, LevelThreeShift);
        uint levelThreeMask = XkbKeysymToModifiers(_display, LevelThreeShift);
        var modifiers = new List<Modifiers> { new(0, 0, 0) };
        if (shiftCode != 0) modifiers.Add(new(ShiftMask, shiftCode, 0));
        if (levelThreeCode != 0 && levelThreeMask is 32 or 64 or 128)
        {
            modifiers.Add(new(levelThreeMask, levelThreeCode, 0));
            if (shiftCode != 0) modifiers.Add(new(ShiftMask | levelThreeMask, shiftCode, levelThreeCode));
        }

        var plan = new TypingPlan([], []);
        foreach (var modifier in modifiers)
        {
            for (int code = min; code <= max; ++code)
            {
                if (code == modifier.First || code == modifier.Second ||
                    XkbLookupKeySym(_display, (byte)code, _keyboardState | modifier.Mask, out _, out nuint symbol) == 0)
                    continue;

                var stroke = new Stroke((uint)code, modifier.First, modifier.Second);
                uint scalar = xkb_keysym_to_utf32((uint)symbol);
                if (scalar is >= ' ' and <= char.MaxValue && !char.IsControl((char)scalar) && wantedCharacters.Contains((char)scalar))
                    plan.Characters.TryAdd((char)scalar, stroke);
                ushort key = MapKeySymToVirtualKey((uint)symbol);
                if (modifier.Mask == 0 && wantedKeys.Contains(key)) plan.Keys.TryAdd(key, stroke);
            }
        }
        if (plan.Characters.Count != wantedCharacters.Count || plan.Keys.Count != wantedKeys.Count)
            throw new AutoTypeLayoutException("The active X11 keymap cannot produce the full Auto-Type sequence.");
        return plan;
    }

    private static ushort MapKeySymToVirtualKey(uint symbol) => symbol switch
    {
        0xff08 => 0x08, 0xff09 => 0x09, 0xff0d => 0x0d, 0xff1b => 0x1b,
        0xff50 => 0x24, 0xff51 => 0x25, 0xff52 => 0x26,
        0xff53 => 0x27, 0xff54 => 0x28, 0xff55 => 0x21, 0xff56 => 0x22,
        0xff57 => 0x23, 0xff61 => 0x2c, 0xff63 => 0x2d, 0xff67 => 0x5d,
        0xff6a => 0x2f, 0xff6b => 0x03, 0xff7f => 0x90, 0xff14 => 0x91,
        0xffe5 => 0x14, 0xffeb => 0x5b, 0xffec => 0x5c, 0xffff => 0x2e,
        0x20 => 0x20,
        >= 0xffbe and <= 0xffcd => (ushort)(0x70 + symbol - 0xffbe),
        >= 0xffb0 and <= 0xffb9 => (ushort)(0x60 + symbol - 0xffb0),
        0xff95 => 0x67, 0xff97 => 0x68, 0xff9a => 0x69, 0xff96 => 0x64,
        0xff9d => 0x65, 0xff98 => 0x66, 0xff9b => 0x63, 0xff99 => 0x62,
        0xff9c => 0x61, 0xff9e => 0x60, 0xff9f => 0x6e,
        0xffaa => 0x6a, 0xffab => 0x6b, 0xffad => 0x6d, 0xffaf => 0x6f,
        _ => 0
    };

    public void Character(char character) => Send(_plan.Characters[character]);
    public void ModifiedCharacter(char character, AutoTypeModifiers modifiers) => Send(_plan.Characters[character], modifiers);
    public void ModifiedKey(ushort key, AutoTypeModifiers modifiers) => Send(_plan.Keys[key], modifiers);
    public void Key(ushort key)
    {
        Send(_plan.Keys[key]);
        if (key is 0x14 or 0x90 or 0x91)
        {
            _keyboardState = ReadKeyboardState();
            _plan = BuildPlan(_plan.Characters.Keys.ToHashSet(), _plan.Keys.Keys.ToHashSet());
        }
    }

    public void VirtualKey(ushort key, AutoTypeVirtualKeyFlags flags)
    {
        bool down = (flags & AutoTypeVirtualKeyFlags.KeyDown) != 0;
        bool up = (flags & AutoTypeVirtualKeyFlags.KeyUp) != 0;
        if (down && up) throw new ArgumentException("VKEY cannot press and release the same key at once.", nameof(flags));
        if (!down && !up)
        {
            Key(key);
            return;
        }

        // X11 resolves the Windows virtual key through the active keymap. E/N are
        // accepted as KeePass compatibility hints; the keymap remains authoritative.
        SendKeyState(key, pressed: down);
    }
    public IAutoTypeClipboardSession? BeginClipboardTransfer()
    {
        IAutoTypeClipboardSession? session = _clipboard == null ? null : X11SensitiveClipboard.TryCreateAutoTypeSession(_clipboard);
        ClipboardTransferSessionStarted |= session != null;
        return session;
    }

    public void PasteFromClipboard()
    {
        if (_target is not { } target) throw new OperationCanceledException();
        XGrabServer(_display);
        try
        {
            if (!_windows.IsFocused(target.Window, target.Process) || _windows.GetTitle(target.Window) != target.Title)
                throw new OperationCanceledException();
            if (ReadKeyboardState() != _keyboardState)
                throw new AutoTypeLayoutException("The active X11 keyboard group or modifier locks changed during Auto-Type.");
            if (RefreshKeyboardMap())
            {
                var refreshed = BuildPlan(_plan.Characters.Keys.ToHashSet(), _plan.Keys.Keys.ToHashSet());
                if (_plan.Characters.Any(pair => refreshed.Characters[pair.Key] != pair.Value) ||
                    _plan.Keys.Any(pair => refreshed.Keys[pair.Key] != pair.Value))
                    throw new AutoTypeLayoutException("The X11 keymap changed during Auto-Type.");
            }
            byte controlCode = XKeysymToKeycode(_display, ControlLeft);
            byte pasteCode = XKeysymToKeycode(_display, 0x76); // Lowercase V.
            if (controlCode == 0 || pasteCode == 0)
                throw new AutoTypeLayoutException("The active X11 keymap cannot produce the clipboard paste shortcut.");
            if (XkbLookupKeySym(_display, pasteCode, _keyboardState, out _, out nuint pasteSymbol) == 0 || pasteSymbol != 0x76)
                throw new AutoTypeLayoutException("The active X11 keymap cannot produce the clipboard paste shortcut.");
            if (XGrabKeyboard(_display, target.Window, 0, 1, 1, 0) != 0) throw new OperationCanceledException();
            // XGrabKeyboard redirects events to the requesting process. Release it after the
            // safety probe so the Ctrl+V chord reaches the focused destination like other input.
            XUngrabKeyboard(_display, 0);
            Emit(controlCode, pressed: true);
            try
            {
                Emit(pasteCode, pressed: true);
                Emit(pasteCode, pressed: false);
            }
            finally { Emit(controlCode, pressed: false); }
        }
        finally
        {
            XUngrabServer(_display);
            XFlush(_display);
        }
    }

    private uint ReadKeyboardState()
    {
        uint allowedLocks = 2 | XkbKeysymToModifiers(_display, NumLock) | XkbKeysymToModifiers(_display, 0xff14);
        if (XkbGetState(_display, CoreKeyboard, out var state) != 0)
            throw new AutoTypeLayoutException("The X11 keyboard state is unavailable.");
        if (state.BaseModifiers != 0 || state.LatchedModifiers != 0 || (state.LockedModifiers & ~allowedLocks) != 0)
            throw new AutoTypeLayoutException("Keyboard modifiers are active during Auto-Type.");
        return ((uint)state.Group << 13) | state.LookupModifiers;
    }

    private bool RefreshKeyboardMap()
    {
        if (XPending(_display) == 0) return false;
        IntPtr message = Marshal.AllocHGlobal(24 * IntPtr.Size); // XEvent is a union padded to 24 longs.
        try
        {
            while (XPending(_display) != 0)
            {
                XNextEvent(_display, message);
                XkbRefreshKeyboardMapping(message);
            }
            return true;
        }
        finally { Marshal.FreeHGlobal(message); }
    }

    private void Send(Stroke stroke, AutoTypeModifiers modifiers = AutoTypeModifiers.None)
    {
        if (_target is not { } target) throw new OperationCanceledException();
        XGrabServer(_display);
        try
        {
            if (!_windows.IsFocused(target.Window, target.Process) || _windows.GetTitle(target.Window) != target.Title)
                throw new OperationCanceledException();
            if (ReadKeyboardState() != _keyboardState)
                throw new AutoTypeLayoutException("The active X11 keyboard group or modifier locks changed during Auto-Type.");
            if (RefreshKeyboardMap())
            {
                // Switching to the XTEST device may signal a change even if every planned key is identical.
                var refreshed = BuildPlan(_plan.Characters.Keys.ToHashSet(), _plan.Keys.Keys.ToHashSet());
                if (_plan.Characters.Any(pair => refreshed.Characters[pair.Key] != pair.Value) ||
                    _plan.Keys.Any(pair => refreshed.Keys[pair.Key] != pair.Value))
                    throw new AutoTypeLayoutException("The X11 keymap changed during Auto-Type.");
            }

            // An active keyboard grab can redirect the global keyboard stream even with the expected window focused.
            if (XGrabKeyboard(_display, target.Window, 0, 1, 1, 0) != 0) throw new OperationCanceledException();
            XUngrabKeyboard(_display, 0);
            uint[] held = new[]
            {
                (modifiers & AutoTypeModifiers.Control) != 0 ? XKeysymToKeycode(_display, ControlLeft) : 0u,
                (modifiers & AutoTypeModifiers.Alt) != 0 ? XKeysymToKeycode(_display, 0xffe9) : 0u,
                (modifiers & AutoTypeModifiers.Shift) != 0 ? XKeysymToKeycode(_display, ShiftLeft) : 0u,
                (uint)stroke.FirstModifier, (uint)stroke.SecondModifier
            }.Where(code => code != 0).Distinct().ToArray();
            try
            {
                foreach (uint code in held) Emit(code, pressed: true);
                Emit(stroke.Keycode, pressed: true);
            }
            finally
            {
                Emit(stroke.Keycode, pressed: false);
                foreach (uint code in held.Reverse()) Emit(code, pressed: false);
            }
        }
        finally
        {
            XUngrabServer(_display);
            XFlush(_display);
        }
    }

    private void SendKeyState(ushort key, bool pressed)
    {
        if (_target is not { } target || !_plan.Keys.TryGetValue(key, out var stroke))
            throw new AutoTypeLayoutException("The active X11 keymap cannot produce the requested VKEY.");
        XGrabServer(_display);
        try
        {
            if (!_windows.IsFocused(target.Window, target.Process) || _windows.GetTitle(target.Window) != target.Title)
                throw new OperationCanceledException();
            if (ReadKeyboardState() != _keyboardState)
                throw new AutoTypeLayoutException("The active X11 keyboard group or modifier locks changed during Auto-Type.");
            if (RefreshKeyboardMap())
            {
                var refreshed = BuildPlan(_plan.Characters.Keys.ToHashSet(), _plan.Keys.Keys.ToHashSet());
                if (_plan.Characters.Any(pair => refreshed.Characters[pair.Key] != pair.Value) ||
                    _plan.Keys.Any(pair => refreshed.Keys[pair.Key] != pair.Value))
                    throw new AutoTypeLayoutException("The X11 keymap changed during Auto-Type.");
                stroke = refreshed.Keys[key];
                _plan = refreshed;
            }
            if (XGrabKeyboard(_display, target.Window, 0, 1, 1, 0) != 0) throw new OperationCanceledException();
            XUngrabKeyboard(_display, 0);
            Emit(stroke.Keycode, pressed);
        }
        finally
        {
            XUngrabServer(_display);
            XFlush(_display);
        }
    }

    private void Emit(uint keycode, bool pressed)
    {
        if (keycode != 0 && XTestFakeKeyEvent(_display, keycode, pressed ? 1 : 0, 0) == 0)
            throw new OperationCanceledException();
    }

    public void Dispose()
    {
        _plan.Characters.Clear();
        _plan.Keys.Clear();
        XCloseDisplay(_display);
    }

    private sealed record Target(uint Window, uint Process, string Title);
    private sealed record TypingPlan(Dictionary<char, Stroke> Characters, Dictionary<ushort, Stroke> Keys);
    private readonly record struct Stroke(uint Keycode, byte FirstModifier, byte SecondModifier);
    private readonly record struct Modifiers(uint Mask, byte First, byte Second);
}
