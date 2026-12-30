using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Verification;

internal static class EditingVerification
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, Private)!.GetValue(instance)!;
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        public void Advance(TimeSpan interval) => _timestamp += interval.Ticks;
    }

    public static async Task<object> VerifyAsync()
    {
        Console.WriteLine("Editor verification: timed reveal and inline validation.");
        var clock = new ManualClock(); bool visible = false;
        using (var reveal = new TimedSecretReveal(value => visible = value, clock))
        {
            reveal.Reveal(); Require(visible, "Reveal did not expose the synthetic value.");
            clock.Advance(TimeSpan.FromMilliseconds(14999)); Require(reveal.IsRevealed, "Reveal expired too early.");
            clock.Advance(TimeSpan.FromMilliseconds(1)); reveal.CheckDeadline(); Require(!visible && !reveal.IsRevealed, "Reveal missed its monotonic deadline.");
            reveal.Reveal(); reveal.Hide(); Require(!visible, "Explicit hide did not mask.");
            reveal.Reveal(); reveal.Dispose(); Require(!visible, "Dispose retained a revealed value.");
        }
        var source = new PwEntry { Title = "Original", Password = "synthetic password", Revision = 2 };
        source.CustomFields.Add(new PwCustomField { Key = "PIN", Value = "synthetic token", IsProtected = true });
        using var draft = EntryEditDraft.Create(source);
        var editor = new EntryEditDialog(draft);
        try
        {
            var title = Field<TextBox>(editor, "TxtTitle");
            var masked = Field<PasswordBox>(editor, "TxtPasswordMasked"); var plain = Field<TextBox>(editor, "TxtPasswordPlain");
            var save = Field<Button>(editor, "BtnSaveEntry"); var validation = Field<TextBlock>(editor, "TxtEntryValidation");
            Require(!save.IsEnabled && !Field<bool>(editor, "_dirty"), "Existing unchanged editor is marked dirty.");
            Require(plain.Text.Length == 0 && masked.Password == source.Password, "Masked editor retains a duplicate plaintext control.");
            var reveal = Field<TimedSecretReveal>(editor, "_passwordReveal"); reveal.Reveal();
            Require(plain.Text == source.Password && masked.Password.Length == 0 && !Field<bool>(editor, "_dirty"), "Reveal changes the draft or duplicates its controls.");
            reveal.Hide(); Require(plain.Text.Length == 0 && masked.Password == source.Password, "Hide did not transfer and clear the plaintext control.");
            title.Clear(); Require(!save.IsEnabled && validation.Visibility == Visibility.Visible, "Missing title has no inline error.");
            Require(!await editor.PrepareFormForSaveAsync(), "Invalid title was accepted.");
            title.Text = "Changed"; Require(save.IsEnabled && Field<bool>(editor, "_dirty"), "Editing does not enable saving.");
            Field<CheckBox>(editor, "ChkExpires").IsChecked = true;
            Field<DatePicker>(editor, "DpExpiry").SelectedDate = null;
            Require(!save.IsEnabled, "Missing enabled expiry was accepted.");
            Field<DatePicker>(editor, "DpExpiry").SelectedDate = DateTime.Today;
            Field<TextBox>(editor, "TxtAutoTypeSeq").Text = "{UNSUPPORTED}";
            Require(!await editor.PrepareFormForSaveAsync() && validation.Visibility == Visibility.Visible, "Invalid Auto-Type has no inline error.");
            Field<TextBox>(editor, "TxtAutoTypeSeq").Text = "{S:PIN}{TAB}{PASSWORD}";
            Require(await editor.PrepareFormForSaveAsync() && draft.IsSaveRequired == true, "Valid edited form was rejected.");
            Require(DispatcherAccess(editor) && draft.Current.History.Count == 1, "Preparation did not keep collection updates on the STA context.");
            Require(source.Title == "Original" && source.History.Count == 0, "Editing changed the source model.");
        }
        finally { editor.CancelForLock(); source.ClearSecrets(); }
        object attachmentProtection = await VerifyAttachmentProtectionLifecycleAsync();
        Console.WriteLine("Editor verification: passed with hidden synthetic WPF attachment lifecycle windows.");
        return new { SyntheticOnly = true, WindowsShown = false, HiddenModalLifecycleDialogsShown = true, DesktopInputUsed = false, MonotonicRevealDeadline = true,
            HiddenPlaintextControlCleared = true, InlineTitleExpiryAndAutoTypeValidation = true, DirtyState = true,
            BoundHistoryPreparedOnDispatcher = true, SourceUnchanged = true, LockDiscardBypassesPrompt = true,
            HiddenAttachmentProtectionLifecycle = attachmentProtection };
    }

    private static async Task<object> VerifyAttachmentProtectionLifecycleAsync()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SQLitePass-wpf-attachment-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var master = new MasterKey("synthetic WPF attachment protection verification");
            string path = Path.Combine(directory, "attachment.kpd");
            var settings = new AppSettings { EnableDualFileBackup = false };
            var expected = new Dictionary<Guid, bool[]>();
            await using (var session = await VaultSession.CreateAsync(path, master, settings, "General", "Recycle Bin"))
            {
                async Task<Guid> RunScenarioAsync(string title, bool[] initialMarkers, bool[] expectedMarkers,
                    Func<EntryEditDialog, Task> interact, bool save)
                {
                    var entry = new PwEntry { Title = title, GroupId = session.Metadata.RootGroupId!.Value };
                    for (int index = 0; index < initialMarkers.Length; index++)
                        entry.Attachments.Add(new PwAttachment { EntryId = entry.Id, FileName = $"synthetic-{index}.bin", Data = [(byte)(index + 1), 2, 3], IsProtected = initialMarkers[index] });
                    await session.Storage.SaveEntryAsync(entry, session.Crypto);
                    var loaded = await session.Storage.LoadEntryAsync(entry.Id, session.Crypto);
                    using var draft = EntryEditDraft.Create(loaded);
                    loaded.ClearSecrets();
                    var dialog = new EntryEditDialog(draft)
                    {
                        ShowInTaskbar = false,
                        ShowActivated = false,
                        Opacity = 0,
                        WindowStyle = WindowStyle.None
                    };
                    bool? accepted = ShowHiddenDialog(dialog, () => interact(dialog));
                    if (save)
                    {
                        Require(accepted == true, $"WPF attachment scenario '{title}' did not accept its save.");
                        Require(draft.Current.Attachments.Select(item => item.IsProtected).SequenceEqual(expectedMarkers),
                            $"WPF attachment scenario '{title}' changed a marker during save or close.");
                        await session.Storage.SaveEntryAsync(draft.Current, session.Crypto);
                        expected.Add(entry.Id, expectedMarkers);
                    }
                    else
                    {
                        Require(accepted != true, $"WPF attachment scenario '{title}' unexpectedly saved.");
                        expected.Add(entry.Id, initialMarkers);
                    }
                    entry.ClearSecrets();
                    return entry.Id;
                }

                await RunScenarioAsync("newly protected", [false], [true], async dialog =>
                {
                    Field<ListBox>(dialog, "LstAttachments").SelectedIndex = 0;
                    Field<CheckBox>(dialog, "ChkAttachmentProtected").IsChecked = true;
                    await PrepareAndAcceptAsync(dialog, "newly protected");
                }, save: true);
                await RunScenarioAsync("already protected", [true], [true], async dialog =>
                {
                    Field<ListBox>(dialog, "LstAttachments").SelectedIndex = 0;
                    Require(Field<CheckBox>(dialog, "ChkAttachmentProtected").IsChecked == true, "Protected attachment state was not displayed.");
                    await PrepareAndAcceptAsync(dialog, "already protected");
                }, save: true);
                await RunScenarioAsync("protection intentionally removed", [true], [false], async dialog =>
                {
                    Field<ListBox>(dialog, "LstAttachments").SelectedIndex = 0;
                    Field<CheckBox>(dialog, "ChkAttachmentProtected").IsChecked = false;
                    await PrepareAndAcceptAsync(dialog, "protection intentionally removed");
                }, save: true);
                await RunScenarioAsync("selection switches and selected item saves", [true, false], [true, true], async dialog =>
                {
                    var attachments = Field<ListBox>(dialog, "LstAttachments");
                    var protection = Field<CheckBox>(dialog, "ChkAttachmentProtected");
                    attachments.SelectedIndex = 0;
                    Require(protection.IsChecked == true, "First selected attachment state was not displayed.");
                    attachments.SelectedIndex = 1;
                    Require(protection.IsChecked == false, "Second selected attachment state was not displayed.");
                    protection.IsChecked = true;
                    attachments.SelectedIndex = 0;
                    Require(protection.IsChecked == true, "Returning to the first attachment changed its protection state.");
                    await PrepareAndAcceptAsync(dialog, "selection switches and selected item saves");
                }, save: true);
                await RunScenarioAsync("cancel without save", [true], [true], async dialog =>
                {
                    Field<ListBox>(dialog, "LstAttachments").SelectedIndex = 0;
                    dialog.DialogResult = false;
                    await Task.CompletedTask;
                }, save: false);
                await RunScenarioAsync("lock cancels modified draft", [false], [false], async dialog =>
                {
                    Field<ListBox>(dialog, "LstAttachments").SelectedIndex = 0;
                    Field<CheckBox>(dialog, "ChkAttachmentProtected").IsChecked = true;
                    dialog.CancelForLock();
                    await Task.CompletedTask;
                }, save: false);
            }

            await using (var reopened = await VaultSession.OpenAsync(path, master, settings, () => Task.FromResult(false))
                ?? throw new InvalidDataException("Synthetic WPF attachment vault could not be reopened."))
            {
                foreach ((Guid id, bool[] markers) in expected)
                {
                    var saved = await reopened.Storage.LoadEntryAsync(id, reopened.Crypto);
                    try
                    {
                        Require(saved.Attachments.Select(item => item.IsProtected).SequenceEqual(markers),
                            $"WPF attachment protection markers changed across save, close, and vault reopen for entry '{saved.Title}'.");
                    }
                    finally { saved.ClearSecrets(); }
                }
            }
            return new { Scenarios = expected.Count, NewlyProtected = true, AlreadyProtected = true,
                IntentionalRemoval = true, SelectionSwitching = true, SelectedAtSave = true,
                CancelAndLockDiscard = true, PersistedAfterVaultReopen = true };
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static bool? ShowHiddenDialog(EntryEditDialog dialog, Func<Task> interact)
    {
        Exception? failure = null;
        dialog.Loaded += async (_, _) =>
        {
            try { await interact(); }
            catch (Exception exception)
            {
                failure = exception;
                if (!dialog.IsLoaded) return;
                if (dialog.IsVisible) dialog.DialogResult = false;
            }
        };
        bool? result = dialog.ShowDialog();
        if (failure is not null) throw new InvalidDataException("Synthetic WPF attachment dialog interaction failed.", failure);
        return result;
    }

    private static async Task PrepareAndAcceptAsync(EntryEditDialog dialog, string scenario)
    {
        Field<TextBox>(dialog, "TxtTitle").Text = "Saved " + scenario;
        Require(await dialog.PrepareFormForSaveAsync(), $"WPF attachment scenario '{scenario}' was rejected during save preparation.");
        dialog.DialogResult = true;
    }
    private static bool DispatcherAccess(DependencyObject instance) => instance.Dispatcher.CheckAccess();
}
