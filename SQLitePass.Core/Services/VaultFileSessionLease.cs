using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SQLitePass.Core.Services;

public sealed class VaultFileReplacedException() : IOException("The vault file at the leased path was replaced while the session was open.");

/// <summary>Prevents SQLitePass UI instances from opening the same physical vault twice.</summary>
public sealed class VaultFileSessionLease : IDisposable
{
    private static readonly object LeaseGate = new();
    private static readonly HashSet<string> ActiveIdentities = new(StringComparer.Ordinal);
    private readonly HashSet<string> _identities;
    private readonly List<FileStream> _lockFiles;
    private SafeFileHandle? _vaultFileHandle;
    private bool _disposed;
    public string Identity { get; }
    public Guid LocalPreferenceId { get; }
    public bool IsCurrentFileIdentity
    {
        get
        {
            string? expected;
            lock (LeaseGate)
            {
                if (_disposed) return false;
                expected = _identities.FirstOrDefault(identity => identity.StartsWith("file:", StringComparison.Ordinal));
            }
            if (expected == null || !File.Exists(Identity)) return false;
            try { return string.Equals(expected, "file:" + VaultFileIdentity.GetPhysicalIdentity(Identity), StringComparison.Ordinal); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    private VaultFileSessionLease(IEnumerable<string> identities, List<FileStream> lockFiles, string identity,
        SafeFileHandle? vaultFileHandle)
    {
        _identities = identities.ToHashSet(StringComparer.Ordinal);
        _lockFiles = lockFiles;
        _vaultFileHandle = vaultFileHandle;
        Identity = identity;
        LocalPreferenceId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));
    }

    public static VaultFileSessionLease Acquire(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string identity = VaultFileIdentity.GetCanonicalPath(path);
        string lockDirectory = GetLockDirectory();
        var identityList = new List<string> { "path:" + identity };
        SafeFileHandle? vaultFileHandle = null;
        if (File.Exists(path))
        {
            if (OperatingSystem.IsLinux())
            {
                SafeFileHandle fileHandle = VaultFileIdentity.Open(path);
                try
                {
                    string physicalIdentity = VaultFileIdentity.GetPhysicalIdentity(fileHandle, identity, out bool hasBirthTime);
                    identityList.Add("file:" + physicalIdentity);
                    if (hasBirthTime) fileHandle.Dispose();
                    else vaultFileHandle = fileHandle;
                }
                catch
                {
                    fileHandle.Dispose();
                    throw;
                }
            }
            else identityList.Add("file:" + VaultFileIdentity.GetPhysicalIdentity(path));
        }
        string[] identities = identityList.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var acquired = new List<FileStream>(identities.Length);
        lock (LeaseGate)
        {
            if (identities.Any(ActiveIdentities.Contains))
            {
                vaultFileHandle?.Dispose();
                throw new VaultAlreadyOpenException();
            }
            foreach (string item in identities) ActiveIdentities.Add(item);
        }
        try
        {
            foreach (string item in identities)
            {
                string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(item)));
                string lockPath = Path.Combine(lockDirectory, hash + ".lock");
                acquired.Add(new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            }
            var lease = new VaultFileSessionLease(identities, acquired, identity, vaultFileHandle);
            return lease;
        }
        catch (IOException)
        {
            foreach (FileStream stream in acquired) stream.Dispose();
            lock (LeaseGate) foreach (string item in identities) ActiveIdentities.Remove(item);
            vaultFileHandle?.Dispose();
            throw new VaultAlreadyOpenException();
        }
        catch
        {
            foreach (FileStream stream in acquired) stream.Dispose();
            lock (LeaseGate) foreach (string item in identities) ActiveIdentities.Remove(item);
            vaultFileHandle?.Dispose();
            throw;
        }
    }

    /// <summary>Adds the physical file identity after a newly-created vault file appears.</summary>
    public void RefreshPhysicalIdentity()
    {
        SafeFileHandle? vaultFileHandle = null;
        string physicalIdentity;
        try
        {
            if (OperatingSystem.IsLinux())
            {
                SafeFileHandle fileHandle = VaultFileIdentity.Open(Identity);
                try
                {
                    physicalIdentity = "file:" + VaultFileIdentity.GetPhysicalIdentity(fileHandle, Identity, out bool hasBirthTime);
                    if (hasBirthTime) fileHandle.Dispose();
                    else vaultFileHandle = fileHandle;
                }
                catch
                {
                    fileHandle.Dispose();
                    throw;
                }
            }
            else physicalIdentity = "file:" + VaultFileIdentity.GetPhysicalIdentity(Identity);
        }
        catch
        {
            vaultFileHandle?.Dispose();
            throw;
        }
        lock (LeaseGate)
        {
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_identities.Contains(physicalIdentity))
                {
                    vaultFileHandle?.Dispose();
                    return;
                }
                if (!ActiveIdentities.Add(physicalIdentity)) throw new VaultAlreadyOpenException();
            }
            catch
            {
                vaultFileHandle?.Dispose();
                throw;
            }
        }

        FileStream? stream = null;
        try
        {
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(physicalIdentity)));
            string lockPath = Path.Combine(GetLockDirectory(), hash + ".lock");
            stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            lock (LeaseGate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _identities.Add(physicalIdentity);
                _lockFiles.Add(stream);
                if (vaultFileHandle is not null)
                {
                    _vaultFileHandle?.Dispose();
                    _vaultFileHandle = vaultFileHandle;
                    vaultFileHandle = null;
                }
                stream = null;
            }
        }
        catch (IOException)
        {
            stream?.Dispose();
            lock (LeaseGate) ActiveIdentities.Remove(physicalIdentity);
            vaultFileHandle?.Dispose();
            throw new VaultAlreadyOpenException();
        }
        catch
        {
            stream?.Dispose();
            lock (LeaseGate) ActiveIdentities.Remove(physicalIdentity);
            vaultFileHandle?.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        lock (LeaseGate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (FileStream stream in _lockFiles) stream.Dispose();
            _vaultFileHandle?.Dispose();
            _vaultFileHandle = null;
            foreach (string item in _identities) ActiveIdentities.Remove(item);
            _lockFiles.Clear();
            _identities.Clear();
        }
    }

    private static string GetLockDirectory()
    {
        string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData)) localData = Path.GetTempPath();
        string lockDirectory = Path.Combine(localData, "SQLitePass", "session-leases");
        Directory.CreateDirectory(lockDirectory);
        return lockDirectory;
    }

    private static class VaultFileIdentity
    {
        internal static string GetCanonicalPath(string path)
        {
            string canonicalPath = ResolveRealPath(Path.GetFullPath(path));
            return OperatingSystem.IsWindows() ? canonicalPath.ToUpperInvariant() : canonicalPath;
        }

        internal static SafeFileHandle Open(string path) =>
            File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        internal static string GetPhysicalIdentity(string path)
        {
            using SafeFileHandle handle = Open(path);
            return GetPhysicalIdentity(handle, path, out _);
        }

        internal static string GetPhysicalIdentity(SafeFileHandle handle, string fallbackPath, out bool hasBirthTime)
        {
            hasBirthTime = false;
            if (OperatingSystem.IsWindows())
            {
                if (GetFileInformationByHandle(handle, out ByHandleFileInformation info))
                {
                    ulong index = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
                    ulong created = ((ulong)(uint)info.CreationTime.dwHighDateTime << 32) | (uint)info.CreationTime.dwLowDateTime;
                    return $"win:{info.VolumeSerialNumber:x8}:{index:x16}:{created:x16}";
                }
                throw new IOException("Could not identify the vault file.", Marshal.GetExceptionForHR(Marshal.GetHRForLastWin32Error()));
            }

            // Hold the vault handle for the entire lease. Include birth time and mount ID as well
            // as inode because Linux may recycle an inode after an unlinked file is closed.
            if (OperatingSystem.IsLinux())
            {
                const uint physicalIdentityMask = 0x1fff;
                if (Statx(handle.DangerousGetHandle().ToInt32(), "", 0x1000, physicalIdentityMask, out StatxResult result) != 0 &&
                    Statx(-100, fallbackPath, 0, physicalIdentityMask, out result) != 0)
                    return "canonical:" + ResolveRealPath(fallbackPath);

                hasBirthTime = (result.Mask & 0x800) != 0;
                string mountId = (result.Mask & 0x1000) != 0 ? result.MountId.ToString("x16") : "unknown";
                string creationTime = hasBirthTime
                    ? $"{result.BirthTime.Seconds:x16}:{result.BirthTime.Nanoseconds:x8}"
                    : "unknown";
                return $"linux:{result.DeviceMajor:x8}:{result.DeviceMinor:x8}:{mountId}:{result.Inode:x16}:{creationTime}";
            }

            return "canonical:" + ResolveRealPath(fallbackPath);
        }

        private static string ResolveRealPath(string path)
        {
            if (!OperatingSystem.IsWindows())
            {
                IntPtr value = RealPath(path, IntPtr.Zero);
                if (value != IntPtr.Zero)
                {
                    try { return Marshal.PtrToStringUTF8(value) ?? Path.GetFullPath(path); }
                    finally { Free(value); }
                }
            }
            return Path.GetFullPath(path);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation information);

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
        private static extern int Statx(int directoryFileDescriptor, string path, int flags, uint mask, out StatxResult result);

        [StructLayout(LayoutKind.Sequential)]
        private struct StatxTimestamp
        {
            public long Seconds;
            public uint Nanoseconds;
            public int Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StatxResult
        {
            public uint Mask;
            public uint BlockSize;
            public ulong Attributes;
            public uint LinkCount;
            public uint UserId;
            public uint GroupId;
            public ushort Mode;
            public ushort Spare0;
            public ulong Inode;
            public ulong Size;
            public ulong Blocks;
            public ulong AttributesMask;
            public StatxTimestamp AccessTime;
            public StatxTimestamp BirthTime;
            public StatxTimestamp ChangeTime;
            public StatxTimestamp ModifyTime;
            public uint RDeviceMajor;
            public uint RDeviceMinor;
            public uint DeviceMajor;
            public uint DeviceMinor;
            public ulong MountId;
            public uint DirectIoMemoryAlignment;
            public uint DirectIoOffsetAlignment;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 12)] public ulong[] Spare;
        }

        [DllImport("libc", EntryPoint = "realpath", SetLastError = true)]
        private static extern IntPtr RealPath(string path, IntPtr resolvedPath);

        [DllImport("libc", EntryPoint = "free")]
        private static extern void Free(IntPtr pointer);
    }
}

public sealed class VaultAlreadyOpenException : IOException
{
    public VaultAlreadyOpenException() : base("This vault is already open in another SQLitePass window or process.") { }
}
