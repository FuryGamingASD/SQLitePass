using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.Core.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class VaultTriggerRulesWindow : Window
{
    private sealed record RuleRow(VaultTriggerRule Rule, string Text);

    private readonly VaultTriggerAutomationService _service;
    private readonly Guid _scopeId;
    private readonly Guid _vaultId;
    private readonly Func<string, string> _text;
    private readonly Func<CancellationToken, Task<int>> _countActiveEntries;
    private readonly Func<bool> _confirmDelete;
    private readonly TextBox _threshold = new() { Name = "TriggerThreshold", Text = "1", MinWidth = 100, MaxLength = 6 };
    private readonly ListBox _rules = new() { Name = "TriggerRulesList", MinHeight = 120 };
    private readonly ListBox _audit = new() { Name = "TriggerAuditList", MinHeight = 140 };
    private readonly TextBlock _status = new() { Name = "TriggerRulesStatus", TextWrapping = TextWrapping.Wrap, MinHeight = 24 };

    public VaultTriggerRulesWindow(VaultTriggerAutomationService service, Guid scopeId, Guid vaultId,
        Func<string, string> text, Func<CancellationToken, Task<int>> countActiveEntries,
        Func<bool>? confirmDelete = null)
    {
        _service = service;
        _scopeId = scopeId;
        _vaultId = vaultId;
        _text = text;
        _countActiveEntries = countActiveEntries;
        _confirmDelete = confirmDelete ?? (() => MessageBox.Show(this, _text("TriggerRulesDeleteConfirm"), Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        Title = _text("TriggerRulesTitle");
        AutomationProperties.SetName(this, Title);
        Width = 760;
        Height = 620;
        MinWidth = 600;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var description = new TextBlock { Text = _text("TriggerRulesDescription"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        Grid.SetRow(description, 0);
        root.Children.Add(description);

        var editor = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var thresholdLabel = new TextBlock { Text = _text("TriggerRulesThreshold"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        AutomationProperties.SetName(_threshold, _text("TriggerRulesThreshold"));
        editor.Children.Add(thresholdLabel);
        editor.Children.Add(_threshold);
        editor.Children.Add(Button("TriggerRulesCreate", CreateRule_Click));
        editor.Children.Add(Button("TriggerRulesUpdate", UpdateRule_Click));
        Grid.SetRow(editor, 1);
        root.Children.Add(editor);

        var columns = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var rulePanel = new DockPanel { Margin = new Thickness(0, 0, 8, 0) };
        var ruleHeading = new TextBlock { Text = _text("TriggerRulesTitle"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) };
        DockPanel.SetDock(ruleHeading, Dock.Top);
        rulePanel.Children.Add(ruleHeading);
        AutomationProperties.SetName(_rules, _text("TriggerRulesTitle"));
        _rules.DisplayMemberPath = nameof(RuleRow.Text);
        _rules.SelectionChanged += (_, _) =>
        {
            if (_rules.SelectedItem is RuleRow row) _threshold.Text = row.Rule.MinimumActiveEntries.ToString(CultureInfo.InvariantCulture);
        };
        rulePanel.Children.Add(_rules);
        Grid.SetColumn(rulePanel, 0);
        columns.Children.Add(rulePanel);

        var auditPanel = new DockPanel { Margin = new Thickness(8, 0, 0, 0) };
        var auditHeading = new TextBlock { Text = _text("TriggerRulesAuditHeader"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) };
        DockPanel.SetDock(auditHeading, Dock.Top);
        auditPanel.Children.Add(auditHeading);
        AutomationProperties.SetName(_audit, _text("TriggerRulesAuditHeader"));
        auditPanel.Children.Add(_audit);
        Grid.SetColumn(auditPanel, 1);
        columns.Children.Add(auditPanel);
        Grid.SetRow(columns, 2);
        root.Children.Add(columns);

        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        actions.Children.Add(Button("TriggerRulesToggle", ToggleRule_Click));
        actions.Children.Add(Button("TriggerRulesDelete", DeleteRule_Click));
        actions.Children.Add(Button("TriggerRulesPreview", Preview_Click));
        actions.Children.Add(Button("TriggerRulesRefreshAudit", Refresh_Click));
        var close = new Button { Content = _text("TriggerRulesClose"), IsCancel = true, MinWidth = 84, Margin = new Thickness(4) };
        AutomationProperties.SetName(close, _text("TriggerRulesClose"));
        actions.Children.Add(close);
        Grid.SetRow(actions, 3);
        root.Children.Add(actions);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        Grid.SetRow(_status, 4);
        root.Children.Add(_status);
        Content = root;
        RefreshLists();
    }

    private Button Button(string key, RoutedEventHandler handler)
    {
        var button = new Button { Name = key, Content = _text(key), MinWidth = 84, Margin = new Thickness(4), Padding = new Thickness(8, 5, 8, 5) };
        AutomationProperties.SetName(button, _text(key));
        button.Click += handler;
        return button;
    }

    private void CreateRule_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadThreshold(out int threshold)) return;
        try { _service.CreateRule(_scopeId, _vaultId, threshold); _status.Text = ""; RefreshLists(); }
        catch (Exception exception) when (IsSettingsFailure(exception) || exception is InvalidOperationException or ArgumentException)
        { _status.Text = _text("TriggerRulesSaveFailed"); }
    }

    private void UpdateRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRule() is not { } rule || !TryReadThreshold(out int threshold)) return;
        try
        {
            if (_service.UpdateRule(_scopeId, _vaultId, rule.Id, threshold)) _status.Text = "";
            else _status.Text = _text("TriggerRulesNoSelection");
            RefreshLists(rule.Id);
        }
        catch (Exception exception) when (IsSettingsFailure(exception) || exception is InvalidOperationException or ArgumentException)
        { _status.Text = _text("TriggerRulesSaveFailed"); }
    }

    private void ToggleRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRule() is not { } rule) { _status.Text = _text("TriggerRulesNoSelection"); return; }
        try
        {
            if (!_service.SetEnabled(_scopeId, _vaultId, rule.Id, !rule.Enabled)) _status.Text = _text("TriggerRulesNoSelection");
            else _status.Text = "";
            RefreshLists(rule.Id);
        }
        catch (Exception exception) when (IsSettingsFailure(exception) || exception is InvalidOperationException or ArgumentException)
        { _status.Text = _text("TriggerRulesSaveFailed"); }
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRule() is not { } rule) { _status.Text = _text("TriggerRulesNoSelection"); return; }
        if (!_confirmDelete()) return;
        try { _service.DeleteRule(_scopeId, _vaultId, rule.Id); _status.Text = ""; RefreshLists(); }
        catch (Exception exception) when (IsSettingsFailure(exception) || exception is InvalidOperationException or ArgumentException)
        { _status.Text = _text("TriggerRulesSaveFailed"); }
    }

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRule() is not { } rule) { _status.Text = _text("TriggerRulesNoSelection"); return; }
        try
        {
            int count = await _countActiveEntries(CancellationToken.None);
            _status.Text = _service.Preview(_scopeId, _vaultId, rule.Id, count)
                ? _text("TriggerRulesPreviewTrue") : _text("TriggerRulesPreviewFalse");
        }
        catch (Exception exception) when (IsSettingsFailure(exception) || exception is InvalidOperationException or System.Security.Cryptography.CryptographicException)
        { _status.Text = _text("TriggerRulesPreviewUnavailable"); }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshLists(SelectedRule()?.Id);

    private bool TryReadThreshold(out int threshold)
    {
        if (int.TryParse(_threshold.Text, NumberStyles.None, CultureInfo.InvariantCulture, out threshold) && threshold is >= 0 and <= 100_000) return true;
        _status.Text = _text("TriggerRulesInvalidThreshold");
        _threshold.Focus();
        _threshold.SelectAll();
        return false;
    }

    private VaultTriggerRule? SelectedRule() => _rules.SelectedItem is RuleRow row ? row.Rule : null;

    private void RefreshLists(Guid? selectedId = null)
    {
        _rules.ItemsSource = _service.GetRules(_scopeId, _vaultId).Select(rule => new RuleRow(rule,
            $"{rule.Id:N} · {_text(rule.Enabled ? "TriggerRulesEnabled" : "TriggerRulesDisabled")} · {rule.MinimumActiveEntries}")).ToArray();
        if (selectedId is { } id) _rules.SelectedItem = _rules.Items.Cast<RuleRow>().FirstOrDefault(row => row.Rule.Id == id);
        _audit.ItemsSource = _service.GetRecentAudit(_scopeId, _vaultId).Select(record =>
            $"{record.TimestampUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)} · {record.Id:N} · {record.RuleId:N} · {_text("TriggerAudit" + record.Outcome)}").ToArray();
    }

    private static bool IsSettingsFailure(Exception exception) => exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException;
}
