using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class BatchEntryEditDialog : Window
{
    public EntryBatchEditPatch? Patch { get; private set; }
    private bool _cleared;

    public BatchEntryEditDialog(int count)
    {
        InitializeComponent();
        Title = LocalizationManager.GetString("BatchEditEntries");
        TxtSummary.Text = LocalizationManager.GetString("BatchEntriesSelected", count);
        TxtHint.Text = LocalizationManager.GetString("BatchEditHint");
        ApplyTitle.Content = FieldCaption("LblTitle");
        ApplyUserName.Content = FieldCaption("LblUserName");
        ApplyPassword.Content = FieldCaption("LblPassword");
        ApplyUrl.Content = FieldCaption("LblUrl");
        ApplyNotes.Content = FieldCaption("LblNotes");
        ApplyTags.Content = FieldCaption("LblTags");
        ApplyAutoTypeEnabled.Content = LocalizationManager.GetString("BatchSetAutoTypeEnabled");
        AutoTypeEnabledValue.Content = LocalizationManager.GetString("AutoTypeEnabled");
        ApplyAutoTypeSequence.Content = FieldCaption("AutoTypeSequence");
        ApplyCustomField.Content = LocalizationManager.GetString("BatchApplyCustomField");
        CustomFieldAction.Items.Add(LocalizationManager.GetString("BatchCustomFieldSet"));
        CustomFieldAction.Items.Add(LocalizationManager.GetString("BatchCustomFieldRemove"));
        CustomFieldAction.SelectedIndex = 0;
        ProtectNewCustomField.Content = LocalizationManager.GetString("BatchCustomFieldProtectNew");
        CancelButton.Content = LocalizationManager.GetString("Cancel");
        BtnApply.Content = LocalizationManager.GetString("BatchApply");
        Closed += (_, _) => ClearControls();
    }

    private static string FieldCaption(string key) => LocalizationManager.GetString("BatchApplyField", LocalizationManager.GetString(key).TrimEnd(':', ' ', '：'));

    private void ApplyField_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox checkBox) return;
        UIElement? field = checkBox.Name switch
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

    private void CustomFieldAction_Changed(object sender, SelectionChangedEventArgs e) => UpdateCustomFieldControls();
    private void CustomFieldKey_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateCustomFieldControls();

    private void UpdateCustomFieldControls()
    {
        bool applyCustomField = ApplyCustomField.IsChecked == true;
        bool setOrAdd = CustomFieldAction.SelectedIndex == 0;
        CustomFieldEditor.IsEnabled = applyCustomField;
        CustomFieldValue.IsEnabled = applyCustomField && setOrAdd;
        ProtectNewCustomField.IsEnabled = applyCustomField && setOrAdd;
        bool anyFieldSelected = new[] { ApplyTitle, ApplyUserName, ApplyPassword, ApplyUrl, ApplyNotes, ApplyTags,
            ApplyAutoTypeEnabled, ApplyAutoTypeSequence, ApplyCustomField }.Any(item => item.IsChecked == true);
        BtnApply.IsEnabled = anyFieldSelected && (!applyCustomField || !string.IsNullOrWhiteSpace(CustomFieldKey.Text));
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        Patch = new EntryBatchEditPatch
        {
            Title = ApplyTitle.IsChecked == true ? TitleValue.Text : null,
            UserName = ApplyUserName.IsChecked == true ? UserNameValue.Text : null,
            Password = ApplyPassword.IsChecked == true ? PasswordValue.Password : null,
            Url = ApplyUrl.IsChecked == true ? UrlValue.Text : null,
            Notes = ApplyNotes.IsChecked == true ? NotesValue.Text : null,
            Tags = ApplyTags.IsChecked == true ? TagsValue.Text : null,
            AutoTypeEnabled = ApplyAutoTypeEnabled.IsChecked == true ? AutoTypeEnabledValue.IsChecked == true : null,
            AutoTypeSequence = ApplyAutoTypeSequence.IsChecked == true ? AutoTypeSequenceValue.Text : null,
            CustomFieldChange = ApplyCustomField.IsChecked == true ? new EntryBatchCustomFieldChange
            {
                Key = CustomFieldKey.Text.Trim(),
                Action = CustomFieldAction.SelectedIndex == 1 ? EntryBatchCustomFieldAction.Remove : EntryBatchCustomFieldAction.SetOrAdd,
                Value = CustomFieldValue.Password,
                ProtectNewField = ProtectNewCustomField.IsChecked == true
            } : null
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    public EntryBatchEditPatch? TakePatch()
    {
        var patch = Patch;
        Patch = null;
        return patch;
    }

    public void CancelForLock()
    {
        ClearSensitiveValues();
        Close();
    }

    public void ClearSensitiveValues()
    {
        if (_cleared) return;
        _cleared = true;
        Patch = null;
        ClearControls();
    }

    private void ClearControls()
    {
        PasswordValue.Clear();
        CustomFieldValue.Clear();
        TitleValue.Clear(); UserNameValue.Clear(); UrlValue.Clear(); NotesValue.Clear(); TagsValue.Clear(); AutoTypeSequenceValue.Clear();
    }
}
