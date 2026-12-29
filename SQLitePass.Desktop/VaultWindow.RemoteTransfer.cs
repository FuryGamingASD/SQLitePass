using System.Net;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void WebDavVaultTransfer_Click(object? sender, RoutedEventArgs e) => await TransferWebDavVaultAsync();
    private async void OpenWebDavVault_Click(object? sender, RoutedEventArgs e) => await OpenWebDavVaultFromLoginAsync();

    internal Task OpenWebDavVaultFromLoginAsync() => RunOperationAsync(async token =>
    {
        if (_session is not null) return;
        if (!_machinePolicy.CanOpenVault)
        {
            StatusText.Text = Text("MachinePolicyInvalid");
            return;
        }
        var dialog = new WebDavVaultTransferDialog(key => Text(key), allowUpload: false);
        if (!await ShowOwnedAsync(dialog)) return;
        WebDavTransferRequest? request = dialog.TakeRequest();
        if (request is null || token.IsCancellationRequested) return;
        if (!Uri.TryCreate(request.ResourceUrl, UriKind.Absolute, out Uri? resource))
            throw new ArgumentException(Text("WebDavTransferInvalidUrl"));

        using var master = await ReadCredentialAsync(token);
        IStorageFile? destination = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = Path.GetFileName(resource.LocalPath) is { Length: > 0 } name ? name : "remote-vault.kpd",
            DefaultExtension = "kpd",
            FileTypeChoices = [VaultFileType]
        });
        token.ThrowIfCancellationRequested();
        if (destination is null) return;
        string destinationPath = RequireLocalFile(destination);
        NetworkCredential? credential = request.Username.Length == 0 && request.Password.Length == 0
            ? null
            : new NetworkCredential(request.Username, request.Password);
        using var provider = new WebDavVaultProvider(WebDavVaultProvider.CreateSecureClient(credential), ownsClient: true);
        StatusText.Text = Text("WebDavTransferWorking");
        RemoteVaultVersion version = await provider.InspectAsync(resource, token);
        if (version.IsMissing) throw new FileNotFoundException(Text("ErrorMissingFile"));
        await provider.DownloadVaultCopyAsync(resource, destinationPath, master, version, token);
        token.ThrowIfCancellationRequested();
        await OpenVaultPathAsync(destinationPath, master, token);
    }, canCancel: true);

    internal Task TransferWebDavVaultAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session) return;
        int generation = _sessionGeneration;
        var dialog = new WebDavVaultTransferDialog(key => Text(key));
        if (!await ShowOwnedAsync(dialog)) return;
        WebDavTransferRequest? request = dialog.TakeRequest();
        if (request is null || token.IsCancellationRequested || _session != session || generation != _sessionGeneration) return;

        if (!Uri.TryCreate(request.ResourceUrl, UriKind.Absolute, out Uri? resource))
            throw new ArgumentException(Text("WebDavTransferInvalidUrl"));
        NetworkCredential? credential = request.Username.Length == 0 && request.Password.Length == 0
            ? null
            : new NetworkCredential(request.Username, request.Password);
        using var provider = new WebDavVaultProvider(WebDavVaultProvider.CreateSecureClient(credential), ownsClient: true);
        StatusText.Text = Text("WebDavTransferWorking");

        if (request.Action == WebDavTransferAction.UploadCurrentVault)
        {
            RemoteVaultVersion expected = await provider.InspectAsync(resource, token);
            string confirmation = Text(expected.IsMissing ? "WebDavTransferCreateConfirm" : "WebDavTransferUploadConfirm", resource.AbsoluteUri);
            if (!await ConfirmAsync(Text("WebDavTransferTitle"), confirmation)) return;
            WebDavVaultUploadResult result = await provider.UploadVaultAsync(session, resource, expected, token);
            if (_session == session && generation == _sessionGeneration)
                StatusText.Text = result.RecoveryCopyUri is null
                    ? Text("WebDavTransferUploadCreated")
                    : Text("WebDavTransferUploadComplete", result.RecoveryCopyUri.AbsoluteUri);
            return;
        }

        IStorageFile? destination = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = Path.GetFileName(resource.LocalPath) is { Length: > 0 } name ? name : "remote-vault.kpd",
            DefaultExtension = "kpd",
            FileTypeChoices = [VaultFileType]
        });
        token.ThrowIfCancellationRequested();
        if (destination is null) return;
        string destinationPath = RequireLocalFile(destination);
        RemoteVaultVersion remoteVersion = await provider.InspectAsync(resource, token);
        if (remoteVersion.IsMissing) throw new FileNotFoundException(Text("ErrorMissingFile"));
        await provider.DownloadVaultCopyAsync(resource, destinationPath, session.Crypto, session.Metadata.VaultId,
            remoteVersion, token);
        if (_session == session && generation == _sessionGeneration)
            StatusText.Text = Text("WebDavTransferDownloadComplete", destinationPath);
    }, canCancel: true);
}
