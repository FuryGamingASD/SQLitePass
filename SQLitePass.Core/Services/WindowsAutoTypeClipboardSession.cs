using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SQLitePass.Core.Services;

internal sealed class WindowsAutoTypeClipboardSession : IAutoTypeClipboardSession
{
    private const uint MoveableMemory = 0x0002;
    private const uint UnicodeText = 13;
    private const uint AnsiText = 1;
    private const uint OemText = 7;
    private const uint Locale = 16;
    private const int MaximumClipboardBytes = 16 * 1024 * 1024;
    private const int MaximumTransferCharacters = 1024 * 1024;
    private const int ClipboardOpenAttempts = 8;
    private const int ClipboardRetryMilliseconds = 15;
    private readonly IntPtr _ownerWindow;
    private readonly uint _excludeFromMonitoring;
    private readonly uint _excludeFromHistory;
    private readonly uint _excludeFromCloud;
    private readonly uint _leaseFormat;
    private readonly byte[] _leaseId = Guid.NewGuid().ToByteArray();
    private readonly List<ClipboardValue> _original = [];
    private IntPtr _initialOwner;
    private bool _hasMutation;
    private bool _disposed;

    private WindowsAutoTypeClipboardSession(IntPtr ownerWindow)
    {
        _ownerWindow = ownerWindow;
        _excludeFromMonitoring = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
        _excludeFromHistory = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
        _excludeFromCloud = RegisterClipboardFormatW("CanUploadToCloudClipboard");
        _leaseFormat = RegisterClipboardFormatW("SQLitePass.AutoTypeTransferLease");
    }

    internal static WindowsAutoTypeClipboardSession? TryCreate(IntPtr ownerWindow)
    {
        if (!OperatingSystem.IsWindows() || ownerWindow == IntPtr.Zero) return null;
        var session = new WindowsAutoTypeClipboardSession(ownerWindow);
        if (session._excludeFromMonitoring == 0 || session._excludeFromHistory == 0 ||
            session._excludeFromCloud == 0 || session._leaseFormat == 0 || !OpenClipboard(ownerWindow))
        {
            session.Dispose();
            return null;
        }

        bool captured;
        try { captured = session.CaptureOriginal(); }
        finally { CloseClipboard(); }
        if (captured) return session;
        session.Dispose();
        return null;
    }

    public bool TrySetText(ReadOnlySpan<char> text)
    {
        if (_disposed || text.Length is < 2 or > MaximumTransferCharacters || text.Contains('\0')) return false;
        byte[] bytes;
        try
        {
            bytes = new byte[checked((text.Length + 1) * sizeof(char))];
            new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true).GetBytes(text, bytes);
        }
        catch (Exception error) when (error is EncoderFallbackException or OverflowException) { return false; }

        try
        {
            if (!OpenClipboard(_ownerWindow)) return false;
            try
            {
                if (!CanReplaceCurrentClipboard()) return false;
                if (!EmptyClipboard()) return false;
                _hasMutation = true;
                if (SetPrivacyAndLease() && SetBytes(UnicodeText, bytes)) return true;
                RestoreOriginalWhileOpen();
                throw new Win32Exception(Marshal.GetLastWin32Error(), "The temporary Auto-Type clipboard data could not be installed.");
            }
            finally { CloseClipboard(); }
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void ClearTransient()
    {
        if (_disposed || !_hasMutation) return;
        if (!TryOpenClipboardWithRetry())
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The temporary Auto-Type clipboard data could not be opened for clearing.");
        try
        {
            if (!MatchesLease()) return;
            if (!EmptyClipboard()) throw new Win32Exception(Marshal.GetLastWin32Error(), "The temporary Auto-Type clipboard data could not be cleared.");
            _hasMutation = true;
            if (!SetPrivacyAndLease())
            {
                RestoreOriginalWhileOpen();
                throw new Win32Exception(Marshal.GetLastWin32Error(), "The temporary Auto-Type clipboard lease could not be retained.");
            }
        }
        finally { CloseClipboard(); }
    }

    public bool IsCurrentTransfer()
    {
        if (_disposed || !_hasMutation || !TryOpenClipboardWithRetry()) return false;
        try { return MatchesLease(); }
        finally { CloseClipboard(); }
    }

    private bool CaptureOriginal()
    {
        _initialOwner = GetClipboardOwner();
        uint format = 0;
        SetLastError(0);
        format = EnumClipboardFormats(format);
        while (format != 0)
        {
            // Windows can synthesize OEM text and its locale when enumerating plain text.
            if (!IsSupportedTextFormat(format)) return false;
            IntPtr handle = GetClipboardData(format);
            if (handle == IntPtr.Zero) return false;
            nuint size = GlobalSize(handle);
            if (size is 0 or > MaximumClipboardBytes) return false;
            var bytes = new byte[checked((int)size)];
            IntPtr memory = GlobalLock(handle);
            if (memory == IntPtr.Zero) return false;
            try { Marshal.Copy(memory, bytes, 0, bytes.Length); }
            finally { GlobalUnlock(handle); }
            _original.Add(new ClipboardValue(format, bytes));
            SetLastError(0);
            format = EnumClipboardFormats(format);
        }
        return Marshal.GetLastWin32Error() == 0;
    }

    internal static bool IsSupportedTextFormat(uint format) => format is AnsiText or UnicodeText or OemText or Locale;

    private bool CanReplaceCurrentClipboard()
    {
        if (_hasMutation) return MatchesLease();
        if (GetClipboardOwner() != _initialOwner) return false;
        uint current = 0;
        int index = 0;
        SetLastError(0);
        current = EnumClipboardFormats(current);
        while (current != 0)
        {
            if (index >= _original.Count || _original[index].Format != current) return false;
            IntPtr handle = GetClipboardData(current);
            if (handle == IntPtr.Zero) return false;
            nuint size = GlobalSize(handle);
            ClipboardValue saved = _original[index++];
            if (size != (nuint)saved.Bytes.Length) return false;
            IntPtr memory = GlobalLock(handle);
            if (memory == IntPtr.Zero) return false;
            try
            {
                for (int offset = 0; offset < saved.Bytes.Length; offset++)
                    if (Marshal.ReadByte(memory, offset) != saved.Bytes[offset]) return false;
            }
            finally { GlobalUnlock(handle); }
            SetLastError(0);
            current = EnumClipboardFormats(current);
        }
        return Marshal.GetLastWin32Error() == 0 && index == _original.Count;
    }

    private bool SetPrivacyAndLease() =>
        SetBytes(_excludeFromMonitoring, [1]) &&
        SetBytes(_excludeFromHistory, [0, 0, 0, 0]) &&
        SetBytes(_excludeFromCloud, [0, 0, 0, 0]) &&
        SetBytes(_leaseFormat, _leaseId);

    private bool TryOpenClipboardWithRetry()
    {
        for (int attempt = 0; attempt < ClipboardOpenAttempts; attempt++)
        {
            if (OpenClipboard(_ownerWindow)) return true;
            if (attempt + 1 < ClipboardOpenAttempts) Thread.Sleep(ClipboardRetryMilliseconds);
        }
        return false;
    }

    private bool MatchesLease()
    {
        if (GetClipboardOwner() != _ownerWindow) return false;
        IntPtr handle = GetClipboardData(_leaseFormat);
        if (handle == IntPtr.Zero || GlobalSize(handle) < (nuint)_leaseId.Length) return false;
        IntPtr memory = GlobalLock(handle);
        if (memory == IntPtr.Zero) return false;
        try
        {
            for (int index = 0; index < _leaseId.Length; index++)
                if (Marshal.ReadByte(memory, index) != _leaseId[index]) return false;
            return true;
        }
        finally { GlobalUnlock(handle); }
    }

    private void RestoreOriginalWhileOpen()
    {
        if (!EmptyClipboard()) throw new Win32Exception(Marshal.GetLastWin32Error(), "The previous clipboard contents could not be restored.");
        foreach (ClipboardValue value in _original)
            if (!SetBytes(value.Format, value.Bytes))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "The previous clipboard contents could not be restored.");
        _hasMutation = false;
    }

    private static bool SetBytes(uint format, byte[] bytes)
    {
        IntPtr buffer = GlobalAlloc(MoveableMemory, (nuint)bytes.Length);
        if (buffer == IntPtr.Zero) return false;
        try
        {
            IntPtr memory = GlobalLock(buffer);
            if (memory == IntPtr.Zero) return false;
            try { Marshal.Copy(bytes, 0, memory, bytes.Length); }
            finally { GlobalUnlock(buffer); }
            if (SetClipboardData(format, buffer) == IntPtr.Zero) return false;
            buffer = IntPtr.Zero;
            return true;
        }
        finally { if (buffer != IntPtr.Zero) GlobalFree(buffer); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_hasMutation && TryOpenClipboardWithRetry())
        {
            try
            {
                if (MatchesLease())
                {
                    try { RestoreOriginalWhileOpen(); }
                    catch { /* Do not replace an error from Auto-Type cleanup with a second failure. */ }
                }
            }
            finally { CloseClipboard(); }
        }
        foreach (ClipboardValue value in _original) CryptographicOperations.ZeroMemory(value.Bytes);
        _original.Clear();
        CryptographicOperations.ZeroMemory(_leaseId);
    }

    private sealed record ClipboardValue(uint Format, byte[] Bytes);

    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint format, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern uint RegisterClipboardFormatW(string format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr handle);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern void SetLastError(uint errorCode);
}
