using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class CustomIconMaintenanceDialog : Window
{
    private readonly List<(Guid Uuid, CheckBox CheckBox)> _choices = [];

    public CustomIconMaintenanceDialog(CustomIconMaintenanceReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        InitializeComponent();
        Title = LocalizationManager.GetString("CustomIconMaintenanceTitle");
        TxtDescription.Text = LocalizationManager.GetString("CustomIconMaintenanceDescription");
        TxtSummary.Text = LocalizationManager.GetString("CustomIconMaintenanceSummary", report.Items.Count, report.Unreferenced.Count,
            report.Items.Count - report.Unreferenced.Count);
        TxtDaysLabel.Text = LocalizationManager.GetString("CustomIconMaintenanceDaysLabel");
        TxtWarning.Text = LocalizationManager.GetString("CustomIconMaintenanceWarning");
        AutomationProperties.SetName(IconList, LocalizationManager.GetString("CustomIconMaintenanceList"));

        foreach (var item in report.Unreferenced)
        {
            string label = string.IsNullOrWhiteSpace(item.Name) ? item.Uuid.ToString() : item.Name;
            var checkBox = new CheckBox { Content = label, Margin = new Thickness(4, 2, 4, 2) };
            IconList.Items.Add(checkBox);
            _choices.Add((item.Uuid, checkBox));
        }

        if (_choices.Count == 0)
        {
            BtnRemove.IsEnabled = false;
            BtnPrune.IsEnabled = false;
            TxtValidation.Text = LocalizationManager.GetString("CustomIconMaintenanceNoUnused");
            TxtValidation.Visibility = Visibility.Visible;
        }
    }

    public CustomIconMaintenanceDialog() : this(new CustomIconMaintenanceReport([])) { }

    public CustomIconMaintenanceAction Action { get; private set; }
    public IReadOnlyList<Guid> SelectedUuids => _choices.Where(choice => choice.CheckBox.IsChecked == true).Select(choice => choice.Uuid).ToArray();
    public int DaysValue { get; private set; } = 365;

    private bool TryReadDays()
    {
        if (!int.TryParse(TxtDays.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days is < 1 or > 365_000)
        {
            TxtValidation.Text = LocalizationManager.GetString("CustomIconMaintenanceInvalid");
            TxtValidation.Visibility = Visibility.Visible;
            TxtDays.Focus();
            return false;
        }

        DaysValue = days;
        return true;
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedUuids.Count == 0)
        {
            TxtValidation.Text = LocalizationManager.GetString("CustomIconMaintenanceSelect");
            TxtValidation.Visibility = Visibility.Visible;
            return;
        }

        Action = CustomIconMaintenanceAction.RemoveSelected;
        DialogResult = true;
    }

    private void Prune_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadDays()) return;
        Action = CustomIconMaintenanceAction.PruneOlderThan;
        DialogResult = true;
    }
}

public enum CustomIconMaintenanceAction
{
    RemoveSelected,
    PruneOlderThan
}
