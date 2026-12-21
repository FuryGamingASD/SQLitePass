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
        CancelButton.Content = LocalizationManager.GetString("Cancel");
        BtnApply.Content = LocalizationManager.GetString("BatchApply");
        Closed += (_, _) => ClearControls();
    }

    private static string FieldCaption(string key) => LocalizationManager.GetString("BatchApplyField", LocalizationManager.GetString(key).TrimEnd(':', ' ', '：'));

    private void ApplyField_Changed(object sender, RoutedEventArgs e)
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
            _ => null
        };
        if (field != null) field.IsEnabled = checkBox.IsChecked == true;
        BtnApply.IsEnabled = new[] { ApplyTitle, ApplyUserName, ApplyPassword, ApplyUrl, ApplyNotes, ApplyTags,
            ApplyAutoTypeEnabled, ApplyAutoTypeSequence }.Any(item => item.IsChecked == true);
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
            AutoTypeSequence = ApplyAutoTypeSequence.IsChecked == true ? AutoTypeSequenceValue.Text : null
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
        TitleValue.Clear(); UserNameValue.Clear(); UrlValue.Clear(); NotesValue.Clear(); TagsValue.Clear(); AutoTypeSequenceValue.Clear();
    }
}
