using System.Text.Json;
using System.Text;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public partial class VaultSecurityTests
{
    private sealed class BrowserTestClock : TimeProvider
    {
        internal DateTimeOffset Utc = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        internal long Stamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override DateTimeOffset GetUtcNow() => Utc;
        public override long GetTimestamp() => Stamp;
        internal void Advance(TimeSpan amount) { Utc += amount; Stamp += amount.Ticks; }
    }

    private static BrowserExtensionIdentity BrowserIdentity => BrowserExtensionIdentity.Create("Chrome", "extension-test");
    private static BrowserFillAuthorizationPolicy BrowserPolicy => BrowserFillAuthorizationPolicy.Create(
        [BrowserIdentity], BrowserOriginAllowList.Create(["https://example.com"]));

    private static Func<CancellationToken, ValueTask<BrowserFillContext>> BrowserContext(long tab, string page) =>
        _ => ValueTask.FromResult(new BrowserFillContext(tab, page));

    private static BrowserNativeMessage BrowserRequest(string id = "request-1", string origin = "https://example.com", long tab = 42) =>
        BrowserNativeMessage.Create(BrowserNativeMessageTypes.AuthorizationRequest, id,
            JsonSerializer.SerializeToElement(new { tabId = tab, pageUrl = origin }));

    private static async Task<PwEntry> BrowserEntry(TestVault vault)
    {
        var entry = new PwEntry
        {
            GroupId = vault.Root.Id, Title = "Synthetic browser entry", UserName = "synthetic-user",
            Password = "synthetic-password", Url = "https://example.com/login"
        };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        return entry;
    }

    [Fact]
    public async Task BrowserBrokerBindsAuthenticatedEntryAndConsumesTicketOnce()
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, new BrowserTestClock());
        try
        {
            var start = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto);
            Assert.True(start.CanRequestConfirmation);
            Assert.Equal(BrowserFillAuthorizationReason.NotConfirmed, start.Reason);
            var ticket = Assert.IsType<BrowserFillTicket>(start.Ticket);
            Assert.Equal(entry.Id, ticket.EntryId);
            Assert.Equal(entry.Revision, ticket.Revision);
            Assert.Equal("https://example.com", ticket.Request.RequestedOrigin.ToString());
            var decisions = await Task.WhenAll(
                broker.CompleteAsync(ticket, BrowserContext(42, "https://example.com/account"), true, vault.Storage, vault.Crypto),
                broker.CompleteAsync(ticket, BrowserContext(42, "https://example.com/account"), true, vault.Storage, vault.Crypto));
            Assert.Single(decisions, d => d.IsAuthorized);
            Assert.Single(decisions, d => d.Reason == BrowserFillAuthorizationReason.RequestReplayed);
            var replay = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.RequestReplayed, replay.Reason);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Theory]
    [InlineData(43L, "https://example.com/login", true, BrowserFillAuthorizationReason.TabChanged)]
    [InlineData(42L, "https://evil.invalid/", true, BrowserFillAuthorizationReason.OriginChanged)]
    [InlineData(42L, "javascript:alert(1)", true, BrowserFillAuthorizationReason.CurrentPageInvalid)]
    [InlineData(42L, "https://example.com/", false, BrowserFillAuthorizationReason.NotConfirmed)]
    public async Task BrowserBrokerRejectsChangedContextAndConsumesDeniedTickets(long tab, string page, bool confirmed,
        BrowserFillAuthorizationReason reason)
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, new BrowserTestClock());
        try
        {
            var start = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto);
            var ticket = Assert.IsType<BrowserFillTicket>(start.Ticket);
            var denied = await broker.CompleteAsync(ticket, BrowserContext(tab, page), confirmed, vault.Storage, vault.Crypto);
            Assert.False(denied.IsAuthorized);
            Assert.Equal(reason, denied.Reason);
            Assert.Equal(BrowserFillAuthorizationReason.RequestReplayed,
                (await broker.CompleteAsync(ticket, BrowserContext(42, "https://example.com"), true, vault.Storage, vault.Crypto)).Reason);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserBrokerRejectsStaleRevisionRecycledEntriesAndMismatchedOrigins()
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, new BrowserTestClock());
        try
        {
            var start = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto);
            var ticket = Assert.IsType<BrowserFillTicket>(start.Ticket);
            entry.Title = "Changed synthetic entry";
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.EntryUnavailable,
                (await broker.CompleteAsync(ticket, BrowserContext(42, "https://example.com"), true, vault.Storage, vault.Crypto)).Reason);
            Assert.Equal(BrowserFillAuthorizationReason.EntryUnavailable,
                (await broker.BeginAsync(BrowserRequest("stale"), BrowserIdentity, entry.Id, ticket.Revision, vault.Storage, vault.Crypto)).Reason);
            entry.Url = "https://different.invalid/";
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.EntryUnavailable,
                (await broker.BeginAsync(BrowserRequest("origin"), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto)).Reason);
            await vault.Storage.DeleteEntryAsync(entry.Id, entry.Revision);
            Assert.Equal(BrowserFillAuthorizationReason.EntryUnavailable,
                (await broker.BeginAsync(BrowserRequest("recycled"), BrowserIdentity, entry.Id, entry.Revision + 1, vault.Storage, vault.Crypto)).Reason);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserBrokerExpiresAndInvalidatesOnVaultLockOrSwitch()
    {
        using var vault = await TestVault.Create();
        using var other = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        var clock = new BrowserTestClock();
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, clock);
        try
        {
            async Task<BrowserFillTicket> Start(string id) => Assert.IsType<BrowserFillTicket>(
                (await broker.BeginAsync(BrowserRequest(id), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto)).Ticket);
            var expired = await Start("expired");
            clock.Advance(TimeSpan.FromSeconds(31));
            Assert.Equal(BrowserFillAuthorizationReason.RequestExpired,
                (await broker.CompleteAsync(expired, BrowserContext(42, "https://example.com"), true, vault.Storage, vault.Crypto)).Reason);
            var switched = await Start("switched");
            Assert.Equal(BrowserFillAuthorizationReason.VaultChanged,
                (await broker.CompleteAsync(switched, BrowserContext(42, "https://example.com"), true, other.Storage, other.Crypto)).Reason);
            var locked = await Start("locked");
            broker.Clear();
            Assert.Equal(BrowserFillAuthorizationReason.RequestReplayed,
                (await broker.CompleteAsync(locked, BrowserContext(42, "https://example.com"), true, vault.Storage, vault.Crypto)).Reason);
            Assert.Equal(BrowserFillAuthorizationReason.RequestReplayed,
                (await broker.BeginAsync(BrowserRequest("locked"), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto)).Reason);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserBrokerRejectsUntrustedIdentityAndNonOriginControlDataWithoutChangingVaultState()
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy);
        try
        {
            var unknown = BrowserExtensionIdentity.Create("Chrome", "unknown");
            Assert.Equal(BrowserFillAuthorizationReason.ExtensionNotAllowed,
                (await broker.BeginAsync(BrowserRequest(), unknown, entry.Id, entry.Revision, vault.Storage, vault.Crypto)).Reason);
            foreach (string value in new[] { "https://example.com/login", "https://example.com?token=synthetic", "https://user@example.com", "javascript:alert(1)" })
                Assert.Equal(BrowserFillAuthorizationReason.InvalidRequest,
                    (await broker.BeginAsync(BrowserRequest(origin: value), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto)).Reason);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserBrokerInvalidatesInFlightConfirmationOnLockOrExpiry()
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        var clock = new BrowserTestClock();
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, clock);
        try
        {
            var start = await broker.BeginAsync(BrowserRequest("lock"), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto);
            var decision = await broker.CompleteAsync(start.Ticket!, _ =>
            {
                broker.Clear();
                return ValueTask.FromResult(new BrowserFillContext(42, "https://example.com"));
            }, true, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.VaultChanged, decision.Reason);
            start = await broker.BeginAsync(BrowserRequest("expiry"), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto);
            decision = await broker.CompleteAsync(start.Ticket!, _ =>
            {
                clock.Advance(TimeSpan.FromSeconds(31));
                return ValueTask.FromResult(new BrowserFillContext(42, "https://example.com"));
            }, true, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.RequestExpired, decision.Reason);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserBrokerRejectsEntriesInRecycledSubgroups()
    {
        using var vault = await TestVault.Create();
        var parent = new PwGroup { Name = "Parent", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(parent, vault.Crypto);
        var child = new PwGroup { Name = "Child", ParentId = parent.Id };
        await vault.Storage.SaveGroupAsync(child, vault.Crypto);
        var entry = new PwEntry { GroupId = child.Id, Title = "Synthetic", Url = "https://example.com" };
        await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy);
        try
        {
            var start = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision, vault.Storage, vault.Crypto);
            Assert.True(start.CanRequestConfirmation);
            await vault.Storage.TrashGroupAsync(parent.Id, vault.Crypto);
            var decision = await broker.CompleteAsync(start.Ticket!, BrowserContext(42, "https://example.com"), true, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.EntryUnavailable, decision.Reason);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserCandidateProjectionExcludesTemplatesAndRecycledEntries()
    {
        using var vault = await TestVault.Create();
        var templates = new PwGroup { Name = "Templates", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(templates, vault.Crypto);
        await vault.Storage.SetEntryTemplatesGroupAsync(templates.Id, templates.Revision, null, vault.Crypto);
        var templateChild = new PwGroup { Name = "Template child", ParentId = templates.Id };
        await vault.Storage.SaveGroupAsync(templateChild, vault.Crypto);
        var recycledParent = new PwGroup { Name = "Recycled parent", ParentId = vault.Root.Id };
        await vault.Storage.SaveGroupAsync(recycledParent, vault.Crypto);
        var recycledChild = new PwGroup { Name = "Recycled child", ParentId = recycledParent.Id };
        await vault.Storage.SaveGroupAsync(recycledChild, vault.Crypto);
        var active = await BrowserEntry(vault);
        var template = new PwEntry { GroupId = templateChild.Id, Title = "Synthetic template", Url = "https://example.com" };
        var recycled = new PwEntry { GroupId = recycledChild.Id, Title = "Synthetic recycled", Url = "https://example.com" };
        try
        {
            await vault.Storage.SaveEntryAsync(template, vault.Crypto);
            await vault.Storage.SaveEntryAsync(recycled, vault.Crypto);
            await vault.Storage.TrashGroupAsync(recycledParent.Id, vault.Crypto);
            var candidates = await vault.Storage.FindBrowserEntryCandidatesAsync(
                BrowserOrigin.ParseAllowedOrigin("https://example.com"), vault.Crypto, CancellationToken.None);
            var candidate = Assert.Single(candidates);
            Assert.Equal(active.Id, candidate.EntryId);
            Assert.Equal(active.Revision, candidate.Revision);
            Assert.Equal(active.Title, candidate.Title);
            Assert.Equal(active.UserName, candidate.UserName);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally
        {
            active.ClearSecrets();
            template.ClearSecrets();
            recycled.ClearSecrets();
        }
    }

    [Fact]
    public async Task BrowserCredentialMaterialRequiresPostConfirmationAndClearsBuffers()
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, new BrowserTestClock());
        try
        {
            var start = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision,
                vault.Storage, vault.Crypto);
            BrowserFillTicket ticket = Assert.IsType<BrowserFillTicket>(start.Ticket);
            var denied = await broker.CompleteAndLoadCredentialsAsync(ticket,
                BrowserContext(42, "https://example.com"), false, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.NotConfirmed, denied.Reason);
            Assert.Null(denied.Credentials);

            start = await broker.BeginAsync(BrowserRequest("confirmed"), BrowserIdentity, entry.Id, entry.Revision,
                vault.Storage, vault.Crypto);
            ticket = Assert.IsType<BrowserFillTicket>(start.Ticket);
            var result = await broker.CompleteAndLoadCredentialsAsync(ticket,
                BrowserContext(42, "https://example.com/login"), true, vault.Storage, vault.Crypto);
            Assert.True(result.IsAuthorized);
            BrowserCredentialMaterial credentials = Assert.IsType<BrowserCredentialMaterial>(result.Credentials);
            ReadOnlyMemory<byte> userName = credentials.UserNameUtf8;
            ReadOnlyMemory<byte> password = credentials.PasswordUtf8;
            Assert.Equal("synthetic-user", Encoding.UTF8.GetString(userName.Span));
            Assert.Equal("synthetic-password", Encoding.UTF8.GetString(password.Span));
            credentials.Dispose();
            Assert.All(userName.Span.ToArray(), value => Assert.Equal(0, value));
            Assert.All(password.Span.ToArray(), value => Assert.Equal(0, value));
            Assert.Throws<ObjectDisposedException>(() => _ = credentials.PasswordUtf8);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserCredentialMaterialRejectsStaleRevisionAndChangedOrigin()
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, new BrowserTestClock());
        try
        {
            var start = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision,
                vault.Storage, vault.Crypto);
            entry.Title = "Changed after browser prompt";
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            var stale = await broker.CompleteAndLoadCredentialsAsync(Assert.IsType<BrowserFillTicket>(start.Ticket),
                BrowserContext(42, "https://example.com"), true, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.EntryUnavailable, stale.Reason);
            Assert.Null(stale.Credentials);

            start = await broker.BeginAsync(BrowserRequest("changed-origin"), BrowserIdentity, entry.Id, entry.Revision,
                vault.Storage, vault.Crypto);
            entry.Url = "https://changed.invalid/login";
            await vault.Storage.SaveEntryAsync(entry, vault.Crypto);
            var changed = await broker.CompleteAndLoadCredentialsAsync(Assert.IsType<BrowserFillTicket>(start.Ticket),
                BrowserContext(42, "https://example.com"), true, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.EntryUnavailable, changed.Reason);
            Assert.Null(changed.Credentials);
            Assert.False(vault.Storage.IsReadOnly);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public async Task BrowserCredentialMaterialIsClearedWhenVaultLocksAfterContextCheck()
    {
        using var vault = await TestVault.Create();
        var entry = await BrowserEntry(vault);
        using var broker = new BrowserFillAuthorizationBroker(BrowserPolicy, new BrowserTestClock());
        try
        {
            var start = await broker.BeginAsync(BrowserRequest(), BrowserIdentity, entry.Id, entry.Revision,
                vault.Storage, vault.Crypto);
            var result = await broker.CompleteAndLoadCredentialsAsync(Assert.IsType<BrowserFillTicket>(start.Ticket), _ =>
            {
                broker.Clear();
                return ValueTask.FromResult(new BrowserFillContext(42, "https://example.com"));
            }, true, vault.Storage, vault.Crypto);
            Assert.Equal(BrowserFillAuthorizationReason.VaultChanged, result.Reason);
            Assert.Null(result.Credentials);
        }
        finally { entry.ClearSecrets(); }
    }

    [Fact]
    public void BrowserEntryProjectionIgnoresCredentialFields()
    {
        var projected = JsonSerializer.Deserialize<PwEntry>(
            """{"Id":"00000000-0000-0000-0000-000000000001","GroupId":"00000000-0000-0000-0000-000000000002","Revision":1,"Url":"https://example.com","Password":123,"UserName":123,"Notes":123,"CustomFields":123}""",
            EntrySerialization.BrowserBindingOptions)!;
        try
        {
            Assert.Equal("https://example.com", projected.Url);
            Assert.Empty(projected.Password);
            Assert.Empty(projected.UserName);
            Assert.Empty(projected.CustomFields);
        }
        finally { projected.ClearSecrets(); }
    }

    [Fact]
    public void BrowserGroupProjectionExcludesNotesTagsAndCustomData()
    {
        const string payload = """{"Id":"00000000-0000-0000-0000-000000000001","ParentId":"00000000-0000-0000-0000-000000000002","Revision":3,"Name":"Synthetic group","Notes":"synthetic private note","Tags":"synthetic-tag","IsEntryTemplatesGroup":true,"CustomData":{"synthetic-key":"synthetic-value"}}""";
        PwGroup projected = JsonSerializer.Deserialize<PwGroup>(payload, EntrySerialization.BrowserGroupOptions)!;
        try
        {
            Assert.Equal("Synthetic group", projected.Name);
            Assert.True(projected.IsEntryTemplatesGroup);
            Assert.Empty(projected.Notes);
            Assert.Empty(projected.Tags);
            Assert.Empty(projected.CustomData);
        }
        finally
        {
            projected.Notes = projected.Tags = string.Empty;
            foreach (string key in projected.CustomData.Keys.ToArray()) projected.CustomData[key] = string.Empty;
            projected.CustomData.Clear();
        }
    }
}
