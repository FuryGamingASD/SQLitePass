using System.Windows;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs
{
    public partial class GroupEditDialog : Window
    {
        public string GroupName => TxtGroupName.Text.Trim();
        public string? DefaultAutoTypeSequence => string.IsNullOrWhiteSpace(TxtDefaultAutoTypeSequence.Text)
            ? null : TxtDefaultAutoTypeSequence.Text;
        public bool? EnableAutoType => RuleValue(CmbEnableAutoType.SelectedIndex);
        public bool? EnableSearching => RuleValue(CmbEnableSearching.SelectedIndex);
        public Guid? CustomIconUuid => (CmbCustomIcon.SelectedItem as CustomIconChoice)?.Uuid;
        public string GroupNotes { get; private set; } = string.Empty;
        public string GroupTags => TxtGroupTags.Text.Trim();
        public string TakeGroupNotes()
        {
            string notes = GroupNotes;
            GroupNotes = string.Empty;
            return notes;
        }

        public GroupEditDialog(string? initialName = null, string? defaultAutoTypeSequence = null,
            bool? enableAutoType = null, bool? enableSearching = null, string? groupNotes = null, string? groupTags = null,
            IReadOnlyList<PwCustomIcon>? customIcons = null, Guid? customIconUuid = null)
        {
            InitializeComponent();
            var settings = AppSettingsManager.Load();
            SQLitePass.UI.Services.WindowSecurityService.ApplyProtection(this, settings.ProtectScreenCapture);
            TxtGroupName.Text = initialName ?? LocalizationManager.GetString("NewGroup");
            TxtDefaultAutoTypeSequence.Text = defaultAutoTypeSequence ?? "";
            TxtGroupNotes.Text = groupNotes ?? string.Empty;
            TxtGroupTags.Text = groupTags ?? string.Empty;
            Closed += (_, _) => { TxtGroupNotes.Clear(); TxtGroupTags.Clear(); };
            string[] choices = [LocalizationManager.GetString("GroupRuleInherit"),
                LocalizationManager.GetString("GroupRuleEnabled"), LocalizationManager.GetString("GroupRuleDisabled")];
            CmbEnableAutoType.ItemsSource = choices;
            CmbEnableSearching.ItemsSource = choices;
            CmbEnableAutoType.SelectedIndex = RuleIndex(enableAutoType);
            CmbEnableSearching.SelectedIndex = RuleIndex(enableSearching);
            CmbCustomIcon.ItemsSource = CustomIconChoice.CreateChoices(customIcons ?? [], LocalizationManager.GetString("CustomIconNone"));
            CmbCustomIcon.SelectedItem = CmbCustomIcon.Items.OfType<CustomIconChoice>().FirstOrDefault(choice => choice.Uuid == customIconUuid) ?? CmbCustomIcon.Items[0];
            TxtGroupName.SelectAll();
            TxtGroupName.Focus();
        }

        private static int RuleIndex(bool? value) => value.HasValue ? value.Value ? 1 : 2 : 0;
        private static bool? RuleValue(int index) => index switch { 1 => true, 2 => false, _ => null };

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtGroupName.Text))
            {
                MessageBox.Show(this, LocalizationManager.GetString("GroupNameRequired"), LocalizationManager.GetString("WarningTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            GroupNotes = TxtGroupNotes.Text;
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
