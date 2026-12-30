using System.Diagnostics;

namespace SQLitePass.Core.Services;

public sealed record PasswordGeneratorPreviewResult(
    IReadOnlyList<string> Passwords,
    double? AverageQualityBits);

public static class PasswordGeneratorPreview
{
    public const int MaximumPasswordCount = 50;
    public static readonly TimeSpan DefaultTimeLimit = TimeSpan.FromMilliseconds(1500);

    public static PasswordGeneratorPreviewResult Generate(
        PasswordGeneratorOptions options,
        CancellationToken cancellationToken = default) =>
        Generate(options, MaximumPasswordCount, DefaultTimeLimit, cancellationToken);

    public static PasswordGeneratorPreviewResult Generate(
        PasswordGeneratorOptions options,
        int maximumPasswordCount,
        TimeSpan timeLimit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (maximumPasswordCount is < 1 or > MaximumPasswordCount)
            throw new ArgumentOutOfRangeException(nameof(maximumPasswordCount));
        if (timeLimit < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(timeLimit));

        var passwords = new List<string>(maximumPasswordCount);
        double qualityTotal = 0;
        bool qualityAvailable = true;
        var elapsed = Stopwatch.StartNew();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (passwords.Count >= 2 && elapsed.Elapsed >= timeLimit)
                break;

            string password = PasswordGenerator.Generate(options);
            passwords.Add(password);
            if (password.Length <= PasswordGenerator.MaximumQualityEstimateLength)
                qualityTotal += PasswordGenerator.EstimateQualityBits(password);
            else
                qualityAvailable = false;

            if (passwords.Count >= maximumPasswordCount)
                break;
        }

        return new PasswordGeneratorPreviewResult(passwords.ToArray(),
            qualityAvailable && passwords.Count > 0 ? qualityTotal / passwords.Count : null);
    }
}
