using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

internal sealed class GenericCsvDialog : Window
{
    private readonly ComboBox _encoding = new() { Name = "GenericCsvEncoding", ItemsSource = new[] { "UTF-8", "UTF-16 LE", "UTF-16 BE", "Windows-1252" }, SelectedIndex = 0 };
    private readonly TextBox _separator = new() { Name = "GenericCsvSeparator", Text = "," };
    private readonly TextBox _qualifier = new() { Text = "\"" };
    private readonly TextBox _groupSeparator = new() { Text = "/" };
    private readonly CheckBox _header = new() { IsChecked = true };
    private readonly CheckBox _escapes = new();
    private readonly CheckBox _reveal = new() { Name = "GenericCsvReveal" };
    private readonly StackPanel _mapping = new() { Spacing = 8 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _finish = new() { Name = "GenericCsvFinish", IsEnabled = false };
    private readonly List<(ComboBox Field, TextBox Custom, TextBlock Sample)> _rows = [];
    private GenericCsvOptions? _previewOptions;
    private GenericCsvPreview? _preview;

    public GenericCsvDialog(string path, Func<string, string> text, GenericCsvProfile profile = GenericCsvProfile.None)
    {
        bool onePasswordPro = profile == GenericCsvProfile.OnePasswordProTsv;
        Title = text(onePasswordPro ? "OnePasswordProTitle" : "GenericCsvTitle"); Width = 700; Height = 680;
        MinWidth = 500; MinHeight = 400; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var lifetime = new CancellationTokenSource();
        CancellationToken token = lifetime.Token;
        var fields = new StackPanel { Spacing = 10 };
        fields.Children.Add(new TextBlock { Text = text(onePasswordPro ? "OnePasswordProTitle" : "GenericCsvTitle"), FontSize = 18, FontWeight = FontWeight.SemiBold });
        fields.Children.Add(new TextBlock { Text = text(onePasswordPro ? "OnePasswordProNote" : "GenericCsvNote"), TextWrapping = TextWrapping.Wrap });
        void AddField(string key, Control control)
        {
            fields.Children.Add(new TextBlock { Text = text(key) });
            fields.Children.Add(control);
        }
        AddField("GenericCsvEncoding", _encoding);
        AddField("GenericCsvSeparator", _separator);
        AddField("GenericCsvQualifier", _qualifier);
        AddField("GenericCsvGroupSeparator", _groupSeparator);
        _header.Content = text("GenericCsvHeader"); _escapes.Content = text("GenericCsvEscapes"); _reveal.Content = text("GenericCsvReveal");
        fields.Children.Add(_header); fields.Children.Add(_escapes); fields.Children.Add(_reveal);
        var preview = new Button { Name = "GenericCsvPreview", Content = text("GenericCsvPreview"), IsEnabled = false };
        fields.Children.Add(preview); fields.Children.Add(_status); fields.Children.Add(_mapping);
        string[] fieldNames = ["GenericCsvIgnore", "ColTitle", "ColUserName", "ColPassword", "GenericCsvUrl", "ColNotes", "GenericCsvGroup", "GenericCsvCustom"];

        GenericCsvOptions Options() => ImportExportService.CreateGenericCsvOptions(_encoding.SelectedIndex, _separator.Text,
            _qualifier.Text, _escapes.IsChecked == true, _header.IsChecked == true, _groupSeparator.Text);

        void UpdateSamples()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                string value = _preview?.Sample.ElementAtOrDefault(i) ?? string.Empty;
                _rows[i].Sample.Text = _reveal.IsChecked == true ? (value.Length > 200 ? value[..200] + "…" : value) : "••••••";
            }
        }
        _reveal.IsCheckedChanged += (_, _) => UpdateSamples();
        Deactivated += (_, _) => _reveal.IsChecked = false;
        Opened += async (_, _) =>
        {
            try
            {
                GenericCsvOptions suggestion = await ImportExportService.SuggestGenericCsvOptionsAsync(path, token);
                if (token.IsCancellationRequested) return;
                GenericCsvOptions options = ImportExportService.ApplyGenericCsvProfile(suggestion, profile);
                _encoding.SelectedIndex = (int)options.Encoding;
                _separator.Text = options.Separator == '\t' ? "\\t" : options.Separator.ToString();
                _qualifier.Text = options.Qualifier?.ToString() ?? string.Empty;
                _escapes.IsChecked = options.BackslashEscapes;
                _header.IsChecked = options.HasHeader;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (!token.IsCancellationRequested) _status.Text = error.Message; }
            finally { if (!token.IsCancellationRequested) preview.IsEnabled = true; }
        };
        preview.Click += async (_, _) =>
        {
            preview.IsEnabled = false; _finish.IsEnabled = false;
            try
            {
                GenericCsvOptions options = Options();
                GenericCsvPreview data = await ImportExportService.PreviewGenericCsvAsync(path, options, token);
                if (!IsVisible) return;
                _rows.Clear(); _mapping.Children.Clear(); _preview = data; _previewOptions = options;
                _status.Text = $"{text("GenericCsvRecords")}: {data.RecordCount:N0}";
                var used = new HashSet<GenericCsvField>();
                for (int i = 0; i < data.Columns.Count; i++)
                {
                    string name = data.Columns[i];
                    GenericCsvField guess = options.HasHeader ? ImportExportService.GuessGenericCsvField(name) : GenericCsvField.Ignore;
                    if (guess != GenericCsvField.Ignore && !used.Add(guess)) guess = GenericCsvField.Ignore;
                    var field = new ComboBox { ItemsSource = fieldNames.Select(text).ToArray(), SelectedIndex = (int)guess, MinWidth = 140 };
                    var custom = new TextBox { Text = name.Length <= 256 ? name : string.Empty, IsEnabled = guess == GenericCsvField.Custom };
                    field.SelectionChanged += (_, _) => custom.IsEnabled = field.SelectedIndex == (int)GenericCsvField.Custom;
                    var sample = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
                    _rows.Add((field, custom, sample));
                    var row = new StackPanel { Spacing = 4 };
                    row.Children.Add(new TextBlock { Text = $"{i + 1}. {(name.Length > 100 ? name[..100] : name)}", FontWeight = FontWeight.SemiBold });
                    row.Children.Add(field); row.Children.Add(custom); row.Children.Add(sample);
                    _mapping.Children.Add(row);
                }
                UpdateSamples(); _finish.IsEnabled = data.RecordCount > 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (!token.IsCancellationRequested) _status.Text = error.Message; _previewOptions = null; }
            finally { if (!token.IsCancellationRequested) preview.IsEnabled = true; }
        };
        _finish.Content = text("GenericCsvFinish");
        _finish.Click += (_, _) =>
        {
            try
            {
                GenericCsvOptions options = Options();
                if (_previewOptions != options) { _status.Text = text("GenericCsvRefresh"); _finish.IsEnabled = false; return; }
                var columns = _rows.Select(row => new GenericCsvColumn((GenericCsvField)row.Field.SelectedIndex, row.Custom.Text)).ToArray();
                if (!columns.Any(column => column.Field == GenericCsvField.Title)) { _status.Text = text("GenericCsvTitleRequired"); return; }
                ImportExportService.ValidateGenericCsvColumns(columns, _preview!.Columns.Count);
                Close(new GenericCsvSelection(options, columns, _preview!.Fingerprint));
            }
            catch (Exception error) { _status.Text = error.Message; }
        };
        var cancel = new Button { Content = text("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel); buttons.Children.Add(_finish);
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(20) };
        layout.Children.Add(new ScrollViewer { Content = fields }); Grid.SetRow(buttons, 1); layout.Children.Add(buttons);
        Content = layout;
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); _preview = null; _rows.Clear(); _mapping.Children.Clear(); };
    }
}
