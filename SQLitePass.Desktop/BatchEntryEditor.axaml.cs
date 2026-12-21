using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;

namespace SQLitePass.Desktop;

internal sealed partial class BatchEntryEditor : Window
{
    public EntryBatchEditPatch? Patch { get; private set; }
    private readonly Func<string, object[], string> _text;
    private bool _cleared;

    internal BatchEntryEditor(int count, Func<string, object[], string> text)
    {
        _text = text;
        InitializeComponent();
        Title = text("BatchEditEntries", []);
        Summary.Text = text("BatchEntriesSelected", [count]);
        Hint.Text = text("BatchEditHint", []);
        ApplyTitle.Content = FieldCaption("LblTitle");
        ApplyUserName.Content = FieldCaption("LblUserName");
        ApplyPassword.Content = FieldCaption("LblPassword");
        ApplyUrl.Content = FieldCaption("LblUrl");
        ApplyNotes.Content = FieldCaption("LblNotes");
        ApplyTags.Content = FieldCaption("LblTags");
        ApplyAutoTypeEnabled.Content = text("BatchSetAutoTypeEnabled", []);
        AutoTypeEnabledValue.Content = text("AutoTypeEnabled", []);
        ApplyAutoTypeSequence.Content = FieldCaption("AutoTypeSequence");
        ApplyCustomField.Content = text("BatchApplyCustomField", []);
        CustomFieldAction.Items.Add(text("BatchCustomFieldSet", []));
        CustomFieldAction.Items.Add(text("BatchCustomFieldRemove", []));
        CustomFieldAction.SelectedIndex = 0;
        ProtectNewCustomField.Content = text("BatchCustomFieldProtectNew", []);
        Cancel.Content = text("Cancel", []);
        Apply.Content = text("BatchApply", []);
        foreach (var (field, key) in new (TextBox Field, string Key)[]
        {
            (TitleValue, "LblTitle"), (UserNameValue, "LblUserName"), (PasswordValue, "LblPassword"),
            (UrlValue, "LblUrl"), (NotesValue, "LblNotes"), (TagsValue, "LblTags"), (AutoTypeSequenceValue, "AutoTypeSequence")
        })
            AutomationProperties.SetName(field, text(key, []).TrimEnd(':', ' ', '：'));
        PasswordValue.AddHandler(TextBox.CopyingToClipboardEvent, SuppressPasswordClipboard);
        PasswordValue.AddHandler(TextBox.CuttingToClipboardEvent, SuppressPasswordClipboard);
        CustomFieldValue.AddHandler(TextBox.CopyingToClipboardEvent, SuppressPasswordClipboard);
        CustomFieldValue.AddHandler(TextBox.CuttingToClipboardEvent, SuppressPasswordClipboard);
        Closed += (_, _) => ClearControls();
    }

    private static void SuppressPasswordClipboard(object? sender, RoutedEventArgs args) => args.Handled = true;

    private string FieldCaption(string key) => _text("BatchApplyField", [_text(key, []).TrimEnd(':', ' ', '：')]);

    private void ApplyField_Changed(object? sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox checkBox) return;
        Control? field = checkBox.Name switch
        {
            nameof(ApplyTitle) => TitleValue,
            nameof(ApplyUserName) => UserNameValue,
            nameof(ApplyPassword) => PasswordValue,
            nameof(ApplyUrl) => UrlValue,
            nameof(ApplyNotes) => NotesValue,
            nameof(ApplyTags) => TagsValue,
            nameof(ApplyAutoTypeEnabled) => AutoTypeEnabledValue,
            nameof(ApplyAutoTypeSequence) => AutoTypeSequenceValue,
            nameof(ApplyCustomField) => CustomFieldEditor,
            _ => null
        };
        if (field != null) field.IsEnabled = checkBox.IsChecked == true;
        UpdateCustomFieldControls();
    }

    private void CustomFieldAction_Changed(object? sender, SelectionChangedEventArgs e) => UpdateCustomFieldControls();
    private void CustomFieldKey_Changed(object? sender, TextChangedEventArgs e) => UpdateCustomFieldControls();

    private void UpdateCustomFieldControls()
    {
        bool applyCustomField = ApplyCustomField.IsChecked == true;
        bool setOrAdd = CustomFieldAction.SelectedIndex == 0;
        CustomFieldEditor.IsEnabled = applyCustomField;
        CustomFieldValue.IsEnabled = applyCustomField && setOrAdd;
        ProtectNewCustomField.IsEnabled = applyCustomField && setOrAdd;
        bool anyFieldSelected = new[] { ApplyTitle, ApplyUserName, ApplyPassword, ApplyUrl, ApplyNotes, ApplyTags,
            ApplyAutoTypeEnabled, ApplyAutoTypeSequence, ApplyCustomField }.Any(item => item.IsChecked == true);
        Apply.IsEnabled = anyFieldSelected && (!applyCustomField || !string.IsNullOrWhiteSpace(CustomFieldKey.Text));
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        Patch = new EntryBatchEditPatch
        {
            Title = ApplyTitle.IsChecked == true ? TitleValue.Text : null,
            UserName = ApplyUserName.IsChecked == true ? UserNameValue.Text : null,
            Password = ApplyPassword.IsChecked == true ? PasswordValue.Text : null,
            Url = ApplyUrl.IsChecked == true ? UrlValue.Text : null,
            Notes = ApplyNotes.IsChecked == true ? NotesValue.Text : null,
            Tags = ApplyTags.IsChecked == true ? TagsValue.Text : null,
            AutoTypeEnabled = ApplyAutoTypeEnabled.IsChecked == true ? AutoTypeEnabledValue.IsChecked == true : null,
            AutoTypeSequence = ApplyAutoTypeSequence.IsChecked == true ? AutoTypeSequenceValue.Text : null,
            CustomFieldChange = ApplyCustomField.IsChecked == true ? new EntryBatchCustomFieldChange
            {
                Key = CustomFieldKey.Text?.Trim() ?? string.Empty,
                Action = CustomFieldAction.SelectedIndex == 1 ? EntryBatchCustomFieldAction.Remove : EntryBatchCustomFieldAction.SetOrAdd,
                Value = CustomFieldValue.Text ?? string.Empty,
                ProtectNewField = ProtectNewCustomField.IsChecked == true
            } : null
        };
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    public EntryBatchEditPatch? TakePatch()
    {
        var patch = Patch;
        Patch = null;
        return patch;
    }

    internal void CancelForLock()
    {
        ClearSensitiveValues();
        Close(false);
    }

    internal void ClearSensitiveValues()
    {
        if (_cleared) return;
        _cleared = true;
        Patch = null;
        ClearControls();
    }

    private void ClearControls()
    {
        TitleValue.Text = UserNameValue.Text = PasswordValue.Text = UrlValue.Text = NotesValue.Text = TagsValue.Text = AutoTypeSequenceValue.Text = string.Empty;
        CustomFieldKey.Clear(); CustomFieldValue.Clear();
    }
}
