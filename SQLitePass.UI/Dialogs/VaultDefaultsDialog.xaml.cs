using System.Windows;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class VaultDefaultsDialog : Window
{
    public VaultDefaultsDialog(string defaultUserName)
    {
        InitializeComponent();
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
        TxtDefaultUserName.Text = defaultUserName;
        TxtDefaultUserName.SelectAll();
    }

    public string DefaultUserName => TxtDefaultUserName.Text;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (TxtDefaultUserName.Text.Length > 1024)
        {
            TxtValidation.Text = LocalizationManager.GetString("VaultDefaultUserNameInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDefaultUserName.Focus();
            return;
        }
        DialogResult = true;
    }
}
