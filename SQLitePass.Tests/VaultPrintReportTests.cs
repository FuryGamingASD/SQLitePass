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
}
