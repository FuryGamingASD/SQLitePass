using System.IO.Pipes;
using System.Security.Cryptography;
using SQLitePass.Core.Services;

namespace SQLitePass.BrowserIntegration.Services;

/// <summary>Current-user-only named-pipe transport shared by supported desktop clients.</summary>
public sealed class BrowserDirectFillPipeServer : IAsyncDisposable
{
    private readonly Func<BrowserDirectFillRequest, Func<CancellationToken, ValueTask<BrowserFillContext>>,
        CancellationToken, Task<BrowserCredentialMaterial?>> _handleRequest;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _loop;

    public BrowserDirectFillPipeServer(Func<BrowserDirectFillRequest,
        Func<CancellationToken, ValueTask<BrowserFillContext>>, CancellationToken, Task<BrowserCredentialMaterial?>> handleRequest)
    {
        _handleRequest = handleRequest ?? throw new ArgumentNullException(nameof(handleRequest));
        _loop = Task.Run(RunAsync);
    }

    private async Task RunAsync()
    {
        while (!_lifetime.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(BrowserDirectFillProtocol.PipeName,
                    PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 0, 0);
                await pipe.WaitForConnectionAsync(_lifetime.Token).ConfigureAwait(false);
                byte[] requestFrame = await BrowserDirectFillProtocol.ReadFrameAsync(pipe, _lifetime.Token).ConfigureAwait(false);
                try
                {
                    BrowserDirectFillRequest request = BrowserDirectFillProtocol.ParseAuthorizationRequest(requestFrame);
                    if (!BrowserDirectFillProtocol.IsSupportedExtension(request.Extension))
                    {
                        await WriteDeniedAsync(pipe, request.RequestId, "extension_not_allowed", _lifetime.Token).ConfigureAwait(false);
                        continue;
                    }

                    async ValueTask<BrowserFillContext> ReadCurrentContextAsync(CancellationToken token)
                    {
                        byte[] challenge = BrowserDirectFillProtocol.CreateContextCheck(request.RequestId, request.TabId);
                        try { await BrowserDirectFillProtocol.WriteFrameAsync(pipe, challenge, token).ConfigureAwait(false); }
                        finally { CryptographicOperations.ZeroMemory(challenge); }
                        byte[] contextFrame = await BrowserDirectFillProtocol.ReadFrameAsync(pipe, token).ConfigureAwait(false);
                        try
                        {
                            BrowserDirectFillContext context = BrowserDirectFillProtocol.ParseContextResult(contextFrame);
                            if (!string.Equals(context.RequestId, request.RequestId, StringComparison.Ordinal))
                                throw new InvalidDataException("The browser-fill context request identifier changed.");
                            return new BrowserFillContext(context.TabId, context.Origin.ToString());
                        }
                        finally { CryptographicOperations.ZeroMemory(contextFrame); }
                    }

                    using BrowserCredentialMaterial? credentials = await _handleRequest(request, ReadCurrentContextAsync,
                        _lifetime.Token).ConfigureAwait(false);
                    if (credentials == null)
                        await WriteDeniedAsync(pipe, request.RequestId, "not_authorized", _lifetime.Token).ConfigureAwait(false);
                    else
                    {
                        byte[] result = BrowserDirectFillProtocol.CreateCredentials(request.RequestId, credentials);
                        try { await BrowserDirectFillProtocol.WriteFrameAsync(pipe, result, _lifetime.Token).ConfigureAwait(false); }
                        finally { CryptographicOperations.ZeroMemory(result); }
                    }
                }
                finally { CryptographicOperations.ZeroMemory(requestFrame); }
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { break; }
            catch (IOException) when (_lifetime.IsCancellationRequested) { break; }
            catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
            {
                // Requests fail closed. Do not write request data, origins or secrets to logs.
            }
        }
    }

    private static async Task WriteDeniedAsync(Stream pipe, string requestId, string reason, CancellationToken token)
    {
        byte[] response = BrowserDirectFillProtocol.CreateDenied(requestId, reason);
        try { await BrowserDirectFillProtocol.WriteFrameAsync(pipe, response, token).ConfigureAwait(false); }
        finally { CryptographicOperations.ZeroMemory(response); }
    }

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        try { await _loop.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        _lifetime.Dispose();
    }
}
