using System.Text;
using System.Text.Json;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class VaultDefaultUserNameTests
{
    [Fact]
    public async Task DefaultUserNameIsEncryptedPersistsAcrossReopenAndCanBeCleared()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SQLitePass-default-user-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "vault.kpd");
        const string defaultUserName = "synthetic-default-user@example.invalid";
        using var master = new MasterKey("synthetic default username vault password");
        using var replacement = new MasterKey("synthetic replacement default username password");
        var settings = new AppSettings { EnableDualFileBackup = false };
        try
        {
            await using (var vault = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle Bin"))
            {
                await vault.Storage.SaveDefaultUserNameAsync(defaultUserName);
                vault.Metadata.DefaultUserName = defaultUserName;
                Assert.Equal(defaultUserName, await vault.Storage.LoadDefaultUserNameAsync());
                var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto, includeDetails: false);
                Assert.Equal(defaultUserName, snapshot.Metadata.DefaultUserName);
                Assert.DoesNotContain(defaultUserName, Encoding.Latin1.GetString(await File.ReadAllBytesAsync(path)));
                await vault.ChangeCredentialAsync(master, replacement);
                Assert.Equal(defaultUserName, vault.Metadata.DefaultUserName);
            }

            await using (var reopened = await VaultSession.OpenAsync(path, replacement, settings, () => Task.FromResult(false)))
            {
                Assert.NotNull(reopened);
                Assert.Equal(defaultUserName, reopened!.Metadata.DefaultUserName);
                await reopened.Storage.SaveDefaultUserNameAsync(string.Empty);
                reopened.Metadata.DefaultUserName = string.Empty;
                Assert.Equal(string.Empty, await reopened.Storage.LoadDefaultUserNameAsync());
            }

            await using var cleared = await VaultSession.OpenAsync(path, replacement, settings, () => Task.FromResult(false));
            Assert.NotNull(cleared);
            Assert.Equal(string.Empty, cleared!.Metadata.DefaultUserName);
        }
        finally
        {
            string root = Path.GetFullPath(directory);
            if (!root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(root).StartsWith("SQLitePass-default-user-", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DefaultUserNameEnforcesItsBoundAndOldMetadataDefaultsToEmpty()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SQLitePass-default-user-bound-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        using var master = new MasterKey("synthetic default username bound password");
        try
        {
            await using var vault = await VaultSession.CreateAsync(Path.Combine(directory, "vault.kpd"), master,
                new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => vault.Storage.SaveDefaultUserNameAsync(new string('x', 1025)));

            var oldMetadata = JsonSerializer.Deserialize<VaultMetadata>("{\"VaultId\":\"11111111-1111-1111-1111-111111111111\"}");
            Assert.NotNull(oldMetadata);
            Assert.Null(oldMetadata!.DefaultUserNameProtected);
            Assert.Equal(string.Empty, oldMetadata.DefaultUserName);
        }
        finally
        {
            string root = Path.GetFullPath(directory);
            if (!root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(root).StartsWith("SQLitePass-default-user-bound-", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task VaultsWithoutTheOptionalMetadataPropertyStillAuthenticate()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SQLitePass-default-user-legacy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "vault.kpd");
        using var master = new MasterKey("synthetic legacy default username password");
        var settings = new AppSettings { EnableDualFileBackup = false };
        try
        {
            await using (var created = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle Bin"))
            {
                using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
                    new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT metadata FROM sp_metadata WHERE singleton=1";
                string json = (string)command.ExecuteScalar()!;
                Assert.DoesNotContain("DefaultUserNameProtected", json);
            }
            await using var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false));
            Assert.NotNull(reopened);
            Assert.Equal(string.Empty, reopened!.Metadata.DefaultUserName);
        }
        finally
        {
            string root = Path.GetFullPath(directory);
            if (!root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(root).StartsWith("SQLitePass-default-user-legacy-", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected test directory.");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
