using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class PrintReportPreviewWindow : Window
{
    private readonly VaultPrintDocument _document;
    public PrintReportPreviewWindow(VaultPrintDocument document)
    {
        InitializeComponent();
        _document = document;
        Title = LocalizationManager.GetString("PrintReportPreviewTitle");
        TxtSummary.Text = LocalizationManager.GetString("PrintReportPreviewSummary", document.EntryCount, document.GroupCount);
        ReportText.Text = document.Text;
        CancelButton.Content = LocalizationManager.GetString("Cancel");
        PrintButton.Content = LocalizationManager.GetString("PrintReportPrint");
        Closed += (_, _) => { ReportText.Clear(); _document.Dispose(); };
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            var flow = new FlowDocument(new Paragraph(new Run(_document.Text)))
            {
                PagePadding = new Thickness(40), FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 9
            };
            try
            {
                flow.PageWidth = dialog.PrintableAreaWidth;
                flow.PageHeight = dialog.PrintableAreaHeight;
                dialog.PrintDocument(((IDocumentPaginatorSource)flow).DocumentPaginator, Title);
            }
            finally { flow.Blocks.Clear(); }
            DialogResult = true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, UiErrorMessages.GetText(exception), LocalizationManager.GetString("OperationFailed"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
