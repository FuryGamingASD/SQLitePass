using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

public sealed partial class EntryEditor
{
    private void InitializeCustomFields()
    {
        FieldNameLabel.Text = _text("FieldName", []);
        FieldValueLabel.Text = _text("FieldValue", []);
        FieldProtected.Content = _text("FieldMask", []);
        AddField.Content = _text("AddField", []);
        SaveField.Content = _text("SaveField", []);
        RemoveField.Content = _text("RemoveField", []);
        ConfigureTimeOtp.Content = _text("ConfigureTimeOtp", []);
        ConfigureHmacOtp.Content = _text("ConfigureHmacOtp", []);
        CustomFields.ItemsSource = _draft.CustomFields;
        RemoveField.IsEnabled = false;
    }

    private void CustomFields_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        HideSensitiveValue();
        var field = CustomFields.SelectedItem as PwCustomField;
        FieldName.Text = field?.Key ?? "";
        FieldValue.Text = field?.Value ?? "";
        FieldProtected.IsChecked = field?.IsProtected ?? true;
        RemoveField.IsEnabled = field != null;
    }

    private void AddField_Click(object? sender, RoutedEventArgs e)
    {
        if (!CommitField()) return;
        CustomFields.SelectedItem = null;
        FieldName.Clear();
        FieldValue.Clear();
        FieldProtected.IsChecked = true;
        FieldName.Focus();
    }

    private void SaveField_Click(object? sender, RoutedEventArgs e) => CommitField();

    private bool HasUncommittedField()
    {
        var field = CustomFields.SelectedItem as PwCustomField;
        return (FieldName.Text?.Trim() ?? "") != (field?.Key ?? "") ||
            (FieldValue.Text ?? "") != (field?.Value ?? "") ||
            (FieldProtected.IsChecked == true) != (field?.IsProtected ?? true);
    }

    private bool CommitField()
    {
        var selected = CustomFields.SelectedItem as PwCustomField;
        string name = FieldName.Text?.Trim() ?? "";
        string value = FieldValue.Text ?? "";
        if (selected == null && name.Length == 0 && value.Length == 0) return true;
        if (name.Length == 0)
        {
            ShowValidation("FieldNameRequired");
            FieldName.Focus();
            return false;
        }

        if (HasUncommittedField()) MarkEdited();
        var field = selected ?? new PwCustomField { EntryId = _draft.Id };
        field.Key = name;
        field.Value = value;
        field.IsProtected = FieldProtected.IsChecked == true;
        if (selected == null)
        {
            _draft.CustomFields.Add(field);
            CustomFields.SelectedItem = field;
        }
        ValidationMessage.IsVisible = false;
        return true;
    }

    private void RemoveField_Click(object? sender, RoutedEventArgs e)
    {
        if (CustomFields.SelectedItem is not PwCustomField field) return;
        field.Value = "";
        _draft.CustomFields.Remove(field);
        MarkEdited();
        CustomFields.SelectedItem = null;
        FieldName.Clear();
        FieldValue.Clear();
    }

    private async void ConfigureTimeOtp_Click(object? sender, RoutedEventArgs e) => await ConfigureTimeOtpAsync();

    internal async Task ConfigureTimeOtpAsync()
    {
        if (_closed || _readOnly || _busy || _confirmation != null || !CommitField()) return;
        var dialog = new TimeOtpSettingsDialog(_draft, _text);
        if (Owner is VaultWindow window) window.ProtectDialog(dialog);
        _confirmation = dialog;
        bool transferred = false;
        try
        {
            if (!await dialog.ShowDialog<bool>(this) || _closed) return;
            PwCustomField[] configured = dialog.TakeFields();
            transferred = true;
            foreach (var existing in _draft.CustomFields.Where(IsTimeOtpField).ToArray())
            {
                existing.Value = "";
                _draft.CustomFields.Remove(existing);
            }
            foreach (var field in configured)
            {
                field.EntryId = _draft.Id;
                _draft.CustomFields.Add(field);
            }
            MarkEdited();
            CustomFields.SelectedItem = configured[0];
        }
        finally
        {
            if (!transferred) dialog.DiscardFields();
            _confirmation = null;
        }
    }

    private static bool IsTimeOtpField(PwCustomField field) =>
        field.Key.Equals("TimeOtp-Secret", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("TimeOtp-Secret-Hex", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("TimeOtp-Secret-Base32", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("TimeOtp-Secret-Base64", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("TimeOtp-Length", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("TimeOtp-Period", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("TimeOtp-Algorithm", StringComparison.OrdinalIgnoreCase);

    private async void ConfigureHmacOtp_Click(object? sender, RoutedEventArgs e) => await ConfigureHmacOtpAsync();

    internal async Task ConfigureHmacOtpAsync()
    {
        if (_closed || _readOnly || _busy || _confirmation != null || !CommitField()) return;
        var dialog = new HmacOtpSettingsDialog(_draft, _text);
        if (Owner is VaultWindow window) window.ProtectDialog(dialog);
        _confirmation = dialog;
        bool transferred = false;
        try
        {
            if (!await dialog.ShowDialog<bool>(this) || _closed) return;
            PwCustomField[] configured = dialog.TakeFields();
            transferred = true;
            foreach (var existing in _draft.CustomFields.Where(IsHmacOtpField).ToArray())
            {
                existing.Value = "";
                _draft.CustomFields.Remove(existing);
            }
            foreach (var field in configured)
            {
                field.EntryId = _draft.Id;
                _draft.CustomFields.Add(field);
            }
            MarkEdited();
            CustomFields.SelectedItem = configured[0];
        }
        finally
        {
            if (!transferred) dialog.DiscardFields();
            _confirmation = null;
        }
    }

    private static bool IsHmacOtpField(PwCustomField field) =>
        field.Key.Equals("HmacOtp-Secret", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("HmacOtp-Secret-Hex", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("HmacOtp-Secret-Base32", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("HmacOtp-Secret-Base64", StringComparison.OrdinalIgnoreCase) ||
        field.Key.Equals("HmacOtp-Counter", StringComparison.OrdinalIgnoreCase);
}
