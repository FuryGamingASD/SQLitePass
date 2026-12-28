namespace SQLitePass.Core.Services;

public enum MasterKeyChangeState
{
    Current,
    Recommended,
    Required
}

/// <summary>Evaluates per-vault KeePass key-change metadata without changing a key or a clock.</summary>
public static class KeePassMasterKeyChangePolicy
{
    public static MasterKeyChangeState Evaluate(int? recommendAfterDays, int? forceAfterDays,
        bool forceOnce, DateTime? lastChangedUtc, DateTime nowUtc)
    {
        ValidateDays(recommendAfterDays, nameof(recommendAfterDays));
        ValidateDays(forceAfterDays, nameof(forceAfterDays));
        if (forceOnce) return MasterKeyChangeState.Required;
        if (lastChangedUtc is not DateTime changed) return MasterKeyChangeState.Current;
        DateTime changedUtc = changed.Kind == DateTimeKind.Utc ? changed : changed.ToUniversalTime();
        DateTime currentUtc = nowUtc.Kind == DateTimeKind.Utc ? nowUtc : nowUtc.ToUniversalTime();
        if (currentUtc < changedUtc) return MasterKeyChangeState.Current;

        TimeSpan elapsed = currentUtc - changedUtc;
        if (forceAfterDays is >= 0 && elapsed.TotalDays >= forceAfterDays.Value)
            return MasterKeyChangeState.Required;
        if (recommendAfterDays is >= 0 && elapsed.TotalDays >= recommendAfterDays.Value)
            return MasterKeyChangeState.Recommended;
        return MasterKeyChangeState.Current;
    }

    public static void ValidateDays(int? days, string parameterName)
    {
        if (days is < -1)
            throw new ArgumentOutOfRangeException(parameterName, "KeePass master-key change intervals must be -1 (never) or non-negative days.");
    }
}
