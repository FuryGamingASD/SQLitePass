using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop.Services;

internal sealed class ExtensionSandboxUnavailableException(string message) : InvalidOperationException(message);

/// <summary>Runs a user-selected client with only protocol standard handles and OS sandbox restrictions.</summary>
internal sealed class ExtensionSandboxClient : IAsyncDisposable
{
    private const long MaximumClientBytes = 256L * 1024 * 1024;
    private const int MaximumSyntheticDiagnosticBytes = 2048;
    private readonly string _workingDirectory;
    private readonly Process? _linuxProcess;
    private readonly SafeFileHandle? _windowsProcess;
    private readonly SafeFileHandle? _windowsJob;
    private readonly string? _appContainerName;
    private readonly Task<string?> _stderrDrain;
    private bool _disposed;

    private ExtensionSandboxClient(ExtensionClientIdentity identity, Stream input, Stream output,
        string workingDirectory, Process? linuxProcess, SafeFileHandle? windowsProcess,
        SafeFileHandle? windowsJob, string? appContainerName, Task<string?> stderrDrain)
    {
        Identity = identity;
        Input = input;
        Output = output;
        _workingDirectory = workingDirectory;
        _linuxProcess = linuxProcess;
        _windowsProcess = windowsProcess;
        _windowsJob = windowsJob;
        _appContainerName = appContainerName;
        _stderrDrain = stderrDrain;
    }

    internal ExtensionClientIdentity Identity { get; }
    internal string WorkingDirectory => _workingDirectory;
    internal Stream Input { get; }
    internal Stream Output { get; }
    internal string? StandardErrorDiagnostic { get; private set; }

    internal static async Task<ExtensionClientIdentity> IdentifyAsync(string executablePath,
        CancellationToken cancellationToken = default)
    {
        string fullPath = Path.GetFullPath(executablePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists || info.Length is <= 0 or > MaximumClientBytes)
            throw new ExtensionSandboxUnavailableException("The selected extension package is missing or outside its size limit.");
        string clientId = Path.GetFileNameWithoutExtension(fullPath);
        if (clientId.Length > 128) clientId = clientId[..128];
        byte[] digest;
        try
        {
            await using var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            digest = await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new ExtensionSandboxUnavailableException("The selected extension package could not be inspected.");
        }
        try { return ExtensionClientIdentity.FromSha256(clientId, digest); }
        finally { CryptographicOperations.ZeroMemory(digest); }
    }

    internal static async Task<ExtensionSandboxClient> StartAsync(string executablePath,
        ExtensionClientIdentity expectedIdentity, IReadOnlyList<string>? arguments = null,
        CancellationToken cancellationToken = default, bool captureSyntheticDiagnostics = false)
    {
        if (!expectedIdentity.IsValid) throw new ArgumentException("The extension identity is invalid.", nameof(expectedIdentity));
        string fullPath = Path.GetFullPath(executablePath);
        string workingDirectory = Path.Combine(Path.GetTempPath(), "SQLitePass-extension-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workingDirectory);
        string stagedPath = Path.Combine(workingDirectory, OperatingSystem.IsWindows() ? "client.exe" : "client");
        try
        {
            await StageVerifiedPackageAsync(fullPath, stagedPath, expectedIdentity, cancellationToken).ConfigureAwait(false);
            if (OperatingSystem.IsWindows())
                return WindowsAppContainer.Start(stagedPath, expectedIdentity, workingDirectory, arguments ?? []);
            if (OperatingSystem.IsLinux())
                return StartLinux(stagedPath, expectedIdentity, workingDirectory, arguments ?? [], captureSyntheticDiagnostics);
            throw new ExtensionSandboxUnavailableException("No verified extension sandbox is available on this operating system.");
        }
        catch
        {
            TryDeleteDirectory(workingDirectory);
            throw;
        }
    }

    private static async Task StageVerifiedPackageAsync(string sourcePath, string destinationPath,
        ExtensionClientIdentity expectedIdentity, CancellationToken cancellationToken)
    {
        var sourceInfo = new FileInfo(sourcePath);
        if (!sourceInfo.Exists || sourceInfo.Length is <= 0 or > MaximumClientBytes)
            throw new ExtensionSandboxUnavailableException("The selected extension package is missing or outside its size limit.");
        byte[] sourceDigest;
        await using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            sourceDigest = await SHA256.HashDataAsync(source, cancellationToken).ConfigureAwait(false);
            source.Position = 0;
            await using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough);
            await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        try
        {
            if (!string.Equals(Convert.ToHexString(sourceDigest), expectedIdentity.Sha256, StringComparison.Ordinal))
                throw new ExtensionSandboxUnavailableException("The extension package changed after installation consent.");
            await using var staged = new FileStream(destinationPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            byte[] stagedDigest = await SHA256.HashDataAsync(staged, cancellationToken).ConfigureAwait(false);
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(sourceDigest, stagedDigest))
                    throw new ExtensionSandboxUnavailableException("The staged extension package failed its identity check.");
            }
            finally { CryptographicOperations.ZeroMemory(stagedDigest); }
        }
        finally { CryptographicOperations.ZeroMemory(sourceDigest); }

        if (OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(destinationPath, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            File.SetUnixFileMode(Path.GetDirectoryName(destinationPath)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static ExtensionSandboxClient StartLinux(string stagedPath, ExtensionClientIdentity identity,
        string workingDirectory, IReadOnlyList<string> extensionArguments, bool captureSyntheticDiagnostics)
    {
        string? bubblewrap = new[] { "/usr/bin/bwrap", "/bin/bwrap", "/usr/local/bin/bwrap" }
            .FirstOrDefault(File.Exists);
        if (bubblewrap == null)
            throw new ExtensionSandboxUnavailableException("Bubblewrap is required to run an extension on Linux.");

        var start = new ProcessStartInfo(bubblewrap)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        string[] arguments =
        [
            "--die-with-parent", "--new-session", "--unshare-user", "--unshare-pid", "--unshare-net", "--unshare-ipc", "--unshare-uts",
            "--clearenv", "--ro-bind-try", "/usr", "/usr", "--ro-bind-try", "/bin", "/bin",
            "--ro-bind-try", "/sbin", "/sbin", "--ro-bind-try", "/lib", "/lib", "--ro-bind-try", "/lib64", "/lib64",
            "--dir", "/app", "--ro-bind", stagedPath, "/app/client", "--proc", "/proc", "--dev", "/dev",
            "--size", "16777216", "--tmpfs", "/tmp", "--setenv", "HOME", "/tmp", "--setenv", "TMPDIR", "/tmp",
            "--setenv", "PATH", "/usr/bin:/bin", "--setenv", "DOTNET_EnableDiagnostics", "0",
            "--setenv", "DOTNET_BUNDLE_EXTRACT_BASE_DIR", "/tmp", "--chdir", "/app", "--", "/app/client"
        ];
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        foreach (string argument in extensionArguments) start.ArgumentList.Add(argument);
        start.Environment.Clear();
        Process process;
        try { process = Process.Start(start) ?? throw new ExtensionSandboxUnavailableException("Bubblewrap did not start the extension sandbox."); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        { throw new ExtensionSandboxUnavailableException("Bubblewrap could not establish the required extension sandbox."); }
        Task<string?> drain = captureSyntheticDiagnostics
            ? DrainSyntheticDiagnosticAsync(process.StandardError.BaseStream)
            : DrainAndDiscardAsync(process.StandardError.BaseStream);
        return new ExtensionSandboxClient(identity, process.StandardInput.BaseStream, process.StandardOutput.BaseStream,
            workingDirectory, process, null, null, null, drain);
    }

    internal async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
    {
        if (_linuxProcess != null)
        {
            await _linuxProcess.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            StandardErrorDiagnostic = await _stderrDrain.ConfigureAwait(false);
            return _linuxProcess.ExitCode;
        }
        if (_windowsProcess == null) throw new InvalidOperationException("The extension process is not running.");
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            uint wait = WindowsAppContainer.WaitForSingleObject(_windowsProcess, 0);
            if (wait == 0)
            {
                if (!WindowsAppContainer.GetExitCodeProcess(_windowsProcess, out uint exitCode))
                    throw new ExtensionSandboxUnavailableException("The sandboxed extension process did not exit cleanly.");
                StandardErrorDiagnostic = await _stderrDrain.ConfigureAwait(false);
                return unchecked((int)exitCode);
            }
            if (wait != 0x00000102)
                throw new ExtensionSandboxUnavailableException("The sandboxed extension process did not exit cleanly.");
            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { await Input.DisposeAsync().ConfigureAwait(false); } catch (IOException) { }
        try { await Output.DisposeAsync().ConfigureAwait(false); } catch (IOException) { }
        if (_linuxProcess != null)
        {
            try
            {
                if (!_linuxProcess.HasExited) _linuxProcess.Kill(entireProcessTree: true);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _linuxProcess.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                _ = await _stderrDrain.ConfigureAwait(false);
            }
            catch (Exception error) when (error is InvalidOperationException or OperationCanceledException or Win32Exception) { }
            _linuxProcess.Dispose();
        }
        _windowsJob?.Dispose();
        if (_windowsProcess != null)
        {
            try { await Task.Run(() => WindowsAppContainer.WaitForSingleObject(_windowsProcess, 5_000)).ConfigureAwait(false); }
            catch (Win32Exception) { }
            _windowsProcess.Dispose();
        }
        if (_appContainerName != null) WindowsAppContainer.DeleteProfile(_appContainerName);
        TryDeleteDirectory(_workingDirectory);
    }

    private static async Task<string?> DrainAndDiscardAsync(Stream stream)
    {
        byte[] buffer = new byte[4096];
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer).ConfigureAwait(false)) != 0)
                CryptographicOperations.ZeroMemory(buffer.AsSpan(0, read));
        }
        catch (IOException) { }
        finally { CryptographicOperations.ZeroMemory(buffer); }
        return null;
    }

    private static async Task<string?> DrainSyntheticDiagnosticAsync(Stream stream)
    {
        byte[] buffer = new byte[1024];
        byte[] captured = new byte[MaximumSyntheticDiagnosticBytes];
        int capturedLength = 0;
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer).ConfigureAwait(false)) != 0)
            {
                int copyLength = Math.Min(read, captured.Length - capturedLength);
                if (copyLength > 0)
                {
                    buffer.AsSpan(0, copyLength).CopyTo(captured.AsSpan(capturedLength));
                    capturedLength += copyLength;
                }
                CryptographicOperations.ZeroMemory(buffer.AsSpan(0, read));
            }
            if (capturedLength == 0) return null;
            string text = Encoding.UTF8.GetString(captured, 0, capturedLength);
            var safe = new StringBuilder(Math.Min(text.Length, 512));
            foreach (char character in text)
            {
                if (safe.Length >= 512) break;
                safe.Append(char.IsControl(character) ? ' ' : character);
            }
            return safe.ToString().Trim();
        }
        catch (IOException) { return null; }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(captured);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static class WindowsAppContainer
    {
        private const uint StartfUseStdHandles = 0x00000100;
        private const uint CreateSuspended = 0x00000004;
        private const uint CreateUnicodeEnvironment = 0x00000400;
        private const uint CreateNoWindow = 0x08000000;
        private const uint ExtendedStartupInfoPresent = 0x00080000;
        private const uint HandleFlagInherit = 1;
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint GenericExecute = 0x20000000;
        private const uint FileShareRead = 1;
        private const uint FileShareWrite = 2;
        private const uint OpenExisting = 3;
        private const uint JobObjectExtendedLimitInformation = 9;
        private const uint JobObjectLimitActiveProcess = 0x00000008;
        private const uint JobObjectLimitKillOnJobClose = 0x00002000;
        private const uint SecurityDescriptorRevision = 1;
        private const uint DaclSecurityInformation = 0x00000004;
        private const uint FileObject = 1;
        private const uint GrantAccess = 1;
        private const uint ObjectInheritAce = 1;
        private const uint ContainerInheritAce = 2;
        private const uint TrusteeIsSid = 0;
        private const uint TrusteeIsUnknown = 0;
        private static readonly IntPtr SecurityCapabilitiesAttribute = new(0x00020009);
        private static readonly IntPtr HandleListAttribute = new(0x00020002);

        [StructLayout(LayoutKind.Sequential)]
        private struct SecurityAttributes { public int Length; public IntPtr SecurityDescriptor; public int InheritHandle; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StartupInfo
        {
            public int Size;
            public IntPtr Reserved;
            public IntPtr Desktop;
            public IntPtr Title;
            public uint X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
            public ushort ShowWindow, Reserved2;
            public IntPtr Reserved2Pointer, StandardInput, StandardOutput, StandardError;
        }
        [StructLayout(LayoutKind.Sequential)] private struct StartupInfoEx { public StartupInfo StartupInfo; public IntPtr AttributeList; }
        [StructLayout(LayoutKind.Sequential)] private struct ProcessInformation { public IntPtr Process; public IntPtr Thread; public uint ProcessId; public uint ThreadId; }
        [StructLayout(LayoutKind.Sequential)] private struct SecurityCapabilities { public IntPtr AppContainerSid; public IntPtr Capabilities; public uint CapabilityCount; public uint Reserved; }
        [StructLayout(LayoutKind.Sequential)] private struct Trustee
        {
            public IntPtr MultipleTrustee; public uint MultipleTrusteeOperation; public uint TrusteeForm; public uint TrusteeType; public IntPtr Name;
        }
        [StructLayout(LayoutKind.Sequential)] private struct ExplicitAccess { public uint Permissions; public uint AccessMode; public uint Inheritance; public Trustee Trustee; }
        [StructLayout(LayoutKind.Sequential)] private struct BasicLimitInformation
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass; public uint SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }
        [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimitInformation
        {
            public BasicLimitInformation BasicLimitInformation; public IoCounters IoInfo; public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }

        [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int CreateAppContainerProfile(string name, string displayName, string description, IntPtr capabilities, uint capabilityCount, out IntPtr sid);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int DeriveAppContainerSidFromAppContainerName(string name, out IntPtr sid);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int GetAppContainerFolderPath(string appContainerSid, out IntPtr path);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int DeleteAppContainerProfile(string name);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool ConvertSidToStringSid(IntPtr sid, out IntPtr stringSid);
        [DllImport("advapi32.dll")] private static extern IntPtr FreeSid(IntPtr sid);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern uint GetNamedSecurityInfo(string objectName, uint objectType, uint securityInformation, out IntPtr owner, out IntPtr group, out IntPtr dacl, out IntPtr sacl, out IntPtr securityDescriptor);
        [DllImport("advapi32.dll")] private static extern uint SetEntriesInAcl(uint count, ref ExplicitAccess entries, IntPtr oldAcl, out IntPtr newAcl);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern uint SetNamedSecurityInfo(string objectName, uint objectType, uint securityInformation, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CreatePipe(out SafeFileHandle readPipe, out SafeFileHandle writePipe, ref SecurityAttributes attributes, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, ref SecurityAttributes securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool InitializeProcThreadAttributeList(IntPtr list, int attributeCount, int flags, ref nuint size);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, nuint size, IntPtr previousValue, IntPtr returnSize);
        [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CreateProcess(string applicationName, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint creationFlags, IntPtr environment, string currentDirectory, ref StartupInfoEx startupInfo, out ProcessInformation processInformation);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeFileHandle CreateJobObject(IntPtr jobAttributes, string? name);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(SafeFileHandle job, uint informationClass, ref ExtendedLimitInformation information, uint length);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeFileHandle process);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern uint ResumeThread(SafeFileHandle thread);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern uint WaitForSingleObject(SafeFileHandle handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool GetExitCodeProcess(SafeFileHandle process, out uint exitCode);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(SafeFileHandle process, uint exitCode);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr LocalFree(IntPtr memory);

        internal static ExtensionSandboxClient Start(string stagedPath, ExtensionClientIdentity identity,
            string workingDirectory, IReadOnlyList<string> extensionArguments)
        {
            string profile = "SQLitePass.Extension." + Guid.NewGuid().ToString("N");
            IntPtr appContainerSid = IntPtr.Zero;
            IntPtr attributeList = IntPtr.Zero;
            IntPtr securityCapabilitiesMemory = IntPtr.Zero;
            IntPtr handleListMemory = IntPtr.Zero;
            SafeFileHandle? childInputRead = null, parentInputWrite = null, parentOutputRead = null, childOutputWrite = null, nullOutput = null;
            SafeFileHandle? processHandle = null, threadHandle = null, job = null;
            FileStream? hostInput = null, hostOutput = null;
            try
            {
                int status = CreateAppContainerProfile(profile, profile, "SQLitePass isolated extension client", IntPtr.Zero, 0, out appContainerSid);
                if (status != 0)
                {
                    status = DeriveAppContainerSidFromAppContainerName(profile, out appContainerSid);
                    if (status != 0) throw new ExtensionSandboxUnavailableException("Windows could not create the extension AppContainer.");
                }
                GrantReadExecuteToAppContainer(stagedPath, appContainerSid);
                string appContainerDataDirectory = GetAppContainerDataDirectory(appContainerSid);
                string appContainerTemporaryDirectory = Path.Combine(appContainerDataDirectory, "Temp");
                Directory.CreateDirectory(appContainerTemporaryDirectory);

                var security = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), InheritHandle = 1 };
                if (!CreatePipe(out childInputRead, out parentInputWrite, ref security, 0) ||
                    !CreatePipe(out parentOutputRead, out childOutputWrite, ref security, 0))
                    throw new ExtensionSandboxUnavailableException("Windows could not create the extension protocol pipes.");
                if (!SetHandleInformation(parentInputWrite, HandleFlagInherit, 0) || !SetHandleInformation(parentOutputRead, HandleFlagInherit, 0))
                    throw new ExtensionSandboxUnavailableException("Windows could not restrict inherited extension handles.");
                nullOutput = CreateFile("NUL", GenericWrite, FileShareRead | FileShareWrite,
                    ref security, OpenExisting, 0, IntPtr.Zero);
                if (nullOutput.IsInvalid) throw new ExtensionSandboxUnavailableException("Windows could not discard extension diagnostics.");

                nuint attributeSize = 0;
                InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref attributeSize);
                attributeList = Marshal.AllocHGlobal(checked((int)attributeSize));
                if (!InitializeProcThreadAttributeList(attributeList, 2, 0, ref attributeSize))
                    throw new ExtensionSandboxUnavailableException("Windows could not initialize extension launch restrictions.");
                var capabilities = new SecurityCapabilities { AppContainerSid = appContainerSid };
                securityCapabilitiesMemory = Marshal.AllocHGlobal(Marshal.SizeOf<SecurityCapabilities>());
                Marshal.StructureToPtr(capabilities, securityCapabilitiesMemory, false);
                if (!UpdateProcThreadAttribute(attributeList, 0, SecurityCapabilitiesAttribute,
                        securityCapabilitiesMemory, (nuint)Marshal.SizeOf<SecurityCapabilities>(), IntPtr.Zero, IntPtr.Zero))
                    throw new ExtensionSandboxUnavailableException("Windows could not assign the extension AppContainer token.");
                handleListMemory = Marshal.AllocHGlobal(3 * IntPtr.Size);
                Marshal.WriteIntPtr(handleListMemory, 0, childInputRead.DangerousGetHandle());
                Marshal.WriteIntPtr(handleListMemory, IntPtr.Size, childOutputWrite.DangerousGetHandle());
                Marshal.WriteIntPtr(handleListMemory, IntPtr.Size * 2, nullOutput.DangerousGetHandle());
                if (!UpdateProcThreadAttribute(attributeList, 0, HandleListAttribute, handleListMemory,
                        (nuint)(3 * IntPtr.Size), IntPtr.Zero, IntPtr.Zero))
                    throw new ExtensionSandboxUnavailableException("Windows could not restrict inherited extension handles.");

                var startup = new StartupInfoEx
                {
                    AttributeList = attributeList,
                    StartupInfo = new StartupInfo
                    {
                        Size = Marshal.SizeOf<StartupInfoEx>(), Flags = StartfUseStdHandles,
                        StandardInput = childInputRead.DangerousGetHandle(), StandardOutput = childOutputWrite.DangerousGetHandle(),
                        StandardError = nullOutput.DangerousGetHandle()
                    }
                };
                var commandLine = new StringBuilder(QuoteArgument(stagedPath));
                foreach (string argument in extensionArguments) commandLine.Append(' ').Append(QuoteArgument(argument));
                string windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                var childEnvironment = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["DOTNET_EnableDiagnostics"] = "0",
                    ["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = appContainerTemporaryDirectory,
                    ["LOCALAPPDATA"] = appContainerDataDirectory,
                    ["PATH"] = Environment.SystemDirectory,
                    ["SystemRoot"] = windowsDirectory,
                    ["TEMP"] = appContainerTemporaryDirectory,
                    ["TMP"] = appContainerTemporaryDirectory,
                    ["WINDIR"] = windowsDirectory
                };
                string environmentBlock = string.Join('\0', childEnvironment.Select(pair => $"{pair.Key}={pair.Value}")) + "\0\0";
                IntPtr environment = Marshal.StringToHGlobalUni(environmentBlock);
                try
                {
                    if (!CreateProcess(stagedPath, commandLine, IntPtr.Zero, IntPtr.Zero, true,
                            ExtendedStartupInfoPresent | CreateSuspended | CreateNoWindow | CreateUnicodeEnvironment, environment,
                            Environment.SystemDirectory, ref startup, out ProcessInformation processInfo))
                        throw new ExtensionSandboxUnavailableException($"Windows could not start the extension in AppContainer (Win32 error {Marshal.GetLastWin32Error()}).");
                    processHandle = new SafeFileHandle(processInfo.Process, true);
                    threadHandle = new SafeFileHandle(processInfo.Thread, true);
                }
                finally { Marshal.FreeHGlobal(environment); }

                job = CreateJobObject(IntPtr.Zero, null);
                if (job.IsInvalid) throw new ExtensionSandboxUnavailableException("Windows could not create the extension process limit.");
                var limits = new ExtendedLimitInformation();
                limits.BasicLimitInformation.LimitFlags = JobObjectLimitActiveProcess | JobObjectLimitKillOnJobClose;
                limits.BasicLimitInformation.ActiveProcessLimit = 1;
                if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimitInformation>()) ||
                    !AssignProcessToJobObject(job, processHandle) || ResumeThread(threadHandle) == uint.MaxValue)
                    throw new ExtensionSandboxUnavailableException("Windows could not enforce the extension process limit.");

                hostInput = new FileStream(parentInputWrite, FileAccess.Write, 4096, isAsync: false);
                hostOutput = new FileStream(parentOutputRead, FileAccess.Read, 4096, isAsync: false);
                childInputRead.Dispose(); childInputRead = null;
                childOutputWrite.Dispose(); childOutputWrite = null;
                nullOutput.Dispose(); nullOutput = null;
                threadHandle.Dispose(); threadHandle = null;
                return new ExtensionSandboxClient(identity, hostInput, hostOutput, workingDirectory,
                    null, processHandle, job, profile, Task.FromResult<string?>(null));
            }
            catch
            {
                hostInput?.Dispose(); hostOutput?.Dispose();
                job?.Dispose();
                if (processHandle is { IsInvalid: false }) { TerminateProcess(processHandle, 0xFFFFFFFF); processHandle.Dispose(); }
                threadHandle?.Dispose(); childInputRead?.Dispose(); parentInputWrite?.Dispose();
                parentOutputRead?.Dispose(); childOutputWrite?.Dispose(); nullOutput?.Dispose();
                DeleteProfile(profile);
                throw;
            }
            finally
            {
                if (attributeList != IntPtr.Zero) { DeleteProcThreadAttributeList(attributeList); Marshal.FreeHGlobal(attributeList); }
                if (securityCapabilitiesMemory != IntPtr.Zero) Marshal.FreeHGlobal(securityCapabilitiesMemory);
                if (handleListMemory != IntPtr.Zero) Marshal.FreeHGlobal(handleListMemory);
                if (appContainerSid != IntPtr.Zero) FreeSid(appContainerSid);
            }
        }

        private static string GetAppContainerDataDirectory(IntPtr sid)
        {
            if (!ConvertSidToStringSid(sid, out IntPtr sidString))
                throw new ExtensionSandboxUnavailableException("Windows could not identify the extension AppContainer data directory.");
            try
            {
                string sidText = Marshal.PtrToStringUni(sidString) ??
                    throw new ExtensionSandboxUnavailableException("Windows returned an invalid extension AppContainer identity.");
                int status = GetAppContainerFolderPath(sidText, out IntPtr folderPath);
                if (status < 0 || folderPath == IntPtr.Zero)
                    throw new ExtensionSandboxUnavailableException("Windows could not resolve the isolated extension data directory.");
                try
                {
                    return Marshal.PtrToStringUni(folderPath) ??
                        throw new ExtensionSandboxUnavailableException("Windows returned an invalid extension data directory.");
                }
                finally { Marshal.FreeCoTaskMem(folderPath); }
            }
            finally { LocalFree(sidString); }
        }

        private static string QuoteArgument(string value)
        {
            var result = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char character in value)
            {
                if (character == '\\') { backslashes++; continue; }
                if (character == '"') result.Append('\\', backslashes * 2 + 1).Append('"');
                else result.Append('\\', backslashes).Append(character);
                backslashes = 0;
            }
            result.Append('\\', backslashes * 2).Append('"');
            return result.ToString();
        }

        private static void GrantReadExecuteToAppContainer(string path, IntPtr sid)
        {
            uint result = GetNamedSecurityInfo(path, FileObject, DaclSecurityInformation,
                out _, out _, out IntPtr oldDacl, out _, out IntPtr securityDescriptor);
            if (result != 0) throw new ExtensionSandboxUnavailableException("Windows could not inspect the extension package ACL.");
            IntPtr newDacl = IntPtr.Zero;
            try
            {
                var access = new ExplicitAccess
                {
                    Permissions = GenericRead | GenericExecute,
                    AccessMode = GrantAccess,
                    Inheritance = ObjectInheritAce | ContainerInheritAce,
                    Trustee = new Trustee { TrusteeForm = TrusteeIsSid, TrusteeType = TrusteeIsUnknown, Name = sid }
                };
                result = SetEntriesInAcl(1, ref access, oldDacl, out newDacl);
                if (result != 0 || SetNamedSecurityInfo(path, FileObject, DaclSecurityInformation,
                        IntPtr.Zero, IntPtr.Zero, newDacl, IntPtr.Zero) != 0)
                    throw new ExtensionSandboxUnavailableException("Windows could not grant the AppContainer read access to the staged client.");
            }
            finally
            {
                if (newDacl != IntPtr.Zero) LocalFree(newDacl);
                if (securityDescriptor != IntPtr.Zero) LocalFree(securityDescriptor);
            }
        }

        internal static void DeleteProfile(string name)
        {
            if (OperatingSystem.IsWindows()) DeleteAppContainerProfile(name);
        }
    }
}
