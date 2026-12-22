using System.Globalization;
using System.Net;
using System.Collections.ObjectModel;

namespace SQLitePass.Core.Services;

/// <summary>
/// The security origin of an HTTP(S) page. Paths, queries and fragments are not
/// part of the value used for an origin decision.
/// </summary>
public readonly record struct BrowserOrigin
{
    public const int MaximumUrlLength = 8 * 1024;

    private BrowserOrigin(string scheme, string host, int port)
    {
        Scheme = scheme;
        Host = host;
        Port = port;
    }

    public string Scheme { get; } = string.Empty;
    public string Host { get; } = string.Empty;
    /// <summary>Zero means the scheme's default port.</summary>
    public int Port { get; }

    public static BrowserOrigin ParsePageUrl(string value)
    {
        if (!TryParsePageUrl(value, out BrowserOrigin origin))
            throw new ArgumentException("The page URL is not a valid HTTP(S) browser origin.", nameof(value));
        return origin;
    }

    public static bool TryParsePageUrl(string? value, out BrowserOrigin origin)
    {
        origin = default;
        if (string.IsNullOrEmpty(value) || value.Length > MaximumUrlLength || ContainsUnsafeWhitespace(value) ||
            !Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
            return false;

        return TryCreate(uri, requireOriginOnly: false, out origin);
    }

    public static BrowserOrigin ParseAllowedOrigin(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaximumUrlLength || ContainsUnsafeWhitespace(value) ||
            value.Contains("?", StringComparison.Ordinal) || value.Contains("#", StringComparison.Ordinal) ||
            !Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) ||
            !TryCreate(uri, requireOriginOnly: true, out BrowserOrigin origin))
            throw new ArgumentException("The allowlist value must be an HTTP(S) origin without a path, query or fragment.", nameof(value));
        return origin;
    }

    public override string ToString()
    {
        string host = Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]" : Host;
        return Port == 0 ? $"{Scheme}://{host}" : $"{Scheme}://{host}:{Port.ToString(CultureInfo.InvariantCulture)}";
    }

    private static bool TryCreate(Uri uri, bool requireOriginOnly, out BrowserOrigin origin)
    {
        origin = default;
        if (!uri.IsAbsoluteUri ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            uri.UserInfo.Length != 0 || uri.Host.Length == 0 || uri.Host.EndsWith(".", StringComparison.Ordinal) ||
            uri.Host.Contains("%", StringComparison.Ordinal) ||
            requireOriginOnly && (uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0))
            return false;

        string? host = CanonicalizeHost(uri);
        if (host == null)
            return false;

        origin = new BrowserOrigin(uri.Scheme.ToLowerInvariant(), host, uri.IsDefaultPort ? 0 : uri.Port);
        return true;
    }

    private static string? CanonicalizeHost(Uri uri)
    {
        string host = uri.DnsSafeHost;
        if (host.Length == 0)
            return null;

        if (IPAddress.TryParse(host, out IPAddress? address))
            return address.ToString().ToLowerInvariant();

        try
        {
            return new IdnMapping().GetAscii(host).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool ContainsUnsafeWhitespace(string value) =>
        value.Any(character => char.IsControl(character) || char.IsWhiteSpace(character));
}

/// <summary>Exact browser-origin matching with no wildcard or path semantics.</summary>
public sealed class BrowserOriginAllowList
{
    private readonly HashSet<BrowserOrigin> _origins;
    private readonly ReadOnlyCollection<BrowserOrigin> _originSnapshot;

    private BrowserOriginAllowList(IEnumerable<BrowserOrigin> origins)
    {
        _origins = origins.ToHashSet();
        _originSnapshot = Array.AsReadOnly(_origins.ToArray());
    }

    public IReadOnlyCollection<BrowserOrigin> Origins => _originSnapshot;

    public static BrowserOriginAllowList Create(IEnumerable<string> allowedOrigins)
    {
        ArgumentNullException.ThrowIfNull(allowedOrigins);
        return new BrowserOriginAllowList(allowedOrigins.Select(BrowserOrigin.ParseAllowedOrigin));
    }

    public bool ContainsPageUrl(string pageUrl) =>
        BrowserOrigin.TryParsePageUrl(pageUrl, out BrowserOrigin origin) && _origins.Contains(origin);

    public bool Contains(BrowserOrigin origin) => _origins.Contains(origin);
}
