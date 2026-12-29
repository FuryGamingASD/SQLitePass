using System.IO;
using System.Net;
using System.Windows;
using Microsoft.Win32;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private CancellationTokenSource? _remoteTransferCancellation;

    private async void WebDavVaultTransfer_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking || _remoteTransferCancellation is not null) return;
        int generation = _sessionGeneration;
        var dialog = new WebDavVaultTransferWindow(key => LocalizationManager.GetString(key)) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        WebDavTransferRequest? request = dialog.TakeRequest();
        if (request is null || _isLocked || generation != _sessionGeneration) return;

        if (!Uri.TryCreate(request.ResourceUrl, UriKind.Absolute, out Uri? resource)) return;
        string? destination = null;
        if (request.Action == WebDavTransferAction.DownloadRemoteCopy)
        {
            var file = new SaveFileDialog
            {
                Title = LocalizationManager.GetString("WebDavTransferDownload"),
                Filter = "SQLitePass vault (*.kpd)|*.kpd|SQLite database (*.db)|*.db",
                DefaultExt = ".kpd",
                AddExtension = true,
                FileName = Path.GetFileName(resource.LocalPath) is { Length: > 0 } name ? name : "remote-vault.kpd"
            };
            if (file.ShowDialog(this) != true || _isLocked || generation != _sessionGeneration) return;
            destination = Path.GetFullPath(file.FileName);
        }

        using var cancellation = new CancellationTokenSource();
        _remoteTransferCancellation = cancellation;
        var storage = _storage;
        var crypto = _crypto;
        Guid vaultId = _metadata.VaultId;
        try
        {
            NetworkCredential? credential = request.Username.Length == 0 && request.Password.Length == 0
                ? null
                : new NetworkCredential(request.Username, request.Password);
            using var provider = new WebDavVaultProvider(WebDavVaultProvider.CreateSecureClient(credential), ownsClient: true);
            TxtOperationStatus.Text = LocalizationManager.GetString("WebDavTransferWorking");
            RemoteVaultVersion version = await provider.InspectAsync(resource, cancellation.Token);
            if (request.Action == WebDavTransferAction.UploadCurrentVault)
            {
                string confirmationKey = version.IsMissing ? "WebDavTransferCreateConfirm" : "WebDavTransferUploadConfirm";
                if (MessageBox.Show(this, LocalizationManager.GetString(confirmationKey, resource.AbsoluteUri),
                        LocalizationManager.GetString("WebDavTransferTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes ||
                    _isLocked || generation != _sessionGeneration) return;
                WebDavVaultUploadResult result = await provider.UploadVaultAsync(storage, crypto, _metadata,
                    resource, version, cancellation.Token);
                if (!_isLocked && generation == _sessionGeneration)
                    TxtOperationStatus.Text = result.RecoveryCopyUri is null
                        ? LocalizationManager.GetString("WebDavTransferUploadCreated")
                        : LocalizationManager.GetString("WebDavTransferUploadComplete", result.RecoveryCopyUri.AbsoluteUri);
            }
            else
            {
                if (version.IsMissing) throw new FileNotFoundException(LocalizationManager.GetString("ErrorMissingFile"));
                await provider.DownloadVaultCopyAsync(resource, destination!, crypto, vaultId, version, cancellation.Token);
                if (!_isLocked && generation == _sessionGeneration)
                    TxtOperationStatus.Text = LocalizationManager.GetString("WebDavTransferDownloadComplete", destination!);
            }
        }
        catch (OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration) TxtOperationStatus.Text = LocalizationManager.GetString("ErrorCancelled");
        }
        catch (Exception exception)
        {
            if (!_isLocked && generation == _sessionGeneration)
                MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (ReferenceEquals(_remoteTransferCancellation, cancellation)) _remoteTransferCancellation = null;
        }
    }
}
