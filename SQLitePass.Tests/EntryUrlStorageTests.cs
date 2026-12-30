using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class EntryUrlStorageTests
{
    [Fact]
    public async Task UrlResolutionRejectsEntriesMovedWithAnAncestorToRecycleBin()
    {
        using var scratch = new Scratch();
        using var master = new MasterKey("Synthetic URL recycle-bin test");
        await using var vault = await VaultSession.CreateAsync(
            Path.Combine(scratch.Path, "vault.kpd"), master,
            new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
        PwGroup root = (await vault.Storage.LoadAllGroupsAsync(vault.Crypto)).Single(group => group.IsRoot);
        var parent = new PwGroup { Name = "Synthetic parent", ParentId = root.Id };
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Synthetic child", ParentId = parent.Id };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        var entry = new PwEntry
        {
            GroupId = child.Id,
            Title = "Synthetic URL entry",
            UserName = "synthetic-user",
            OverrideUrl = "https://login.example.invalid/{USERNAME}"
        };

        try
        {
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            EntryUrlResolution initial = await vault.Storage.ResolveEntryUrlAsync(entry.Id, entry.Revision, vault.Crypto);
            Assert.Equal("https://login.example.invalid/synthetic-user", initial.Uri.AbsoluteUri);

            await vault.Storage.TrashGroupAsync(parent.Id, vault.Crypto);

            await Assert.ThrowsAsync<VaultConflictException>(() => vault.Storage.ResolveEntryUrlAsync(
                entry.Id, entry.Revision, vault.Crypto));
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally
        {
            entry.ClearSecrets();
            child.ClearNotes();
            parent.ClearNotes();
        }
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-url-tests-" + Guid.NewGuid().ToString("N"));

        public Scratch() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            string path = System.IO.Path.GetFullPath(Path);
            string temporary = System.IO.Path.GetFullPath(System.IO.Path.GetTempPath());
            if (!path.StartsWith(temporary, StringComparison.OrdinalIgnoreCase) ||
                !System.IO.Path.GetFileName(path).StartsWith("SQLitePass-url-tests-", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected synthetic URL test directory.");
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
    }
}
