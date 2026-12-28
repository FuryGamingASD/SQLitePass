using System.Collections.ObjectModel;

namespace SQLitePass.Core.Services;

public readonly record struct BrowserExtensionIdentity
{
    private BrowserExtensionIdentity(string browser, string extensionId)
    {
        Browser = browser;
        ExtensionId = extensionId;
    }

    public string Browser { get; } = string.Empty;
    public string ExtensionId { get; } = string.Empty;

    internal bool IsWellFormed => !string.IsNullOrEmpty(Browser) && !string.IsNullOrEmpty(ExtensionId);

    public static BrowserExtensionIdentity Create(string browser, string extensionId)
    {
        if (string.IsNullOrWhiteSpace(browser) || string.IsNullOrWhiteSpace(extensionId) ||
            browser.Any(char.IsWhiteSpace) || extensionId.Any(char.IsWhiteSpace) ||
            browser.Any(char.IsControl) || extensionId.Any(char.IsControl) ||
            browser.Length > 64 || extensionId.Length > 256)
            throw new ArgumentException("Browser and extension identifiers must be short, non-empty and whitespace-free.");
        return new BrowserExtensionIdentity(browser.ToLowerInvariant(), extensionId);
    }
}

public sealed record BrowserFillAuthorizationRequest(
    int ProtocolVersion,
    BrowserExtensionIdentity Extension,
    long TabId,
    BrowserOrigin RequestedOrigin,
    DateTimeOffset RequestedAtUtc)
{
    public const int CurrentProtocolVersion = 1;

    public static BrowserFillAuthorizationRequest Create(
        int protocolVersion,
        BrowserExtensionIdentity extension,
        long tabId,
        string pageUrl,
        DateTimeOffset requestedAtUtc)
    {
        if (protocolVersion <= 0) throw new ArgumentOutOfRangeException(nameof(protocolVersion));
        if (tabId <= 0) throw new ArgumentOutOfRangeException(nameof(tabId));
        if (!extension.IsWellFormed) throw new ArgumentException("The browser extension identity is invalid.", nameof(extension));
        if (requestedAtUtc.Offset != TimeSpan.Zero) throw new ArgumentException("The request timestamp must be UTC.", nameof(requestedAtUtc));
        return new BrowserFillAuthorizationRequest(
            protocolVersion,
            extension,
            tabId,
            BrowserOrigin.ParsePageUrl(pageUrl),
            requestedAtUtc);
    }
}

public enum BrowserFillAuthorizationReason
{
    Authorized,
    UnsupportedProtocol,
    ExtensionNotAllowed,
    InvalidTab,
    TabChanged,
    RequestedOriginNotAllowed,
    CurrentPageInvalid,
    OriginChanged,
    NotConfirmed,
    RequestExpired,
    RequestNotYetValid,
    InvalidRequest,
    RequestReplayed,
    EntryUnavailable,
    VaultChanged,
    CapacityExceeded
}

public readonly record struct BrowserFillAuthorizationDecision(
    bool IsAuthorized,
    BrowserFillAuthorizationReason Reason);

/// <summary>
/// Evaluates the non-secret conditions for a future browser fill. It never loads
/// a vault entry and never produces credential data.
/// </summary>
public sealed class BrowserFillAuthorizationPolicy
{
    public const int CurrentProtocolVersion = BrowserFillAuthorizationRequest.CurrentProtocolVersion;
    public static readonly TimeSpan DefaultMaximumAge = TimeSpan.FromSeconds(30);

    private readonly HashSet<BrowserExtensionIdentity> _extensions;
    private readonly ReadOnlyCollection<BrowserExtensionIdentity> _extensionSnapshot;

    private BrowserFillAuthorizationPolicy(
        IEnumerable<BrowserExtensionIdentity> extensions,
        BrowserOriginAllowList origins,
        TimeSpan maximumAge)
    {
        _extensions = extensions.ToHashSet();
        _extensionSnapshot = Array.AsReadOnly(_extensions.ToArray());
        Origins = origins;
        MaximumAge = maximumAge;
    }

    public IReadOnlyCollection<BrowserExtensionIdentity> Extensions => _extensionSnapshot;
    public BrowserOriginAllowList Origins { get; }
    public TimeSpan MaximumAge { get; }

    public static BrowserFillAuthorizationPolicy Create(
        IEnumerable<BrowserExtensionIdentity> extensions,
        BrowserOriginAllowList origins,
        TimeSpan? maximumAge = null)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(origins);
        BrowserExtensionIdentity[] extensionArray = extensions.ToArray();
        if (extensionArray.Any(extension => !extension.IsWellFormed))
            throw new ArgumentException("The extension allowlist contains an invalid identity.", nameof(extensions));
        TimeSpan age = maximumAge ?? DefaultMaximumAge;
        if (age < TimeSpan.FromSeconds(1) || age > TimeSpan.FromMinutes(2))
            throw new ArgumentOutOfRangeException(nameof(maximumAge), "The authorization window must be between 1 and 120 seconds.");
        return new BrowserFillAuthorizationPolicy(extensionArray, origins, age);
    }

    public BrowserFillAuthorizationDecision Evaluate(
        BrowserFillAuthorizationRequest request,
        long currentTabId,
        string currentPageUrl,
        bool userConfirmed,
        DateTimeOffset nowUtc)
    {
        if (request.ProtocolVersion != CurrentProtocolVersion)
            return Denied(BrowserFillAuthorizationReason.UnsupportedProtocol);
        if (request.TabId <= 0 || currentTabId <= 0)
            return Denied(BrowserFillAuthorizationReason.InvalidTab);
        if (!_extensions.Contains(request.Extension))
            return Denied(BrowserFillAuthorizationReason.ExtensionNotAllowed);
        if (!Origins.Contains(request.RequestedOrigin))
            return Denied(BrowserFillAuthorizationReason.RequestedOriginNotAllowed);
        if (request.TabId != currentTabId)
            return Denied(BrowserFillAuthorizationReason.TabChanged);

        DateTimeOffset now = nowUtc.ToUniversalTime();
        DateTimeOffset requested = request.RequestedAtUtc.ToUniversalTime();
        if (now < requested)
            return Denied(BrowserFillAuthorizationReason.RequestNotYetValid);
        if (now - requested > MaximumAge)
            return Denied(BrowserFillAuthorizationReason.RequestExpired);
        if (!BrowserOrigin.TryParsePageUrl(currentPageUrl, out BrowserOrigin currentOrigin))
            return Denied(BrowserFillAuthorizationReason.CurrentPageInvalid);
        if (currentOrigin != request.RequestedOrigin)
            return Denied(BrowserFillAuthorizationReason.OriginChanged);
        if (!userConfirmed)
            return Denied(BrowserFillAuthorizationReason.NotConfirmed);
        return new BrowserFillAuthorizationDecision(true, BrowserFillAuthorizationReason.Authorized);
    }

    private static BrowserFillAuthorizationDecision Denied(BrowserFillAuthorizationReason reason) => new(false, reason);
}
