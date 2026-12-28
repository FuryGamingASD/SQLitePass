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
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        string? extensionId = args.Length is 1 or 2 ? ParseExtensionId(args[0]) : null;
        if (args.Length == 2 && !ParseParentWindow(args[1])) return 2;
        if (!string.Equals(extensionId, BrowserDirectFillProtocol.ExtensionId, StringComparison.Ordinal)) return 2;

        byte[]? requestFrame = null;
        try
        {
            requestFrame = await BrowserDirectFillProtocol.ReadFrameAsync(input, cancellationToken).ConfigureAwait(false);
            BrowserDirectFillRequest request = BrowserDirectFillProtocol.ParseAuthorizationRequest(requestFrame);
            if (!string.Equals(request.Extension.Browser, "chromium", StringComparison.Ordinal) ||
                !string.Equals(request.Extension.ExtensionId, extensionId, StringComparison.Ordinal)) return 3;

            await using var pipe = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
                PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(5_000, cancellationToken).ConfigureAwait(false);
            byte[] sanitizedRequest = BrowserDirectFillProtocol.CreateAuthorizationRequest(request.RequestId,
                request.TabId, request.Origin.ToString(), request.Extension);
            try { await BrowserDirectFillProtocol.WriteFrameAsync(pipe, sanitizedRequest, cancellationToken).ConfigureAwait(false); }
            finally { CryptographicOperations.ZeroMemory(sanitizedRequest); }

            byte[] response = await BrowserDirectFillProtocol.ReadFrameAsync(pipe, cancellationToken).ConfigureAwait(false);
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
                        try { await BrowserDirectFillProtocol.WriteFrameAsync(pipe, sanitizedContext, cancellationToken).ConfigureAwait(false); }
                        finally { CryptographicOperations.ZeroMemory(sanitizedContext); }
                    }
                    finally { CryptographicOperations.ZeroMemory(context); }

                    CryptographicOperations.ZeroMemory(response);
                    response = await BrowserDirectFillProtocol.ReadFrameAsync(pipe, cancellationToken).ConfigureAwait(false);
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

    private static string? ParseExtensionId(string value)
    {
        const string prefix = "chrome-extension://";
        if (!value.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string id = value[prefix.Length..];
        if (id.EndsWith("/", StringComparison.Ordinal)) id = id[..^1];
        return id.Length == 32 && id.All(character => character is >= 'a' and <= 'p') ? id : null;
    }

    private static bool ParseParentWindow(string value)
    {
        const string prefix = "--parent-window=";
        return value.StartsWith(prefix, StringComparison.Ordinal) &&
            ulong.TryParse(value.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }
}
