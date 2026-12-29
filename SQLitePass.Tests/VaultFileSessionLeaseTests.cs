using System.Runtime.InteropServices;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class VaultFileSessionLeaseTests
{
    [Fact]
    public void SameVaultCannotBeLeasedByTwoWindows()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-vault-lease-").FullName;
        string path = Path.Combine(directory, "vault.kpd");
        File.WriteAllText(path, "synthetic vault marker");
        try
        {
            using (VaultFileSessionLease.Acquire(path))
                Assert.Throws<VaultAlreadyOpenException>(() => VaultFileSessionLease.Acquire(path));

            using VaultFileSessionLease reopened = VaultFileSessionLease.Acquire(path);
        }
        finally { DeleteDirectory(directory); }
    }

    [Fact]
    public void PhysicalFileAliasesShareALeaseWhileCopiedFilesRemainIndependent()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-vault-alias-").FullName;
        string original = Path.Combine(directory, "original.kpd");
        string hardLink = Path.Combine(directory, "alias.kpd");
        string copy = Path.Combine(directory, "copy.kpd");
        File.WriteAllText(original, "synthetic vault marker");
        File.Copy(original, copy);
        try
        {
            if (CreateHardLink(hardLink, original))
            {
                using VaultFileSessionLease lease = VaultFileSessionLease.Acquire(original);
                Assert.Throws<VaultAlreadyOpenException>(() => VaultFileSessionLease.Acquire(hardLink));
            }

            using VaultFileSessionLease first = VaultFileSessionLease.Acquire(original);
            using VaultFileSessionLease second = VaultFileSessionLease.Acquire(copy);
            Assert.NotEqual(first.Identity, second.Identity);
            Assert.NotEqual(first.LocalPreferenceId, second.LocalPreferenceId);
        }
        finally { DeleteDirectory(directory); }
    }

    [Fact]
    public void NewlyCreatedVaultLeaseAddsThePhysicalIdentityBeforeItIsShared()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-vault-created-lease-").FullName;
        string original = Path.Combine(directory, "new-vault.kpd");
        string hardLink = Path.Combine(directory, "alias.kpd");
        try
        {
            using VaultFileSessionLease lease = VaultFileSessionLease.Acquire(original);
            File.WriteAllText(original, "synthetic vault marker");
            lease.RefreshPhysicalIdentity();
            if (CreateHardLink(hardLink, original))
                Assert.Throws<VaultAlreadyOpenException>(() => VaultFileSessionLease.Acquire(hardLink));
        }
        finally { DeleteDirectory(directory); }
    }

    [Fact]
    public void ReplacingThePathInvalidatesTheOriginalPhysicalLease()
    {
        string directory = Directory.CreateTempSubdirectory("SQLitePass-vault-replaced-").FullName;
        string original = Path.Combine(directory, "vault.kpd");
        string replacement = Path.Combine(directory, "replacement.kpd");
        File.WriteAllText(original, "synthetic original vault marker");
        File.Copy(original, replacement);
        try
        {
            using VaultFileSessionLease lease = VaultFileSessionLease.Acquire(original);
            Assert.True(lease.IsCurrentFileIdentity);
            File.Move(replacement, original, overwrite: true);
            Assert.False(lease.IsCurrentFileIdentity);
        }
        finally { DeleteDirectory(directory); }
    }

    private static bool CreateHardLink(string linkPath, string existingPath)
    {
        try
        {
            if (OperatingSystem.IsWindows()) return CreateHardLinkWindows(linkPath, existingPath, IntPtr.Zero);
            return LinkUnix(existingPath, linkPath) == 0;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
    }

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkWindows(string fileName, string existingFileName, IntPtr securityAttributes);

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int LinkUnix(string existingPath, string newPath);
}
