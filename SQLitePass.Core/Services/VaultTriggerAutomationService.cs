namespace SQLitePass.Core.Services;

public enum VaultTriggerEventType
{
    VaultOpened = 1
}

public enum VaultTriggerConditionType
{
    ActiveEntryCountAtLeast = 1
}

public enum VaultTriggerActionType
{
    ShowGenericNotice = 1
}

public enum VaultTriggerAuditOutcome
{
    Disabled = 1,
    InvalidRule,
    ConditionFalse,
    SessionChanged,
    RuleChanged,
    CountUnavailable,
    ActionPending,
    ActionDispatched,
    ActionFailed
}

public enum VaultTriggerDispatchStatus
{
    Completed = 1,
    Duplicate,
    Busy,
    SessionChanged,
    TimedOut,
    AuditUnavailable
}

public sealed class VaultTriggerRule
{
    public Guid Id { get; set; }
    public Guid LocalScopeId { get; set; }
    public Guid VaultId { get; set; }
    public VaultTriggerEventType EventType { get; set; } = VaultTriggerEventType.VaultOpened;
    public VaultTriggerConditionType ConditionType { get; set; } = VaultTriggerConditionType.ActiveEntryCountAtLeast;
    public int MinimumActiveEntries { get; set; } = 1;
    public VaultTriggerActionType ActionType { get; set; } = VaultTriggerActionType.ShowGenericNotice;
    public bool Enabled { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public VaultTriggerRule Copy() => new()
    {
        Id = Id,
        LocalScopeId = LocalScopeId,
        VaultId = VaultId,
        EventType = EventType,
        ConditionType = ConditionType,
        MinimumActiveEntries = MinimumActiveEntries,
        ActionType = ActionType,
        Enabled = Enabled,
        CreatedUtc = CreatedUtc
    };
}

public sealed class VaultTriggerAuditRecord
{
    public Guid Id { get; set; }
    public Guid LocalScopeId { get; set; }
    public Guid VaultId { get; set; }
    public Guid RuleId { get; set; }
    public Guid SessionId { get; set; }
    public VaultTriggerEventType EventType { get; set; }
    public VaultTriggerAuditOutcome Outcome { get; set; }
    public DateTime TimestampUtc { get; set; }

    public VaultTriggerAuditRecord Copy() => new()
    {
        Id = Id,
        LocalScopeId = LocalScopeId,
        VaultId = VaultId,
        RuleId = RuleId,
        SessionId = SessionId,
        EventType = EventType,
        Outcome = Outcome,
        TimestampUtc = TimestampUtc
    };
}

public sealed record VaultTriggerDispatchResult(VaultTriggerDispatchStatus Status, int ActionsDispatched = 0);

/// <summary>Stores local, bounded trigger rules and executes one allow-listed action after authenticated vault open.</summary>
public sealed class VaultTriggerAutomationService(IAppSettingsProvider settingsProvider)
{
    internal const int MaximumStoredRules = 512;
    internal const int MaximumRulesPerVault = 16;
    internal const int MaximumAuditRecords = 256;
    private const int MaximumRememberedSessions = 128;
    private const int MaximumMinimumActiveEntries = 100_000;
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(2);
    private readonly object _dispatchGatesGate = new();
    private readonly Dictionary<DispatchKey, DispatchGateEntry> _dispatchGates = [];
    private readonly object _deduplicationGate = new();
    private readonly HashSet<DispatchKey> _processedSessionIds = [];
    private readonly Queue<DispatchKey> _processedSessionOrder = new();

    private readonly record struct DispatchKey(Guid LocalScopeId, Guid VaultId, Guid SessionId);

    private sealed class DispatchGateEntry
    {
        internal readonly SemaphoreSlim Semaphore = new(1, 1);
        internal int References;
    }

    public VaultTriggerRule CreateRule(Guid localScopeId, Guid vaultId, int minimumActiveEntries)
    {
        ValidateScope(localScopeId, vaultId);
        ValidateMinimum(minimumActiveEntries);
        var rule = new VaultTriggerRule
        {
            Id = Guid.NewGuid(),
            LocalScopeId = localScopeId,
            VaultId = vaultId,
            MinimumActiveEntries = minimumActiveEntries,
            Enabled = false,
            CreatedUtc = DateTime.UtcNow
        };
        settingsProvider.Update(settings =>
        {
            int scopedCount = settings.VaultTriggerRules.Count(item => item.LocalScopeId == localScopeId && item.VaultId == vaultId);
            if (scopedCount >= MaximumRulesPerVault || settings.VaultTriggerRules.Count >= MaximumStoredRules)
                throw new InvalidOperationException("The local trigger rule limit has been reached.");
            settings.VaultTriggerRules.Add(rule.Copy());
        });
        return rule.Copy();
    }

    public IReadOnlyList<VaultTriggerRule> GetRules(Guid localScopeId, Guid vaultId)
    {
        ValidateScope(localScopeId, vaultId);
        return settingsProvider.Load().VaultTriggerRules
            .Where(item => item.LocalScopeId == localScopeId && item.VaultId == vaultId)
            .Take(MaximumRulesPerVault).Select(item => item.Copy()).ToArray();
    }

    public bool UpdateRule(Guid localScopeId, Guid vaultId, Guid ruleId, int minimumActiveEntries)
    {
        ValidateScope(localScopeId, vaultId);
        ValidateMinimum(minimumActiveEntries);
        bool updated = false;
        settingsProvider.Update(settings =>
        {
            VaultTriggerRule? rule = FindRule(settings, localScopeId, vaultId, ruleId);
            if (rule == null || !IsSupported(rule)) return;
            rule.MinimumActiveEntries = minimumActiveEntries;
            updated = true;
        });
        return updated;
    }

    public bool SetEnabled(Guid localScopeId, Guid vaultId, Guid ruleId, bool enabled)
    {
        ValidateScope(localScopeId, vaultId);
        bool updated = false;
        settingsProvider.Update(settings =>
        {
            VaultTriggerRule? rule = FindRule(settings, localScopeId, vaultId, ruleId);
            if (rule == null || enabled && !IsSupported(rule)) return;
            rule.Enabled = enabled;
            updated = true;
        });
        return updated;
    }

    public bool DeleteRule(Guid localScopeId, Guid vaultId, Guid ruleId)
    {
        ValidateScope(localScopeId, vaultId);
        bool removed = false;
        settingsProvider.Update(settings => removed = settings.VaultTriggerRules.RemoveAll(item =>
            item.Id == ruleId && item.LocalScopeId == localScopeId && item.VaultId == vaultId) > 0);
        return removed;
    }

    public bool Preview(Guid localScopeId, Guid vaultId, Guid ruleId, int activeEntryCount)
    {
        ValidateScope(localScopeId, vaultId);
        if (activeEntryCount < 0) throw new ArgumentOutOfRangeException(nameof(activeEntryCount));
        VaultTriggerRule? rule = settingsProvider.Load().VaultTriggerRules.FirstOrDefault(item =>
            item.Id == ruleId && item.LocalScopeId == localScopeId && item.VaultId == vaultId);
        return rule != null && IsSupported(rule) && activeEntryCount >= rule.MinimumActiveEntries;
    }

    public IReadOnlyList<VaultTriggerAuditRecord> GetRecentAudit(Guid localScopeId, Guid vaultId, int limit = 100)
    {
        ValidateScope(localScopeId, vaultId);
        if (limit is < 1 or > MaximumAuditRecords) throw new ArgumentOutOfRangeException(nameof(limit));
        return settingsProvider.Load().VaultTriggerAudit.Where(item =>
                item.LocalScopeId == localScopeId && item.VaultId == vaultId)
            .TakeLast(limit).Reverse().Select(item => item.Copy()).ToArray();
    }

    public async Task<VaultTriggerDispatchResult> DispatchVaultOpenedAsync(Guid localScopeId, Guid vaultId,
        Guid sessionId, Func<CancellationToken, Task<int>> countActiveEntries,
        Func<bool> isSessionCurrent, Action showGenericNotice, CancellationToken cancellationToken = default)
    {
        ValidateScope(localScopeId, vaultId);
        if (sessionId == Guid.Empty) throw new ArgumentException("A session identity is required.", nameof(sessionId));
        ArgumentNullException.ThrowIfNull(countActiveEntries);
        ArgumentNullException.ThrowIfNull(isSessionCurrent);
        ArgumentNullException.ThrowIfNull(showGenericNotice);
        DispatchKey dispatchKey = new(localScopeId, vaultId, sessionId);
        DispatchGateEntry gate = AcquireDispatchGate(dispatchKey with { SessionId = Guid.Empty });
        bool acquired = false;

        try
        {
            if (!await gate.Semaphore.WaitAsync(0, cancellationToken).ConfigureAwait(true))
                return new(VaultTriggerDispatchStatus.Busy);
            acquired = true;
            if (!TryRememberSession(dispatchKey)) return new(VaultTriggerDispatchStatus.Duplicate);
            if (!isSessionCurrent()) return new(VaultTriggerDispatchStatus.SessionChanged);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(EventTimeout);
            VaultTriggerRule[] rules;
            try
            {
                rules = settingsProvider.Load().VaultTriggerRules
                    .Where(item => item.LocalScopeId == localScopeId && item.VaultId == vaultId)
                    .Take(MaximumRulesPerVault).Select(item => item.Copy()).ToArray();
            }
            catch (Exception exception) when (IsSettingsFailure(exception))
            { return new(VaultTriggerDispatchStatus.AuditUnavailable); }
            if (rules.Length == 0) return new(VaultTriggerDispatchStatus.Completed);

            int? activeCount = null;
            if (rules.Any(item => item.Enabled && IsSupported(item)))
            {
                try { activeCount = await countActiveEntries(timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(true); }
                catch (OperationCanceledException)
                {
                    VaultTriggerAuditOutcome outcome = cancellationToken.IsCancellationRequested
                        ? VaultTriggerAuditOutcome.SessionChanged : VaultTriggerAuditOutcome.CountUnavailable;
                    return RecordForRules(localScopeId, vaultId, sessionId, rules.Where(item => item.Enabled), outcome);
                }
                catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
                { return RecordForRules(localScopeId, vaultId, sessionId, rules.Where(item => item.Enabled), VaultTriggerAuditOutcome.CountUnavailable); }
                if (activeCount < 0) return RecordForRules(localScopeId, vaultId, sessionId, rules.Where(item => item.Enabled), VaultTriggerAuditOutcome.CountUnavailable);
            }

            int dispatched = 0;
            foreach (VaultTriggerRule rule in rules)
            {
                if (!IsSupported(rule))
                {
                    if (!TryAppendAudit(localScopeId, vaultId, rule.Id, sessionId, VaultTriggerAuditOutcome.InvalidRule, out _))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                    continue;
                }
                if (!rule.Enabled)
                {
                    if (!TryAppendAudit(localScopeId, vaultId, rule.Id, sessionId, VaultTriggerAuditOutcome.Disabled, out _))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                    continue;
                }
                if (!isSessionCurrent())
                {
                    if (!TryAppendAudit(localScopeId, vaultId, rule.Id, sessionId, VaultTriggerAuditOutcome.SessionChanged, out _))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                    return new(VaultTriggerDispatchStatus.SessionChanged, dispatched);
                }
                if (activeCount < rule.MinimumActiveEntries)
                {
                    if (!TryAppendAudit(localScopeId, vaultId, rule.Id, sessionId, VaultTriggerAuditOutcome.ConditionFalse, out _))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                    continue;
                }
                if (!IsRuleStillEnabled(rule))
                {
                    if (!TryAppendAudit(localScopeId, vaultId, rule.Id, sessionId, VaultTriggerAuditOutcome.RuleChanged, out _))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                    continue;
                }
                if (!isSessionCurrent())
                {
                    if (!TryAppendAudit(localScopeId, vaultId, rule.Id, sessionId, VaultTriggerAuditOutcome.SessionChanged, out _))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                    return new(VaultTriggerDispatchStatus.SessionChanged, dispatched);
                }

                if (!TryAppendAudit(localScopeId, vaultId, rule.Id, sessionId, VaultTriggerAuditOutcome.ActionPending, out Guid auditId))
                    return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                if (!isSessionCurrent() || !IsRuleStillEnabled(rule))
                {
                    VaultTriggerAuditOutcome outcome = isSessionCurrent()
                        ? VaultTriggerAuditOutcome.RuleChanged : VaultTriggerAuditOutcome.SessionChanged;
                    if (!TryCompleteAudit(auditId, outcome)) return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                    if (outcome == VaultTriggerAuditOutcome.SessionChanged)
                        return new(VaultTriggerDispatchStatus.SessionChanged, dispatched);
                    continue;
                }
                try
                {
                    showGenericNotice();
                    dispatched++;
                    if (!TryCompleteAudit(auditId, VaultTriggerAuditOutcome.ActionDispatched))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                }
                catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
                {
                    if (!TryCompleteAudit(auditId, VaultTriggerAuditOutcome.ActionFailed))
                        return new(VaultTriggerDispatchStatus.AuditUnavailable, dispatched);
                }
            }
            return new(VaultTriggerDispatchStatus.Completed, dispatched);
        }
        finally
        {
            if (acquired) gate.Semaphore.Release();
            ReleaseDispatchGate(dispatchKey with { SessionId = Guid.Empty }, gate);
        }
    }

    private VaultTriggerDispatchResult RecordForRules(Guid scope, Guid vault, Guid session,
        IEnumerable<VaultTriggerRule> rules, VaultTriggerAuditOutcome outcome)
    {
        foreach (VaultTriggerRule rule in rules)
            if (!TryAppendAudit(scope, vault, rule.Id, session, outcome, out _))
                return new(VaultTriggerDispatchStatus.AuditUnavailable);
        return new(outcome == VaultTriggerAuditOutcome.SessionChanged
            ? VaultTriggerDispatchStatus.SessionChanged : VaultTriggerDispatchStatus.TimedOut);
    }

    private bool IsRuleStillEnabled(VaultTriggerRule expected)
    {
        try
        {
            VaultTriggerRule? current = settingsProvider.Load().VaultTriggerRules.FirstOrDefault(item =>
                item.Id == expected.Id && item.LocalScopeId == expected.LocalScopeId && item.VaultId == expected.VaultId);
            return current is { Enabled: true } && IsSupported(current) &&
                current.MinimumActiveEntries == expected.MinimumActiveEntries &&
                current.EventType == expected.EventType && current.ConditionType == expected.ConditionType &&
                current.ActionType == expected.ActionType;
        }
        catch (Exception exception) when (IsSettingsFailure(exception)) { return false; }
    }

    private bool TryAppendAudit(Guid scope, Guid vault, Guid ruleId, Guid session,
        VaultTriggerAuditOutcome outcome, out Guid auditId)
    {
        auditId = Guid.NewGuid();
        Guid recordId = auditId;
        try
        {
            settingsProvider.Update(settings =>
            {
                settings.VaultTriggerAudit.Add(new VaultTriggerAuditRecord
                {
                    Id = recordId,
                    LocalScopeId = scope,
                    VaultId = vault,
                    RuleId = ruleId,
                    SessionId = session,
                    EventType = VaultTriggerEventType.VaultOpened,
                    Outcome = outcome,
                    TimestampUtc = DateTime.UtcNow
                });
                if (settings.VaultTriggerAudit.Count > MaximumAuditRecords)
                    settings.VaultTriggerAudit.RemoveRange(0, settings.VaultTriggerAudit.Count - MaximumAuditRecords);
            });
            return true;
        }
        catch (Exception exception) when (IsSettingsFailure(exception)) { return false; }
    }

    private bool TryCompleteAudit(Guid auditId, VaultTriggerAuditOutcome outcome)
    {
        try
        {
            bool found = false;
            settingsProvider.Update(settings =>
            {
                VaultTriggerAuditRecord? record = settings.VaultTriggerAudit.FirstOrDefault(item => item.Id == auditId);
                if (record == null) return;
                record.Outcome = outcome;
                record.TimestampUtc = DateTime.UtcNow;
                found = true;
            });
            return found;
        }
        catch (Exception exception) when (IsSettingsFailure(exception)) { return false; }
    }

    private DispatchGateEntry AcquireDispatchGate(DispatchKey key)
    {
        lock (_dispatchGatesGate)
        {
            if (!_dispatchGates.TryGetValue(key, out DispatchGateEntry? gate))
            {
                gate = new DispatchGateEntry();
                _dispatchGates.Add(key, gate);
            }
            gate.References++;
            return gate;
        }
    }

    private void ReleaseDispatchGate(DispatchKey key, DispatchGateEntry gate)
    {
        lock (_dispatchGatesGate)
        {
            gate.References--;
            if (gate.References == 0 && _dispatchGates.TryGetValue(key, out DispatchGateEntry? current) &&
                ReferenceEquals(current, gate))
            {
                _dispatchGates.Remove(key);
                gate.Semaphore.Dispose();
            }
        }
    }

    private bool TryRememberSession(DispatchKey sessionKey)
    {
        lock (_deduplicationGate)
        {
            if (!_processedSessionIds.Add(sessionKey)) return false;
            _processedSessionOrder.Enqueue(sessionKey);
            while (_processedSessionOrder.Count > MaximumRememberedSessions)
                _processedSessionIds.Remove(_processedSessionOrder.Dequeue());
            return true;
        }
    }

    private static VaultTriggerRule? FindRule(AppSettings settings, Guid scope, Guid vault, Guid ruleId) =>
        settings.VaultTriggerRules.FirstOrDefault(item => item.Id == ruleId && item.LocalScopeId == scope && item.VaultId == vault);

    private static bool IsSupported(VaultTriggerRule rule) =>
        rule.Id != Guid.Empty && rule.LocalScopeId != Guid.Empty && rule.VaultId != Guid.Empty &&
        rule.EventType == VaultTriggerEventType.VaultOpened &&
        rule.ConditionType == VaultTriggerConditionType.ActiveEntryCountAtLeast &&
        rule.ActionType == VaultTriggerActionType.ShowGenericNotice &&
        rule.MinimumActiveEntries is >= 0 and <= MaximumMinimumActiveEntries;

    private static bool IsSettingsFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException;

    private static void ValidateScope(Guid localScopeId, Guid vaultId)
    {
        if (localScopeId == Guid.Empty) throw new ArgumentException("A local scope identity is required.", nameof(localScopeId));
        if (vaultId == Guid.Empty) throw new ArgumentException("A vault identity is required.", nameof(vaultId));
    }

    private static void ValidateMinimum(int minimumActiveEntries)
    {
        if (minimumActiveEntries is < 0 or > MaximumMinimumActiveEntries)
            throw new ArgumentOutOfRangeException(nameof(minimumActiveEntries));
    }
}
