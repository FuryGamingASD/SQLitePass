using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SQLitePass.UI.Services;

/// <summary>Produces KeePass-compatible current-user DPAPI payloads at the UI boundary.</summary>
public static class WindowsPasswordEncryption
{
    private const uint CryptProtectUiForbidden = 0x1;
    private static readonly byte[] DomainSeparationTag = [0xA5, 0x74, 0x2E, 0xEC];

    public static Task<string?> EncryptAsync(string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) return Task.FromResult<string?>(null);
        if (password.Length == 0) return Task.FromResult<string?>(string.Empty);

        byte[] plain = Encoding.UTF8.GetBytes(password);
        IntPtr plainPointer = IntPtr.Zero;
        IntPtr entropyPointer = IntPtr.Zero;
        try
        {
            plainPointer = Marshal.AllocHGlobal(plain.Length);
            entropyPointer = Marshal.AllocHGlobal(DomainSeparationTag.Length);
            Marshal.Copy(plain, 0, plainPointer, plain.Length);
            Marshal.Copy(DomainSeparationTag, 0, entropyPointer, DomainSeparationTag.Length);
            var input = new DataBlob { Length = plain.Length, Data = plainPointer };
            var entropy = new DataBlob { Length = DomainSeparationTag.Length, Data = entropyPointer };
            if (!CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out DataBlob output))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[] encrypted = new byte[output.Length];
                Marshal.Copy(output.Data, encrypted, 0, encrypted.Length);
                try { return Task.FromResult<string?>(Convert.ToBase64String(encrypted)); }
                finally { CryptographicOperations.ZeroMemory(encrypted); }
            }
            finally { if (output.Data != IntPtr.Zero) LocalFree(output.Data); }
        }
        catch (CryptographicException) { return Task.FromResult<string?>(null); }
        catch (Win32Exception) { return Task.FromResult<string?>(null); }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (plainPointer != IntPtr.Zero) Marshal.FreeHGlobal(plainPointer);
            if (entropyPointer != IntPtr.Zero) Marshal.FreeHGlobal(entropyPointer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Length;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, string? description, ref DataBlob optionalEntropy,
        IntPtr reserved, IntPtr prompt, uint flags, out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}
