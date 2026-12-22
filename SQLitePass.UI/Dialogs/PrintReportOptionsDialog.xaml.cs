using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

public partial class PrintReportOptionsDialog : Window
{
    private readonly Guid? _groupId;
    private readonly IReadOnlySet<Guid> _entryIds;
    public VaultPrintOptions? Options { get; private set; }

    public PrintReportOptionsDialog(Guid? groupId, IReadOnlySet<Guid> entryIds)
    {
        InitializeComponent();
        _groupId = groupId;
        _entryIds = entryIds;
        Title = LocalizationManager.GetString("PrintReportTitle");
        TxtSummary.Text = LocalizationManager.GetString("PrintReportSummary");
        TxtWarning.Text = LocalizationManager.GetString("PrintReportWarning");
        LblScope.Text = LocalizationManager.GetString("PrintReportScope");
        LblMode.Text = LocalizationManager.GetString("PrintReportMode");
        LblFields.Text = LocalizationManager.GetString("PrintReportFields");
        TxtPasswordWarning.Text = LocalizationManager.GetString("PrintReportPasswordWarning");
        CancelButton.Content = LocalizationManager.GetString("Cancel");
        ContinueButton.Content = LocalizationManager.GetString("Continue");
        ScopeCombo.Items.Add(new Choice(VaultPrintScope.Database, LocalizationManager.GetString("PrintReportDatabase")));
        if (groupId.HasValue) ScopeCombo.Items.Add(new Choice(VaultPrintScope.CurrentGroup, LocalizationManager.GetString("PrintReportCurrentGroup")));
        if (entryIds.Count > 0) ScopeCombo.Items.Add(new Choice(VaultPrintScope.SelectedEntries, LocalizationManager.GetString("PrintReportSelectedEntries", entryIds.Count)));
        ScopeCombo.SelectedIndex = 0;
        ModeCombo.Items.Add(new Choice(VaultPrintMode.Table, LocalizationManager.GetString("PrintReportTable")));
        ModeCombo.Items.Add(new Choice(VaultPrintMode.Detailed, LocalizationManager.GetString("PrintReportDetailed")));
        ModeCombo.SelectedIndex = 0;
        GroupField.Content = LocalizationManager.GetString("PrintFieldGroup");
        TitleField.Content = LocalizationManager.GetString("ColTitle");
        UserField.Content = LocalizationManager.GetString("ColUserName");
        PasswordField.Content = LocalizationManager.GetString("ColPassword");
        UrlField.Content = LocalizationManager.GetString("ColUrl");
        NotesField.Content = LocalizationManager.GetString("ColNotes");
        TagsField.Content = LocalizationManager.GetString("PrintFieldTags");
        UpdatedField.Content = LocalizationManager.GetString("ColUpdatedAt");
        GroupField.IsChecked = TitleField.IsChecked = UserField.IsChecked = UrlField.IsChecked = true;
    }

    private void ScopeCombo_Changed(object sender, SelectionChangedEventArgs e) => UpdateControls();
    private void PasswordField_Changed(object sender, RoutedEventArgs e) => TxtPasswordWarning.Visibility = PasswordField.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateControls()
    {
        ContinueButton.IsEnabled = ScopeCombo.SelectedItem != null && ModeCombo.SelectedItem != null &&
            new[] { GroupField, TitleField, UserField, PasswordField, UrlField, NotesField, TagsField, UpdatedField }.Any(item => item.IsChecked == true);
    }

    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        if (ScopeCombo.SelectedItem is not Choice scope || ModeCombo.SelectedItem is not Choice mode) return;
        VaultPrintFields fields = VaultPrintFields.None;
        if (GroupField.IsChecked == true) fields |= VaultPrintFields.Group;
        if (TitleField.IsChecked == true) fields |= VaultPrintFields.Title;
        if (UserField.IsChecked == true) fields |= VaultPrintFields.UserName;
        if (PasswordField.IsChecked == true) fields |= VaultPrintFields.Password;
        if (UrlField.IsChecked == true) fields |= VaultPrintFields.Url;
        if (NotesField.IsChecked == true) fields |= VaultPrintFields.Notes;
        if (TagsField.IsChecked == true) fields |= VaultPrintFields.Tags;
        if (UpdatedField.IsChecked == true) fields |= VaultPrintFields.UpdatedAt;
        if (PasswordField.IsChecked == true && MessageBox.Show(this, LocalizationManager.GetString("PrintReportPasswordWarning"),
            LocalizationManager.GetString("PrintReportTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Options = scope.Value is VaultPrintScope printScope
            ? new VaultPrintOptions((VaultPrintMode)mode.Value!, fields, printScope, _groupId, true, _entryIds,
                AllowPlaintextPassword: PasswordField.IsChecked == true)
            : null;
        DialogResult = Options != null;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private sealed record Choice(object Value, string Label)
    {
        public override string ToString() => Label;
    }
}
