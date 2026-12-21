using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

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

    [Fact]
    public async Task CredentialRotationCanReconfigureKdfAndReopensTheExistingVault()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SQLitePass-kdf-rekey-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "vault.kpd");
        using var current = new MasterKey("current-kdf-rekey-password");
        using var replacement = new MasterKey("replacement-kdf-rekey-password");
        var settings = new AppSettings();
        var initialParameters = new KdfParameters(1, 8192, 1);
        var replacementParameters = new KdfParameters(2, 16384, 1);

        try
        {
            await using (var session = await VaultSession.CreateAsync(path, current, settings, "General", "Recycle Bin",
                kdfParameters: initialParameters))
            {
                var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto);
                var entry = new PwEntry
                {
                    GroupId = Assert.Single(snapshot.Groups, group => !group.IsRoot && !group.IsRecycleBin).Id,
                    Title = "Preserved entry",
                    Password = "preserved secret"
                };
                await session.Storage.SaveEntryAsync(entry, session.Crypto);

                await Assert.ThrowsAsync<InvalidDataException>(() => session.ChangeCredentialAsync(current, replacement,
                    kdfParameters: new KdfParameters(0, 16384, 1)));
                Assert.Equal(initialParameters.Iterations, session.Metadata.KdfIterations);
                Assert.Equal(initialParameters.MemoryKb, session.Metadata.KdfMemoryKb);
                Assert.Equal(initialParameters.Parallelism, session.Metadata.KdfParallelism);
                Assert.Equal("preserved secret", Assert.Single(await session.Storage.LoadEntriesAsync(null, session.Crypto)).Password);

                await session.ChangeCredentialAsync(current, replacement, kdfParameters: replacementParameters);

                Assert.Equal(replacementParameters.Iterations, session.Metadata.KdfIterations);
                Assert.Equal(replacementParameters.MemoryKb, session.Metadata.KdfMemoryKb);
                Assert.Equal(replacementParameters.Parallelism, session.Metadata.KdfParallelism);
                Assert.Equal("preserved secret", Assert.Single(await session.Storage.LoadEntriesAsync(null, session.Crypto)).Password);
            }

            await using var reopened = await VaultSession.OpenAsync(path, replacement, settings, () => Task.FromResult(true));
            Assert.NotNull(reopened);
            Assert.Equal(replacementParameters.Iterations, reopened.Metadata.KdfIterations);
            Assert.Equal(replacementParameters.MemoryKb, reopened.Metadata.KdfMemoryKb);
            Assert.Equal(replacementParameters.Parallelism, reopened.Metadata.KdfParallelism);
            Assert.Equal("preserved secret", Assert.Single(await reopened.Storage.LoadEntriesAsync(null, reopened.Crypto)).Password);
        }
        finally
        {
            string root = Path.GetFullPath(directory);
            string temp = Path.GetFullPath(Path.GetTempPath());
            if (!root.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(root).StartsWith("SQLitePass-kdf-rekey-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            Directory.Delete(root, recursive: true);
        }
    }
}
