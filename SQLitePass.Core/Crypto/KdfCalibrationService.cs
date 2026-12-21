using System.Diagnostics;
using System.Security.Cryptography;

namespace SQLitePass.Core.Crypto;

public static class KdfCalibrationService
{
    public const int MinimumTargetMilliseconds = 100;
    public const int MaximumTargetMilliseconds = 10_000;

    public static async Task<KdfCalibrationResult> CalibrateAsync(MasterKey masterKey, int memoryKb,
        int parallelism, int targetMilliseconds = 1_000, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(masterKey);
        if (targetMilliseconds is < MinimumTargetMilliseconds or > MaximumTargetMilliseconds)
            throw new ArgumentOutOfRangeException(nameof(targetMilliseconds),
                $"Il tempo obiettivo deve essere compreso tra {MinimumTargetMilliseconds} e {MaximumTargetMilliseconds} millisecondi.");

        var oneIteration = new KdfParameters(1, memoryKb, parallelism);
        oneIteration.Validate();
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stopwatch = Stopwatch.StartNew();
                byte[] key = CryptoEngine.DeriveKeyArgon2(masterKey, salt, 1, memoryKb, parallelism);
                stopwatch.Stop();
                CryptographicOperations.ZeroMemory(key);
                cancellationToken.ThrowIfCancellationRequested();

                TimeSpan measured = stopwatch.Elapsed > TimeSpan.Zero ? stopwatch.Elapsed : TimeSpan.FromTicks(1);
                double rawIterations = targetMilliseconds / measured.TotalMilliseconds;
                bool maximumReached = rawIterations > CryptoEngine.MaximumKdfIterations;
                int iterations = maximumReached
                    ? CryptoEngine.MaximumKdfIterations
                    : Math.Clamp((int)Math.Floor(rawIterations), 1, CryptoEngine.MaximumKdfIterations);
                var parameters = new KdfParameters(iterations, memoryKb, parallelism);
                return new KdfCalibrationResult(parameters, measured,
                    TimeSpan.FromTicks(checked(measured.Ticks * iterations)), TimeSpan.FromMilliseconds(targetMilliseconds),
                    maximumReached);
            }, cancellationToken).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(salt); }
    }
}
