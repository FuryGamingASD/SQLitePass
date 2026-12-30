using System.Windows;
using System.Globalization;
using System.IO;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class VaultDefaultsDialog : Window
{
    private readonly PwGroup _rootGroup;
    private readonly long _initialHistoryMaxSize;
    private readonly string _initialHistoryMaxSizeMiBText;
    public string DatabaseName { get; private set; } = string.Empty;
    public string DefaultUserName { get; private set; } = string.Empty;
    public string DatabaseDescription { get; private set; } = string.Empty;
    public PwGroup? RootDraft { get; private set; }
    public int HistoryMaxItems { get; private set; } = VaultMetadata.DefaultHistoryMaxItems;
    public long HistoryMaxSize { get; private set; } = VaultMetadata.DefaultHistoryMaxSize;
    public int MasterKeyChangeRec { get; private set; } = -1;
    public int MasterKeyChangeForce { get; private set; } = -1;
    public bool MasterKeyChangeForceOnce { get; private set; }
    public int KeePassMaintenanceHistoryDays { get; private set; } = 365;
    public string KeePassDatabaseColor { get; private set; } = string.Empty;
    public PwStandardFieldProtection KeePassMemoryProtection { get; private set; } = PwStandardFieldProtection.Password;

    public VaultDefaultsDialog(string defaultUserName, PwGroup rootGroup,
        int historyMaxItems = VaultMetadata.DefaultHistoryMaxItems,
        long historyMaxSize = VaultMetadata.DefaultHistoryMaxSize,
        string description = "",
        string databaseName = "",
        bool useKeePassHistorySize = false,
        int masterKeyChangeRec = -1,
        int masterKeyChangeForce = -1,
        bool masterKeyChangeForceOnce = false,
        int maintenanceHistoryDays = 365,
        string databaseColor = "",
        PwStandardFieldProtection? memoryProtection = null)
    {
        InitializeComponent();
        TxtKeePassDatabaseSettingsHeading.Text = LocalizationManager.GetString("KeePassDatabaseSettingsTitle");
        TxtMaintenanceHistoryDaysLabel.Text = LocalizationManager.GetString("KeePassMaintenanceHistoryDaysLabel");
        TxtDatabaseColorLabel.Text = LocalizationManager.GetString("KeePassDatabaseColorLabel");
        TxtKeePassMemoryProtectionTitle.Text = LocalizationManager.GetString("KeePassMemoryProtectionTitle");
        ChkProtectTitle.Content = LocalizationManager.GetString("KeePassProtectTitle");
        ChkProtectUserName.Content = LocalizationManager.GetString("KeePassProtectUserName");
        ChkProtectPassword.Content = LocalizationManager.GetString("KeePassProtectPassword");
        ChkProtectUrl.Content = LocalizationManager.GetString("KeePassProtectUrl");
        ChkProtectNotes.Content = LocalizationManager.GetString("KeePassProtectNotes");
        TxtKeePassMemoryProtectionExplanation.Text = LocalizationManager.GetString("KeePassMemoryProtectionExplanation");
        System.Windows.Automation.AutomationProperties.SetName(TxtMaintenanceHistoryDays, TxtMaintenanceHistoryDaysLabel.Text);
        System.Windows.Automation.AutomationProperties.SetName(TxtDatabaseColor, TxtDatabaseColorLabel.Text);
        if (useKeePassHistorySize)
            HistorySizeLabel.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "KeePassHistoryMaxSizeLabel");
        _rootGroup = rootGroup.DeepClone();
        _initialHistoryMaxSize = historyMaxSize;
        _initialHistoryMaxSizeMiBText = FormatMiB(historyMaxSize >= 0 ? historyMaxSize : VaultMetadata.DefaultHistoryMaxSize);
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
        TxtDatabaseName.Text = databaseName;
        TxtDefaultUserName.Text = defaultUserName;
        TxtDefaultUserName.SelectAll();
        TxtDatabaseDescription.Text = description;
        TxtHistoryMaxItems.Text = Math.Max(0, historyMaxItems).ToString(CultureInfo.InvariantCulture);
        ChkUnlimitedHistoryItems.IsChecked = historyMaxItems < 0;
        TxtHistoryMaxSizeMiB.Text = _initialHistoryMaxSizeMiBText;
        ChkUnlimitedHistorySize.IsChecked = historyMaxSize < 0;
        TxtMasterKeyChangeRec.Text = masterKeyChangeRec.ToString(CultureInfo.InvariantCulture);
        TxtMasterKeyChangeForce.Text = masterKeyChangeForce.ToString(CultureInfo.InvariantCulture);
        ChkMasterKeyChangeForceOnce.IsChecked = masterKeyChangeForceOnce;
        TxtMaintenanceHistoryDays.Text = maintenanceHistoryDays.ToString(CultureInfo.InvariantCulture);
        TxtDatabaseColor.Text = databaseColor;
        PwStandardFieldProtection initialProtection = memoryProtection ?? PwStandardFieldProtection.Password;
        ChkProtectTitle.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Title);
        ChkProtectUserName.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.UserName);
        ChkProtectPassword.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Password);
        ChkProtectUrl.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Url);
        ChkProtectNotes.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Notes);
        UpdateRetentionControls();
        TxtDefaultAutoTypeSequence.Text = rootGroup.DefaultAutoTypeSequence ?? string.Empty;
        string[] ruleOptions = [LocalizationManager.GetString("GroupRuleInherit"),
            LocalizationManager.GetString("GroupRuleEnabled"), LocalizationManager.GetString("GroupRuleDisabled")];
        CmbAutoTypeRule.ItemsSource = ruleOptions;
        CmbSearchRule.ItemsSource = ruleOptions;
        CmbAutoTypeRule.SelectedIndex = RuleIndex(rootGroup.EnableAutoType);
        CmbSearchRule.SelectedIndex = RuleIndex(rootGroup.EnableSearching);
        Closed += (_, _) =>
        {
            TxtDefaultUserName.Clear();
            TxtDatabaseName.Clear();
            TxtDatabaseDescription.Clear();
            TxtDefaultAutoTypeSequence.Clear();
            TxtHistoryMaxItems.Clear();
            TxtHistoryMaxSizeMiB.Clear();
            TxtMasterKeyChangeRec.Clear();
            TxtMasterKeyChangeForce.Clear();
            TxtMaintenanceHistoryDays.Clear();
            TxtDatabaseColor.Clear();
            ChkMasterKeyChangeForceOnce.IsChecked = false;
            ChkProtectTitle.IsChecked = false;
            ChkProtectUserName.IsChecked = false;
            ChkProtectPassword.IsChecked = false;
            ChkProtectUrl.IsChecked = false;
            ChkProtectNotes.IsChecked = false;
            CmbAutoTypeRule.ItemsSource = null;
            CmbSearchRule.ItemsSource = null;
        };
    }

    private PwGroup CreateRootDraft()
    {
        var root = _rootGroup.DeepClone();
        root.DefaultAutoTypeSequence = string.IsNullOrWhiteSpace(TxtDefaultAutoTypeSequence.Text)
            ? null : TxtDefaultAutoTypeSequence.Text;
        root.EnableAutoType = RuleValue(CmbAutoTypeRule.SelectedIndex);
        root.EnableSearching = RuleValue(CmbSearchRule.SelectedIndex);
        return root;
    }

    private static int RuleIndex(bool? value) => value.HasValue ? value.Value ? 1 : 2 : 0;
    private static bool? RuleValue(int index) => index switch { 1 => true, 2 => false, _ => null };

    private static string FormatMiB(long bytes) => ((decimal)bytes / (1024m * 1024m))
        .ToString("0.####################", CultureInfo.InvariantCulture);

    private static bool TryParseSizeMiB(string? value, out decimal sizeMiB) =>
        decimal.TryParse((value ?? string.Empty).Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out sizeMiB);

    private void UpdateRetentionControls()
    {
        TxtHistoryMaxItems.IsEnabled = ChkUnlimitedHistoryItems.IsChecked != true;
        TxtHistoryMaxSizeMiB.IsEnabled = ChkUnlimitedHistorySize.IsChecked != true;
    }

    private void RetentionLimitChanged(object sender, RoutedEventArgs e) => UpdateRetentionControls();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (TxtDatabaseName.Text.Length > VaultMetadata.MaximumVaultNameLength)
        {
            TxtValidation.Text = LocalizationManager.GetString("VaultDatabaseNameInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDatabaseName.Focus();
            return;
        }
        if (TxtDefaultUserName.Text.Length > 1024)
        {
            TxtValidation.Text = LocalizationManager.GetString("VaultDefaultUserNameInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDefaultUserName.Focus();
            return;
        }
        if (TxtDatabaseDescription.Text.Length > VaultMetadata.MaximumDescriptionLength)
        {
            TxtValidation.Text = LocalizationManager.GetString("VaultDescriptionInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDatabaseDescription.Focus();
            return;
        }
        int historyMaxItems = -1;
        long historyMaxSize = -1;
        if (ChkUnlimitedHistoryItems.IsChecked != true &&
            !int.TryParse(TxtHistoryMaxItems.Text, NumberStyles.None, CultureInfo.InvariantCulture, out historyMaxItems) ||
            ChkUnlimitedHistorySize.IsChecked != true &&
            !TryParseSizeMiB(TxtHistoryMaxSizeMiB.Text, out _))
        {
            TxtValidation.Text = LocalizationManager.GetString("HistoryRetentionInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            return;
        }
        if (ChkUnlimitedHistoryItems.IsChecked == true) historyMaxItems = -1;
        if (ChkUnlimitedHistorySize.IsChecked == true) historyMaxSize = -1;
        else if (string.Equals(TxtHistoryMaxSizeMiB.Text, _initialHistoryMaxSizeMiBText, StringComparison.Ordinal))
            historyMaxSize = _initialHistoryMaxSize;
        else if (!TryParseSizeMiB(TxtHistoryMaxSizeMiB.Text, out decimal sizeMiB) || sizeMiB < 0 ||
                 sizeMiB > (decimal)long.MaxValue / (1024m * 1024m))
        {
            TxtValidation.Text = LocalizationManager.GetString("HistoryRetentionInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            return;
        }
        else historyMaxSize = decimal.ToInt64(decimal.Round(sizeMiB * (1024m * 1024m), 0, MidpointRounding.AwayFromZero));

        if (!int.TryParse(TxtMasterKeyChangeRec.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                out int masterKeyChangeRec) || masterKeyChangeRec < -1 ||
            !int.TryParse(TxtMasterKeyChangeForce.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                out int masterKeyChangeForce) || masterKeyChangeForce < -1)
        {
            TxtValidation.Text = LocalizationManager.GetString("MasterKeyChangePolicyInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            return;
        }

        if (!int.TryParse(TxtMaintenanceHistoryDays.Text, NumberStyles.None, CultureInfo.InvariantCulture,
                out int maintenanceHistoryDays))
        {
            TxtValidation.Text = LocalizationManager.GetString("KeePassMaintenanceHistoryDaysInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtMaintenanceHistoryDays.Focus();
            return;
        }
        try { PwEntry.ValidateColor(TxtDatabaseColor.Text, nameof(TxtDatabaseColor)); }
        catch (InvalidDataException)
        {
            TxtValidation.Text = LocalizationManager.GetString("KeePassDatabaseColorInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDatabaseColor.Focus();
            return;
        }

        DefaultUserName = TxtDefaultUserName.Text;
        DatabaseName = TxtDatabaseName.Text;
        DatabaseDescription = TxtDatabaseDescription.Text;
        HistoryMaxItems = historyMaxItems;
        HistoryMaxSize = historyMaxSize;
        MasterKeyChangeRec = masterKeyChangeRec;
        MasterKeyChangeForce = masterKeyChangeForce;
        MasterKeyChangeForceOnce = ChkMasterKeyChangeForceOnce.IsChecked == true;
        KeePassMaintenanceHistoryDays = maintenanceHistoryDays;
        KeePassDatabaseColor = TxtDatabaseColor.Text;
        KeePassMemoryProtection = ReadMemoryProtection();
        RootDraft = CreateRootDraft();
        DialogResult = true;
    }

    private PwStandardFieldProtection ReadMemoryProtection() =>
        (ChkProtectTitle.IsChecked == true ? PwStandardFieldProtection.Title : PwStandardFieldProtection.None) |
        (ChkProtectUserName.IsChecked == true ? PwStandardFieldProtection.UserName : PwStandardFieldProtection.None) |
        (ChkProtectPassword.IsChecked == true ? PwStandardFieldProtection.Password : PwStandardFieldProtection.None) |
        (ChkProtectUrl.IsChecked == true ? PwStandardFieldProtection.Url : PwStandardFieldProtection.None) |
        (ChkProtectNotes.IsChecked == true ? PwStandardFieldProtection.Notes : PwStandardFieldProtection.None);
}
