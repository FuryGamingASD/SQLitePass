using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class PasswordGeneratorPreviewTests
{
    [Fact]
    public void PreviewIsBoundedShowsMultipleResultsAndUsesSharedQualityEstimate()
    {
        var options = new PasswordGeneratorOptions
        {
            UsePattern = true,
            Pattern = "H{12}",
            EachCharacterAtMostOnce = true
        };

        PasswordGeneratorPreviewResult preview = PasswordGeneratorPreview.Generate(
            options, maximumPasswordCount: 7, timeLimit: TimeSpan.FromSeconds(5));

        Assert.Equal(7, preview.Passwords.Count);
        Assert.All(preview.Passwords, password =>
        {
            Assert.Equal(12, password.Length);
            Assert.Equal(password.Length, password.Distinct().Count());
        });
        double expectedAverage = preview.Passwords.Average(password => PasswordGenerator.EstimateQualityBits(password));
        Assert.Equal(expectedAverage, Assert.IsType<double>(preview.AverageQualityBits), 8);
    }

    [Fact]
    public void PreviewDeadlineKeepsTwoChoicesAndCancellationStopsGeneration()
    {
        var options = new PasswordGeneratorOptions { Length = 20 };
        PasswordGeneratorPreviewResult preview = PasswordGeneratorPreview.Generate(
            options, maximumPasswordCount: 50, timeLimit: TimeSpan.Zero);
        Assert.Equal(2, preview.Passwords.Count);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => PasswordGeneratorPreview.Generate(
            options, maximumPasswordCount: 50, timeLimit: TimeSpan.FromSeconds(1), cancellation.Token));
    }

    [Fact]
    public void PreviewRejectsOutOfRangeResultBounds()
    {
        var options = new PasswordGeneratorOptions();
        Assert.Throws<ArgumentOutOfRangeException>(() => PasswordGeneratorPreview.Generate(
            options, maximumPasswordCount: 0, timeLimit: TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PasswordGeneratorPreview.Generate(
            options, maximumPasswordCount: PasswordGeneratorPreview.MaximumPasswordCount + 1,
            timeLimit: TimeSpan.FromSeconds(1)));
    }
}
