using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class CustomFieldCopyDialog : Window
{
    private sealed record Choice(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    public string? ResultKey { get; private set; }
    internal ListBox FieldList { get; private set; } = null!;
    internal Button AcceptButton { get; private set; } = null!;

    public CustomFieldCopyDialog(IReadOnlyList<EntryCustomFieldName> fields)
    {
        Title = LocalizationManager.GetString("CopyCustomFieldTitle");
        Width = 480;
        Height = 420;
        MinWidth = 360;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);

        var choices = fields.Select(field => new Choice(field.Key,
            field.IsProtected ? $"{field.Key} ({LocalizationManager.GetString("CopyCustomFieldProtected")})" : field.Key)).ToArray();
        var list = new ListBox { Name = "CustomFieldCopyList", ItemsSource = choices, Margin = new Thickness(12) };
        AutomationProperties.SetName(list, LocalizationManager.GetString("CopyCustomFieldTitle"));
        var prompt = new TextBlock
        {
            Text = LocalizationManager.GetString("CopyCustomFieldPrompt"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(12, 12, 12, 0)
        };
        var accept = new Button
        {
            Name = "CopyCustomFieldAccept",
            Content = LocalizationManager.GetString("CopyCustomFieldAccept"),
            IsEnabled = false,
            IsDefault = true,
            MinWidth = 100
        };
        var cancel = new Button { Content = LocalizationManager.GetString("Cancel"), IsCancel = true, MinWidth = 100 };
        list.SelectionChanged += (_, _) => accept.IsEnabled = list.SelectedItem is Choice;
        accept.Click += (_, _) =>
        {
            if (!TryAcceptSelection()) return;
            DialogResult = true;
        };
        cancel.Click += (_, _) => DialogResult = false;
        FieldList = list;
        AcceptButton = accept;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12),
            Children = { cancel, accept }
        };
        var layout = new DockPanel { Children = { list, prompt, buttons } };
        DockPanel.SetDock(prompt, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = layout;
        Closed += (_, _) => list.ItemsSource = null;
    }

    internal bool TryAcceptSelection()
    {
        if (FieldList.SelectedItem is not Choice choice) return false;
        ResultKey = choice.Key;
        return true;
    }
}
