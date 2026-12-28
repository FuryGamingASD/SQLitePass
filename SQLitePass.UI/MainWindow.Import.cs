using System.IO;
using System.Windows;
using Microsoft.Win32;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private CancellationTokenSource? _importCancellation;

    private void InitializeKeePassImportProfiles()
    {
        foreach (VaultImportFormat format in KeePassImportProfiles.Formats.Concat(KeePassImportProfiles.FilelessFormats))
        {
            var item = new System.Windows.Controls.MenuItem { Header = KeePassImportProfiles.DisplayName(format) };
            item.Click += async (_, _) => await ImportFileAsync(format);
            MenuImportOtherKeePassFormats.Items.Add(item);
        }
    }

    private async void MenuImportCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.KeePassCsv);
    private async void MenuImportCodeWalletTxt_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.CodeWalletTxt);
    private async void MenuImportPasswordSafeXml_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.PasswordSafeXml);
    private async void MenuImportGenericCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.GenericCsv);
    private async void MenuImportOnePasswordPro_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.OnePasswordProTsv);
    private async void MenuImportKeePassXml_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.KeePassXml);
    private async void MenuImportKeePassXml1_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.KeePassXml1);
    private async void MenuImportBitwardenJson_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.BitwardenJson);
    private async void MenuImportEnpassJson_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.EnpassJson);
    private async void MenuImportMozillaBookmarksJson_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.MozillaBookmarksJson);
    private async void MenuImportFirefoxPasswordExporterCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.FirefoxPasswordExporterCsv);
    private async void MenuImportBrowserCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.BrowserCsv);
    private async void MenuImportLastPassCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.LastPassCsv);
    private async void MenuImportOnePasswordCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.OnePasswordCsv);
    private async void MenuImportDashlaneCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.DashlaneCsv);
    private async void MenuImportKeeperCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.KeeperCsv);
    private async void MenuImportNortonIdentitySafeCsv_Click(object sender, RoutedEventArgs e) => await ImportFileAsync(VaultImportFormat.NortonIdentitySafeCsv);

    private async Task ImportFileAsync(VaultImportFormat format)
    {
        if (_isLocked || _isLocking || _importCancellation != null) return;
        var dialog = new OpenFileDialog
        {
            Title = KeePassImportProfiles.Supports(format) ? KeePassImportProfiles.DisplayName(format) : LocalizationManager.GetString(format switch
            {
                VaultImportFormat.KeePassCsv => "ImportKeePassTitle",
                VaultImportFormat.CodeWalletTxt => "ImportCodeWalletTitle",
                VaultImportFormat.PasswordSafeXml => "ImportPasswordSafeTitle",
                VaultImportFormat.GenericCsv => "GenericCsvTitle",
                VaultImportFormat.OnePasswordProTsv => "OnePasswordProTitle",
                VaultImportFormat.KeePassXml => "ImportKeePassXmlTitle",
                VaultImportFormat.KeePassXml1 => "ImportKeePassXml1Title",
                VaultImportFormat.BitwardenJson => "ImportBitwardenTitle",
                VaultImportFormat.EnpassJson => "ImportEnpassTitle",
                VaultImportFormat.MozillaBookmarksJson => "ImportMozillaBookmarksTitle",
                VaultImportFormat.FirefoxPasswordExporterCsv => "ImportFirefoxPasswordExporterTitle",
                VaultImportFormat.LastPassCsv => "ImportLastPassTitle",
                VaultImportFormat.OnePasswordCsv => "ImportOnePasswordTitle",
                VaultImportFormat.DashlaneCsv => "ImportDashlaneTitle",
                VaultImportFormat.KeeperCsv => "ImportKeeperTitle",
                VaultImportFormat.NortonIdentitySafeCsv => "ImportNortonIdentitySafeTitle",
                _ => "ImportBrowserTitle"
            }),
            Filter = format switch
            {
                VaultImportFormat.BitwardenJson => "JSON (*.json)|*.json",
                VaultImportFormat.EnpassJson => "JSON (*.json)|*.json",
                VaultImportFormat.MozillaBookmarksJson => "JSON (*.json)|*.json",
                VaultImportFormat.FirefoxPasswordExporterCsv => "CSV (*.csv)|*.csv",
                VaultImportFormat.KeePassXml => "XML (*.xml)|*.xml",
                VaultImportFormat.KeePassXml1 => "XML (*.xml)|*.xml",
                VaultImportFormat.CodeWalletTxt => "CodeWallet TXT (*.txt)|*.txt",
                VaultImportFormat.PasswordSafeXml => "Password Safe XML (*.xml)|*.xml",
                _ when KeePassImportProfiles.IsXml(format) => "XML (*.xml)|*.xml",
                _ when KeePassImportProfiles.IsJson(format) => "JSON (*.json)|*.json",
                _ when KeePassImportProfiles.IsText(format) => "TXT (*.txt)|*.txt",
                _ when KeePassImportProfiles.IsHtml(format) => "HTML (*.html;*.htm)|*.html;*.htm",
                _ when KeePassImportProfiles.IsArchive(format) => "1PUX (*.1pux)|*.1pux",
                _ when KeePassImportProfiles.IsNPassword(format) => "nPassword (*.npw)|*.npw",
                _ when KeePassImportProfiles.IsKdb(format) => "KeePass KDB (*.kdb;*.pwd)|*.kdb;*.pwd",
                _ when KeePassImportProfiles.RequiresPassword(format) => "Password Prompter (*.dat)|*.dat",
                _ => "CSV (*.csv)|*.csv"
            }
        };
        if ((!KeePassImportProfiles.IsFileless(format) && dialog.ShowDialog(this) != true) || _isLocked) return;
        GenericCsvSelection? selection = null;
        string? sourcePassword = null, sourceKeyFile = null;
        if (KeePassImportProfiles.RequiresPassword(format))
        {
            var credentials = new ImportSecretDialog(KeePassImportProfiles.DisplayName(format), KeePassImportProfiles.IsKdb(format)) { Owner = this };
            if (credentials.ShowDialog() != true || _isLocked || _isLocking) return;
            sourcePassword = credentials.Password; sourceKeyFile = credentials.KeyFilePath;
        }
        if (format is VaultImportFormat.GenericCsv or VaultImportFormat.OnePasswordProTsv)
        {
            GenericCsvProfile profile = format == VaultImportFormat.OnePasswordProTsv ? GenericCsvProfile.OnePasswordProTsv : GenericCsvProfile.None;
            var configuration = new GenericCsvDialog(dialog.FileName, profile) { Owner = this };
            if (configuration.ShowDialog() != true || _isLocked || _isLocking) return;
            selection = configuration.Result;
            if (selection is null) return;
        }
        int generation = _sessionGeneration;
        var storage = _storage; var crypto = _crypto;
        Guid target = _selectedGroup?.IsRecycleBin == false ? _selectedGroup.Id : _metadata.RootGroupId ?? Guid.Empty;
        using var cancellation = new CancellationTokenSource(); _importCancellation = cancellation;
        OperationProgressDialog? progressWindow = null; List<PwEntry>? imported = null;
        IReadOnlyList<string>? templatesGroupSegments = null;
        IReadOnlyList<VaultImportGroup>? sourceGroups = null;
        IReadOnlyList<VaultImportGroup>? recycleBinGroups = null;
        IReadOnlyList<PwCustomIcon>? sourceCustomIcons = null;
        List<PwEntry>? recycleBinEntries = null;
        KeePassXmlImportMetadata? sourceMetadata = null;
        string rootGroupNotes = string.Empty;
        string rootGroupTags = string.Empty;
        IReadOnlyDictionary<string, string>? rootGroupCustomData = null;
        bool sourceDatabaseSettingsNotApplied = false;
        int unsupportedXml1Fields = 0;
        int unsupportedXml2Fields = 0;
        bool templatesGroupReferenceUnsupported = false;
        bool rootGroupBehaviorNotApplied = false;
        try
        {
            progressWindow = new OperationProgressDialog(cancellation) { Owner = this }; progressWindow.Show();
            if (KeePassImportProfiles.IsFileless(format))
            {
                using var plan = SQLitePass.WindowsImport.AssistedImportWindow.Show(
                    new System.Windows.Interop.WindowInteropHelper(this).Handle, format, target, key => LocalizationManager.GetString(key));
                cancellation.Token.ThrowIfCancellationRequested();
                if (plan == null || _isLocked || generation != _sessionGeneration) return;
                imported = plan.TakeEntries();
                sourceGroups = plan.Groups.Select(group => group.DeepClone()).ToArray();
            }
            else if (selection != null)
                imported = await ImportExportService.ImportGenericCsvAsync(dialog.FileName, selection.Options, selection.Columns, target, cancellation.Token, selection.Fingerprint);
            else if (format is VaultImportFormat.KeePassXml or VaultImportFormat.KeePassXml1 or VaultImportFormat.OnePasswordPux || KeePassImportProfiles.RequiresPassword(format))
            {
                using var plan = await ImportExportService.ImportFromFilePlanAsync(dialog.FileName, format, target, cancellation.Token, sourcePassword, sourceKeyFile);
                sourceDatabaseSettingsNotApplied = plan.SourceDatabaseSettingsNotApplied;
                unsupportedXml1Fields = plan.UnsupportedXml1Fields;
            unsupportedXml2Fields = plan.UnsupportedXml2Fields;
                imported = plan.TakeEntries();
                recycleBinEntries = plan.TakeRecycleBinEntries();
                sourceMetadata = plan.TakeSourceMetadata();
                templatesGroupSegments = plan.TemplatesGroupPath;
                sourceGroups = plan.Groups.Select(group => group.DeepClone()).ToArray();
                recycleBinGroups = plan.RecycleBinGroups.Select(group => group.DeepClone()).ToArray();
                sourceCustomIcons = plan.TakeCustomIcons();
                rootGroupNotes = plan.RootGroupNotes;
                rootGroupTags = plan.RootGroupTags;
                rootGroupCustomData = plan.RootGroupCustomData;
                templatesGroupReferenceUnsupported = plan.TemplatesGroupReferenceUnsupported;
                rootGroupBehaviorNotApplied = plan.RootEnableAutoType.HasValue || plan.RootEnableSearching.HasValue;
            }
            else imported = await ImportExportService.ImportFromFileAsync(dialog.FileName, format, target, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (_isLocked || generation != _sessionGeneration) return;
            if (imported.Count == 0 && (recycleBinEntries?.Count ?? 0) == 0 && templatesGroupSegments == null && sourceGroups is not { Count: > 0 } &&
                recycleBinGroups is not { Count: > 0 } && rootGroupTags.Length == 0 && rootGroupCustomData is not { Count: > 0 })
                throw new UserInputException("ImportNoEntries");
            string note = LocalizationManager.GetString(format switch
            {
                VaultImportFormat.BitwardenJson => "ImportBitwardenNote",
                VaultImportFormat.EnpassJson => "ImportEnpassNote",
                VaultImportFormat.MozillaBookmarksJson => "ImportMozillaBookmarksNote",
                VaultImportFormat.FirefoxPasswordExporterCsv => "ImportFirefoxPasswordExporterNote",
                VaultImportFormat.KeePassXml => "ImportKeePassXmlNote",
                VaultImportFormat.KeePassXml1 => "ImportKeePassXml1Note",
                VaultImportFormat.CodeWalletTxt => "ImportCodeWalletNote",
                VaultImportFormat.PasswordSafeXml => "ImportPasswordSafeNote",
                VaultImportFormat.LastPassCsv => "ImportLastPassNote",
                VaultImportFormat.OnePasswordCsv => "ImportOnePasswordNote",
                VaultImportFormat.DashlaneCsv => "ImportDashlaneNote",
                VaultImportFormat.KeeperCsv => "ImportKeeperNote",
                VaultImportFormat.NortonIdentitySafeCsv => "ImportNortonIdentitySafeNote",
                VaultImportFormat.GenericCsv => "GenericCsvImportNote",
                VaultImportFormat.OnePasswordProTsv => "OnePasswordProImportNote",
                _ when KeePassImportProfiles.Supports(format) => "ImportOtherKeePassFormatsNote",
                _ => "ImportCsvNote"
            });
            if (sourceDatabaseSettingsNotApplied) note += "\n\n" + LocalizationManager.GetString("ImportSourceDatabaseSettingsNotApplied");
            if (unsupportedXml2Fields > 0) note += "\n\n" + LocalizationManager.GetString("ImportXml2UnsupportedFields", unsupportedXml2Fields);
            if (unsupportedXml1Fields > 0) note += "\n\n" + LocalizationManager.GetString("ImportXml1UnsupportedFields", unsupportedXml1Fields);
            if (format == VaultImportFormat.BitwardenJson)
                note += "\n\n" + LocalizationManager.GetString("ImportTypesSummary", imported.Count(entry => entry.SourceItemType == 1), imported.Count(entry => entry.SourceItemType == 2), imported.Count(entry => entry.SourceItemType is not (1 or 2)));
            if (templatesGroupSegments != null) note += "\n\n" + LocalizationManager.GetString("ImportTemplatesNote", string.Join(" / ", templatesGroupSegments));
            if (format == VaultImportFormat.KeePassXml && sourceGroups is { Count: > 0 })
                note += "\n\n" + LocalizationManager.GetString("ImportKeePassXmlGroupsNote", sourceGroups.Count);
            if (sourceMetadata != null && (!string.IsNullOrWhiteSpace(sourceMetadata.DatabaseName) ||
                !string.IsNullOrWhiteSpace(sourceMetadata.Generator) || sourceMetadata.CustomData.Count > 0 ||
                sourceMetadata.DeletedObjects.Count > 0))
                note += "\n\n" + LocalizationManager.GetString("ImportKeePassXmlMetadataNote",
                    string.IsNullOrWhiteSpace(sourceMetadata.DatabaseName) ? "(unnamed)" : sourceMetadata.DatabaseName,
                    string.IsNullOrWhiteSpace(sourceMetadata.Generator) ? "(unknown)" : sourceMetadata.Generator);
            if (templatesGroupReferenceUnsupported) note += "\n\n" + LocalizationManager.GetString("ImportTemplatesUnsupported");
            if (rootGroupBehaviorNotApplied) note += "\n\n" + LocalizationManager.GetString("ImportRootGroupRulesNotApplied");
            if (rootGroupNotes.Length > 0) note += "\n\n" + LocalizationManager.GetString("ImportRootGroupNotesNotApplied");
            if (rootGroupTags.Length > 0) note += "\n\n" + LocalizationManager.GetString("ImportRootGroupTagsNotApplied");
            if (rootGroupCustomData is { Count: > 0 }) note += "\n\n" + LocalizationManager.GetString("ImportRootGroupCustomDataNotApplied");
            if (MessageBox.Show(this, LocalizationManager.GetString("ImportConfirm", imported.Count, note),
                LocalizationManager.GetString("ImportReview"), MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            cancellation.Token.ThrowIfCancellationRequested();
            if (_isLocked || generation != _sessionGeneration) return;
            var progress = new Progress<VaultImportProgress>(value => progressWindow.Report(value));
            VaultImportResult result = await storage.ImportEntriesAsync(imported, target, crypto, cancellation.Token, progress,
                templatesGroupSegments, sourceGroups, sourceCustomIcons: sourceCustomIcons,
                recycleBinEntries: recycleBinEntries, recycleBinGroups: recycleBinGroups);
            int importedCount = result.EntriesImported;
            // After commit, cancellation must not describe a completed import as rolled back.
            if (_isLocked || generation != _sessionGeneration) return;
            await RefreshDataAsync();
            if (_isLocked || generation != _sessionGeneration) return;
            MessageBox.Show(this, LocalizationManager.GetString("ImportSuccess", importedCount, result.GroupsCreated), LocalizationManager.GetString("ImportCompleted"));
            AppLogger.LogInfo("Importazione completata.");
        }
        catch (OperationCanceledException)
        {
            if (!_isLocked && generation == _sessionGeneration) TxtOperationStatus.Text = LocalizationManager.GetString("ImportCancelled");
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Importazione non completata", ex);
            if (!_isLocked && generation == _sessionGeneration) MessageBox.Show(this, SQLitePass.UI.Services.UiErrorMessages.GetText(ex), LocalizationManager.GetString("ImportFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (imported != null) foreach (var entry in imported) entry.ClearSecrets();
            if (recycleBinEntries != null) foreach (var entry in recycleBinEntries) entry.ClearSecrets();
            if (sourceGroups != null) foreach (VaultImportGroup group in sourceGroups) { group.ClearNotes(); group.ClearTags(); }
            if (recycleBinGroups != null) foreach (VaultImportGroup group in recycleBinGroups) { group.ClearNotes(); group.ClearTags(); group.ClearCustomData(); }
            if (sourceCustomIcons != null) foreach (PwCustomIcon icon in sourceCustomIcons) icon.Clear();
            sourceMetadata?.Dispose();
            rootGroupNotes = string.Empty;
            rootGroupTags = string.Empty;
            progressWindow?.Complete();
            if (ReferenceEquals(_importCancellation, cancellation)) _importCancellation = null;
        }
    }
}
