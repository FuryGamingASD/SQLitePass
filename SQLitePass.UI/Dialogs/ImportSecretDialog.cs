using System.Windows;
using System.Windows.Controls;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class ImportSecretDialog : Window
{
    public string Password { get; private set; } = "";
    public string? KeyFilePath { get; private set; }

    public ImportSecretDialog(string title, bool allowKeyFile)
    {
        Title = title; Width = 440; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        var panel = new StackPanel { Margin = new Thickness(20) };
        var label = new TextBlock(); label.SetResourceReference(TextBlock.TextProperty, "KdbxSourcePassword"); panel.Children.Add(label);
        var password = new PasswordBox { Margin = new Thickness(0, 6, 0, 12) };
        password.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "KdbxSourcePassword"); panel.Children.Add(password);
        TextBox? keyPath = null;
        if (allowKeyFile)
        {
            var keyLabel = new TextBlock(); keyLabel.SetResourceReference(TextBlock.TextProperty, "KdbxSourceKeyFile"); panel.Children.Add(keyLabel);
            var row = new DockPanel(); keyPath = new TextBox(); var browse = new Button { Margin = new Thickness(8, 0, 0, 0) };
            browse.SetResourceReference(ContentControl.ContentProperty, "Browse"); DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse); row.Children.Add(keyPath); panel.Children.Add(row);
            browse.Click += (_, _) => { var picker = new Microsoft.Win32.OpenFileDialog(); if (picker.ShowDialog(this) == true) keyPath.Text = picker.FileName; };
        }
        var accept = new Button { IsDefault = true, Margin = new Thickness(0, 12, 0, 0) };
        accept.SetResourceReference(ContentControl.ContentProperty, "KdbxContinue");
        accept.Click += (_, _) => { Password = password.Password; KeyFilePath = string.IsNullOrWhiteSpace(keyPath?.Text) ? null : keyPath.Text.Trim(); DialogResult = true; };
        panel.Children.Add(accept); Content = panel; Closed += (_, _) => password.Clear();
    }
}
