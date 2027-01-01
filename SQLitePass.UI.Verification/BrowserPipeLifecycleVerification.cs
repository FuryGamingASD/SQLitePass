using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI;

namespace SQLitePass.UI.Verification;

internal static class BrowserPipeLifecycleVerification
{
    internal static async Task<object> VerifyAsync(string temporary)
    {
        string path = Path.Combine(temporary, "browser-pipe-lifecycle.kpd");
        using var master = new MasterKey("synthetic-browser-pipe-verification-only");
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        using var crypto = CryptoEngine.FromMasterKey(master, salt, 1, 8192, 1);
        var metadata = new VaultMetadata
        {
            SaltBase64 = Convert.ToBase64String(salt),
            VerificationCanary = crypto.GenerateCanaryToken(),
            KdfIterations = 1,
            KdfMemoryKb = 8192,
            KdfParallelism = 1,
            VaultName = "Synthetic browser pipe lifecycle"
        };
        var root = new PwGroup { Name = "General", IsRoot = true };
        SqliteStorageProvider storage = await SqliteStorageProvider.CreateVaultAsync(path, metadata, crypto, [root], [], false);
        MainWindow? window = null;
        try
        {
            window = new MainWindow(storage, crypto, metadata);
            window.Show();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var client = new NamedPipeClientStream(".", BrowserDirectFillProtocol.PipeName,
                PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(timeout.Token);
            if (!client.IsConnected)
                throw new InvalidDataException("The WPF browser-fill pipe did not accept a client after the unlocked window was shown.");

            return new
            {
                SyntheticOnly = true,
                UnlockedWpfWindowShown = true,
                BrowserFillPipeAcceptedConnection = true,
                NoCredentialRequestSent = true
            };
        }
        finally
        {
            if (window is null)
            {
                storage.Dispose();
            }
            else
            {
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed += (_, _) => closed.TrySetResult();
                if (!closed.Task.IsCompleted) window.Close();
                await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            CryptographicOperations.ZeroMemory(salt);
        }
    }
}
