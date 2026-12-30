using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

internal sealed class AdvancedSearchDialog : Window
{
    public (string Text, EntrySearchOptions Options)? Result { get; private set; }

    public AdvancedSearchDialog(string text, EntrySearchOptions options, Func<string, string> t)
    {
        Title = t("AdvancedSearchTitle"); Width = 480; Height = 620; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new StackPanel { Margin = new Thickness(18), Spacing = 6 };
        body.Children.Add(new TextBlock { Text = t("AdvancedSearchHint"), TextWrapping = TextWrapping.Wrap });
        var input = new TextBox { Name = "SearchExpression", Text = text, MaxLength = 4096, IsUndoEnabled = false };
        body.Children.Add(input);
        var mode = new ComboBox { ItemsSource = new[] { t("AdvancedSearchSimple"), t("AdvancedSearchRegex"), t("AdvancedSearchXPath") }, SelectedIndex = (int)options.Mode };
        var scope = new ComboBox { ItemsSource = new[] { t("AdvancedSearchAll"), t("AdvancedSearchGroup") }, SelectedIndex = (int)options.Scope };
        body.Children.Add(mode); body.Children.Add(scope);
        var matchCase = new CheckBox { Content = t("AdvancedSearchCase"), IsChecked = options.MatchCase };
        body.Children.Add(matchCase);
        var ignoreGroupRules = new CheckBox { Content = t("IgnoreGroupSearchSettings"),
            IsChecked = options.IgnoreGroupSearchSettings };
        body.Children.Add(ignoreGroupRules);
        (EntrySearchFields Field, string Label)[] fields =
        [
            (EntrySearchFields.Title, "ColTitle"), (EntrySearchFields.UserName, "ColUserName"),
            (EntrySearchFields.Url, "ColUrl"), (EntrySearchFields.Notes, "ColNotes"),
            (EntrySearchFields.Tags, "AdvancedSearchInheritedTags"), (EntrySearchFields.Password, "ColPassword"),
            (EntrySearchFields.CustomNames, "AdvancedSearchCustomNames"),
            (EntrySearchFields.CustomValues, "AdvancedSearchCustomValues"),
            (EntrySearchFields.ProtectedCustomValues, "AdvancedSearchProtectedValues"),
            (EntrySearchFields.GroupNotes, "AdvancedSearchGroupNotes"),
            (EntrySearchFields.GroupNames, "AdvancedSearchGroupNames"),
            (EntrySearchFields.GroupPaths, "AdvancedSearchGroupPaths"),
            (EntrySearchFields.Uuids, "AdvancedSearchUuids"),
            (EntrySearchFields.AttachmentNames, "AdvancedSearchAttachmentNames"),
            (EntrySearchFields.AttachmentContents, "AdvancedSearchAttachmentContent"),
            (EntrySearchFields.History, "AdvancedSearchHistory"),
            (EntrySearchFields.Icons, "AdvancedSearchIcons"),
            (EntrySearchFields.Colors, "AdvancedSearchColors"),
            (EntrySearchFields.Dates, "AdvancedSearchDates"),
            (EntrySearchFields.OverrideUrl, "AdvancedSearchOverrideUrl"),
            (EntrySearchFields.EntryCustomData, "AdvancedSearchEntryCustomData"),
            (EntrySearchFields.GroupCustomData, "AdvancedSearchGroupCustomData"),
            (EntrySearchFields.GroupSettings, "AdvancedSearchGroupSettings")
        ];
        var checks = new List<(EntrySearchFields Field, CheckBox Box)>();
        foreach (var (field, label) in fields)
        {
            var box = new CheckBox { Content = t(label), IsChecked = options.Fields.HasFlag(field) };
            checks.Add((field, box)); body.Children.Add(box);
        }
        var error = new TextBlock { Text = t("AdvancedSearchInvalid"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        body.Children.Add(error);
        var apply = new Button { Content = t("AdvancedSearchApply"), IsDefault = true };
        var cancel = new Button { Content = t("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close(false);
        apply.Click += (_, _) =>
        {
            var selected = checks.Where(c => c.Box.IsChecked == true).Aggregate(EntrySearchFields.None, (a, c) => a | c.Field);
            var next = new EntrySearchOptions(selected, (EntrySearchMode)mode.SelectedIndex,
                (EntrySearchScope)scope.SelectedIndex, matchCase.IsChecked == true, ignoreGroupRules.IsChecked == true);
            string value = input.Text ?? "";
            try { EntrySearchValidation.Validate(value, next); }
            catch (ArgumentException) { error.IsVisible = true; return; }
            Result = (value, next); input.Clear(); Close(true);
        };
        Closed += (_, _) => input.Clear();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(12) };
        buttons.Children.Add(cancel); buttons.Children.Add(apply);
        var layout = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer { Content = body });
        Content = layout;
    }
}
