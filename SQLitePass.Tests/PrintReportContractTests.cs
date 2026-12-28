using SQLitePass.Core.Models;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Tests;

public sealed class PrintReportContractTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task SpoolerCleansPrivateFileAfterSuccessFailureOrCancellation(bool fail, bool cancel)
    {
        using var scratch = new Scratch();
        using var cancellation = new CancellationTokenSource();
        Task Submit(string path, CancellationToken token)
        {
            Assert.True(File.Exists(path));
            Assert.Equal("Synthetic report", File.ReadAllText(path));
            if (cancel) { cancellation.Cancel(); token.ThrowIfCancellationRequested(); }
            if (fail) throw new IOException("Synthetic spooler failure");
            return Task.CompletedTask;
        }
        Task Run() => PrintReportLauncher.PrintWithSpoolerAsync("Synthetic report", Submit, cancellation.Token, scratch.Path);
        if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(Run);
        else if (fail) await Assert.ThrowsAsync<IOException>(Run);
        else await Run();
        Assert.Empty(Directory.GetFiles(scratch.Path));
    }

    [Fact]
    public async Task CancelledSpoolerDoesNotCreateAFileOrSubmit()
    {
        using var scratch = new Scratch();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrintReportLauncher.PrintWithSpoolerAsync(
            "Synthetic", (_, _) => throw new InvalidOperationException("Unexpected submission"), cancellation.Token, scratch.Path));
        Assert.Empty(Directory.GetFiles(scratch.Path));
    }

    [Fact]
    public async Task ExportRejectsDatabaseAndPreservesExistingFileOnCancellation()
    {
        using var scratch = new Scratch();
        var root = new PwGroup { IsRoot = true, Name = "Root" };
        var entry = new PwEntry { GroupId = root.Id, Title = "Synthetic" };
        using var document = VaultPrintReportService.Render(new VaultSnapshot(new VaultMetadata(), [root], [entry]), VaultPrintOptions.Default);
        string database = Path.Combine(scratch.Path, "vault.kpd");
        byte[] header = "SQLite format 3\0"u8.ToArray();
        await File.WriteAllBytesAsync(database, header);
        await Assert.ThrowsAsync<ArgumentException>(() => VaultPrintReportService.WriteFileAsync(database, document, false));
        Assert.Equal(header, await File.ReadAllBytesAsync(database));
        string report = Path.Combine(scratch.Path, "report.txt");
        await File.WriteAllTextAsync(report, "previous");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => VaultPrintReportService.WriteFileAsync(report, document, false, cancellation.Token));
        Assert.Equal("previous", await File.ReadAllTextAsync(report));
        Assert.Empty(Directory.GetFiles(scratch.Path, ".SQLitePass-report-*.tmp"));
        entry.ClearSecrets();
    }

    [Fact]
    public void RecycledDescendantsAreExcludedEvenWithoutIndividualFlags()
    {
        var root = new PwGroup { IsRoot = true, Name = "Root" };
        var bin = new PwGroup { IsRecycleBin = true, ParentId = root.Id, Name = "Bin" };
        var child = new PwGroup { ParentId = bin.Id, Name = "Deleted folder" };
        var active = new PwEntry { GroupId = root.Id, Title = "Active", Password = "synthetic-secret" };
        var deleted = new PwEntry { GroupId = child.Id, Title = "Deleted" };
        var snapshot = new VaultSnapshot(new VaultMetadata(), [root, bin, child], [active, deleted]);
        using var report = VaultPrintReportService.Render(snapshot, VaultPrintOptions.Default);
        Assert.Contains("Active", report.Text);
        Assert.DoesNotContain("Deleted", report.Text);
        Assert.DoesNotContain("synthetic-secret", report.Text);
        Assert.DoesNotContain("synthetic-secret", report.HtmlText);
        active.ClearSecrets(); deleted.ClearSecrets();
    }

    [Fact]
    public void ReportRejectsCyclicGroupsAndHonorsCancellation()
    {
        var group = new PwGroup { Name = "Cycle" };
        group.ParentId = group.Id;
        var snapshot = new VaultSnapshot(new VaultMetadata(), [group], []);
        Assert.Throws<InvalidDataException>(() => VaultPrintReportService.Render(snapshot, VaultPrintOptions.Default));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => VaultPrintReportService.Render(snapshot, VaultPrintOptions.Default, cancellationToken: cancellation.Token));
    }

    [Fact]
    public void TextAndHtmlUseTheSameBoundedFields()
    {
        var root = new PwGroup { IsRoot = true, Name = "Root" };
        var entry = new PwEntry { GroupId = root.Id, Title = "<Synthetic>", Notes = new string('x', 20_000) };
        using var report = VaultPrintReportService.Render(new VaultSnapshot(new VaultMetadata(), [root], [entry]),
            new VaultPrintOptions(VaultPrintMode.Detailed, VaultPrintFields.Title | VaultPrintFields.Notes));
        Assert.Contains(new string('x', 16_384), report.Text);
        Assert.Contains(new string('x', 16_384), report.HtmlText);
        Assert.DoesNotContain(new string('x', 16_385), report.Text);
        Assert.DoesNotContain(new string('x', 16_385), report.HtmlText);
        Assert.Contains("&lt;Synthetic&gt;", report.HtmlText);
        entry.ClearSecrets();
    }

    [Fact]
    public void ReportRejectsExcessiveContentBeforeRendering()
    {
        var root = new PwGroup { IsRoot = true, Name = "Root" };
        string notes = new string('x', 16_384);
        var entries = Enumerable.Range(0, 500).Select(_ => new PwEntry { GroupId = root.Id, Notes = notes }).ToList();
        try
        {
            Assert.Throws<InvalidDataException>(() => VaultPrintReportService.Render(new VaultSnapshot(new VaultMetadata(), [root], entries),
                new VaultPrintOptions(VaultPrintMode.Detailed, VaultPrintFields.Notes)));
        }
        finally { entries.ForEach(entry => entry.ClearSecrets()); }
    }

    [Fact]
    public void HtmlExpansionIsBounded()
    {
        var root = new PwGroup { IsRoot = true, Name = "Root" };
        string notes = new string('&', 16_384);
        var entries = Enumerable.Range(0, 110).Select(_ => new PwEntry { GroupId = root.Id, Notes = notes }).ToList();
        try
        {
            Assert.Throws<InvalidDataException>(() => VaultPrintReportService.Render(new VaultSnapshot(new VaultMetadata(), [root], entries),
                new VaultPrintOptions(VaultPrintMode.Table, VaultPrintFields.Notes)));
        }
        finally { entries.ForEach(entry => entry.ClearSecrets()); }
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sqlitepass-print-contract-" + Guid.NewGuid().ToString("N"));
        public Scratch() => Directory.CreateDirectory(Path);
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
    }
}
