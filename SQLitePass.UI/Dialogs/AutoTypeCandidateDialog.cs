using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class AutoTypeCandidateDialog : Window
{
    private sealed record Item(AutoTypeCandidate Candidate, string Label)
    {
        public override string ToString() => Label;
    }

    public AutoTypeCandidate? Result { get; private set; }

    public AutoTypeCandidateDialog(IReadOnlyList<AutoTypeCandidate> candidates, bool templates = false,
        Func<AutoTypeCandidate, string>? formatCandidate = null)
    {
        string T(string key) => LocalizationManager.GetString(key);
        Title = T(templates ? "TemplateChooseEntry" : "AutoTypeChooseEntry"); Width = 620; Height = 440; MinWidth = 420; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
        var all = candidates.Select(c => new Item(c, formatCandidate?.Invoke(c) ?? AutoTypeCandidatePresentation.Label(c))).ToArray();
        var filter = new TextBox { Name = "CandidateFilter", MaxLength = 256, IsUndoEnabled = false };
        var list = new ListBox { Name = "CandidateList", ItemsSource = all };
        var accept = new Button { Content = T(templates ? "TemplateChooseAction" : "AutoTypeChooseAction"), IsEnabled = false, IsDefault = true };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true };
        filter.TextChanged += (_, _) =>
        {
            string query = filter.Text?.Trim() ?? "";
            list.SelectedItem = null;
            list.ItemsSource = all.Where(item => item.Label.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        };
        list.SelectionChanged += (_, _) => accept.IsEnabled = list.SelectedItem is Item;
        accept.Click += (_, _) =>
        {
            if (list.SelectedItem is not Item item) return;
            Result = item.Candidate;
            DialogResult = true;
        };

        var header = new StackPanel { Margin = new Thickness(12) };
        header.Children.Add(new TextBlock { Text = T(templates ? "TemplateFilter" : "AutoTypeFilterCandidates") }); header.Children.Add(filter);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
        buttons.Children.Add(cancel); buttons.Children.Add(accept);
        var layout = new DockPanel();
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        layout.Children.Add(list); Content = layout;
        Closed += (_, _) => { filter.Clear(); list.ItemsSource = null; };
    }
}
