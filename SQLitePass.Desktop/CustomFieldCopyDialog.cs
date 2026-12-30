using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

internal sealed class CustomFieldCopyDialog : Window
{
    private sealed record Choice(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    public string? ResultKey { get; private set; }
    internal ListBox FieldList { get; private set; } = null!;
    internal Button AcceptButton { get; private set; } = null!;

    public CustomFieldCopyDialog(IReadOnlyList<EntryCustomFieldName> fields, Func<string, string> text)
    {
        string T(string key) => text(key);
        Title = T("CopyCustomFieldTitle");
        Width = 480;
        Height = 420;
        MinWidth = 360;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var choices = fields.Select(field => new Choice(field.Key,
            field.IsProtected ? $"{field.Key} ({T("CopyCustomFieldProtected")})" : field.Key)).ToArray();
        var list = new ListBox { Name = "CustomFieldCopyList", ItemsSource = choices, Margin = new Thickness(12) };
        AutomationProperties.SetName(list, T("CopyCustomFieldTitle"));
        var prompt = new TextBlock { Text = T("CopyCustomFieldPrompt"), TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Thickness(12, 12, 12, 0) };
        var accept = new Button { Name = "CopyCustomFieldAccept", Content = T("CopyCustomFieldAccept"), IsEnabled = false, IsDefault = true };
        var cancel = new Button { Name = "CancelCustomFieldCopy", Content = T("Cancel"), IsCancel = true };
        list.SelectionChanged += (_, _) => accept.IsEnabled = list.SelectedItem is Choice;
        accept.Click += (_, _) =>
        {
            if (list.SelectedItem is not Choice choice) return;
            ResultKey = choice.Key;
            Close(true);
        };
        cancel.Click += (_, _) => Close(false);
        FieldList = list;
        AcceptButton = accept;

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(12),
            Children = { cancel, accept }
        };
        var layout = new DockPanel();
        DockPanel.SetDock(prompt, Dock.Top);
        layout.Children.Add(prompt);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(list);
        Content = layout;
        Closed += (_, _) => list.ItemsSource = null;
    }
}
