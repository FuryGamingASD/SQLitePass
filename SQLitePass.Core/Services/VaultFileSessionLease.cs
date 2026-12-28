using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SQLitePass.Core.Services;

/// <summary>Prevents SQLitePass UI instances from opening the same physical vault twice.</summary>
public sealed class VaultFileSessionLease : IDisposable
{
    private static readonly object LeaseGate = new();
    private static readonly HashSet<string> ActiveIdentities = new(StringComparer.Ordinal);
    private readonly HashSet<string> _identities;
    private readonly List<FileStream> _lockFiles;
    private bool _disposed;
    public string Identity { get; }
    public Guid LocalPreferenceId { get; }

    private VaultFileSessionLease(IEnumerable<string> identities, List<FileStream> lockFiles, string identity)
    {
        _identities = identities.ToHashSet(StringComparer.Ordinal);
        _lockFiles = lockFiles;
        Identity = identity;
        LocalPreferenceId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));
    }

    public static VaultFileSessionLease Acquire(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string identity = VaultFileIdentity.GetCanonicalPath(path);
        string[] identities = VaultFileIdentity.GetLockIdentities(path, identity)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ToArray();
        string lockDirectory = GetLockDirectory();
        var acquired = new List<FileStream>(identities.Length);
        lock (LeaseGate)
        {
            if (identities.Any(ActiveIdentities.Contains)) throw new VaultAlreadyOpenException();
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
            return new VaultFileSessionLease(identities, acquired, identity);
        }
        catch (IOException)
        {
            foreach (FileStream stream in acquired) stream.Dispose();
            lock (LeaseGate) foreach (string item in identities) ActiveIdentities.Remove(item);
            throw new VaultAlreadyOpenException();
        }
        catch
        {
            foreach (FileStream stream in acquired) stream.Dispose();
            lock (LeaseGate) foreach (string item in identities) ActiveIdentities.Remove(item);
            throw;
        }
    }

    /// <summary>Adds the physical file identity after a newly-created vault file appears.</summary>
    public void RefreshPhysicalIdentity()
    {
        string physicalIdentity = "file:" + VaultFileIdentity.GetPhysicalIdentity(Identity);
        lock (LeaseGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_identities.Contains(physicalIdentity)) return;
            if (!ActiveIdentities.Add(physicalIdentity)) throw new VaultAlreadyOpenException();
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
                stream = null;
            }
        }
        catch (IOException)
        {
            stream?.Dispose();
            lock (LeaseGate) ActiveIdentities.Remove(physicalIdentity);
            throw new VaultAlreadyOpenException();
        }
        catch
        {
            stream?.Dispose();
            lock (LeaseGate) ActiveIdentities.Remove(physicalIdentity);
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

        internal static IEnumerable<string> GetLockIdentities(string path, string canonicalPath)
        {
            yield return "path:" + canonicalPath;
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath)) yield break;
            yield return "file:" + GetPhysicalIdentity(fullPath);
        }

        internal static string GetPhysicalIdentity(string fullPath)
        {
            if (OperatingSystem.IsWindows())
            {
                using SafeFileHandle handle = File.OpenHandle(fullPath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                if (GetFileInformationByHandle(handle, out ByHandleFileInformation info))
                {
                    ulong index = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
                    return $"win:{info.VolumeSerialNumber:x8}:{index:x16}";
                }
                throw new IOException("Could not identify the vault file.", Marshal.GetExceptionForHR(Marshal.GetHRForLastWin32Error()));
            }

            if (OperatingSystem.IsLinux() && Statx(-100, fullPath, 0, 0x7ff, out StatxResult result) == 0)
                return $"linux:{result.DeviceMajor:x8}:{result.DeviceMinor:x8}:{result.Inode:x16}";

            return "canonical:" + ResolveRealPath(fullPath);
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
            public uint DeviceMajor;
            public uint DeviceMinor;
            public uint RDeviceMajor;
            public uint RDeviceMinor;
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
