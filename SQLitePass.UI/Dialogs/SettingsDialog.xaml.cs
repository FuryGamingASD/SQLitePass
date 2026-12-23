using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SQLitePass.Core.Services;

namespace SQLitePass.UI.Dialogs
{
    public partial class SettingsDialog : Window
    {
        private readonly AppSettings _settings;

        public SettingsDialog()
        {
            InitializeComponent();
            _settings = AppSettingsManager.Load();
            SQLitePass.UI.Services.WindowSecurityService.ApplyProtection(this, _settings.ProtectScreenCapture);

            // Language Selection
            foreach (ComboBoxItem item in CmbLanguage.Items)
            {
                if (string.Equals(item.Tag?.ToString(), _settings.Language, StringComparison.OrdinalIgnoreCase))
                {
                    CmbLanguage.SelectedItem = item;
                    break;
                }
            }
            if (CmbLanguage.SelectedItem == null)
            {
                CmbLanguage.SelectedIndex = 0;
            }

            TxtClipboardSeconds.Text = _settings.ClipboardClearSeconds.ToString();
            TxtAutoTypeCommandAllowlist.Text = string.Join(Environment.NewLine, _settings.AutoTypeCommandAllowlist);
            TxtUrlOverrides.Text = _settings.UrlSchemeOverrides;

            // Select auto-lock combo item
            foreach (ComboBoxItem item in CmbAutoLockMinutes.Items)
            {
                if (int.TryParse(item.Tag?.ToString(), out int val) && val == _settings.AutoLockMinutes)
                {
                    CmbAutoLockMinutes.SelectedItem = item;
                    break;
                }
            }
            if (CmbAutoLockMinutes.SelectedItem == null)
            {
                CmbAutoLockMinutes.SelectedIndex = 3; // 5 min default
            }

            ChkLockOnMinimize.IsChecked = _settings.AutoLockOnMinimize;
            ChkLockOnWindowsLock.IsChecked = _settings.AutoLockOnWindowsLock;
            ChkProtectScreenCapture.IsChecked = _settings.ProtectScreenCapture;

            ChkMinimizeToTray.IsChecked = _settings.MinimizeToTray;
            ChkCloseToTray.IsChecked = _settings.CloseToTray;
            ChkAlwaysOnTop.IsChecked = _settings.AlwaysOnTop;
            ChkStartWithWindows.IsChecked = _settings.StartWithWindows;

            ChkDualFileBackup.IsChecked = _settings.EnableDualFileBackup;
            TxtSecondaryBackupDir.Text = _settings.SecondaryBackupDir ?? "";

            ChkShowPasswordDefault.IsChecked = _settings.ShowPasswordColumnDefault;
            ChkDarkMode.IsChecked = _settings.DarkMode;
            ChkDiagnosticLogging.IsChecked = _settings.EnableDiagnosticLogging;
        }

        private void BtnBrowseSecondaryDir_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = SQLitePass.UI.Services.LocalizationManager.GetString("SettingsSectionBackup")
            };
            if (dialog.ShowDialog() == true)
            {
                TxtSecondaryBackupDir.Text = dialog.FolderName;
            }
        }
        private void BtnClearSecondaryDir_Click(object sender, RoutedEventArgs e) => TxtSecondaryBackupDir.Clear();

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            try { UrlSchemeOverrides.Parse(TxtUrlOverrides.Text); }
            catch (ArgumentException)
            {
                MessageBox.Show(this, SQLitePass.UI.Services.LocalizationManager.GetString("SettingsUrlOverridesInvalid"),
                    SQLitePass.UI.Services.LocalizationManager.GetString("InvalidValueTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtUrlOverrides.Focus();
                return;
            }
            _settings.UrlSchemeOverrides = TxtUrlOverrides.Text;
            try { _settings.AutoTypeCommandAllowlist = AutoTypeCommandPolicy.ParseAllowlistText(TxtAutoTypeCommandAllowlist.Text).ToList(); }
            catch (ArgumentException)
            {
                MessageBox.Show(this, SQLitePass.UI.Services.LocalizationManager.GetString("SettingsAutoTypeCommandAllowlistInvalid"),
                    SQLitePass.UI.Services.LocalizationManager.GetString("InvalidValueTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtAutoTypeCommandAllowlist.Focus();
                return;
            }
            if (CmbLanguage.SelectedItem is ComboBoxItem langItem && langItem.Tag is string langCode)
            {
                _settings.Language = langCode;
            }

            if (int.TryParse(TxtClipboardSeconds.Text, out int secs) && secs >= 3 && secs <= 300)
            {
                _settings.ClipboardClearSeconds = secs;
            }
            else
            {
                MessageBox.Show(this, SQLitePass.UI.Services.LocalizationManager.GetString("ClipboardTimeoutInvalid"), SQLitePass.UI.Services.LocalizationManager.GetString("InvalidValueTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (CmbAutoLockMinutes.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int lockMins))
            {
                _settings.AutoLockMinutes = lockMins;
            }

            _settings.AutoLockOnMinimize = ChkLockOnMinimize.IsChecked == true;
            _settings.AutoLockOnWindowsLock = ChkLockOnWindowsLock.IsChecked == true;
            _settings.ProtectScreenCapture = ChkProtectScreenCapture.IsChecked == true;

            _settings.MinimizeToTray = ChkMinimizeToTray.IsChecked == true;
            _settings.CloseToTray = ChkCloseToTray.IsChecked == true;
            _settings.AlwaysOnTop = ChkAlwaysOnTop.IsChecked == true;
            _settings.StartWithWindows = ChkStartWithWindows.IsChecked == true;

            _settings.EnableDualFileBackup = ChkDualFileBackup.IsChecked == true;
            _settings.SecondaryBackupDir = string.IsNullOrWhiteSpace(TxtSecondaryBackupDir.Text) ? null : TxtSecondaryBackupDir.Text.Trim();

            _settings.ShowPasswordColumnDefault = ChkShowPasswordDefault.IsChecked == true;
            _settings.DarkMode = ChkDarkMode.IsChecked == true;
            _settings.EnableDiagnosticLogging = ChkDiagnosticLogging.IsChecked == true;

            string? warning;
            try { warning = AppSettingsManager.Save(_settings); }
            catch (Exception ex) { MessageBox.Show(this, SQLitePass.UI.Services.UiErrorMessages.GetText(ex), SQLitePass.UI.Services.LocalizationManager.GetString("SettingsSaveFailed"), MessageBoxButton.OK, MessageBoxImage.Error); return; }
            SQLitePass.UI.Services.LocalizationManager.ApplyLanguage(_settings.Language);
            SQLitePass.UI.Services.ThemeManager.ApplyTheme(_settings.DarkMode);
            AppLogger.Configure(_settings.EnableDiagnosticLogging);
            if (warning != null) MessageBox.Show(this, SQLitePass.UI.Services.LocalizationManager.GetString("StartupRegistrationWarning"), SQLitePass.UI.Services.LocalizationManager.GetString("SettingsSavedWarning"), MessageBoxButton.OK, MessageBoxImage.Warning);

            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
