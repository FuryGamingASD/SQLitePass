using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task HistoricalOnlyIconSurvivesMaintenanceRestoreAndInterchange()
    {
        using var vault = await TestVault.Create();
        var icon = new PwCustomIcon { Name = "Synthetic historical icon", Data = [1, 2, 3], LastModificationTime = DateTime.UtcNow.AddDays(-30) };
        await vault.Storage.SaveCustomIconsAsync([icon]);
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "Current", CustomIconUuid = icon.Uuid, Password = "synthetic" };
        entry.History.Add(entry.CreateHistorySnapshot());
        entry.CustomIconUuid = Guid.Empty;
        try
        {
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            var report = await vault.Storage.InspectCustomIconMaintenanceAsync();
            Assert.Equal(1, Assert.Single(report.Items).ReferenceCount);
            var removal = await vault.Storage.RemoveUnusedCustomIconsAsync([icon.Uuid]);
            Assert.Equal([icon.Uuid], removal.SkippedReferenced);
            var prune = await vault.Storage.PruneUnusedCustomIconsAsync(DateTime.UtcNow);
            Assert.Equal([icon.Uuid], prune.SkippedReferenced);

            string kdbx = Path.Combine(vault.DirectoryPath, "history.kdbx");
            string xml = Path.Combine(vault.DirectoryPath, "history.xml");
            await vault.Storage.ExportKdbxAsync(kdbx, vault.Crypto, "synthetic exchange");
            await vault.Storage.ExportKeePassXmlAsync(xml, vault.Crypto);
            using var kdbxPlan = await KdbxImportService.ReadAsync(kdbx, "synthetic exchange");
            using var xmlPlan = ImportExportService.ImportKeePassXmlWithMetadata(await File.ReadAllTextAsync(xml), vault.Root.Id);
            foreach (var imported in new[] { Assert.Single(kdbxPlan.Entries), Assert.Single(xmlPlan.Entries) })
            {
                Assert.Equal(Guid.Empty, imported.CustomIconUuid);
                var previous = EntrySerialization.Deserialize(Assert.Single(imported.History).SnapshotJson);
                try { Assert.Equal(icon.Uuid, previous.CustomIconUuid); }
                finally { previous.ClearSecrets(); }
            }
            Assert.Contains(kdbxPlan.CustomIcons, item => item.Uuid == icon.Uuid);
            Assert.Contains(xmlPlan.CustomIcons, item => item.Uuid == icon.Uuid);

            using var master = new MasterKey("synthetic imported vault");
            var importedKdbx = await KdbxImportService.CreateNewVaultAsync(kdbxPlan,
                Path.Combine(vault.DirectoryPath, "imported.kpd"), master,
                new AppSettings { EnableDualFileBackup = false }, "General", "Recycle bin");
            await using var kdbxVault = importedKdbx.Session;
            var kdbxEntry = Assert.Single(await kdbxVault.Storage.LoadEntriesAsync(null, kdbxVault.Crypto));
            try
            {
                var previous = EntrySerialization.Deserialize(Assert.Single(kdbxEntry.History).SnapshotJson);
                try { Assert.Equal(icon.Uuid, previous.CustomIconUuid); }
                finally { previous.ClearSecrets(); }
                Assert.Equal(1, Assert.Single((await kdbxVault.Storage.InspectCustomIconMaintenanceAsync()).Items).ReferenceCount);
            }
            finally { kdbxEntry.ClearSecrets(); }

            using var importedVault = await TestVault.Create();
            await importedVault.Storage.ImportEntriesAsync(xmlPlan.Entries, importedVault.Root.Id, importedVault.Crypto,
                sourceGroups: xmlPlan.Groups, sourceCustomIcons: xmlPlan.CustomIcons);
            var stored = Assert.Single(await importedVault.Storage.LoadEntriesAsync(null, importedVault.Crypto));
            try
            {
                var previous = EntrySerialization.Deserialize(Assert.Single(stored.History).SnapshotJson);
                try
                {
                    stored.CustomIconUuid = previous.CustomIconUuid;
                    await importedVault.Storage.SaveEntryAsync(stored, importedVault.Crypto);
                    Assert.Equal(icon.Uuid, (await importedVault.Storage.InspectCustomIconMaintenanceAsync()).Items.Single().Uuid);
                }
                finally { previous.ClearSecrets(); }
            }
            finally { stored.ClearSecrets(); }
        }
        finally { entry.ClearSecrets(); icon.Clear(); }
    }

    [Fact]
    public async Task MissingHistoricalIconRejectsImportAndKdbxExport()
    {
        using var vault = await TestVault.Create();
        var entry = new PwEntry { GroupId = vault.Root.Id, Title = "Synthetic", CustomIconUuid = Guid.NewGuid() };
        entry.History.Add(entry.CreateHistorySnapshot());
        entry.CustomIconUuid = Guid.Empty;
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => vault.Storage.ImportEntriesAsync([entry], vault.Root.Id, vault.Crypto));
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            string path = Path.Combine(vault.DirectoryPath, "invalid.kdbx");
            await Assert.ThrowsAsync<InvalidDataException>(() => vault.Storage.ExportKdbxAsync(path, vault.Crypto, "synthetic exchange"));
            Assert.False(File.Exists(path));
        }
        finally { entry.ClearSecrets(); }
    }
}
