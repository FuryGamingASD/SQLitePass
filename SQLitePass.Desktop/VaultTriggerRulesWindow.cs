using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

internal sealed class VaultTriggerRulesWindow : Window
{
    private sealed record RuleRow(VaultTriggerRule Rule, string Text);
    private readonly VaultTriggerAutomationService _service;
    private readonly Guid _scopeId;
    private readonly Guid _vaultId;
    private readonly Func<string, string> _text;
    private readonly Func<CancellationToken, Task<int>> _countActiveEntries;
    private readonly TextBox _threshold = new() { Name = "TriggerThreshold", Text = "1", MaxLength = 6, Width = 120 };
    private readonly ListBox _rules = new() { Name = "TriggerRulesList", MinHeight = 120 };
    private readonly ListBox _audit = new() { Name = "TriggerAuditList", MinHeight = 130 };
    private readonly TextBlock _status = new() { Name = "TriggerRulesStatus", TextWrapping = TextWrapping.Wrap, MinHeight = 24 };

    public VaultTriggerRulesWindow(VaultTriggerAutomationService service, Guid scopeId, Guid vaultId,
        Func<string, string> text, Func<CancellationToken, Task<int>> countActiveEntries)
    {
        _service = service;
        _scopeId = scopeId;
        _vaultId = vaultId;
        _text = text;
        _countActiveEntries = countActiveEntries;
        Title = _text("TriggerRulesTitle");
        AutomationProperties.SetName(this, Title);
        Width = 760;
        Height = 620;
        MinWidth = 600;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new StackPanel { Margin = new Avalonia.Thickness(18), Spacing = 10 };
        root.Children.Add(new TextBlock { Text = _text("TriggerRulesDescription"), TextWrapping = TextWrapping.Wrap });
        var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var thresholdLabel = new TextBlock { Text = _text("TriggerRulesThreshold"), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(_threshold, _text("TriggerRulesThreshold"));
        editor.Children.Add(thresholdLabel);
        editor.Children.Add(_threshold);
        editor.Children.Add(CreateButton("TriggerRulesCreate", CreateRule_Click));
        editor.Children.Add(CreateButton("TriggerRulesUpdate", UpdateRule_Click));
        root.Children.Add(editor);

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12 };
        var rulesPanel = new StackPanel { Spacing = 4 };
        rulesPanel.Children.Add(new TextBlock { Text = _text("TriggerRulesTitle"), FontWeight = FontWeight.SemiBold });
        AutomationProperties.SetName(_rules, _text("TriggerRulesTitle"));
        _rules.SelectionChanged += (_, _) =>
        {
            if (_rules.SelectedItem is RuleRow row) _threshold.Text = row.Rule.MinimumActiveEntries.ToString(CultureInfo.InvariantCulture);
        };
        rulesPanel.Children.Add(_rules);
        columns.Children.Add(rulesPanel);
        var auditPanel = new StackPanel { Spacing = 4 };
        auditPanel.Children.Add(new TextBlock { Text = _text("TriggerRulesAuditHeader"), FontWeight = FontWeight.SemiBold });
        AutomationProperties.SetName(_audit, _text("TriggerRulesAuditHeader"));
        auditPanel.Children.Add(_audit);
        Grid.SetColumn(auditPanel, 1);
        columns.Children.Add(auditPanel);
        root.Children.Add(columns);

        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(CreateButton("TriggerRulesToggle", ToggleRule_Click));
        actions.Children.Add(CreateButton("TriggerRulesDelete", DeleteRule_Click));
        actions.Children.Add(CreateButton("TriggerRulesPreview", Preview_Click));
        actions.Children.Add(CreateButton("TriggerRulesRefreshAudit", Refresh_Click));
        var close = CreateButton("TriggerRulesClose", (_, _) => Close());
        close.IsCancel = true;
        actions.Children.Add(close);
        root.Children.Add(actions);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        root.Children.Add(_status);
        Content = root;
        RefreshLists();
    }

    private Button CreateButton(string key, EventHandler<RoutedEventArgs> click)
    {
        var button = new Button { Name = key, Content = _text(key), Margin = new Avalonia.Thickness(3), Padding = new Avalonia.Thickness(8, 5) };
        AutomationProperties.SetName(button, _text(key));
        button.Click += click;
        return button;
    }

    private void CreateRule_Click(object? sender, RoutedEventArgs e)
    {
        if (!TryReadThreshold(out int threshold)) return;
        try { _service.CreateRule(_scopeId, _vaultId, threshold); _status.Text = ""; RefreshLists(); }
        catch (Exception exception) when (IsSettingsFailure(exception) || exception is InvalidOperationException or ArgumentException)
        { _status.Text = _text("TriggerRulesSaveFailed"); }
    }

    private void UpdateRule_Click(object? sender, RoutedEventArgs e)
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

    private void ToggleRule_Click(object? sender, RoutedEventArgs e)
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

    private async void DeleteRule_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedRule() is not { } rule) { _status.Text = _text("TriggerRulesNoSelection"); return; }
        if (!await ConfirmAsync(_text("TriggerRulesTitle"), _text("TriggerRulesDeleteConfirm"))) return;
        try { _service.DeleteRule(_scopeId, _vaultId, rule.Id); _status.Text = ""; RefreshLists(); }
        catch (Exception exception) when (IsSettingsFailure(exception) || exception is InvalidOperationException or ArgumentException)
        { _status.Text = _text("TriggerRulesSaveFailed"); }
    }

    private async void Preview_Click(object? sender, RoutedEventArgs e)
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

    private void Refresh_Click(object? sender, RoutedEventArgs e) => RefreshLists(SelectedRule()?.Id);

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

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var dialog = new Window { Title = title, Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var content = new StackPanel { Margin = new Avalonia.Thickness(18), Spacing = 12 };
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var accept = new Button { Content = _text("Yes"), IsDefault = true };
        var cancel = new Button { Content = _text("Cancel"), IsCancel = true };
        accept.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);
        buttons.Children.Add(accept);
        buttons.Children.Add(cancel);
        content.Children.Add(buttons);
        dialog.Content = content;
        return await dialog.ShowDialog<bool>(this);
    }

    private static bool IsSettingsFailure(Exception exception) => exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException;
}
