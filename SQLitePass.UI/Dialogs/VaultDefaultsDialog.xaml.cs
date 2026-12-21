using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class VaultDefaultsDialog : Window
{
    private readonly PwGroup _rootGroup;
    public string DefaultUserName { get; private set; } = string.Empty;
    public PwGroup? RootDraft { get; private set; }

    public VaultDefaultsDialog(string defaultUserName, PwGroup rootGroup)
    {
        InitializeComponent();
        _rootGroup = rootGroup.DeepClone();
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
        TxtDefaultUserName.Text = defaultUserName;
        TxtDefaultUserName.SelectAll();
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
            TxtDefaultAutoTypeSequence.Clear();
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

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (TxtDefaultUserName.Text.Length > 1024)
        {
            TxtValidation.Text = LocalizationManager.GetString("VaultDefaultUserNameInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDefaultUserName.Focus();
            return;
        }
        DefaultUserName = TxtDefaultUserName.Text;
        RootDraft = CreateRootDraft();
        DialogResult = true;
    }
}
