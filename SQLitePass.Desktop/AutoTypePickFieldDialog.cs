using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

internal sealed class AutoTypePickFieldDialog : Window
{
    private sealed record Item(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    public string? Result { get; private set; }

    public AutoTypePickFieldDialog(AutoTypePickFieldRequest request, Func<string, string> t)
    {
        string T(string key) => t(key);
        Title = T("AutoTypePickFieldTitle"); Width = 480; Height = 420; MinWidth = 360; MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var items = request.Options.Select(option => new Item(option.Id, option.DisplayName)).ToArray();
        var list = new ListBox { ItemsSource = items, Margin = new Thickness(12) };
        var prompt = new TextBlock { Text = T("AutoTypePickFieldPrompt"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 12, 12, 0) };
        var accept = new Button { Content = T("AutoTypePickFieldAccept"), IsEnabled = false, IsDefault = true };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true };
        list.SelectionChanged += (_, _) => accept.IsEnabled = list.SelectedItem is Item;
        accept.Click += (_, _) =>
        {
            if (list.SelectedItem is not Item item) return;
            Result = item.Id;
            Close(true);
        };
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Margin = new Thickness(12), Children = { cancel, accept } };
        var layout = new DockPanel
        {
            Children =
            {
                buttons,
                list,
                prompt
            }
        };
        DockPanel.SetDock(prompt, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = layout;
    }
}
