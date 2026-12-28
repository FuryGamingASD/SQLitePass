using System.Text.Json;
using Avalonia.Threading;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private BrowserDirectFillPipeServer? _browserFillPipeServer;

    private async Task StartBrowserFillPipeServerAsync()
    {
        if (_browserFillPipeServer is { } previous)
            await previous.DisposeAsync();
        _browserFillPipeServer = new BrowserDirectFillPipeServer(HandleBrowserFillRequestAsync);
    }

    private Task<BrowserCredentialMaterial?> HandleBrowserFillRequestAsync(BrowserDirectFillRequest request,
        Func<CancellationToken, ValueTask<BrowserFillContext>> readCurrentContext, CancellationToken cancellationToken)
    {
        if (Dispatcher.UIThread.CheckAccess())
            return HandleBrowserFillRequestOnUiAsync(request, readCurrentContext, cancellationToken);

        var completion = new TaskCompletionSource<BrowserCredentialMaterial?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                completion.TrySetResult(await HandleBrowserFillRequestOnUiAsync(request, readCurrentContext, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
            }
        });
        return completion.Task;
    }

    private async Task<BrowserCredentialMaterial?> HandleBrowserFillRequestOnUiAsync(BrowserDirectFillRequest request,
        Func<CancellationToken, ValueTask<BrowserFillContext>> readCurrentContext, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        VaultSession? session = _session;
        if (session == null || _closing || _systemLocked || _operation != null || _ownedDialog != null ||
            request.Extension.Browser != "chromium" ||
            request.Extension.ExtensionId != BrowserDirectFillProtocol.ExtensionId ||
            !BrowserOrigin.TryParsePageUrl(request.Origin.ToString(), out BrowserOrigin origin))
            return null;

        IReadOnlyList<BrowserEntryCandidate> candidates = await session.Storage.FindBrowserEntryCandidatesAsync(
            origin, session.Crypto, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_session, session)) return null;
        if (candidates.Count == 0)
        {
            StatusText.Text = Text("BrowserFillNoEntry", origin.ToString());
            return null;
        }

        var dialog = new BrowserFillDialog(origin.ToString(), candidates, Text);
        using CancellationTokenRegistration cancellation = cancellationToken.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(_ownedDialog, dialog)) dialog.Close(false);
        }));
        bool selected = await ShowOwnedAsync(dialog);
        cancellationToken.ThrowIfCancellationRequested();
        BrowserEntryCandidate? candidate = selected ? dialog.Result : null;
        if (candidate == null || !ReferenceEquals(_session, session)) return null;

        string confirmation = Text("BrowserFillConfirm", origin.ToString(), candidate.Title, candidate.UserName);
        if (!await ConfirmAsync(Text("BrowserFillTitle"), confirmation)) return null;
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_session, session) || _closing || _systemLocked) return null;

        var policy = BrowserFillAuthorizationPolicy.Create([request.Extension],
            BrowserOriginAllowList.Create([origin.ToString()]));
        using var broker = new BrowserFillAuthorizationBroker(policy);
        using JsonDocument payload = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(new
        {
            tabId = request.TabId,
            pageUrl = origin.ToString()
        }));
        BrowserNativeMessage message = BrowserNativeMessage.Create(BrowserNativeMessageTypes.AuthorizationRequest,
            request.RequestId, payload.RootElement);
        BrowserFillStartResult start = await broker.BeginAsync(message, request.Extension,
            candidate.EntryId, candidate.Revision, session.Storage, session.Crypto, cancellationToken);
        if (start.Ticket == null) return null;

        BrowserFillCredentialResult result = await broker.CompleteAndLoadCredentialsAsync(start.Ticket,
            readCurrentContext, locallyConfirmed: true, session.Storage, session.Crypto, cancellationToken);
        if (!ReferenceEquals(_session, session) || _closing || _systemLocked)
        {
            result.Credentials?.Dispose();
            return null;
        }
        return result.IsAuthorized ? result.Credentials : null;
    }

    private async void BrowserFill_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_session == null) return;
        await ConfirmAsync(Text("BrowserFillMenu"), Text("BrowserFillMenuHelp"));
    }
}
