using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls.Primitives;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI.Verification;

internal static class BrowserLockVerification
{
    private const string SyntheticOrigin = "https://browser-lock.invalid";

    internal static async Task<object> VerifyAsync(string temporary)
    {
        ScenarioResult picker = await RunLockScenarioAsync(temporary, "picker", advanceToConfirmation: false);
        ScenarioResult confirmation = await RunLockScenarioAsync(temporary, "confirmation", advanceToConfirmation: true);
        bool reconnected = await VerifyControlledReconnectAsync(temporary);
        if (!reconnected) throw new InvalidDataException("The synthetic browser pipe did not accept a controlled reconnect after lock.");
        return new
        {
            SyntheticOnly = true,
            PickerOpenAtLock = picker.DialogVisibleAtLock,
            PickerClosedByLock = picker.DialogClosedByLock,
            ConfirmationOpenAtLock = confirmation.DialogVisibleAtLock,
            ConfirmationClosedByLock = confirmation.DialogClosedByLock,
            NoCredentialFrameReturned = picker.NoCredentialFrameReturned && confirmation.NoCredentialFrameReturned,
            PipeStoppedAfterPickerLock = picker.PipeStopped,
            PipeStoppedAfterConfirmationLock = confirmation.PipeStopped,
            PipeAcceptedAfterControlledReconnect = reconnected
        };
    }

    private static async Task<bool> VerifyControlledReconnectAsync(string temporary)
    {
        string path = Path.Combine(temporary, "browser-lock-reconnect.kpd");
        using var master = new MasterKey("synthetic-browser-lock-reconnect-only");
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        using var crypto = CryptoEngine.FromMasterKey(master, salt, 1, 8192, 1);
        var metadata = new VaultMetadata
        {
            SaltBase64 = Convert.ToBase64String(salt),
            VerificationCanary = crypto.GenerateCanaryToken(),
            KdfIterations = 1,
            KdfMemoryKb = 8192,
            KdfParallelism = 1,
            VaultName = "Synthetic browser pipe reconnect"
        };
        var root = new PwGroup { Name = "General", IsRoot = true };
        SqliteStorageProvider storage = await SqliteStorageProvider.CreateVaultAsync(path, metadata, crypto,
            [root], [], enableBackup: false);
        MainWindow? window = null;
        try
        {
            window = new MainWindow(storage, crypto, metadata);
            window.Show();
            using var reconnectDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var client = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
                PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(reconnectDeadline.Token);
            return client.IsConnected;
        }
        finally
        {
            if (window is null)
            {
                storage.Dispose();
            }
            else
            {
                if (window.MergeVaultId != null) await window.LockForApplicationAsync();
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed += (_, _) => closed.TrySetResult();
                if (!closed.Task.IsCompleted) window.Close();
                await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            CryptographicOperations.ZeroMemory(salt);
        }
    }

    private static async Task<ScenarioResult> RunLockScenarioAsync(string temporary, string scenario,
        bool advanceToConfirmation)
    {
        string path = Path.Combine(temporary, $"browser-lock-{scenario}.kpd");
        using var master = new MasterKey("synthetic-browser-lock-verification-only");
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        using var crypto = CryptoEngine.FromMasterKey(master, salt, 1, 8192, 1);
        var metadata = new VaultMetadata
        {
            SaltBase64 = Convert.ToBase64String(salt),
            VerificationCanary = crypto.GenerateCanaryToken(),
            KdfIterations = 1,
            KdfMemoryKb = 8192,
            KdfParallelism = 1,
            VaultName = "Synthetic browser lock verification"
        };
        var root = new PwGroup { Name = "General", IsRoot = true };
        var entry = new PwEntry
        {
            GroupId = root.Id,
            Title = "Synthetic browser lock entry",
            UserName = "synthetic-browser-user",
            Password = "synthetic-browser-password",
            Url = SyntheticOrigin + "/login"
        };
        SqliteStorageProvider storage = await SqliteStorageProvider.CreateVaultAsync(path, metadata, crypto,
            [root], [entry], enableBackup: false);
        entry.ClearSecrets();

        MainWindow? window = null;
        try
        {
            window = new MainWindow(storage, crypto, metadata);
            window.Show();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var client = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
                PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(timeout.Token);

            BrowserExtensionIdentity extension = BrowserExtensionIdentity.Create("chromium",
                BrowserDirectFillProtocol.ExtensionId);
            string requestId = "lock-" + scenario;
            byte[] request = BrowserDirectFillProtocol.CreateAuthorizationRequest(requestId, 73,
                SyntheticOrigin + "/login", extension);
            try { await BrowserDirectFillProtocol.WriteFrameAsync(client, request, timeout.Token); }
            finally { CryptographicOperations.ZeroMemory(request); }

            BrowserFillEntryDialog picker = await WaitForOwnedDialogAsync<BrowserFillEntryDialog>(window, timeout.Token);
            Window activeDialog = picker;
            if (advanceToConfirmation)
            {
                picker.EntriesControl.SelectedIndex = 0;
                picker.ContinueControl.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                activeDialog = await WaitForOwnedDialogAsync<BrowserFillConfirmDialog>(window, timeout.Token);
            }

            if (!activeDialog.IsVisible)
                throw new InvalidDataException($"The synthetic browser {scenario} dialog was not visible at the lock boundary.");

            await window.LockForApplicationAsync();
            if (window.MergeVaultId != null || activeDialog.IsVisible)
                throw new InvalidDataException($"Locking the synthetic vault did not close the browser {scenario} dialog.");

            bool noCredentialFrame = await ConfirmNoCredentialFrameAsync(client);
            bool pipeStopped = await ConfirmPipeStoppedAsync(timeout.Token);
            if (!noCredentialFrame || !pipeStopped)
                throw new InvalidDataException($"The browser pipe remained usable after locking during the {scenario} dialog.");

            return new ScenarioResult(DialogVisibleAtLock: true, DialogClosedByLock: true,
                NoCredentialFrameReturned: noCredentialFrame, PipeStopped: pipeStopped);
        }
        finally
        {
            if (window == null)
            {
                storage.Dispose();
            }
            else
            {
                if (window.MergeVaultId != null) await window.LockForApplicationAsync();
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed += (_, _) => closed.TrySetResult();
                if (!closed.Task.IsCompleted) window.Close();
                await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            CryptographicOperations.ZeroMemory(salt);
        }
    }

    private static async Task<TDialog> WaitForOwnedDialogAsync<TDialog>(MainWindow owner, CancellationToken token)
        where TDialog : Window
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            TDialog? dialog = owner.OwnedWindows.Cast<Window>().OfType<TDialog>().SingleOrDefault();
            if (dialog is { IsVisible: true }) return dialog;
            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
        }
    }

    private static async Task<bool> ConfirmNoCredentialFrameAsync(NamedPipeClientStream client)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        byte[] header = new byte[sizeof(uint)];
        byte[]? body = null;
        int bytesReceived = 0;
        try
        {
            int headerBytes = await client.ReadAsync(header.AsMemory(), timeout.Token);
            if (headerBytes == 0) return true;
            bytesReceived += headerBytes;
            while (bytesReceived < header.Length)
            {
                int count = await client.ReadAsync(header.AsMemory(bytesReceived), timeout.Token);
                if (count == 0) throw new InvalidDataException("A partial browser-fill frame header arrived after lock.");
                bytesReceived += count;
            }

            uint length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header);
            if (length is 0 or > BrowserDirectFillProtocol.MaximumFrameBytes)
                throw new InvalidDataException("The locked browser pipe returned an invalid frame length.");
            body = new byte[(int)length];
            int bodyBytes = 0;
            while (bodyBytes < body.Length)
            {
                int count = await client.ReadAsync(body.AsMemory(bodyBytes), timeout.Token);
                if (count == 0) throw new InvalidDataException("A partial browser-fill frame body arrived after lock.");
                bodyBytes += count;
                bytesReceived += count;
            }

            string messageType = BrowserDirectFillProtocol.ReadMessageType(body);
            if (messageType == "credentials") return false;
            if (messageType != "denied")
                throw new InvalidDataException("The locked browser pipe returned an unexpected message type.");
            return true;
        }
        catch (IOException) when (bytesReceived == 0) { return true; }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { throw new InvalidDataException("A read timeout is inconclusive."); }
        finally
        {
            CryptographicOperations.ZeroMemory(header);
            if (body is not null) CryptographicOperations.ZeroMemory(body);
        }
    }

    private static async Task<bool> ConfirmPipeStoppedAsync(CancellationToken parentToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(parentToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(300));
        await using var probe = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await probe.ConnectAsync(timeout.Token);
            return false;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !parentToken.IsCancellationRequested) { return true; } catch (IOException) { return true; }
        catch (TimeoutException) { return true; }
    }

    private sealed record ScenarioResult(bool DialogVisibleAtLock, bool DialogClosedByLock,
        bool NoCredentialFrameReturned, bool PipeStopped);
}
