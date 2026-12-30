using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Automation;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs
{
    public partial class EntryEditDialog : Window
    {
        private readonly PwEntry _entry;
        private readonly EntryEditDraft _draft;
        private readonly PwEntryHistory _original;
        private readonly IReadOnlyList<PwCustomIcon> _customIcons;
        public PwEntry ResultEntry => _entry;
        private bool _isPasswordRevealed = false;
        private bool _syncingAttachmentProtection;
        private bool _closed;
        private bool _closing;
        private bool _cancelCloseRequested;
        private bool _fileOperationBusy;
        private bool _lifetimeDisposed;
        private readonly CancellationTokenSource _lifetime = new();
        private void SetFileOperationBusy(bool busy)
        {
            _fileOperationBusy = busy;
            if (!_closed) EntryTabs.IsEnabled = !busy;
            else if (!busy) DisposeLifetime();
            UpdateEditingStatus();
        }
        private void DisposeLifetime()
        { if (!_lifetimeDisposed) { _lifetimeDisposed = true; _lifetime.Dispose(); } }

        public EntryEditDialog(PwEntry entry, IReadOnlyList<PwCustomIcon>? customIcons = null) : this(EntryEditDraft.Create(entry), customIcons) { }
        public EntryEditDialog(EntryEditDraft draft, IReadOnlyList<PwCustomIcon>? customIcons = null)
        {
            InitializeComponent();
            ChkAttachmentProtected.Content = LocalizationManager.GetString("KeePassProtectAttachment");
            AutomationProperties.SetName(ChkAttachmentProtected, ChkAttachmentProtected.Content?.ToString() ?? string.Empty);
            TxtAttachmentProtectionHint.Text = LocalizationManager.GetString("AttachmentProtectionHint");
            ArgumentNullException.ThrowIfNull(draft);
            _original = draft.Original;
            _draft = draft;
            _entry = draft.Current;
            _customIcons = customIcons ?? [];
            InitializeEditingState();

            var settings = AppSettingsManager.Load();
            SQLitePass.UI.Services.WindowSecurityService.ApplyProtection(this, settings.ProtectScreenCapture);

            // Load values
            TxtTitle.Text = _entry.Title;
            TxtUserName.Text = _entry.UserName;
            SetPassword(_entry.Password);
            TxtUrl.Text = _entry.Url;
            TxtOverrideUrl.Text = _entry.OverrideUrl;
            TxtNotes.Text = _entry.Notes;
            TxtTags.Text = _entry.Tags;
            CmbCustomIcon.ItemsSource = CustomIconChoice.CreateChoices(_customIcons, LocalizationManager.GetString("CustomIconNone"));
            CmbCustomIcon.SelectedItem = CmbCustomIcon.Items.OfType<CustomIconChoice>().FirstOrDefault(choice => choice.Uuid ==
                (_entry.CustomIconUuid == Guid.Empty ? null : _entry.CustomIconUuid)) ?? CmbCustomIcon.Items[0];

            if (_entry.ExpiryDate.HasValue)
            {
                ChkExpires.IsChecked = true;
                DpExpiry.IsEnabled = true;
                DpExpiry.SelectedDate = _entry.ExpiryDate.Value;
            }

            ChkAutoTypeEnabled.IsChecked = _entry.AutoTypeEnabled;
            ChkTwoChannelAutoType.IsChecked = _entry.AutoTypeDataTransferObfuscation != 0;
            ChkUseKeePassModifiers.IsChecked = _entry.AutoTypeUseKeePassModifiers;
            ChkUseKeePassEnterAlias.IsChecked = _entry.AutoTypeUseKeePassEnterAlias;
            TxtAutoTypeSeq.Text = _entry.AutoTypeSequence;

            DgCustomFields.ItemsSource = _entry.CustomFields;
            LstAttachments.ItemsSource = _entry.Attachments;
            DgHistory.ItemsSource = _entry.History;

            UpdateEntropyDisplay(_entry.Password);
            StartTrackingEdits();
            TxtTitle.Focus();
            Closed += (_, _) =>
            {
                _closed = true; _lifetime.Cancel();
                _passwordReveal.Dispose();
                if (!_fileOperationBusy) DisposeLifetime();
                TxtPasswordMasked.Clear(); TxtPasswordPlain.Clear(); TxtNotes.Clear(); TxtUserName.Clear(); TxtOverrideUrl.Clear();
                SetAttachmentProtectionControl(null);
                if (DialogResult != true)
                {
                    _original.Title = _original.Password = _original.Notes = _original.UserName = _original.Url = _original.SnapshotJson = string.Empty;
                    _entry.ClearSecrets();
                }
            };
        }

        private void CmbCustomIcon_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbCustomIcon.SelectedItem is CustomIconChoice choice)
                _entry.CustomIconUuid = choice.Uuid ?? Guid.Empty;
            MarkEdited();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            _closing = true;
            base.OnClosing(e);

            // A vault lock can arrive while the discard prompt is running inside
            // this window's Closing event. Do not call Close() reentrantly; let
            // the current close finish and override a pending discard cancellation.
            if (_cancelCloseRequested) e.Cancel = false;
            if (e.Cancel) _closing = false;
        }

        private string CurrentPassword => _isPasswordRevealed ? TxtPasswordPlain.Text : TxtPasswordMasked.Password;

        private void SetPassword(string pwd, bool markEdited = true)
        {
            _syncingPassword = true;
            try
            {
                if (_isPasswordRevealed) { TxtPasswordPlain.Text = pwd; TxtPasswordMasked.Clear(); }
                else { TxtPasswordMasked.Password = pwd; TxtPasswordPlain.Clear(); }
            }
            finally { _syncingPassword = false; }
            UpdateEntropyDisplay(pwd);
            if (markEdited) MarkEdited();
        }

        private void UpdateEntropyDisplay(string pwd)
        {
            if (pwd.Length > SQLitePass.UI.Services.UiText.MaximumScoredPasswordLength)
            {
                PbQuality.Visibility = Visibility.Collapsed;
                TxtQualityScore.Text = SQLitePass.UI.Services.LocalizationManager.GetString("QualityNotEstimated");
                return;
            }
            PbQuality.Visibility = Visibility.Visible;
            double entropy = PasswordGenerator.EstimateQualityBits(pwd);
            PbQuality.Value = Math.Min(entropy, 128);
            TxtQualityScore.Text = SQLitePass.UI.Services.LocalizationManager.GetString("QualityScore", entropy);
        }

        private void TxtPassword_Changed(object sender, TextChangedEventArgs e)
        {
            if (_isPasswordRevealed && !_syncingPassword)
            {
                UpdateEntropyDisplay(TxtPasswordPlain.Text);
                MarkEdited();
            }
        }

        private void TxtPasswordMasked_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (!_isPasswordRevealed && !_syncingPassword)
            {
                if (TxtQualityScore == null) return;
                UpdateEntropyDisplay(TxtPasswordMasked.Password);
                MarkEdited();
            }
        }

        private void BtnToggleVisibility_Click(object sender, RoutedEventArgs e)
        {
            _passwordReveal.Toggle();
        }

        private void BtnGenerate_Click(object sender, RoutedEventArgs e)
        {
            var genDlg = new PasswordGeneratorDialog(CurrentPassword) { Owner = this };
            if (genDlg.ShowDialog() == true)
            {
                SetPassword(genDlg.ResultPassword);
            }
        }

        private void ChkExpires_Changed(object sender, RoutedEventArgs e)
        {
            DpExpiry.IsEnabled = ChkExpires.IsChecked == true;
            if (ChkExpires.IsChecked == true && !DpExpiry.SelectedDate.HasValue)
            {
                DpExpiry.SelectedDate = DateTime.Today.AddMonths(3);
            }
        }

        private void BtnAddField_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new CustomFieldDialog { Owner = this };
            if (dialog.ShowDialog() == true && dialog.Result != null) _entry.CustomFields.Add(dialog.Result);
        }
        private void BtnEditField_Click(object sender, RoutedEventArgs e)
        {
            if (DgCustomFields.SelectedItem is not PwCustomField field) return;
            var dialog = new CustomFieldDialog(field) { Owner = this };
            if (dialog.ShowDialog() == true && dialog.Result != null) _entry.CustomFields[_entry.CustomFields.IndexOf(field)] = dialog.Result;
        }
        private void BtnClearHistory_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, SQLitePass.UI.Services.LocalizationManager.GetString("ClearHistoryConfirm"), SQLitePass.UI.Services.LocalizationManager.GetString("ClearHistory"), MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                foreach (var revision in _entry.History) revision.ClearSensitiveValues();
                _entry.History.Clear();
            }
        }

        private void BtnDeleteHistoryItem_Click(object sender, RoutedEventArgs e)
        {
            if (_closed || _fileOperationBusy || DgHistory.SelectedItem is not PwEntryHistory revision) return;
            if (MessageBox.Show(this,
                    SQLitePass.UI.Services.LocalizationManager.GetString("DeleteHistoryItemConfirm", revision.SavedAt.ToLocalTime()),
                    SQLitePass.UI.Services.LocalizationManager.GetString("DeleteHistoryItem"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes || _closed) return;
            revision.ClearSensitiveValues();
            _entry.History.Remove(revision);
        }

        private void BtnDeleteField_Click(object sender, RoutedEventArgs e)
        {
            if (DgCustomFields.SelectedItem is PwCustomField selected)
            {
                selected.Value = string.Empty;
                _entry.CustomFields.Remove(selected);
            }
        }

        private void BtnInsertPlaceholder_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Content is string tag)
            {
                TxtAutoTypeSeq.Text += tag;
            }
        }

        private async void BtnAttachFile_Click(object sender, RoutedEventArgs e)
        {
            if (_closed || _fileOperationBusy) return;
            var ofd = new OpenFileDialog { Title = SQLitePass.UI.Services.LocalizationManager.GetString("AttachmentSelect") };
            if (ofd.ShowDialog(this) == true && !_closed)
            {
                SetFileOperationBusy(true);
                try
                {
                    var attachment = await Task.Run(() => AttachmentFileService.ReadAsync(ofd.FileName, _lifetime.Token));
                    if (_closed) { System.Security.Cryptography.CryptographicOperations.ZeroMemory(attachment.Data); return; }
                    attachment.EntryId = _entry.Id; _entry.Attachments.Add(attachment);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { if (!_closed) MessageBox.Show(this, SQLitePass.UI.Services.UiErrorMessages.GetText(ex), SQLitePass.UI.Services.LocalizationManager.GetString("AttachmentFailed"), MessageBoxButton.OK, MessageBoxImage.Error); }
                finally { SetFileOperationBusy(false); }
            }
        }

        private async void BtnSaveAttachment_Click(object sender, RoutedEventArgs e)
        {
            if (_closed || _fileOperationBusy) return;
            if (LstAttachments.SelectedItem is PwAttachment attach)
            {
                var sfd = new SaveFileDialog
                {
                    FileName = attach.FileName,
                    Title = SQLitePass.UI.Services.LocalizationManager.GetString("AttachmentSave")
                };
                if (sfd.ShowDialog(this) == true && !_closed)
                {
                    SetFileOperationBusy(true);
                    byte[] bytes = attach.Data.ToArray();
                    try { await Task.Run(() => AttachmentFileService.WriteAsync(sfd.FileName, bytes, _lifetime.Token)); }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { if (!_closed) MessageBox.Show(this, SQLitePass.UI.Services.UiErrorMessages.GetText(ex), SQLitePass.UI.Services.LocalizationManager.GetString("AttachmentFailed"), MessageBoxButton.OK, MessageBoxImage.Error); }
                    finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); SetFileOperationBusy(false); }
                }
            }
            else
            {
                MessageBox.Show(this, SQLitePass.UI.Services.LocalizationManager.GetString("AttachmentSelectFirst"));
            }
        }

        private void BtnRemoveAttachment_Click(object sender, RoutedEventArgs e)
        {
            if (LstAttachments.SelectedItem is PwAttachment attach)
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(attach.Data);
                _entry.Attachments.Remove(attach);
            }
        }

        private void LstAttachments_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            PwAttachment? selected = LstAttachments.SelectedItem as PwAttachment;
            ChkAttachmentProtected.IsEnabled = selected is not null;
            SetAttachmentProtectionControl(selected);
        }

        private void SetAttachmentProtectionControl(PwAttachment? selected)
        {
            _syncingAttachmentProtection = true;
            try { ChkAttachmentProtected.IsChecked = selected?.IsProtected == true; }
            finally { _syncingAttachmentProtection = false; }
        }

        private void AttachmentProtection_Changed(object sender, RoutedEventArgs e)
        {
            if (!_closed && !_syncingAttachmentProtection && LstAttachments.SelectedItem is PwAttachment selected)
                selected.IsProtected = ChkAttachmentProtected.IsChecked == true;
        }

        private async void BtnRestoreHistory_Click(object sender, RoutedEventArgs e)
        {
            if (_closed || _fileOperationBusy) return;
            if (DgHistory.SelectedItem is PwEntryHistory hist)
            {
                if (MessageBox.Show(this, SQLitePass.UI.Services.LocalizationManager.GetString("HistoryRestoreConfirm", hist.SavedAt.ToLocalTime()), SQLitePass.UI.Services.LocalizationManager.GetString("HistoryRestoreTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes && !_closed)
                {
                    PwEntry? snapshot = null; SetFileOperationBusy(true);
                    try
                    {
                        if (!string.IsNullOrEmpty(hist.SnapshotJson)) snapshot = await Task.Run(() => EntrySerialization.Deserialize(hist.SnapshotJson), _lifetime.Token);
                        if (_closed) return;
                        if (snapshot != null) RestoreHistoryIcon(snapshot);
                        TxtTitle.Text = hist.Title;
                        TxtUserName.Text = hist.UserName;
                        SetPassword(hist.Password);
                        TxtUrl.Text = hist.Url;
                        TxtNotes.Text = hist.Notes;
                        if (snapshot != null)
                        {
                            TxtOverrideUrl.Text = snapshot.OverrideUrl;
                            TxtTags.Text = snapshot.Tags; ChkExpires.IsChecked = snapshot.ExpiryDate.HasValue; DpExpiry.SelectedDate = snapshot.ExpiryDate;
                            ChkAutoTypeEnabled.IsChecked = snapshot.AutoTypeEnabled; TxtAutoTypeSeq.Text = snapshot.AutoTypeSequence;
                            ChkUseKeePassModifiers.IsChecked = snapshot.AutoTypeUseKeePassModifiers;
                            ChkUseKeePassEnterAlias.IsChecked = snapshot.AutoTypeUseKeePassEnterAlias;
                            _entry.AutoTypeAssociations = snapshot.AutoTypeAssociations.Select(a =>
                                new AutoTypeWindowAssociation { Window = a.Window, Sequence = a.Sequence }).ToList();
                            _entry.CustomFields.Clear(); foreach (var field in snapshot.CustomFields) _entry.CustomFields.Add(field);
                            foreach (var file in _entry.Attachments) System.Security.Cryptography.CryptographicOperations.ZeroMemory(file.Data);
                            _entry.Attachments.Clear(); foreach (var file in snapshot.Attachments) _entry.Attachments.Add(file);
                            // Transfer ownership of child objects to the active draft before cleanup.
                            snapshot.CustomFields.Clear(); snapshot.Attachments.Clear();
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { if (!_closed) MessageBox.Show(this, SQLitePass.UI.Services.UiErrorMessages.GetText(ex), SQLitePass.UI.Services.LocalizationManager.GetString("HistoryRestoreFailed"), MessageBoxButton.OK, MessageBoxImage.Error); }
                    finally { snapshot?.ClearSecrets(); SetFileOperationBusy(false); }
                }
            }
        }

        private void RestoreHistoryIcon(PwEntry snapshot)
        {
            var icon = CmbCustomIcon.Items.OfType<CustomIconChoice>().FirstOrDefault(choice =>
                (choice.Uuid ?? Guid.Empty) == snapshot.CustomIconUuid)
                ?? throw new InvalidDataException("The historical custom icon is missing.");
            CmbCustomIcon.SelectedItem = icon;
            _entry.CustomIconUuid = snapshot.CustomIconUuid;
            _entry.IconIndex = snapshot.IconIndex;
        }

        private void AutoTypeAssociations_Click(object sender, RoutedEventArgs e)
        {
            if (_closed || _fileOperationBusy) return;
            var dialog = new AutoTypeAssociationsDialog(_entry.AutoTypeAssociations,
                values => AutoTypeService.ValidateWindowAssociations(_entry, values)) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Result == null || _closed) return;
            foreach (var old in _entry.AutoTypeAssociations) old.Window = old.Sequence = "";
            _entry.AutoTypeAssociations = dialog.Result;
            MarkEdited();
        }

        private async void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (!await PrepareFormForSaveAsync()) return;
            DialogResult = true; Close();
        }

        internal async Task<bool> PrepareFormForSaveAsync()
        {
            if (_closed) return false;
            if (_fileOperationBusy || !UpdateEditingStatus()) return false;
            DgCustomFields.CommitEdit(DataGridEditingUnit.Cell, true);
            DgCustomFields.CommitEdit(DataGridEditingUnit.Row, true);
            _entry.Title = TxtTitle.Text.Trim();
            _entry.UserName = TxtUserName.Text.Trim();
            _entry.Password = CurrentPassword;
            _entry.Url = TxtUrl.Text.Trim();
            _entry.OverrideUrl = TxtOverrideUrl.Text;
            _entry.Notes = TxtNotes.Text;
            _entry.Tags = TxtTags.Text.Trim();
            _entry.CustomIconUuid = (CmbCustomIcon.SelectedItem as CustomIconChoice)?.Uuid ?? Guid.Empty;
            _entry.ExpiryDate = ChkExpires.IsChecked == true ? DpExpiry.SelectedDate : null;
            _entry.AutoTypeEnabled = ChkAutoTypeEnabled.IsChecked == true;
            _entry.AutoTypeSequence = TxtAutoTypeSeq.Text;
            _entry.AutoTypeUseKeePassModifiers = ChkUseKeePassModifiers.IsChecked == true;
            _entry.AutoTypeUseKeePassEnterAlias = ChkUseKeePassEnterAlias.IsChecked == true;
            if ((ChkTwoChannelAutoType.IsChecked == true) != (_entry.AutoTypeDataTransferObfuscation != 0))
                _entry.AutoTypeDataTransferObfuscation = ChkTwoChannelAutoType.IsChecked == true ? 1 : 0;
            return await ValidateAutoTypeAsync();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
