using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI;
using SQLitePass.UI.Controls;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Verification;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--verify-feed")
            return FeedVerification.RunAsync(args[1], args[2], args[3]).GetAwaiter().GetResult();
        if (args.Length == 2 && args[0] == "--probe-vault-lease")
        {
            try
            {
                using var lease = VaultFileSessionLease.Acquire(args[1]);
                return 0;
            }
            catch (VaultAlreadyOpenException)
            {
                return 73;
            }
        }
        int result = 1;
        var dispatcher = Dispatcher.CurrentDispatcher;
        dispatcher.BeginInvoke(async () =>
        {
            try { result = await VerifyAsync(args); }
            catch (Exception exception) { Console.Error.WriteLine(exception); }
            finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
        });
        // Pump only the dispatcher. Application.Run would start the product's real login workflow.
        Dispatcher.Run();
        return result;
    }

    private static async Task<int> VerifyAsync(string[] args)
    {
        if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--session-only") { Console.Error.WriteLine("Specify an output directory for verification evidence."); return 2; }
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        string temporary = Path.Combine(Path.GetTempPath(), "SQLitePass-ui-verification-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        AppContext.SetData("SQLitePass.SettingsDirectory", Path.Combine(temporary, "settings"));
        AppContext.SetData("SQLitePass.LogDirectory", Path.Combine(temporary, "logs"));
        var results = new List<object>(); var contrastResults = new List<object>();
        try
        {
            var app = new App(); app.InitializeComponent(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            WindowPresentationService.Register();
            var customFieldCopy = new CustomFieldCopyDialog([new EntryCustomFieldName("Recovery code", IsProtected: true)]);
            try
            {
                ListBox customFieldList = customFieldCopy.FieldList;
                Button customFieldAccept = customFieldCopy.AcceptButton;
                if (customFieldAccept.IsEnabled ||
                    customFieldList.Items.Count != 1 || !customFieldList.Items[0]!.ToString()!.Contains("Recovery code", StringComparison.Ordinal))
                    throw new InvalidDataException("The WPF custom-field copy dialog did not show only the available field name.");
                customFieldList.SelectedIndex = 0;
                if (!customFieldAccept.IsEnabled) throw new InvalidDataException("The WPF custom-field copy action did not require a selected field.");
                if (!customFieldCopy.TryAcceptSelection()) throw new InvalidDataException("The WPF custom-field picker did not accept a selected field.");
                if (customFieldCopy.ResultKey != "Recovery code") throw new InvalidDataException("The WPF custom-field picker did not return the selected key.");
            }
            finally { customFieldCopy.Close(); }
            File.WriteAllText(Path.Combine(output, "session-lock-results.json"), JsonSerializer.Serialize(await SessionVerification.VerifyAsync(temporary), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "multi-vault-results.json"), JsonSerializer.Serialize(await MultiVaultVerification.VerifyAsync(temporary), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "editor-results.json"), JsonSerializer.Serialize(await EditingVerification.VerifyAsync(), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "generator-results.json"), JsonSerializer.Serialize(await GeneratorVerification.VerifyAsync(), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "browser-fill-results.json"), JsonSerializer.Serialize(BrowserFillVerification.Verify(), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "trigger-rules-results.json"), JsonSerializer.Serialize(await TriggerRulesVerification.VerifyAsync(temporary), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "wpf-login-lease-results.json"),
                JsonSerializer.Serialize(await WpfLoginLeaseVerification.VerifyAsync(temporary), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "browser-pipe-lifecycle-results.json"),
                JsonSerializer.Serialize(await BrowserPipeLifecycleVerification.VerifyAsync(temporary), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "browser-lock-results.json"),
                JsonSerializer.Serialize(await BrowserLockVerification.VerifyAsync(temporary), new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "url-override-results.json"),
                JsonSerializer.Serialize(await UrlOverrideConfirmationVerification.VerifyAsync(), new JsonSerializerOptions { WriteIndented = true }));
            if (args.Length == 2) return 0;
            if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
                File.WriteAllText(Path.Combine(output, "native-clipboard-results.json"), JsonSerializer.Serialize(await ClipboardVerification.VerifyAsync(), new JsonSerializerOptions { WriteIndented = true }));
            using var master = new MasterKey("synthetic-ui-verification-only"); byte[] salt = RandomNumberGenerator.GetBytes(16);
            using var crypto = CryptoEngine.FromMasterKey(master, salt, 1, 8192, 1);
            var metadata = new VaultMetadata { SaltBase64 = Convert.ToBase64String(salt), VerificationCanary = crypto.GenerateCanaryToken(), KdfIterations = 1, KdfMemoryKb = 8192, KdfParallelism = 1 };
            var root = new PwGroup { Name = "Synthetic vault", IsRoot = true };
            using var storage = await SqliteStorageProvider.CreateVaultAsync(Path.Combine(temporary, "synthetic.kpd"), metadata, crypto, [root], [], false);
            var seed = Enumerable.Range(0, 230).Select(index =>
            {
                var item = new PwEntry
                {
                    GroupId = root.Id, Title = $"{index:D3} Mail account — synthetic long title for layout verification",
                    UserName = "synthetic.user@example.invalid", Password = "synthetic-only", Url = "https://example.invalid/login",
                    Notes = "Synthetic notes for layout verification. " + new string('x', 1024)
                };
                if (index == 0) item.CustomFields.Add(new PwCustomField
                { Key = "Recovery code", Value = "Synthetic-recovery-code", IsProtected = true });
                return item;
            }).ToList();
            await storage.SaveEntriesBatchAsync(seed, crypto);
            foreach (var item in seed) item.ClearSecrets();
            var page = await storage.LoadEntryPageAsync(crypto, new EntryPageQuery());
            var originalRecent = AppSettingsManager.Load();
            try
            {
                AppSettingsManager.Update(settings =>
                {
                    settings.RecentVaults = ["synthetic-first.kpd", "synthetic-second.kpd"];
                    settings.LastOpenedVaultPath = "synthetic-first.kpd";
                });
                var switchLogin = new LoginWindow("synthetic-first.kpd");
                try
                {
                    if (switchLogin.FindName("CmbRecentVaults") is not ComboBox recentPaths ||
                        recentPaths.Text != "synthetic-second.kpd")
                        throw new InvalidDataException("The WPF switch login did not select the alternative vault.");
                    if (switchLogin.FindName("BtnOpenWebDavVault") is not Button)
                        throw new InvalidDataException("The WPF login does not expose authenticated WebDAV vault opening.");
                }
                finally { switchLogin.Close(); }
            }
            finally
            {
                AppSettingsManager.Update(settings =>
                {
                    settings.RecentVaults = originalRecent.RecentVaults;
                    settings.LastOpenedVaultPath = originalRecent.LastOpenedVaultPath;
                });
            }
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            foreach (string language in TranslationCatalog.Languages)
            foreach (string theme in new[] { "light", "dark", "high-contrast-simulated" })
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                bool dark = theme != "light";
                LocalizationManager.ApplyLanguage(language); ThemeManager.ApplyTheme(dark, false);
                if (theme == "high-contrast-simulated") ThemeManager.ApplyHighContrast(Brushes.Black, Brushes.White, Brushes.Yellow, Brushes.Black);
                if (language == "en" && scale == 1.0) VerifyContrast(theme, contrastResults);
                using var importCancellation = new CancellationTokenSource();
                using var exportCancellation = new CancellationTokenSource();
                var entry = new PwEntry { GroupId = root.Id, Title = "Synthetic entry", UserName = "synthetic user", Password = "synthetic", OverrideUrl = "https://alternate.invalid/{URL:HOST}", Notes = "Synthetic notes for layout verification", AutoTypeDataTransferObfuscation = 1, AutoTypeUseKeePassModifiers = true, AutoTypeUseKeePassEnterAlias = true };
                var export = new OperationProgressDialog(exportCancellation, exporting: true);
                var populated = new MainWindow(storage, crypto, page.Metadata, enableDesktopIntegration: false);
                if (theme == "light" && scale == 1.0)
                {
                    foreach (var (name, key) in new (string, string)[]
                    {
                        ("TxtSearch", "SearchPlaceholder"), ("TxtTagFilter", "TagFilterLabel"),
                        ("CmbExpiryFilter", "ExpiryFilterLabel"), ("DgEntries", "EntriesList"), ("TvGroups", "FoldersAndGroups")
                    })
                    {
                        var control = (DependencyObject)populated.FindName(name);
                        if (System.Windows.Automation.AutomationProperties.GetName(control) != TranslationCatalog.GetText(language, key))
                            throw new InvalidDataException($"WPF accessible name {name} is incorrect for {language}.");
                    }
                }
                populated.ApplyVerificationPage(page with { Groups = page.Groups.Select(group => group.DeepClone()).ToList(), Entries = page.Entries.Select(item => item.CreateOverview()).ToList() });
                populated.DgEntries.SelectedIndex = 0;
                if (language == "en" && theme == "light" && scale == 1.0)
                {
                    string? copiedCustomField = null;
                    await populated.CopyCustomFieldAsync(fields => fields.Any(field =>
                        field.Key == "Recovery code" && field.IsProtected) ? "Recovery code" : null,
                        value => copiedCustomField = value);
                    if (copiedCustomField != "Synthetic-recovery-code")
                        throw new InvalidDataException("The WPF custom-field clipboard action did not copy only the explicitly selected synthetic value.");
                    copiedCustomField = string.Empty;
                }
                if (populated.FindName("MenuSwitchVault") is not MenuItem switchVault ||
                    switchVault.Header?.ToString() != LocalizationManager.GetString("MenuSwitchVault"))
                    throw new InvalidDataException("The WPF workspace is missing the localized switch-vault action.");
                var dirty = new EntryEditDialog(entry); dirty.TxtTitle.Text = "Changed synthetic title";
                if (dirty.FindName("TxtOverrideUrl") is not TextBox overrideUrl || overrideUrl.Text != entry.OverrideUrl)
                    throw new InvalidDataException("The WPF entry editor did not load the URL override.");
                if (dirty.FindName("ChkTwoChannelAutoType") is not CheckBox twoChannelAutoType ||
                    twoChannelAutoType.IsChecked != true || twoChannelAutoType.Content?.ToString() != LocalizationManager.GetString("TwoChannelAutoType"))
                    throw new InvalidDataException("The WPF Auto-Type editor did not load the two-channel setting.");
                if (dirty.FindName("ChkUseKeePassModifiers") is not CheckBox modifiers ||
                    modifiers.IsChecked != true || modifiers.Content?.ToString() != LocalizationManager.GetString("UseKeePassModifiers"))
                    throw new InvalidDataException("The WPF Auto-Type editor did not load the KeePass modifier setting.");
                if (dirty.FindName("ChkUseKeePassEnterAlias") is not CheckBox alias ||
                    alias.IsChecked != true || alias.Content?.ToString() != LocalizationManager.GetString("UseKeePassEnterAlias"))
                    throw new InvalidDataException("The WPF Auto-Type editor did not load the KeePass Enter alias setting.");
                var historySource = entry.DeepClone(); historySource.History.Add(historySource.CreateHistorySnapshot());
                var historyEditor = new EntryEditDialog(historySource);
                if (historyEditor.FindName("BtnDeleteHistoryItem") is not Button deleteHistoryItem ||
                    deleteHistoryItem.Content?.ToString() != LocalizationManager.GetString("DeleteHistoryItem"))
                    throw new InvalidDataException("The selected-history delete action is missing from the WPF editor.");
                var invalid = new EntryEditDialog(entry); invalid.TxtTitle.Clear();
                var invalidAutoType = new EntryEditDialog(entry); invalidAutoType.EntryTabs.SelectedIndex = 2;
                invalidAutoType.TxtAutoTypeSeq.Text = "{UNSUPPORTED}";
                if (await invalidAutoType.PrepareFormForSaveAsync()) throw new InvalidDataException("Invalid Auto-Type render setup was accepted.");
                var protectedSource = entry.DeepClone(); protectedSource.CustomFields.Add(new PwCustomField { Key = "PIN", Value = "synthetic token", IsProtected = true });
                var fields = new EntryEditDialog(protectedSource); fields.EntryTabs.SelectedIndex = 1; protectedSource.ClearSecrets();
                var attachmentSource = entry.DeepClone();
                var attachment = new PwAttachment { FileName = "Synthetic attachment with a longer descriptive filename.bin", Data = new byte[1024] };
                attachmentSource.Attachments.Add(attachment);
                var attachments = new EntryEditDialog(attachmentSource);
                attachments.EntryTabs.SelectedIndex = 3;
                attachmentSource.ClearSecrets();
                PwAttachment editorAttachment = attachments.ResultEntry.Attachments.Single();
                attachments.LstAttachments.SelectedItem = editorAttachment;
                if (attachments.FindName("ChkAttachmentProtected") is not CheckBox attachmentProtection)
                    throw new InvalidDataException("The WPF attachment editor is missing its protection control.");
                if (!attachmentProtection.IsEnabled || attachmentProtection.IsChecked != false)
                    throw new InvalidDataException("The WPF attachment protection control did not reflect the selected attachment.");
                if (attachments.FindName("TxtAttachmentProtectionHint") is not TextBlock attachmentHint || string.IsNullOrWhiteSpace(attachmentHint.Text))
                    throw new InvalidDataException("The WPF attachment editor is missing its protection limitation.");
                attachmentProtection.IsChecked = true;
                if (!editorAttachment.IsProtected)
                    throw new InvalidDataException("The WPF attachment protection control did not update its KeePass marker.");
                var defaultsRoot = root.DeepClone();
                defaultsRoot.DefaultAutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}";
                defaultsRoot.EnableAutoType = false;
                defaultsRoot.EnableSearching = true;
                var vaultDefaults = new VaultDefaultsDialog("synthetic.user@example.invalid", defaultsRoot,
                    description: "Synthetic database description for layout verification",
                    masterKeyChangeRec: 30, masterKeyChangeForce: 90, masterKeyChangeForceOnce: true,
                    maintenanceHistoryDays: 42, databaseColor: "#123456",
                    memoryProtection: PwStandardFieldProtection.Title | PwStandardFieldProtection.Password);
                if (vaultDefaults.FindName("TxtDefaultUserName") is not TextBox defaultUserName || defaultUserName.Text != "synthetic.user@example.invalid" ||
                    vaultDefaults.FindName("TxtDatabaseDescription") is not TextBox databaseDescription || databaseDescription.Text != "Synthetic database description for layout verification" ||
                    vaultDefaults.FindName("TxtDefaultAutoTypeSequence") is not TextBox defaultAutoTypeSequence || defaultAutoTypeSequence.Text != defaultsRoot.DefaultAutoTypeSequence ||
                    vaultDefaults.FindName("CmbAutoTypeRule") is not ComboBox autoTypeRule || autoTypeRule.SelectedIndex != 2 ||
                    vaultDefaults.FindName("CmbSearchRule") is not ComboBox searchRule || searchRule.SelectedIndex != 1 ||
                    vaultDefaults.FindName("TxtHistoryMaxItems") is not TextBox historyMaxItems || historyMaxItems.Text != "10" ||
                    vaultDefaults.FindName("TxtHistoryMaxSizeMiB") is not TextBox historyMaxSize || historyMaxSize.Text != "6" ||
                    vaultDefaults.FindName("TxtMasterKeyChangeRec") is not TextBox masterKeyChangeRec || masterKeyChangeRec.Text != "30" ||
                    vaultDefaults.FindName("TxtMasterKeyChangeForce") is not TextBox masterKeyChangeForce || masterKeyChangeForce.Text != "90" ||
                    vaultDefaults.FindName("ChkMasterKeyChangeForceOnce") is not CheckBox masterKeyChangeForceOnce || masterKeyChangeForceOnce.IsChecked != true)
                    throw new InvalidDataException("Vault-default controls do not reflect the synthetic root settings.");
                if (vaultDefaults.FindName("TxtMaintenanceHistoryDays") is not TextBox maintenanceDays || maintenanceDays.Text != "42")
                    throw new InvalidDataException("Vault defaults are missing the configured KeePass maintenance age.");
                if (vaultDefaults.FindName("TxtDatabaseColor") is not TextBox databaseColor || databaseColor.Text != "#123456")
                    throw new InvalidDataException("Vault defaults are missing the configured KeePass database color.");
                if (vaultDefaults.FindName("ChkProtectTitle") is not CheckBox protectTitle || protectTitle.IsChecked != true ||
                    vaultDefaults.FindName("ChkProtectUserName") is not CheckBox protectUserName || protectUserName.IsChecked != false ||
                    vaultDefaults.FindName("ChkProtectPassword") is not CheckBox protectPassword || protectPassword.IsChecked != true ||
                    vaultDefaults.FindName("ChkProtectUrl") is not CheckBox protectUrl || protectUrl.IsChecked != false ||
                    vaultDefaults.FindName("ChkProtectNotes") is not CheckBox protectNotes || protectNotes.IsChecked != false)
                    throw new InvalidDataException("Vault defaults are missing one or more KeePass field-protection values.");
                if (vaultDefaults.FindName("TxtKeePassMemoryProtectionExplanation") is not TextBlock protectionExplanation ||
                    string.IsNullOrWhiteSpace(protectionExplanation.Text))
                    throw new InvalidDataException("Vault defaults are missing the memory-protection limitation.");
                var changeMaster = new ChangeMasterPasswordDialog(crypto, page.Metadata);
                if (changeMaster.FindName("BtnKdfSettings") is not Button configureKdf ||
                    configureKdf.Content?.ToString() != LocalizationManager.GetString("ConfigureKdf") ||
                    changeMaster.FindName("TxtKdfStatus") is not TextBlock currentKdfStatus ||
                    string.IsNullOrWhiteSpace(currentKdfStatus.Text))
                    throw new InvalidDataException("Credential rotation is missing its KDF settings action or current-parameter summary.");
                var existingKdf = new KdfSettingsDialog(master, new SQLitePass.Core.Crypto.KdfParameters(4, 32 * 1024, 3), existingVault: true);
                var customIconMaintenance = new CustomIconMaintenanceDialog(new CustomIconMaintenanceReport([
                    new(Guid.NewGuid(), "Synthetic unused icon", null, 0),
                    new(Guid.NewGuid(), "Synthetic referenced icon", null, 1)]));
                var groupBatchEdit = new GroupBatchEditDialog([
                    new GroupBatchChoice(new PwGroup { Name = "Synthetic group" }, "Synthetic vault / Synthetic group")], []);
                var autoTypeAssociations = new AutoTypeAssociationsDialog([
                    new AutoTypeWindowAssociation { Window = "Synthetic login*", Sequence = "{USERNAME}{ENTER}" }],
                    values => AutoTypeService.ValidateWindowAssociations(entry, values));
                var webDavTransfer = new WebDavVaultTransferWindow(key => LocalizationManager.GetString(key));
                var webDavControls = LogicalDescendants(webDavTransfer).OfType<FrameworkElement>()
                    .Where(control => !string.IsNullOrEmpty(control.Name)).ToDictionary(control => control.Name);
                if (webDavControls.GetValueOrDefault("WebDavResourceUrl") is not TextBox webDavUrl ||
                    webDavControls.GetValueOrDefault("WebDavUsername") is not TextBox webDavUser ||
                    webDavControls.GetValueOrDefault("WebDavPassword") is not PasswordBox webDavPassword ||
                    webDavControls.GetValueOrDefault("WebDavUploadCurrent") is not Button webDavUpload ||
                    webDavControls.GetValueOrDefault("WebDavTransferValidation") is not TextBlock webDavValidation)
                    throw new InvalidDataException("The WPF WebDAV dialog is missing its HTTPS or credential controls.");
                webDavUrl.Text = "https://user:secret@dav.invalid/vault.kpd";
                webDavUser.Text = "synthetic-user";
                webDavPassword.Password = "synthetic-webdav-dialog-password";
                webDavUpload.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (webDavValidation.Visibility != Visibility.Visible || webDavTransfer.TryPrepareRequest(WebDavTransferAction.UploadCurrentVault))
                    throw new InvalidDataException("The WPF WebDAV dialog accepted an URL that exposed credentials.");
                webDavUrl.Text = "https://dav.invalid/vault.kpd";
                if (!webDavTransfer.TryPrepareRequest(WebDavTransferAction.UploadCurrentVault) ||
                    webDavPassword.Password.Length != 0 || webDavTransfer.Request is not { } webDavRequest ||
                    webDavRequest.Password != "synthetic-webdav-dialog-password" ||
                    webDavRequest.Action != WebDavTransferAction.UploadCurrentVault)
                    throw new InvalidDataException("The WPF WebDAV dialog did not clear its password control or prepare the upload request.");
                webDavTransfer.TakeRequest();
                var recentVaults = new RecentVaultsDialog(["synthetic-first.kpd", "synthetic-second.kpd"]);
                var recentControls = LogicalDescendants(recentVaults).OfType<FrameworkElement>()
                    .Where(control => !string.IsNullOrEmpty(control.Name)).ToDictionary(control => control.Name);
                if (recentControls["Paths"] is not ListBox recentList || recentList.Items.Count != 2 ||
                    recentControls["Remove"] is not Button recentRemove || recentRemove.IsEnabled ||
                    recentControls["Save"] is not Button recentSave || recentSave.IsEnabled ||
                    recentControls["Clear"] is not Button recentClear ||
                    recentControls["ConfirmClear"] is not Button confirmClear)
                    throw new InvalidDataException("The recent-vault dialog is missing its initial safety controls.");
                var recentProbe = new RecentVaultsDialog(["synthetic-first.kpd", "synthetic-second.kpd"]);
                var probeControls = LogicalDescendants(recentProbe).OfType<FrameworkElement>()
                    .Where(control => !string.IsNullOrEmpty(control.Name)).ToDictionary(control => control.Name);
                ((ListBox)probeControls["Paths"]).SelectedIndex = 0;
                ((Button)probeControls["Remove"]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((Button)probeControls["Clear"]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((Button)probeControls["ConfirmClear"]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (((ListBox)probeControls["Paths"]).Items.Count != 0 || !((Button)probeControls["Save"]).IsEnabled || recentProbe.Changes != null)
                    throw new InvalidDataException("The recent-vault dialog did not stage its changes.");
                recentProbe.Close();
                var browserFillCandidate = new BrowserEntryCandidate(Guid.NewGuid(), 3, "Synthetic browser-fill entry", "synthetic-browser-user", "General");
                Window[] windows = [new LoginWindow(), new EntryEditDialog(entry), dirty, historyEditor, invalid, invalidAutoType, fields, attachments,
                    new AdvancedSearchDialog("", new EntrySearchOptions()), new SettingsDialog(), changeMaster, new PasswordGeneratorDialog(),
                    new BatchEntryEditDialog(2), new GroupEditDialog("Synthetic group", groupNotes: "Synthetic group notes for layout verification"),
                    vaultDefaults, new HistoryMaintenanceDialog(42), customIconMaintenance, groupBatchEdit, autoTypeAssociations, webDavTransfer,
                    existingKdf, new RestoreEntryDialog(new Dictionary<Guid, string> { [root.Id] = "Synthetic vault / A long destination folder for layout verification" }, root.Id),
                    new CustomFieldDialog(), new AutoTypeConfirmDialog("Synthetic entry", "Synthetic destination", "Synthetic application"),
                    new BrowserFillEntryDialog("https://example.invalid", [browserFillCandidate]),
                    new BrowserFillConfirmDialog("https://example.invalid", browserFillCandidate),
                    new OperationProgressDialog(importCancellation), export, new MainWindow(storage, crypto, page.Metadata, enableDesktopIntegration: false),
                    populated, recentVaults];
                GroupEditDialog groupEditor = windows.OfType<GroupEditDialog>().Single();
                var advancedSearch = windows.OfType<AdvancedSearchDialog>().Single();
                string[] requiredSearchFields = [
                    LocalizationManager.GetString("AdvancedSearchIcons"), LocalizationManager.GetString("AdvancedSearchColors"),
                    LocalizationManager.GetString("AdvancedSearchDates"), LocalizationManager.GetString("AdvancedSearchOverrideUrl"),
                    LocalizationManager.GetString("AdvancedSearchEntryCustomData"), LocalizationManager.GetString("AdvancedSearchGroupCustomData"),
                    LocalizationManager.GetString("AdvancedSearchGroupSettings")];
                var visibleSearchFields = LogicalDescendants(advancedSearch).OfType<CheckBox>()
                    .Select(checkBox => checkBox.Content?.ToString() ?? string.Empty).ToHashSet(StringComparer.Ordinal);
                if (requiredSearchFields.Any(field => !visibleSearchFields.Contains(field)))
                    throw new InvalidDataException("The WPF advanced search dialog is missing one or more bounded XPath field controls.");
                var settingsDialog = windows.OfType<SettingsDialog>().Single();
                if (settingsDialog.FindName("TxtUrlOverrides") is not TextBox urlOverrides ||
                    urlOverrides.MaxLength != UrlSchemeOverrides.MaximumSettingsLength)
                    throw new InvalidDataException("The settings dialog is missing the URL scheme override editor.");
                if (groupEditor.FindName("TxtGroupNotes") is not TextBox groupNotes ||
                    groupNotes.Text != "Synthetic group notes for layout verification" || groupNotes.MaxLength != PwGroup.MaximumNotesLength)
                    throw new InvalidDataException("The group editor is missing its bounded notes field.");
                var historyMaintenance = windows.OfType<HistoryMaintenanceDialog>().Single();
                if (historyMaintenance.DaysValue != 42 ||
                    historyMaintenance.FindName("TxtDescription") is not TextBlock historyDescription || string.IsNullOrWhiteSpace(historyDescription.Text) ||
                    historyMaintenance.FindName("TxtWarning") is not TextBlock historyWarning || string.IsNullOrWhiteSpace(historyWarning.Text) ||
                    historyMaintenance.FindName("TxtDays") is not TextBox historyDays ||
                    historyMaintenance.FindName("BtnRun") is not Button historyRun ||
                    historyMaintenance.FindName("TxtValidation") is not TextBlock historyValidation)
                    throw new InvalidDataException("The history maintenance dialog is missing its default value or accessible guidance.");
                historyDays.Text = "-1";
                historyRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (historyValidation.Visibility != Visibility.Visible || string.IsNullOrWhiteSpace(historyValidation.Text))
                    throw new InvalidDataException("The history maintenance dialog accepted a negative age.");
                var customIconDialog = windows.OfType<CustomIconMaintenanceDialog>().Single();
                if (customIconDialog.FindName("IconList") is not ListBox iconList || iconList.Items.Count != 1 ||
                    customIconDialog.FindName("BtnRemove") is not Button iconRemove ||
                    customIconDialog.FindName("BtnPrune") is not Button iconPrune ||
                    customIconDialog.FindName("TxtDays") is not TextBox iconDays ||
                    customIconDialog.FindName("TxtWarning") is not TextBlock iconWarning || string.IsNullOrWhiteSpace(iconWarning.Text))
                    throw new InvalidDataException("The custom-icon maintenance dialog did not keep only unused icons or expose its safety controls.");
                iconDays.Text = "0";
                iconPrune.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (customIconDialog.FindName("TxtValidation") is not TextBlock iconValidation ||
                    iconValidation.Visibility != Visibility.Visible || string.IsNullOrWhiteSpace(iconValidation.Text))
                    throw new InvalidDataException("The custom-icon maintenance dialog accepted an age below its supported range.");
                var groupBatchDialog = windows.OfType<GroupBatchEditDialog>().Single();
                if (groupBatchDialog.FindName("GroupList") is not ListBox groupList || groupList.Items.Count != 1 ||
                    groupBatchDialog.FindName("ChkIconIndex") is not CheckBox iconIndexApply ||
                    groupBatchDialog.FindName("TxtIconIndex") is not TextBox iconIndex ||
                    groupBatchDialog.FindName("BtnApply") is not Button groupApply)
                    throw new InvalidDataException("The group batch editor is missing its selection or icon controls.");
                ((CheckBox)groupList.Items[0]).IsChecked = true;
                iconIndexApply.IsChecked = true;
                iconIndex.Text = "68";
                groupApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (groupBatchDialog.Options?.IconIndex != 68 || !groupBatchDialog.Options.ApplyIconIndex)
                    throw new InvalidDataException("The group batch editor did not return the selected standard icon operation.");
                var kdfSettings = windows.OfType<KdfSettingsDialog>().Single();
                if (kdfSettings.Parameters != new SQLitePass.Core.Crypto.KdfParameters() ||
                    kdfSettings.FindName("TxtDescription") is not TextBlock kdfDescription ||
                    kdfDescription.Text != LocalizationManager.GetString("KdfExistingVaultDescription") ||
                    kdfSettings.FindName("TxtIterations") is not TextBox kdfIterations || kdfIterations.Text != "4" ||
                    kdfSettings.FindName("TxtMemoryMiB") is not TextBox kdfMemory || kdfMemory.Text != "32" ||
                    kdfSettings.FindName("TxtParallelism") is not TextBox kdfParallelism || kdfParallelism.Text != "3" ||
                    kdfSettings.FindName("BtnApply") is not Button kdfApply ||
                    kdfSettings.FindName("TxtValidation") is not TextBlock kdfValidation)
                    throw new InvalidDataException("The existing-vault KDF dialog did not load the current Argon2id parameters and guidance.");
                kdfIterations.Text = "0";
                kdfApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (kdfValidation.Visibility != Visibility.Visible || string.IsNullOrWhiteSpace(kdfValidation.Text))
                    throw new InvalidDataException("The KDF settings dialog accepted an iteration count below its supported range.");
                foreach (var window in windows)
                {
                    window.ShowInTaskbar = false;
                    var content = (FrameworkElement)window.Content;
                    double width = double.IsFinite(window.Width) ? window.Width - 20 : 500;
                    content.Measure(new Size(width, double.PositiveInfinity));
                    double height = double.IsFinite(window.Height) ? window.Height - 44 : Math.Max(120, content.DesiredSize.Height);
                    content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height)); content.UpdateLayout();
                    if (content.ActualWidth <= 0 || content.ActualHeight <= 0) throw new InvalidDataException("No layout: " + window.GetType().Name);
                    if (ReferenceEquals(window, populated))
                    {
                        var row = populated.DgEntries.ItemContainerGenerator.ContainerFromIndex(0) as DataGridRow
                            ?? throw new InvalidDataException("No populated row was generated.");
                        var surface = row.Template.FindName("RowSurface", row) as Border;
                        if (!row.IsSelected || surface?.Background is not SolidColorBrush background ||
                            background.Color != ((SolidColorBrush)Application.Current.Resources["SelectionBg"]).Color)
                            throw new InvalidDataException("Selected row does not display the selection background: " + theme);
                    }
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                    var drawing = new DrawingVisual();
                    using (var context = drawing.RenderOpen())
                    {
                        context.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
                    }
                    bitmap.Render(drawing);
                    bitmap.Render(content);
                    string variant = ReferenceEquals(window, export) ? "export" : ReferenceEquals(window, populated) ? "paged" :
                        ReferenceEquals(window, dirty) ? "dirty" : ReferenceEquals(window, invalid) ? "invalid" :
                        ReferenceEquals(window, invalidAutoType) ? "invalid-autotype" : ReferenceEquals(window, fields) ? "protected-fields" : ReferenceEquals(window, attachments) ? "attachments" : "default";
                    string name = $"{window.GetType().Name}{(variant == "default" ? "" : "-" + variant)}-{language}-{theme}-{(int)(scale * 100)}";
                    if (scale is 1.0 or 2.0)
                    {
                        using var file = File.Create(Path.Combine(output, name + ".png"));
                        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); encoder.Save(file);
                    }
                    results.Add(new { Window = window.GetType().Name, Variant = variant, Language = language, Theme = theme, Dark = dark, RasterScale = scale, Rendered = true });
                    // No window is shown, activated or sent input. No desktop integration is initialized.
                    try
                    {
                        if (window is MainWindow main) main.Content = null;
                        if (window is EntryEditDialog editor) editor.CancelForLock(); else window.Close();
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidOperationException($"Could not close synthetic verification window {window.GetType().FullName} ({name}).", exception);
                    }
                }
                entry.ClearSecrets();
            }
            foreach (var item in page.Entries) item.ClearSecrets();
            File.WriteAllText(Path.Combine(output, "ui-render-results.json"), JsonSerializer.Serialize(new { SyntheticOnly = true, WindowsShown = false, SendInputUsed = false, SettingsIsolated = true, NativeDpiValidated = false, NativeAssistiveTechnologyValidated = false, NativeHighContrastValidated = false, HighContrastPaletteSimulated = true, PagedMainWindowIncluded = true, Cases = results.Count, Results = results }, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(output, "theme-contrast-results.json"), JsonSerializer.Serialize(contrastResults, new JsonSerializerOptions { WriteIndented = true }));

            Console.WriteLine($"Rendered {results.Count} in-memory layout cases; hidden WPF lifecycle dialogs were tested and no desktop input was sent.");
            return 0;
        }
        catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
        finally
        {
            string resolved = Path.GetFullPath(temporary);
            if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(resolved).StartsWith("SQLitePass-ui-verification-")) throw new InvalidOperationException("Invalid verification cleanup path.");
            Directory.Delete(resolved, recursive: true);
        }
    }

    private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject parent)
    {
        yield return parent;
        foreach (object child in LogicalTreeHelper.GetChildren(parent))
            if (child is DependencyObject dependency)
                foreach (var descendant in LogicalDescendants(dependency)) yield return descendant;
    }

    private static void VerifyContrast(string theme, List<object> results)
    {
        var resources = Application.Current.Resources;
        double Luminance(Color color)
        {
            static double Linear(byte value) { double channel = value / 255.0; return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4); }
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }
        void Check(string foreground, string background)
        {
            Color text = foreground == "White" ? Colors.White : ((SolidColorBrush)resources[foreground]).Color;
            Color surface = ((SolidColorBrush)resources[background]).Color;
            double a = Luminance(text), b = Luminance(surface), ratio = (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
            results.Add(new { Theme = theme, Foreground = foreground, Background = background, Ratio = ratio });
            if (ratio < 4.5) throw new InvalidDataException($"Text contrast below 4.5: {foreground}/{background} ({theme}) = {ratio:F2}");
        }
        foreach (string text in new[] { "TextPrimary", "TextSecondary", "TextMuted" })
            foreach (string surface in new[] { "AppBg", "CardBg", "SidebarBg", "InputBg", "HoverBg", "ActivePillBg", "HeaderBg", "RowAltBg" }) Check(text, surface);
        foreach (string text in new[] { "LinkColor", "WarningText", "DangerText" })
            foreach (string surface in new[] { "AppBg", "CardBg" }) Check(text, surface);
        Check("SelectionFg", "SelectionBg"); Check("AccentForeground", "AccentColor"); Check("AccentForeground", "AccentHover"); Check("BadgeSuccessFg", "BadgeSuccessBg"); Check("ConfirmationForeground", "ConfirmationBg");
    }

}
