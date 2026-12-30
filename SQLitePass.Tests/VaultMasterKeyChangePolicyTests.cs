using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class VaultMasterKeyChangePolicyTests
{
    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("SQLitePass-master-key-policy-").FullName;

        public void Dispose()
        {
            string resolved = System.IO.Path.GetFullPath(Path);
            if (!resolved.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(resolved).StartsWith("SQLitePass-master-key-policy-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }

    [Fact]
    public async Task PolicyPersistsAtomicallyAndRoundTripsThroughKdbxAndXml()
    {
        using var scratch = new Scratch();
        using var original = new MasterKey("Synthetic master-key-policy original");
        string vaultPath = Path.Combine(scratch.Path, "policy.kpd");
        await using var session = await VaultSession.CreateAsync(vaultPath, original,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle bin");
        var root = (await session.Storage.LoadAllGroupsAsync(session.Crypto)).Single(group => group.IsRoot);

        await session.Storage.SaveVaultDefaultsAsync("", root, session.Crypto,
            masterKeyChangeRec: 0, masterKeyChangeForce: 42, masterKeyChangeForceOnce: true,
            maintenanceHistoryDays: 42, databaseColor: "#123456",
            memoryProtection: PwStandardFieldProtection.Title | PwStandardFieldProtection.Password);
        var stored = await session.Storage.LoadVaultMetadataAsync();
        Assert.Equal(0, stored!.KeePassMasterKeyChangeRec);
        Assert.Equal(42, stored.KeePassMasterKeyChangeForce);
        Assert.True(stored.KeePassMasterKeyChangeForceOnce);
        Assert.Equal(42, stored.KeePassMaintenanceHistoryDays);
        Assert.Equal("#123456", stored.KeePassDatabaseColor);
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password, stored.KeePassMemoryProtection);
        Assert.NotNull(stored.KeePassMasterKeyChanged);

        string kdbxPath = Path.Combine(scratch.Path, "policy.kdbx");
        string xmlPath = Path.Combine(scratch.Path, "policy.xml");
        await session.Storage.ExportKdbxAsync(kdbxPath, session.Crypto, "Synthetic policy export");
        await session.Storage.ExportKeePassXmlAsync(xmlPath, session.Crypto);
        using (var kdbx = await KdbxImportService.ReadAsync(kdbxPath, "Synthetic policy export"))
        {
            Assert.Equal(0, kdbx.MasterKeyChangeRec);
            Assert.Equal(42, kdbx.MasterKeyChangeForce);
            Assert.True(kdbx.MasterKeyChangeForceOnce);
            Assert.NotNull(kdbx.MasterKeyChanged);
            Assert.Equal(42, kdbx.MaintenanceHistoryDays);
            Assert.Equal("#123456", kdbx.DatabaseColor);
            Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password, kdbx.MemoryProtection);
        }
        using (var xml = ImportExportService.ImportKeePassXmlWithMetadata(await File.ReadAllTextAsync(xmlPath), root.Id))
        {
            var metadata = Assert.IsType<KeePassXmlImportMetadata>(xml.SourceMetadata);
            Assert.Equal(0, metadata.MasterKeyChangeRec);
            Assert.Equal(42, metadata.MasterKeyChangeForce);
            Assert.True(metadata.MasterKeyChangeForceOnce);
            Assert.NotNull(metadata.MasterKeyChanged);
            Assert.Equal(42, metadata.MaintenanceHistoryDays);
            Assert.Equal("#123456", metadata.DatabaseColor);
            Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password, metadata.MemoryProtection);
        }

        using var replacement = new MasterKey("Synthetic master-key-policy replacement");
        DateTime changedBefore = stored.KeePassMasterKeyChanged!.Value;
        await session.ChangeCredentialAsync(original, replacement);
        Assert.False(session.Metadata.KeePassMasterKeyChangeForceOnce);
        Assert.Equal(0, session.Metadata.KeePassMasterKeyChangeRec);
        Assert.Equal(42, session.Metadata.KeePassMasterKeyChangeForce);
        Assert.True(session.Metadata.KeePassMasterKeyChanged >= changedBefore);
        var afterRotation = await session.Storage.LoadVaultMetadataAsync();
        Assert.False(afterRotation!.KeePassMasterKeyChangeForceOnce);
        Assert.Equal(0, afterRotation.KeePassMasterKeyChangeRec);
        Assert.Equal(42, afterRotation.KeePassMasterKeyChangeForce);
        Assert.Equal(42, afterRotation.KeePassMaintenanceHistoryDays);
        Assert.Equal("#123456", afterRotation.KeePassDatabaseColor);
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password, afterRotation.KeePassMemoryProtection);
        await using var reopened = await VaultSession.OpenAsync(vaultPath, replacement,
            new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(false));
        Assert.NotNull(reopened);
        Assert.False(reopened!.Metadata.KeePassMasterKeyChangeForceOnce);
        Assert.Equal(42, reopened.Metadata.KeePassMaintenanceHistoryDays);
        Assert.Equal("#123456", reopened.Metadata.KeePassDatabaseColor);
        Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Password, reopened.Metadata.KeePassMemoryProtection);
        await Assert.ThrowsAsync<System.Security.Cryptography.CryptographicException>(() => VaultSession.OpenAsync(vaultPath,
            original, new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(false)));

        string rotatedPath = Path.Combine(scratch.Path, "rotated.kdbx");
        string rotatedXmlPath = Path.Combine(scratch.Path, "rotated.xml");
        await session.Storage.ExportKdbxAsync(rotatedPath, session.Crypto, "Synthetic rotated policy export");
        using var rotated = await KdbxImportService.ReadAsync(rotatedPath, "Synthetic rotated policy export");
        Assert.False(rotated.MasterKeyChangeForceOnce);
        await session.Storage.ExportKeePassXmlAsync(rotatedXmlPath, session.Crypto);
        using (var rotatedXml = ImportExportService.ImportKeePassXmlWithMetadata(await File.ReadAllTextAsync(rotatedXmlPath), root.Id))
        {
            var metadata = Assert.IsType<KeePassXmlImportMetadata>(rotatedXml.SourceMetadata);
            Assert.False(metadata.MasterKeyChangeForceOnce);
            Assert.Equal(0, metadata.MasterKeyChangeRec);
            Assert.Equal(42, metadata.MasterKeyChangeForce);
        }

        await session.Storage.SaveMasterKeyChangePolicyAsync(-1, -1, false, session.Crypto);
        string neverPath = Path.Combine(scratch.Path, "never.kdbx");
        await session.Storage.ExportKdbxAsync(neverPath, session.Crypto, "Synthetic never policy export");
        using var never = await KdbxImportService.ReadAsync(neverPath, "Synthetic never policy export");
        Assert.Equal(-1, never.MasterKeyChangeRec);
        Assert.Equal(-1, never.MasterKeyChangeForce);
        Assert.False(never.MasterKeyChangeForceOnce);
    }

    [Fact]
    public async Task InvalidPolicyCannotPartiallySaveVaultDefaults()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic invalid master-key-policy");
        await using var session = await VaultSession.CreateAsync(Path.Combine(scratch.Path, "invalid.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle bin");
        var root = (await session.Storage.LoadAllGroupsAsync(session.Crypto)).Single(group => group.IsRoot);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.Storage.SaveVaultDefaultsAsync(
            "must-not-save", root, session.Crypto, description: "must not save", masterKeyChangeRec: -2));

        var metadata = await session.Storage.LoadVaultMetadataAsync();
        Assert.Equal(string.Empty, await session.Storage.LoadDefaultUserNameAsync());
        Assert.Null(metadata!.DescriptionProtected);
        Assert.Null(metadata.KeePassMasterKeyChangeRec);
        Assert.Null(metadata.KeePassMasterKeyChangeForce);
    }
}
