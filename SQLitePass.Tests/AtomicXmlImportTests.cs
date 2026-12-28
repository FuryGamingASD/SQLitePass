using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    [Fact]
    public async Task KeePassXmlFilePlanPreservesRecycleHierarchyAndNavigationAtomically()
    {
        using var vault = await TestVault.Create();
        Guid activeGroup = Guid.NewGuid(), activeEntry = Guid.NewGuid();
        Guid deletedGroup = Guid.NewGuid(), deletedEntry = Guid.NewGuid();
        string xml = KeePassXml($"""
            <Group><UUID>{Uuid(Guid.NewGuid())}</UUID><Name>Root</Name>
              <Group><UUID>{Uuid(activeGroup)}</UUID><Name>Active</Name><LastTopVisibleEntry>{Uuid(activeEntry)}</LastTopVisibleEntry>
                <Entry><UUID>{Uuid(activeEntry)}</UUID><String><Key>Title</Key><Value>Active entry</Value></String></Entry>
              </Group>
              <Group><UUID>{Uuid(vault.Trash.Id)}</UUID><Name>Recycle Bin</Name>
                <Group><UUID>{Uuid(deletedGroup)}</UUID><Name>Deleted</Name><LastTopVisibleEntry>{Uuid(deletedEntry)}</LastTopVisibleEntry>
                  <Entry><UUID>{Uuid(deletedEntry)}</UUID><String><Key>Title</Key><Value>Deleted entry</Value></String></Entry>
                </Group>
              </Group>
            </Group>
            """, $"<RecycleBinEnabled>True</RecycleBinEnabled><RecycleBinUUID>{Uuid(vault.Trash.Id)}</RecycleBinUUID>");
        string path = Path.Combine(vault.DirectoryPath, "source.xml");
        await File.WriteAllTextAsync(path, xml);
        using var plan = await ImportExportService.ImportFromFilePlanAsync(path, VaultImportFormat.KeePassXml, vault.Root.Id);
        Assert.Equal(activeGroup, Assert.Single(plan.Groups).SourceKeePassUuid);
        Assert.Equal(deletedGroup, Assert.Single(plan.RecycleBinGroups).SourceKeePassUuid);
        var result = await vault.Storage.ImportEntriesAsync(plan.Entries, vault.Root.Id, vault.Crypto,
            sourceGroups: plan.Groups, sourceCustomIcons: plan.CustomIcons,
            recycleBinEntries: plan.RecycleBinEntries, recycleBinGroups: plan.RecycleBinGroups);
        Assert.Equal(2, result.EntriesImported);
        Assert.Equal(2, result.GroupsCreated);
        var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
        try
        {
            var active = Assert.Single(snapshot.Groups, g => g.Name == "Active");
            var deleted = Assert.Single(snapshot.Groups, g => g.Name == "Deleted");
            Assert.Equal(vault.Root.Id, active.ParentId);
            Assert.Equal(vault.Trash.Id, deleted.ParentId);
            Assert.Equal(Assert.Single(snapshot.Entries, e => e.Title == "Active entry").Id, active.KeePassLastTopVisibleEntryId);
            Assert.Equal(Assert.Single(snapshot.Entries, e => e.Title == "Deleted entry").Id, deleted.KeePassLastTopVisibleEntryId);
        }
        finally { snapshot.Entries.ForEach(e => e.ClearSecrets()); }
    }

    [Fact]
    public async Task ImportRollsBackActiveAndRecycleChangesWhenRecycleNavigationFails()
    {
        using var vault = await TestVault.Create();
        var active = new PwEntry { Title = "Active", SourceGroupSegments = ["Active group"] };
        var deleted = new PwEntry { Title = "Deleted", SourceGroupSegments = ["Deleted group"] };
        var icon = new PwCustomIcon { Name = "Synthetic", Data = [1, 2, 3] };
        var badGroup = new VaultImportGroup(["Deleted group"], SourceKeePassUuid: Guid.NewGuid(),
            LastTopVisibleEntrySourceKeePassUuid: Guid.NewGuid());
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => vault.Storage.ImportEntriesAsync([active], vault.Root.Id,
                vault.Crypto, sourceCustomIcons: [icon], recycleBinEntries: [deleted], recycleBinGroups: [badGroup]));
            var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
            Assert.Empty(snapshot.Entries);
            Assert.Equal(2, snapshot.Groups.Count);
            Assert.Empty(snapshot.Metadata.CustomIcons);
        }
        finally { active.ClearSecrets(); deleted.ClearSecrets(); icon.Clear(); }
    }

    [Fact]
    public async Task ImportCancellationBeforeCommitRollsBackBothDestinations()
    {
        using var vault = await TestVault.Create();
        using var cancellation = new CancellationTokenSource();
        var active = new PwEntry { Title = "Active", SourceGroupSegments = ["Active group"] };
        var deleted = new PwEntry { Title = "Deleted", SourceGroupSegments = ["Deleted group"] };
        var progress = new CancelOnImportComplete(cancellation);
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vault.Storage.ImportEntriesAsync([active],
                vault.Root.Id, vault.Crypto, cancellation.Token, progress, recycleBinEntries: [deleted]));
            var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
            Assert.Empty(snapshot.Entries);
            Assert.Equal(2, snapshot.Groups.Count);
        }
        finally { active.ClearSecrets(); deleted.ClearSecrets(); }
    }

    [Fact]
    public async Task ImportRejectsDuplicateSourceEntryIdsAcrossDestinations()
    {
        using var vault = await TestVault.Create();
        Guid id = Guid.NewGuid();
        var active = new PwEntry { Title = "Active", SourceKeePassUuid = id };
        var deleted = new PwEntry { Title = "Deleted", SourceKeePassUuid = id };
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => vault.Storage.ImportEntriesAsync([active],
                vault.Root.Id, vault.Crypto, recycleBinEntries: [deleted]));
            var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
            Assert.Empty(snapshot.Entries);
        }
        finally { active.ClearSecrets(); deleted.ClearSecrets(); }
    }

    [Fact]
    public async Task ImportPreservesSourceEntryTimestamps()
    {
        using var vault = await TestVault.Create();
        var updated = new DateTime(2021, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        var entry = new PwEntry { Title = "Synthetic", CreatedAt = updated.AddDays(-1), UpdatedAt = updated };
        try
        {
            await vault.Storage.ImportEntriesAsync([entry], vault.Root.Id, vault.Crypto);
            var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
            try
            {
                var restored = Assert.Single(snapshot.Entries);
                Assert.Equal(entry.CreatedAt, restored.CreatedAt);
                Assert.Equal(updated, restored.UpdatedAt);
            }
            finally { snapshot.Entries.ForEach(e => e.ClearSecrets()); }
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task ImportCommitFailureRollsBackActiveAndRecycleChanges()
    {
        using var vault = await TestVault.Create();
        var active = new PwEntry { Title = "Active", SourceGroupSegments = ["Active group"] };
        var deleted = new PwEntry { Title = "Deleted", SourceGroupSegments = ["Deleted group"] };
        vault.Storage.SimulateIoFailure = stage =>
        {
            if (stage == VaultIoStage.BeforeCommit) throw new IOException("Synthetic commit failure");
        };
        try
        {
            await Assert.ThrowsAsync<IOException>(() => vault.Storage.ImportEntriesAsync([active], vault.Root.Id,
                vault.Crypto, recycleBinEntries: [deleted]));
            vault.Storage.SimulateIoFailure = null;
            var snapshot = await vault.Storage.LoadSnapshotAsync(vault.Crypto);
            Assert.Empty(snapshot.Entries);
            Assert.Equal(2, snapshot.Groups.Count);
        }
        finally { vault.Storage.SimulateIoFailure = null; active.ClearSecrets(); deleted.ClearSecrets(); }
    }

    private sealed class CancelOnImportComplete(CancellationTokenSource cancellation) : IProgress<VaultImportProgress>
    {
        public void Report(VaultImportProgress value)
        {
            if (value.Completed == value.Total) cancellation.Cancel();
        }
    }
}
