using System.Globalization;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;
using Velopack.Locators;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void VaultDefaults_Click(object? sender, RoutedEventArgs e) => await OpenVaultDefaultsAsync();

    internal Task OpenVaultDefaultsAsync() => RunOperationAsync(async token =>
    {
        if (_session is not { } session) return;
        using var settingsSnapshot = await session.Storage.LoadVaultDefaultsSnapshotAsync(session.Crypto, token);
        token.ThrowIfCancellationRequested();
        var dialog = new VaultDefaultsWindow(settingsSnapshot.DefaultUserName, settingsSnapshot.RootGroup, Text,
            settingsSnapshot.HistoryMaxItems, settingsSnapshot.HistoryMaxSize,
            settingsSnapshot.Description, settingsSnapshot.DatabaseName, settingsSnapshot.UseKeePassHistorySize,
            settingsSnapshot.MasterKeyChangeRec, settingsSnapshot.MasterKeyChangeForce,
            settingsSnapshot.MasterKeyChangeForceOnce, settingsSnapshot.MaintenanceHistoryDays,
            settingsSnapshot.DatabaseColor, settingsSnapshot.MemoryProtection);
        if (!await ShowOwnedAsync(dialog)) return;
        token.ThrowIfCancellationRequested();
        await session.Storage.SaveVaultDefaultsAsync(dialog.Value,
            dialog.RootDraft ?? throw new InvalidOperationException("Impostazioni predefinite mancanti."), session.Crypto, token,
            dialog.HistoryMaxItemsValue, dialog.HistoryMaxSizeValue, dialog.DatabaseDescriptionValue,
            dialog.DatabaseNameValue, dialog.MasterKeyChangeRecValue, dialog.MasterKeyChangeForceValue,
            dialog.MasterKeyChangeForceOnceValue, dialog.KeePassMaintenanceHistoryDaysValue,
            dialog.KeePassDatabaseColorValue, dialog.KeePassMemoryProtectionValue, settingsSnapshot.SnapshotStamp);
        token.ThrowIfCancellationRequested();
        if (_session != session) return;
        session.Metadata.DefaultUserName = dialog.Value;
        session.Metadata.Description = dialog.DatabaseDescriptionValue;
        session.Metadata.VaultName = dialog.DatabaseNameValue;
        UpdateVaultPresentation(session.Metadata.VaultName);
        session.Metadata.HistoryMaxItems = VaultMetadata.NormalizeHistoryMaxItems(dialog.HistoryMaxItemsValue);
        session.Metadata.HistoryMaxSize = VaultMetadata.NormalizeHistoryMaxSize(dialog.HistoryMaxSizeValue);
        session.Metadata.KeePassMasterKeyChangeRec = dialog.MasterKeyChangeRecValue < 0 ? null : dialog.MasterKeyChangeRecValue;
        session.Metadata.KeePassMasterKeyChangeForce = dialog.MasterKeyChangeForceValue < 0 ? null : dialog.MasterKeyChangeForceValue;
        session.Metadata.KeePassMasterKeyChangeForceOnce = dialog.MasterKeyChangeForceOnceValue;
        session.Metadata.KeePassMaintenanceHistoryDays = dialog.KeePassMaintenanceHistoryDaysValue;
        session.Metadata.KeePassDatabaseColor = string.IsNullOrEmpty(dialog.KeePassDatabaseColorValue)
            ? null : dialog.KeePassDatabaseColorValue;
        session.Metadata.KeePassMemoryProtection = dialog.KeePassMemoryProtectionValue;
        if (session.Metadata.KeePassMasterKeyChanged == null &&
            (dialog.MasterKeyChangeRecValue >= 0 || dialog.MasterKeyChangeForceValue >= 0 || dialog.MasterKeyChangeForceOnceValue))
            session.Metadata.KeePassMasterKeyChanged = DateTime.UtcNow;
        await RefreshEntryQueryAsync(session, _query, token);
        if (_session != session || token.IsCancellationRequested) return;
        StatusText.Text = Text("VaultDefaultsSaved");
    });

    private async void Settings_Click(object? sender, RoutedEventArgs e)
    {
        bool allowWindowsStartup = OperatingSystem.IsWindows() && _desktopSession != null &&
            string.Equals(VelopackLocator.Current.AppId, "SQLitePass", StringComparison.Ordinal);
        await OpenSettingsAsync(AppSettingsManager.Load, settings => AppSettingsManager.Save(settings, allowWindowsStartup), allowWindowsStartup);
    }

    internal Task OpenSettingsAsync(Func<AppSettings> load, Func<AppSettings, string?> save, bool allowWindowsStartup = false) =>
        RunOperationAsync(async token =>
        {
            var draft = await Task.Run(load, token);
            token.ThrowIfCancellationRequested();
            var dialog = new SettingsWindow(draft, Text, allowWindowsStartup, _machinePolicy);
            if (!await ShowOwnedAsync(dialog)) return;
            token.ThrowIfCancellationRequested();

            string? startupWarning;
            try { startupWarning = await Task.Run(() => save(dialog.Settings), token); }
            catch (SettingsConflictException)
            {
                StatusText.Text = Text("SettingsConflict");
                return;
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                AppLogger.LogError("Could not save application preferences", error);
                StatusText.Text = Text("SettingsSaveFailed");
                return;
            }

            AppSettings saved = dialog.Settings;
            AppSettings previous = _settings;
            _settings = saved;
            Topmost = saved.AlwaysOnTop;
            ApplyWorkspaceTheme(saved.DarkMode);
            AppLogger.Configure(saved.EnableDiagnosticLogging);
            if (previous.ProtectScreenCapture != saved.ProtectScreenCapture)
                _desktopSession?.Protect(this, saved.ProtectScreenCapture);
            _clipboard?.ShortenTimeout(TimeSpan.FromSeconds(saved.ClipboardClearSeconds));
            ResetIdleTime();

            if (_session is { } current)
                await current.Storage.ConfigureBackupAsync(saved.EnableDualFileBackup, saved.SecondaryBackupDir);
            if (token.IsCancellationRequested) return;

            string language = TranslationCatalog.ResolveLanguage(saved.Language, CultureInfo.CurrentUICulture);
            string message = Text(language == _language ? "SettingsSaved" : "SettingsRestartLanguage");
            if (startupWarning != null) message += " · " + Text("StartupRegistrationWarning");
            StatusText.Text = message;
        });
}
