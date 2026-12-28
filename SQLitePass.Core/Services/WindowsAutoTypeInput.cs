using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace SQLitePass.Core.Services;

[SupportedOSPlatform("windows")]
public sealed class WindowsAutoTypeInput(bool allowActivation = true, IntPtr clipboardOwner = default) : IAutoTypeInput
{
    private static readonly int[] ModifierKeys = [0x10, 0x11, 0x12, 0x5B, 0x5C];
    private IntPtr _target;
    private HashSet<char> _modifiedCharacters = [];
    private IntPtr _keyboardLayout;

    public IntPtr ForegroundWindow => GetForegroundWindow();
    public uint ProcessId(IntPtr window) => GetWindowProcessId(window);

    public bool Activate(IntPtr window)
    {
        uint thread = GetWindowThreadProcessId(window, out _);
        _keyboardLayout = GetKeyboardLayout(thread);
        try
        {
            if (thread == 0 || _keyboardLayout == IntPtr.Zero || _modifiedCharacters.Any(c => VkKeyScanEx(c, _keyboardLayout) == -1))
                throw new AutoTypeLayoutException("The target keyboard layout cannot produce the modified Auto-Type sequence.");
        }
        finally { _modifiedCharacters.Clear(); }
        if (GetForegroundWindow() != window && (!allowActivation || !SetForegroundWindow(window))) return false;
        _target = window;
        return true;
    }

    public IntPtr ActivateWindowByTitle(string title)
    {
        IntPtr match = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || !string.Equals(WindowTitle(window), title, StringComparison.OrdinalIgnoreCase))
                return true;
            match = window;
            return false;
        }, IntPtr.Zero);
        return match != IntPtr.Zero && Activate(match) ? match : IntPtr.Zero;
    }

    public void Beep(int frequency, int durationMilliseconds)
    {
        if (!Beep((uint)frequency, (uint)durationMilliseconds))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Auto-Type beep could not be emitted.");
    }

    public void Prepare(IReadOnlyList<AutoTypeStep> steps)
    {
        _modifiedCharacters = steps.Where(step => step.GroupModifiers != AutoTypeModifiers.None)
            .SelectMany(step => step.Text).ToHashSet();
        foreach (AutoTypeStep step in steps.Where(step => step.FirstModifiers != AutoTypeModifiers.None && step.Text.Length != 0))
            _modifiedCharacters.Add(step.Text[0]);
    }

    public string WindowTitle(IntPtr window)
    {
        var title = new StringBuilder(1024);
        GetWindowText(window, title, title.Capacity);
        return title.ToString();
    }

    internal static uint GetWindowProcessId(IntPtr window) => GetWindowThreadProcessId(window, out var processId) == 0 ? 0 : processId;

    public void Character(char character) => Send(new KeyboardInput { ScanCode = character, Flags = 4 });
    public void Key(ushort key) => Send(new KeyboardInput
    {
        VirtualKey = key,
        Flags = IsExtendedVirtualKey(key) ? 1u : 0u
    });

    public void VirtualKey(ushort key, AutoTypeVirtualKeyFlags flags)
    {
        bool down = (flags & AutoTypeVirtualKeyFlags.KeyDown) != 0;
        bool up = (flags & AutoTypeVirtualKeyFlags.KeyUp) != 0;
        if (down && up) throw new ArgumentException("VKEY cannot press and release the same key at once.", nameof(flags));
        bool extended = (flags & AutoTypeVirtualKeyFlags.Extended) != 0;
        bool nonExtended = (flags & AutoTypeVirtualKeyFlags.NonExtended) != 0;
        if (extended && nonExtended) throw new ArgumentException("VKEY cannot be both extended and non-extended.", nameof(flags));
        uint keyFlags = extended || (!nonExtended && IsExtendedVirtualKey(key)) ? 1u : 0u;
        var keyboard = new KeyboardInput { VirtualKey = key, Flags = keyFlags };
        if (!down && !up) { Send(keyboard); return; }
        if (up) keyboard.Flags |= 2;
        SendSingle(keyboard);
    }

    public void ModifiedCharacter(char character, AutoTypeModifiers modifiers)
    {
        if (GetKeyboardLayout(GetWindowThreadProcessId(_target, out _)) != _keyboardLayout)
            throw new AutoTypeLayoutException("The target keyboard layout changed during Auto-Type.");
        short mapping = VkKeyScanEx(character, _keyboardLayout);
        if (mapping == -1) throw new AutoTypeLayoutException("The target keyboard layout cannot produce the modified character.");
        int state = (mapping >> 8) & 0xff;
        if ((state & ~7) != 0) throw new AutoTypeLayoutException("The target keyboard layout requires unsupported modifiers.");
        if ((state & 1) != 0) modifiers |= AutoTypeModifiers.Shift;
        if ((state & 2) != 0) modifiers |= AutoTypeModifiers.Control;
        if ((state & 4) != 0) modifiers |= AutoTypeModifiers.Alt;
        SendChord((ushort)(mapping & 0xff), modifiers);
    }

    public void ModifiedKey(ushort key, AutoTypeModifiers modifiers) => SendChord(key, modifiers);

    private void SendChord(ushort key, AutoTypeModifiers modifiers)
    {
        if (ModifierKeys.Any(code => (GetAsyncKeyState(code) & 0x8000) != 0) || _target == IntPtr.Zero || GetForegroundWindow() != _target)
            throw new OperationCanceledException("Auto-Type keyboard modifiers or focus changed.");
        List<KeyboardInput> held = [];
        if ((modifiers & AutoTypeModifiers.Control) != 0) held.Add(new() { VirtualKey = 0x11 });
        if ((modifiers & AutoTypeModifiers.Alt) != 0) held.Add(new() { VirtualKey = 0x12 });
        if ((modifiers & AutoTypeModifiers.Shift) != 0) held.Add(new() { VirtualKey = 0x10 });
        var main = new KeyboardInput { VirtualKey = key, Flags = IsExtendedVirtualKey(key) ? 1u : 0u };
        var events = held.Concat([main, Release(main)]).Concat(held.AsEnumerable().Reverse().Select(Release))
            .Select(k => new Input { Type = 1, Data = new InputUnion { Keyboard = k } }).ToArray();
        uint sent = SendInput((uint)events.Length, events, Marshal.SizeOf<Input>());
        if (sent != events.Length)
        {
            // Release every key that may have been pressed by a partial SendInput call.
            var releases = held.AsEnumerable().Reverse().Select(Release).Prepend(Release(main))
                .Select(k => new Input { Type = 1, Data = new InputUnion { Keyboard = k } }).ToArray();
            SendInput((uint)releases.Length, releases, Marshal.SizeOf<Input>());
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Auto-Type keyboard chord could not be sent.");
        }
        static KeyboardInput Release(KeyboardInput key) { key.Flags |= 2; return key; }
    }

    internal static bool IsExtendedVirtualKey(ushort key) => key is
        0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or // Page and arrow keys.
        0x2c or 0x2d or 0x2e or 0x5b or 0x5c or 0x5d or 0x6f or 0x90; // Print, navigation, system, keypad divide and NumLock.
    public IAutoTypeClipboardSession? BeginClipboardTransfer() => clipboardOwner == IntPtr.Zero || _target == IntPtr.Zero
        ? null : WindowsAutoTypeClipboardSession.TryCreate(clipboardOwner);

    public void PasteFromClipboard()
    {
        if (ModifierKeys.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0) || _target == IntPtr.Zero || GetForegroundWindow() != _target)
            throw new OperationCanceledException("Auto-Type keyboard modifiers or focus changed.");

        KeyboardInput[] keys =
        [
            new() { VirtualKey = 0x11 },
            new() { VirtualKey = 0x56 },
            new() { VirtualKey = 0x56, Flags = 2 },
            new() { VirtualKey = 0x11, Flags = 2 }
        ];
        Input[] events = keys.Select(key => new Input { Type = 1, Data = new InputUnion { Keyboard = key } }).ToArray();
        uint sent = SendInput((uint)events.Length, events, Marshal.SizeOf<Input>());
        if (sent != events.Length)
        {
            int error = Marshal.GetLastWin32Error();
            if (sent > 0)
            {
                Input[] releases =
                [
                    new() { Type = 1, Data = new InputUnion { Keyboard = new() { VirtualKey = 0x56, Flags = 2 } } },
                    new() { Type = 1, Data = new InputUnion { Keyboard = new() { VirtualKey = 0x11, Flags = 2 } } }
                ];
                SendInput((uint)releases.Length, releases, Marshal.SizeOf<Input>());
            }
            throw new Win32Exception(error, "Auto-Type clipboard paste could not be sent.");
        }
    }

    private void Send(KeyboardInput down)
    {
        if (ModifierKeys.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0) || _target == IntPtr.Zero || GetForegroundWindow() != _target)
            throw new OperationCanceledException("Auto-Type keyboard modifiers or focus changed.");

        var up = down;
        up.Flags |= 2;
        Input[] events =
        [
            new() { Type = 1, Data = new InputUnion { Keyboard = down } },
            new() { Type = 1, Data = new InputUnion { Keyboard = up } }
        ];
        if (SendInput(2, events, Marshal.SizeOf<Input>()) != 2)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Auto-Type keyboard input could not be sent.");
    }

    private void SendSingle(KeyboardInput keyboard)
    {
        if (ModifierKeys.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0) || _target == IntPtr.Zero || GetForegroundWindow() != _target)
            throw new OperationCanceledException("Auto-Type keyboard modifiers or focus changed.");
        Input[] events = [new() { Type = 1, Data = new InputUnion { Keyboard = keyboard } }];
        if (SendInput(1, events, Marshal.SizeOf<Input>()) != 1)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Auto-Type virtual-key input could not be sent.");
    }

    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint threadId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanEx(char character, IntPtr keyboardLayout);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool Beep(uint frequency, uint duration);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputUnion Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort VirtualKey, ScanCode; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
}
