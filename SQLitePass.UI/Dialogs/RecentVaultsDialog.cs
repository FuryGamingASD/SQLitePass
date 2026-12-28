using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class RecentVaultsDialog : Window
{
    public RecentVaultChanges? Changes { get; private set; }

    public RecentVaultsDialog(IEnumerable<string> paths)
    {
        string T(string key) => LocalizationManager.GetString(key);
        var session = new RecentVaultEditSession(paths);
        Title = T("ManageRecentVaults"); Width = 560; Height = 410; MinWidth = 380; MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        var layout = new DockPanel { Margin = new Thickness(18) };
        var help = new TextBlock { Text = T("RecentVaultsHelp"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        help.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        DockPanel.SetDock(help, Dock.Top); layout.Children.Add(help);
        var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        var confirmation = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8) };
        confirmation.Children.Add(new TextBlock { Text = T("ClearRecentVaultsConfirm"), TextWrapping = TextWrapping.Wrap });
        var confirmButtons = new WrapPanel();
        var confirm = new Button { Name = "ConfirmClear", Content = T("ClearRecentVaults"), Margin = new Thickness(0, 4, 8, 0) };
        var dismiss = new Button { Name = "DismissClear", Content = T("Cancel"), Margin = new Thickness(0, 4, 0, 0) };
        confirmButtons.Children.Add(confirm); confirmButtons.Children.Add(dismiss);
        confirmation.Children.Add(confirmButtons); footer.Children.Add(confirmation);
        var buttons = new WrapPanel();
        var remove = new Button { Name = "Remove", Content = T("RemoveRecentVault"), Margin = new Thickness(0, 0, 8, 0) };
        var clear = new Button { Name = "Clear", Content = T("ClearRecentVaults"), Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Name = "Save", Content = T("Save"), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true };
        foreach (var button in new[] { remove, clear, save, cancel }) buttons.Children.Add(button);
        footer.Children.Add(buttons);
        var list = new ListBox { Name = "Paths", ItemsSource = session.Items };
        AutomationProperties.SetName(list, T("RecentVaults"));
        layout.Children.Add(list); Content = layout;
        void Update()
        {
            remove.IsEnabled = list.SelectedItem is string;
            clear.IsEnabled = session.Items.Count != 0;
            save.IsEnabled = session.HasChanges;
        }
        list.SelectionChanged += (_, _) => Update();
        remove.Click += (_, _) => { if (list.SelectedItem is string path) session.Remove(path); confirmation.Visibility = Visibility.Collapsed; Update(); };
        clear.Click += (_, _) => { confirmation.Visibility = Visibility.Visible; };
        dismiss.Click += (_, _) => confirmation.Visibility = Visibility.Collapsed;
        confirm.Click += (_, _) => { session.Clear(); confirmation.Visibility = Visibility.Collapsed; Update(); };
        save.Click += (_, _) => { Changes = session.GetChanges(); DialogResult = true; };
        Update();
    }
}
