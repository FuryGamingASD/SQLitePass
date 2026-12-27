using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class CsvExportOptionsDialog : Window
{
    public KeePassCsvExportOptions Options { get; private set; } = new();

    public CsvExportOptionsDialog()
    {
        InitializeComponent();
        TxtDescription.Text = LocalizationManager.GetString("CsvExportOptionsDescription");
        ChkGroup.Content = LocalizationManager.GetString("CsvExportIncludeGroup");
        ChkUrl.Content = LocalizationManager.GetString("CsvExportIncludeUrl");
        ChkNotes.Content = LocalizationManager.GetString("CsvExportIncludeNotes");
        ChkCustomFields.Content = LocalizationManager.GetString("CsvExportIncludeCustomFields");
        ChkGroup.IsChecked = ChkUrl.IsChecked = ChkNotes.IsChecked = true;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        Options = new KeePassCsvExportOptions(ChkGroup.IsChecked == true, ChkUrl.IsChecked == true,
            ChkNotes.IsChecked == true, ChkCustomFields.IsChecked == true);
        DialogResult = true;
    }
}
