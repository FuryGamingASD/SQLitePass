using System.Runtime.CompilerServices;
using SQLitePass.Core.Services;

namespace SQLitePass.TestHost;

internal static class LoggerProbe
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void WriteSyntheticMessages()
    {
        AppLogger.Configure(true);
        AppLogger.LogInfo("Unit test log info entry");
        AppLogger.LogWarning("Unit test warning");
        AppLogger.LogError("Unit test error", new InvalidOperationException("Test exception"));
    }
}
