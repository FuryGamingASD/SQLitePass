using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using SQLitePass.Core.Services;

namespace SQLitePass.WindowsImport;

/// <summary>Explicit, per-record import from a selected Windows application.</summary>
public sealed class AssistedImportWindow : Window
{
    private readonly Func<string, string> _text;
    private readonly VaultImportFormat _format;
    private readonly Guid _destination;
    private readonly ComboBox _windows = new() { MinWidth = 350 };
    private readonly List<ComboBox> _maps = [];
    private readonly List<FrameworkElement> _editors = [];
    private readonly ListBox _staged = new() { Height = 85 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly List<AssistedImportRecord> _records = [];
    private SourceWindow? _selectedSource;
    private bool _busy;
    private bool _unavailable;
    public VaultFileImportPlan? Result { get; private set; }

    private AssistedImportWindow(VaultImportFormat format, Guid destination, Func<string, string> text)
    {
        _format = format; _destination = destination; _text = text;
        Title = KeePassImportProfiles.DisplayName(format);
        Width = 650; Height = 760; MinWidth = 500; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SourceInitialized += (_, _) =>
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (!SetWindowDisplayAffinity(handle, 0x11)) SetWindowDisplayAffinity(handle, 1);
        };
        var outer = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var panel = new StackPanel { Margin = new Thickness(16) };
        outer.Content = panel; Content = outer;
        panel.Children.Add(new TextBlock { Text = T("Intro"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(_windows);
        var sourceActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
        sourceActions.Children.Add(Button(T("Refresh"), () => { RefreshWindows(); return Task.CompletedTask; }));
        sourceActions.Children.Add(Button(T("Fields"), LoadFieldsAsync));
        panel.Children.Add(sourceActions);
        _windows.SelectionChanged += (_, _) => { _selectedSource = null; SetFields([]); };
        var names = format == VaultImportFormat.SteganosUi
            ? new[] { "Title", "Group", "UserName", "Password", "Notes", "Url", "AlternateUrl" }
            : new[] { "Title", "UserName", "Password", "Notes" };
        foreach (string name in names)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
            var label = new TextBlock { Text = T(name), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(label);
            FrameworkElement editor = name == "Password" ? new PasswordBox() :
                new TextBox { AcceptsReturn = name == "Notes", MinHeight = name == "Notes" ? 42 : 24 };
            System.Windows.Automation.AutomationProperties.SetName(editor, T(name));
            Grid.SetColumn(editor, 1); row.Children.Add(editor);
            var map = new ComboBox { Margin = new Thickness(5, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(map, T(name) + " " + T("Fields"));
            Grid.SetColumn(map, 2); row.Children.Add(map);
            _maps.Add(map); _editors.Add(editor); panel.Children.Add(row);
        }
        SetFields([]);
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        actions.Children.Add(Button(T("Capture"), CaptureAsync));
        actions.Children.Add(Button(T("Add"), () => { AddRecord(); return Task.CompletedTask; }));
        panel.Children.Add(actions);
        panel.Children.Add(_staged);
        panel.Children.Add(_status);
        var end = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        end.Children.Add(Button(T("Finish"), () => { Finish(); return Task.CompletedTask; }));
        end.Children.Add(Button(T("Cancel"), () => { Close(); return Task.CompletedTask; }));
        panel.Children.Add(end);
        Loaded += (_, _) => RefreshWindows();
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
        Closed += (_, _) => Clear();
    }

    public static VaultFileImportPlan? Show(IntPtr owner, VaultImportFormat format, Guid destination, Func<string, string> text)
    {
        if (!KeePassImportProfiles.IsFileless(format)) throw new ArgumentOutOfRangeException(nameof(format));
        var window = new AssistedImportWindow(format, destination, text);
        if (owner != IntPtr.Zero) new WindowInteropHelper(window).Owner = owner;
        return window.ShowDialog() == true ? window.Result : null;
    }

    private string T(string key) => _text("AssistedImport" + key);

    private static Button Button(string text, Func<Task> action)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(9, 4, 9, 4) };
        button.Click += async (_, _) => await action();
        return button;
    }

    private void RefreshWindows()
    {
        if (_busy || _unavailable) return;
        _windows.ItemsSource = null;
        _selectedSource = null; SetFields([]);
        string product = _format == VaultImportFormat.PassKeeperUi ? "PassKeeper" : "Steganos";
        var windows = WindowsSourceReader.ListWindows(product);
        _windows.ItemsSource = windows;
        if (windows.Count == 1) _windows.SelectedIndex = 0;
        _status.Text = windows.Count == 0 ? T("NoSource") : "";
    }

    private void SetFields(IReadOnlyList<SourceField> fields)
    {
        foreach (ComboBox map in _maps)
        {
            map.ItemsSource = new object[] { T("None") }.Concat(fields).ToArray();
            map.SelectedIndex = 0;
        }
    }

    private async Task LoadFieldsAsync()
    {
        if (_busy || _unavailable || _windows.SelectedItem is not SourceWindow source) return;
        await RunProbeAsync(async () =>
        {
            var fields = await Task.Run(() => WindowsSourceReader.ListFields(source));
            if (_unavailable) return;
            SetFields(fields); _selectedSource = source;
            _status.Text = fields.Count == 0 ? T("NoFields") : T("Map");
        });
    }

    private async Task CaptureAsync()
    {
        if (_busy || _unavailable || _selectedSource is not SourceWindow source || _windows.SelectedItem is not SourceWindow selectedSource || selectedSource != source) return;
        var selected = _maps.Select(m => m.SelectedItem as SourceField).ToArray();
        if (selected.Any(f => f?.Protected == true) ||
            selected.Where(f => f != null).Select(f => string.Join(",", f!.RuntimeId)).Distinct().Count() != selected.Count(f => f != null) ||
            selected.All(f => f == null))
        { _status.Text = T("InvalidMap"); return; }
        if (MessageBox.Show(this, T("ConfirmRead"), Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await RunProbeAsync(async () =>
        {
            string[] values = await Task.Run(() => WindowsSourceReader.Read(source, selected));
            try
            {
                if (_unavailable) return;
                for (int i = 0; i < values.Length; i++)
                    if (selected[i] != null) SetEditor(i, values[i]);
                _status.Text = T("Review");
            }
            finally { Array.Clear(values); }
        });
    }

    private async Task RunProbeAsync(Func<Task> action)
    {
        _busy = true; IsEnabled = false;
        try { await action().WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (TimeoutException) { _unavailable = true; SetFields([]); _selectedSource = null; _status.Text = T("Timeout"); }
        catch (Exception)
        { SetFields([]); _selectedSource = null; _status.Text = T("ReadFailed"); }
        finally { _busy = false; IsEnabled = true; }
    }

    private string GetEditor(int index) => _editors[index] switch
    {
        PasswordBox p => p.Password, TextBox t => t.Text, _ => ""
    };

    private void SetEditor(int index, string value)
    {
        if (_editors[index] is PasswordBox p) p.Password = value;
        else if (_editors[index] is TextBox t) t.Text = value;
    }

    private void AddRecord()
    {
        if (_busy || _records.Count >= 100000) return;
        string[] v = Enumerable.Range(0, _editors.Count).Select(GetEditor).ToArray();
        try
        {
            if (string.IsNullOrWhiteSpace(v[0]) ||
                v.Any(x => x.Length > 65536 || x.Any(c => char.IsControl(c) && c is not '\r' and not '\n' and not '\t')) ||
                (_format == VaultImportFormat.SteganosUi && (v[1].Length > 512 || v[1].Any(char.IsControl))))
            { _status.Text = T("InvalidRecord"); return; }
            var record = _format == VaultImportFormat.SteganosUi
                ? new AssistedImportRecord { Title = v[0], Group = v[1], UserName = v[2], Password = v[3], Notes = v[4], Url = v[5], AlternateUrl = v[6] }
                : new AssistedImportRecord { Title = v[0], UserName = v[1], Password = v[2], Notes = v[3] };
            _records.Add(record); _staged.Items.Add(record.Title);
            for (int i = 0; i < _editors.Count; i++) SetEditor(i, "");
            _selectedSource = null; SetFields([]); _status.Text = T("Next");
        }
        finally { Array.Clear(v); }
    }

    private void Finish()
    {
        if (_busy || _records.Count == 0) return;
        try
        {
            Result = KeePassImportProfiles.CreateAssistedPlan(_format, _records, _destination);
            DialogResult = true;
        }
        catch (InvalidDataException) { _status.Text = T("InvalidRecord"); }
    }

    private void Clear()
    {
        foreach (var record in _records) record.Dispose();
        _records.Clear(); _staged.Items.Clear();
        for (int i = 0; i < _editors.Count; i++) SetEditor(i, "");
        _selectedSource = null;
    }

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr handle, uint affinity);
}
