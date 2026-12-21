namespace SQLitePass.Core.Crypto;

public sealed record KdfCalibrationResult(
    KdfParameters Parameters,
    TimeSpan OneIterationDuration,
    TimeSpan EstimatedDuration,
    TimeSpan TargetDuration,
    bool MaximumIterationsReached);
