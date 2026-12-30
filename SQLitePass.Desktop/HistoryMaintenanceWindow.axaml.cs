using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SQLitePass.Desktop;

public sealed partial class HistoryMaintenanceWindow : Window
{
    private readonly Func<string, object[], string> _text;

    public HistoryMaintenanceWindow() : this((key, _) => key) { }

    internal HistoryMaintenanceWindow(Func<string, object[], string> text, int days = 365)
    {
        _text = text;
        InitializeComponent();
        Title = Heading.Text = text("HistoryMaintenanceTitle", []);
        AutomationProperties.SetName(this, Heading.Text);
        Description.Text = text("HistoryMaintenanceDescription", []);
        DaysLabel.Text = text("HistoryMaintenanceDaysLabel", []);
        Warning.Text = text("HistoryMaintenanceWarning", []);
        DaysValue = days;
        Days.Text = days.ToString(CultureInfo.InvariantCulture);
        Cancel.Content = text("Cancel", []);
        Run.Content = text("HistoryMaintenanceRun", []);
        AutomationProperties.SetName(Days, DaysLabel.Text);
    }

    internal int DaysValue { get; private set; } = 365;

    private void Run_Click(object? sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Days.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days is < 0 or > 365_000)
        {
            Validation.Text = _text("HistoryMaintenanceInvalid", []);
            Validation.IsVisible = true;
            Days.Focus();
            return;
        }

        DaysValue = days;
        Close(true);
    }
}
