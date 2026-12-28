using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class KeePassMasterKeyChangePolicyTests
{
    private static readonly DateTime Changed = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(-1, -1, 0, MasterKeyChangeState.Current)]
    [InlineData(30, -1, 29, MasterKeyChangeState.Current)]
    [InlineData(30, -1, 30, MasterKeyChangeState.Recommended)]
    [InlineData(30, 60, 59, MasterKeyChangeState.Recommended)]
    [InlineData(30, 60, 60, MasterKeyChangeState.Required)]
    [InlineData(0, -1, 0, MasterKeyChangeState.Recommended)]
    [InlineData(-1, 0, 0, MasterKeyChangeState.Required)]
    public void EvaluatesPerVaultIntervalsByElapsedUtcDays(int recommendDays, int forceDays, int elapsedDays,
        MasterKeyChangeState expected)
    {
        Assert.Equal(expected, KeePassMasterKeyChangePolicy.Evaluate(recommendDays, forceDays, false,
            Changed, Changed.AddDays(elapsedDays)));
    }

    [Fact]
    public void OneTimeForceTakesPrecedenceAndUnknownOrFutureDatesDoNotExpire()
    {
        Assert.Equal(MasterKeyChangeState.Required,
            KeePassMasterKeyChangePolicy.Evaluate(-1, -1, true, null, Changed));
        Assert.Equal(MasterKeyChangeState.Current,
            KeePassMasterKeyChangePolicy.Evaluate(0, 0, false, null, Changed));
        Assert.Equal(MasterKeyChangeState.Current,
            KeePassMasterKeyChangePolicy.Evaluate(0, 0, false, Changed.AddDays(1), Changed));
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(int.MinValue)]
    public void RejectsIntervalsBelowKeePassNeverSentinel(int days)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            KeePassMasterKeyChangePolicy.Evaluate(days, -1, false, Changed, Changed));
    }
}
