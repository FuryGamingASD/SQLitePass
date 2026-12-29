using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class CliProcessTests
{
    private const string Credential = "synthetic-cli-master-credential";
    private const string RecordSecret = "synthetic-cli-private-record-value";
    private const string RecordTitle = "synthetic-cli-private-record-title";

    private sealed class CliVault : IAsyncDisposable
    {
        private readonly string _directory;

        private CliVault(string directory)
        {
            _directory = directory;
            Path = System.IO.Path.Combine(directory, "synthetic.kpd");
        }

        internal string Path { get; }
        internal string KeyFilePath => System.IO.Path.Combine(_directory, "synthetic.key");

        internal static async Task<CliVault> CreateAsync(bool withEntry = true, bool withKeyFile = false, bool keyFileOnly = false)
        {
            var vault = new CliVault(Directory.CreateTempSubdirectory("SQLitePass-cli-vault-").FullName);
            try
            {
                MasterKey master;
                if (withKeyFile)
                {
                    byte[] keyBytes = Encoding.UTF8.GetBytes("synthetic-cli-key-file");
                    try { File.WriteAllBytes(vault.KeyFilePath, keyBytes); }
                    finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(keyBytes); }
                    master = MasterKey.FromFile(keyFileOnly ? string.Empty : Credential, vault.KeyFilePath);
                }
                else master = new MasterKey(Credential);

                using (master)
                {
                    VaultSession session = await VaultSession.CreateAsync(vault.Path, master,
                        new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin",
                        kdfParameters: new KdfParameters(1, 8192, 1));
                    try
                    {
                        if (withEntry)
                        {
                            var entry = new PwEntry
                            {
                                GroupId = session.Metadata.RootGroupId ?? throw new InvalidDataException("Synthetic root group is missing."),
                                Title = RecordTitle,
                                Password = RecordSecret
                            };
                            await session.Storage.SaveEntryAsync(entry, session.Crypto);
                            entry.ClearSecrets();
                        }
                    }
                    finally
                    {
                        await session.DisposeAsync();
                        session.Crypto.Dispose();
                    }
                }
                return vault;
            }
            catch
            {
                await vault.DisposeAsync();
                throw;
            }
        }

        public ValueTask DisposeAsync()
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
                    break;
                }
                catch (IOException) when (attempt < 19) { Thread.Sleep(50); }
                catch (UnauthorizedAccessException) when (attempt < 19) { Thread.Sleep(50); }
            }
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task HelpAndVersionAreStableAndDoNotNeedVaultAuthentication()
    {
        CliResult help = await RunCliAsync(["--help"]);
        Assert.Equal(0, help.ExitCode);
        Assert.Contains("vault summary", help.StandardOutput);
        Assert.Contains("--credential-stdin", help.StandardOutput);

        CliResult version = await RunCliAsync(["--version"]);
        Assert.Equal(0, version.ExitCode);
        using JsonDocument document = JsonDocument.Parse(version.StandardOutput);
        Assert.Equal("1.3.1", document.RootElement.GetProperty("version").GetString());
    }

    [Fact]
    public async Task ExplicitAuthenticatedSummaryReturnsOnlyAggregateDataAndCanBeReopened()
    {
        await using CliVault vault = await CliVault.CreateAsync();
        string[] args = ["vault", "summary", "--file", vault.Path, "--credential-stdin"];

        for (int run = 0; run < 2; run++)
        {
            CliResult result = await RunCliAsync(args, Credential + "\n");
            Assert.Equal(0, result.ExitCode);
            using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
            Assert.Equal(1, document.RootElement.GetProperty("activeEntryCount").GetInt32());
            Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.DoesNotContain(RecordTitle, result.StandardOutput, StringComparison.Ordinal);
            Assert.DoesNotContain(RecordSecret, result.StandardOutput, StringComparison.Ordinal);
            Assert.DoesNotContain(Credential, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
            Assert.DoesNotContain("StackTrace", result.StandardError, StringComparison.OrdinalIgnoreCase);
            AssertDirectoryDoesNotContainMarker(System.IO.Path.GetDirectoryName(vault.Path)!, Credential);
            AssertDirectoryDoesNotContainMarker(System.IO.Path.GetDirectoryName(vault.Path)!, RecordSecret);
        }
    }

    [Fact]
    public async Task KeyFileVaultUsesTheDedicatedPasswordChannel()
    {
        await using CliVault vault = await CliVault.CreateAsync(withKeyFile: true);
        CliResult result = await RunCliAsync(["vault", "summary", "--file", vault.Path,
            "--key-file", vault.KeyFilePath, "--credential-stdin"], Credential + "\n");

        Assert.Equal(0, result.ExitCode);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        Assert.Equal(1, document.RootElement.GetProperty("activeEntryCount").GetInt32());
    }

    [Fact]
    public async Task KeyFileOnlyVaultAcceptsAnEmptyDedicatedPasswordLine()
    {
        await using CliVault vault = await CliVault.CreateAsync(withKeyFile: true, keyFileOnly: true);
        CliResult result = await RunCliAsync(["vault", "summary", "--file", vault.Path,
            "--key-file", vault.KeyFilePath, "--credential-stdin"], "\n");

        Assert.Equal(0, result.ExitCode);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        Assert.Equal(1, document.RootElement.GetProperty("activeEntryCount").GetInt32());
    }

    [Fact]
    public async Task WrongCredentialHasAStableRedactedFailure()
    {
        await using CliVault vault = await CliVault.CreateAsync();
        const string wrongCredential = "synthetic-cli-wrong-secret-marker";
        CliResult result = await RunCliAsync(["vault", "summary", "--file", vault.Path, "--credential-stdin"], wrongCredential + "\n");

        Assert.Equal(4, result.ExitCode);
        Assert.Contains("authentication_failed", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(wrongCredential, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(vault.Path, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FileSelectionAndCredentialInputAreRequiredAndCredentialOptionsAreRejected()
    {
        CliResult missingFile = await RunCliAsync(["vault", "summary", "--credential-stdin"], Credential + "\n");
        Assert.Equal(2, missingFile.ExitCode);
        Assert.Contains("usage_error", missingFile.StandardError, StringComparison.Ordinal);

        const string argumentSecret = "synthetic-cli-argument-secret-marker";
        CliResult passwordArgument = await RunCliAsync(["vault", "summary", "--file", "missing.kpd", "--password", argumentSecret]);
        Assert.Equal(2, passwordArgument.ExitCode);
        Assert.DoesNotContain(argumentSecret, passwordArgument.StandardOutput + passwordArgument.StandardError, StringComparison.Ordinal);

        await using CliVault vault = await CliVault.CreateAsync();
        CliResult noOptIn = await RunCliAsync(["vault", "summary", "--file", vault.Path], Credential + "\n");
        Assert.Equal(3, noOptIn.ExitCode);
        Assert.Contains("credential_input_required", noOptIn.StandardError, StringComparison.Ordinal);

        CliResult closedPipe = await RunCliAsync(["vault", "summary", "--file", vault.Path, "--credential-stdin"]);
        Assert.Equal(3, closedPipe.ExitCode);
        Assert.Contains("credential_input_required", closedPipe.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AlreadyLeasedVaultIsDeniedWithoutReusingTheDesktopSession()
    {
        await using CliVault vault = await CliVault.CreateAsync();
        using VaultFileSessionLease lease = VaultFileSessionLease.Acquire(vault.Path);
        CliResult result = await RunCliAsync(["vault", "summary", "--file", vault.Path, "--credential-stdin"], Credential + "\n");

        Assert.Equal(5, result.ExitCode);
        Assert.Contains("vault_unavailable", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidVaultIsRejectedWithRedactedIntegrityStatus()
    {
        using var directory = new TemporaryCliDirectory();
        string path = System.IO.Path.Combine(directory.Path, "invalid.kpd");
        await File.WriteAllTextAsync(path, "synthetic invalid database bytes");

        CliResult result = await RunCliAsync(["vault", "summary", "--file", path, "--credential-stdin"], Credential + "\n");

        Assert.Equal(6, result.ExitCode);
        Assert.Contains("vault_invalid", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(path, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TimeoutCancelsAuthenticationAndReturnsAStableCode()
    {
        await using CliVault vault = await CliVault.CreateAsync();
        CliResult result = await RunCliAsync(["vault", "summary", "--file", vault.Path,
            "--credential-stdin", "--timeout-ms", "1"], Credential + "\n");

        Assert.Equal(7, result.ExitCode);
        Assert.Contains("operation_timed_out", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidAdministrativePolicyFailsClosedForCli()
    {
        var invalid = new MachinePolicyState(true, null, "synthetic invalid policy");
        int exitCode = await SQLitePass.Cli.Program.RunAsync(
            ["vault", "summary", "--file", "missing-policy-test.kpd", "--credential-stdin"],
            CancellationToken.None, invalid);

        Assert.Equal(10, exitCode);
    }

    [Theory]
    [MemberData(nameof(PoliciesThatAllowTheCli))]
    public async Task AbsentOrValidAdministrativePolicyAllowsNormalCliValidation(MachinePolicyState policy)
    {
        int exitCode = await SQLitePass.Cli.Program.RunAsync(
            ["vault", "summary", "--file", "missing-policy-test.kpd", "--credential-stdin"],
            CancellationToken.None, policy);

        Assert.Equal(5, exitCode);
    }

    public static IEnumerable<object[]> PoliciesThatAllowTheCli =>
    [
        [MachinePolicyState.Unmanaged],
        [new MachinePolicyState(true, new MachinePolicyOptions { DisableExport = true }, null)]
    ];

    [Fact]
    public async Task TimeoutCoversAnIdleRedirectedCredentialPipe()
    {
        using var directory = new TemporaryCliDirectory();
        string vaultPath = System.IO.Path.Combine(directory.Path, "synthetic-placeholder.kpd");
        await File.WriteAllTextAsync(vaultPath, "synthetic placeholder until credential authentication");
        string cliExecutable = System.IO.Path.Combine(AppContext.BaseDirectory,
            OperatingSystem.IsWindows() ? "SQLitePass.Cli.exe" : "SQLitePass.Cli");
        var startInfo = new ProcessStartInfo(cliExecutable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        };
        foreach (string argument in new[] { "vault", "summary", "--file", vaultPath,
                     "--credential-stdin", "--timeout-ms", "100" })
            startInfo.ArgumentList.Add(argument);

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the CLI test process.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try { await process.WaitForExitAsync(bound.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("The CLI ignored --timeout-ms while waiting for redirected credentials.");
        }

        Assert.Equal(7, process.ExitCode);
        Assert.Contains("operation_timed_out", await stderr, StringComparison.Ordinal);
        Assert.Empty(await stdout);
    }

    [Fact]
    public async Task OversizedCredentialIsRejectedWithoutEcho()
    {
        await using CliVault vault = await CliVault.CreateAsync();
        string oversizedCredential = new string('x', 4097) + "synthetic-cli-overflow-marker";
        CliResult result = await RunCliAsync(["vault", "summary", "--file", vault.Path, "--credential-stdin"], oversizedCredential);

        Assert.Equal(3, result.ExitCode);
        Assert.DoesNotContain(oversizedCredential, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-cli-overflow-marker", result.StandardOutput + result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ControlCSignalCancelsRedirectedCredentialWaitOnLinux()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var directory = new TemporaryCliDirectory();
        string path = System.IO.Path.Combine(directory.Path, "synthetic.kpd");
        await File.WriteAllTextAsync(path, "synthetic placeholder until credential authentication");
        string cliExecutable = System.IO.Path.Combine(AppContext.BaseDirectory, "SQLitePass.Cli");
        var startInfo = new ProcessStartInfo(cliExecutable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        };
        startInfo.ArgumentList.Add("vault");
        startInfo.ArgumentList.Add("summary");
        startInfo.ArgumentList.Add("--file");
        startInfo.ArgumentList.Add(path);
        startInfo.ArgumentList.Add("--credential-stdin");

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the CLI test process.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        // Let the self-contained apphost finish startup and install its POSIX signal registration.
        await Task.Delay(2_000);
        Assert.Equal(0, SendSignal(process.Id, 2));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }

        Assert.Equal(8, process.ExitCode);
        Assert.Contains("operation_cancelled", await stderr, StringComparison.Ordinal);
        Assert.Empty(await stdout);
    }

    private sealed class TemporaryCliDirectory : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("SQLitePass-cli-invalid-").FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private sealed record CliResult(int ExitCode, string StandardOutput, string StandardError);

    private static async Task<CliResult> RunCliAsync(string[] arguments, string? standardInput = null)
    {
        string cliExecutable = System.IO.Path.Combine(AppContext.BaseDirectory,
            OperatingSystem.IsWindows() ? "SQLitePass.Cli.exe" : "SQLitePass.Cli");
        Assert.True(File.Exists(cliExecutable), "The process test must execute the built SQLitePass.Cli apphost.");
        var startInfo = new ProcessStartInfo(cliExecutable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        };
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);
        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the CLI test process.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (standardInput is not null)
        {
            try { await process.StandardInput.WriteAsync(standardInput); }
            catch (IOException) { }
        }
        try { process.StandardInput.Close(); }
        catch (IOException) { }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("The CLI test process exceeded its bound.");
        }
        return new CliResult(process.ExitCode, await stdout, await stderr);
    }

    private static void AssertDirectoryDoesNotContainMarker(string directory, string marker)
    {
        byte[] markerBytes = Encoding.UTF8.GetBytes(marker);
        try
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                byte[] contents = File.ReadAllBytes(file);
                try
                {
                    Assert.False(contents.AsSpan().IndexOf(markerBytes) >= 0,
                        "A synthetic secret marker appeared in a temporary vault file.");
                }
                finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(contents); }
            }
        }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(markerBytes); }
    }

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int SendSignal(int processId, int signal);
}
