using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

internal sealed record BrowserFillCandidateChoice(BrowserEntryCandidate Candidate)
{
    public string Label => string.IsNullOrEmpty(Candidate.UserName)
        ? $"{Candidate.Title} — {Candidate.GroupName}"
        : $"{Candidate.Title} — {Candidate.UserName} ({Candidate.GroupName})";

    public override string ToString() => Label;
}

public sealed partial class BrowserFillDialog : Window
{
    private readonly Func<string, object[], string> _text;
    internal BrowserEntryCandidate? Result { get; private set; }

    public BrowserFillDialog() : this("https://example.com", [], (key, _) => key) { }

    internal BrowserFillDialog(string origin, IReadOnlyList<BrowserEntryCandidate> candidates,
        Func<string, object[], string> text)
    {
        _text = text ?? throw new ArgumentNullException(nameof(text));
        ArgumentNullException.ThrowIfNull(candidates);
        InitializeComponent();
        Title = text("BrowserFillTitle", []);
        Instructions.Text = text("BrowserFillInstructions", []);
        Origin.Text = text("BrowserFillOrigin", [origin]);
        EntryLabel.Text = text("BrowserFillSelect", []);
        CancelButton.Content = text("Cancel", []);
        ContinueButton.Content = text("BrowserFillContinue", []);
        Entries.ItemsSource = candidates.Select(candidate => new BrowserFillCandidateChoice(candidate)).ToArray();
        Entries.SelectedIndex = candidates.Count == 1 ? 0 : -1;
        ContinueButton.IsEnabled = Entries.SelectedItem is BrowserFillCandidateChoice;
        Entries.SelectionChanged += (_, _) => ContinueButton.IsEnabled = Entries.SelectedItem is BrowserFillCandidateChoice;
        Closed += (_, _) => Entries.ItemsSource = null;
    }

    private void Continue_Click(object? sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is not BrowserFillCandidateChoice choice) return;
        Result = choice.Candidate;
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
