using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class AdvancedSearchDialog : Window
{
    public (string Text, EntrySearchOptions Options)? Result { get; private set; }

    public AdvancedSearchDialog(string text, EntrySearchOptions options)
    {
        string T(string key) => LocalizationManager.GetString(key);
        Title = T("AdvancedSearchTitle"); Width = 480; Height = 620; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        var body = new StackPanel { Margin = new Thickness(18) };
        void Label(string key)
        {
            var label = new TextBlock { Text = T(key), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 4) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary"); body.Children.Add(label);
        }
        Label("AdvancedSearchHint");
        var input = new TextBox { Text = text, MaxLength = 4096, IsUndoEnabled = false };
        body.Children.Add(input);
        var mode = new ComboBox { ItemsSource = new[] { T("AdvancedSearchSimple"), T("AdvancedSearchRegex"), T("AdvancedSearchXPath") }, SelectedIndex = (int)options.Mode };
        var scope = new ComboBox { ItemsSource = new[] { T("AdvancedSearchAll"), T("AdvancedSearchGroup") }, SelectedIndex = (int)options.Scope };
        body.Children.Add(mode); body.Children.Add(scope);
        var matchCase = new CheckBox { Content = T("AdvancedSearchCase"), IsChecked = options.MatchCase };
        body.Children.Add(matchCase);
        var ignoreGroupRules = new CheckBox { Content = T("IgnoreGroupSearchSettings"),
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
            var box = new CheckBox { Content = T(label), IsChecked = options.Fields.HasFlag(field), Margin = new Thickness(0, 3, 0, 3) };
            checks.Add((field, box)); body.Children.Add(box);
        }
        var error = new TextBlock { Text = T("AdvancedSearchInvalid"), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        error.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary"); body.Children.Add(error);
        var apply = new Button { Content = T("AdvancedSearchApply"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true };
        apply.Click += (_, _) =>
        {
            var selected = checks.Where(c => c.Box.IsChecked == true).Aggregate(EntrySearchFields.None, (a, c) => a | c.Field);
            var next = new EntrySearchOptions(selected, (EntrySearchMode)mode.SelectedIndex,
                (EntrySearchScope)scope.SelectedIndex, matchCase.IsChecked == true, ignoreGroupRules.IsChecked == true);
            try { EntrySearchValidation.Validate(input.Text, next); }
            catch (ArgumentException) { error.Visibility = Visibility.Visible; return; }
            Result = (input.Text, next); input.Clear(); DialogResult = true;
        };
        Closed += (_, _) => input.Clear();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(cancel); buttons.Children.Add(apply);
        var layout = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = layout;
    }
}
