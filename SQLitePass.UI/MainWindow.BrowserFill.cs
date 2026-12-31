using System.Text.Json;
using System.Windows;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private Task<BrowserCredentialMaterial?> HandleBrowserFillRequestAsync(BrowserDirectFillRequest request,
        Func<CancellationToken, ValueTask<BrowserFillContext>> readCurrentContext, CancellationToken cancellationToken)
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return Task.FromResult<BrowserCredentialMaterial?>(null);
        if (Dispatcher.CheckAccess())
            return HandleBrowserFillRequestOnUiAsync(request, readCurrentContext, cancellationToken);

        var completion = new TaskCompletionSource<BrowserCredentialMaterial?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                completion.TrySetResult(await HandleBrowserFillRequestOnUiAsync(request, readCurrentContext, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
            }
            catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
            {
                completion.TrySetResult(null);
            }
        }));
        return completion.Task;
    }

    private async Task<BrowserCredentialMaterial?> HandleBrowserFillRequestOnUiAsync(BrowserDirectFillRequest request,
        Func<CancellationToken, ValueTask<BrowserFillContext>> readCurrentContext, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsBrowserFillOwner(this) || _ownedBrowserFillDialog != null || _isPerformingAutoType ||
            !BrowserDirectFillProtocol.IsSupportedExtension(request.Extension)) return null;

        SqliteStorageProvider storage = _storage;
        CryptoEngine crypto = _crypto;
        int generation = _sessionGeneration;
        BrowserOrigin origin = request.Origin;
        IReadOnlyList<BrowserEntryCandidate> candidates = await storage.FindBrowserEntryCandidatesAsync(origin, crypto, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCurrentBrowserFillSession(storage, crypto, generation)) return null;
        if (candidates.Count == 0)
        {
            TxtOperationStatus.Text = LocalizationManager.GetString("BrowserFillNoEntry", origin.ToString());
            return null;
        }

        var picker = new BrowserFillEntryDialog(origin.ToString(), candidates) { Owner = this };
        _ownedBrowserFillDialog = picker;
        using (cancellationToken.Register(() => CloseBrowserFillDialog(picker)))
        {
            bool? selected;
            try { selected = picker.ShowDialog(); }
            finally { if (ReferenceEquals(_ownedBrowserFillDialog, picker)) _ownedBrowserFillDialog = null; }
            cancellationToken.ThrowIfCancellationRequested();
            if (selected != true || picker.Result is not { } candidate || !IsCurrentBrowserFillSession(storage, crypto, generation))
                return null;

            var confirmation = new BrowserFillConfirmDialog(origin.ToString(), candidate) { Owner = this };
            _ownedBrowserFillDialog = confirmation;
            using (cancellationToken.Register(() => CloseBrowserFillDialog(confirmation)))
            {
                bool? confirmed;
                try { confirmed = confirmation.ShowDialog(); }
                finally { if (ReferenceEquals(_ownedBrowserFillDialog, confirmation)) _ownedBrowserFillDialog = null; }
                cancellationToken.ThrowIfCancellationRequested();
                if (confirmed != true || !IsCurrentBrowserFillSession(storage, crypto, generation)) return null;
                return await LoadBrowserFillCredentialsAsync(request, origin, candidate, readCurrentContext,
                    storage, crypto, generation, cancellationToken);
            }
        }
    }

    private async Task<BrowserCredentialMaterial?> LoadBrowserFillCredentialsAsync(BrowserDirectFillRequest request,
        BrowserOrigin origin, BrowserEntryCandidate candidate,
        Func<CancellationToken, ValueTask<BrowserFillContext>> readCurrentContext,
        SqliteStorageProvider storage, SQLitePass.Core.Crypto.CryptoEngine crypto, int generation,
        CancellationToken cancellationToken)
    {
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
            candidate.EntryId, candidate.Revision, storage, crypto, cancellationToken);
        if (start.Ticket == null || !IsCurrentBrowserFillSession(storage, crypto, generation)) return null;

        BrowserFillCredentialResult result = await broker.CompleteAndLoadCredentialsAsync(start.Ticket,
            readCurrentContext, locallyConfirmed: true, storage, crypto, cancellationToken);
        if (!IsCurrentBrowserFillSession(storage, crypto, generation))
        {
            result.Credentials?.Dispose();
            return null;
        }
        return result.IsAuthorized ? result.Credentials : null;
    }

    private bool IsCurrentBrowserFillSession(SqliteStorageProvider storage,
        SQLitePass.Core.Crypto.CryptoEngine crypto, int generation) =>
        IsBrowserFillOwner(this) && generation == _sessionGeneration &&
        ReferenceEquals(storage, _storage) && ReferenceEquals(crypto, _crypto);

    private void CloseBrowserFillDialog(Window dialog)
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            if (dialog.IsVisible) dialog.Close();
        }));
    }

    private void BrowserDirectFill_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || !_ownsSession || !IsBrowserFillOwner(this)) return;
        MessageBox.Show(this, LocalizationManager.GetString("BrowserFillMenuHelp"),
            LocalizationManager.GetString("BrowserFillMenu"), MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
