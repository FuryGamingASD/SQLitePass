using System.IO.Pipes;
using System.Security.Cryptography;
using System.Globalization;
using SQLitePass.Core.Services;

namespace SQLitePass.BrowserNativeHost;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        return await RunAsync(args, Console.OpenStandardInput(), Console.OpenStandardOutput(), lifetime.Token)
            .ConfigureAwait(false);
    }

    internal static async Task<int> RunAsync(string[] args, Stream input, Stream output,
        CancellationToken cancellationToken = default,
        Func<CancellationToken, ValueTask<Stream>>? connectPipeAsync = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        (string Browser, string ExtensionId)? launchIdentity = ParseLaunchIdentity(args);
        if (launchIdentity == null) return 2;

        byte[]? requestFrame = null;
        try
        {
            requestFrame = await BrowserDirectFillProtocol.ReadFrameAsync(input, cancellationToken).ConfigureAwait(false);
            BrowserDirectFillRequest request = BrowserDirectFillProtocol.ParseAuthorizationRequest(requestFrame);
            if (!BrowserDirectFillProtocol.IsSupportedExtension(request.Extension) ||
                !string.Equals(request.Extension.Browser, launchIdentity.Value.Browser, StringComparison.Ordinal) ||
                !string.Equals(request.Extension.ExtensionId, launchIdentity.Value.ExtensionId, StringComparison.Ordinal)) return 3;

            Stream pipe;
            try
            {
                pipe = connectPipeAsync is null
                    ? await ConnectPipeAsync(cancellationToken).ConfigureAwait(false)
                    : await connectPipeAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                await WriteDeniedAsync(output, request.RequestId, "desktop_unavailable", cancellationToken)
                    .ConfigureAwait(false);
                return 0;
            }

            await using Stream connectedPipe = pipe;
            byte[] sanitizedRequest = BrowserDirectFillProtocol.CreateAuthorizationRequest(request.RequestId,
                request.TabId, request.Origin.ToString(), request.Extension);
            try { await BrowserDirectFillProtocol.WriteFrameAsync(connectedPipe, sanitizedRequest, cancellationToken).ConfigureAwait(false); }
            finally { CryptographicOperations.ZeroMemory(sanitizedRequest); }

            byte[] response = await BrowserDirectFillProtocol.ReadFrameAsync(connectedPipe, cancellationToken).ConfigureAwait(false);
            try
            {
                string type = BrowserDirectFillProtocol.ReadMessageType(response);
                if (!string.Equals(BrowserDirectFillProtocol.ReadRequestId(response), request.RequestId, StringComparison.Ordinal)) return 4;
                if (type == "context-check")
                {
                    await BrowserDirectFillProtocol.WriteFrameAsync(output, response, cancellationToken).ConfigureAwait(false);
                    byte[] context = await BrowserDirectFillProtocol.ReadFrameAsync(input, cancellationToken).ConfigureAwait(false);
                    try
                    {
                        BrowserDirectFillContext parsed = BrowserDirectFillProtocol.ParseContextResult(context);
                        if (!string.Equals(parsed.RequestId, request.RequestId, StringComparison.Ordinal)) return 5;
                        byte[] sanitizedContext = BrowserDirectFillProtocol.CreateContextResult(parsed.RequestId,
                            parsed.TabId, parsed.Origin.ToString());
                        try { await BrowserDirectFillProtocol.WriteFrameAsync(connectedPipe, sanitizedContext, cancellationToken).ConfigureAwait(false); }
                        finally { CryptographicOperations.ZeroMemory(sanitizedContext); }
                    }
                    finally { CryptographicOperations.ZeroMemory(context); }

                    CryptographicOperations.ZeroMemory(response);
                    response = await BrowserDirectFillProtocol.ReadFrameAsync(connectedPipe, cancellationToken).ConfigureAwait(false);
                    type = BrowserDirectFillProtocol.ReadMessageType(response);
                    if (type is not ("credentials" or "denied") ||
                        !string.Equals(BrowserDirectFillProtocol.ReadRequestId(response), request.RequestId, StringComparison.Ordinal)) return 6;
                }
                else if (type != "denied") return 7;

                await BrowserDirectFillProtocol.WriteFrameAsync(output, response, cancellationToken).ConfigureAwait(false);
                return 0;
            }
            finally { CryptographicOperations.ZeroMemory(response); }
        }
        catch (OperationCanceledException) { return 8; }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            return 9;
        }
        finally { if (requestFrame != null) CryptographicOperations.ZeroMemory(requestFrame); }
    }

    private static async ValueTask<Stream> ConnectPipeAsync(CancellationToken cancellationToken)
    {
        var pipe = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync(5_000, cancellationToken).ConfigureAwait(false);
            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task WriteDeniedAsync(Stream output, string requestId, string reason,
        CancellationToken cancellationToken)
    {
        byte[] response = BrowserDirectFillProtocol.CreateDenied(requestId, reason);
        try { await BrowserDirectFillProtocol.WriteFrameAsync(output, response, cancellationToken).ConfigureAwait(false); }
        finally { CryptographicOperations.ZeroMemory(response); }
    }

    private static (string Browser, string ExtensionId)? ParseLaunchIdentity(string[] args)
    {
        string firefoxManifestFileName = OperatingSystem.IsWindows()
            ? "org.sqlitepass.browser.firefox.json"
            : "org.sqlitepass.browser.json";
        if (args.Length == 2 && Path.IsPathFullyQualified(args[0]) &&
            string.Equals(Path.GetFileName(args[0]), firefoxManifestFileName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(args[1], BrowserDirectFillProtocol.FirefoxExtensionId, StringComparison.Ordinal))
            return ("firefox", BrowserDirectFillProtocol.FirefoxExtensionId);

        if (args.Length is not (1 or 2)) return null;
        if (args.Length == 2 && !ParseParentWindow(args[1])) return null;
        const string prefix = "chrome-extension://";
        if (!args[0].StartsWith(prefix, StringComparison.Ordinal)) return null;
        string id = args[0][prefix.Length..];
        if (id.EndsWith("/", StringComparison.Ordinal)) id = id[..^1];
        return id.Length == 32 && id.All(character => character is >= 'a' and <= 'p') &&
               string.Equals(id, BrowserDirectFillProtocol.ExtensionId, StringComparison.Ordinal)
            ? ("chromium", id) : null;
    }

    private static bool ParseParentWindow(string value)
    {
        const string prefix = "--parent-window=";
        return value.StartsWith(prefix, StringComparison.Ordinal) &&
            ulong.TryParse(value.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }
}
