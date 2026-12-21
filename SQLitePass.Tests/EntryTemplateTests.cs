using System.Xml.Linq;
using DgNet.Keepass;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryTemplateTests
{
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
        var source = new PwEntry { GroupId = nested.Id, Title = "Example", UserName = "user", Password = "synthetic-secret" };
        source.CustomFields.Add(new PwCustomField { EntryId = source.Id, Key = "pin", Value = "1234", IsProtected = true });
        source.Attachments.Add(new PwAttachment { EntryId = source.Id, FileName = "test.bin", Data = [1, 2, 3] });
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
            Assert.Empty(draft.Current.History);
            Assert.NotEqual(source.CustomFields[0].Id, draft.Current.CustomFields[0].Id);
            Assert.NotEqual(source.Attachments[0].Id, draft.Current.Attachments[0].Id);
            Assert.Equal(new byte[] { 1, 2, 3 }, draft.Current.Attachments[0].Data);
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
