using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services
{
    public class AppSettings
    {
        public long Revision { get; set; }
        internal string? OriginalJson { get; set; }
        public string? LastOpenedVaultPath { get; set; }
        public List<string> RecentVaults { get; set; } = new();
        public Dictionary<string, bool> GroupExpansion { get; set; } = new();
        public Dictionary<string, WindowSizePreference> WindowSizes { get; set; } = new();
        public Dictionary<string, double[]> EntryColumnWidths { get; set; } = new();
        public List<PasswordGeneratorProfile> PasswordGeneratorProfiles { get; set; } = new();
        public List<SearchProfile> SearchProfiles { get; set; } = new();
        public List<VaultTriggerRule> VaultTriggerRules { get; set; } = new();
        public List<VaultTriggerAuditRecord> VaultTriggerAudit { get; set; } = new();
        public string UrlSchemeOverrides { get; set; } = string.Empty;
        public List<string> AutoTypeCommandAllowlist { get; set; } = new();
        public bool EnableDiagnosticLogging { get; set; }

        // Clipboard
        public int ClipboardClearSeconds { get; set; } = 12;

        // Tray & Window Behavior
        public bool MinimizeToTray { get; set; } = true;
        public bool CloseToTray { get; set; } = false;
        public bool AlwaysOnTop { get; set; } = false;
        public bool StartWithWindows { get; set; } = false;

        // Auto-Lock
        public int AutoLockMinutes { get; set; } = 5; // 0 = disabled
        public bool AutoLockOnMinimize { get; set; } = false;
        public bool AutoLockOnWindowsLock { get; set; } = true;
        public bool ProtectScreenCapture { get; set; } = true;

        // UI & Display
        public bool DarkMode { get; set; } = true;
        public string Language { get; set; } = "";
        public bool ShowPasswordColumnDefault { get; set; } = false;

        // Backup
        public bool EnableDualFileBackup { get; set; } = true;
        public string? SecondaryBackupDir { get; set; }
    }

    public sealed record WindowSizePreference(double Width, double Height);

    public static class AppSettingsManager
    {
        private static readonly string AppDataFolder = AppContext.GetData("SQLitePass.SettingsDirectory") as string ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SQLitePass"
        );
        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegistryName = "SQLitePass";

        private static readonly AppSettingsStore Store = new(AppDataFolder);
        private static readonly VaultTriggerAutomationService TriggerAutomation = new(Store);
        public static AppSettings Load() => Store.Load();
        public static AppSettings Update(Action<AppSettings> change) => Store.Update(change);
        public static VaultTriggerAutomationService CreateVaultTriggerAutomationService() => TriggerAutomation;

        public static IReadOnlyList<PasswordGeneratorProfile> GetPasswordGeneratorProfiles() =>
            Store.Load().PasswordGeneratorProfiles.Select(profile => profile.Copy()).ToArray();

        public static void SavePasswordGeneratorProfile(PasswordGeneratorProfile profile)
        {
            if (!PasswordGeneratorProfile.TryNormalize(profile, out var normalized))
                throw new ArgumentException("Il profilo del generatore non è valido.", nameof(profile));

            Store.Update(settings =>
            {
                if (normalized.UseForNewEntries)
                {
                    foreach (var existing in settings.PasswordGeneratorProfiles)
                        existing.UseForNewEntries = false;
                }
                settings.PasswordGeneratorProfiles.RemoveAll(existing =>
                    string.Equals(existing.Name, normalized.Name, StringComparison.OrdinalIgnoreCase));
                settings.PasswordGeneratorProfiles.Add(normalized.Copy());
            });
        }

        public static bool DeletePasswordGeneratorProfile(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            bool removed = false;
            Store.Update(settings => removed = settings.PasswordGeneratorProfiles.RemoveAll(profile =>
                string.Equals(profile.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) > 0);
            return removed;
        }

        public static IReadOnlyList<SearchProfile> GetSearchProfiles() =>
            Store.Load().SearchProfiles.Select(profile => profile.Copy()).ToArray();

        public static void SaveSearchProfile(SearchProfile profile)
        {
            if (!SearchProfile.TryNormalize(profile, out var normalized))
                throw new ArgumentException("Il profilo di ricerca non è valido.", nameof(profile));

            Store.Update(settings =>
            {
                settings.SearchProfiles.RemoveAll(existing =>
                    string.Equals(existing.Name, normalized.Name, StringComparison.OrdinalIgnoreCase));
                settings.SearchProfiles.Add(normalized.Copy());
            });
        }

        public static bool DeleteSearchProfile(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            bool removed = false;
            Store.Update(settings => removed = settings.SearchProfiles.RemoveAll(profile =>
                string.Equals(profile.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) > 0);
            return removed;
        }

        public static string? Save(AppSettings settings)
            => Save(settings, applyWindowsStartup: true);

        public static string? Save(AppSettings settings, bool applyWindowsStartup)
        {
            Store.Save(settings);
            if (!applyWindowsStartup) return null;
            try { ApplyStartWithWindows(settings.StartWithWindows); return null; }
            catch (IOException)
            {
                AppLogger.LogWarning("Preferenze salvate; registrazione dell'avvio automatico non aggiornata.");
                return "Le preferenze sono state salvate, ma non è stato possibile aggiornare l'avvio automatico di Windows. Controllare questa opzione prima di fare affidamento sull'avvio automatico.";
            }
        }

        public static void AddRecentVault(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            Store.Update(settings => RecentVaultHistory.Record(settings, filePath));
        }

        public static AppSettings ApplyRecentVaultChanges(RecentVaultChanges changes) =>
            Store.Update(settings => RecentVaultHistory.Apply(settings, changes));

        private static void ApplyStartWithWindows(bool enable)
        {
            if (!OperatingSystem.IsWindows()) return;

            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunRegistryKey, writable: true);
                if (key == null) throw new IOException("Registro di avvio automatico non disponibile.");

                if (enable)
                {
                    string? exePath = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue(AppRegistryName, StartupCommand(exePath));
                    }
                }
                else
                {
                    key.DeleteValue(AppRegistryName, throwOnMissingValue: false);
                }
            }
            catch (Exception ex) { throw new IOException("Impossibile aggiornare l’avvio automatico di Windows.", ex); }
        }

        public static void RemoveStartupRegistrationForUninstall()
        {
            if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } executable) return;

            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: true);
                if (key?.GetValue(AppRegistryName) is string command &&
                    string.Equals(command, StartupCommand(executable), StringComparison.OrdinalIgnoreCase))
                {
                    key.DeleteValue(AppRegistryName, throwOnMissingValue: false);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                AppLogger.LogWarning("Could not remove the Windows startup registration: " + exception.GetType().Name);
            }
        }

        private static string StartupCommand(string executable) => $"\"{executable}\" --minimized";
    }
}
