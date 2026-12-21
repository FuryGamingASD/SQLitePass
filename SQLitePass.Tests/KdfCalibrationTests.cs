using SQLitePass.Core.Crypto;

namespace SQLitePass.Tests;

public sealed class KdfCalibrationTests
{
    [Fact]
    public async Task CalibrationReturnsValidatedParametersAndAnEstimateFromTheMeasuredIteration()
    {
        using var master = new MasterKey("synthetic-kdf-calibration-password");
        KdfCalibrationResult result = await KdfCalibrationService.CalibrateAsync(master,
            memoryKb: 8192, parallelism: 1, targetMilliseconds: 100);

        result.Parameters.Validate();
        Assert.InRange(result.Parameters.Iterations, 1, CryptoEngine.MaximumKdfIterations);
        Assert.True(result.OneIterationDuration > TimeSpan.Zero);
        Assert.True(result.EstimatedDuration > TimeSpan.Zero);
        Assert.Equal(result.OneIterationDuration.Ticks * result.Parameters.Iterations, result.EstimatedDuration.Ticks);
        Assert.Equal(TimeSpan.FromMilliseconds(100), result.TargetDuration);
    }

    [Fact]
    public async Task CalibrationValidatesItsTargetAndHonorsCancellation()
    {
        using var master = new MasterKey("synthetic-kdf-calibration-password");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => KdfCalibrationService.CalibrateAsync(
            master, memoryKb: 8192, parallelism: 1, targetMilliseconds: 99));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => KdfCalibrationService.CalibrateAsync(
            master, memoryKb: 8192, parallelism: 1, targetMilliseconds: 10_001));
        await Assert.ThrowsAsync<InvalidDataException>(() => KdfCalibrationService.CalibrateAsync(
            master, memoryKb: 4096, parallelism: 1, targetMilliseconds: 100));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => KdfCalibrationService.CalibrateAsync(
            master, memoryKb: 8192, parallelism: 1, targetMilliseconds: 100, cancellation.Token));
    }
}
