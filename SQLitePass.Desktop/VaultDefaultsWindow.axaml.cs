using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using System.Globalization;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class VaultDefaultsWindow : Window
{
    private readonly Func<string, object[], string> _text;
    private readonly PwGroup _rootGroup;
    private readonly long _initialHistoryMaxSize;
    private readonly string _initialHistoryMaxSizeMiBText;
    internal string DatabaseNameValue { get; private set; } = string.Empty;
    internal string DatabaseDescriptionValue { get; private set; } = string.Empty;
    internal int KeePassMaintenanceHistoryDaysValue { get; private set; } = 365;
    internal string KeePassDatabaseColorValue { get; private set; } = string.Empty;
    internal PwStandardFieldProtection KeePassMemoryProtectionValue { get; private set; } = PwStandardFieldProtection.Password;

    public VaultDefaultsWindow() : this(string.Empty, new PwGroup { IsRoot = true }, (key, _) => key) { }

    internal VaultDefaultsWindow(string defaultUserName, PwGroup rootGroup, Func<string, object[], string> text,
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
        _text = text;
        _rootGroup = rootGroup.DeepClone();
        _initialHistoryMaxSize = historyMaxSize;
        _initialHistoryMaxSizeMiBText = FormatMiB(historyMaxSize >= 0 ? historyMaxSize : VaultMetadata.DefaultHistoryMaxSize);
        InitializeComponent();
        Title = Heading.Text = text("VaultDefaultsTitle", []);
        Description.Text = text("VaultDefaultsDescription", []);
        UserNameLabel.Text = text("VaultDefaultUserNameLabel", []);
        DatabaseNameLabel.Text = text("VaultDatabaseNameLabel", []);
        DatabaseName.Text = databaseName;
        AutomationProperties.SetName(DatabaseName, DatabaseNameLabel.Text);
        AutomationProperties.SetName(DefaultUserName, UserNameLabel.Text);
        DefaultUserName.Text = defaultUserName;
        DatabaseDescription.Text = description;
        DescriptionLabel.Text = text("VaultDescriptionLabel", []);
        AutomationProperties.SetName(DatabaseDescription, DescriptionLabel.Text);
        KeePassDatabaseSettingsHeading.Text = text("KeePassDatabaseSettingsTitle", []);
        MaintenanceHistoryDaysLabel.Text = text("KeePassMaintenanceHistoryDaysLabel", []);
        DatabaseColorLabel.Text = text("KeePassDatabaseColorLabel", []);
        MemoryProtectionHeading.Text = text("KeePassMemoryProtectionTitle", []);
        ProtectTitle.Content = text("KeePassProtectTitle", []);
        ProtectUserName.Content = text("KeePassProtectUserName", []);
        ProtectPassword.Content = text("KeePassProtectPassword", []);
        ProtectUrl.Content = text("KeePassProtectUrl", []);
        ProtectNotes.Content = text("KeePassProtectNotes", []);
        MemoryProtectionExplanation.Text = text("KeePassMemoryProtectionExplanation", []);
        AutomationProperties.SetName(MaintenanceHistoryDays, MaintenanceHistoryDaysLabel.Text);
        AutomationProperties.SetName(DatabaseColor, DatabaseColorLabel.Text);
        HistoryMaxItems.Text = Math.Max(0, historyMaxItems).ToString(CultureInfo.InvariantCulture);
        UnlimitedHistoryItems.Content = text("HistoryUnlimited", []);
        UnlimitedHistoryItems.IsChecked = historyMaxItems < 0;
        HistoryMaxSizeMiB.Text = _initialHistoryMaxSizeMiBText;
        UnlimitedHistorySize.Content = text("HistoryUnlimited", []);
        UnlimitedHistorySize.IsChecked = historyMaxSize < 0;
        HistoryRetentionHeading.Text = text("HistoryRetentionTitle", []);
        HistoryMaxItemsLabel.Text = text("HistoryMaxItemsLabel", []);
        HistoryMaxSizeLabel.Text = text(useKeePassHistorySize ? "KeePassHistoryMaxSizeLabel" : "HistoryMaxSizeLabel", []);
        AutomationProperties.SetName(HistoryMaxItems, HistoryMaxItemsLabel.Text);
        AutomationProperties.SetName(HistoryMaxSizeMiB, HistoryMaxSizeLabel.Text);
        MasterKeyChangeHeading.Text = text("MasterKeyChangePolicyTitle", []);
        MasterKeyChangeRecLabel.Text = text("MasterKeyChangeRecLabel", []);
        MasterKeyChangeRec.Text = masterKeyChangeRec.ToString(CultureInfo.InvariantCulture);
        MasterKeyChangeForceLabel.Text = text("MasterKeyChangeForceLabel", []);
        MasterKeyChangeForce.Text = masterKeyChangeForce.ToString(CultureInfo.InvariantCulture);
        MasterKeyChangeForceOnce.Content = text("MasterKeyChangeForceOnce", []);
        MasterKeyChangeForceOnce.IsChecked = masterKeyChangeForceOnce;
        MaintenanceHistoryDays.Text = maintenanceHistoryDays.ToString(CultureInfo.InvariantCulture);
        DatabaseColor.Text = databaseColor;
        PwStandardFieldProtection initialProtection = memoryProtection ?? PwStandardFieldProtection.Password;
        ProtectTitle.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Title);
        ProtectUserName.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.UserName);
        ProtectPassword.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Password);
        ProtectUrl.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Url);
        ProtectNotes.IsChecked = initialProtection.HasFlag(PwStandardFieldProtection.Notes);
        AutomationProperties.SetName(MasterKeyChangeRec, MasterKeyChangeRecLabel.Text);
        AutomationProperties.SetName(MasterKeyChangeForce, MasterKeyChangeForceLabel.Text);
        UnlimitedHistoryItems.Click += (_, _) => UpdateRetentionControls();
        UnlimitedHistorySize.Click += (_, _) => UpdateRetentionControls();
        UpdateRetentionControls();
        AutoTypeSequenceLabel.Text = text("LblGroupAutoTypeSequence", []);
        AutoTypeSequence.Text = rootGroup.DefaultAutoTypeSequence ?? string.Empty;
        AutoTypeRuleLabel.Text = text("GroupAutoTypeRule", []);
        SearchRuleLabel.Text = text("GroupSearchRule", []);
        AutoTypeRule.ItemsSource = RuleOptions(text);
        SearchRule.ItemsSource = RuleOptions(text);
        AutoTypeRule.SelectedIndex = RuleIndex(rootGroup.EnableAutoType);
        SearchRule.SelectedIndex = RuleIndex(rootGroup.EnableSearching);
        AutomationProperties.SetName(AutoTypeSequence, AutoTypeSequenceLabel.Text);
        AutomationProperties.SetName(AutoTypeRule, AutoTypeRuleLabel.Text);
        AutomationProperties.SetName(SearchRule, SearchRuleLabel.Text);
        Cancel.Content = text("Cancel", []);
        Save.Content = text("Save", []);
        Closed += (_, _) =>
        {
            DefaultUserName.Clear();
            DatabaseName.Clear();
            DatabaseDescription.Clear();
            DatabaseColor.Clear();
            MemoryProtectionExplanation.Text = string.Empty;
            MemoryProtectionHeading.Text = string.Empty;
            KeePassDatabaseSettingsHeading.Text = string.Empty;
            MaintenanceHistoryDaysLabel.Text = string.Empty;
            DatabaseColorLabel.Text = string.Empty;
            AutoTypeSequence.Clear();
            HistoryMaxItems.Clear();
            HistoryMaxSizeMiB.Clear();
            MasterKeyChangeRec.Clear();
            MasterKeyChangeForce.Clear();
            MaintenanceHistoryDays.Clear();
            DatabaseColor.Clear();
            MasterKeyChangeForceOnce.IsChecked = false;
            ProtectTitle.IsChecked = false;
            ProtectUserName.IsChecked = false;
            ProtectPassword.IsChecked = false;
            ProtectUrl.IsChecked = false;
            ProtectNotes.IsChecked = false;
            ProtectTitle.Content = null;
            ProtectUserName.Content = null;
            ProtectPassword.Content = null;
            ProtectUrl.Content = null;
            ProtectNotes.Content = null;
            AutoTypeRule.ItemsSource = null;
            SearchRule.ItemsSource = null;
        };
    }

    internal string Value { get; private set; } = string.Empty;
    internal int HistoryMaxItemsValue { get; private set; } = VaultMetadata.DefaultHistoryMaxItems;
    internal long HistoryMaxSizeValue { get; private set; } = VaultMetadata.DefaultHistoryMaxSize;
    internal int MasterKeyChangeRecValue { get; private set; } = -1;
    internal int MasterKeyChangeForceValue { get; private set; } = -1;
    internal bool MasterKeyChangeForceOnceValue { get; private set; }
    internal PwGroup? RootDraft { get; private set; }

    private static string FormatMiB(long bytes) => ((decimal)bytes / (1024m * 1024m))
        .ToString("0.####################", CultureInfo.InvariantCulture);

    private static bool TryParseSizeMiB(string? value, out decimal sizeMiB) =>
        decimal.TryParse((value ?? string.Empty).Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out sizeMiB);

    private void UpdateRetentionControls()
    {
        HistoryMaxItems.IsEnabled = UnlimitedHistoryItems.IsChecked != true;
        HistoryMaxSizeMiB.IsEnabled = UnlimitedHistorySize.IsChecked != true;
    }

    internal PwGroup CreateRootDraft()
    {
        var root = _rootGroup.DeepClone();
        root.DefaultAutoTypeSequence = string.IsNullOrWhiteSpace(AutoTypeSequence.Text) ? null : AutoTypeSequence.Text;
        root.EnableAutoType = RuleValue(AutoTypeRule.SelectedIndex);
        root.EnableSearching = RuleValue(SearchRule.SelectedIndex);
        return root;
    }

    private static string[] RuleOptions(Func<string, object[], string> text) =>
        [text("GroupRuleInherit", []), text("GroupRuleEnabled", []), text("GroupRuleDisabled", [])];

    private static int RuleIndex(bool? value) => value.HasValue ? value.Value ? 1 : 2 : 0;
    private static bool? RuleValue(int index) => index switch { 1 => true, 2 => false, _ => null };

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if ((DatabaseName.Text?.Length ?? 0) > VaultMetadata.MaximumVaultNameLength)
        {
            Validation.Text = _text("VaultDatabaseNameInvalid", []);
            Validation.IsVisible = true;
            DatabaseName.Focus();
            return;
        }
        if ((DefaultUserName.Text?.Length ?? 0) > 1024)
        {
            Validation.Text = _text("VaultDefaultUserNameInvalid", []);
            Validation.IsVisible = true;
            DefaultUserName.Focus();
            return;
        }
        if ((DatabaseDescription.Text?.Length ?? 0) > VaultMetadata.MaximumDescriptionLength)
        {
            Validation.Text = _text("VaultDescriptionInvalid", []);
            Validation.IsVisible = true;
            DatabaseDescription.Focus();
            return;
        }
        int historyMaxItems = -1;
        long historyMaxSize = -1;
        if (UnlimitedHistoryItems.IsChecked != true &&
            !int.TryParse(HistoryMaxItems.Text, NumberStyles.None, CultureInfo.InvariantCulture, out historyMaxItems) ||
            UnlimitedHistorySize.IsChecked != true &&
            !TryParseSizeMiB(HistoryMaxSizeMiB.Text, out _))
        {
            Validation.Text = _text("HistoryRetentionInvalid", []);
            Validation.IsVisible = true;
            return;
        }
        if (UnlimitedHistoryItems.IsChecked == true) historyMaxItems = -1;
        if (UnlimitedHistorySize.IsChecked == true) historyMaxSize = -1;
        else if (string.Equals(HistoryMaxSizeMiB.Text, _initialHistoryMaxSizeMiBText, StringComparison.Ordinal))
            historyMaxSize = _initialHistoryMaxSize;
        else if (!TryParseSizeMiB(HistoryMaxSizeMiB.Text, out decimal sizeMiB) || sizeMiB < 0 ||
                 sizeMiB > (decimal)long.MaxValue / (1024m * 1024m))
        {
            Validation.Text = _text("HistoryRetentionInvalid", []);
            Validation.IsVisible = true;
            return;
        }
        else historyMaxSize = decimal.ToInt64(decimal.Round(sizeMiB * (1024m * 1024m), 0, MidpointRounding.AwayFromZero));

        if (!int.TryParse(MasterKeyChangeRec.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                out int masterKeyChangeRec) || masterKeyChangeRec < -1 ||
            !int.TryParse(MasterKeyChangeForce.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                out int masterKeyChangeForce) || masterKeyChangeForce < -1)
        {
            Validation.Text = _text("MasterKeyChangePolicyInvalid", []);
            Validation.IsVisible = true;
            return;
        }

        if (!int.TryParse(MaintenanceHistoryDays.Text, NumberStyles.None, CultureInfo.InvariantCulture,
                out int maintenanceHistoryDays))
        {
            Validation.Text = _text("KeePassMaintenanceHistoryDaysInvalid", []);
            Validation.IsVisible = true;
            MaintenanceHistoryDays.Focus();
            return;
        }
        try { PwEntry.ValidateColor(DatabaseColor.Text, nameof(DatabaseColor)); }
        catch (InvalidDataException)
        {
            Validation.Text = _text("KeePassDatabaseColorInvalid", []);
            Validation.IsVisible = true;
            DatabaseColor.Focus();
            return;
        }

        Value = DefaultUserName.Text ?? string.Empty;
        DatabaseNameValue = DatabaseName.Text ?? string.Empty;
        DatabaseDescriptionValue = DatabaseDescription.Text ?? string.Empty;
        HistoryMaxItemsValue = historyMaxItems;
        HistoryMaxSizeValue = historyMaxSize;
        MasterKeyChangeRecValue = masterKeyChangeRec;
        MasterKeyChangeForceValue = masterKeyChangeForce;
        MasterKeyChangeForceOnceValue = MasterKeyChangeForceOnce.IsChecked == true;
        KeePassMaintenanceHistoryDaysValue = maintenanceHistoryDays;
        KeePassDatabaseColorValue = DatabaseColor.Text ?? string.Empty;
        KeePassMemoryProtectionValue = ReadMemoryProtection();
        RootDraft = CreateRootDraft();
        Close(true);
    }

    private PwStandardFieldProtection ReadMemoryProtection() =>
        (ProtectTitle.IsChecked == true ? PwStandardFieldProtection.Title : PwStandardFieldProtection.None) |
        (ProtectUserName.IsChecked == true ? PwStandardFieldProtection.UserName : PwStandardFieldProtection.None) |
        (ProtectPassword.IsChecked == true ? PwStandardFieldProtection.Password : PwStandardFieldProtection.None) |
        (ProtectUrl.IsChecked == true ? PwStandardFieldProtection.Url : PwStandardFieldProtection.None) |
        (ProtectNotes.IsChecked == true ? PwStandardFieldProtection.Notes : PwStandardFieldProtection.None);
}
