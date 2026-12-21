using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SQLitePass.Desktop;

public sealed partial class VaultDefaultsWindow : Window
{
    private readonly Func<string, object[], string> _text;

    public VaultDefaultsWindow() : this(string.Empty, (key, _) => key) { }

    internal VaultDefaultsWindow(string defaultUserName, Func<string, object[], string> text)
    {
        _text = text;
        InitializeComponent();
        Title = Heading.Text = text("VaultDefaultUserNameTitle", []);
        Description.Text = text("VaultDefaultUserNameDescription", []);
        UserNameLabel.Text = text("VaultDefaultUserNameLabel", []);
        AutomationProperties.SetName(DefaultUserName, UserNameLabel.Text);
        DefaultUserName.Text = defaultUserName;
        Cancel.Content = text("Cancel", []);
        Save.Content = text("Save", []);
    }

    internal string Value => DefaultUserName.Text ?? string.Empty;

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (Value.Length > 1024)
        {
            Validation.Text = _text("VaultDefaultUserNameInvalid", []);
            Validation.IsVisible = true;
            DefaultUserName.Focus();
            return;
        }
        Close(true);
    }
}
