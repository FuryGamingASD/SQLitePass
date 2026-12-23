using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Interactivity;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

internal sealed partial class BatchEntryEditor : Window
{
    public EntryBatchEditPatch? Patch { get; private set; }
    private readonly Func<string, object[], string> _text;
    private readonly IReadOnlyList<PwEntry> _validationEntries;
    private List<AutoTypeWindowAssociation> _associationDraft;
    private bool _cleared;

    internal BatchEntryEditor(int count, Func<string, object[], string> text) : this(count, text, []) { }

    internal BatchEntryEditor(int count, Func<string, object[], string> text, IReadOnlyList<PwCustomIcon> customIcons,
        IReadOnlyList<AutoTypeWindowAssociation>? initialAssociations = null,
        IReadOnlyList<PwEntry>? validationEntries = null)
    {
        _text = text;
        _validationEntries = validationEntries ?? [];
        _associationDraft = CloneAssociations(initialAssociations ?? []);
        InitializeComponent();
        Title = text("BatchEditEntries", []);
        Summary.Text = text("BatchEntriesSelected", [count]);
        Hint.Text = text("BatchEditHint", []);
        ApplyTitle.Content = FieldCaption("LblTitle");
        ApplyUserName.Content = FieldCaption("LblUserName");
        ApplyPassword.Content = FieldCaption("LblPassword");
        ApplyUrl.Content = FieldCaption("LblUrl");
        ApplyOverrideUrl.Content = FieldCaption("LblOverrideUrl");
        ApplyNotes.Content = FieldCaption("LblNotes");
        ApplyTags.Content = FieldCaption("LblTags");
        ApplyForegroundColor.Content = text("BatchApplyForegroundColor", []);
        ApplyBackgroundColor.Content = text("BatchApplyBackgroundColor", []);
        ApplyStandardFieldProtection.Content = text("BatchApplyStandardFieldProtection", []);
        ProtectTitleValue.Content = text("BatchProtectTitle", []);
        ProtectUserNameValue.Content = text("BatchProtectUserName", []);
        ProtectPasswordValue.Content = text("BatchProtectPassword", []);
        ProtectUrlValue.Content = text("BatchProtectUrl", []);
        ProtectNotesValue.Content = text("BatchProtectNotes", []);
        ApplyIcon.Content = text("BatchApplyIcon", []);
        ApplyCustomIcon.Content = text("BatchApplyCustomIcon", []);
        ApplyAutoTypeEnabled.Content = text("BatchSetAutoTypeEnabled", []);
        AutoTypeEnabledValue.Content = text("AutoTypeEnabled", []);
        ApplyAutoTypeSequence.Content = FieldCaption("AutoTypeSequence");
        ApplyAutoTypeTwoChannel.Content = text("BatchSetTwoChannelAutoType", []);
        AutoTypeTwoChannelValue.Content = text("TwoChannelAutoType", []);
        ApplyAutoTypeModifiers.Content = text("BatchSetKeePassModifiers", []);
        AutoTypeModifiersValue.Content = text("UseKeePassModifiers", []);
        ApplyAutoTypeEnterAlias.Content = text("BatchSetKeePassEnterAlias", []);
        AutoTypeEnterAliasValue.Content = text("UseKeePassEnterAlias", []);
        ApplyAutoTypeAssociations.Content = text("BatchApplyAutoTypeAssociations", []);
        EditAutoTypeAssociations.Content = text("BatchEditAutoTypeAssociations", []);
        ApplyExpiry.Content = text("BatchApplyExpiry", []);
        ExpiryEnabledValue.Content = text("ChkEnableExpiry", []);
        ExpiryDateValue.SelectedDate = new DateTimeOffset(DateTime.Today.AddMonths(3));
        AutomationProperties.SetName(ExpiryDateValue, text("LblExpiration", []).TrimEnd(':', ' ', '：'));
        ApplyCustomField.Content = text("BatchApplyCustomField", []);
        CustomFieldAction.Items.Add(text("BatchCustomFieldSet", []));
        CustomFieldAction.Items.Add(text("BatchCustomFieldRemove", []));
        CustomFieldAction.SelectedIndex = 0;
        ProtectNewCustomField.Content = text("BatchCustomFieldProtectNew", []);
        ProtectExistingCustomField.Content = text("BatchCustomFieldProtectExisting", []);
        Cancel.Content = text("Cancel", []);
        Apply.Content = text("BatchApply", []);
        IconIndexValue.ItemsSource = Enumerable.Range(0, 69).ToArray();
        IconIndexValue.SelectedIndex = 0;
        CustomIconValue.ItemsSource = CustomIconChoice.CreateChoices(customIcons, text("CustomIconNone", []));
        CustomIconValue.SelectedIndex = 0;
        foreach (var (field, key) in new (TextBox Field, string Key)[]
        {
            (TitleValue, "LblTitle"), (UserNameValue, "LblUserName"), (PasswordValue, "LblPassword"),
            (UrlValue, "LblUrl"), (OverrideUrlValue, "LblOverrideUrl"), (NotesValue, "LblNotes"),
            (TagsValue, "LblTags"), (ForegroundColorValue, "BatchForegroundColorValue"),
            (BackgroundColorValue, "BatchBackgroundColorValue"), (AutoTypeSequenceValue, "AutoTypeSequence")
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
            nameof(ApplyCustomField) => CustomFieldEditor,
            _ => null
        };
        if (field != null) field.IsEnabled = checkBox.IsChecked == true;
        UpdateApplyControls();
    }

    private void ExpiryEnabledValue_Changed(object? sender, RoutedEventArgs e) => UpdateApplyControls();
    private void ExpiryDateValue_Changed(object? sender, DatePickerSelectedValueChangedEventArgs e) => UpdateApplyControls();
    private void CustomFieldAction_Changed(object? sender, SelectionChangedEventArgs e) => UpdateApplyControls();
    private void CustomFieldKey_Changed(object? sender, TextChangedEventArgs e) => UpdateApplyControls();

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
        bool anyFieldSelected = new[] { ApplyTitle, ApplyUserName, ApplyPassword, ApplyUrl, ApplyNotes, ApplyTags,
            ApplyForegroundColor, ApplyBackgroundColor, ApplyStandardFieldProtection,
            ApplyOverrideUrl, ApplyIcon, ApplyCustomIcon, ApplyAutoTypeEnabled, ApplyAutoTypeSequence, ApplyAutoTypeTwoChannel,
            ApplyAutoTypeModifiers, ApplyAutoTypeEnterAlias, ApplyAutoTypeAssociations, ApplyExpiry, ApplyCustomField }.Any(item => item.IsChecked == true);
        bool expiryDateValid = !applyExpiry || ExpiryEnabledValue.IsChecked != true || ExpiryDateValue.SelectedDate.HasValue;
        Apply.IsEnabled = anyFieldSelected && expiryDateValid && (!applyCustomField || !string.IsNullOrWhiteSpace(CustomFieldKey.Text));
    }

    private void Apply_Click(object? sender, RoutedEventArgs e)
    {
        Patch = new EntryBatchEditPatch
        {
            Title = ApplyTitle.IsChecked == true ? TitleValue.Text : null,
            UserName = ApplyUserName.IsChecked == true ? UserNameValue.Text : null,
            Password = ApplyPassword.IsChecked == true ? PasswordValue.Text : null,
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
                Key = CustomFieldKey.Text?.Trim() ?? string.Empty,
                Action = CustomFieldAction.SelectedIndex == 1 ? EntryBatchCustomFieldAction.Remove : EntryBatchCustomFieldAction.SetOrAdd,
                Value = CustomFieldValue.Text ?? string.Empty,
                ProtectNewField = ProtectNewCustomField.IsChecked == true,
                ProtectExistingField = ProtectExistingCustomField.IsChecked == true
                    ? ProtectNewCustomField.IsChecked == true : null
            } : null
        };
        Close(true);
    }

    private async void EditAutoTypeAssociations_Click(object? sender, RoutedEventArgs e)
    {
        if (ApplyAutoTypeAssociations.IsChecked != true) return;
        var dialog = new AutoTypeAssociationsDialog(_associationDraft, key => _text(key, []),
            values => AutoTypeService.ValidateWindowAssociations(_validationEntries, values));
        if (await dialog.ShowDialog<bool>(this) && dialog.Result != null)
            _associationDraft = CloneAssociations(dialog.Result);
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
        TitleValue.Text = UserNameValue.Text = PasswordValue.Text = UrlValue.Text = OverrideUrlValue.Text = NotesValue.Text = TagsValue.Text =
            ForegroundColorValue.Text = BackgroundColorValue.Text = AutoTypeSequenceValue.Text = string.Empty;
        ProtectTitleValue.IsChecked = ProtectUserNameValue.IsChecked = ProtectPasswordValue.IsChecked =
            ProtectUrlValue.IsChecked = ProtectNotesValue.IsChecked = false;
        IconIndexValue.SelectedIndex = 0;
        CustomIconValue.SelectedIndex = 0;
        _associationDraft = [];
        ExpiryEnabledValue.IsChecked = false; ExpiryDateValue.SelectedDate = null;
        CustomFieldKey.Clear(); CustomFieldValue.Clear();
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
