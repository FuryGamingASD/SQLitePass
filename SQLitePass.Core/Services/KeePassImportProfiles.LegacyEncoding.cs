using System.Runtime.InteropServices;
using System.Text;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    // KeePass 2.x legacy KDB and Password Prompter use the Windows system ANSI code page.
    [DllImport("kernel32.dll")]
    private static extern uint GetACP();

    private static Encoding LegacyWindowsEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        int codePage = OperatingSystem.IsWindows() ? checked((int)GetACP()) : 1252;
        return Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }
}
