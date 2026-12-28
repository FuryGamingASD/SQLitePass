using System.Globalization;

namespace SQLitePass.Core.Services;

/// <summary>Compares a manually recorded UTC reference with a local clock sample. No network or vault access.</summary>
public sealed class OtpClockComparison(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    public static readonly TimeSpan MaximumSampleAge = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MaximumReferenceUncertainty = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan MaximumCaptureDuration = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan ClockChangeTolerance = TimeSpan.FromSeconds(1);
    private static readonly string[] UtcFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.F'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FF'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFF'Z'"
    ];

    public sealed class Sample
    {
        internal DateTimeOffset Utc { get; }
        internal long Before { get; }
        internal TimeSpan CaptureDuration { get; }
        internal OtpClockComparison Owner { get; }
        internal Sample(OtpClockComparison owner, DateTimeOffset utc, long before, TimeSpan duration)
            => (Owner, Utc, Before, CaptureDuration) = (owner, utc, before, duration);
        public DateTimeOffset LocalUtc => Utc;
    }

    public readonly record struct Result(TimeSpan ReferenceMinusLocal, TimeSpan Uncertainty);

    public static bool TryParseUncertainty(string? milliseconds, out TimeSpan uncertainty)
    {
        uncertainty = default;
        if (milliseconds is null || milliseconds.Length is < 1 or > 5 ||
            milliseconds.AsSpan().IndexOfAnyExceptInRange('0', '9') >= 0 ||
            !int.TryParse(milliseconds, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
            value < 0 || value > MaximumReferenceUncertainty.TotalMilliseconds) return false;
        uncertainty = TimeSpan.FromMilliseconds(value);
        return true;
    }

    public static (string Offset, string Uncertainty) FormatResult(Result result, CultureInfo culture)
    {
        // Account for rounding the displayed offset to milliseconds.
        long offsetTicks = result.ReferenceMinusLocal.Ticks;
        double extra = offsetTicks % TimeSpan.TicksPerMillisecond == 0 ? 0 : 0.5;
        double uncertaintyMilliseconds = Math.Ceiling(result.Uncertainty.TotalMilliseconds + extra);
        return (result.ReferenceMinusLocal.TotalSeconds.ToString("+0.000;-0.000;0.000", culture),
            (uncertaintyMilliseconds / 1000).ToString("0.000", culture));
    }

    public Sample Capture()
    {
        long before = _clock.GetTimestamp();
        DateTimeOffset utc = _clock.GetUtcNow().ToUniversalTime();
        long after = _clock.GetTimestamp();
        TimeSpan duration = _clock.GetElapsedTime(before, after);
        if (duration < TimeSpan.Zero || duration > MaximumCaptureDuration)
            throw new InvalidOperationException("The local clock could not be sampled reliably.");
        return new Sample(this, utc, before, duration);
    }

    public Result Compare(Sample sample, string referenceUtc, TimeSpan referenceUncertainty)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (!ReferenceEquals(sample.Owner, this)) throw new ArgumentException("The sample belongs to another clock comparison.", nameof(sample));
        if (referenceUncertainty < TimeSpan.Zero || referenceUncertainty > MaximumReferenceUncertainty)
            throw new ArgumentOutOfRangeException(nameof(referenceUncertainty));
        if (referenceUtc is null || (referenceUtc.Length != 20 &&
            (referenceUtc.Length is < 22 or > 24 || referenceUtc[19] != '.' ||
             referenceUtc.AsSpan(20, referenceUtc.Length - 21).IndexOfAnyExceptInRange('0', '9') >= 0)) ||
            !DateTimeOffset.TryParseExact(referenceUtc, UtcFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset reference) ||
            reference < DateTimeOffset.UnixEpoch)
            throw new FormatException("Enter a UTC timestamp in ISO 8601 format ending in Z.");

        long before = _clock.GetTimestamp();
        DateTimeOffset current = _clock.GetUtcNow().ToUniversalTime();
        long after = _clock.GetTimestamp();
        TimeSpan elapsed = _clock.GetElapsedTime(sample.Before, before);
        TimeSpan currentCapture = _clock.GetElapsedTime(before, after);
        if (elapsed < TimeSpan.Zero || elapsed > MaximumSampleAge || currentCapture < TimeSpan.Zero ||
            currentCapture > MaximumCaptureDuration ||
            ((current - sample.Utc) - elapsed).Duration() > ClockChangeTolerance + sample.CaptureDuration + currentCapture)
            throw new InvalidOperationException("The sample expired or the local clock changed. Capture again.");

        // A timestamp without fractional seconds may have been truncated by the reference clock.
        TimeSpan resolution = TimeSpan.FromTicks(referenceUtc.Length switch
        {
            20 => TimeSpan.TicksPerSecond,
            22 => TimeSpan.TicksPerMillisecond * 100,
            23 => TimeSpan.TicksPerMillisecond * 10,
            _ => TimeSpan.TicksPerMillisecond
        });
        return new Result(reference - sample.Utc, referenceUncertainty + sample.CaptureDuration + resolution);
    }
}
