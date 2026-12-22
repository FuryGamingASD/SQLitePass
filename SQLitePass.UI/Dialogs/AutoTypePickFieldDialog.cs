using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class AutoTypePickFieldDialog : Window
{
    private sealed record Item(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    public string? Result { get; private set; }

    public AutoTypePickFieldDialog(AutoTypePickFieldRequest request)
    {
        Title = LocalizationManager.GetString("AutoTypePickFieldTitle"); Width = 480; Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
        var list = new ListBox { ItemsSource = request.Options.Select(option => new Item(option.Id, option.DisplayName)).ToArray(), Margin = new Thickness(12) };
        var prompt = new TextBlock { Text = LocalizationManager.GetString("AutoTypePickFieldPrompt"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 12, 12, 0) };
        var accept = new Button { Content = LocalizationManager.GetString("AutoTypePickFieldAccept"), IsEnabled = false, IsDefault = true, MinWidth = 100 };
        var cancel = new Button { Content = LocalizationManager.GetString("Cancel"), IsCancel = true, MinWidth = 100 };
        list.SelectionChanged += (_, _) => accept.IsEnabled = list.SelectedItem is Item;
        accept.Click += (_, _) =>
        {
            if (list.SelectedItem is not Item item) return;
            Result = item.Id;
            DialogResult = true;
        };
        cancel.Click += (_, _) => DialogResult = false;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12), Children = { cancel, accept } };
        var layout = new DockPanel { Children = { list, prompt, buttons } };
        DockPanel.SetDock(prompt, Dock.Top); DockPanel.SetDock(buttons, Dock.Bottom);
        Content = layout;
    }
}
