using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    [Fact]
    public async Task ClipboardLeaseOwnershipMovesBetweenVaultWindowsWithoutClearingNewerText()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var state = new SharedClipboardState();
            var firstBackend = new TestSharedClipboard(state, "first-window");
            var secondBackend = new TestSharedClipboard(state, "second-window");
            using var first = new SessionClipboard(firstBackend);
            using var second = new SessionClipboard(secondBackend);

            Assert.True(await first.CopyAsync("synthetic first value", TimeSpan.FromSeconds(10), timeout.Token));
            Assert.True(await second.CopyAsync("synthetic second value", TimeSpan.FromSeconds(10), timeout.Token));
            Assert.Equal("synthetic second value", state.Text);

            Assert.Equal(ClipboardClearResult.Replaced, await first.ClearAsync());
            Assert.Equal(0, firstBackend.ClearCount);
            Assert.Equal("synthetic second value", state.Text);
            Assert.Equal(ClipboardClearResult.Cleared, await second.ClearAsync());
            Assert.Null(state.Text);
        }, timeout.Token);
    }

    [Fact]
    public async Task CustomFieldCopyDialogRequiresANameSelectionAndNeverShowsValues()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(() =>
        {
            var dialog = new CustomFieldCopyDialog(
                [new EntryCustomFieldName("Recovery code", IsProtected: true)], key => key);
            try
            {
                var list = dialog.FieldList;
                var accept = dialog.AcceptButton;
                Assert.False(accept.IsEnabled);
                Assert.Equal("Recovery code (CopyCustomFieldProtected)", Assert.Single(list.Items)?.ToString());
                list.SelectedIndex = 0;
                Assert.True(accept.IsEnabled);
                accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("Recovery code", dialog.ResultKey);
            }
            finally { dialog.Close(); }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task WorkspaceThemeTextMeetsContrastInAllSupportedVariants()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(() =>
        {
            static double Luminance(Color color)
            {
                static double Linear(byte value)
                {
                    double channel = value / 255.0;
                    return channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
                }
                return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
            }
            Color ColorFor(string key, ThemeVariant theme)
            {
                Assert.True(Application.Current!.Resources.TryGetResource(key, theme, out var value), key);
                return Assert.IsAssignableFrom<ISolidColorBrush>(value).Color;
            }
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark, DesktopAppearance.HighContrast })
            foreach (string foreground in new[] { "WorkspaceText", "WorkspaceMuted", "WorkspaceLink", "WorkspaceDanger", "WorkspaceWarning" })
            foreach (string background in new[] { "WorkspaceCanvas", "WorkspaceSurface", "WorkspaceSidebar" })
            {
                double a = Luminance(ColorFor(foreground, theme)), b = Luminance(ColorFor(background, theme));
                double ratio = (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
                Assert.True(ratio >= 4.5, $"{theme}: {foreground}/{background} = {ratio:F2}");
            }
            return true;
        }, timeout.Token);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("it")]
    [InlineData("fr")]
    [InlineData("de")]
    [InlineData("es")]
    public async Task WorkspaceAccessibleNamesFollowTheSelectedLanguage(string language)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var window = new VaultWindow(new AppSettings { Language = language }, useNativeSession: false);
            window.Show();
            try
            {
                foreach (var (name, key) in new (string, string)[]
                {
                    ("SearchBox", "SearchPlaceholder"), ("AdvancedSearch", "AdvancedSearchTitle"),
                    ("ResetFilters", "ResetEntryFilters"), ("TitleColumnHeader", "ColTitle"),
                    ("UserColumnHeader", "ColUserName"), ("PasswordColumnHeader", "ColPassword"),
                    ("UrlColumnHeader", "ColUrl"), ("NotesColumnHeader", "ColNotes"),
                    ("UpdatedColumnHeader", "ColUpdatedAt"), ("TagFilter", "TagFilterLabel"),
                    ("ExpiryFilter", "ExpiryFilterLabel"), ("SearchProfiles", "SearchProfileLabel")
                })
                {
                    var control = window.FindControl<Control>(name)!;
                    Assert.Equal(SQLitePass.UI.Services.TranslationCatalog.GetText(language, key).Replace("_", ""),
                        AutomationProperties.GetName(control));
                }
            }
            finally
            {
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed += (_, _) => closed.TrySetResult();
                window.Close();
                await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }
            return true;
        }, timeout.Token);
    }

    [Fact]
    public async Task SharedWorkspaceRestoresFolderNavigationAndEntryGestures()
    {
        var directory = Directory.CreateTempSubdirectory("SQLitePass-Avalonia-workspace-");
        string path = Path.Combine(directory.FullName, "fixture.kpd");
        const string password = "Synthetic-workspace-passphrase!";
        const string entrySecret = "Synthetic-entry-password!";
        var store = new AppSettingsStore(Path.Combine(directory.FullName, "profile"));
        store.Save(new AppSettings { Language = "en", LastOpenedVaultPath = path, EnableDualFileBackup = false });
        try
        {
            using var master = new MasterKey(password);
            await using (var seed = await VaultSession.CreateAsync(path, master, store.Load(), "General", "Recycle bin"))
            {
                var parent = (await seed.Storage.LoadAllGroupsAsync(seed.Crypto)).Single(group => group.Name == "General");
                var nested = new PwGroup { ParentId = parent.Id, Name = "Nested group" };
                await seed.Storage.SaveGroupAsync(nested, seed.Crypto);
                var item = new PwEntry
                {
                    GroupId = nested.Id,
                    Title = "Synthetic entry",
                    UserName = "demo-user",
                    Password = entrySecret,
                    Url = "https://synthetic.example.test/login",
                    Notes = "Synthetic note for clipboard coverage"
                };
                item.CustomFields.Add(new PwCustomField
                {
                    Key = "TimeOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQ", IsProtected = true
                });
                item.CustomFields.Add(new PwCustomField
                {
                    Key = "HmacOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", IsProtected = true
                });
                item.CustomFields.Add(new PwCustomField
                {
                    Key = "Recovery code", Value = "Synthetic-recovery-code", IsProtected = true
                });
                try { await seed.Storage.SaveEntryAsync(item, seed.Crypto); }
                finally { item.ClearSecrets(); }
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
            await desktop.Dispatch(async () =>
            {
                var backend = new TestWorkspaceClipboard();
                var window = new VaultWindow(store.Load(), useNativeSession: false, new SessionClipboard(backend));
                var passwordBox = window.FindControl<TextBox>("MasterPassword")!;
                window.Show();
                try
                {
                    Assert.True(window.FindControl<Button>("LoginSettings")!.IsVisible);
                    Assert.True(window.FindControl<Button>("LoginTheme")!.IsVisible);
                    VerifyCompactUnlock();
                    var useKey = window.FindControl<CheckBox>("UseKeyFile")!;
                    double compactWidth = window.Bounds.Width;
                    double compactHeight = window.Bounds.Height;
                    useKey.IsChecked = true;
                    await WaitAsync(() => window.Bounds.Height > compactHeight, timeout.Token);
                    useKey.IsChecked = false;
                    await WaitAsync(() => window.Bounds.Height == compactHeight, timeout.Token);
                    await window.ToggleThemeAsync(dark => store.Update(settings => settings.DarkMode = dark));
                    Assert.False(store.Load().DarkMode);
                    Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);

                    passwordBox.Text = password;
                    window.FindControl<Button>("LoginReveal")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.True(passwordBox.RevealPassword);
                    await window.OpenVaultAsync();
                    Assert.False(passwordBox.RevealPassword);
                    Assert.Equal(OperatingSystem.IsLinux() ? WindowDecorations.None : WindowDecorations.BorderOnly, window.WindowDecorations);
                    Assert.True(window.CanResize);
                    Assert.Equal("fixture", window.FindControl<TextBlock>("WorkspaceTitle")!.Text);
                    Assert.True(window.FindControl<Button>("VaultSettings")!.IsVisible);
                    Assert.True(window.FindControl<Button>("VaultDefaultUserName")!.IsVisible);
                    Assert.True(window.FindControl<Button>("VaultTheme")!.IsVisible);
                    Assert.True(window.FindControl<StackPanel>("VaultToolbar")!.IsVisible);
                    var header = window.FindControl<Grid>("EntryHeaderGrid")!;
                    double workspaceWidth = window.Width;
                    window.Width = 900;
                    await WaitAsync(() => window.Bounds.Width < 1000 && header.ColumnDefinitions[8].Width.Value == 0, timeout.Token);
                    window.Width = 1100;
                    await WaitAsync(() => window.Bounds.Width >= 1000 && header.ColumnDefinitions[8].Width.IsStar, timeout.Token);
                    window.Width = workspaceWidth;
                    var searchBox = window.FindControl<TextBox>("SearchBox")!;
                    Assert.Equal("Search entries...", AutomationProperties.GetName(searchBox));
                    Assert.Equal("Search all active entries", AutomationProperties.GetName(window.FindControl<Button>("Search")!));
                    Assert.Equal("Advanced search", AutomationProperties.GetName(window.FindControl<Button>("AdvancedSearch")!));
                    Assert.Equal("Reset filters", AutomationProperties.GetName(window.FindControl<Button>("ResetFilters")!));
                    Assert.Equal("Title", AutomationProperties.GetName(window.FindControl<Button>("TitleColumnHeader")!));
                    Assert.Equal("Username", AutomationProperties.GetName(window.FindControl<Button>("UserColumnHeader")!));
                    Assert.Equal("Password", AutomationProperties.GetName(window.FindControl<Button>("PasswordColumnHeader")!));
                    searchBox.Text = "synthetic query";
                    searchBox.SelectionStart = 0;
                    searchBox.SelectionEnd = 0;
                    window.RaiseEvent(new KeyEventArgs
                    {
                        RoutedEvent = InputElement.KeyDownEvent,
                        Key = Key.F,
                        KeyModifiers = KeyModifiers.Control
                    });
                    Assert.True(searchBox.IsFocused);
                    Assert.Equal("synthetic query", searchBox.SelectedText);
                    searchBox.Text = string.Empty;
                    // Drain the debounced search before exercising selection and secret gestures.
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
                    await WaitAsync(() => window.FindControl<ListBox>("Entries")!.IsEnabled, timeout.Token);
                    await window.SearchAsync();
                    foreach (string name in new[] { "WindowMinimize", "WindowMaximize", "WindowClose" })
                        Assert.True(window.FindControl<Button>(name)!.IsEffectivelyVisible);

                    var tree = window.FindControl<TreeView>("Groups")!;
                    var emptyCreate = window.FindControl<Button>("EmptyNewEntry")!;
                    var addCommand = window.FindControl<MenuItem>("NewEntryCommand")!;
                    var emptyTrashCommand = window.FindControl<MenuItem>("EmptyRecycleBin")!;
                    var context = tree.ContextMenu!.Items.OfType<MenuItem>().ToArray();
                    Assert.Contains(context, item => Equals(item.Header, addCommand.Header));
                    Assert.Contains(context, item => Equals(item.Header, emptyTrashCommand.Header));
                    Assert.False(emptyCreate.IsEffectivelyVisible);
                    await window.SelectGroupAsync(window.FolderChoices.Single(group => group.IsRecycleBin));
                    Assert.False(emptyCreate.IsEffectivelyVisible);
                    Assert.True(emptyTrashCommand.IsEnabled);
                    await window.SelectGroupAsync(window.FolderChoices.Single(group => group.Caption == "General"));
                    Assert.True(emptyCreate.IsEffectivelyVisible);
                    Assert.True(emptyCreate.IsEffectivelyEnabled);

                    var parent = window.FolderChoices.Single(group => group.Caption == "General");
                    var nested = Assert.Single(parent.Children);
                    Assert.Equal("Nested group", nested.Caption);
                    Assert.True(tree.IsVisible);
                    parent.Expanded = true;
                    window.UpdateLayout();
                    var folderName = tree.GetVisualDescendants().OfType<TextBlock>().Single(label => label.Text == nested.Caption);
                    var folderPoint = CenterOf(folderName);
                    var folderPath = window.FindControl<TextBlock>("FolderPath")!;
                    string? previousPath = folderPath.Text;
                    window.MouseMove(folderPoint, RawInputModifiers.None);
                    window.MouseDown(folderPoint, MouseButton.Left, RawInputModifiers.None);
                    Assert.True(tree.IsEffectivelyEnabled);
                    Assert.Equal(previousPath, folderPath.Text);
                    window.MouseUp(folderPoint, MouseButton.Left, RawInputModifiers.None);
                    await WaitAsync(() => (tree.SelectedItem as GroupChoice)?.Id == nested.Id &&
                        folderPath.Text == nested.Name &&
                        window.FindControl<Grid>("VaultPanel")!.IsEnabled &&
                        window.FindControl<StackPanel>("VaultToolbar")!.IsEnabled, timeout.Token);
                    var entries = window.FindControl<ListBox>("Entries")!;
                    var row = Assert.IsType<EntryRow>(Assert.Single(entries.Items));
                    Assert.Equal("••••••••", row.DisplayPassword);
                    entries.SelectedItem = row;
                    foreach ((string name, string expected) in new[]
                    {
                        ("CopyTitle", row.Title),
                        ("CopyUrl", row.Url),
                        ("CopyNotes", row.Notes)
                    })
                    {
                        var copy = window.FindControl<MenuItem>(name)!;
                        Assert.True(copy.IsEnabled);
                        Assert.Contains(entries.ContextMenu!.Items.OfType<MenuItem>(), item => Equals(item.Header, copy.Header));
                        copy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        await WaitAsync(() => backend.Text == expected, timeout.Token);
                        window.FindControl<MenuItem>("ClearClipboard")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        await WaitAsync(() => backend.Text == null, timeout.Token);
                    }
                    var copyCustomField = window.FindControl<MenuItem>("CopyCustomField")!;
                    Assert.True(copyCustomField.IsEnabled);
                    Assert.Contains(entries.ContextMenu!.Items.OfType<MenuItem>(), item => Equals(item.Header, copyCustomField.Header));
                    IReadOnlyList<EntryCustomFieldName>? offeredFields = null;
                    await window.CopyCustomFieldAsync(row, (fields, token) =>
                    {
                        token.ThrowIfCancellationRequested();
                        offeredFields = fields;
                        return Task.FromResult<string?>("Recovery code");
                    });
                    Assert.Contains(offeredFields!, field => field.Key == "Recovery code" && field.IsProtected);
                    await WaitAsync(() => backend.Text == "Synthetic-recovery-code", timeout.Token);
                    window.FindControl<MenuItem>("ClearClipboard")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await WaitAsync(() => backend.Text == null, timeout.Token);
                    var copyTimeOtp = window.FindControl<MenuItem>("CopyTimeOtp")!;
                    Assert.True(copyTimeOtp.IsEnabled);
                    Assert.Contains(entries.ContextMenu!.Items.OfType<MenuItem>(), item => Equals(item.Header, copyTimeOtp.Header));
                    copyTimeOtp.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await WaitAsync(() => backend.Text is { } code && System.Text.RegularExpressions.Regex.IsMatch(code, "^\\d{6}$"), timeout.Token);
                    window.FindControl<MenuItem>("ClearClipboard")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await WaitAsync(() => backend.Text == null, timeout.Token);
                    var showTimeOtp = window.FindControl<MenuItem>("ShowTimeOtp")!;
                    Assert.Contains(entries.ContextMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, showTimeOtp.Header));
                    var showHmacOtp = window.FindControl<MenuItem>("ShowHmacOtp")!;
                    var copyHmacOtp = window.FindControl<MenuItem>("CopyHmacOtp")!;
                    Assert.Contains(entries.ContextMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, showHmacOtp.Header));
                    Assert.Contains(entries.ContextMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, copyHmacOtp.Header));
                    copyHmacOtp.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await WaitAsync(() => backend.Text == "755224", timeout.Token);
                    window.FindControl<MenuItem>("ClearClipboard")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await WaitAsync(() => backend.Text == null, timeout.Token);
                    await WaitAsync(() => entries.IsEnabled && entries.SelectedItem is EntryRow updated && updated.Revision > row.Revision, timeout.Token);
                    row = Assert.IsType<EntryRow>(entries.SelectedItem);
                    var quality = window.FindControl<ProgressBar>("PreviewQuality")!;
                    var estimate = window.FindControl<Button>("PreviewEstimateQuality")!;
                    Assert.False(quality.IsVisible);
                    Assert.True(estimate.IsEffectivelyEnabled);
                    estimate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await WaitAsync(() => quality.IsVisible && entries.IsEnabled, timeout.Token);
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
                    Assert.Equal(Math.Min(PasswordGenerator.EstimateQualityBits(entrySecret), 128), quality.Value);
                    // Selection restoration can complete after the HOTP page refresh on headless Linux.
                    row = Assert.IsType<EntryRow>(Assert.Single(entries.Items));
                    entries.SelectedItem = row;
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
                    row = Assert.IsType<EntryRow>(entries.SelectedItem);
                    var preview = window.FindControl<TextBlock>("PreviewSecret")!;
                    var reveal = window.FindControl<Button>("PreviewReveal")!;
                    Assert.Equal(row.PasswordMask, preview.Text);
                    Assert.Null(backend.Text);
                    reveal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await WaitAsync(() => entries.IsEnabled, timeout.Token);
                    Assert.True(preview.Text == entrySecret, $"Preview reveal failed. Status: {window.FindControl<TextBlock>("StatusText")!.Text}; selected row unchanged: {ReferenceEquals(entries.SelectedItem, row)}.");
                    reveal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(row.PasswordMask, preview.Text);
                    Assert.Null(backend.Text);
                    entries.SelectedItem = null;
                    Assert.False(quality.IsVisible);
                    Assert.False(estimate.IsEnabled);

                    // The HOTP write refreshes the page. Bind the column assertion to the current
                    // page after that authenticated refresh has completed.
                    await window.SearchAsync();
                    row = Assert.IsType<EntryRow>(Assert.Single(entries.Items));
                    var columnCommand = window.FindControl<MenuItem>("PasswordColumnCommand")!;
                    columnCommand.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await WaitAsync(() => entries.IsEnabled && entries.Items.OfType<EntryRow>()
                        .Any(current => current.Id == row.Id && current.DisplayPassword == entrySecret), timeout.Token);
                    row = Assert.IsType<EntryRow>(Assert.Single(entries.Items));
                    columnCommand.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Assert.Equal(row.PasswordMask, row.DisplayPassword);

                    await using (var writer = Assert.IsType<VaultSession>(await VaultSession.OpenAsync(path, master, store.Load(),
                        () => Task.FromResult(false), timeout.Token)))
                    {
                        var updated = await writer.Storage.LoadEntryAsync(row.Id, writer.Crypto, row.Revision);
                        try
                        {
                            updated.Notes = "Edited in another session";
                            await writer.Storage.SaveEntryAsync(updated, writer.Crypto);
                        }
                        finally { updated.ClearSecrets(); }
                    }
                    columnCommand.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    var status = window.FindControl<TextBlock>("StatusText")!;
                    await WaitAsync(() => entries.IsEnabled && status.Text?.StartsWith("The state changed", StringComparison.Ordinal) == true, timeout.Token);
                    Assert.Equal(row.PasswordMask, row.DisplayPassword);
                    await window.SearchAsync();
                    row = Assert.IsType<EntryRow>(Assert.Single(entries.Items));
                    columnCommand.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await WaitAsync(() => row.DisplayPassword == entrySecret && entries.IsEnabled, timeout.Token);
                    columnCommand.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Assert.Equal(row.PasswordMask, row.DisplayPassword);

                    DoubleClick("EntryUserCell");
                    await WaitAsync(() => backend.Text == "demo-user", timeout.Token);
                    await WaitAsync(() => entries.IsEnabled, timeout.Token);
                    DoubleClick("EntryPasswordCell");
                    await WaitAsync(() => backend.Text == entrySecret, timeout.Token);
                    await WaitAsync(() => entries.IsEnabled, timeout.Token);
                    Assert.Equal("••••••••", row.DisplayPassword);

                    DoubleClick("EntryTitleCell");
                    await WaitAsync(() => window.OwnedWindows.OfType<EntryEditor>().Any(), timeout.Token);
                    var editor = window.OwnedWindows.OfType<EntryEditor>().Single();
                    Assert.Equal("Synthetic entry", editor.FindControl<TextBox>("EntryTitle")!.Text);
                    var sections = editor.FindControl<TabControl>("Sections")!;
                    var credentials = editor.FindControl<ScrollViewer>("CredentialsScroll")!;
                    await WaitAsync(() => credentials.Viewport.Height > 0, timeout.Token);
                    Assert.Single(sections.Items.OfType<TabItem>().Select(tab => tab.Bounds.Y).Distinct());
                    Assert.True(credentials.Extent.Height <= credentials.Viewport.Height);

                    editor.Width = editor.MinWidth;
                    editor.Height = editor.MinHeight;
                    await WaitAsync(() => credentials.Extent.Height > credentials.Viewport.Height, timeout.Token);
                    Assert.Single(sections.Items.OfType<TabItem>().Select(tab => tab.Bounds.Y).Distinct());
                    var bar = credentials.GetVisualDescendants().OfType<ScrollBar>().Single(control =>
                        control.Name == "PART_VerticalScrollBar" && ReferenceEquals(control.TemplatedParent, credentials));
                    var titleField = editor.FindControl<TextBox>("EntryTitle")!;
                    double fieldRight = titleField.TranslatePoint(new Point(titleField.Bounds.Width, 0), editor)!.Value.X;
                    Assert.True(bar.IsEffectivelyVisible);
                    Assert.True(bar.TranslatePoint(default, editor)!.Value.X > fieldRight);
                    editor.FindControl<TextBox>("EntryTitle")!.Text = "Discard this synthetic change";
                    await WaitAsync(() => editor.FindControl<TextBlock>("EditedIndicator")!.IsVisible, timeout.Token);
                    editor.Close();
                    await WaitAsync(() => editor.OwnedWindows.Any(), timeout.Token);
                    await window.LockVaultAsync();
                    Assert.Equal("SQLitePass", window.FindControl<TextBlock>("WorkspaceTitle")!.Text);
                    Assert.False(editor.IsVisible);
                    Assert.Null(backend.Text);
                    Assert.Empty(entries.Items);
                    Assert.Empty(tree.Items);
                    Assert.False(window.FindControl<Border>("EntryPreview")!.IsVisible);
                    await WaitAsync(() => window.Bounds.Width == compactWidth, timeout.Token);
                    VerifyCompactUnlock();

                    void DoubleClick(string name)
                    {
                        window.UpdateLayout();
                        var cell = window.GetVisualDescendants().OfType<Border>().Single(border => border.Name == name);
                        var point = CenterOf(cell);
                        window.MouseMove(point, RawInputModifiers.None);
                        for (int click = 0; click < 2; click++)
                        {
                            window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                            window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                        }
                    }

                    Point CenterOf(Control control) =>
                        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

                    void VerifyCompactUnlock()
                    {
                        window.UpdateLayout();
                        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
                        Assert.False(window.CanResize);
                        var card = window.FindControl<Border>("UnlockCard")!;
                        Assert.Equal(window.Bounds.Width, card.Bounds.Width, 0);
                        Assert.InRange(window.Bounds.Height - card.Bounds.Height, 0, 40);
                    }
                }
                finally
                {
                    await window.LockVaultAsync();
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    window.Closed += (_, _) => closed.TrySetResult();
                    window.Close();
                    await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }
                return true;
            }, timeout.Token);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task WaitAsync(Func<bool> condition, CancellationToken token,
        [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        try { while (!condition()) await Task.Delay(20, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { throw new TimeoutException($"Timed out waiting for {expression}."); }
    }

    private sealed class TestWorkspaceClipboard : ISensitiveClipboard, IClipboardLease
    {
        public string? Text { get; private set; }

        public ValueTask<IClipboardLease?> TryCopyAsync(string text)
        {
            Text = text;
            return ValueTask.FromResult<IClipboardLease?>(this);
        }

        public ValueTask<ClipboardClearResult> TryClearAsync()
        {
            Text = null;
            return ValueTask.FromResult(ClipboardClearResult.Cleared);
        }

        public void Dispose() { }
    }

    private sealed class SharedClipboardState
    {
        public string? Text { get; set; }
        public string? Owner { get; set; }
    }

    private sealed class TestSharedClipboard(SharedClipboardState state, string owner) : ISensitiveClipboard
    {
        public int ClearCount { get; private set; }
        public ValueTask<IClipboardLease?> TryCopyAsync(string text)
        {
            state.Text = text;
            state.Owner = owner;
            return ValueTask.FromResult<IClipboardLease?>(new TestLease(this, state, owner));
        }
        public void Dispose() { }

        private sealed class TestLease(TestSharedClipboard backend, SharedClipboardState state, string owner) : IClipboardLease
        {
            public ValueTask<ClipboardClearResult> TryClearAsync()
            {
                backend.ClearCount++;
                if (!string.Equals(state.Owner, owner, StringComparison.Ordinal)) return ValueTask.FromResult(ClipboardClearResult.Replaced);
                state.Text = null;
                state.Owner = null;
                return ValueTask.FromResult(ClipboardClearResult.Cleared);
            }
        }
    }
}
