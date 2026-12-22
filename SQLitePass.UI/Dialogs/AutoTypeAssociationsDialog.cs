using System.IO;
using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class AutoTypeAssociationsDialog : Window
{
    private sealed record Row(TextBox Window, TextBox Sequence, StackPanel Panel);
    private readonly List<Row> _rows = [];
    private readonly StackPanel _list = new();
    private readonly Action<IReadOnlyList<AutoTypeWindowAssociation>>? _validateSequences;
    public List<AutoTypeWindowAssociation>? Result { get; private set; }

    public AutoTypeAssociationsDialog(IReadOnlyList<AutoTypeWindowAssociation> source,
        Action<IReadOnlyList<AutoTypeWindowAssociation>>? validateSequences = null)
    {
        _validateSequences = validateSequences;
        string T(string key) => LocalizationManager.GetString(key);
        Title = T("AutoTypeAssociations"); Width = 560; Height = 620; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var hint = new TextBlock { Text = T("AutoTypeAssociationHint"), TextWrapping = TextWrapping.Wrap };
        var error = new TextBlock { Text = T("AutoTypeAssociationInvalid"), Visibility = Visibility.Collapsed };
        var add = new Button { Content = T("AutoTypeAddAssociation") };
        var apply = new Button { Content = T("Ok"), IsDefault = true };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true };
        var body = new StackPanel { Margin = new Thickness(14) };
        body.Children.Add(hint); body.Children.Add(_list); body.Children.Add(add); body.Children.Add(error);
        void Rebuild()
        {
            _list.Children.Clear();
            foreach (var row in _rows) _list.Children.Add(row.Panel);
            add.IsEnabled = _rows.Count < AutoTypeWindowMatcher.MaximumAssociations;
        }
        void Add(string window, string sequence)
        {
            if (_rows.Count >= AutoTypeWindowMatcher.MaximumAssociations) return;
            var filter = new TextBox { Text = window, MaxLength = 1024, IsUndoEnabled = false };
            var keys = new TextBox { Text = sequence, MaxLength = 4096, IsUndoEnabled = false };
            var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 8) };
            panel.Children.Add(new TextBlock { Text = T("AutoTypeWindowPattern") }); panel.Children.Add(filter);
            panel.Children.Add(new TextBlock { Text = T("AutoTypeSequence") }); panel.Children.Add(keys);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var row = new Row(filter, keys, panel);
            var up = new Button { Content = T("AutoTypeMoveUp") };
            var down = new Button { Content = T("AutoTypeMoveDown") };
            var remove = new Button { Content = T("Delete") };
            up.Click += (_, _) => { int i = _rows.IndexOf(row); if (i > 0) { (_rows[i - 1], _rows[i]) = (_rows[i], _rows[i - 1]); Rebuild(); } };
            down.Click += (_, _) => { int i = _rows.IndexOf(row); if (i >= 0 && i + 1 < _rows.Count) { (_rows[i + 1], _rows[i]) = (_rows[i], _rows[i + 1]); Rebuild(); } };
            remove.Click += (_, _) => { _rows.Remove(row); filter.Clear(); keys.Clear(); Rebuild(); };
            actions.Children.Add(up); actions.Children.Add(down); actions.Children.Add(remove); panel.Children.Add(actions);
            _rows.Add(row); Rebuild();
        }
        foreach (var item in source) Add(item.Window, item.Sequence);
        add.Click += (_, _) => Add("", "");
        cancel.Click += (_, _) => Close();
        apply.Click += (_, _) =>
        {
            var values = _rows.Select(row => new AutoTypeWindowAssociation { Window = row.Window.Text ?? "", Sequence = row.Sequence.Text ?? "" }).ToList();
            try { new AutoTypeWindowMatcher().Validate(values); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
            { error.Visibility = Visibility.Visible; return; }
            try { _validateSequences?.Invoke(values); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException)
            { error.Visibility = Visibility.Visible; return; }
            Result = values;
            DialogResult = true;
        };
        Closed += (_, _) => { foreach (var row in _rows) { row.Window.Clear(); row.Sequence.Clear(); } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(10) };
        buttons.Children.Add(cancel); buttons.Children.Add(apply);
        var layout = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer { Content = body }); Content = layout;
    }
}
