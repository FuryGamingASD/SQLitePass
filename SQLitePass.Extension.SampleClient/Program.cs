using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using SQLitePass.Core.Services;

namespace SQLitePass.Extension.SampleClient;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--sandbox-probe")
            return await RunSandboxProbeAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length == 1 && args[0] == "--sandbox-crash")
        {
            Console.Error.WriteLine("Synthetic extension crash probe.");
            return 93;
        }
        int delayedExitMilliseconds = 0;
        if (args.Length == 2 && args[0] == "--sandbox-delay-after-ack" &&
            int.TryParse(args[1], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int requestedDelay) && requestedDelay is > 0 and <= 30_000)
            delayedExitMilliseconds = requestedDelay;
        else if (args.Length != 0) return 2;
        using var lifetime = new CancellationTokenSource(ExtensionApiRequest.MaximumAge);
        Stream input = Console.OpenStandardInput();
        Stream output = Console.OpenStandardOutput();
        byte[] request = ExtensionApiProtocol.CreateRequest(ExtensionApiOperations.CountActiveEntries);
        string requestId;
        try
        {
            ExtensionApiRequest parsed = ExtensionApiProtocol.ParseRequest(request);
            requestId = parsed.RequestId;
            await ExtensionApiProtocol.WriteFrameAsync(output, request, lifetime.Token).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(request); }

        byte[] response = await ExtensionApiProtocol.ReadFrameAsync(input, lifetime.Token).ConfigureAwait(false);
        ExtensionApiResult result;
        try
        {
            result = ExtensionApiProtocol.ParseResult(response, out string responseId);
            if (!string.Equals(requestId, responseId, StringComparison.Ordinal)) return 4;
        }
        finally { CryptographicOperations.ZeroMemory(response); }

        byte[] acknowledgement = ExtensionApiProtocol.CreateAcknowledgement(new ExtensionApiAcknowledgement(
            ExtensionApiRequest.CurrentProtocolVersion, requestId, result.Code, result.ActiveEntryCount));
        try { await ExtensionApiProtocol.WriteFrameAsync(output, acknowledgement, lifetime.Token).ConfigureAwait(false); }
        finally { CryptographicOperations.ZeroMemory(acknowledgement); }
        if (delayedExitMilliseconds > 0)
            await Task.Delay(delayedExitMilliseconds, lifetime.Token).ConfigureAwait(false);
        return result.IsAuthorized && result.ActiveEntryCount.HasValue ? 0 : 3;
    }

    private static async Task<int> RunSandboxProbeAsync(string markerPath, string parentPidText, string portText)
    {
        if (!int.TryParse(parentPidText, out int parentPid) || parentPid <= 0 ||
            !int.TryParse(portText, out int port) || port is < 1 or > 65_535) return 2;
        bool fileReadable;
        try { fileReadable = File.ReadAllText(markerPath) == "SQLitePass synthetic sandbox marker"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { fileReadable = false; }
        bool environmentVisible = Environment.GetEnvironmentVariable("SQLITEPASS_TEST_MARKER") == "synthetic-environment-marker";
        bool parentProcessVisible;
        if (OperatingSystem.IsLinux())
            parentProcessVisible = File.Exists($"/proc/{parentPid.ToString(System.Globalization.CultureInfo.InvariantCulture)}/cmdline");
        else
        {
            try
            {
                using Process parent = Process.GetProcessById(parentPid);
                parentProcessVisible = !parent.HasExited;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { parentProcessVisible = false; }
        }

        bool loopbackReachable;
        try
        {
            using var client = new TcpClient();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
            await client.ConnectAsync("127.0.0.1", port, timeout.Token).ConfigureAwait(false);
            loopbackReachable = client.Connected;
        }
        catch (Exception error) when (error is SocketException or OperationCanceledException or InvalidOperationException)
        { loopbackReachable = false; }

        Console.Out.Write(JsonSerializer.Serialize(new
        {
            fileReadable,
            environmentVisible,
            parentProcessVisible,
            loopbackReachable,
            processNamespaceIsolated = OperatingSystem.IsLinux() && !parentProcessVisible
        }));
        await Console.Out.FlushAsync().ConfigureAwait(false);
        return 0;
    }
}
