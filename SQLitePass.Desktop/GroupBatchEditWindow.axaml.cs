using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

internal sealed record GroupBatchChoice(PwGroup Group, string Path);

public sealed partial class GroupBatchEditWindow : Window
{
    private readonly Func<string, object[], string> _text;
    private readonly List<(Guid Id, CheckBox CheckBox)> _groups = [];

    public GroupBatchEditWindow() : this([], (key, _) => key, []) { }

    internal GroupBatchEditWindow(IReadOnlyList<GroupBatchChoice> groups, Func<string, object[], string> text,
        IReadOnlyList<PwCustomIcon> customIcons)
    {
        _text = text;
        InitializeComponent();
        Title = text("GroupBatchEditTitle", []);
        AutomationProperties.SetName(this, Title);
        Description.Text = text("GroupBatchEditDescription", []);
        SelectionLabel.Text = text("GroupBatchEditSelection", [groups.Count]);
        IconIndex.Text = "48";
        AutoTypeRule.ItemsSource = SearchRule.ItemsSource = GroupRuleOptions(text);
        AutoTypeRule.SelectedIndex = SearchRule.SelectedIndex = 0;
        IsExpanded.ItemsSource = new[] { text("GroupRuleEnabled", []), text("GroupRuleDisabled", []) };
        IsExpanded.SelectedIndex = 0;
        CustomIcon.ItemsSource = CustomIconChoice.CreateChoices(customIcons, text("CustomIconNone", []));
        CustomIcon.SelectedIndex = 0;
        NameApply.Content = text("GroupBatchEditName", []);
        TagsApply.Content = text("GroupBatchEditTags", []);
        IconIndexApply.Content = text("GroupBatchEditIconIndex", []);
        CustomIconApply.Content = text("GroupBatchEditCustomIcon", []);
        DefaultAutoTypeApply.Content = text("GroupBatchEditDefaultAutoType", []);
        AutoTypeRuleApply.Content = text("GroupBatchEditAutoTypeRule", []);
        SearchRuleApply.Content = text("GroupBatchEditSearchRule", []);
        NotesApply.Content = text("GroupBatchEditNotes", []);
        IsExpandedApply.Content = text("GroupBatchEditExpanded", []);
        ExpiryApply.Content = text("GroupBatchEditExpiry", []);
        ExpiryEnabled.Content = text("GroupBatchEditExpiryEnabled", []);
        ExpiryDate.SelectedDate = DateTimeOffset.Now.Date.AddMonths(3);
        Cancel.Content = text("Cancel", []);
        Apply.Content = text("GroupBatchEditApply", []);
        AutomationProperties.SetName(GroupList, text("GroupBatchEditList", []));
        AutomationProperties.SetName(IconIndex, text("GroupBatchEditIconIndex", []));

        foreach (var choice in groups)
        {
            var checkBox = new CheckBox { Content = choice.Path, Margin = new Avalonia.Thickness(4, 2) };
            GroupList.Items.Add(checkBox);
            _groups.Add((choice.Group.Id, checkBox));
        }
    }

    internal IReadOnlyList<Guid> SelectedGroupIds => _groups.Where(item => item.CheckBox.IsChecked == true).Select(item => item.Id).ToArray();
    internal GroupBatchEdit? Options { get; private set; }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedGroupIds.Count == 0)
        {
            ShowValidation("GroupBatchEditSelect");
            return;
        }
        if (!int.TryParse(IconIndex.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int iconIndex))
        {
            ShowValidation("GroupBatchEditInvalidIcon");
            IconIndex.Focus();
            return;
        }
        if (ExpiryApply.IsChecked == true && ExpiryEnabled.IsChecked == true && !ExpiryDate.SelectedDate.HasValue)
        {
            ShowValidation("GroupBatchEditInvalidExpiry");
            ExpiryDate.Focus();
            return;
        }

        try
        {
            Options = new GroupBatchEdit(
                IconIndexApply.IsChecked == true, iconIndex,
                CustomIconApply.IsChecked == true, (CustomIcon.SelectedItem as CustomIconChoice)?.Uuid ?? Guid.Empty,
                DefaultAutoTypeApply.IsChecked == true, string.IsNullOrWhiteSpace(DefaultAutoType.Text) ? null : DefaultAutoType.Text,
                AutoTypeRuleApply.IsChecked == true, RuleValue(AutoTypeRule.SelectedIndex),
                SearchRuleApply.IsChecked == true, RuleValue(SearchRule.SelectedIndex),
                NotesApply.IsChecked == true, Notes.Text ?? string.Empty,
                IsExpandedApply.IsChecked == true, IsExpanded.SelectedIndex == 0,
                NameApply.IsChecked == true, GroupName.Text?.Trim() ?? string.Empty,
                TagsApply.IsChecked == true, Tags.Text?.Trim() ?? string.Empty,
                ExpiryApply.IsChecked == true, ExpiryEnabled.IsChecked == true ? ExpiryDate.SelectedDate?.Date : null);
            Options.Validate();
            Close(true);
        }
        catch (ArgumentException) { ShowValidation("GroupBatchEditInvalid"); }
    }

    private void ShowValidation(string key)
    {
        Validation.Text = _text(key, []);
        Validation.IsVisible = true;
    }

    private static string[] GroupRuleOptions(Func<string, object[], string> text) =>
        [text("GroupRuleInherit", []), text("GroupRuleEnabled", []), text("GroupRuleDisabled", [])];
    private static bool? RuleValue(int index) => index switch { 1 => true, 2 => false, _ => null };

    private void ExpiryApply_Changed(object? sender, RoutedEventArgs e) => UpdateExpiryControls();
    private void ExpiryEnabled_Changed(object? sender, RoutedEventArgs e) => UpdateExpiryControls();
    private void UpdateExpiryControls()
    {
        bool apply = ExpiryApply.IsChecked == true;
        ExpiryEnabled.IsEnabled = apply;
        ExpiryDate.IsEnabled = apply && ExpiryEnabled.IsChecked == true;
    }
}
