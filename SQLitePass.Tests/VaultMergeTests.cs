using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class VaultMergeTests
{
    private sealed class MergeVaultSet : IAsyncDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "SQLitePass-merge-tests-" + Guid.NewGuid().ToString("N"));
        private readonly MasterKey _master = new("synthetic-merge-test-key");
        private readonly AppSettings _settings = new() { EnableDualFileBackup = false };

        private MergeVaultSet() { }

        public VaultSession Base { get; private set; } = null!;
        public VaultSession Source { get; private set; } = null!;
        public VaultSession Destination { get; set; } = null!;
        public Guid GeneralGroupId { get; private set; }
        public Guid RecycleBinId { get; private set; }
        public Guid FirstFolderId { get; private set; }
        public Guid SecondFolderId { get; private set; }
        public Guid NestedFolderId { get; private set; }
        public Guid EntryId { get; private set; }
        public Guid ReferenceEntryId { get; private set; }
        public Guid IconId { get; private set; }
        public MasterKey Master => _master;
        public AppSettings Settings => _settings;

        public static async Task<MergeVaultSet> CreateAsync(bool seedEntry = true, bool seedEntryInFirstFolder = false,
            bool seedEntryInRecycleBin = false, bool seedIcon = false, bool seedRecycleIntegration = false,
            bool seedGroupInRecycleBin = false)
        {
            var set = new MergeVaultSet();
            Directory.CreateDirectory(set._directory);
            var kdf = new KdfParameters(1, 8192, 1);
            set.Base = await VaultSession.CreateAsync(Path.Combine(set._directory, "base.kpd"), set._master,
                set._settings, "General", "Recycle Bin", kdfParameters: kdf);
            List<PwGroup> groups = await set.Base.Storage.LoadAllGroupsAsync(set.Base.Crypto);
            PwGroup root = groups.Single(group => group.IsRoot);
            PwGroup trash = groups.Single(group => group.IsRecycleBin);
            PwGroup general = groups.Single(group => group.ParentId == root.Id && group.Id != trash.Id);
            set.GeneralGroupId = general.Id;
            set.RecycleBinId = trash.Id;
            var first = new PwGroup { Name = "Folder A", ParentId = general.Id };
            var second = new PwGroup { Name = "Folder B", ParentId = general.Id };
            await set.Base.Storage.SaveGroupsBatchAsync([first, second], set.Base.Crypto);
            set.FirstFolderId = first.Id;
            set.SecondFolderId = second.Id;
            Guid entryGroupId = seedRecycleIntegration ? Guid.NewGuid() : first.Id;
            set.NestedFolderId = entryGroupId;
            if (seedRecycleIntegration)
                await set.Base.Storage.SaveGroupAsync(new PwGroup { Id = entryGroupId, Name = "Nested folder", ParentId = first.Id }, set.Base.Crypto);
            if (seedEntry)
            {
                var entry = new PwEntry
                {
                    GroupId = seedRecycleIntegration ? entryGroupId : seedEntryInFirstFolder ? first.Id : general.Id,
                    Title = "Synthetic merge title",
                    UserName = "merge-user",
                    Password = "source-secret-fixture",
                    Url = "https://merge.invalid",
                    Notes = "synthetic private note",
                    AutoTypeEnabled = seedRecycleIntegration
                };
                if (seedRecycleIntegration)
                {
                    entry.CustomFields.Add(new PwCustomField
                    {
                        Key = "TimeOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQ", IsProtected = true
                    });
                    entry.CustomFields.Add(new PwCustomField
                    {
                        Key = "HmacOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", IsProtected = true
                    });
                }
                await set.Base.Storage.SaveEntryAsync(entry, set.Base.Crypto);
                set.EntryId = entry.Id;
                if (seedEntryInRecycleBin)
                    await set.Base.Storage.TrashEntryAsync(entry.Id, entry.Revision, "Recycle Bin", set.Base.Crypto);
                if (seedRecycleIntegration)
                {
                    var reference = new PwEntry
                    {
                        GroupId = general.Id,
                        Title = "Synthetic active reference",
                        AutoTypeEnabled = true,
                        AutoTypeSequence = "{REF:P@T:Synthetic merge title}"
                    };
                    await set.Base.Storage.SaveEntryAsync(reference, set.Base.Crypto);
                    set.ReferenceEntryId = reference.Id;
                }
            }
            if (seedIcon)
            {
                var icon = new PwCustomIcon { Name = "Synthetic icon", Data = [1, 2, 3, 4] };
                set.IconId = icon.Uuid;
                await set.Base.Storage.SaveCustomIconsAsync([icon]);
                icon.Clear();
            }
            if (seedGroupInRecycleBin)
            {
                PwGroup groupToRecycle = (await set.Base.Storage.LoadAllGroupsAsync(set.Base.Crypto))
                    .Single(group => group.Id == first.Id);
                await set.Base.Storage.TrashGroupAsync(groupToRecycle.Id, groupToRecycle.Revision, "Recycle Bin", set.Base.Crypto);
                ClearGroup(groupToRecycle);
            }
            await set.CreateBranchAsync("source.kpd", source: true);
            await set.CreateBranchAsync("destination.kpd", source: false);
            foreach (PwGroup group in groups) ClearGroup(group);
            return set;
        }

        private async Task CreateBranchAsync(string fileName, bool source)
        {
            VaultSnapshot snapshot = await SnapshotForBranchAsync();
            VaultMetadata metadata = JsonSerializer.Deserialize<VaultMetadata>(JsonSerializer.Serialize(snapshot.Metadata))!;
            metadata.CustomIcons.AddRange(snapshot.Metadata.CustomIcons.Select(icon => icon.DeepClone()));
            List<PwGroup> groups = snapshot.Groups.Select(group =>
            {
                PwGroup clone = group.DeepClone(); clone.Revision = 0; return clone;
            }).ToList();
            List<PwEntry> entries = snapshot.Entries.Select(entry =>
            {
                PwEntry clone = entry.DeepClone(); clone.Revision = 0; return clone;
            }).ToList();
            using CryptoEngine crypto = CryptoEngine.FromMasterKey(_master, Convert.FromBase64String(metadata.SaltBase64),
                metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
            string path = Path.Combine(_directory, fileName);
            using SqliteStorageProvider created = await SqliteStorageProvider.CreateVaultAsync(path, metadata, crypto,
                groups, entries, enableBackup: false);
            foreach (PwGroup group in groups) ClearGroup(group);
            foreach (PwEntry entry in entries) entry.ClearSecrets();
            foreach (PwCustomIcon icon in metadata.CustomIcons) icon.Clear();
            metadata.CustomIcons.Clear();
            ClearSnapshot(snapshot);
            VaultSession opened = await VaultSession.OpenAsync(path, _master, _settings, () => Task.FromResult(true))
                ?? throw new InvalidOperationException("Il vault di test non si è aperto.");
            if (source) Source = opened; else Destination = opened;
        }

        private async Task<VaultSnapshot> SnapshotForBranchAsync()
        {
            VaultSnapshot snapshot = await Base.Storage.LoadSnapshotAsync(Base.Crypto);
            return snapshot;
        }

        private static void ClearSnapshot(VaultSnapshot snapshot)
        {
            foreach (PwGroup group in snapshot.Groups) ClearGroup(group);
            foreach (PwEntry entry in snapshot.Entries) entry.ClearSecrets();
            foreach (PwCustomIcon icon in snapshot.Metadata.CustomIcons) icon.Clear();
            snapshot.Metadata.CustomIcons.Clear();
            snapshot.Metadata.DefaultUserName = string.Empty;
            snapshot.Metadata.Description = string.Empty;
        }

        public async ValueTask DisposeAsync()
        {
            if (Source is not null) await Source.DisposeAsync();
            if (Destination is not null) await Destination.DisposeAsync();
            if (Base is not null) await Base.DisposeAsync();
            _master.Dispose();
            string root = Path.GetFullPath(_directory);
            if (!root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(root).StartsWith("SQLitePass-merge-tests-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid synthetic merge test cleanup path.");
            Directory.Delete(root, recursive: true);
        }

        private static void ClearGroup(PwGroup group)
        {
            group.ClearNotes();
            foreach (string key in group.CustomData.Keys.ToArray()) group.CustomData[key] = string.Empty;
            group.CustomData.Clear();
        }
    }

    [Fact]
    public async Task IndependentSourceChangeAppliesOnceAndKeepsDestinationAddition()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Changed in source branch";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        var localEntry = new PwEntry { GroupId = vaults.GeneralGroupId, Title = "Destination-only addition", Password = "dest-secret-fixture" };
        await vaults.Destination.Storage.SaveEntryAsync(localEntry, vaults.Destination.Crypto);

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        Assert.Empty(plan.Conflicts);
        Assert.Contains(plan.Changes, change => change.EntityKind == VaultMergeEntityKind.Entry && change.EntityId == vaults.EntryId);
        VaultMergeResult result = await plan.ApplyAsync();
        Assert.Equal(1, result.UpdatedEntries);
        PwEntry merged = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        PwEntry local = await vaults.Destination.Storage.LoadEntryAsync(localEntry.Id, vaults.Destination.Crypto);
        Assert.Equal("Changed in source branch", merged.Title);
        Assert.Equal("Destination-only addition", local.Title);
        merged.ClearSecrets(); local.ClearSecrets();
        Assert.Single(await vaults.Destination.Storage.LoadMergeAuditAsync());

        using VaultMergePlan repeated = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        Assert.Empty(repeated.Changes);
        Assert.Empty(repeated.Conflicts);
        Assert.True((await repeated.ApplyAsync()).AlreadyApplied);
        Assert.Single(await vaults.Destination.Storage.LoadMergeAuditAsync());
    }

    [Fact]
    public async Task ConcurrentEditRequiresAChoiceAndStoresOnlyProtectedDecisionTrace()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Source private title";
        sourceEntry.Password = "source-secret-fixture";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        destinationEntry.Title = "Destination private title";
        destinationEntry.Password = "destination-secret-fixture";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(VaultMergeConflictKind.ConcurrentChange, conflict.Kind);
        Assert.DoesNotContain("Source private title", conflict.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("source-secret-fixture", conflict.Summary, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.ApplyAsync());
        plan.Resolve(conflict.Id, VaultMergeChoice.UseSource);
        await plan.ApplyAsync();

        PwEntry merged = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("Source private title", merged.Title);
        Assert.Equal("source-secret-fixture", merged.Password);
        merged.ClearSecrets();
        List<PwGroup> auditGroups = await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto);
        PwGroup auditRoot = auditGroups.Single(group => group.IsRoot);
        string protectedRecord = Assert.Single(auditRoot.CustomData,
            pair => pair.Key.StartsWith("SQLitePass.MergeAudit.v1/", StringComparison.Ordinal)).Value;
        Assert.DoesNotContain("source-secret-fixture", protectedRecord, StringComparison.Ordinal);
        Assert.DoesNotContain("Source private title", protectedRecord, StringComparison.Ordinal);
        foreach (PwGroup group in auditGroups) ClearGroup(group);
        VaultMergeAuditRecord audit = Assert.Single(await vaults.Destination.Storage.LoadMergeAuditAsync());
        Assert.Equal(VaultMergeChoice.UseSource, Assert.Single(audit.Decisions).Choice);
    }

    [Fact]
    public async Task MergeDecisionHistoryRemainsReadableAfterMasterKeyRotationAndReopen()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Source decision history title";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        destinationEntry.Title = "Destination decision history title";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using (VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination))
        {
            VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
            plan.Resolve(conflict.Id, VaultMergeChoice.UseSource);
            await plan.ApplyAsync();
        }

        Assert.Single(await vaults.Destination.Storage.LoadMergeAuditAsync());
        string destinationPath = vaults.Destination.Storage.FilePath;
        using var replacement = new MasterKey("synthetic-merge-rekey-test-key");
        await vaults.Destination.ChangeCredentialAsync(vaults.Master, replacement);
        Assert.Single(await vaults.Destination.Storage.LoadMergeAuditAsync());

        await vaults.Destination.DisposeAsync();
        vaults.Destination = await VaultSession.OpenAsync(destinationPath, replacement, vaults.Settings,
            () => Task.FromResult(true)) ?? throw new InvalidOperationException("Rekeyed synthetic vault did not reopen.");
        IReadOnlyList<VaultMergeAuditRecord> audit = await vaults.Destination.Storage.LoadMergeAuditAsync();
        Assert.Single(audit);
        Assert.Equal(VaultMergeChoice.UseSource, Assert.Single(Assert.Single(audit).Decisions).Choice);
        Assert.Equal(2, (await vaults.Destination.Storage.LoadVaultMetadataAsync())!.FormatVersion);
    }

    [Fact]
    public async Task ASecondUseSourceDecisionAppliesAfterDestinationChangesAndRemainsIdempotentWhenUnchanged()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Source selected title";
        sourceEntry.Password = "synthetic-source-selected-secret";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        destinationEntry.Title = "Destination first conflict title";
        destinationEntry.Password = "synthetic-destination-first-secret";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using (VaultMergePlan first = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination))
        {
            VaultMergeConflict conflict = Assert.Single(first.Conflicts);
            first.Resolve(conflict.Id, VaultMergeChoice.UseSource);
            Assert.False((await first.ApplyAsync()).AlreadyApplied);
        }

        string destinationPath = vaults.Destination.Storage.FilePath;
        await vaults.Destination.DisposeAsync();
        vaults.Destination = await VaultSession.OpenAsync(destinationPath, vaults.Master, vaults.Settings,
            () => Task.FromResult(true)) ?? throw new InvalidOperationException("The synthetic destination did not reopen.");

        destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        destinationEntry.Title = "Destination changed again";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using (VaultMergePlan second = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination))
        {
            VaultMergeConflict conflict = Assert.Single(second.Conflicts);
            second.Resolve(conflict.Id, VaultMergeChoice.UseSource);
            VaultMergeResult result = await second.ApplyAsync();
            Assert.False(result.AlreadyApplied);
            Assert.Equal(1, result.UpdatedEntries);
        }

        PwEntry merged = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("Source selected title", merged.Title);
        Assert.Equal("synthetic-source-selected-secret", merged.Password);
        merged.ClearSecrets();
        Assert.Equal(2, (await vaults.Destination.Storage.LoadMergeAuditAsync()).Count);

        string appliedSnapshot = await vaults.Destination.Storage.LoadSnapshotStampAsync();
        using VaultMergePlan unchanged = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        Assert.Empty(unchanged.Changes);
        Assert.Empty(unchanged.Conflicts);
        Assert.True((await unchanged.ApplyAsync()).AlreadyApplied);
        Assert.Equal(appliedSnapshot, await vaults.Destination.Storage.LoadSnapshotStampAsync());
        Assert.Equal(2, (await vaults.Destination.Storage.LoadMergeAuditAsync()).Count);
    }

    [Fact]
    public async Task KeepDestinationDecisionIsIdempotentAfterReopenWithoutRecordChanges()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Source conflict title";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId,
            vaults.Destination.Crypto);
        destinationEntry.Title = "Destination conflict title";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using (VaultMergePlan first = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source,
            vaults.Destination))
        {
            VaultMergeConflict conflict = Assert.Single(first.Conflicts);
            first.Resolve(conflict.Id, VaultMergeChoice.KeepDestination);
            Assert.False((await first.ApplyAsync()).AlreadyApplied);
        }

        Assert.Single(await vaults.Destination.Storage.LoadMergeAuditAsync());
        string appliedSnapshot = await vaults.Destination.Storage.LoadSnapshotStampAsync();
        string destinationPath = vaults.Destination.Storage.FilePath;
        await vaults.Destination.DisposeAsync();
        vaults.Destination = await VaultSession.OpenAsync(destinationPath, vaults.Master, vaults.Settings,
            () => Task.FromResult(true)) ?? throw new InvalidOperationException("The synthetic destination did not reopen.");

        using VaultMergePlan repeated = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source,
            vaults.Destination);
        VaultMergeConflict repeatedConflict = Assert.Single(repeated.Conflicts);
        repeated.Resolve(repeatedConflict.Id, VaultMergeChoice.KeepDestination);
        VaultMergeResult repeatedResult = await repeated.ApplyAsync();

        Assert.True(repeatedResult.AlreadyApplied);
        Assert.Equal(appliedSnapshot, await vaults.Destination.Storage.LoadSnapshotStampAsync());
        Assert.Single(await vaults.Destination.Storage.LoadMergeAuditAsync());
        PwEntry retained = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("Destination conflict title", retained.Title);
        retained.ClearSecrets();
    }

    [Fact]
    public async Task RecycleVersusEditIsVisibleAndSourceChoiceMovesTheRecordToRecycleBin()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        await vaults.Source.Storage.TrashEntryAsync(sourceEntry.Id, sourceEntry.Revision, "Recycle Bin", vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        destinationEntry.Notes = "destination-side note edit";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(VaultMergeConflictKind.EditVersusRecycle, conflict.Kind);
        plan.Resolve(conflict.Id, VaultMergeChoice.UseSource);
        await plan.ApplyAsync();
        PwEntry merged = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal(vaults.RecycleBinId, merged.GroupId);
        merged.ClearSecrets();
    }

    [Fact]
    public async Task MovingAGroupToRecycleConflictsWithDestinationEditsInItsDescendants()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedEntryInFirstFolder: true);
        PwGroup sourceGroup = (await vaults.Source.Storage.LoadAllGroupsAsync(vaults.Source.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        await vaults.Source.Storage.TrashGroupAsync(sourceGroup.Id, sourceGroup.Revision, "Recycle Bin", vaults.Source.Crypto);
        ClearGroup(sourceGroup);
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        destinationEntry.Password = "edited-inside-group";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(VaultMergeEntityKind.Group, conflict.EntityKind);
        Assert.Equal(VaultMergeConflictKind.EditVersusRecycle, conflict.Kind);
        Assert.Contains(vaults.EntryId, conflict.RelatedEntityIds);
        plan.Resolve(conflict.Id, VaultMergeChoice.KeepDestination);
        await plan.ApplyAsync();
        List<PwGroup> groups = await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto);
        Assert.False(groups.Single(group => group.Id == vaults.FirstFolderId).IsRecycleBin);
        PwEntry retained = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("edited-inside-group", retained.Password);
        retained.ClearSecrets();
        foreach (PwGroup group in groups) ClearGroup(group);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task GroupRecycleAndRestoreConflictsAreDetectedForNestedEditsInEitherBranch(
        bool startsInRecycleBin, bool transitionIsInSource)
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedRecycleIntegration: true,
            seedGroupInRecycleBin: startsInRecycleBin);
        SqliteStorageProvider transitionStorage = transitionIsInSource ? vaults.Source.Storage : vaults.Destination.Storage;
        CryptoEngine transitionCrypto = transitionIsInSource ? vaults.Source.Crypto : vaults.Destination.Crypto;
        PwGroup movingGroup = (await transitionStorage.LoadAllGroupsAsync(transitionCrypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        if (startsInRecycleBin)
            await transitionStorage.RestoreGroupAsync(movingGroup.Id, movingGroup.Revision, vaults.GeneralGroupId, transitionCrypto);
        else
            await transitionStorage.TrashGroupAsync(movingGroup.Id, movingGroup.Revision, "Recycle Bin", transitionCrypto);
        ClearGroup(movingGroup);

        SqliteStorageProvider editingStorage = transitionIsInSource ? vaults.Destination.Storage : vaults.Source.Storage;
        CryptoEngine editingCrypto = transitionIsInSource ? vaults.Destination.Crypto : vaults.Source.Crypto;
        PwEntry descendant = await editingStorage.LoadEntryAsync(vaults.EntryId, editingCrypto);
        Assert.Equal(vaults.NestedFolderId, descendant.GroupId);
        descendant.Notes = "synthetic nested descendant edit";
        await editingStorage.SaveEntryAsync(descendant, editingCrypto);
        descendant.ClearSecrets();

        PwGroup expectedSourceGroup = (await vaults.Source.Storage.LoadAllGroupsAsync(vaults.Source.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        bool expectedSourceRecycleState = expectedSourceGroup.IsRecycleBin;
        Guid? expectedSourceParent = expectedSourceGroup.ParentId;
        ClearGroup(expectedSourceGroup);
        PwEntry expectedSourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        string expectedSourceNotes = expectedSourceEntry.Notes;
        expectedSourceEntry.ClearSecrets();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts, item => item.EntityId == vaults.FirstFolderId);
        Assert.Equal(VaultMergeEntityKind.Group, conflict.EntityKind);
        Assert.Equal(VaultMergeConflictKind.EditVersusRecycle, conflict.Kind);
        Assert.Contains(vaults.FirstFolderId, conflict.RelatedEntityIds);
        Assert.Contains(vaults.EntryId, conflict.RelatedEntityIds);
        plan.Resolve(conflict.Id, VaultMergeChoice.UseSource);
        await plan.ApplyAsync();

        PwGroup mergedGroup = (await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        Assert.Equal(expectedSourceRecycleState, mergedGroup.IsRecycleBin);
        Assert.Equal(expectedSourceParent, mergedGroup.ParentId);
        ClearGroup(mergedGroup);
        PwEntry mergedEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal(expectedSourceNotes, mergedEntry.Notes);
        mergedEntry.ClearSecrets();
    }

    [Fact]
    public async Task KeepingDestinationRecycleMoveDoesNotApplySourceDescendantEdit()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedRecycleIntegration: true);
        PwGroup destinationGroup = (await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        await vaults.Destination.Storage.TrashGroupAsync(destinationGroup.Id, destinationGroup.Revision,
            "Recycle Bin", vaults.Destination.Crypto);
        ClearGroup(destinationGroup);
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Notes = "source edit must not cross kept recycle move";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(vaults.FirstFolderId, conflict.EntityId);
        plan.Resolve(conflict.Id, VaultMergeChoice.KeepDestination);
        await plan.ApplyAsync();

        PwGroup retainedGroup = (await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        Assert.True(retainedGroup.IsRecycleBin);
        Assert.Equal(vaults.RecycleBinId, retainedGroup.ParentId);
        ClearGroup(retainedGroup);
        PwEntry retainedEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("synthetic private note", retainedEntry.Notes);
        Assert.Empty((await vaults.Destination.Storage.LoadEntryGridPageAsync(vaults.Destination.Crypto,
            new(SearchText: "Synthetic merge title"))).Entries);
        Assert.Equal(vaults.EntryId, Assert.Single((await vaults.Destination.Storage.LoadEntryGridPageAsync(
            vaults.Destination.Crypto, new(SearchText: "Synthetic merge title", OnlyRecycleBin: true))).Entries).Id);
        retainedEntry.ClearSecrets();
    }

    [Fact]
    public async Task MergingGroupIntoRecycleKeepsNestedDescendantsOutOfSearchReferencesAutoTypeAndOtp()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedRecycleIntegration: true);
        PwGroup sourceGroup = (await vaults.Source.Storage.LoadAllGroupsAsync(vaults.Source.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        await vaults.Source.Storage.TrashGroupAsync(sourceGroup.Id, sourceGroup.Revision, "Recycle Bin", vaults.Source.Crypto);
        ClearGroup(sourceGroup);

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        Assert.Empty(plan.Conflicts);
        await plan.ApplyAsync();

        PwEntry target = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Empty((await vaults.Destination.Storage.LoadEntryGridPageAsync(vaults.Destination.Crypto,
            new(SearchText: "Synthetic merge title"))).Entries);
        Assert.Equal(vaults.EntryId, Assert.Single((await vaults.Destination.Storage.LoadEntryGridPageAsync(
            vaults.Destination.Crypto, new(SearchText: "Synthetic merge title", OnlyRecycleBin: true))).Entries).Id);
        Assert.Empty((await vaults.Destination.Storage.FindAutoTypeChoicesAsync(vaults.Destination.Crypto,
            "Synthetic merge title")).Candidates);
        await Assert.ThrowsAsync<VaultConflictException>(() => vaults.Destination.Storage.LoadAutoTypeEntryContextAsync(
            target.Id, target.Revision, vaults.Destination.Crypto));
        await Assert.ThrowsAsync<AutoTypeReferenceException>(() => vaults.Destination.Storage.LoadAutoTypeExecutionPlanAsync(
            vaults.ReferenceEntryId, 1, "Synthetic target", vaults.Destination.Crypto));
        await Assert.ThrowsAsync<VaultConflictException>(() => vaults.Destination.Storage.ResolveEntryUrlAsync(
            target.Id, target.Revision, vaults.Destination.Crypto));
        await Assert.ThrowsAsync<VaultConflictException>(() => vaults.Destination.Storage.LoadTimeOtpEntryAsync(
            target.Id, target.Revision, vaults.Destination.Crypto));
        await Assert.ThrowsAsync<VaultConflictException>(() => vaults.Destination.Storage.LoadHmacOtpEntryAsync(
            target.Id, target.Revision, vaults.Destination.Crypto));
        await Assert.ThrowsAsync<VaultConflictException>(() => vaults.Destination.Storage.GenerateHmacOtpAsync(
            target.Id, target.Revision, vaults.Destination.Crypto));
        Assert.Equal(2, (await vaults.Destination.Storage.LoadVaultMetadataAsync())!.FormatVersion);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = vaults.Destination.Storage.FilePath, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            Assert.Equal(2L, (long)command.ExecuteScalar()!);
        }
        target.ClearSecrets();
        foreach (PwGroup group in await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto)) ClearGroup(group);
    }

    [Fact]
    public async Task ExplicitRestoreFromRecycleBinPropagatesWhenDestinationIsUnchanged()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedEntryInRecycleBin: true);
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        await vaults.Source.Storage.RestoreEntryAsync(sourceEntry.Id, sourceEntry.Revision,
            vaults.GeneralGroupId, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        Assert.Empty(plan.Conflicts);
        Assert.Contains(plan.Changes, change => change.EntityKind == VaultMergeEntityKind.Entry && change.EntityId == vaults.EntryId);
        await plan.ApplyAsync();
        PwEntry restored = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal(vaults.GeneralGroupId, restored.GroupId);
        restored.ClearSecrets();
    }

    [Fact]
    public async Task CustomIconUuidCollisionRequiresAChoiceAndAppliesSelectedBytes()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedEntry: false, seedIcon: true);
        PwCustomIcon sourceIcon = Assert.Single(await vaults.Source.Storage.LoadCustomIconsAsync());
        CryptographicOperations.ZeroMemory(sourceIcon.Data);
        sourceIcon.Data = [5, 6, 7, 8];
        await vaults.Source.Storage.SaveCustomIconsAsync([sourceIcon]);
        sourceIcon.Clear();
        PwCustomIcon destinationIcon = Assert.Single(await vaults.Destination.Storage.LoadCustomIconsAsync());
        CryptographicOperations.ZeroMemory(destinationIcon.Data);
        destinationIcon.Data = [9, 10, 11, 12];
        await vaults.Destination.Storage.SaveCustomIconsAsync([destinationIcon]);
        destinationIcon.Clear();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(VaultMergeEntityKind.CustomIcon, conflict.EntityKind);
        Assert.Equal(VaultMergeConflictKind.CustomIconCollision, conflict.Kind);
        plan.Resolve(conflict.Id, VaultMergeChoice.UseSource);
        await plan.ApplyAsync();
        PwCustomIcon merged = Assert.Single(await vaults.Destination.Storage.LoadCustomIconsAsync());
        Assert.Equal([5, 6, 7, 8], merged.Data);
        merged.Clear();
    }

    [Fact]
    public async Task AbsenceDoesNotDeleteOrResurrectAnEntry()
    {
        await using (MergeVaultSet sourceDeleted = await MergeVaultSet.CreateAsync())
        {
            await sourceDeleted.Source.Storage.DeleteEntryAsync(sourceDeleted.EntryId);
            PwEntry local = await sourceDeleted.Destination.Storage.LoadEntryAsync(sourceDeleted.EntryId,
                sourceDeleted.Destination.Crypto);
            local.Notes = "destination changed after source removal";
            await sourceDeleted.Destination.Storage.SaveEntryAsync(local, sourceDeleted.Destination.Crypto);
            local.ClearSecrets();
            using VaultMergePlan plan = await VaultMergeService.CompareAsync(sourceDeleted.Base,
                sourceDeleted.Source, sourceDeleted.Destination);
            Assert.Empty(plan.Changes);
            Assert.True(plan.IgnoredAbsences > 0);
            Assert.True((await plan.ApplyAsync()).AlreadyApplied);
            PwEntry retained = await sourceDeleted.Destination.Storage.LoadEntryAsync(sourceDeleted.EntryId,
                sourceDeleted.Destination.Crypto);
            Assert.Equal("Synthetic merge title", retained.Title);
            Assert.Equal("destination changed after source removal", retained.Notes);
            retained.ClearSecrets();
        }

        await using MergeVaultSet destinationDeleted = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await destinationDeleted.Source.Storage.LoadEntryAsync(destinationDeleted.EntryId,
            destinationDeleted.Source.Crypto);
        sourceEntry.Title = "Stale source edit";
        await destinationDeleted.Source.Storage.SaveEntryAsync(sourceEntry, destinationDeleted.Source.Crypto);
        sourceEntry.ClearSecrets();
        await destinationDeleted.Destination.Storage.DeleteEntryAsync(destinationDeleted.EntryId);
        using VaultMergePlan missing = await VaultMergeService.CompareAsync(destinationDeleted.Base,
            destinationDeleted.Source, destinationDeleted.Destination);
        VaultMergeConflict conflict = Assert.Single(missing.Conflicts);
        Assert.Equal(VaultMergeConflictKind.MissingFromDestination, conflict.Kind);
        missing.Resolve(conflict.Id, VaultMergeChoice.KeepDestination);
        await missing.ApplyAsync();
        await Assert.ThrowsAsync<VaultConflictException>(() => destinationDeleted.Destination.Storage.LoadEntryAsync(
            destinationDeleted.EntryId, destinationDeleted.Destination.Crypto));
    }

    [Fact]
    public async Task StaleSourceDoesNotResurrectDestinationRecycleBinEntry()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        await vaults.Destination.Storage.TrashEntryAsync(destinationEntry.Id, destinationEntry.Revision, "Recycle Bin", vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        Assert.Empty(plan.Changes);
        Assert.Empty(plan.Conflicts);
        Assert.True((await plan.ApplyAsync()).AlreadyApplied);
        PwEntry stillRecycled = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal(vaults.RecycleBinId, stillRecycled.GroupId);
        stillRecycled.ClearSecrets();
    }

    [Fact]
    public async Task AmbiguousKeePassUuidAndTombstoneAreSeparateFromNativeIdentity()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry original = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        original.KeePassUuid = Guid.NewGuid();
        await vaults.Source.Storage.SaveEntryAsync(original, vaults.Source.Crypto);
        PwEntry duplicate = original.DeepClone(newIdentity: true);
        duplicate.KeePassUuid = original.KeePassUuid;
        await vaults.Source.Storage.SaveEntryAsync(duplicate, vaults.Source.Crypto);
        Guid duplicateId = duplicate.Id;
        original.ClearSecrets(); duplicate.ClearSecrets();

        using (VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination))
        {
            Assert.Contains(plan.Conflicts, conflict => conflict.Kind == VaultMergeConflictKind.AmbiguousKeePassUuid);
            foreach (VaultMergeConflict conflict in plan.Conflicts) plan.Resolve(conflict.Id, VaultMergeChoice.KeepDestination);
            Assert.Equal(0, (await plan.ApplyAsync()).AddedEntries);
        }
        await vaults.Source.Storage.DeleteEntryAsync(duplicateId);

        PwEntry entry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        await vaults.Source.Storage.SaveEntryAsync(entry, vaults.Source.Crypto);
        entry.ClearSecrets();
        await vaults.Source.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, deletedObjects: [new KeePassDeletedObject
        { Uuid = vaults.EntryId, DeletedAt = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc) }]);
        using VaultMergePlan tombstonePlan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        Assert.Contains(tombstonePlan.Changes, change => change.EntityKind == VaultMergeEntityKind.KeePassDeletedObject && change.EntityId == vaults.EntryId);
        await tombstonePlan.ApplyAsync();
        PwEntry remains = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal(vaults.EntryId, remains.Id);
        remains.ClearSecrets();
        Assert.Contains((await vaults.Destination.Storage.LoadVaultMetadataAsync())!.KeePassDeletedObjects,
            item => item.Uuid == vaults.EntryId);
    }

    [Fact]
    public async Task CombinedMovesThatWouldCreateAGroupCycleAreBlocked()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedEntry: false);
        PwGroup sourceA = (await vaults.Source.Storage.LoadAllGroupsAsync(vaults.Source.Crypto)).Single(group => group.Id == vaults.FirstFolderId);
        sourceA.ParentId = vaults.SecondFolderId;
        await vaults.Source.Storage.SaveGroupAsync(sourceA, vaults.Source.Crypto);
        PwGroup destinationB = (await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto)).Single(group => group.Id == vaults.SecondFolderId);
        destinationB.ParentId = vaults.FirstFolderId;
        await vaults.Destination.Storage.SaveGroupAsync(destinationB, vaults.Destination.Crypto);

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(VaultMergeConflictKind.GroupCycle, conflict.Kind);
        Assert.DoesNotContain(plan.Changes, change => change.EntityKind == VaultMergeEntityKind.Group && change.EntityId == vaults.FirstFolderId);
        plan.Resolve(conflict.Id, VaultMergeChoice.KeepDestination);
        await plan.ApplyAsync();
        List<PwGroup> groups = await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto);
        Assert.Equal(vaults.GeneralGroupId, groups.Single(group => group.Id == vaults.FirstFolderId).ParentId);
        Assert.Equal(vaults.FirstFolderId, groups.Single(group => group.Id == vaults.SecondFolderId).ParentId);
        foreach (PwGroup group in groups) ClearGroup(group);
    }

    [Fact]
    public async Task ResolvingAGroupConflictToACycleFailsBeforeWritingAndKeepsVaultWritable()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync(seedEntry: false);
        PwGroup sourceA = (await vaults.Source.Storage.LoadAllGroupsAsync(vaults.Source.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        sourceA.ParentId = vaults.SecondFolderId;
        await vaults.Source.Storage.SaveGroupAsync(sourceA, vaults.Source.Crypto);
        ClearGroup(sourceA);
        PwGroup destinationA = (await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto))
            .Single(group => group.Id == vaults.FirstFolderId);
        destinationA.Name = "Destination group edit";
        await vaults.Destination.Storage.SaveGroupAsync(destinationA, vaults.Destination.Crypto);
        ClearGroup(destinationA);
        PwGroup destinationB = (await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto))
            .Single(group => group.Id == vaults.SecondFolderId);
        destinationB.ParentId = vaults.FirstFolderId;
        await vaults.Destination.Storage.SaveGroupAsync(destinationB, vaults.Destination.Crypto);
        ClearGroup(destinationB);

        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        VaultMergeConflict conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(VaultMergeEntityKind.Group, conflict.EntityKind);
        plan.Resolve(conflict.Id, VaultMergeChoice.UseSource);
        await Assert.ThrowsAsync<VaultConflictException>(() => plan.ApplyAsync());
        Assert.False(vaults.Destination.Storage.IsReadOnly);

        plan.Resolve(conflict.Id, VaultMergeChoice.KeepDestination);
        await plan.ApplyAsync();
        List<PwGroup> groups = await vaults.Destination.Storage.LoadAllGroupsAsync(vaults.Destination.Crypto);
        Assert.Equal("Destination group edit", groups.Single(group => group.Id == vaults.FirstFolderId).Name);
        Assert.Equal(vaults.FirstFolderId, groups.Single(group => group.Id == vaults.SecondFolderId).ParentId);
        foreach (PwGroup group in groups) ClearGroup(group);
    }

    [Fact]
    public async Task DestinationConflictAfterConfirmationRollsBackAndVerifiedPreMergeCopyRemainsUsable()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Rollback source change";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        vaults.Destination.Storage.SimulateIoFailure = stage =>
        {
            if (stage == VaultIoStage.BeforeCommit) throw new VaultConflictException("synthetic late merge conflict");
        };
        await Assert.ThrowsAsync<VaultConflictException>(() => plan.ApplyAsync());
        vaults.Destination.Storage.SimulateIoFailure = null;
        PwEntry unchanged = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("Synthetic merge title", unchanged.Title);
        unchanged.ClearSecrets();

        string recovery = Directory.GetFiles(Path.GetDirectoryName(vaults.Destination.Storage.FilePath)!, "*.pre-merge-*.backup").Single();
        string recoveredPath = Path.Combine(Path.GetDirectoryName(vaults.Destination.Storage.FilePath)!, "verified-before-merge.kpd");
        using var recoveryMaster = new MasterKey("synthetic-merge-test-key");
        await SqliteStorageProvider.RecoverBackupCopyAsync(recovery, recoveredPath, recoveryMaster);
        var recoveredSettings = new AppSettings { EnableDualFileBackup = false };
        await using VaultSession restored = (await VaultSession.OpenAsync(recoveredPath, recoveryMaster, recoveredSettings,
            () => Task.FromResult(true)))!;
        PwEntry recoveredEntry = await restored.Storage.LoadEntryAsync(vaults.EntryId, restored.Crypto);
        Assert.Equal("Synthetic merge title", recoveredEntry.Title);
        recoveredEntry.ClearSecrets();
    }

    [Fact]
    public async Task CancellationAtTheCommitBoundaryRollsBackTheMerge()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Cancellation source change";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        using var cancellation = new CancellationTokenSource();
        vaults.Destination.Storage.SimulateIoFailure = stage =>
        {
            if (stage != VaultIoStage.BeforeCommit) return;
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plan.ApplyAsync(cancellation.Token));
        vaults.Destination.Storage.SimulateIoFailure = null;
        PwEntry unchanged = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("Synthetic merge title", unchanged.Title);
        unchanged.ClearSecrets();
    }

    [Fact]
    public async Task SourceStampIsRecheckedBeforeDestinationWrite()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Changed after comparison";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        await Assert.ThrowsAsync<VaultConflictException>(() => plan.ApplyAsync());
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("Synthetic merge title", destinationEntry.Title);
        destinationEntry.ClearSecrets();
    }

    [Fact]
    public async Task DestinationStampIsRecheckedInsideTheWriteTransaction()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        PwEntry sourceEntry = await vaults.Source.Storage.LoadEntryAsync(vaults.EntryId, vaults.Source.Crypto);
        sourceEntry.Title = "Planned source change";
        await vaults.Source.Storage.SaveEntryAsync(sourceEntry, vaults.Source.Crypto);
        sourceEntry.ClearSecrets();
        using VaultMergePlan plan = await VaultMergeService.CompareAsync(vaults.Base, vaults.Source, vaults.Destination);
        PwEntry destinationEntry = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        destinationEntry.Notes = "Changed after comparison";
        await vaults.Destination.Storage.SaveEntryAsync(destinationEntry, vaults.Destination.Crypto);
        destinationEntry.ClearSecrets();

        await Assert.ThrowsAsync<VaultConflictException>(() => plan.ApplyAsync());
        PwEntry unchanged = await vaults.Destination.Storage.LoadEntryAsync(vaults.EntryId, vaults.Destination.Crypto);
        Assert.Equal("Synthetic merge title", unchanged.Title);
        Assert.Equal("Changed after comparison", unchanged.Notes);
        unchanged.ClearSecrets();
    }

    [Fact]
    public async Task MergeRequiresThreeDistinctStorageInstancesAndPaths()
    {
        await using MergeVaultSet vaults = await MergeVaultSet.CreateAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => VaultMergeService.CompareAsync(
            vaults.Base, vaults.Source, vaults.Source));
    }

    private static void ClearGroup(PwGroup group)
    {
        group.ClearNotes();
        foreach (string key in group.CustomData.Keys.ToArray()) group.CustomData[key] = string.Empty;
        group.CustomData.Clear();
    }
}
