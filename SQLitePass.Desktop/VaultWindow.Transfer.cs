using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private static readonly FilePickerFileType KdbFormat = new("KeePass KDB") { Patterns = ["*.kdb", "*.pwd"] };
    private static readonly FilePickerFileType DatFormat = new("Password Prompter") { Patterns = ["*.dat"] };
    private static readonly FilePickerFileType NpwFormat = new("nPassword") { Patterns = ["*.npw"] };
    private static readonly FilePickerFileType PuxFormat = new("1PUX") { Patterns = ["*.1pux"] };
    private static readonly FilePickerFileType HtmlFormat = new("HTML") { Patterns = ["*.html", "*.htm"] };
    private static readonly FilePickerFileType TextFormat = new("TXT") { Patterns = ["*.txt"] };
    private static readonly FilePickerFileType CsvFormat = new("CSV") { Patterns = ["*.csv"] };
    private static readonly FilePickerFileType CodeWalletTxtFormat = new("CodeWallet TXT") { Patterns = ["*.txt"] };
    private static readonly FilePickerFileType PasswordSafeXmlFormat = new("Password Safe XML") { Patterns = ["*.xml"] };
    private static readonly FilePickerFileType JsonFormat = new("JSON") { Patterns = ["*.json"] };
    private static readonly FilePickerFileType XmlFormat = new("KeePass XML 2.x") { Patterns = ["*.xml"] };
    private static readonly FilePickerFileType Xml1Format = new("KeePass XML 1.x") { Patterns = ["*.xml"] };

    private async void ImportKeePass_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.KeePassCsv, PickImportPathAsync);

    private async void ImportCodeWalletTxt_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.CodeWalletTxt, PickImportPathAsync);

    private async void ImportPasswordSafeXml_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.PasswordSafeXml, PickImportPathAsync);

    private async void ImportGenericCsv_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.GenericCsv, PickImportPathAsync);

    private async void ImportOnePasswordPro_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.OnePasswordProTsv, PickImportPathAsync);

    private async void ImportKeePassXml_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.KeePassXml, PickImportPathAsync);

    private async void ImportKeePassXml1_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.KeePassXml1, PickImportPathAsync);

    private async void ImportBitwarden_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.BitwardenJson, PickImportPathAsync);

    private async void ImportEnpass_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.EnpassJson, PickImportPathAsync);

    private async void ImportMozillaBookmarks_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.MozillaBookmarksJson, PickImportPathAsync);

    private async void ImportFirefoxPasswordExporter_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.FirefoxPasswordExporterCsv, PickImportPathAsync);

    private async void ImportBrowser_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.BrowserCsv, PickImportPathAsync);

    private async void ImportLastPass_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.LastPassCsv, PickImportPathAsync);

    private async void ImportOnePassword_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.OnePasswordCsv, PickImportPathAsync);

    private async void ImportDashlane_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.DashlaneCsv, PickImportPathAsync);

    private async void ImportKeeper_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.KeeperCsv, PickImportPathAsync);

    private async void ImportNortonIdentitySafe_Click(object? sender, RoutedEventArgs e) =>
        await ImportVaultFileAsync(VaultImportFormat.NortonIdentitySafeCsv, PickImportPathAsync);

    internal Task ImportVaultFileAsync(VaultImportFormat format, Func<VaultImportFormat, Task<string?>> chooseSource) => RunOperationAsync(async token =>
    {
        if (_session is not { } session || session.Storage.IsReadOnly) return;
        var folder = SelectedFolder;
        Guid target = (folder is { IsRecycleBin: false } ? folder.Id : RootFolderId)
            ?? throw new VaultConflictException("Choose an existing vault folder for import.");
        string? source = KeePassImportProfiles.IsFileless(format) ? "" : await chooseSource(format);
        token.ThrowIfCancellationRequested();
        if (source == null) return;
        StatusText.Text = Text("ImportReading");
        List<PwEntry> imported;
        IReadOnlyList<string>? templatesGroupSegments = null;
        IReadOnlyList<VaultImportGroup>? sourceGroups = null;
        IReadOnlyList<VaultImportGroup>? recycleBinGroups = null;
        List<PwEntry>? recycleBinEntries = null;
        IReadOnlyList<PwCustomIcon>? sourceCustomIcons = null;
        string rootGroupNotes = string.Empty;
        string rootGroupTags = string.Empty;
        IReadOnlyDictionary<string, string>? rootGroupCustomData = null;
        bool sourceDatabaseSettingsNotApplied = false;
        int unsupportedXml1Fields = 0;
        int unsupportedXml2Fields = 0;
        bool templatesGroupReferenceUnsupported = false;
        bool rootGroupBehaviorNotApplied = false;
        #if WINDOWS
        if (KeePassImportProfiles.IsFileless(format))
        {
            using var plan = SQLitePass.WindowsImport.AssistedImportWindow.Show(
                TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, format, target, key => Text(key));
            token.ThrowIfCancellationRequested();
            if (plan == null) return;
            imported = plan.TakeEntries();
            sourceGroups = plan.Groups.Select(group => group.DeepClone()).ToArray();
        }
        else
#endif
        if (format is VaultImportFormat.GenericCsv or VaultImportFormat.OnePasswordProTsv)
        {
            GenericCsvProfile profile = format == VaultImportFormat.OnePasswordProTsv ? GenericCsvProfile.OnePasswordProTsv : GenericCsvProfile.None;
            var dialog = new GenericCsvDialog(source, key => Text(key), profile);
            ProtectDialog(dialog);
            GenericCsvSelection? selection = await dialog.ShowDialog<GenericCsvSelection?>(this);
            token.ThrowIfCancellationRequested();
            if (selection is null) return;
            imported = await ImportExportService.ImportGenericCsvAsync(source, selection.Options, selection.Columns, target, token, selection.Fingerprint);
        }
        else if (KeePassImportProfiles.RequiresPassword(format))
        {
            var dialog = new KdbxCredentialDialog(KeePassImportProfiles.DisplayName(format), Text("KdbxSourcePassword"),
                Text("KdbxSourceKeyFile"), Text("Browse"), Text("KdbxContinue"), Text("Cancel"), Text("KdbxKeyFileOnlyNote"), allowKeyFile: KeePassImportProfiles.IsKdb(format));
            ProtectDialog(dialog);
            var credentials = await dialog.ShowDialog<KdbxCredentialResult?>(this);
            token.ThrowIfCancellationRequested();
            if (credentials == null) return;
            using var plan = await ImportExportService.ImportFromFilePlanAsync(source, format, target, token, credentials.Password, credentials.KeyFilePath);
            imported = plan.TakeEntries();
            sourceDatabaseSettingsNotApplied = plan.SourceDatabaseSettingsNotApplied;
            sourceGroups = plan.Groups.Select(group => group.DeepClone()).ToArray();
        }
        else if (format is VaultImportFormat.KeePassXml or VaultImportFormat.KeePassXml1 or VaultImportFormat.OnePasswordPux)
        {
            using var plan = await ImportExportService.ImportFromFilePlanAsync(source, format, target, token);
            unsupportedXml1Fields = plan.UnsupportedXml1Fields;
            unsupportedXml2Fields = plan.UnsupportedXml2Fields;
            imported = plan.TakeEntries();
            templatesGroupSegments = plan.TemplatesGroupPath;
            sourceGroups = plan.Groups.Select(group => group.DeepClone()).ToArray();
            recycleBinGroups = plan.RecycleBinGroups.Select(group => group.DeepClone()).ToArray();
            recycleBinEntries = plan.TakeRecycleBinEntries();
            sourceCustomIcons = plan.TakeCustomIcons();
            rootGroupNotes = plan.RootGroupNotes;
            rootGroupTags = plan.RootGroupTags;
            rootGroupCustomData = new Dictionary<string, string>(plan.RootGroupCustomData, StringComparer.Ordinal);
            templatesGroupReferenceUnsupported = plan.TemplatesGroupReferenceUnsupported;
            rootGroupBehaviorNotApplied = plan.RootEnableAutoType.HasValue || plan.RootEnableSearching.HasValue;
        }
        else imported = await ImportExportService.ImportFromFileAsync(source, format, target, token);
        try
        {
            if (imported.Count == 0 && (recycleBinEntries?.Count ?? 0) == 0 && recycleBinGroups is not { Count: > 0 } && templatesGroupSegments == null && sourceGroups is not { Count: > 0 } &&
                rootGroupTags.Length == 0 && rootGroupCustomData is not { Count: > 0 })
            {
                StatusText.Text = Text("ImportNoEntries");
                return;
            }
            string note = Text(format switch
            {
                VaultImportFormat.BitwardenJson => "ImportBitwardenNote",
                VaultImportFormat.EnpassJson => "ImportEnpassNote",
                VaultImportFormat.MozillaBookmarksJson => "ImportMozillaBookmarksNote",
                VaultImportFormat.FirefoxPasswordExporterCsv => "ImportFirefoxPasswordExporterNote",
                VaultImportFormat.KeePassCsv => "ImportKeePassCsvNote",
                VaultImportFormat.GenericCsv => "GenericCsvImportNote",
                VaultImportFormat.OnePasswordProTsv => "OnePasswordProImportNote",
                VaultImportFormat.KeePassXml => "ImportKeePassXmlNote",
                VaultImportFormat.KeePassXml1 => "ImportKeePassXml1Note",
                VaultImportFormat.CodeWalletTxt => "ImportCodeWalletNote",
                VaultImportFormat.LastPassCsv => "ImportLastPassNote",
                VaultImportFormat.OnePasswordCsv => "ImportOnePasswordNote",
                VaultImportFormat.DashlaneCsv => "ImportDashlaneNote",
                VaultImportFormat.KeeperCsv => "ImportKeeperNote",
                VaultImportFormat.NortonIdentitySafeCsv => "ImportNortonIdentitySafeNote",
                _ when KeePassImportProfiles.Supports(format) => "ImportOtherKeePassFormatsNote",
                _ => "ImportBrowserCsvNote"
            });
            if (sourceDatabaseSettingsNotApplied) note += "\n\n" + Text("ImportSourceDatabaseSettingsNotApplied");
            if (unsupportedXml2Fields > 0) note += "\n\n" + Text("ImportXml2UnsupportedFields", unsupportedXml2Fields);
            if (unsupportedXml1Fields > 0) note += "\n\n" + Text("ImportXml1UnsupportedFields", unsupportedXml1Fields);
            if (format == VaultImportFormat.BitwardenJson)
                note += "\n\n" + Text("ImportTypesSummary", imported.Count(entry => entry.SourceItemType == 1),
                    imported.Count(entry => entry.SourceItemType == 2), imported.Count(entry => entry.SourceItemType is not (1 or 2)));
            if (templatesGroupSegments != null) note += "\n\n" + Text("ImportTemplatesNote", string.Join(" / ", templatesGroupSegments));
            if (format == VaultImportFormat.KeePassXml && sourceGroups is { Count: > 0 })
                note += "\n\n" + Text("ImportKeePassXmlGroupsNote", sourceGroups.Count);
            if (templatesGroupReferenceUnsupported) note += "\n\n" + Text("ImportTemplatesUnsupported");
            if (rootGroupBehaviorNotApplied) note += "\n\n" + Text("ImportRootGroupRulesNotApplied");
            if (rootGroupNotes.Length > 0) note += "\n\n" + Text("ImportRootGroupNotesNotApplied");
            if (rootGroupTags.Length > 0) note += "\n\n" + Text("ImportRootGroupTagsNotApplied");
            if (rootGroupCustomData is { Count: > 0 }) note += "\n\n" + Text("ImportRootGroupCustomDataNotApplied");
            if (!await ConfirmAsync(Text("ImportReview"), Text("ImportConfirm", imported.Count, note))) return;
            token.ThrowIfCancellationRequested();

            var progress = new Progress<VaultImportProgress>(value =>
                ReportTransferProgress(token, Text("ImportProgress", value.Completed, value.Total)));
            VaultImportResult result = await session.Storage.ImportEntriesAsync(imported, target, session.Crypto, token, progress,
                templatesGroupSegments, sourceGroups, sourceCustomIcons: sourceCustomIcons,
                recycleBinEntries: recycleBinEntries, recycleBinGroups: recycleBinGroups);
            int importedCount = result.EntriesImported;
            if (!ReferenceEquals(_session, session)) return;
            // The write may already be committed when the UI receives a cancellation.
            if (!token.IsCancellationRequested) await ReloadFolderAsync(session, target, token);
            StatusText.Text = Text("ImportSuccess", importedCount, result.GroupsCreated);
        }
        finally
        {
            foreach (var entry in imported) entry.ClearSecrets();
            if (recycleBinEntries != null) foreach (var entry in recycleBinEntries) entry.ClearSecrets();
            if (recycleBinGroups != null) foreach (VaultImportGroup group in recycleBinGroups) { group.ClearNotes(); group.ClearTags(); group.ClearCustomData(); }
            if (sourceGroups != null) foreach (VaultImportGroup group in sourceGroups) { group.ClearNotes(); group.ClearTags(); }
            if (sourceCustomIcons != null) foreach (PwCustomIcon icon in sourceCustomIcons) icon.Clear();
            rootGroupNotes = string.Empty;
            rootGroupTags = string.Empty;
        }
    }, canCancel: true);

    private async Task<string?> PickImportPathAsync(VaultImportFormat format)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = KeePassImportProfiles.Supports(format) ? KeePassImportProfiles.DisplayName(format) : Text(format switch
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
            FileTypeFilter = [format switch
            {
                VaultImportFormat.BitwardenJson => JsonFormat,
                VaultImportFormat.EnpassJson => JsonFormat,
                VaultImportFormat.MozillaBookmarksJson => JsonFormat,
                VaultImportFormat.FirefoxPasswordExporterCsv => CsvFormat,
                VaultImportFormat.KeePassXml => XmlFormat,
                VaultImportFormat.KeePassXml1 => Xml1Format,
                VaultImportFormat.CodeWalletTxt => CodeWalletTxtFormat,
                VaultImportFormat.PasswordSafeXml => PasswordSafeXmlFormat,
                _ when KeePassImportProfiles.IsXml(format) => XmlFormat,
                _ when KeePassImportProfiles.IsJson(format) => JsonFormat,
                _ when KeePassImportProfiles.IsText(format) => TextFormat,
                _ when KeePassImportProfiles.IsHtml(format) => HtmlFormat,
                _ when KeePassImportProfiles.IsArchive(format) => PuxFormat,
                _ when KeePassImportProfiles.IsNPassword(format) => NpwFormat,
                _ when KeePassImportProfiles.IsKdb(format) => KdbFormat,
                _ when KeePassImportProfiles.RequiresPassword(format) => DatFormat,
                _ => CsvFormat
            }]
        });
        return files.Count == 0 ? null : RequireLocalFile(files[0]);
    }

    private async void ExportKeePass_Click(object? sender, RoutedEventArgs e) => await ExportVaultFileAsync(PickExportPathAsync);

    private async void ExportKeePassXml_Click(object? sender, RoutedEventArgs e) => await ExportKeePassXmlVaultAsync(PickKeePassXmlExportPathAsync);

    private async void ExportKeePassXml1_Click(object? sender, RoutedEventArgs e) => await ExportKeePassXml1VaultAsync(PickKeePassXml1ExportPathAsync);

    internal Task ExportVaultFileAsync(Func<Task<string?>> chooseDestination) => RunOperationAsync(async token =>
    {
        if (_machinePolicy.DisableExport)
        {
            StatusText.Text = Text(_machinePolicy.IsValid ? "MachinePolicyExportDisabled" : "MachinePolicyInvalid");
            return;
        }
        if (_session is not { } session) return;
        if (!await ConfirmAsync(Text("ExportTitle"), Text("ExportWarning"))) return;
        var optionsDialog = new CsvExportOptionsWindow(key => Text(key));
        if (!await ShowOwnedAsync(optionsDialog)) return;
        KeePassCsvExportOptions exportOptions = optionsDialog.Options;
        token.ThrowIfCancellationRequested();
        string? destination = await chooseDestination();
        token.ThrowIfCancellationRequested();
        if (destination == null) return;
        if (!string.Equals(Path.GetExtension(destination), ".csv", StringComparison.OrdinalIgnoreCase))
        {
            StatusText.Text = Text("ExportChooseCsv");
            return;
        }

        StatusText.Text = Text("ExportWriting");
        var progress = new Progress<int>(count => ReportTransferProgress(token, Text("ExportProgress", count)));
        await session.Storage.ExportCsvAsync(destination, session.Crypto, token, progress, exportOptions);
        if (ReferenceEquals(_session, session)) StatusText.Text = Text("ExportCompleted");
    }, canCancel: true);

    internal Task ExportKeePassXmlVaultAsync(Func<Task<string?>> chooseDestination) => RunOperationAsync(async token =>
    {
        if (_machinePolicy.DisableExport)
        {
            StatusText.Text = Text(_machinePolicy.IsValid ? "MachinePolicyExportDisabled" : "MachinePolicyInvalid");
            return;
        }
        if (_session is not { } session) return;
        if (!await ConfirmAsync(Text("KeePassXmlExportTitle"), Text("KeePassXmlExportWarning"))) return;
        token.ThrowIfCancellationRequested();
        string? destination = await chooseDestination();
        token.ThrowIfCancellationRequested();
        if (destination == null) return;
        if (!string.Equals(Path.GetExtension(destination), ".xml", StringComparison.OrdinalIgnoreCase))
        {
            StatusText.Text = Text("KeePassXmlExportChooseFile");
            return;
        }

        StatusText.Text = Text("KeePassXmlExportWriting");
        var progress = new Progress<VaultReadProgress>(value =>
            ReportTransferProgress(token, Text("ExportProgress", value.Completed)));
        await session.Storage.ExportKeePassXmlAsync(destination, session.Crypto, token, progress);
        if (ReferenceEquals(_session, session)) StatusText.Text = Text("KeePassXmlExportCompleted", Path.GetFileName(destination));
    }, canCancel: true);

    internal Task ExportKeePassXml1VaultAsync(Func<Task<string?>> chooseDestination) => RunOperationAsync(async token =>
    {
        if (_machinePolicy.DisableExport)
        {
            StatusText.Text = Text(_machinePolicy.IsValid ? "MachinePolicyExportDisabled" : "MachinePolicyInvalid");
            return;
        }
        if (_session is not { } session) return;
        if (!await ConfirmAsync(Text("KeePassXml1ExportTitle"), Text("KeePassXml1ExportWarning"))) return;
        token.ThrowIfCancellationRequested();
        string? destination = await chooseDestination();
        token.ThrowIfCancellationRequested();
        if (destination == null) return;
        if (!string.Equals(Path.GetExtension(destination), ".xml", StringComparison.OrdinalIgnoreCase))
        {
            StatusText.Text = Text("KeePassXml1ExportChooseFile");
            return;
        }

        StatusText.Text = Text("KeePassXml1ExportWriting");
        var progress = new Progress<VaultReadProgress>(value =>
            ReportTransferProgress(token, Text("ExportProgress", value.Completed)));
        await session.Storage.ExportKeePassXml1Async(destination, session.Crypto, token, progress);
        if (ReferenceEquals(_session, session)) StatusText.Text = Text("KeePassXml1ExportCompleted", Path.GetFileName(destination));
    }, canCancel: true);

    private async Task<string?> PickExportPathAsync()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Text("ExportTitle"), SuggestedFileName = "SQLitePass_Export.csv", DefaultExtension = "csv", FileTypeChoices = [CsvFormat]
        });
        return file == null ? null : RequireLocalFile(file);
    }

    private async Task<string?> PickKeePassXmlExportPathAsync()
    {
        string suggestedName = _session == null ? "SQLitePass_Export.xml" :
            Path.GetFileNameWithoutExtension(_session.Storage.FilePath) + ".xml";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Text("KeePassXmlExportDestination"), SuggestedFileName = suggestedName,
            DefaultExtension = "xml", FileTypeChoices = [XmlFormat]
        });
        return file == null ? null : RequireLocalFile(file);
    }

    private async Task<string?> PickKeePassXml1ExportPathAsync()
    {
        string suggestedName = _session == null ? "SQLitePass_Export_KeePass1.xml" :
            Path.GetFileNameWithoutExtension(_session.Storage.FilePath) + ".keepass1.xml";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Text("KeePassXml1ExportDestination"), SuggestedFileName = suggestedName,
            DefaultExtension = "xml", FileTypeChoices = [Xml1Format]
        });
        return file == null ? null : RequireLocalFile(file);
    }

    private void ReportTransferProgress(CancellationToken token, string status)
    {
        if (_operation?.Token == token && !token.IsCancellationRequested) StatusText.Text = status;
    }
}
