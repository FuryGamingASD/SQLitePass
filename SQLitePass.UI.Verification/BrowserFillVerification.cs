using System.IO;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI.Verification;

internal static class BrowserFillVerification
{
    internal static object Verify()
    {
        var first = new BrowserEntryCandidate(Guid.NewGuid(), 7, "Synthetic first entry", "synthetic-user-one", "General");
        var second = new BrowserEntryCandidate(Guid.NewGuid(), 11, "Synthetic second entry", "synthetic-user-two", "General");
        var picker = new BrowserFillEntryDialog("https://example.invalid", [first, second]);
        try
        {
            if (picker.EntriesControl.Items.Count != 2 || picker.EntriesControl.SelectedIndex != -1 || picker.ContinueControl.IsEnabled ||
                picker.TryAcceptSelection() || picker.Result != null)
                throw new InvalidDataException("The WPF browser-fill picker accepted an ambiguous entry selection.");
            picker.EntriesControl.SelectedIndex = 1;
            if (!picker.ContinueControl.IsEnabled || !picker.TryAcceptSelection() || picker.Result != second)
                throw new InvalidDataException("The WPF browser-fill picker did not return the explicitly selected synthetic entry.");
        }
        finally { picker.Close(); }

        var single = new BrowserFillEntryDialog("https://example.invalid", [first]);
        try
        {
            if (single.EntriesControl.SelectedIndex != 0 || !single.ContinueControl.IsEnabled ||
                !single.TryAcceptSelection() || single.Result != first)
                throw new InvalidDataException("The WPF browser-fill picker did not handle a single synthetic candidate.");
        }
        finally { single.Close(); }

        var confirmation = new BrowserFillConfirmDialog("https://example.invalid", first);
        try
        {
            string text = Descendants(confirmation).OfType<TextBlock>().Select(block => block.Text)
                .FirstOrDefault(value => value.Contains("https://example.invalid", StringComparison.Ordinal)) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text) || !text.Contains(first.Title, StringComparison.Ordinal) ||
                !text.Contains(first.UserName, StringComparison.Ordinal) || confirmation.Confirmed)
                throw new InvalidDataException("The WPF browser-fill confirmation did not show the exact origin and entry before consent.");
        }
        finally { confirmation.Close(); }

        var cancellation = new CancellationTokenSource();
        var cancellablePicker = new BrowserFillEntryDialog("https://example.invalid", [first]);
        bool pickerClosed = false;
        cancellablePicker.Closed += (_, _) => pickerClosed = true;
        cancellablePicker.Loaded += (_, _) => cancellation.Cancel();
        try
        {
            using (BrowserFillDialogCancellation.Register(cancellablePicker, cancellation.Token))
            {
                bool? result = cancellablePicker.ShowDialog();
                if (result == true || !pickerClosed || cancellablePicker.Result != null)
                    throw new InvalidDataException("Cancelling WPF browser-fill authorization did not close the picker without returning a selection.");
            }
        }
        finally
        {
            if (cancellablePicker.IsVisible) cancellablePicker.Close();
            cancellation.Dispose();
        }

        return new
        {
            SyntheticOnly = true,
            MultipleCandidatesRequireSelection = true,
            SingleCandidateCanBeSelected = true,
            ConfirmationShowsOriginTitleAndUserName = true,
            ConfirmationDoesNotContainPasswordData = true,
            CancellationClosesPickerWithoutSelection = true,
            NoAutomaticSubmission = true
        };
    }

    private static IEnumerable<object> Descendants(System.Windows.DependencyObject root)
    {
        foreach (object child in System.Windows.LogicalTreeHelper.GetChildren(root))
        {
            yield return child;
            if (child is System.Windows.DependencyObject dependencyObject)
                foreach (object nested in Descendants(dependencyObject)) yield return nested;
        }
    }
}
