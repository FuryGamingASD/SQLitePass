using System.Xml.Linq;
using DgNet.Keepass;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryTemplateTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NewDraftUsesOnlyTheSelectedGeneratorProfile(bool hasProfile, bool automatic)
    {
        Guid group = Guid.NewGuid();
        var profiles = hasProfile ? new[] { new PasswordGeneratorProfile
        {
            Name = "Synthetic", UseForNewEntries = automatic,
            Options = new PasswordGeneratorOptions { UsePattern = true, Pattern = "H{12}" }
        } } : [];
        using var draft = EntryDraftFactory.CreateNew(group, "Synthetic title", "synthetic-user", profiles);
        Assert.Equal(group, draft.Current.GroupId);
        Assert.Equal("Synthetic title", draft.Current.Title);
        Assert.Equal("synthetic-user", draft.Current.UserName);
        Assert.Equal(0, draft.Current.Revision);
        Assert.Empty(draft.Current.History);
        if (automatic)
        {
            Assert.Equal(12, draft.Current.Password.Length);
            Assert.All(draft.Current.Password, c => Assert.Contains(c, "0123456789ABCDEF"));
        }
        else Assert.Empty(draft.Current.Password);
        Assert.True(await draft.PrepareForSaveAsync());
    }

    [Fact]
    public void NewDraftRejectsMissingDestinationAndInvalidAutomaticProfile()
    {
        Assert.Throws<ArgumentException>(() => EntryDraftFactory.CreateNew(Guid.Empty, "", "", []));
        var invalid = new PasswordGeneratorProfile { Name = "Synthetic", UseForNewEntries = true,
            Options = new PasswordGeneratorOptions { Length = 0 } };
        Assert.Throws<ArgumentOutOfRangeException>(() => EntryDraftFactory.CreateNew(Guid.NewGuid(), "", "", [invalid]));
    }

    [Fact]
    public void NewStandardEntryDraftUsesTheVaultKeePassMemoryProtectionDefaults()
    {
        PwStandardFieldProtection protection = PwStandardFieldProtection.Title | PwStandardFieldProtection.Url;
        using var draft = EntryDraftFactory.CreateNew(Guid.NewGuid(), "Synthetic title", string.Empty, [], protection);
        Assert.Equal(protection, draft.Current.StandardFieldProtection);
        Assert.Equal(string.Empty, draft.Current.UserName);
        Assert.Empty(draft.Current.CustomFields);
        var unprotectedCustom = new PwCustomField { Key = "synthetic", Value = "synthetic value", IsProtected = false };
        var unprotectedAttachment = new PwAttachment { FileName = "synthetic.bin", Data = [1, 2, 3], IsProtected = false };
        draft.Current.CustomFields.Add(unprotectedCustom);
        draft.Current.Attachments.Add(unprotectedAttachment);
        Assert.False(draft.Current.CustomFields[0].IsProtected);
        Assert.False(draft.Current.Attachments[0].IsProtected);
    }

    [Fact]
    public async Task TemplateAndDuplicateDoNotReuseTheSourceKeePassUuid()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("synthetic template identity");
        await using var vault = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var general = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(g => g.Name == "General");
        var templates = new PwGroup { Name = "Templates", ParentId = general.Id };
        await vault.Storage.SaveGroupAsync(templates, vault.Crypto);
        await vault.Storage.SetEntryTemplatesGroupAsync(templates.Id, templates.Revision, null, vault.Crypto);
        Guid sourceUuid = Guid.NewGuid();
        var source = new PwEntry { GroupId = templates.Id, KeePassUuid = sourceUuid, Title = "Source", Password = "synthetic",
            UsageCount = 7, LastAccessAt = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), LocationChangedAt = DateTime.UtcNow };
        try
        {
            await vault.Storage.SaveEntryAsync(source, vault.Crypto);
            var choices = await vault.Storage.ListEntryTemplatesAsync(vault.Crypto);
            var choice = Assert.Single(choices);
            using var draft = await vault.Storage.OpenTemplateDraftAsync(choice.Id, choice.Revision, general.Id, vault.Crypto);
            Assert.Null(draft.Current.KeePassUuid);
            Assert.Equal(0, draft.Current.UsageCount);
            Assert.Null(draft.Current.LocationChangedAt);
            Assert.Equal(draft.Current.CreatedAt, draft.Current.LastAccessAt);
            await vault.Storage.SaveEntryAsync(draft.Current, vault.Crypto);
            var duplicate = source.DeepClone(newIdentity: true);
            try
            {
                Assert.Null(duplicate.KeePassUuid);
                Assert.NotEqual(source.Id, duplicate.Id);
                await vault.Storage.SaveEntryAsync(duplicate, vault.Crypto);
                string path = System.IO.Path.Combine(scratch.Path, "export.kdbx");
                await vault.Storage.ExportKdbxAsync(path, vault.Crypto, "synthetic exchange");
                using var exported = new DgNet.Keepass.Database(path, "synthetic exchange");
                exported.Open();
                var ids = exported.RootGroup.Entries.Concat(exported.RootGroup.Groups.SelectMany(g => g.Entries))
                    .Concat(exported.FindGroup("Templates")!.Entries).Select(e => e.Uuid).ToArray();
                Assert.Contains(sourceUuid, ids);
                Assert.Contains(draft.Current.Id, ids);
                Assert.Contains(duplicate.Id, ids);
                Assert.Equal(ids.Length, ids.Distinct().Count());
            }
            finally { duplicate.ClearSecrets(); }
        }
        finally { source.ClearSecrets(); }
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-templates-" + Guid.NewGuid().ToString("N"));
        public Scratch() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            string path = System.IO.Path.GetFullPath(Path);
            if (!path.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(path).StartsWith("SQLitePass-templates-", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected test directory.");
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public async Task TemplateGroupsAreUniqueAndChangesCheckThePreviousSelection()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("synthetic template group password");
        await using var vault = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await vault.Storage.LoadAllGroupsAsync(vault.Crypto);
        var root = groups.Single(g => g.IsRoot);
        var trash = groups.Single(g => g.IsRecycleBin);
        var general = groups.Single(g => g.Name == "General");
        var other = new PwGroup { Name = "Templates", ParentId = root.Id };
        await vault.Storage.SaveGroupAsync(other, vault.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.SetEntryTemplatesGroupAsync(root.Id, root.Revision, null, vault.Crypto));
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.SetEntryTemplatesGroupAsync(trash.Id, trash.Revision, null, vault.Crypto));
        await vault.Storage.SetEntryTemplatesGroupAsync(general.Id, general.Revision, null, vault.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.SetEntryTemplatesGroupAsync(other.Id, other.Revision, null, vault.Crypto));
        await vault.Storage.SetEntryTemplatesGroupAsync(other.Id, other.Revision, general.Id, vault.Crypto);
        var current = await vault.Storage.LoadAllGroupsAsync(vault.Crypto);
        Assert.Equal(other.Id, Assert.Single(current, g => g.IsEntryTemplatesGroup).Id);
        await vault.Storage.SetEntryTemplatesGroupAsync(null, null, other.Id, vault.Crypto);
        Assert.DoesNotContain(await vault.Storage.LoadAllGroupsAsync(vault.Crypto), g => g.IsEntryTemplatesGroup);
    }

    [Fact]
    public async Task DraftCopiesCompleteTemplateWithNewIdentitiesAndDoesNotSaveOnCancel()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("synthetic template draft password");
        await using var vault = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var groups = await vault.Storage.LoadAllGroupsAsync(vault.Crypto);
        var general = groups.Single(g => g.Name == "General");
        var templates = new PwGroup { Name = "Templates", ParentId = general.Id };
        await vault.Storage.SaveGroupAsync(templates, vault.Crypto);
        var nested = new PwGroup { Name = "Nested", ParentId = templates.Id };
        await vault.Storage.SaveGroupAsync(nested, vault.Crypto);
        await vault.Storage.SetEntryTemplatesGroupAsync(templates.Id, templates.Revision, null, vault.Crypto);
        await vault.Storage.SaveKeePassMemoryProtectionAsync(PwStandardFieldProtection.All);
        var source = new PwEntry { GroupId = nested.Id, Title = "Example", UserName = "user", Password = "synthetic-secret",
            StandardFieldProtection = PwStandardFieldProtection.Title | PwStandardFieldProtection.Url };
        source.CustomFields.Add(new PwCustomField { EntryId = source.Id, Key = "pin", Value = "1234", IsProtected = true });
        source.Attachments.Add(new PwAttachment { EntryId = source.Id, FileName = "test.bin", Data = [1, 2, 3], IsProtected = true });
        source.AutoTypeAssociations.Add(new() { Window = "Example*", Sequence = "{PASSWORD}" });
        source.History.Add(source.CreateHistorySnapshot());
        await vault.Storage.SaveEntryAsync(source, vault.Crypto);
        var choice = Assert.Single(await vault.Storage.ListEntryTemplatesAsync(vault.Crypto));
        Assert.Equal(source.Id, choice.Id);
        using (var draft = await vault.Storage.OpenTemplateDraftAsync(choice.Id, choice.Revision, general.Id, vault.Crypto))
        {
            Assert.NotEqual(source.Id, draft.Current.Id);
            Assert.Equal(0, draft.Current.Revision);
            Assert.Equal(general.Id, draft.Current.GroupId);
            Assert.Equal(source.Password, draft.Current.Password);
            Assert.Equal(PwStandardFieldProtection.Title | PwStandardFieldProtection.Url, draft.Current.StandardFieldProtection);
            Assert.True(draft.Current.CustomFields[0].IsProtected);
            Assert.Empty(draft.Current.History);
            Assert.NotEqual(source.CustomFields[0].Id, draft.Current.CustomFields[0].Id);
            Assert.NotEqual(source.Attachments[0].Id, draft.Current.Attachments[0].Id);
            Assert.Equal(new byte[] { 1, 2, 3 }, draft.Current.Attachments[0].Data);
            Assert.True(draft.Current.Attachments[0].IsProtected);
            Assert.Single(draft.Current.AutoTypeAssociations);
        }
        Assert.Single((await vault.Storage.LoadSnapshotAsync(vault.Crypto)).Entries);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.OpenTemplateDraftAsync(choice.Id, choice.Revision, nested.Id, vault.Crypto));
        source.Title = "Changed";
        await vault.Storage.SaveEntryAsync(source, vault.Crypto);
        await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.OpenTemplateDraftAsync(choice.Id, choice.Revision, general.Id, vault.Crypto));
        source.ClearSecrets();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KdbxRoundTripPreservesTemplatesGroupAndXmlWritesItsUuid(bool withTemplate)
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("synthetic template export password");
        await using var vault = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var general = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(g => g.Name == "General");
        var templates = new PwGroup { Name = "Templates", ParentId = general.Id };
        await vault.Storage.SaveGroupAsync(templates, vault.Crypto);
        await vault.Storage.SetEntryTemplatesGroupAsync(templates.Id, templates.Revision, null, vault.Crypto);
        if (withTemplate)
        {
            var template = new PwEntry { GroupId = templates.Id, Title = "Template", Password = "synthetic-template" };
            await vault.Storage.SaveEntryAsync(template, vault.Crypto);
            template.ClearSecrets();
        }
        var entry = new PwEntry { GroupId = general.Id, Title = "Active", Password = "synthetic" };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        entry.ClearSecrets();
        string kdbx = System.IO.Path.Combine(scratch.Path, "export.kdbx");
        string xml = System.IO.Path.Combine(scratch.Path, "export.xml");
        await vault.Storage.ExportKdbxAsync(kdbx, vault.Crypto, "synthetic exchange password");
        await vault.Storage.ExportKeePassXmlAsync(xml, vault.Crypto);
        var metadata = XDocument.Load(xml).Root!.Element("Meta")!;
        Assert.Equal(Convert.ToBase64String(GuidRfc4122.ToBytes(templates.Id)), metadata.Element("EntryTemplatesGroup")!.Value);
        using var plan = await KdbxImportService.ReadAsync(kdbx, "synthetic exchange password");
        using var importedMaster = new MasterKey("synthetic imported template password");
        var imported = await KdbxImportService.CreateNewVaultAsync(plan, System.IO.Path.Combine(scratch.Path, "import.kpd"),
            importedMaster, new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        await using var importedVault = imported.Session;
        var importedGroup = Assert.Single(await importedVault.Storage.LoadAllGroupsAsync(importedVault.Crypto), g => g.IsEntryTemplatesGroup);
        Assert.Equal("Templates", importedGroup.Name);
        var choices = await importedVault.Storage.ListEntryTemplatesAsync(importedVault.Crypto);
        Assert.Equal(withTemplate ? 1 : 0, choices.Count);
        if (withTemplate) Assert.Equal("Template", choices[0].Title);
    }

    [Fact]
    public async Task XmlImportRestoresAnEmptyTemplatesGroupAndReportsInvalidReferences()
    {
        using var scratch = new Scratch();
        using var sourceMaster = new MasterKey("synthetic template XML source");
        await using var source = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "source.kpd"), sourceMaster,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var sourceGroups = await source.Storage.LoadAllGroupsAsync(source.Crypto);
        var sourceRoot = sourceGroups.Single(g => g.IsRoot);
        var general = sourceGroups.Single(g => g.Name == "General");
        var templates = new PwGroup { Name = "Templates", ParentId = sourceRoot.Id };
        await source.Storage.SaveGroupAsync(templates, source.Crypto);
        await source.Storage.SetEntryTemplatesGroupAsync(templates.Id, templates.Revision, null, source.Crypto);
        var entry = new PwEntry { GroupId = general.Id, Title = "Ordinary entry", Password = "synthetic" };
        await source.Storage.SaveEntryAsync(entry, source.Crypto);
        entry.ClearSecrets();
        string xmlPath = System.IO.Path.Combine(scratch.Path, "source.xml");
        await source.Storage.ExportKeePassXmlAsync(xmlPath, source.Crypto);

        using var destinationMaster = new MasterKey("synthetic template XML destination");
        await using var destination = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "destination.kpd"), destinationMaster,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var destinationRoot = (await destination.Storage.LoadAllGroupsAsync(destination.Crypto)).Single(g => g.IsRoot);
        using (var plan = await ImportExportService.ImportFromFilePlanAsync(xmlPath, VaultImportFormat.KeePassXml, destinationRoot.Id))
        {
            Assert.Equal(new[] { "Templates" }, plan.TemplatesGroupPath);
            Assert.False(plan.TemplatesGroupReferenceUnsupported);
            await destination.Storage.ImportEntriesAsync(plan.Entries, destinationRoot.Id, destination.Crypto,
                templatesGroupSegments: plan.TemplatesGroupPath);
        }
        var groups = await destination.Storage.LoadAllGroupsAsync(destination.Crypto);
        var restored = Assert.Single(groups, g => g.IsEntryTemplatesGroup);
        Assert.Equal("Templates", restored.Name);
        Assert.Empty(await destination.Storage.ListEntryTemplatesAsync(destination.Crypto));

        XDocument document = XDocument.Load(xmlPath);
        document.Root!.Element("Meta")!.Element("EntryTemplatesGroup")!.Value =
            Convert.ToBase64String(GuidRfc4122.ToBytes(Guid.NewGuid()));
        using (var absent = ImportExportService.ImportKeePassXmlWithMetadata(document.ToString(), destinationRoot.Id))
        {
            Assert.Null(absent.TemplatesGroupPath);
            Assert.True(absent.TemplatesGroupReferenceUnsupported);
        }
        document.Root!.Element("Meta")!.Element("EntryTemplatesGroup")!.Value =
            Convert.ToBase64String(GuidRfc4122.ToBytes(Guid.Empty));
        using (var noDesignation = ImportExportService.ImportKeePassXmlWithMetadata(document.ToString(), destinationRoot.Id))
        {
            Assert.Null(noDesignation.TemplatesGroupPath);
            Assert.False(noDesignation.TemplatesGroupReferenceUnsupported);
        }
        document.Root!.Element("Meta")!.Element("EntryTemplatesGroup")!.Value =
            Convert.ToBase64String(GuidRfc4122.ToBytes(Guid.NewGuid()));
        using var invalid = ImportExportService.ImportKeePassXmlWithMetadata(document.ToString(), destinationRoot.Id);
        Assert.Null(invalid.TemplatesGroupPath);
        Assert.True(invalid.TemplatesGroupReferenceUnsupported);
        Assert.Single(invalid.Entries);
    }

    [Fact]
    public async Task XmlImportCanRestoreOnlyAnEmptyTemplatesGroupWithoutActiveEntries()
    {
        using var scratch = new Scratch();
        using var sourceMaster = new MasterKey("synthetic empty template XML source");
        await using var source = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "empty-source.kpd"), sourceMaster,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var root = (await source.Storage.LoadAllGroupsAsync(source.Crypto)).Single(g => g.IsRoot);
        var templates = new PwGroup { Name = "Empty templates", ParentId = root.Id };
        await source.Storage.SaveGroupAsync(templates, source.Crypto);
        await source.Storage.SetEntryTemplatesGroupAsync(templates.Id, templates.Revision, null, source.Crypto);
        string xmlPath = System.IO.Path.Combine(scratch.Path, "empty-source.xml");
        await source.Storage.ExportKeePassXmlAsync(xmlPath, source.Crypto);

        using var destinationMaster = new MasterKey("synthetic empty template XML destination");
        await using var destination = await VaultSession.CreateAsync(System.IO.Path.Combine(scratch.Path, "empty-destination.kpd"), destinationMaster,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        var destinationRoot = (await destination.Storage.LoadAllGroupsAsync(destination.Crypto)).Single(g => g.IsRoot);
        using var plan = await ImportExportService.ImportFromFilePlanAsync(xmlPath, VaultImportFormat.KeePassXml, destinationRoot.Id);
        Assert.Empty(plan.Entries);
        Assert.Equal(new[] { "Empty templates" }, plan.TemplatesGroupPath);
        var result = await destination.Storage.ImportEntriesAsync(plan.Entries, destinationRoot.Id, destination.Crypto,
            templatesGroupSegments: plan.TemplatesGroupPath);
        Assert.Equal(0, result.EntriesImported);
        Assert.Equal("Empty templates",
            Assert.Single(await destination.Storage.LoadAllGroupsAsync(destination.Crypto), g => g.IsEntryTemplatesGroup).Name);
    }
}
