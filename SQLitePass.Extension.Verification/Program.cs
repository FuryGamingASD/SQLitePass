using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Extension.Verification;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--timeouts" && File.Exists(args[1]))
        {
            try
            {
                await VerifyWindowsTimeoutsAsync(args[1]);
                Console.WriteLine("extension-timeouts=pass");
                return 0;
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or InvalidDataException or
                TimeoutException or System.ComponentModel.Win32Exception)
            {
                Console.Error.WriteLine($"Extension timeout verification failed ({error.GetType().Name}): {error.Message}");
                return 1;
            }
        }
        if (args.Length != 1 || !File.Exists(args[0]))
        {
            Console.Error.WriteLine("Pass a published single-file sample client executable.");
            return 2;
        }

        string workDirectory = Path.Combine(Path.GetTempPath(), "SQLitePass-extension-verification-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDirectory);
        string vaultPath = Path.Combine(workDirectory, "synthetic-vault.kpd");
        string markerPath = Path.Combine(workDirectory, "synthetic-vault-marker.txt");
        try
        {
            await VerifySandboxRestrictionsAsync(args[0], markerPath, workDirectory);
            await VerifyChangedPackageIsRejectedAsync(args[0], workDirectory);
            await VerifyCrashCleanupAsync(args[0]);
            await VerifyWindowsTimeoutsAsync(args[0]);
            await VerifyAuthorizedAndDeniedProtocolAsync(args[0], vaultPath);
            Console.WriteLine("extension-api=pass sandbox=pass identity-change=pass crash-cleanup=pass timeout=pass authorized=pass denied=pass");
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or InvalidDataException or
            JsonException or CryptographicException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"Extension sandbox verification failed ({error.GetType().Name}): {error.Message}");
            return 1;
        }
        finally
        {
            try { if (Directory.Exists(workDirectory)) Directory.Delete(workDirectory, recursive: true); }
            catch (IOException) { }
        }
    }

    private static async Task VerifyWindowsTimeoutsAsync(string samplePath)
    {
        if (!OperatingSystem.IsWindows()) return;
        ExtensionClientIdentity identity = await ExtensionSandboxClient.IdentifyAsync(samplePath);
        await VerifyDelayedExitTimeoutAsync(samplePath, identity,
            new ExtensionApiResult(ExtensionApiResultCode.Authorized, 1), expectedExitCode: 0);
        await VerifyDelayedExitTimeoutAsync(samplePath, identity,
            new ExtensionApiResult(ExtensionApiResultCode.ClientNotInstalled), expectedExitCode: 3);
    }

    private static async Task VerifyDelayedExitTimeoutAsync(string samplePath, ExtensionClientIdentity identity,
        ExtensionApiResult result, int expectedExitCode)
    {
        await using var child = await ExtensionSandboxClient.StartAsync(samplePath, identity,
            ["--sandbox-delay-after-ack", "9000"]);
        string stagedDirectory = child.WorkingDirectory;
        using var protocolTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        byte[] requestFrame = await ExtensionApiProtocol.ReadFrameAsync(child.Output, protocolTimeout.Token).ConfigureAwait(false);
        string requestId;
        try
        {
            ExtensionApiRequest request = ExtensionApiProtocol.ParseRequest(requestFrame);
            if (request.Operation != ExtensionApiOperations.CountActiveEntries)
                throw new InvalidDataException("The delayed client sent an unexpected request.");
            requestId = request.RequestId;
        }
        finally { CryptographicOperations.ZeroMemory(requestFrame); }

        byte[] response = ExtensionApiProtocol.CreateResult(requestId, result);
        try { await ExtensionApiProtocol.WriteFrameAsync(child.Input, response, protocolTimeout.Token).ConfigureAwait(false); }
        finally { CryptographicOperations.ZeroMemory(response); }
        byte[] acknowledgementFrame = await ExtensionApiProtocol.ReadFrameAsync(child.Output, protocolTimeout.Token).ConfigureAwait(false);
        try
        {
            ExtensionApiAcknowledgement acknowledgement = ExtensionApiProtocol.ParseAcknowledgement(acknowledgementFrame);
            if (acknowledgement.RequestId != requestId || acknowledgement.ResultCode != result.Code ||
                acknowledgement.ActiveEntryCount != result.ActiveEntryCount)
                throw new InvalidDataException("The delayed client acknowledgement did not match the test result.");
        }
        finally { CryptographicOperations.ZeroMemory(acknowledgementFrame); }

        using var exitTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            int exitCode = await child.WaitForExitAsync(exitTimeout.Token)
                .WaitAsync(TimeSpan.FromSeconds(6.5)).ConfigureAwait(false);
            if (exitCode == expectedExitCode)
                throw new InvalidDataException("The delayed extension exited before the five-second host deadline.");
            throw new InvalidDataException("The delayed extension returned an unexpected process status.");
        }
        catch (OperationCanceledException) when (exitTimeout.IsCancellationRequested) { }
        catch (TimeoutException)
        { throw new InvalidDataException("A delayed Windows extension ignored the five-second host deadline."); }

        if (elapsed.Elapsed > TimeSpan.FromSeconds(6.5))
            throw new InvalidDataException("The delayed Windows extension exceeded the bounded cancellation grace period.");
        await child.DisposeAsync().ConfigureAwait(false);
        if (Directory.Exists(stagedDirectory))
            throw new InvalidDataException("The staged extension files remained after timeout cleanup.");
    }

    private static async Task VerifyChangedPackageIsRejectedAsync(string samplePath, string workDirectory)
    {
        ExtensionClientIdentity installedIdentity = await ExtensionSandboxClient.IdentifyAsync(samplePath);
        string changedPackagePath = Path.Combine(workDirectory, OperatingSystem.IsWindows()
            ? "changed-client.exe" : "changed-client");
        File.Copy(samplePath, changedPackagePath);
        await using (var changed = new FileStream(changedPackagePath, FileMode.Append, FileAccess.Write, FileShare.None))
            await changed.WriteAsync("synthetic identity change"u8.ToArray());
        try
        {
            await using ExtensionSandboxClient unexpected = await ExtensionSandboxClient.StartAsync(
                changedPackagePath, installedIdentity);
            throw new InvalidDataException("A modified extension package was launched after consent.");
        }
        catch (ExtensionSandboxUnavailableException)
        {
            if (!File.Exists(changedPackagePath)) throw new InvalidDataException("The synthetic changed package disappeared unexpectedly.");
        }
    }

    private static async Task VerifyCrashCleanupAsync(string samplePath)
    {
        ExtensionClientIdentity identity = await ExtensionSandboxClient.IdentifyAsync(samplePath);
        await using var child = await ExtensionSandboxClient.StartAsync(samplePath, identity, ["--sandbox-crash"]);
        string stagedDirectory = child.WorkingDirectory;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int exitCode = await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        if (exitCode != 93) throw new InvalidDataException("The synthetic client crash was not observed.");
        await child.DisposeAsync().ConfigureAwait(false);
        if (Directory.Exists(stagedDirectory))
            throw new InvalidDataException("The staged extension files remained after a client crash.");
    }

    private static async Task VerifySandboxRestrictionsAsync(string samplePath, string markerPath, string workDirectory)
    {
        await File.WriteAllTextAsync(markerPath, "SQLitePass synthetic sandbox marker");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Environment.SetEnvironmentVariable("SQLITEPASS_TEST_MARKER", "synthetic-environment-marker");
        try
        {
            ExtensionClientIdentity identity = await ExtensionSandboxClient.IdentifyAsync(samplePath);
            await using var child = await ExtensionSandboxClient.StartAsync(samplePath, identity,
                ["--sandbox-probe", markerPath, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    port.ToString(System.Globalization.CultureInfo.InvariantCulture)], captureSyntheticDiagnostics: true);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var reader = new StreamReader(child.Output, leaveOpen: true);
            Task<string?> outputTask = reader.ReadLineAsync(timeout.Token).AsTask();
            string? reportText = await outputTask.ConfigureAwait(false);
            if (reportText == null)
            {
                int missingReportExitCode = await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                string diagnostic = child.StandardErrorDiagnostic is { Length: > 0 } value ? $" stderr: {value}" : string.Empty;
                throw new InvalidDataException($"The sandbox probe returned no report (exit {missingReportExitCode}).{diagnostic}");
            }
            int exitCode = await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (exitCode != 0) throw new InvalidDataException("The sandbox probe failed.");
            using JsonDocument report = JsonDocument.Parse(reportText);
            JsonElement root = report.RootElement;
            bool fileReadable = root.GetProperty("fileReadable").GetBoolean();
            bool environmentVisible = root.GetProperty("environmentVisible").GetBoolean();
            bool parentProcessVisible = root.GetProperty("parentProcessVisible").GetBoolean();
            bool loopbackReachable = root.GetProperty("loopbackReachable").GetBoolean();
            bool processNamespaceIsolated = root.GetProperty("processNamespaceIsolated").GetBoolean();
            if (fileReadable || environmentVisible || parentProcessVisible || loopbackReachable ||
                OperatingSystem.IsLinux() && !processNamespaceIsolated)
                throw new InvalidDataException("The operating-system sandbox did not deny a prohibited resource.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("SQLITEPASS_TEST_MARKER", null);
            listener.Stop();
        }
    }

    private static async Task VerifyAuthorizedAndDeniedProtocolAsync(string samplePath, string vaultPath)
    {
        using var master = new MasterKey("synthetic-extension-verification-key");
        var settings = new AppSettings { EnableDualFileBackup = false };
        VaultSession session = await VaultSession.CreateAsync(vaultPath, master, settings, "General", "Recycle Bin",
            kdfParameters: new KdfParameters(1, 8192, 1));
        try
        {
            var entry = new PwEntry
            {
                GroupId = session.Metadata.RootGroupId ?? throw new InvalidDataException("The synthetic root group is missing."),
                Title = "Synthetic extension verification entry", Password = "synthetic-private-value"
            };
            await session.Storage.SaveEntryAsync(entry, session.Crypto);
            entry.ClearSecrets();
            ExtensionClientIdentity identity = await ExtensionSandboxClient.IdentifyAsync(samplePath);

            using var approved = new ExtensionApiBroker(session.Storage, session.Crypto, [identity]);
            ExtensionApiResult approvedResult = await RunClientRequestAsync(samplePath, identity, approved, session,
                locallyConsented: true);
            if (approvedResult.Code != ExtensionApiResultCode.Authorized || approvedResult.ActiveEntryCount != 1)
                throw new InvalidDataException("The authorized extension did not receive the minimum aggregate result.");

            using var denied = new ExtensionApiBroker(session.Storage, session.Crypto);
            ExtensionApiResult deniedResult = await RunClientRequestAsync(samplePath, identity, denied, session,
                locallyConsented: true);
            if (deniedResult.Code != ExtensionApiResultCode.ClientNotInstalled || deniedResult.ActiveEntryCount.HasValue)
                throw new InvalidDataException("An uninstalled extension received authorization data.");
        }
        finally
        {
            await session.DisposeAsync();
            session.Crypto.Dispose();
        }
    }

    private static async Task<ExtensionApiResult> RunClientRequestAsync(string samplePath,
        ExtensionClientIdentity identity, ExtensionApiBroker broker, VaultSession session,
        bool locallyConsented)
    {
        await using var child = await ExtensionSandboxClient.StartAsync(samplePath, identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        byte[] requestFrame = await ExtensionApiProtocol.ReadFrameAsync(child.Output, timeout.Token).ConfigureAwait(false);
        ExtensionApiResult result;
        string requestId;
        try
        {
            ExtensionApiRequest request = ExtensionApiProtocol.ParseRequest(requestFrame);
            requestId = request.RequestId;
            if (request.Operation != ExtensionApiOperations.CountActiveEntries)
                throw new InvalidDataException("The sample client requested an unsupported operation.");
            ExtensionApiStartResult start = broker.Begin(request, identity, session.Storage, session.Crypto);
            result = start.Ticket == null
                ? new ExtensionApiResult(start.Code)
                : await broker.CompleteAsync(start.Ticket, locallyConsented, session.Storage, session.Crypto, timeout.Token)
                    .ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(requestFrame); }

        byte[] response = ExtensionApiProtocol.CreateResult(requestId, result);
        try { await ExtensionApiProtocol.WriteFrameAsync(child.Input, response, timeout.Token).ConfigureAwait(false); }
        finally { CryptographicOperations.ZeroMemory(response); }

        byte[] acknowledgementFrame = await ExtensionApiProtocol.ReadFrameAsync(child.Output, timeout.Token).ConfigureAwait(false);
        try
        {
            ExtensionApiAcknowledgement acknowledgement = ExtensionApiProtocol.ParseAcknowledgement(acknowledgementFrame);
            if (acknowledgement.ProtocolVersion != ExtensionApiRequest.CurrentProtocolVersion ||
                acknowledgement.ResultCode != result.Code || acknowledgement.ActiveEntryCount != result.ActiveEntryCount)
                throw new InvalidDataException("The sample extension acknowledgement does not match the authorized result.");
        }
        finally { CryptographicOperations.ZeroMemory(acknowledgementFrame); }
        int exitCode = await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        int expectedExitCode = result.IsAuthorized ? 0 : 3;
        if (exitCode != expectedExitCode) throw new InvalidDataException("The sample extension returned an unexpected process status.");
        return result;
    }
}
