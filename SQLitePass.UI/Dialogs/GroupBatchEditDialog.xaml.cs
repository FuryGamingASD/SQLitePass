using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public sealed record GroupBatchChoice(PwGroup Group, string Path);

public partial class GroupBatchEditDialog : Window
{
    private readonly List<(Guid Id, CheckBox CheckBox)> _groups = [];

    public GroupBatchEditDialog(IReadOnlyList<GroupBatchChoice> groups, IReadOnlyList<PwCustomIcon> customIcons)
    {
        InitializeComponent();
        TxtDescription.Text = LocalizationManager.GetString("GroupBatchEditDescription");
        TxtSelectionLabel.Text = LocalizationManager.GetString("GroupBatchEditSelection", groups.Count);
        TxtSelectionLabel.FontWeight = FontWeights.SemiBold;
        TxtIconIndex.Text = "48";
        string[] rules = [LocalizationManager.GetString("GroupRuleInherit"), LocalizationManager.GetString("GroupRuleEnabled"), LocalizationManager.GetString("GroupRuleDisabled")];
        CmbAutoTypeRule.ItemsSource = rules;
        CmbSearchRule.ItemsSource = rules;
        CmbAutoTypeRule.SelectedIndex = CmbSearchRule.SelectedIndex = 0;
        CmbIsExpanded.ItemsSource = new[] { LocalizationManager.GetString("GroupRuleEnabled"), LocalizationManager.GetString("GroupRuleDisabled") };
        CmbIsExpanded.SelectedIndex = 0;
        CmbCustomIcon.ItemsSource = CustomIconChoice.CreateChoices(customIcons, LocalizationManager.GetString("CustomIconNone"));
        CmbCustomIcon.SelectedIndex = 0;
        ChkGroupName.Content = LocalizationManager.GetString("GroupBatchEditName");
        ChkTags.Content = LocalizationManager.GetString("GroupBatchEditTags");
        ChkExpiry.Content = LocalizationManager.GetString("GroupBatchEditExpiry");
        ChkExpiryEnabled.Content = LocalizationManager.GetString("GroupBatchEditExpiryEnabled");
        DpExpiry.SelectedDate = DateTime.Today.AddMonths(3);
        AutomationProperties.SetName(GroupList, LocalizationManager.GetString("GroupBatchEditList"));
        AutomationProperties.SetName(TxtIconIndex, LocalizationManager.GetString("GroupBatchEditIconIndex"));

        foreach (var choice in groups)
        {
            var checkBox = new CheckBox { Content = choice.Path, Margin = new Thickness(4, 2, 4, 2) };
            GroupList.Items.Add(checkBox);
            _groups.Add((choice.Group.Id, checkBox));
        }
    }

    public GroupBatchEditDialog() : this([], []) { }
    public IReadOnlyList<Guid> SelectedGroupIds => _groups.Where(item => item.CheckBox.IsChecked == true).Select(item => item.Id).ToArray();
    public GroupBatchEdit? Options { get; private set; }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGroupIds.Count == 0)
        {
            ShowValidation("GroupBatchEditSelect");
            return;
        }
        if (!int.TryParse(TxtIconIndex.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int iconIndex))
        {
            ShowValidation("GroupBatchEditInvalidIcon");
            TxtIconIndex.Focus();
            return;
        }
        if (ChkExpiry.IsChecked == true && ChkExpiryEnabled.IsChecked == true && !DpExpiry.SelectedDate.HasValue)
        {
            ShowValidation("GroupBatchEditInvalidExpiry");
            DpExpiry.Focus();
            return;
        }

        try
        {
            Options = new GroupBatchEdit(
                ChkIconIndex.IsChecked == true, iconIndex,
                ChkCustomIcon.IsChecked == true, (CmbCustomIcon.SelectedItem as CustomIconChoice)?.Uuid ?? Guid.Empty,
                ChkDefaultAutoType.IsChecked == true, string.IsNullOrWhiteSpace(TxtDefaultAutoType.Text) ? null : TxtDefaultAutoType.Text,
                ChkAutoTypeRule.IsChecked == true, RuleValue(CmbAutoTypeRule.SelectedIndex),
                ChkSearchRule.IsChecked == true, RuleValue(CmbSearchRule.SelectedIndex),
                ChkNotes.IsChecked == true, TxtNotes.Text,
                ChkIsExpanded.IsChecked == true, CmbIsExpanded.SelectedIndex == 0,
                ChkGroupName.IsChecked == true, TxtGroupName.Text.Trim(),
                ChkTags.IsChecked == true, TxtTags.Text.Trim(),
                ChkExpiry.IsChecked == true, ChkExpiryEnabled.IsChecked == true ? DpExpiry.SelectedDate?.Date : null);
            Options.Validate();
            if (IsVisible) DialogResult = true;
            else Close();
        }
        catch (ArgumentException) { ShowValidation("GroupBatchEditInvalid"); }
    }

    private void ShowValidation(string key)
    {
        TxtValidation.Text = LocalizationManager.GetString(key);
        TxtValidation.Visibility = Visibility.Visible;
    }

    private static bool? RuleValue(int index) => index switch { 1 => true, 2 => false, _ => null };

    private void Expiry_Changed(object sender, RoutedEventArgs e)
    {
        bool apply = ChkExpiry.IsChecked == true;
        ChkExpiryEnabled.IsEnabled = apply;
        DpExpiry.IsEnabled = apply && ChkExpiryEnabled.IsChecked == true;
    }
}
