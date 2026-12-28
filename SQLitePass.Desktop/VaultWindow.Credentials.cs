using System.Security.Cryptography;
using Avalonia.Interactivity;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void ChangeCredential_Click(object? sender, RoutedEventArgs e) => await ChangeCredentialAsync();

    internal Task ChangeCredentialAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session || session.Storage.IsReadOnly) return;
        await ChangeCredentialForSessionAsync(session, token, refreshPage: true);
    });

    private async Task<bool> ChangeCredentialForSessionAsync(SQLitePass.Core.Services.VaultSession session,
        CancellationToken token, bool refreshPage)
    {
        if (session.Storage.IsReadOnly) return false;
        var dialog = new CredentialChangeDialog(Text, session.Metadata.UsesKeyFile,
            new SQLitePass.Core.Crypto.KdfParameters(session.Metadata.KdfIterations, session.Metadata.KdfMemoryKb, session.Metadata.KdfParallelism));
        if (!await ShowOwnedAsync(dialog)) return false;
        var (current, replacement) = await dialog.TakeCredentialsAsync(token);
        using (current)
        using (replacement)
        {
            try { await session.ChangeCredentialAsync(current, replacement, token, dialog.SelectedKdfParameters); }
            catch (CryptographicException)
            {
                StatusText.Text = Text("CurrentCredentialIncorrect");
                return false;
            }
        }
        token.ThrowIfCancellationRequested();
        if (refreshPage) await LoadPageAsync(session, _query, null, token);
        StatusText.Text = Text("CredentialChanged");
        return true;
    }
}
