using SQLitePass.Core.Models;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryBatchEditTests
{
    [Fact]
    public void ApplyEditsOnlyExplicitValuesAndSnapshotsOnlyEntriesThatChange()
    {
        var first = new PwEntry { Revision = 2, Title = "same", UserName = "alice", Password = "first-secret", Tags = "old" };
        var second = new PwEntry { Revision = 4, Title = "same", UserName = "bob", Password = "second-secret", Tags = "old" };
        first.CustomFields.Add(new PwCustomField { Key = "token", Value = "protected", IsProtected = true });
        first.Attachments.Add(new PwAttachment { FileName = "fixture.bin", Data = [1, 2, 3] });
        second.History.Add(second.CreateHistorySnapshot());

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            Title = "shared title",
            Password = "",
            OverrideUrl = "https://alternate.example/{URL:HOST}",
            Tags = "",
            IconIndex = 12,
            AutoTypeEnabled = false,
            AutoTypeTwoChannel = true,
            AutoTypeUseKeePassModifiers = true,
            AutoTypeUseKeePassEnterAlias = true,
            CustomFieldChange = new EntryBatchCustomFieldChange
            {
                Key = "token", Action = EntryBatchCustomFieldAction.SetOrAdd, Value = "updated protected", ProtectNewField = false
            }
        });

        Assert.Equal(new[] { first, second }, changed);
        Assert.All(changed, entry =>
        {
            Assert.Equal("shared title", entry.Title);
            Assert.Equal("", entry.Password);
            Assert.Equal("https://alternate.example/{URL:HOST}", entry.OverrideUrl);
            Assert.Equal("", entry.Tags);
            Assert.Equal(12, entry.IconIndex);
            Assert.False(entry.AutoTypeEnabled);
            Assert.Equal(1, entry.AutoTypeDataTransferObfuscation);
            Assert.True(entry.AutoTypeUseKeePassModifiers);
            Assert.True(entry.AutoTypeUseKeePassEnterAlias);
            var snapshot = EntrySerialization.Deserialize(entry.History.Last().SnapshotJson);
            try { Assert.Equal("old", snapshot.Tags); }
            finally { snapshot.ClearSecrets(); }
        });
        Assert.Equal("alice", first.UserName);
        Assert.Equal("bob", second.UserName);
        Assert.Equal("updated protected", Assert.Single(first.CustomFields).Value);
        Assert.True(Assert.Single(first.CustomFields).IsProtected);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(first.Attachments).Data);
        Assert.Equal(2, second.History.Count);
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void NoOpPatchDoesNotCreateHistoryAndValidationPrecedesMutation()
    {
        var first = new PwEntry { Revision = 1, Title = "same" };
        var second = new PwEntry { Revision = 1, Title = "same" };
        Assert.Empty(EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch { Title = "same" }));
        Assert.Empty(first.History);
        Assert.Throws<InvalidOperationException>(() => EntryBatchEdit.Apply([first, new PwEntry { Title = "new" }], new EntryBatchEditPatch { Title = "changed" }));
        Assert.Equal("same", first.Title);
        Assert.Empty(first.History);
    }

    [Fact]
    public void AdvancedBatchValuesAreValidatedBeforeAnyEntryChanges()
    {
        var first = new PwEntry { Revision = 1, IconIndex = 4, OverrideUrl = "old" };
        var second = new PwEntry { Revision = 1, IconIndex = 5, OverrideUrl = "old" };

        Assert.Throws<ArgumentOutOfRangeException>(() => EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            IconIndex = 69
        }));
        Assert.Throws<ArgumentOutOfRangeException>(() => EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            OverrideUrl = new string('x', EntryUrlService.MaximumTemplateLength + 1)
        }));

        Assert.Equal(4, first.IconIndex);
        Assert.Equal(5, second.IconIndex);
        Assert.Equal("old", first.OverrideUrl);
        Assert.Empty(first.History);
        Assert.Empty(second.History);
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void CustomIconBatchSetsAndClearsOnlyEntriesThatDiffer()
    {
        Guid icon = Guid.NewGuid();
        var first = new PwEntry { Revision = 1, CustomIconUuid = Guid.NewGuid() };
        var second = new PwEntry { Revision = 2, CustomIconUuid = icon };

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch { CustomIconUuid = icon });

        Assert.Equal(new[] { first }, changed);
        Assert.Equal(icon, first.CustomIconUuid);
        Assert.Empty(second.History);
        Assert.Single(first.History);

        changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch { CustomIconUuid = Guid.Empty });

        Assert.Equal(new[] { first, second }, changed);
        Assert.Equal(Guid.Empty, first.CustomIconUuid);
        Assert.Equal(Guid.Empty, second.CustomIconUuid);
        Assert.Equal(2, first.History.Count);
        Assert.Single(second.History);
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void ColorBatchSetsAndClearsColorsAndValidatesBeforeMutation()
    {
        var first = new PwEntry { Revision = 1, ForegroundColor = "#111111", BackgroundColor = "#222222" };
        var second = new PwEntry { Revision = 2, ForegroundColor = "#ABCDEF", BackgroundColor = "#333333" };

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            ForegroundColor = "#ABCDEF",
            BackgroundColor = string.Empty
        });

        Assert.Equal(new[] { first, second }, changed);
        Assert.Equal("#ABCDEF", first.ForegroundColor);
        Assert.Equal("#ABCDEF", second.ForegroundColor);
        Assert.Empty(first.BackgroundColor);
        Assert.Empty(second.BackgroundColor);
        Assert.Single(first.History);
        Assert.Single(second.History);

        Assert.Throws<InvalidDataException>(() => EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            ForegroundColor = "not-a-color"
        }));
        Assert.Equal("#ABCDEF", first.ForegroundColor);
        Assert.Equal("#ABCDEF", second.ForegroundColor);
        Assert.Single(first.History);
        Assert.Single(second.History);
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void StandardFieldProtectionBatchSetsMarkersAndRejectsUnknownFlagsBeforeMutation()
    {
        var first = new PwEntry { Revision = 1 };
        var second = new PwEntry { Revision = 2, StandardFieldProtection = PwStandardFieldProtection.Password };
        const PwStandardFieldProtection target = PwStandardFieldProtection.Title |
            PwStandardFieldProtection.Password | PwStandardFieldProtection.Url;

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            StandardFieldProtection = target
        });

        Assert.Equal(new[] { first, second }, changed);
        Assert.Equal(target, first.StandardFieldProtection);
        Assert.Equal(target, second.StandardFieldProtection);
        Assert.Single(first.History);
        Assert.Single(second.History);

        Assert.Throws<InvalidDataException>(() => EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            StandardFieldProtection = (PwStandardFieldProtection)32
        }));
        Assert.Equal(target, first.StandardFieldProtection);
        Assert.Equal(target, second.StandardFieldProtection);
        Assert.Single(first.History);
        Assert.Single(second.History);
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void AutoTypeAssociationBatchReplacesListsAndValidatesBeforeMutation()
    {
        var first = new PwEntry { Revision = 1, AutoTypeSequence = "{USERNAME}" };
        var second = new PwEntry { Revision = 2, AutoTypeSequence = "{PASSWORD}", AutoTypeEnabled = false };
        first.AutoTypeAssociations.Add(new AutoTypeWindowAssociation { Window = "Old", Sequence = "{USERNAME}" });
        var replacement = new[] { new AutoTypeWindowAssociation { Window = "Portal*", Sequence = "{PASSWORD}{ENTER}" } };

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch { AutoTypeAssociations = replacement });

        Assert.Equal(new[] { first, second }, changed);
        Assert.Equal("Portal*", Assert.Single(first.AutoTypeAssociations).Window);
        Assert.Equal("{PASSWORD}{ENTER}", Assert.Single(second.AutoTypeAssociations).Sequence);
        Assert.NotSame(replacement[0], first.AutoTypeAssociations[0]);
        Assert.NotSame(first.AutoTypeAssociations[0], second.AutoTypeAssociations[0]);
        Assert.Single(first.History);
        Assert.Single(second.History);

        var invalid = new[] { new AutoTypeWindowAssociation { Window = "Portal", Sequence = "{UNKNOWN}" } };
        Assert.Throws<InvalidDataException>(() => EntryBatchEdit.Apply([first, second],
            new EntryBatchEditPatch { AutoTypeAssociations = invalid }));
        Assert.Equal("Portal*", Assert.Single(first.AutoTypeAssociations).Window);
        Assert.Single(first.History);
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void ExpiryBatchSetsAndClearsDatesWithHistoryOnlyForChangedEntries()
    {
        var targetDate = new DateTime(2027, 6, 15, 18, 30, 0, DateTimeKind.Local);
        var firstOldDate = new DateTime(2026, 1, 4, 9, 15, 0, DateTimeKind.Utc);
        var first = new PwEntry { Revision = 1, ExpiryDate = firstOldDate };
        var second = new PwEntry { Revision = 2 };
        var alreadyTargeted = new PwEntry { Revision = 3, ExpiryDate = targetDate.Date };

        var set = EntryBatchEdit.Apply([first, second, alreadyTargeted], new EntryBatchEditPatch
        {
            ExpiryChange = new EntryBatchExpiryChange { ExpiryDate = targetDate }
        });

        Assert.Equal(new[] { first, second }, set);
        Assert.Equal(targetDate.Date, first.ExpiryDate);
        Assert.Equal(targetDate.Date, second.ExpiryDate);
        Assert.Equal(targetDate.Date, alreadyTargeted.ExpiryDate);
        Assert.Single(first.History);
        Assert.Single(second.History);
        Assert.Empty(alreadyTargeted.History);
        var firstSnapshot = EntrySerialization.Deserialize(first.History.Single().SnapshotJson);
        var secondSnapshot = EntrySerialization.Deserialize(second.History.Single().SnapshotJson);
        try
        {
            Assert.Equal(firstOldDate, firstSnapshot.ExpiryDate);
            Assert.Null(secondSnapshot.ExpiryDate);
        }
        finally { firstSnapshot.ClearSecrets(); secondSnapshot.ClearSecrets(); }

        var clear = EntryBatchEdit.Apply([first, second, alreadyTargeted], new EntryBatchEditPatch
        {
            ExpiryChange = new EntryBatchExpiryChange { ExpiryDate = null }
        });

        Assert.Equal(new[] { first, second, alreadyTargeted }, clear);
        Assert.All(new[] { first, second, alreadyTargeted }, entry => Assert.Null(entry.ExpiryDate));
        Assert.Equal(2, first.History.Count);
        Assert.Equal(2, second.History.Count);
        Assert.Single(alreadyTargeted.History);
        Assert.Empty(EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            ExpiryChange = new EntryBatchExpiryChange { ExpiryDate = null }
        }));
        first.ClearSecrets(); second.ClearSecrets(); alreadyTargeted.ClearSecrets();
    }

    [Fact]
    public void CustomFieldSetUpdatesExistingValuesAndAddsMissingValuesWithoutChangingProtection()
    {
        var first = new PwEntry { Revision = 1 };
        var second = new PwEntry { Revision = 3 };
        var protectedField = new PwCustomField { EntryId = first.Id, Key = "Recovery code", Value = "old-one", IsProtected = true };
        var ordinaryField = new PwCustomField { EntryId = second.Id, Key = "Recovery code", Value = "old-two", IsProtected = false };
        first.CustomFields.Add(protectedField);
        second.CustomFields.Add(ordinaryField);
        second.CustomFields.Add(new PwCustomField { EntryId = second.Id, Key = "Unrelated", Value = "keep", IsProtected = true });

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            CustomFieldChange = new EntryBatchCustomFieldChange
            {
                Key = "Recovery code", Action = EntryBatchCustomFieldAction.SetOrAdd, Value = "shared", ProtectNewField = true
            }
        });

        Assert.Equal(new[] { first, second }, changed);
        Assert.Equal("shared", protectedField.Value);
        Assert.True(protectedField.IsProtected);
        Assert.Equal("shared", ordinaryField.Value);
        Assert.False(ordinaryField.IsProtected);
        Assert.Equal("keep", Assert.Single(second.CustomFields, field => field.Key == "Unrelated").Value);
        var firstSnapshot = EntrySerialization.Deserialize(first.History.Single().SnapshotJson);
        var secondSnapshot = EntrySerialization.Deserialize(second.History.Single().SnapshotJson);
        try
        {
            Assert.Equal("old-one", Assert.Single(firstSnapshot.CustomFields).Value);
            Assert.Equal("old-two", secondSnapshot.CustomFields.Single(field => field.Key == "Recovery code").Value);
        }
        finally { firstSnapshot.ClearSecrets(); secondSnapshot.ClearSecrets(); first.ClearSecrets(); second.ClearSecrets(); }
    }

    [Fact]
    public void CustomFieldSetCanExplicitlyChangeProtectionOnExistingValues()
    {
        var first = new PwEntry { Revision = 1 };
        var second = new PwEntry { Revision = 1 };
        first.CustomFields.Add(new PwCustomField { EntryId = first.Id, Key = "Recovery code", Value = "old-one", IsProtected = true });
        second.CustomFields.Add(new PwCustomField { EntryId = second.Id, Key = "Recovery code", Value = "old-two", IsProtected = false });

        var changed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            CustomFieldChange = new EntryBatchCustomFieldChange
            {
                Key = "Recovery code", Action = EntryBatchCustomFieldAction.SetOrAdd, Value = "shared",
                ProtectExistingField = true
            }
        });

        Assert.Equal(2, changed.Count);
        Assert.All(new[] { first, second }, entry =>
        {
            var field = Assert.Single(entry.CustomFields);
            Assert.Equal("shared", field.Value);
            Assert.True(field.IsProtected);
            Assert.Single(entry.History);
        });
        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void CustomFieldSetAddsProtectedFieldAndRemoveOnlyChangesMatchingEntries()
    {
        var first = new PwEntry { Revision = 1 };
        var second = new PwEntry { Revision = 1 };
        second.CustomFields.Add(new PwCustomField { EntryId = second.Id, Key = "obsolete", Value = "secret", IsProtected = true });

        var added = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            CustomFieldChange = new EntryBatchCustomFieldChange
            {
                Key = "shared", Action = EntryBatchCustomFieldAction.SetOrAdd, Value = "value"
            }
        });
        Assert.Equal(2, added.Count);
        Assert.All(new[] { first, second }, entry =>
        {
            var field = entry.CustomFields.Single(custom => custom.Key == "shared");
            Assert.Equal("value", field.Value);
            Assert.True(field.IsProtected);
            Assert.Single(entry.History);
        });

        var removed = EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            CustomFieldChange = new EntryBatchCustomFieldChange
            {
                Key = "obsolete", Action = EntryBatchCustomFieldAction.Remove
            }
        });
        Assert.Equal(new[] { second }, removed);
        Assert.DoesNotContain(second.CustomFields, field => field.Key == "obsolete");
        Assert.Contains(second.CustomFields, field => field.Key == "shared");
        Assert.Equal(2, second.History.Count);

        first.ClearSecrets(); second.ClearSecrets();
    }

    [Fact]
    public void DuplicateTargetCustomFieldsFailBeforeChangingAnySelectedEntry()
    {
        var first = new PwEntry { Revision = 1 };
        var second = new PwEntry { Revision = 1 };
        first.CustomFields.Add(new PwCustomField { Key = "token", Value = "one" });
        second.CustomFields.Add(new PwCustomField { Key = "token", Value = "two" });
        second.CustomFields.Add(new PwCustomField { Key = "token", Value = "duplicate" });

        Assert.Throws<InvalidDataException>(() => EntryBatchEdit.Apply([first, second], new EntryBatchEditPatch
        {
            CustomFieldChange = new EntryBatchCustomFieldChange
            {
                Key = "token", Action = EntryBatchCustomFieldAction.SetOrAdd, Value = "replacement"
            }
        }));

        Assert.Equal("one", Assert.Single(first.CustomFields).Value);
        Assert.Equal(new[] { "two", "duplicate" }, second.CustomFields.Select(field => field.Value));
        Assert.Empty(first.History);
        Assert.Empty(second.History);
        first.ClearSecrets(); second.ClearSecrets();
    }

}

public partial class VaultSecurityTests
{
    [Fact]
    public async Task BatchCustomFieldUpdatePersistsValuesAndProtectionAcrossVaultReopen()
    {
        using var vault = await TestVault.Create();
        var first = await vault.Add("first original");
        var second = await vault.Add("second original");
        var initialFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, first.Revision);
        var initialSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, second.Revision);
        initialFirst.CustomFields.Add(new PwCustomField { EntryId = first.Id, Key = "Recovery", Value = "old protected", IsProtected = true });
        initialSecond.CustomFields.Add(new PwCustomField { EntryId = second.Id, Key = "Recovery", Value = "old plain", IsProtected = false });
        await vault.Storage.SaveEntriesBatchAsync([initialFirst, initialSecond], vault.Crypto);
        var currentFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, initialFirst.Revision);
        var currentSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, initialSecond.Revision);
        var changed = EntryBatchEdit.Apply([currentFirst, currentSecond], new EntryBatchEditPatch
        {
            Title = "shared title",
            Password = "",
            OverrideUrl = "https://alternate.example/{URL:HOST}",
            IconIndex = 12,
            AutoTypeTwoChannel = true,
            AutoTypeUseKeePassModifiers = true,
            AutoTypeUseKeePassEnterAlias = true,
            ExpiryChange = new EntryBatchExpiryChange { ExpiryDate = new DateTime(2027, 6, 15) },
            CustomFieldChange = new EntryBatchCustomFieldChange
            {
                Key = "Recovery", Action = EntryBatchCustomFieldAction.SetOrAdd, Value = "shared value"
            }
        });
        await vault.Storage.SaveEntriesBatchAsync(changed, vault.Crypto);
        foreach (var entry in changed) entry.ClearSecrets();
        string path = vault.Storage.FilePath;
        await vault.Storage.CloseAsync();
        using var master = new MasterKey("test-only-password");
        await using var reopened = await VaultSession.OpenAsync(path, master,
            new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(false));
        Assert.NotNull(reopened);
        var loadedFirst = await reopened!.Storage.LoadEntryAsync(first.Id, reopened.Crypto);
        var loadedSecond = await reopened.Storage.LoadEntryAsync(second.Id, reopened.Crypto);
        try
        {
            Assert.Equal("shared title", loadedFirst.Title);
            Assert.Equal("shared title", loadedSecond.Title);
            Assert.Equal("https://alternate.example/{URL:HOST}", loadedFirst.OverrideUrl);
            Assert.Equal(12, loadedFirst.IconIndex);
            Assert.Equal(1, loadedFirst.AutoTypeDataTransferObfuscation);
            Assert.True(loadedFirst.AutoTypeUseKeePassModifiers);
            Assert.True(loadedFirst.AutoTypeUseKeePassEnterAlias);
            Assert.Equal(new DateTime(2027, 6, 15), loadedFirst.ExpiryDate);
            Assert.Equal(new DateTime(2027, 6, 15), loadedSecond.ExpiryDate);
            Assert.Equal("shared value", Assert.Single(loadedFirst.CustomFields).Value);
            Assert.True(loadedFirst.CustomFields.Single().IsProtected);
            Assert.Equal("shared value", Assert.Single(loadedSecond.CustomFields).Value);
            Assert.False(loadedSecond.CustomFields.Single().IsProtected);
            Assert.Single(loadedFirst.History);
            Assert.Single(loadedSecond.History);
        }
        finally
        {
            foreach (var entry in new[] { first, second, initialFirst, initialSecond, currentFirst, currentSecond, loadedFirst, loadedSecond })
                entry.ClearSecrets();
        }
    }

    [Fact]
    public async Task BatchSaveConflictLeavesEarlierEntryUnchanged()
    {
        using var vault = await TestVault.Create();
        var first = await vault.Add("first original");
        var second = await vault.Add("second original");
        var staleSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, second.Revision);
        var currentSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, second.Revision);
        currentSecond.Password = "concurrent edit";
        await vault.Storage.SaveEntryAsync(currentSecond, vault.Crypto);

        var batchFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, first.Revision);
        var changed = EntryBatchEdit.Apply([batchFirst, staleSecond], new EntryBatchEditPatch { Title = "batch title" });
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.SaveEntriesBatchAsync(changed, vault.Crypto));

        var reloadedFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, first.Revision);
        var reloadedSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, currentSecond.Revision);
        Assert.Equal("Private title", reloadedFirst.Title);
        Assert.Equal("first original", reloadedFirst.Password);
        Assert.Equal("concurrent edit", reloadedSecond.Password);
        Assert.Empty(reloadedFirst.History);
        foreach (var entry in new[] { first, second, staleSecond, currentSecond, batchFirst, reloadedFirst, reloadedSecond }) entry.ClearSecrets();
    }

    [Fact]
    public async Task SuccessfulBatchSaveSurvivesProviderCloseAndReopen()
    {
        using var vault = await TestVault.Create();
        var first = await vault.Add("first original");
        var second = await vault.Add("second original");
        var currentFirst = await vault.Storage.LoadEntryAsync(first.Id, vault.Crypto, first.Revision);
        var currentSecond = await vault.Storage.LoadEntryAsync(second.Id, vault.Crypto, second.Revision);
        var changed = EntryBatchEdit.Apply([currentFirst, currentSecond], new EntryBatchEditPatch { Title = "shared batch title" });
        await vault.Storage.SaveEntriesBatchAsync(changed, vault.Crypto);
        string path = vault.Storage.FilePath;
        await vault.Storage.CloseAsync();

        using var master = new MasterKey("test-only-password");
        await using var reopened = await VaultSession.OpenAsync(path, master,
            new AppSettings { EnableDualFileBackup = false }, () => Task.FromResult(false));
        Assert.NotNull(reopened);
        var loadedFirst = await reopened.Storage.LoadEntryAsync(first.Id, reopened.Crypto);
        var loadedSecond = await reopened.Storage.LoadEntryAsync(second.Id, reopened.Crypto);
        try
        {
            Assert.Equal(2, loadedFirst.Revision);
            Assert.Equal("shared batch title", loadedFirst.Title);
            Assert.Equal("shared batch title", loadedSecond.Title);
        }
        finally { loadedFirst.ClearSecrets(); loadedSecond.ClearSecrets(); }
    }
}
