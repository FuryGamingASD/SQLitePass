using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class VaultDefaultsWindow : Window
{
    private readonly Func<string, object[], string> _text;
    private readonly PwGroup _rootGroup;

    public VaultDefaultsWindow() : this(string.Empty, new PwGroup { IsRoot = true }, (key, _) => key) { }

    internal VaultDefaultsWindow(string defaultUserName, PwGroup rootGroup, Func<string, object[], string> text)
    {
        _text = text;
        _rootGroup = rootGroup.DeepClone();
        InitializeComponent();
        Title = Heading.Text = text("VaultDefaultsTitle", []);
        Description.Text = text("VaultDefaultsDescription", []);
        UserNameLabel.Text = text("VaultDefaultUserNameLabel", []);
        AutomationProperties.SetName(DefaultUserName, UserNameLabel.Text);
        DefaultUserName.Text = defaultUserName;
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
            AutoTypeSequence.Clear();
            AutoTypeRule.ItemsSource = null;
            SearchRule.ItemsSource = null;
        };
    }

    internal string Value { get; private set; } = string.Empty;
    internal PwGroup? RootDraft { get; private set; }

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
        if ((DefaultUserName.Text?.Length ?? 0) > 1024)
        {
            Validation.Text = _text("VaultDefaultUserNameInvalid", []);
            Validation.IsVisible = true;
            DefaultUserName.Focus();
            return;
        }
        Value = DefaultUserName.Text ?? string.Empty;
        RootDraft = CreateRootDraft();
        Close(true);
    }
}
