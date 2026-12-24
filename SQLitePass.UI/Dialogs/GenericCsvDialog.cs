using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class GenericCsvDialog : Window
{
    public GenericCsvSelection? Result { get; private set; }

    public GenericCsvDialog(string path, GenericCsvProfile profile = GenericCsvProfile.None)
    {
        string Text(string key) => LocalizationManager.GetString(key);
        bool onePasswordPro = profile == GenericCsvProfile.OnePasswordProTsv;
        Title = Text(onePasswordPro ? "OnePasswordProTitle" : "GenericCsvTitle"); Width = 700; Height = 680; MinWidth = 500; MinHeight = 400;
        var lifetime = new CancellationTokenSource();
        CancellationToken token = lifetime.Token;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        var fields = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        void Label(string key)
        {
            var label = new TextBlock { Text = Text(key), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary"); fields.Children.Add(label);
        }
        Label(onePasswordPro ? "OnePasswordProTitle" : "GenericCsvTitle");
        Label(onePasswordPro ? "OnePasswordProNote" : "GenericCsvNote");
        var encoding = new ComboBox { ItemsSource = new[] { "UTF-8", "UTF-16 LE", "UTF-16 BE", "Windows-1252" }, SelectedIndex = 0 };
        var separator = new TextBox { Text = "," }; var qualifier = new TextBox { Text = "\"" }; var groupSeparator = new TextBox { Text = "/" };
        Label("GenericCsvEncoding"); fields.Children.Add(encoding);
        Label("GenericCsvSeparator"); fields.Children.Add(separator);
        Label("GenericCsvQualifier"); fields.Children.Add(qualifier);
        Label("GenericCsvGroupSeparator"); fields.Children.Add(groupSeparator);
        var header = new CheckBox { Content = Text("GenericCsvHeader"), IsChecked = true };
        var escapes = new CheckBox { Content = Text("GenericCsvEscapes") };
        var reveal = new CheckBox { Content = Text("GenericCsvReveal") };
        fields.Children.Add(header); fields.Children.Add(escapes); fields.Children.Add(reveal);
        var previewButton = new Button { Content = Text("GenericCsvPreview"), IsEnabled = false, Margin = new Thickness(0, 10, 0, 8) };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap }; status.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        var mapping = new StackPanel();
        fields.Children.Add(previewButton); fields.Children.Add(status); fields.Children.Add(mapping);
        var finish = new Button { Content = Text("GenericCsvFinish"), IsEnabled = false, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = Text("Cancel"), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(cancel); buttons.Children.Add(finish);
        var layout = new DockPanel { Margin = new Thickness(20) };
        DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = layout;

        string[] fieldNames = ["GenericCsvIgnore", "ColTitle", "ColUserName", "ColPassword", "GenericCsvUrl", "ColNotes", "GenericCsvGroup", "GenericCsvCustom"];
        var rows = new List<(ComboBox Field, TextBox Custom, TextBlock Sample)>();
        GenericCsvOptions? previewOptions = null;
        GenericCsvPreview? preview = null;
        GenericCsvOptions Options() => ImportExportService.CreateGenericCsvOptions(encoding.SelectedIndex, separator.Text, qualifier.Text,
            escapes.IsChecked == true, header.IsChecked == true, groupSeparator.Text);
        void UpdateSamples()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                string value = preview?.Sample.ElementAtOrDefault(i) ?? string.Empty;
                rows[i].Sample.Text = reveal.IsChecked == true ? (value.Length > 200 ? value[..200] + "…" : value) : "••••••";
            }
        }
        reveal.Checked += (_, _) => UpdateSamples(); reveal.Unchecked += (_, _) => UpdateSamples();
        Deactivated += (_, _) => reveal.IsChecked = false;
        Loaded += async (_, _) =>
        {
            try
            {
                GenericCsvOptions suggestion = await ImportExportService.SuggestGenericCsvOptionsAsync(path, token);
                if (token.IsCancellationRequested) return;
                GenericCsvOptions options = ImportExportService.ApplyGenericCsvProfile(suggestion, profile);
                encoding.SelectedIndex = (int)options.Encoding;
                separator.Text = options.Separator == '\t' ? "\\t" : options.Separator.ToString();
                qualifier.Text = options.Qualifier?.ToString() ?? string.Empty;
                escapes.IsChecked = options.BackslashEscapes;
                header.IsChecked = options.HasHeader;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (!token.IsCancellationRequested) status.Text = error.Message; }
            finally { if (!token.IsCancellationRequested) previewButton.IsEnabled = true; }
        };
        previewButton.Click += async (_, _) =>
        {
            previewButton.IsEnabled = false; finish.IsEnabled = false;
            try
            {
                GenericCsvOptions options = Options();
                GenericCsvPreview data = await ImportExportService.PreviewGenericCsvAsync(path, options, token);
                if (!IsLoaded) return;
                rows.Clear(); mapping.Children.Clear(); preview = data; previewOptions = options;
                status.Text = $"{Text("GenericCsvRecords")}: {data.RecordCount:N0}";
                var used = new HashSet<GenericCsvField>();
                for (int i = 0; i < data.Columns.Count; i++)
                {
                    string name = data.Columns[i];
                    GenericCsvField guess = options.HasHeader ? ImportExportService.GuessGenericCsvField(name) : GenericCsvField.Ignore;
                    if (guess != GenericCsvField.Ignore && !used.Add(guess)) guess = GenericCsvField.Ignore;
                    var field = new ComboBox { ItemsSource = fieldNames.Select(Text).ToArray(), SelectedIndex = (int)guess };
                    var custom = new TextBox { Text = name.Length <= 256 ? name : string.Empty, IsEnabled = guess == GenericCsvField.Custom };
                    field.SelectionChanged += (_, _) => custom.IsEnabled = field.SelectedIndex == (int)GenericCsvField.Custom;
                    var sample = new TextBlock { TextWrapping = TextWrapping.Wrap };
                    sample.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                    rows.Add((field, custom, sample));
                    var row = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                    var title = new TextBlock { Text = $"{i + 1}. {(name.Length > 100 ? name[..100] : name)}", FontWeight = FontWeights.SemiBold };
                    title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                    row.Children.Add(title); row.Children.Add(field); row.Children.Add(custom); row.Children.Add(sample); mapping.Children.Add(row);
                }
                UpdateSamples(); finish.IsEnabled = data.RecordCount > 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (!token.IsCancellationRequested) status.Text = error.Message; previewOptions = null; }
            finally { if (!token.IsCancellationRequested) previewButton.IsEnabled = true; }
        };
        finish.Click += (_, _) =>
        {
            try
            {
                GenericCsvOptions options = Options();
                if (previewOptions != options) { status.Text = Text("GenericCsvRefresh"); finish.IsEnabled = false; return; }
                var columns = rows.Select(row => new GenericCsvColumn((GenericCsvField)row.Field.SelectedIndex, row.Custom.Text)).ToArray();
                if (!columns.Any(column => column.Field == GenericCsvField.Title)) { status.Text = Text("GenericCsvTitleRequired"); return; }
                ImportExportService.ValidateGenericCsvColumns(columns, preview!.Columns.Count);
                Result = new GenericCsvSelection(options, columns, preview!.Fingerprint); DialogResult = true;
            }
            catch (Exception error) { status.Text = error.Message; }
        };
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); preview = null; rows.Clear(); mapping.Children.Clear(); };
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);
    }
}
