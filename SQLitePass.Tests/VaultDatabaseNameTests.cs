using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class VaultDatabaseNameTests
{
    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-database-name-" + Guid.NewGuid().ToString("N"));
        public Scratch() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            string root = System.IO.Path.GetFullPath(Path);
            if (!root.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(root).StartsWith("SQLitePass-database-name-", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing to remove an unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DatabaseNamePersistsAcrossReopenAndCanBeCleared()
    {
        using var scratch = new Scratch();
        string path = System.IO.Path.Combine(scratch.Path, "vault.kpd");
        using var master = new MasterKey("synthetic database name vault password");
        var settings = new AppSettings { EnableDualFileBackup = false };

        await using (var vault = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle Bin"))
        {
            Assert.Equal("vault", vault.Metadata.VaultName);
            await vault.Storage.SaveVaultNameAsync("Synthetic database Ω");
            Assert.Equal("Synthetic database Ω", (await vault.Storage.LoadVaultMetadataAsync())!.VaultName);
        }

        await using (var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false)))
        {
            Assert.NotNull(reopened);
            Assert.Equal("Synthetic database Ω", reopened!.Metadata.VaultName);
            await reopened.Storage.SaveVaultNameAsync(string.Empty);
        }

        await using var cleared = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false));
        Assert.NotNull(cleared);
        Assert.Equal(string.Empty, cleared!.Metadata.VaultName);
    }

    [Fact]
    public async Task DatabaseNameEnforcesItsBound()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("synthetic bounded database name password");
        await using var vault = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            vault.Storage.SaveVaultNameAsync(new string('x', VaultMetadata.MaximumVaultNameLength + 1)));
    }
}
