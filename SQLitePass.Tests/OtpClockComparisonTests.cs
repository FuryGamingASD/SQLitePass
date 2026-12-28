using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class OtpClockComparisonTests
{
    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Utc = DateTimeOffset.Parse("2026-01-01T12:00:00Z");
        internal long Stamp;
        internal long ReadCost;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Stamp;
        public override DateTimeOffset GetUtcNow() { Stamp += ReadCost; return Utc; }
        internal void Advance(TimeSpan monotonic, TimeSpan? wall = null)
        {
            Stamp += monotonic.Ticks;
            Utc += wall ?? monotonic;
        }
    }

    [Theory]
    [InlineData("2026-01-01T12:00:02.500Z", 2500, 1)]
    [InlineData("2026-01-01T11:59:58Z", -2000, 1000)]
    [InlineData("2026-01-01T12:00:00.1Z", 100, 100)]
    [InlineData("2026-01-01T12:00:00.12Z", 120, 10)]
    public void ComparesReferenceAtCaptureWithSignedOffset(string reference, int milliseconds, int resolution)
    {
        var clock = new Clock { ReadCost = TimeSpan.FromMilliseconds(5).Ticks };
        var comparison = new OtpClockComparison(clock);
        var sample = comparison.Capture();
        clock.Advance(TimeSpan.FromSeconds(10));
        var result = comparison.Compare(sample, reference, TimeSpan.FromMilliseconds(100));
        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), result.ReferenceMinusLocal);
        Assert.Equal(TimeSpan.FromMilliseconds(105 + resolution), result.Uncertainty);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-01-01T12:00:00")]
    [InlineData("2026-01-01T12:00:00+00:00")]
    [InlineData("2026-01-01T12:00:00.Z")]
    [InlineData("2026-01-01T12:00:00.1234Z")]
    [InlineData("2026-01-01T12:00:00.1 Z")]
    [InlineData("2026-02-30T12:00:00Z")]
    [InlineData("1969-12-31T23:59:59Z")]
    [InlineData("2026-01-01T12:00:00z")]
    public void RejectsMalformedOrNonUtcReference(string reference)
    {
        var comparison = new OtpClockComparison(new Clock());
        Assert.Throws<FormatException>(() => comparison.Compare(comparison.Capture(), reference, TimeSpan.Zero));
    }

    [Fact]
    public void RejectsExpiredSamplesClockChangesAndForeignSamples()
    {
        var clock = new Clock();
        var comparison = new OtpClockComparison(clock);
        var sample = comparison.Capture();
        Assert.Throws<ArgumentException>(() => new OtpClockComparison(clock).Compare(sample, "2026-01-01T12:00:00Z", TimeSpan.Zero));
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromTicks(1));
        Assert.Throws<InvalidOperationException>(() => comparison.Compare(sample, "2026-01-01T12:00:00Z", TimeSpan.Zero));
        sample = comparison.Capture();
        clock.Advance(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(-3));
        Assert.Throws<InvalidOperationException>(() => comparison.Compare(sample, "2026-01-01T12:00:00Z", TimeSpan.Zero));
    }

    [Fact]
    public void RejectsUnreliableSamplingAndOutOfRangeUncertainty()
    {
        var clock = new Clock { ReadCost = TimeSpan.FromMilliseconds(101).Ticks };
        var comparison = new OtpClockComparison(clock);
        Assert.Throws<InvalidOperationException>(() => comparison.Capture());
        clock.ReadCost = 0;
        var sample = comparison.Capture();
        Assert.Throws<ArgumentOutOfRangeException>(() => comparison.Compare(sample, "2026-01-01T12:00:00Z", TimeSpan.FromTicks(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => comparison.Compare(sample, "2026-01-01T12:00:00Z", TimeSpan.FromSeconds(61)));
        Assert.False(OtpClockComparison.TryParseUncertainty("1\0", out _));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("60000", true)]
    [InlineData("60001", false)]
    [InlineData("-1", false)]
    [InlineData(" 1", false)]
    [InlineData("1,5", false)]
    public void ParsesBoundedUncertainty(string text, bool valid) =>
        Assert.Equal(valid, OtpClockComparison.TryParseUncertainty(text, out _));

    [Fact]
    public void ComparisonDoesNotChangeTheClockOrTotpPeriodBoundary()
    {
        var clock = new Clock { Utc = DateTimeOffset.FromUnixTimeSeconds(30).AddMilliseconds(-1) };
        var entry = new SQLitePass.Core.Models.PwEntry();
        entry.CustomFields.Add(new SQLitePass.Core.Models.PwCustomField
        {
            Key = "TimeOtp-Secret", Value = "12345678901234567890", IsProtected = true
        });
        var comparison = new OtpClockComparison(clock);
        var sample = comparison.Capture();
        var before = TimeOtpService.Generate(entry, clock.Utc);
        _ = comparison.Compare(sample, "1970-01-01T00:00:30Z", TimeSpan.FromMilliseconds(10));
        Assert.Equal(before, TimeOtpService.Generate(entry, clock.Utc));
        clock.Advance(TimeSpan.FromMilliseconds(1));
        var after = TimeOtpService.Generate(entry, clock.Utc);
        Assert.NotEqual(before.Value, after.Value);
        Assert.Equal(TimeSpan.FromSeconds(30), after.TimeUntilExpiry);
        entry.ClearSecrets();
    }
}
