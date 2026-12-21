using System.Text;
using System.Text.Json;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class VaultDescriptionTests
{
    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-description-" + Guid.NewGuid().ToString("N"));
        public Scratch() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            string root = System.IO.Path.GetFullPath(Path);
            if (!root.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(root).StartsWith("SQLitePass-description-", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing to remove an unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DescriptionIsEncryptedPersistsAcrossReopenAndRekeyAndCanBeCleared()
    {
        using var scratch = new Scratch();
        string path = System.IO.Path.Combine(scratch.Path, "vault.kpd");
        const string description = "Synthetic private database description Ω";
        using var original = new MasterKey("synthetic description vault password");
        using var replacement = new MasterKey("synthetic replacement description password");
        var settings = new AppSettings { EnableDualFileBackup = false };

        await using (var vault = await VaultSession.CreateAsync(path, original, settings, "General", "Recycle Bin"))
        {
            await vault.Storage.SaveDescriptionAsync(description);
            vault.Metadata.Description = description;
            Assert.Equal(description, await vault.Storage.LoadDescriptionAsync());
            Assert.Equal(description, (await vault.Storage.LoadSnapshotAsync(vault.Crypto, includeDetails: false)).Metadata.Description);
            Assert.DoesNotContain(description, Encoding.Latin1.GetString(await File.ReadAllBytesAsync(path)));

            await vault.ChangeCredentialAsync(original, replacement);
            Assert.Equal(description, vault.Metadata.Description);
            Assert.Equal(description, await vault.Storage.LoadDescriptionAsync());
        }

        await using (var reopened = await VaultSession.OpenAsync(path, replacement, settings, () => Task.FromResult(false)))
        {
            Assert.NotNull(reopened);
            Assert.Equal(description, reopened!.Metadata.Description);
            await reopened.Storage.SaveDescriptionAsync(string.Empty);
            reopened.Metadata.Description = string.Empty;
        }

        await using var cleared = await VaultSession.OpenAsync(path, replacement, settings, () => Task.FromResult(false));
        Assert.NotNull(cleared);
        Assert.Equal(string.Empty, cleared!.Metadata.Description);
        Assert.DoesNotContain("DescriptionProtected", JsonSerializer.Serialize(new VaultMetadata()));
    }

    [Fact]
    public async Task DescriptionEnforcesItsBoundAndOldMetadataDefaultsToEmpty()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("synthetic bounded description password");
        await using var vault = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            vault.Storage.SaveDescriptionAsync(new string('x', VaultMetadata.MaximumDescriptionLength + 1)));
        var oldMetadata = JsonSerializer.Deserialize<VaultMetadata>("{\"VaultId\":\"11111111-1111-1111-1111-111111111111\"}");
        Assert.NotNull(oldMetadata);
        Assert.Null(oldMetadata!.DescriptionProtected);
        Assert.Equal(string.Empty, oldMetadata.Description);
    }
}
