using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class RecentVaultHistoryTests
{
    [Fact]
    public void AlternativeSkipsTheCurrentPathAndHandlesAnEmptyHistory()
    {
        Assert.Equal("second", RecentVaultHistory.FindAlternative(["first", "second"], "first"));
        Assert.Null(RecentVaultHistory.FindAlternative(["first"], "first"));
        Assert.Null(RecentVaultHistory.FindAlternative(null, "first"));
        Assert.Equal(OperatingSystem.IsWindows() ? null : "Vault", RecentVaultHistory.FindAlternative(["Vault"], "vault"));
    }

    [Fact]
    public void RecordingPromotesDeduplicatesAndLimitsHistory()
    {
        var settings = new AppSettings { RecentVaults = Enumerable.Range(0, 12).Select(i => $"vault-{i}").ToList() };
        RecentVaultHistory.Record(settings, "vault-4");
        Assert.Equal("vault-4", settings.LastOpenedVaultPath);
        Assert.Equal(10, settings.RecentVaults.Count);
        Assert.Equal("vault-4", settings.RecentVaults[0]);
        Assert.Single(settings.RecentVaults, path => path == "vault-4");
        RecentVaultHistory.Record(settings, "  ");
        Assert.Equal("vault-4", settings.LastOpenedVaultPath);
    }

    [Fact]
    public void HistoryUsesPlatformPathComparison()
    {
        var paths = RecentVaultHistory.Normalize(["Vault", "vault", "Vault", "", "  "]);
        Assert.Equal(OperatingSystem.IsWindows() ? 1 : 2, paths.Count);
        Assert.Equal("Vault", paths[0]);
    }

    [Fact]
    public void EditingIsStagedAndClearRemainsExplicit()
    {
        var original = new List<string> { "first", "second", "third" };
        var edit = new RecentVaultEditSession(original);
        Assert.False(edit.HasChanges);
        edit.Remove("second");
        edit.Remove("unknown");
        Assert.True(edit.HasChanges);
        Assert.Equal(["first", "third"], edit.Items);
        Assert.Equal(["second"], edit.GetChanges().Removed);
        Assert.False(edit.GetChanges().ClearAll);
        Assert.Equal(3, original.Count);
        edit.Clear();
        Assert.True(edit.GetChanges().ClearAll);
        Assert.Empty(edit.Items);
        Assert.Equal(3, original.Count);
    }

    [Fact]
    public void RemovingCurrentSelectionFallsBackAndOtherSelectionsArePreserved()
    {
        var settings = new AppSettings { RecentVaults = ["first", "second"], LastOpenedVaultPath = "first" };
        var changes = new RecentVaultChanges(["first"]);
        RecentVaultHistory.Apply(settings, changes);
        Assert.Equal(["second"], settings.RecentVaults);
        Assert.Equal("second", settings.LastOpenedVaultPath);
        Assert.Equal("second", RecentVaultHistory.ResolveSelection("first", changes, settings));
        Assert.Equal("typed-path", RecentVaultHistory.ResolveSelection("typed-path", changes, settings));
        RecentVaultHistory.Apply(settings, new RecentVaultChanges(["second"]));
        Assert.Null(settings.LastOpenedVaultPath);
    }

    [Fact]
    public void ClearingHistoryNeverDeletesVaultFiles()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SQLitePass-recent-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            string vault = Path.Combine(folder, "synthetic.kpd");
            File.WriteAllText(vault, "synthetic fixture");
            var settings = new AppSettings { RecentVaults = [vault], LastOpenedVaultPath = vault };
            var changes = new RecentVaultChanges([], ClearAll: true);
            RecentVaultHistory.Apply(settings, changes);
            Assert.Empty(settings.RecentVaults);
            Assert.Null(settings.LastOpenedVaultPath);
            Assert.Empty(RecentVaultHistory.ResolveSelection(vault, changes, settings));
            Assert.Equal("synthetic fixture", File.ReadAllText(vault));
        }
        finally { DeleteFixture(folder); }
    }

    [Fact]
    public void ApplyingRemovalToLatestSettingsPreservesConcurrentChanges()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SQLitePass-recent-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AppSettingsStore(folder);
            store.Update(settings => RecentVaultHistory.Record(settings, "first"));
            var edit = new RecentVaultEditSession(store.Load().RecentVaults);
            edit.Remove("first");
            new AppSettingsStore(folder).Update(settings =>
            {
                RecentVaultHistory.Record(settings, "second");
                settings.Language = "it";
            });
            store.Update(settings => RecentVaultHistory.Apply(settings, edit.GetChanges()));
            var saved = store.Load();
            Assert.Equal(["second"], saved.RecentVaults);
            Assert.Equal("second", saved.LastOpenedVaultPath);
            Assert.Equal("it", saved.Language);
        }
        finally { DeleteFixture(folder); }
    }

    private static void DeleteFixture(string folder)
    {
        string resolved = Path.GetFullPath(folder);
        if (!string.Equals(Path.GetDirectoryName(resolved), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(resolved).StartsWith("SQLitePass-recent-", StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid test cleanup path.");
        if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
    }
}
