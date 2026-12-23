using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class BatchEntryEditDialog : Window
{
    public EntryBatchEditPatch? Patch { get; private set; }
    private readonly IReadOnlyList<PwEntry> _validationEntries;
    private List<AutoTypeWindowAssociation> _associationDraft;
    private bool _cleared;

    public BatchEntryEditDialog(int count) : this(count, []) { }

    public BatchEntryEditDialog(int count, IReadOnlyList<PwCustomIcon> customIcons,
        IReadOnlyList<AutoTypeWindowAssociation>? initialAssociations = null,
        IReadOnlyList<PwEntry>? validationEntries = null)
    {
        _validationEntries = validationEntries ?? [];
        _associationDraft = CloneAssociations(initialAssociations ?? []);
        InitializeComponent();
        Title = LocalizationManager.GetString("BatchEditEntries");
        TxtSummary.Text = LocalizationManager.GetString("BatchEntriesSelected", count);
        TxtHint.Text = LocalizationManager.GetString("BatchEditHint");
        ApplyTitle.Content = FieldCaption("LblTitle");
        ApplyUserName.Content = FieldCaption("LblUserName");
        ApplyPassword.Content = FieldCaption("LblPassword");
        ApplyUrl.Content = FieldCaption("LblUrl");
        ApplyOverrideUrl.Content = FieldCaption("LblOverrideUrl");
        ApplyNotes.Content = FieldCaption("LblNotes");
        ApplyTags.Content = FieldCaption("LblTags");
        ApplyForegroundColor.Content = LocalizationManager.GetString("BatchApplyForegroundColor");
        ApplyBackgroundColor.Content = LocalizationManager.GetString("BatchApplyBackgroundColor");
        ApplyStandardFieldProtection.Content = LocalizationManager.GetString("BatchApplyStandardFieldProtection");
        ProtectTitleValue.Content = LocalizationManager.GetString("BatchProtectTitle");
        ProtectUserNameValue.Content = LocalizationManager.GetString("BatchProtectUserName");
        ProtectPasswordValue.Content = LocalizationManager.GetString("BatchProtectPassword");
        ProtectUrlValue.Content = LocalizationManager.GetString("BatchProtectUrl");
        ProtectNotesValue.Content = LocalizationManager.GetString("BatchProtectNotes");
        ApplyIcon.Content = LocalizationManager.GetString("BatchApplyIcon");
        ApplyCustomIcon.Content = LocalizationManager.GetString("BatchApplyCustomIcon");
        ApplyAutoTypeEnabled.Content = LocalizationManager.GetString("BatchSetAutoTypeEnabled");
        AutoTypeEnabledValue.Content = LocalizationManager.GetString("AutoTypeEnabled");
        ApplyAutoTypeSequence.Content = FieldCaption("AutoTypeSequence");
        ApplyAutoTypeTwoChannel.Content = LocalizationManager.GetString("BatchSetTwoChannelAutoType");
        AutoTypeTwoChannelValue.Content = LocalizationManager.GetString("TwoChannelAutoType");
        ApplyAutoTypeModifiers.Content = LocalizationManager.GetString("BatchSetKeePassModifiers");
        AutoTypeModifiersValue.Content = LocalizationManager.GetString("UseKeePassModifiers");
        ApplyAutoTypeEnterAlias.Content = LocalizationManager.GetString("BatchSetKeePassEnterAlias");
        ApplyAutoTypeAssociations.Content = LocalizationManager.GetString("BatchApplyAutoTypeAssociations");
        EditAutoTypeAssociations.Content = LocalizationManager.GetString("BatchEditAutoTypeAssociations");
        AutoTypeEnterAliasValue.Content = LocalizationManager.GetString("UseKeePassEnterAlias");
        ApplyExpiry.Content = LocalizationManager.GetString("BatchApplyExpiry");
        ExpiryEnabledValue.Content = LocalizationManager.GetString("ChkEnableExpiry");
        ExpiryDateValue.SelectedDate = DateTime.Today.AddMonths(3);
        ApplyCustomField.Content = LocalizationManager.GetString("BatchApplyCustomField");
        CustomFieldAction.Items.Add(LocalizationManager.GetString("BatchCustomFieldSet"));
        CustomFieldAction.Items.Add(LocalizationManager.GetString("BatchCustomFieldRemove"));
        CustomFieldAction.SelectedIndex = 0;
        ProtectNewCustomField.Content = LocalizationManager.GetString("BatchCustomFieldProtectNew");
        ProtectExistingCustomField.Content = LocalizationManager.GetString("BatchCustomFieldProtectExisting");
        CancelButton.Content = LocalizationManager.GetString("Cancel");
        BtnApply.Content = LocalizationManager.GetString("BatchApply");
        IconIndexValue.ItemsSource = Enumerable.Range(0, 69).ToArray();
        IconIndexValue.SelectedIndex = 0;
        CustomIconValue.ItemsSource = CustomIconChoice.CreateChoices(customIcons, LocalizationManager.GetString("CustomIconNone"));
        CustomIconValue.SelectedIndex = 0;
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
            nameof(ApplyOverrideUrl) => OverrideUrlValue,
            nameof(ApplyNotes) => NotesValue,
            nameof(ApplyTags) => TagsValue,
            nameof(ApplyForegroundColor) => ForegroundColorValue,
            nameof(ApplyBackgroundColor) => BackgroundColorValue,
            nameof(ApplyStandardFieldProtection) => StandardFieldProtectionEditor,
            nameof(ApplyIcon) => IconIndexValue,
            nameof(ApplyCustomIcon) => CustomIconValue,
            nameof(ApplyAutoTypeEnabled) => AutoTypeEnabledValue,
            nameof(ApplyAutoTypeSequence) => AutoTypeSequenceValue,
            nameof(ApplyAutoTypeTwoChannel) => AutoTypeTwoChannelValue,
            nameof(ApplyAutoTypeModifiers) => AutoTypeModifiersValue,
            nameof(ApplyAutoTypeEnterAlias) => AutoTypeEnterAliasValue,
            nameof(ApplyAutoTypeAssociations) => AutoTypeAssociationsEditor,
            nameof(ApplyExpiry) => ExpiryEditor,
            nameof(ApplyCustomField) => CustomFieldEditor,
            _ => null
        };
        if (field != null) field.IsEnabled = checkBox.IsChecked == true;
        UpdateApplyControls();
    }

    private void ExpiryEnabledValue_Changed(object sender, RoutedEventArgs e) => UpdateApplyControls();
    private void ExpiryDateValue_Changed(object sender, SelectionChangedEventArgs e) => UpdateApplyControls();
    private void CustomFieldAction_Changed(object sender, SelectionChangedEventArgs e) => UpdateApplyControls();
    private void CustomFieldKey_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateApplyControls();

    private void UpdateApplyControls()
    {
        bool applyCustomField = ApplyCustomField.IsChecked == true;
        bool setOrAdd = CustomFieldAction.SelectedIndex == 0;
        CustomFieldEditor.IsEnabled = applyCustomField;
        CustomFieldValue.IsEnabled = applyCustomField && setOrAdd;
        ProtectNewCustomField.IsEnabled = applyCustomField && setOrAdd;
        ProtectExistingCustomField.IsEnabled = applyCustomField && setOrAdd;
        bool applyExpiry = ApplyExpiry.IsChecked == true;
        ExpiryEditor.IsEnabled = applyExpiry;
        ExpiryEnabledValue.IsEnabled = applyExpiry;
        ExpiryDateValue.IsEnabled = applyExpiry && ExpiryEnabledValue.IsChecked == true;
        bool anyFieldSelected = new[] { ApplyTitle, ApplyUserName, ApplyPassword, ApplyUrl, ApplyOverrideUrl, ApplyNotes, ApplyTags,
            ApplyForegroundColor, ApplyBackgroundColor, ApplyStandardFieldProtection,
            ApplyIcon, ApplyCustomIcon, ApplyAutoTypeEnabled, ApplyAutoTypeSequence, ApplyAutoTypeTwoChannel, ApplyAutoTypeModifiers,
            ApplyAutoTypeEnterAlias, ApplyAutoTypeAssociations, ApplyExpiry, ApplyCustomField }.Any(item => item.IsChecked == true);
        bool expiryDateValid = !applyExpiry || ExpiryEnabledValue.IsChecked != true || ExpiryDateValue.SelectedDate.HasValue;
        BtnApply.IsEnabled = anyFieldSelected && expiryDateValid && (!applyCustomField || !string.IsNullOrWhiteSpace(CustomFieldKey.Text));
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        Patch = new EntryBatchEditPatch
        {
            Title = ApplyTitle.IsChecked == true ? TitleValue.Text : null,
            UserName = ApplyUserName.IsChecked == true ? UserNameValue.Text : null,
            Password = ApplyPassword.IsChecked == true ? PasswordValue.Password : null,
            Url = ApplyUrl.IsChecked == true ? UrlValue.Text : null,
            OverrideUrl = ApplyOverrideUrl.IsChecked == true ? OverrideUrlValue.Text : null,
            Notes = ApplyNotes.IsChecked == true ? NotesValue.Text : null,
            Tags = ApplyTags.IsChecked == true ? TagsValue.Text : null,
            ForegroundColor = ApplyForegroundColor.IsChecked == true ? ForegroundColorValue.Text : null,
            BackgroundColor = ApplyBackgroundColor.IsChecked == true ? BackgroundColorValue.Text : null,
            StandardFieldProtection = ApplyStandardFieldProtection.IsChecked == true ? ReadStandardFieldProtection() : null,
            IconIndex = ApplyIcon.IsChecked == true && IconIndexValue.SelectedItem is int icon ? icon : null,
            CustomIconUuid = ApplyCustomIcon.IsChecked == true ? (CustomIconValue.SelectedItem as CustomIconChoice)?.Uuid ?? Guid.Empty : null,
            AutoTypeEnabled = ApplyAutoTypeEnabled.IsChecked == true ? AutoTypeEnabledValue.IsChecked == true : null,
            AutoTypeSequence = ApplyAutoTypeSequence.IsChecked == true ? AutoTypeSequenceValue.Text : null,
            AutoTypeTwoChannel = ApplyAutoTypeTwoChannel.IsChecked == true ? AutoTypeTwoChannelValue.IsChecked == true : null,
            AutoTypeUseKeePassModifiers = ApplyAutoTypeModifiers.IsChecked == true ? AutoTypeModifiersValue.IsChecked == true : null,
            AutoTypeUseKeePassEnterAlias = ApplyAutoTypeEnterAlias.IsChecked == true ? AutoTypeEnterAliasValue.IsChecked == true : null,
            AutoTypeAssociations = ApplyAutoTypeAssociations.IsChecked == true ? CloneAssociations(_associationDraft) : null,
            ExpiryChange = ApplyExpiry.IsChecked == true ? new EntryBatchExpiryChange
            {
                ExpiryDate = ExpiryEnabledValue.IsChecked == true ? ExpiryDateValue.SelectedDate?.Date : null
            } : null,
            CustomFieldChange = ApplyCustomField.IsChecked == true ? new EntryBatchCustomFieldChange
            {
                Key = CustomFieldKey.Text.Trim(),
                Action = CustomFieldAction.SelectedIndex == 1 ? EntryBatchCustomFieldAction.Remove : EntryBatchCustomFieldAction.SetOrAdd,
                Value = CustomFieldValue.Password,
                ProtectNewField = ProtectNewCustomField.IsChecked == true,
                ProtectExistingField = ProtectExistingCustomField.IsChecked == true
                    ? ProtectNewCustomField.IsChecked == true : null
            } : null
        };
        DialogResult = true;
    }

    private void EditAutoTypeAssociations_Click(object sender, RoutedEventArgs e)
    {
        if (ApplyAutoTypeAssociations.IsChecked != true) return;
        var dialog = new AutoTypeAssociationsDialog(_associationDraft, values =>
        {
            AutoTypeService.ValidateWindowAssociations(_validationEntries, values);
        }) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result != null)
            _associationDraft = CloneAssociations(dialog.Result);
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
        ExpiryEnabledValue.IsChecked = false;
        ExpiryDateValue.SelectedDate = null;
        TitleValue.Clear(); UserNameValue.Clear(); UrlValue.Clear(); OverrideUrlValue.Clear(); NotesValue.Clear(); TagsValue.Clear();
        ForegroundColorValue.Clear(); BackgroundColorValue.Clear(); AutoTypeSequenceValue.Clear();
        ProtectTitleValue.IsChecked = ProtectUserNameValue.IsChecked = ProtectPasswordValue.IsChecked =
            ProtectUrlValue.IsChecked = ProtectNotesValue.IsChecked = false;
        IconIndexValue.SelectedIndex = 0;
        CustomIconValue.SelectedIndex = 0;
        _associationDraft = [];
    }

    private static List<AutoTypeWindowAssociation> CloneAssociations(IEnumerable<AutoTypeWindowAssociation> source) =>
        source.Select(association => new AutoTypeWindowAssociation { Window = association.Window, Sequence = association.Sequence }).ToList();

    private PwStandardFieldProtection ReadStandardFieldProtection() =>
        (ProtectTitleValue.IsChecked == true ? PwStandardFieldProtection.Title : PwStandardFieldProtection.None) |
        (ProtectUserNameValue.IsChecked == true ? PwStandardFieldProtection.UserName : PwStandardFieldProtection.None) |
        (ProtectPasswordValue.IsChecked == true ? PwStandardFieldProtection.Password : PwStandardFieldProtection.None) |
        (ProtectUrlValue.IsChecked == true ? PwStandardFieldProtection.Url : PwStandardFieldProtection.None) |
        (ProtectNotesValue.IsChecked == true ? PwStandardFieldProtection.Notes : PwStandardFieldProtection.None);
}
