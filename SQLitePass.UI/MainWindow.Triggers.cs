using System.IO;
using System.Windows;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private CancellationTokenSource? _triggerDispatchCancellation;
    private Guid _triggerSessionId = Guid.NewGuid();

    private void MenuTriggerRules_Click(object sender, RoutedEventArgs e)
    {
        if (_isLocked || _isLocking) return;
        int generation = _sessionGeneration;
        var storage = _storage;
        var crypto = _crypto;
        Guid vaultId = _metadata.VaultId;
        Guid scopeId = _sessionLease?.LocalPreferenceId ?? vaultId;
        try
        {
            var dialog = new VaultTriggerRulesWindow(AppSettingsManager.CreateVaultTriggerAutomationService(),
                scopeId, vaultId, key => LocalizationManager.GetString(key),
                cancellationToken => storage.CountActiveEntriesForExtensionAsync(crypto, cancellationToken))
            { Owner = this };
            dialog.ShowDialog();
            if (_isLocked || generation != _sessionGeneration || !ReferenceEquals(storage, _storage)) return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException)
        { TxtOperationStatus.Text = LocalizationManager.GetString("TriggerRulesSaveFailed"); }
    }

    private async Task DispatchVaultOpenedTriggerAsync()
    {
        _triggerDispatchCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _triggerDispatchCancellation = cancellation;
        int generation = _sessionGeneration;
        var storage = _storage;
        var crypto = _crypto;
        Guid vaultId = _metadata.VaultId;
        Guid scopeId = _sessionLease?.LocalPreferenceId ?? vaultId;
        bool IsCurrent() => !_isLocked && !_isLocking && generation == _sessionGeneration &&
            ReferenceEquals(storage, _storage) && ReferenceEquals(crypto, _crypto) &&
            _metadata.VaultId == vaultId && (_sessionLease?.IsCurrentFileIdentity ?? true);
        try
        {
            VaultTriggerDispatchResult result = await AppSettingsManager.CreateVaultTriggerAutomationService()
                .DispatchVaultOpenedAsync(scopeId, vaultId, _triggerSessionId,
                    token => storage.CountActiveEntriesForExtensionAsync(crypto, token),
                    IsCurrent,
                    () => { if (IsCurrent()) TxtOperationStatus.Text = LocalizationManager.GetString("TriggerGenericNotice"); },
                    cancellation.Token);
            if (result.Status == VaultTriggerDispatchStatus.AuditUnavailable && IsCurrent())
                TxtOperationStatus.Text = LocalizationManager.GetString(result.ActionsDispatched == 0
                    ? "TriggerRulesAuditUnavailable" : "TriggerRulesAuditIncomplete");
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            if (IsCurrent()) TxtOperationStatus.Text = LocalizationManager.GetString("TriggerRulesAuditUnavailable");
        }
        finally
        {
            if (ReferenceEquals(_triggerDispatchCancellation, cancellation)) _triggerDispatchCancellation = null;
            cancellation.Dispose();
        }
    }

    private void CancelPendingTriggerDispatch()
    {
        _triggerDispatchCancellation?.Cancel();
    }
}
