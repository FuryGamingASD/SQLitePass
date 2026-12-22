using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class CustomIconMaintenanceWindow : Window
{
    private readonly Func<string, object[], string> _text;
    private readonly List<(Guid Uuid, CheckBox CheckBox)> _choices = [];

    public CustomIconMaintenanceWindow() : this(new CustomIconMaintenanceReport([]), (key, _) => key) { }

    internal CustomIconMaintenanceWindow(CustomIconMaintenanceReport report, Func<string, object[], string> text)
    {
        ArgumentNullException.ThrowIfNull(report);
        _text = text;
        InitializeComponent();
        Title = Heading.Text = text("CustomIconMaintenanceTitle", []);
        AutomationProperties.SetName(this, Heading.Text);
        Description.Text = text("CustomIconMaintenanceDescription", []);
        Summary.Text = text("CustomIconMaintenanceSummary", [report.Items.Count, report.Unreferenced.Count,
            report.Items.Count - report.Unreferenced.Count]);
        DaysLabel.Text = text("CustomIconMaintenanceDaysLabel", []);
        Warning.Text = text("CustomIconMaintenanceWarning", []);
        Cancel.Content = text("Cancel", []);
        Prune.Content = text("CustomIconMaintenancePrune", []);
        Remove.Content = text("CustomIconMaintenanceRemove", []);
        AutomationProperties.SetName(IconList, text("CustomIconMaintenanceList", []));

        foreach (var item in report.Unreferenced)
        {
            string label = string.IsNullOrWhiteSpace(item.Name) ? item.Uuid.ToString() : item.Name;
            var checkBox = new CheckBox { Content = label, Margin = new Avalonia.Thickness(4, 2) };
            IconList.Items.Add(checkBox);
            _choices.Add((item.Uuid, checkBox));
        }

        if (_choices.Count == 0)
        {
            Remove.IsEnabled = false;
            Prune.IsEnabled = false;
            Validation.Text = text("CustomIconMaintenanceNoUnused", []);
            Validation.IsVisible = true;
        }
    }

    internal CustomIconMaintenanceAction Action { get; private set; }
    internal IReadOnlyList<Guid> SelectedUuids => _choices.Where(choice => choice.CheckBox.IsChecked == true).Select(choice => choice.Uuid).ToArray();
    internal int DaysValue { get; private set; } = 365;

    private bool TryReadDays()
    {
        if (!int.TryParse(Days.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days is < 1 or > 365_000)
        {
            Validation.Text = _text("CustomIconMaintenanceInvalid", []);
            Validation.IsVisible = true;
            Days.Focus();
            return false;
        }

        DaysValue = days;
        return true;
    }

    private void Remove_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedUuids.Count == 0)
        {
            Validation.Text = _text("CustomIconMaintenanceSelect", []);
            Validation.IsVisible = true;
            return;
        }

        Action = CustomIconMaintenanceAction.RemoveSelected;
        Close(true);
    }

    private void Prune_Click(object? sender, RoutedEventArgs e)
    {
        if (!TryReadDays()) return;
        Action = CustomIconMaintenanceAction.PruneOlderThan;
        Close(true);
    }
}

public enum CustomIconMaintenanceAction
{
    RemoveSelected,
    PruneOlderThan
}
