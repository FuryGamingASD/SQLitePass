using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;

namespace SQLitePass.Core.Services;

/// <summary>A local, one-use handle for presenting the exact request to the user.</summary>
public sealed class BrowserFillTicket
{
    internal BrowserFillTicket(string requestId, BrowserFillAuthorizationRequest request, Guid entryId, long revision)
        => (RequestId, Request, EntryId, Revision) = (requestId, request, entryId, revision);

    public string RequestId { get; }
    public BrowserFillAuthorizationRequest Request { get; }
    public Guid EntryId { get; }
    public long Revision { get; }
}

public readonly record struct BrowserFillContext(long TabId, string PageUrl);

public readonly record struct BrowserFillStartResult(BrowserFillAuthorizationReason Reason, BrowserFillTicket? Ticket)
{
    public bool CanRequestConfirmation => Ticket != null;
}

public readonly record struct BrowserFillCredentialResult(BrowserFillAuthorizationReason Reason, BrowserCredentialMaterial? Credentials)
{
    public bool IsAuthorized => Reason == BrowserFillAuthorizationReason.Authorized && Credentials != null;
}

/// <summary>
/// Coordinates non-secret authorization only. The caller must obtain the extension identity from
/// an authenticated transport, obtain confirmation locally, and clear the broker when the vault locks.
/// This class never loads or delivers credentials.
/// </summary>
public sealed class BrowserFillAuthorizationBroker : IDisposable
{
    private sealed class Pending(BrowserFillTicket ticket, SqliteStorageProvider storage, CryptoEngine crypto, long started)
    {
        internal readonly BrowserFillTicket Ticket = ticket;
        internal SqliteStorageProvider? Storage = storage;
        internal CryptoEngine? Crypto = crypto;
        internal readonly long Started = started;
        internal bool Consumed;
    }

    private const int MaximumRequests = 256;
    private readonly object _gate = new();
    private readonly Dictionary<(BrowserExtensionIdentity Extension, string RequestId), Pending> _requests = [];
    private readonly BrowserFillAuthorizationPolicy _policy;
    private readonly TimeProvider _clock;
    private long _generation;
    private bool _disposed;

    public BrowserFillAuthorizationBroker(BrowserFillAuthorizationPolicy policy, TimeProvider? clock = null)
    {
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BrowserFillStartResult> BeginAsync(BrowserNativeMessage message,
        BrowserExtensionIdentity authenticatedExtension, Guid entryId, long revision,
        SqliteStorageProvider storage, CryptoEngine crypto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(crypto);
        if (message == null || entryId == Guid.Empty || revision < 0 || !authenticatedExtension.IsWellFormed)
            return Denied(BrowserFillAuthorizationReason.InvalidRequest);

        BrowserFillAuthorizationRequest request;
        string pageUrl;
        long started = _clock.GetTimestamp();
        try
        {
            BrowserNativeMessageProtocol.Validate(message);
            if (message.Type != BrowserNativeMessageTypes.AuthorizationRequest)
                return Denied(BrowserFillAuthorizationReason.InvalidRequest);
            long tab = message.Payload.GetProperty("tabId").GetInt64();
            pageUrl = message.Payload.GetProperty("pageUrl").GetString()!;
            // The control channel carries only a canonical origin, never a path, query or fragment.
            if (BrowserOrigin.ParseAllowedOrigin(pageUrl).ToString() != pageUrl)
                return Denied(BrowserFillAuthorizationReason.InvalidRequest);
            request = BrowserFillAuthorizationRequest.Create(message.ProtocolVersion, authenticatedExtension, tab,
                pageUrl, _clock.GetUtcNow().ToUniversalTime());
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or FormatException)
        {
            return Denied(BrowserFillAuthorizationReason.InvalidRequest);
        }

        // A preflight may request local confirmation, but cannot authorize a fill.
        var preflight = _policy.Evaluate(request, request.TabId, pageUrl, false, _clock.GetUtcNow());
        if (preflight.Reason != BrowserFillAuthorizationReason.NotConfirmed) return Denied(preflight.Reason);

        long generation;
        var key = (authenticatedExtension, message.RequestId);
        lock (_gate)
        {
            if (_disposed) return Denied(BrowserFillAuthorizationReason.VaultChanged);
            Prune();
            if (_requests.ContainsKey(key)) return Denied(BrowserFillAuthorizationReason.RequestReplayed);
            if (_requests.Count >= MaximumRequests) return Denied(BrowserFillAuthorizationReason.CapacityExceeded);
            generation = _generation;
        }

        bool matches;
        try { matches = await storage.MatchesBrowserEntryAsync(entryId, revision, request.RequestedOrigin, crypto, cancellationToken).ConfigureAwait(false); }
        catch (InvalidOperationException) { return Denied(BrowserFillAuthorizationReason.VaultChanged); }
        if (!matches) return Denied(BrowserFillAuthorizationReason.EntryUnavailable);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_disposed || generation != _generation) return Denied(BrowserFillAuthorizationReason.VaultChanged);
            Prune();
            if (Expired(started)) return Denied(BrowserFillAuthorizationReason.RequestExpired);
            if (_requests.ContainsKey(key)) return Denied(BrowserFillAuthorizationReason.RequestReplayed);
            if (_requests.Count >= MaximumRequests) return Denied(BrowserFillAuthorizationReason.CapacityExceeded);
            var ticket = new BrowserFillTicket(message.RequestId, request, entryId, revision);
            _requests.Add(key, new Pending(ticket, storage, crypto, started));
            return new BrowserFillStartResult(BrowserFillAuthorizationReason.NotConfirmed, ticket);
        }
    }

    public async Task<BrowserFillAuthorizationDecision> CompleteAsync(BrowserFillTicket ticket,
        Func<CancellationToken, ValueTask<BrowserFillContext>> readCurrentContext, bool locallyConfirmed, SqliteStorageProvider storage,
        CryptoEngine crypto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(readCurrentContext);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(crypto);
        Pending pending;
        long generation;
        lock (_gate)
        {
            if (_disposed) return DeniedDecision(BrowserFillAuthorizationReason.VaultChanged);
            var key = (ticket.Request.Extension, ticket.RequestId);
            if (!_requests.TryGetValue(key, out var found) || !ReferenceEquals(found.Ticket, ticket) || found.Consumed)
                return DeniedDecision(BrowserFillAuthorizationReason.RequestReplayed);
            pending = found;
            pending.Consumed = true;
            generation = _generation;
            bool sameVault = ReferenceEquals(storage, pending.Storage) && ReferenceEquals(crypto, pending.Crypto);
            pending.Storage = null;
            pending.Crypto = null;
            if (Expired(pending.Started)) return DeniedDecision(BrowserFillAuthorizationReason.RequestExpired);
            if (!sameVault) return DeniedDecision(BrowserFillAuthorizationReason.VaultChanged);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!locallyConfirmed) return DeniedDecision(BrowserFillAuthorizationReason.NotConfirmed);
        bool matches;
        try { matches = await storage.MatchesBrowserEntryAsync(ticket.EntryId, ticket.Revision, ticket.Request.RequestedOrigin, crypto, cancellationToken).ConfigureAwait(false); }
        catch (InvalidOperationException) { return DeniedDecision(BrowserFillAuthorizationReason.VaultChanged); }
        cancellationToken.ThrowIfCancellationRequested();
        if (!matches) return DeniedDecision(BrowserFillAuthorizationReason.EntryUnavailable);
        // The host reads the current tab after the authenticated vault check.
        BrowserFillContext current = await readCurrentContext(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_disposed || generation != _generation) return DeniedDecision(BrowserFillAuthorizationReason.VaultChanged);
            if (Expired(pending.Started)) return DeniedDecision(BrowserFillAuthorizationReason.RequestExpired);
            return _policy.Evaluate(ticket.Request, current.TabId, current.PageUrl, locallyConfirmed, _clock.GetUtcNow());
        }
    }

    /// <summary>
    /// Consumes an authorization ticket, verifies the post-confirmation browser context, and loads
    /// only the selected entry's username/password in one authenticated storage read. Returned
    /// buffers must be disposed by the caller. A concurrent lock invalidates and clears the result.
    /// </summary>
    public async Task<BrowserFillCredentialResult> CompleteAndLoadCredentialsAsync(BrowserFillTicket ticket,
        Func<CancellationToken, ValueTask<BrowserFillContext>> readCurrentContext, bool locallyConfirmed,
        SqliteStorageProvider storage, CryptoEngine crypto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(readCurrentContext);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(crypto);
        Pending pending;
        long generation;
        lock (_gate)
        {
            if (_disposed) return DeniedCredentials(BrowserFillAuthorizationReason.VaultChanged);
            var key = (ticket.Request.Extension, ticket.RequestId);
            if (!_requests.TryGetValue(key, out var found) || !ReferenceEquals(found.Ticket, ticket) || found.Consumed)
                return DeniedCredentials(BrowserFillAuthorizationReason.RequestReplayed);
            pending = found;
            pending.Consumed = true;
            generation = _generation;
            bool sameVault = ReferenceEquals(storage, pending.Storage) && ReferenceEquals(crypto, pending.Crypto);
            pending.Storage = null;
            pending.Crypto = null;
            if (Expired(pending.Started)) return DeniedCredentials(BrowserFillAuthorizationReason.RequestExpired);
            if (!sameVault) return DeniedCredentials(BrowserFillAuthorizationReason.VaultChanged);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!locallyConfirmed) return DeniedCredentials(BrowserFillAuthorizationReason.NotConfirmed);
        BrowserFillContext current = await readCurrentContext(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        BrowserFillAuthorizationDecision decision = _policy.Evaluate(ticket.Request, current.TabId, current.PageUrl,
            locallyConfirmed, _clock.GetUtcNow());
        if (!decision.IsAuthorized) return DeniedCredentials(decision.Reason);

        BrowserCredentialMaterial? credentials;
        try
        {
            credentials = await storage.LoadBrowserCredentialMaterialAsync(ticket.EntryId, ticket.Revision,
                ticket.Request.RequestedOrigin, crypto, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return DeniedCredentials(BrowserFillAuthorizationReason.VaultChanged);
        }
        if (credentials == null) return DeniedCredentials(BrowserFillAuthorizationReason.EntryUnavailable);
        if (cancellationToken.IsCancellationRequested)
        {
            credentials.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }

        lock (_gate)
        {
            if (_disposed || generation != _generation)
            {
                credentials.Dispose();
                return DeniedCredentials(BrowserFillAuthorizationReason.VaultChanged);
            }
            if (Expired(pending.Started))
            {
                credentials.Dispose();
                return DeniedCredentials(BrowserFillAuthorizationReason.RequestExpired);
            }
            return new BrowserFillCredentialResult(BrowserFillAuthorizationReason.Authorized, credentials);
        }
    }

    // Call on lock, vault switch, or host disconnect. In-flight completions are invalidated too.
    public void Clear()
    {
        lock (_gate)
        {
            foreach (var request in _requests.Values)
            {
                request.Consumed = true;
                request.Storage = null;
                request.Crypto = null;
            }
            _generation++;
            Prune();
        }
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; _requests.Clear(); _generation++; }
    }

    private bool Expired(long started)
    {
        TimeSpan elapsed = _clock.GetElapsedTime(started, _clock.GetTimestamp());
        return elapsed < TimeSpan.Zero || elapsed > _policy.MaximumAge;
    }

    private void Prune()
    {
        foreach (var key in _requests.Where(pair => Expired(pair.Value.Started)).Select(pair => pair.Key).ToArray())
            _requests.Remove(key);
    }

    private static BrowserFillStartResult Denied(BrowserFillAuthorizationReason reason) => new(reason, null);
    private static BrowserFillAuthorizationDecision DeniedDecision(BrowserFillAuthorizationReason reason) => new(false, reason);
    private static BrowserFillCredentialResult DeniedCredentials(BrowserFillAuthorizationReason reason) => new(reason, null);
}
