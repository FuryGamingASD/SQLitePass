using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class VaultTriggerAutomationTests
{
    [Fact]
    public void RulesPersistDisabledAndAreBoundToOneLocalVaultScope()
    {
        using var fixture = new SettingsFixture();
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        var service = new VaultTriggerAutomationService(fixture.Store);

        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 2);

        Assert.False(rule.Enabled);
        Assert.Equal(rule.Id, Assert.Single(new VaultTriggerAutomationService(fixture.Store).GetRules(scope, vault)).Id);
        Assert.Empty(service.GetRules(Guid.NewGuid(), vault));
        Assert.Empty(service.GetRules(scope, Guid.NewGuid()));
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        Assert.True(new VaultTriggerAutomationService(fixture.Store).GetRules(scope, vault).Single().Enabled);
    }

    [Fact]
    public async Task AuthenticatedCountConditionDispatchesOneGenericActionAndRedactedAudit()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        Guid session = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 2);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        int countReads = 0;
        int notifications = 0;

        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, session,
            cancellationToken =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                countReads++;
                return Task.FromResult(2);
            }, () => true, () => notifications++);

        Assert.Equal(VaultTriggerDispatchStatus.Completed, result.Status);
        Assert.Equal(1, countReads);
        Assert.Equal(1, notifications);
        VaultTriggerAuditRecord audit = Assert.Single(service.GetRecentAudit(scope, vault));
        Assert.Equal(rule.Id, audit.RuleId);
        Assert.Equal(session, audit.SessionId);
        Assert.Equal(VaultTriggerAuditOutcome.ActionDispatched, audit.Outcome);
        string persisted = File.ReadAllText(Path.Combine(fixture.Folder, "appsettings.json"));
        Assert.DoesNotContain("vault-path-marker", persisted, StringComparison.Ordinal);
        Assert.DoesNotContain("entry-title-marker", persisted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreviewHasNoAuditOrActionAndConditionFalseIsRecorded()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 2);
        Assert.False(service.Preview(scope, vault, rule.Id, activeEntryCount: 1));
        Assert.Empty(service.GetRecentAudit(scope, vault));

        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        Assert.True(service.Preview(scope, vault, rule.Id, activeEntryCount: 2));
        Assert.Empty(service.GetRecentAudit(scope, vault));
        int notifications = 0;
        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, Guid.NewGuid(),
            _ => Task.FromResult(1), () => true, () => notifications++);

        Assert.Equal(VaultTriggerDispatchStatus.Completed, result.Status);
        Assert.Equal(0, notifications);
        Assert.Equal(VaultTriggerAuditOutcome.ConditionFalse, Assert.Single(service.GetRecentAudit(scope, vault)).Outcome);
    }

    [Fact]
    public async Task DisabledAndMalformedRulesNeverRun()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule disabled = service.CreateRule(scope, vault, minimumActiveEntries: 0);
        var malformed = new VaultTriggerRule
        {
            Id = Guid.NewGuid(), LocalScopeId = scope, VaultId = vault, Enabled = true,
            EventType = (VaultTriggerEventType)999, ConditionType = (VaultTriggerConditionType)999,
            ActionType = (VaultTriggerActionType)999
        };
        fixture.Store.Update(settings => settings.VaultTriggerRules.Add(malformed));
        int notifications = 0;
        int countReads = 0;

        await service.DispatchVaultOpenedAsync(scope, vault, Guid.NewGuid(), _ =>
        {
            countReads++;
            return Task.FromResult(10);
        }, () => true, () => notifications++);

        Assert.Equal(0, notifications);
        Assert.Equal(0, countReads);
        Assert.Contains(service.GetRecentAudit(scope, vault), item => item.RuleId == disabled.Id && item.Outcome == VaultTriggerAuditOutcome.Disabled);
        Assert.Contains(service.GetRecentAudit(scope, vault), item => item.RuleId == malformed.Id && item.Outcome == VaultTriggerAuditOutcome.InvalidRule);
    }

    [Fact]
    public async Task DuplicateOpenEventDoesNotDuplicateAuditOrNotification()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        Guid session = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        int notifications = 0;

        await service.DispatchVaultOpenedAsync(scope, vault, session, _ => Task.FromResult(1), () => true, () => notifications++);
        VaultTriggerDispatchResult duplicate = await service.DispatchVaultOpenedAsync(scope, vault, session,
            _ => Task.FromResult(1), () => true, () => notifications++);

        Assert.Equal(VaultTriggerDispatchStatus.Duplicate, duplicate.Status);
        Assert.Equal(1, notifications);
        Assert.Single(service.GetRecentAudit(scope, vault));
    }

    [Fact]
    public async Task ConcurrentVaultOpenTriggersDoNotBlockOrConsumeEachOthersEvents()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scopeA = Guid.NewGuid();
        Guid scopeB = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        Guid sessionA = Guid.NewGuid();
        Guid sessionB = Guid.NewGuid();
        VaultTriggerRule ruleA = service.CreateRule(scopeA, vault, minimumActiveEntries: 0);
        VaultTriggerRule ruleB = service.CreateRule(scopeB, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scopeA, vault, ruleA.Id, true));
        Assert.True(service.SetEnabled(scopeB, vault, ruleB.Id, true));
        var firstCountStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstCount = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int noticesA = 0;
        int noticesB = 0;

        Task<VaultTriggerDispatchResult> first = service.DispatchVaultOpenedAsync(scopeA, vault, sessionA,
            async cancellationToken =>
            {
                firstCountStarted.TrySetResult();
                await releaseFirstCount.Task.WaitAsync(cancellationToken);
                return 1;
            }, () => true, () => noticesA++);
        await firstCountStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        VaultTriggerDispatchResult second = await service.DispatchVaultOpenedAsync(scopeB, vault, sessionB,
            _ => Task.FromResult(1), () => true, () => noticesB++);
        VaultTriggerDispatchResult duplicate = await service.DispatchVaultOpenedAsync(scopeB, vault, sessionB,
            _ => Task.FromResult(1), () => true, () => noticesB++);
        releaseFirstCount.TrySetResult();
        VaultTriggerDispatchResult firstResult = await first;

        Assert.Equal(VaultTriggerDispatchStatus.Completed, firstResult.Status);
        Assert.Equal(VaultTriggerDispatchStatus.Completed, second.Status);
        Assert.Equal(VaultTriggerDispatchStatus.Duplicate, duplicate.Status);
        Assert.Equal(1, noticesA);
        Assert.Equal(1, noticesB);
        Assert.Equal(VaultTriggerAuditOutcome.ActionDispatched, Assert.Single(service.GetRecentAudit(scopeA, vault)).Outcome);
        Assert.Equal(VaultTriggerAuditOutcome.ActionDispatched, Assert.Single(service.GetRecentAudit(scopeB, vault)).Outcome);
    }

    [Fact]
    public async Task LockingOneConcurrentVaultSessionDoesNotCancelAnotherScopesTrigger()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scopeA = Guid.NewGuid();
        Guid scopeB = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule ruleA = service.CreateRule(scopeA, vault, minimumActiveEntries: 0);
        VaultTriggerRule ruleB = service.CreateRule(scopeB, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scopeA, vault, ruleA.Id, true));
        Assert.True(service.SetEnabled(scopeB, vault, ruleB.Id, true));
        var countStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCount = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool sessionACurrent = true;
        int noticesA = 0;
        int noticesB = 0;

        Task<VaultTriggerDispatchResult> first = service.DispatchVaultOpenedAsync(scopeA, vault, Guid.NewGuid(),
            async cancellationToken =>
            {
                countStarted.TrySetResult();
                await releaseCount.Task.WaitAsync(cancellationToken);
                return 1;
            }, () => sessionACurrent, () => noticesA++);
        await countStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        VaultTriggerDispatchResult second = await service.DispatchVaultOpenedAsync(scopeB, vault, Guid.NewGuid(),
            _ => Task.FromResult(1), () => true, () => noticesB++);

        sessionACurrent = false;
        releaseCount.TrySetResult();
        VaultTriggerDispatchResult firstResult = await first;

        Assert.Equal(VaultTriggerDispatchStatus.SessionChanged, firstResult.Status);
        Assert.Equal(VaultTriggerDispatchStatus.Completed, second.Status);
        Assert.Equal(0, noticesA);
        Assert.Equal(1, noticesB);
        Assert.Equal(VaultTriggerAuditOutcome.SessionChanged, Assert.Single(service.GetRecentAudit(scopeA, vault)).Outcome);
        Assert.Equal(VaultTriggerAuditOutcome.ActionDispatched, Assert.Single(service.GetRecentAudit(scopeB, vault)).Outcome);
    }

    [Fact]
    public async Task SessionLockAfterCountPreventsActionAndRecordsCancellation()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        bool current = true;
        int notifications = 0;

        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, Guid.NewGuid(), _ =>
        {
            current = false;
            return Task.FromResult(3);
        }, () => current, () => notifications++);

        Assert.Equal(VaultTriggerDispatchStatus.SessionChanged, result.Status);
        Assert.Equal(0, notifications);
        Assert.Equal(VaultTriggerAuditOutcome.SessionChanged, Assert.Single(service.GetRecentAudit(scope, vault)).Outcome);
    }

    [Fact]
    public async Task AuditWriteFailurePreventsNotification()
    {
        var settings = new AppSettings();
        var service = new VaultTriggerAutomationService(new FailingSettingsProvider(settings));
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        settings.VaultTriggerRules.Add(new VaultTriggerRule
        {
            Id = Guid.NewGuid(), LocalScopeId = scope, VaultId = vault, Enabled = true,
            MinimumActiveEntries = 0
        });
        int notifications = 0;

        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, Guid.NewGuid(),
            _ => Task.FromResult(1), () => true, () => notifications++);

        Assert.Equal(VaultTriggerDispatchStatus.AuditUnavailable, result.Status);
        Assert.Equal(0, notifications);
    }

    [Fact]
    public async Task AuditAndRuleRemainVisibleAfterSettingsStoreReopen()
    {
        using var fixture = new SettingsFixture();
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        Guid session = Guid.NewGuid();
        var service = new VaultTriggerAutomationService(fixture.Store);
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));

        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, session,
            _ => Task.FromResult(1), () => true, () => { });
        var reopened = new VaultTriggerAutomationService(new AppSettingsStore(fixture.Folder));

        Assert.Equal(VaultTriggerDispatchStatus.Completed, result.Status);
        Assert.Equal(rule.Id, Assert.Single(reopened.GetRules(scope, vault)).Id);
        VaultTriggerAuditRecord audit = Assert.Single(reopened.GetRecentAudit(scope, vault));
        Assert.Equal(session, audit.SessionId);
        Assert.Equal(VaultTriggerAuditOutcome.ActionDispatched, audit.Outcome);
    }

    [Fact]
    public async Task RuleRevokedAfterAuthenticatedCountPreventsAction()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        int notifications = 0;

        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, Guid.NewGuid(),
            _ =>
            {
                Assert.True(service.SetEnabled(scope, vault, rule.Id, false));
                return Task.FromResult(1);
            }, () => true, () => notifications++);

        Assert.Equal(VaultTriggerDispatchStatus.Completed, result.Status);
        Assert.Equal(0, notifications);
        Assert.Equal(VaultTriggerAuditOutcome.RuleChanged, Assert.Single(service.GetRecentAudit(scope, vault)).Outcome);
    }

    [Fact]
    public async Task CountTimeoutFailsClosedAndWritesRedactedOutcome()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        int notifications = 0;

        async Task<int> NeverCompletes(CancellationToken token)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return 0;
        }

        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, Guid.NewGuid(),
            NeverCompletes,
            () => true, () => notifications++);

        Assert.Equal(VaultTriggerDispatchStatus.TimedOut, result.Status);
        Assert.Equal(0, notifications);
        Assert.Equal(VaultTriggerAuditOutcome.CountUnavailable, Assert.Single(service.GetRecentAudit(scope, vault)).Outcome);
    }

    [Fact]
    public async Task ActionFailureIsAuditedWithoutChangingVaultData()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 0);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));

        VaultTriggerDispatchResult result = await service.DispatchVaultOpenedAsync(scope, vault, Guid.NewGuid(),
            _ => Task.FromResult(1), () => true, () => throw new InvalidOperationException("Synthetic UI action failure."));

        Assert.Equal(VaultTriggerDispatchStatus.Completed, result.Status);
        Assert.Equal(0, result.ActionsDispatched);
        Assert.Equal(VaultTriggerAuditOutcome.ActionFailed, Assert.Single(service.GetRecentAudit(scope, vault)).Outcome);
    }

    [Fact]
    public void RulesCanBeModifiedDisabledAndDeleted()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scope = Guid.NewGuid();
        Guid vault = Guid.NewGuid();
        VaultTriggerRule rule = service.CreateRule(scope, vault, minimumActiveEntries: 2);

        Assert.True(service.UpdateRule(scope, vault, rule.Id, minimumActiveEntries: 5));
        Assert.Equal(5, Assert.Single(service.GetRules(scope, vault)).MinimumActiveEntries);
        Assert.True(service.SetEnabled(scope, vault, rule.Id, true));
        Assert.True(service.SetEnabled(scope, vault, rule.Id, false));
        Assert.False(service.GetRules(scope, vault).Single().Enabled);
        Assert.True(service.DeleteRule(scope, vault, rule.Id));
        Assert.Empty(service.GetRules(scope, vault));
    }

    private sealed class FailingSettingsProvider(AppSettings settings) : IAppSettingsProvider
    {
        public AppSettings Load() => settings;
        public AppSettings Update(Action<AppSettings> change) => throw new IOException("Synthetic settings failure.");
    }

    private sealed class SettingsFixture : IDisposable
    {
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "SQLitePass-trigger-settings-" + Guid.NewGuid().ToString("N"));
        public AppSettingsStore Store => new(Folder);

        public void Dispose()
        {
            string resolved = Path.GetFullPath(Folder);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(resolved).StartsWith("SQLitePass-trigger-settings-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup path.");
            if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
        }
    }
}
