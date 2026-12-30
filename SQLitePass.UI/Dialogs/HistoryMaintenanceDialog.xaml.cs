using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class HistoryMaintenanceDialog : Window
{
    public HistoryMaintenanceDialog(int days = 365)
    {
        InitializeComponent();
        TxtDescription.Text = LocalizationManager.GetString("HistoryMaintenanceDescription");
        TxtDaysLabel.Text = LocalizationManager.GetString("HistoryMaintenanceDaysLabel");
        TxtWarning.Text = LocalizationManager.GetString("HistoryMaintenanceWarning");
        DaysValue = days;
        TxtDays.Text = days.ToString(CultureInfo.InvariantCulture);
        AutomationProperties.SetName(TxtDays, TxtDaysLabel.Text);
    }

    public int DaysValue { get; private set; } = 365;

    private void Run_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TxtDays.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days is < 0 or > 365_000)
        {
            TxtValidation.Text = LocalizationManager.GetString("HistoryMaintenanceInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDays.Focus();
            return;
        }

        DaysValue = days;
        DialogResult = true;
    }
}
