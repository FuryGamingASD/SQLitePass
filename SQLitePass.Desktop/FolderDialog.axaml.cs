using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

public sealed partial class FolderDialog : Window
{
    public FolderDialog() : this((key, _) => key, null) { }

    internal FolderDialog(Func<string, object[], string> text, string? currentName, string? defaultAutoTypeSequence = null,
        bool? enableAutoType = null, bool? enableSearching = null, string? groupNotes = null, string? groupTags = null,
        IReadOnlyList<PwCustomIcon>? customIcons = null, Guid? customIconUuid = null)
    {
        InitializeComponent();
        Title = text(currentName == null ? "GroupNewTitle" : "GroupEditTitle", []);
        Prompt.Text = text("LblGroupName", []);
        CustomIconPrompt.Text = text("LblCustomIcon", []);
        CustomIcon.ItemsSource = CustomIconChoice.CreateChoices(customIcons ?? [], text("CustomIconNone", []));
        CustomIcon.SelectedItem = CustomIcon.Items.OfType<CustomIconChoice>().FirstOrDefault(choice => choice.Uuid == customIconUuid) ?? CustomIcon.Items[0];
        AutoTypePrompt.Text = text("LblGroupAutoTypeSequence", []);
        GroupNotesPrompt.Text = text("LblGroupNotes", []);
        GroupTagsPrompt.Text = text("LblGroupTags", []);
        GroupAutoTypeRulePrompt.Text = text("GroupAutoTypeRule", []);
        GroupSearchRulePrompt.Text = text("GroupSearchRule", []);
        GroupAutoTypeRule.ItemsSource = GroupRuleOptions(text);
        GroupSearchRule.ItemsSource = GroupRuleOptions(text);
        GroupAutoTypeRule.SelectedIndex = RuleIndex(enableAutoType);
        GroupSearchRule.SelectedIndex = RuleIndex(enableSearching);
        FolderName.Text = currentName ?? text("NewGroup", []);
        DefaultAutoTypeSequence.Text = defaultAutoTypeSequence ?? "";
        GroupNotes.Text = groupNotes ?? string.Empty;
        GroupTags.Text = groupTags ?? string.Empty;
        AcceptAction.Content = text("Save", []);
        CancelAction.Content = text("Cancel", []);
        ValidationMessage.Text = text("GroupNameRequired", []);
        Opened += (_, _) =>
        {
            if (FolderDestination.IsVisible) FolderDestination.Focus();
            else
            {
                FolderName.Focus();
                FolderName.SelectAll();
            }
        };
        Closed += (_, _) =>
        {
            FolderName.Clear();
            DefaultAutoTypeSequence.Clear();
            GroupNotes.Clear();
            GroupTags.Clear();
            GroupAutoTypeRule.ItemsSource = null;
            GroupSearchRule.ItemsSource = null;
            CustomIcon.ItemsSource = null;
            FolderDestination.ItemsSource = null;
        };
    }

    internal FolderDialog(Func<string, object[], string> text, string title, string label, GroupChoice[] destinations)
        : this(text, null)
    {
        Title = text(title, []);
        Prompt.Text = text(label, []);
        AcceptAction.Content = text("Ok", []);
        FolderName.IsVisible = false;
        CustomIconPrompt.IsVisible = false;
        CustomIcon.IsVisible = false;
        AutoTypePrompt.IsVisible = false;
        DefaultAutoTypeSequence.IsVisible = false;
        GroupNotesPrompt.IsVisible = false;
        GroupNotes.IsVisible = false;
        GroupTagsPrompt.IsVisible = false;
        GroupTags.IsVisible = false;
        GroupAutoTypeRulePrompt.IsVisible = false;
        GroupAutoTypeRule.IsVisible = false;
        GroupSearchRulePrompt.IsVisible = false;
        GroupSearchRule.IsVisible = false;
        FolderDestination.IsVisible = true;
        FolderDestination.ItemsSource = destinations;
        FolderDestination.SelectedIndex = 0;
    }

    internal string ResultName { get; private set; } = "";
    internal Guid? ResultCustomIconUuid => (CustomIcon.SelectedItem as CustomIconChoice)?.Uuid;
    internal string? ResultDefaultAutoTypeSequence { get; private set; }
    internal string ResultGroupNotes { get; private set; } = string.Empty;
    internal string ResultGroupTags { get; private set; } = string.Empty;
    internal string TakeGroupNotes()
    {
        string notes = ResultGroupNotes;
        ResultGroupNotes = string.Empty;
        return notes;
    }
    internal bool? ResultEnableAutoType { get; private set; }
    internal bool? ResultEnableSearching { get; private set; }
    internal Guid? Destination { get; private set; }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    internal void Accept_Click(object? sender, RoutedEventArgs e)
    {
        if (FolderDestination.IsVisible)
        {
            Destination = (FolderDestination.SelectedItem as GroupChoice)?.Id;
            if (!Destination.HasValue) return;
        }
        else
        {
            ResultName = FolderName.Text?.Trim() ?? "";
            if (ResultName.Length == 0)
            {
                ValidationMessage.IsVisible = true;
                FolderName.Focus();
                return;
            }
            ResultDefaultAutoTypeSequence = string.IsNullOrWhiteSpace(DefaultAutoTypeSequence.Text)
                ? null : DefaultAutoTypeSequence.Text;
            ResultGroupNotes = GroupNotes.Text ?? string.Empty;
            ResultGroupTags = GroupTags.Text?.Trim() ?? string.Empty;
            ResultEnableAutoType = RuleValue(GroupAutoTypeRule.SelectedIndex);
            ResultEnableSearching = RuleValue(GroupSearchRule.SelectedIndex);
        }
        Close(true);
    }

    private static string[] GroupRuleOptions(Func<string, object[], string> text) =>
        [text("GroupRuleInherit", []), text("GroupRuleEnabled", []), text("GroupRuleDisabled", [])];

    private static int RuleIndex(bool? value) => value.HasValue ? value.Value ? 1 : 2 : 0;
    private static bool? RuleValue(int index) => index switch { 1 => true, 2 => false, _ => null };
}
