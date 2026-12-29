using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void ExtensionClient_Click(object? sender, RoutedEventArgs e) =>
        await RunOperationAsync(RunExtensionClientAsync, canCancel: true);

    internal Task RunExtensionClientAsync(CancellationToken cancellationToken) => RunExtensionClientCoreAsync(cancellationToken);

    private async Task RunExtensionClientCoreAsync(CancellationToken cancellationToken)
    {
        if (_session is not { } session || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux())) return;
        int sessionGeneration = _sessionGeneration;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Text("ExtensionClientPickTitle"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Text("ExtensionClientFileType")) { Patterns = ["*.exe", "*"] }]
        });
        cancellationToken.ThrowIfCancellationRequested();
        if (files.Count == 0) return;

        string clientPath = RequireLocalFile(files[0]);
        ExtensionClientIdentity identity = await ExtensionSandboxClient.IdentifyAsync(clientPath, cancellationToken);
        string clientName = Path.GetFileName(clientPath);
        if (!await ConfirmAsync(Text("ExtensionClientInstallTitle"),
                Text("ExtensionClientInstallPrompt", clientName, identity.Sha256),
                acceptLabel: Text("ExtensionClientInstallAccept"))) return;
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsSameExtensionSession(session, sessionGeneration)) return;

        using var broker = new ExtensionApiBroker(session.Storage, session.Crypto, [identity]);
        await using ExtensionSandboxClient child = await ExtensionSandboxClient.StartAsync(clientPath, identity,
            cancellationToken: cancellationToken);
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(ExtensionApiRequest.MaximumAge);

        byte[] requestFrame;
        try { requestFrame = await ExtensionApiProtocol.ReadFrameAsync(child.Output, requestTimeout.Token); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("The extension client did not send a request before the deadline."); }

        ExtensionApiResult result;
        string requestId;
        try
        {
            ExtensionApiRequest request = ExtensionApiProtocol.ParseRequest(requestFrame);
            requestId = request.RequestId;
            ExtensionApiStartResult start = broker.Begin(request, identity, session.Storage, session.Crypto);
            if (start.RequiresLocalConsent)
            {
                string vaultName = Path.GetFileName(session.Storage.FilePath);
                bool consented = await ConfirmAsync(Text("ExtensionClientConsentTitle"),
                    Text("ExtensionClientConsentPrompt", identity.ClientId, identity.Sha256, request.Operation,
                        vaultName, session.Metadata.VaultId),
                    acceptLabel: Text("ExtensionClientConsentAccept"));
                requestTimeout.Token.ThrowIfCancellationRequested();
                if (!IsSameExtensionSession(session, sessionGeneration))
                {
                    broker.RevokePending();
                    result = new ExtensionApiResult(ExtensionApiResultCode.Revoked);
                }
                else
                    result = await broker.CompleteAsync(start.Ticket!, consented, session.Storage, session.Crypto,
                        requestTimeout.Token);
            }
            else result = new ExtensionApiResult(start.Code);
        }
        finally { CryptographicOperations.ZeroMemory(requestFrame); }

        if (!IsSameExtensionSession(session, sessionGeneration))
        {
            broker.RevokePending();
            result = new ExtensionApiResult(ExtensionApiResultCode.Revoked);
        }

        byte[] response = ExtensionApiProtocol.CreateResult(requestId, result);
        try { await ExtensionApiProtocol.WriteFrameAsync(child.Input, response, requestTimeout.Token); }
        finally { CryptographicOperations.ZeroMemory(response); }

        byte[] acknowledgementFrame;
        try { acknowledgementFrame = await ExtensionApiProtocol.ReadFrameAsync(child.Output, requestTimeout.Token); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("The extension client did not acknowledge the result before the deadline."); }
        try
        {
            ExtensionApiAcknowledgement acknowledgement = ExtensionApiProtocol.ParseAcknowledgement(acknowledgementFrame);
            if (acknowledgement.RequestId != requestId || acknowledgement.ResultCode != result.Code ||
                acknowledgement.ActiveEntryCount != result.ActiveEntryCount)
                throw new InvalidDataException("The extension client acknowledgement does not match the authorized result.");
        }
        finally { CryptographicOperations.ZeroMemory(acknowledgementFrame); }

        using var exitTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        exitTimeout.CancelAfter(TimeSpan.FromSeconds(5));
        try { _ = await child.WaitForExitAsync(exitTimeout.Token); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("The extension client did not exit after acknowledging the result."); }

        if (!IsSameExtensionSession(session, sessionGeneration)) return;
        StatusText.Text = result.Code == ExtensionApiResultCode.Authorized && result.ActiveEntryCount is { } count
            ? Text("ExtensionClientAuthorized", identity.ClientId, count)
            : Text("ExtensionClientDenied");
    }

    private bool IsSameExtensionSession(VaultSession session, int generation) =>
        !_closing && !_systemLocked && ReferenceEquals(_session, session) && _sessionGeneration == generation;
}
