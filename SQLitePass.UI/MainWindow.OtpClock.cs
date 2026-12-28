using System.Windows;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI;

public partial class MainWindow
{
    private void OtpClock_Click(object sender, RoutedEventArgs e)
    {
        new OtpClockDialog { Owner = this }.ShowDialog();
    }
}
