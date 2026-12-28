using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

internal sealed class RecentVaultsDialog : Window
{
    public RecentVaultChanges? Changes { get; private set; }

    public RecentVaultsDialog(IEnumerable<string> paths, Func<string, string> text)
    {
        var session = new RecentVaultEditSession(paths);
        Title = text("ManageRecentVaults"); Width = 560; Height = 410; MinWidth = 380; MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel { Margin = new Thickness(18) };
        var help = new TextBlock { Text = text("RecentVaultsHelp"), TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(help, Dock.Top); layout.Children.Add(help);
        var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Spacing = 8 };
        DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        var confirmation = new StackPanel { IsVisible = false, Spacing = 4 };
        confirmation.Children.Add(new TextBlock { Text = text("ClearRecentVaultsConfirm"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var confirmButtons = new WrapPanel();
        var confirm = new Button { Name = "ConfirmClear", Content = text("ClearRecentVaults"), Margin = new Thickness(0, 0, 8, 4) };
        var dismiss = new Button { Name = "DismissClear", Content = text("Cancel"), Margin = new Thickness(0, 0, 0, 4) };
        confirmButtons.Children.Add(confirm); confirmButtons.Children.Add(dismiss);
        confirmation.Children.Add(confirmButtons); footer.Children.Add(confirmation);
        var buttons = new WrapPanel();
        var buttonMargin = new Thickness(0, 0, 8, 4);
        var remove = new Button { Name = "Remove", Content = text("RemoveRecentVault"), Margin = buttonMargin };
        var clear = new Button { Name = "Clear", Content = text("ClearRecentVaults"), Margin = buttonMargin };
        var save = new Button { Name = "Save", Content = text("Save"), Margin = buttonMargin, IsDefault = true };
        var cancel = new Button { Name = "Cancel", Content = text("Cancel"), IsCancel = true };
        foreach (var button in new[] { remove, clear, save, cancel }) buttons.Children.Add(button);
        footer.Children.Add(buttons);
        var list = new ListBox { Name = "Paths", ItemsSource = session.Items };
        AutomationProperties.SetName(list, text("RecentVaults"));
        layout.Children.Add(list); Content = layout;
        void Update()
        {
            remove.IsEnabled = list.SelectedItem is string;
            clear.IsEnabled = session.Items.Count != 0;
            save.IsEnabled = session.HasChanges;
        }
        list.SelectionChanged += (_, _) => Update();
        remove.Click += (_, _) => { if (list.SelectedItem is string path) session.Remove(path); confirmation.IsVisible = false; Update(); };
        clear.Click += (_, _) => confirmation.IsVisible = true;
        dismiss.Click += (_, _) => confirmation.IsVisible = false;
        confirm.Click += (_, _) => { session.Clear(); confirmation.IsVisible = false; Update(); };
        save.Click += (_, _) => { Changes = session.GetChanges(); Close(true); };
        cancel.Click += (_, _) => Close(false);
        Update();
    }
}
