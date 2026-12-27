using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class CsvExportOptionsWindow : Window
{
    public KeePassCsvExportOptions Options { get; private set; } = new();

    public CsvExportOptionsWindow() : this(key => key) { }

    internal CsvExportOptionsWindow(Func<string, string> text)
    {
        InitializeComponent();
        Title = text("CsvExportOptionsTitle");
        Description.Text = text("CsvExportOptionsDescription");
        IncludeGroup.Content = text("CsvExportIncludeGroup");
        IncludeUrl.Content = text("CsvExportIncludeUrl");
        IncludeNotes.Content = text("CsvExportIncludeNotes");
        IncludeCustomFields.Content = text("CsvExportIncludeCustomFields");
        Cancel.Content = text("Cancel");
        Apply.Content = text("CsvExportOptionsApply");
        IncludeGroup.IsChecked = IncludeUrl.IsChecked = IncludeNotes.IsChecked = true;
        IncludeCustomFields.IsChecked = false;
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        Options = new KeePassCsvExportOptions(IncludeGroup.IsChecked == true, IncludeUrl.IsChecked == true,
            IncludeNotes.IsChecked == true, IncludeCustomFields.IsChecked == true);
        Close(true);
    }
}
