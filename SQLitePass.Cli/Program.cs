using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Services;

namespace SQLitePass.Cli;

internal static class Program
{
    private const int DefaultTimeoutMilliseconds = 120_000;
    private const int MaximumTimeoutMilliseconds = 120_000;
    private const int MaximumCredentialCharacters = 4096;
    private static readonly TimeSpan RedirectedCredentialTimeout = TimeSpan.FromSeconds(30);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private const short PollInput = 0x0001;
    private const short PollError = 0x0008;
    private const short PollHangup = 0x0010;
    private const short PollInvalid = 0x0020;
    private const int InterruptedSystemCall = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFileDescriptor
    {
        internal int FileDescriptor;
        internal short Events;
        internal short ReturnedEvents;
    }

    private enum ExitCode
    {
        Success = 0,
        UsageError = 2,
        CredentialInputRequired = 3,
        AuthenticationFailed = 4,
        VaultUnavailable = 5,
        VaultInvalid = 6,
        OperationTimedOut = 7,
        OperationCancelled = 8,
        InternalError = 9,
        PolicyRestricted = 10
    }

    private sealed record SummaryOutput(int SchemaVersion, int ActiveEntryCount);
    private sealed record VersionOutput(string Version);
    private sealed record ErrorOutput(int SchemaVersion, string Error, int ExitCode);
    private sealed record CommandOptions(string VaultPath, string? KeyFilePath, bool CredentialFromStandardInput,
        int TimeoutMilliseconds);

    private sealed class CredentialBuffer(char[] buffer, int length) : IDisposable
    {
        internal ReadOnlySpan<char> Password => buffer.AsSpan(0, length);
        public void Dispose() => Array.Clear(buffer);
    }

    private sealed class CredentialInputException(string error) : Exception(error);

    private static async Task<int> Main(string[] args)
    {
        using var userCancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            userCancellation.Cancel();
        };
        PosixSignalRegistration? interruptRegistration = null;
        if (OperatingSystem.IsWindows()) Console.CancelKeyPress += handler;
        else
        {
            interruptRegistration = PosixSignalRegistration.Create(PosixSignal.SIGINT, context =>
            {
                context.Cancel = true;
                userCancellation.Cancel();
            });
        }

        try { return await RunAsync(args, userCancellation.Token).ConfigureAwait(false); }
        catch { return WriteError(ExitCode.InternalError, "internal_error"); }
        finally
        {
            if (OperatingSystem.IsWindows()) Console.CancelKeyPress -= handler;
            interruptRegistration?.Dispose();
        }
    }

    internal static async Task<int> RunAsync(string[] args, CancellationToken userCancellation,
        MachinePolicyState? policyOverride = null)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.Out.WriteLine("SQLitePass CLI 1.3.1");
            Console.Out.WriteLine("Usage: sqlitepass-cli vault summary --file <vault-path> [--key-file <key-file-path>] [--credential-stdin] [--timeout-ms <1-120000>]");
            Console.Out.WriteLine("When standard input is a terminal, the password is read without echo. Redirected input requires --credential-stdin.");
            Console.Out.WriteLine("The summary contains only the authenticated active-entry count.");
            return (int)ExitCode.Success;
        }

        if (args is ["--version"])
        {
            string version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? typeof(Program).Assembly.GetName().Version?.ToString(3)
                ?? "1.3.1";
            int metadataSeparator = version.IndexOf('+', StringComparison.Ordinal);
            if (metadataSeparator >= 0) version = version[..metadataSeparator];
            Console.Out.WriteLine(JsonSerializer.Serialize(new VersionOutput(version), JsonOptions));
            return (int)ExitCode.Success;
        }

        if (!TryParseCommand(args, out CommandOptions? options) || options is null)
            return WriteError(ExitCode.UsageError, "usage_error");

        MachinePolicyState machinePolicy = policyOverride ?? MachinePolicyManager.LoadSystemPolicy();
        if (!machinePolicy.CanOpenVault)
            return WriteError(ExitCode.PolicyRestricted, "policy_restricted");

        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(options.TimeoutMilliseconds));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, userCancellation);

        bool redirected = Console.IsInputRedirected;
        if (redirected != options.CredentialFromStandardInput)
            return WriteError(ExitCode.CredentialInputRequired, "credential_input_required");

        if (!File.Exists(options.VaultPath))
            return WriteError(ExitCode.VaultUnavailable, "vault_unavailable");
        if (options.KeyFilePath is not null && !File.Exists(options.KeyFilePath))
            return WriteError(ExitCode.CredentialInputRequired, "credential_input_required");

        CredentialBuffer password;
        using (var credentialTimeout = new CancellationTokenSource())
        using (var credentialCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                   credentialTimeout.Token, cancellation.Token))
        {
            if (redirected) credentialTimeout.CancelAfter(RedirectedCredentialTimeout);
            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                password = redirected
                    ? await ReadRedirectedCredentialAsync(credentialCancellation.Token).ConfigureAwait(false)
                    : ReadInteractiveCredential(credentialCancellation.Token);
            }
            catch (OperationCanceledException)
            {
                if (userCancellation.IsCancellationRequested)
                    return WriteError(ExitCode.OperationCancelled, "operation_cancelled");
                if (timeout.IsCancellationRequested)
                    return WriteError(ExitCode.OperationTimedOut, "operation_timed_out");
                return WriteError(ExitCode.CredentialInputRequired, "credential_input_required");
            }
            catch (CredentialInputException)
            {
                return WriteError(ExitCode.CredentialInputRequired, "credential_input_required");
            }
        }

        using (password)
        {
            if (password.Password.IsEmpty && options.KeyFilePath is null)
                return WriteError(ExitCode.CredentialInputRequired, "credential_input_required");

            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                using MasterKey master = options.KeyFilePath is null
                    ? new MasterKey(password.Password)
                    : MasterKey.FromFile(password.Password, options.KeyFilePath);
                using VaultFileSessionLease lease = VaultFileSessionLease.Acquire(options.VaultPath);

                VaultSession? session = await VaultSession.OpenAsync(options.VaultPath, master,
                    new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(false), cancellation.Token)
                    .ConfigureAwait(false);
                if (session is null) return WriteError(ExitCode.VaultInvalid, "vault_invalid");

                try
                {
                    int count = await session.Storage.CountActiveEntriesForExtensionAsync(session.Crypto, cancellation.Token)
                        .ConfigureAwait(false);
                    if (!lease.IsCurrentFileIdentity) throw new VaultFileReplacedException();
                    Console.Out.WriteLine(JsonSerializer.Serialize(new SummaryOutput(1, count), JsonOptions));
                    return (int)ExitCode.Success;
                }
                finally
                {
                    await session.DisposeAsync().ConfigureAwait(false);
                    session.Crypto.Dispose();
                }
            }
            catch (OperationCanceledException)
            {
                return userCancellation.IsCancellationRequested
                    ? WriteError(ExitCode.OperationCancelled, "operation_cancelled")
                    : WriteError(ExitCode.OperationTimedOut, "operation_timed_out");
            }
            catch (VaultAlreadyOpenException)
            {
                return WriteError(ExitCode.VaultUnavailable, "vault_unavailable");
            }
            catch (VaultFileReplacedException)
            {
                return WriteError(ExitCode.VaultUnavailable, "vault_unavailable");
            }
            catch (FileNotFoundException)
            {
                return WriteError(ExitCode.VaultUnavailable, "vault_unavailable");
            }
            catch (UnauthorizedAccessException)
            {
                return WriteError(ExitCode.VaultUnavailable, "vault_unavailable");
            }
            catch (InvalidDataException)
            {
                return WriteError(ExitCode.VaultInvalid, "vault_invalid");
            }
            catch (CryptographicException exception)
            {
                return VaultAuthenticationFailure.IsAuthenticationFailure(exception)
                    ? WriteError(ExitCode.AuthenticationFailed, "authentication_failed")
                    : WriteError(ExitCode.VaultInvalid, "vault_invalid");
            }
            catch (FormatException)
            {
                return WriteError(ExitCode.VaultInvalid, "vault_invalid");
            }
            catch (IOException)
            {
                return WriteError(ExitCode.VaultUnavailable, "vault_unavailable");
            }
            catch (ArgumentException)
            {
                return WriteError(ExitCode.CredentialInputRequired, "credential_input_required");
            }
            catch
            {
                return WriteError(ExitCode.InternalError, "internal_error");
            }
        }
    }

    private static bool TryParseCommand(string[] args, out CommandOptions? options)
    {
        options = null;
        if (args.Length < 4 || args[0] != "vault" || args[1] != "summary") return false;

        string? vaultPath = null;
        string? keyFilePath = null;
        bool credentialFromStandardInput = false;
        int timeoutMilliseconds = DefaultTimeoutMilliseconds;
        for (int index = 2; index < args.Length; index++)
        {
            string argument = args[index];
            if (argument == "--credential-stdin")
            {
                if (credentialFromStandardInput) return false;
                credentialFromStandardInput = true;
                continue;
            }

            if (argument is not ("--file" or "--key-file" or "--timeout-ms") || index + 1 >= args.Length)
                return false;
            string value = args[++index];
            if (string.IsNullOrWhiteSpace(value)) return false;

            try
            {
                switch (argument)
                {
                    case "--file":
                        if (vaultPath is not null) return false;
                        vaultPath = Path.GetFullPath(value);
                        break;
                    case "--key-file":
                        if (keyFilePath is not null) return false;
                        keyFilePath = Path.GetFullPath(value);
                        break;
                    case "--timeout-ms":
                        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out timeoutMilliseconds) ||
                            timeoutMilliseconds is < 1 or > MaximumTimeoutMilliseconds) return false;
                        break;
                }
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException or PathTooLongException)
            {
                return false;
            }
        }

        if (vaultPath is null) return false;
        options = new CommandOptions(vaultPath, keyFilePath, credentialFromStandardInput, timeoutMilliseconds);
        return true;
    }

    private static async Task<CredentialBuffer> ReadRedirectedCredentialAsync(CancellationToken cancellationToken)
    {
        var buffer = new char[MaximumCredentialCharacters];
        var byteBuffer = new byte[MaximumCredentialCharacters * 4];
        var inputChunk = new byte[512];
        int byteLength = 0;
        try
        {
            using Stream input = Console.OpenStandardInput();
            while (true)
            {
                int read;
                if (OperatingSystem.IsLinux())
                {
                    WaitForStandardInput(cancellationToken);
                    read = input.Read(inputChunk, 0, inputChunk.Length);
                }
                else if (OperatingSystem.IsWindows())
                {
                    WaitForWindowsStandardInput(cancellationToken);
                    read = input.Read(inputChunk, 0, inputChunk.Length);
                }
                else
                {
                    read = await input.ReadAsync(inputChunk.AsMemory(), cancellationToken).ConfigureAwait(false);
                }
                if (read == 0) break;
                bool lineEnded = false;
                for (int index = 0; index < read; index++)
                {
                    byte value = inputChunk[index];
                    if (value is 0x0d or 0x0a) { lineEnded = true; break; }
                    if (byteLength == byteBuffer.Length)
                        throw new CredentialInputException("Credential input exceeded its bound.");
                    byteBuffer[byteLength++] = value;
                }
                Array.Clear(inputChunk);
                if (lineEnded) break;
            }
            int length;
            try { length = StrictUtf8.GetCharCount(byteBuffer, 0, byteLength); }
            catch (DecoderFallbackException) { throw new CredentialInputException("Credential input was not valid UTF-8."); }
            if (length > buffer.Length) throw new CredentialInputException("Credential input exceeded its bound.");
            StrictUtf8.GetChars(byteBuffer.AsSpan(0, byteLength), buffer.AsSpan(0, length));
            return new CredentialBuffer(buffer, length);
        }
        catch (IOException)
        {
            Array.Clear(buffer);
            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);
            throw new CredentialInputException("Credential input could not be read.");
        }
        catch
        {
            Array.Clear(buffer);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(byteBuffer);
            CryptographicOperations.ZeroMemory(inputChunk);
        }
    }

    private static void WaitForStandardInput(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var descriptor = new PollFileDescriptor { FileDescriptor = 0, Events = PollInput };
            int result = Poll(ref descriptor, 1, 100);
            if (result > 0)
            {
                if ((descriptor.ReturnedEvents & PollInvalid) != 0)
                    throw new IOException("Standard input is no longer available.");
                if ((descriptor.ReturnedEvents & (PollInput | PollError | PollHangup)) != 0) return;
                continue;
            }

            if (result == 0) continue;
            int error = Marshal.GetLastPInvokeError();
            if (error == InterruptedSystemCall) continue;
            throw new IOException($"Standard input could not be polled (errno {error}).");
        }
    }

    private static void WaitForWindowsStandardInput(CancellationToken cancellationToken)
    {
        const int errorInvalidHandle = 6;
        const int errorBrokenPipe = 109;
        const int standardInput = -10;
        IntPtr handle = GetStdHandle(standardInput);
        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            throw new IOException("Standard input is no longer available.");

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (PeekNamedPipe(handle, IntPtr.Zero, 0, out _, out uint available, out _))
            {
                if (available > 0) return;
            }
            else
            {
                int error = Marshal.GetLastPInvokeError();
                if (error == errorBrokenPipe) return;
                // Regular files are not pipes and are immediately readable without a polling wait.
                if (error == errorInvalidHandle) return;
                throw new IOException($"Standard input could not be inspected (Win32 error {error}).");
            }
            cancellationToken.WaitHandle.WaitOne(100);
        }
    }

    [DllImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static extern int Poll(ref PollFileDescriptor fileDescriptor, nuint descriptorCount,
        int timeoutMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int standardHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekNamedPipe(IntPtr pipe, IntPtr buffer, uint bufferSize,
        out uint bytesRead, out uint totalBytesAvailable, out uint bytesLeftThisMessage);

    private static CredentialBuffer ReadInteractiveCredential(CancellationToken cancellationToken)
    {
        var buffer = new char[MaximumCredentialCharacters];
        int length = 0;
        Console.Error.Write("Master password: ");
        try
        {
            while (true)
            {
                while (!Console.KeyAvailable)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Thread.Sleep(20);
                }
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter) break;
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (length > 0) buffer[--length] = '\0';
                    continue;
                }
                if (char.IsControl(key.KeyChar)) continue;
                if (length == buffer.Length) throw new CredentialInputException("Credential input exceeded its bound.");
                buffer[length++] = key.KeyChar;
            }
            Console.Error.WriteLine();
            return new CredentialBuffer(buffer, length);
        }
        catch
        {
            Array.Clear(buffer);
            throw;
        }
    }

    private static int WriteError(ExitCode code, string error)
    {
        try { Console.Error.WriteLine(JsonSerializer.Serialize(new ErrorOutput(1, error, (int)code), JsonOptions)); }
        catch { }
        return (int)code;
    }
}
