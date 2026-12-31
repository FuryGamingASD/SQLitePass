using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed record BrowserFillCandidateChoice(BrowserEntryCandidate Candidate)
{
    public string Label => string.IsNullOrEmpty(Candidate.UserName)
        ? $"{Candidate.Title} — {Candidate.GroupName}"
        : $"{Candidate.Title} — {Candidate.UserName} ({Candidate.GroupName})";

    public override string ToString() => Label;
}

internal sealed class BrowserFillEntryDialog : Window
{
    internal BrowserEntryCandidate? Result { get; private set; }
    internal ComboBox EntriesControl { get; }
    internal Button ContinueControl { get; }

    internal BrowserFillEntryDialog(string origin, IReadOnlyList<BrowserEntryCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        SetResourceReference(TitleProperty, "BrowserFillTitle");
        Width = 540;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");

        var panel = new StackPanel { Margin = new Thickness(24) };
        var instructions = new TextBlock
        {
            Text = LocalizationManager.GetString("BrowserFillInstructions"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14
        };
        instructions.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        panel.Children.Add(instructions);

        var requestedOrigin = new TextBlock
        {
            Text = LocalizationManager.GetString("BrowserFillOrigin", origin),
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 12, 0, 12)
        };
        requestedOrigin.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        panel.Children.Add(requestedOrigin);

        var entryLabel = new TextBlock { Text = LocalizationManager.GetString("BrowserFillSelect") };
        entryLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        panel.Children.Add(entryLabel);

        var entries = EntriesControl = new ComboBox
        {
            Name = "BrowserFillEntries",
            MinHeight = 38,
            ItemsSource = candidates.Select(candidate => new BrowserFillCandidateChoice(candidate)).ToArray(),
            SelectedIndex = candidates.Count == 1 ? 0 : -1,
            Margin = new Thickness(0, 4, 0, 0)
        };
        panel.Children.Add(entries);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };
        var cancelButton = new Button { IsCancel = true, Margin = new Thickness(0, 0, 12, 0), MinWidth = 88 };
        cancelButton.SetResourceReference(ContentControl.ContentProperty, "Cancel");
        var continueButton = ContinueControl = new Button
        {
            Name = "BrowserFillContinue",
            IsDefault = true,
            MinWidth = 88,
            IsEnabled = entries.SelectedItem is BrowserFillCandidateChoice
        };
        entries.SelectionChanged += (_, _) => continueButton.IsEnabled = entries.SelectedItem is BrowserFillCandidateChoice;
        continueButton.SetResourceReference(ContentControl.ContentProperty, "BrowserFillContinue");
        continueButton.Click += (_, _) =>
        {
            if (TryAcceptSelection()) DialogResult = true;
        };
        buttons.Children.Add(cancelButton);
        buttons.Children.Add(continueButton);
        panel.Children.Add(buttons);
        Content = panel;

        Closed += (_, _) => entries.ItemsSource = null;
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
    }

    internal bool TryAcceptSelection()
    {
        if (EntriesControl.SelectedItem is not BrowserFillCandidateChoice choice) return false;
        Result = choice.Candidate;
        return true;
    }
}

internal sealed class BrowserFillConfirmDialog : Window
{
    internal bool Confirmed { get; private set; }
    internal BrowserFillConfirmDialog(string origin, BrowserEntryCandidate candidate)
    {
        SetResourceReference(TitleProperty, "BrowserFillTitle");
        Width = 540;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");

        var panel = new StackPanel { Margin = new Thickness(24) };
        var message = new TextBlock
        {
            Text = LocalizationManager.GetString("BrowserFillConfirm", origin, candidate.Title, candidate.UserName),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14
        };
        message.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        panel.Children.Add(message);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };
        var cancelButton = new Button { IsCancel = true, Margin = new Thickness(0, 0, 12, 0), MinWidth = 88 };
        cancelButton.SetResourceReference(ContentControl.ContentProperty, "Cancel");
        var allowButton = new Button { IsDefault = true, MinWidth = 88 };
        allowButton.SetResourceReference(ContentControl.ContentProperty, "BrowserFillContinue");
        allowButton.Click += (_, _) =>
        {
            Confirmed = true;
            DialogResult = true;
        };
        buttons.Children.Add(cancelButton);
        buttons.Children.Add(allowButton);
        panel.Children.Add(buttons);
        Content = panel;

        Closed += (_, _) => message.Text = string.Empty;
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
    }
}

internal static class BrowserFillDialogCancellation
{
    internal static CancellationTokenRegistration Register(Window dialog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        return cancellationToken.Register(() =>
        {
            System.Windows.Threading.Dispatcher dispatcher = dialog.Dispatcher;
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
            _ = dispatcher.BeginInvoke(new Action(() =>
            {
                if (dialog.IsVisible) dialog.Close();
            }));
        });
    }
}
