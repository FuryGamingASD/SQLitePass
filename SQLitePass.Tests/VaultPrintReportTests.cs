using SQLitePass.Core.Models;

namespace SQLitePass.Tests;

public sealed class VaultPrintReportTests
{
    [Fact]
    public void TableReportUsesSelectedFieldsAndExcludesPasswordsByDefault()
    {
        var root = new PwGroup { Id = Guid.NewGuid(), Name = "Root", IsRoot = true };
        var accounts = new PwGroup { Id = Guid.NewGuid(), ParentId = root.Id, Name = "Accounts" };
        var entry = new PwEntry { GroupId = accounts.Id, Title = "Mail", UserName = "alice", Password = "secret", Url = "https://example.invalid", Notes = "line\nvalue" };
        using var report = VaultPrintReportService.Render(new VaultSnapshot(new VaultMetadata { VaultName = "Test vault" }, [root, accounts], [entry]),
            new VaultPrintOptions(VaultPrintMode.Table, VaultPrintFields.Group | VaultPrintFields.Title | VaultPrintFields.Url));

        Assert.Contains("Root/Accounts", report.Text, StringComparison.Ordinal);
        Assert.Contains("https://example.invalid", report.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", report.Text, StringComparison.Ordinal);
        Assert.False(report.ContainsPlaintextPassword);
    }

    [Fact]
    public void PasswordPrintingRequiresConsentAndDetailedReportEscapesNewlines()
    {
        var root = new PwGroup { Id = Guid.NewGuid(), Name = "Root", IsRoot = true };
        var entry = new PwEntry { GroupId = root.Id, Title = "Mail", Password = "secret", Notes = "line\nvalue" };
        var snapshot = new VaultSnapshot(new VaultMetadata { VaultName = "Test vault" }, [root], [entry]);
        var options = new VaultPrintOptions(VaultPrintMode.Detailed, VaultPrintFields.Title | VaultPrintFields.Password | VaultPrintFields.Notes);

        Assert.Throws<ArgumentException>(() => VaultPrintReportService.Render(snapshot, options));
        using var report = VaultPrintReportService.Render(snapshot, options with { AllowPlaintextPassword = true });
        Assert.Contains("Password: secret", report.Text, StringComparison.Ordinal);
        Assert.Contains("Notes: line", report.Text, StringComparison.Ordinal);
        Assert.True(report.ContainsPlaintextPassword);
    }

    [Fact]
    public void CurrentGroupScopeCanIncludeNestedEntriesAndSkipsRecycleBin()
    {
        var root = new PwGroup { Id = Guid.NewGuid(), Name = "Root", IsRoot = true };
        var accounts = new PwGroup { Id = Guid.NewGuid(), ParentId = root.Id, Name = "Accounts" };
        var nested = new PwGroup { Id = Guid.NewGuid(), ParentId = accounts.Id, Name = "Nested" };
        var recycle = new PwGroup { Id = Guid.NewGuid(), ParentId = root.Id, Name = "Recycle Bin", IsRecycleBin = true };
        var included = new PwEntry { GroupId = nested.Id, Title = "Included" };
        var excluded = new PwEntry { GroupId = recycle.Id, Title = "Excluded" };
        using var report = VaultPrintReportService.Render(
            new VaultSnapshot(new VaultMetadata { VaultName = "Test vault" }, [root, accounts, nested, recycle], [included, excluded]),
            new VaultPrintOptions(VaultPrintMode.Table, VaultPrintFields.Title, VaultPrintScope.CurrentGroup, accounts.Id));

        Assert.Contains("Included", report.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Excluded", report.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HtmlReportIsEscapedAndFileExportIsAtomicWithPrivateTemporaryCleanup()
    {
        using var scratch = new TemporaryDirectory();
        var root = new PwGroup { Id = Guid.NewGuid(), Name = "Root", IsRoot = true };
        var entry = new PwEntry { GroupId = root.Id, Title = "<Mail>", Notes = "a & b" };
        using var report = VaultPrintReportService.Render(new VaultSnapshot(new VaultMetadata { VaultName = "<Vault>" }, [root], [entry]),
            new VaultPrintOptions(VaultPrintMode.Table, VaultPrintFields.Title | VaultPrintFields.Notes));
        string destination = Path.Combine(scratch.Path, "report.html");
        await VaultPrintReportService.WriteFileAsync(destination, report, html: true);

        string html = await File.ReadAllTextAsync(destination);
        Assert.Contains("&lt;Mail&gt;", html, StringComparison.Ordinal);
        Assert.Contains("a &amp; b", html, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(scratch.Path, ".SQLitePass-report-*.tmp"));
    }

    [Fact]
    public async Task TextReportUsesPlainTextAndReplacesDestinationAtomically()
    {
        using var scratch = new TemporaryDirectory();
        var root = new PwGroup { Id = Guid.NewGuid(), Name = "Root", IsRoot = true };
        var entry = new PwEntry { GroupId = root.Id, Title = "<Mail>", Password = "synthetic-password", Notes = "a & b" };
        using var report = VaultPrintReportService.Render(new VaultSnapshot(new VaultMetadata { VaultName = "<Vault>" }, [root], [entry]),
            new VaultPrintOptions(VaultPrintMode.Table, VaultPrintFields.Title | VaultPrintFields.Notes));
        string destination = Path.Combine(scratch.Path, "report.txt");
        await File.WriteAllTextAsync(destination, "old report");

        await VaultPrintReportService.WriteFileAsync(destination, report, html: false);

        string text = await File.ReadAllTextAsync(destination);
        Assert.Contains("<Mail>", text, StringComparison.Ordinal);
        Assert.Contains("a & b", text, StringComparison.Ordinal);
        Assert.DoesNotContain("&lt;Mail&gt;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-password", text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(scratch.Path, ".SQLitePass-report-*.tmp"));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SQLitePass-print-test-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
    }
}
