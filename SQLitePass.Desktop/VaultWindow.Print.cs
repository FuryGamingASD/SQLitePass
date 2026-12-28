using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SQLitePass.Core.Models;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Desktop;

public sealed partial class VaultWindow
{
    private async void PrintReport_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (_machinePolicy.DisableExport || _session is not { } session) return;
        var selectedIds = _batchSelection.Select(item => item.Key).ToHashSet();
        VaultPrintOptions? options = await ShowPrintOptionsAsync(SelectedFolder?.Id, selectedIds);
        if (options is null) return;
        StatusText.Text = Text("VaultVerifying");
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto, includeDetails: true, cancellationToken: token);
        try
        {
            var labels = new Dictionary<VaultPrintFields, string>
            {
                [VaultPrintFields.Group] = Text("PrintFieldGroup"), [VaultPrintFields.Title] = Text("ColTitle"),
                [VaultPrintFields.UserName] = Text("ColUserName"), [VaultPrintFields.Password] = Text("ColPassword"),
                [VaultPrintFields.Url] = Text("ColUrl"), [VaultPrintFields.Notes] = Text("ColNotes"),
                [VaultPrintFields.Tags] = Text("PrintFieldTags"), [VaultPrintFields.UpdatedAt] = Text("ColUpdatedAt")
            };
            using var report = await Task.Run(() => VaultPrintReportService.Render(snapshot, options, labels, cancellationToken: token), token);
            await ShowPrintPreviewAsync(report, token);
            if (ReferenceEquals(_session, session)) StatusText.Text = Text("PrintReportCompleted");
        }
        finally
        {
            foreach (var entry in snapshot.Entries) entry.ClearSecrets();
            snapshot.Entries.Clear(); snapshot.Groups.Clear();
        }
    }, canCancel: true);

    private async void ExportReport_Click(object? sender, RoutedEventArgs e) => await RunOperationAsync(async token =>
    {
        if (_machinePolicy.DisableExport || _session is not { } session) return;
        var options = await ShowPrintOptionsAsync(SelectedFolder?.Id, _batchSelection.Select(item => item.Key).ToHashSet());
        if (options is null) return;
        string? destination = await PickReportPathAsync();
        if (destination == null) return;
        var snapshot = await session.Storage.LoadSnapshotAsync(session.Crypto, includeDetails: true, cancellationToken: token);
        try
        {
            var labels = new Dictionary<VaultPrintFields, string>
            {
                [VaultPrintFields.Group] = Text("PrintFieldGroup"), [VaultPrintFields.Title] = Text("ColTitle"), [VaultPrintFields.UserName] = Text("ColUserName"),
                [VaultPrintFields.Password] = Text("ColPassword"), [VaultPrintFields.Url] = Text("ColUrl"), [VaultPrintFields.Notes] = Text("ColNotes"),
                [VaultPrintFields.Tags] = Text("PrintFieldTags"), [VaultPrintFields.UpdatedAt] = Text("ColUpdatedAt")
            };
            using var report = await Task.Run(() => VaultPrintReportService.Render(snapshot, options, labels, cancellationToken: token), token);
            await VaultPrintReportService.WriteFileAsync(destination, report, Path.GetExtension(destination).Equals(".html", StringComparison.OrdinalIgnoreCase), token);
            if (ReferenceEquals(_session, session)) StatusText.Text = Text("PrintReportExportCompleted", Path.GetFileName(destination));
        }
        finally { foreach (var entry in snapshot.Entries) entry.ClearSecrets(); snapshot.Entries.Clear(); snapshot.Groups.Clear(); }
    }, canCancel: true);

    private async Task<string?> PickReportPathAsync()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Text("PrintReportExportTitle"), SuggestedFileName = "SQLitePass_Report.txt", DefaultExtension = "txt",
            FileTypeChoices = [new FilePickerFileType("Text") { Patterns = ["*.txt"] }, new FilePickerFileType("HTML") { Patterns = ["*.html"] }]
        });
        return file == null ? null : RequireLocalFile(file);
    }

    private async Task<VaultPrintOptions?> ShowPrintOptionsAsync(Guid? groupId, IReadOnlySet<Guid> entryIds)
    {
        var scope = new ComboBox { SelectedIndex = 0 };
        scope.Items.Add(new PrintChoice(VaultPrintScope.Database, Text("PrintReportDatabase")));
        if (groupId.HasValue) scope.Items.Add(new PrintChoice(VaultPrintScope.CurrentGroup, Text("PrintReportCurrentGroup")));
        if (entryIds.Count > 0) scope.Items.Add(new PrintChoice(VaultPrintScope.SelectedEntries, Text("PrintReportSelectedEntries", entryIds.Count)));
        var mode = new ComboBox { SelectedIndex = 0 };
        mode.Items.Add(new PrintChoice(VaultPrintMode.Table, Text("PrintReportTable")));
        mode.Items.Add(new PrintChoice(VaultPrintMode.Detailed, Text("PrintReportDetailed")));
        var password = new CheckBox { Content = Text("ColPassword") };
        var passwordWarning = new TextBlock { Text = Text("PrintReportPasswordWarning"), IsVisible = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        password.IsCheckedChanged += (_, _) => passwordWarning.IsVisible = password.IsChecked == true;
        var fields = new (VaultPrintFields Field, CheckBox CheckBox)[]
        {
            (VaultPrintFields.Group, new CheckBox { Content = Text("PrintFieldGroup"), IsChecked = true }),
            (VaultPrintFields.Title, new CheckBox { Content = Text("ColTitle"), IsChecked = true }),
            (VaultPrintFields.UserName, new CheckBox { Content = Text("ColUserName"), IsChecked = true }),
            (VaultPrintFields.Password, password), (VaultPrintFields.Url, new CheckBox { Content = Text("ColUrl"), IsChecked = true }),
            (VaultPrintFields.Notes, new CheckBox { Content = Text("ColNotes") }), (VaultPrintFields.Tags, new CheckBox { Content = Text("PrintFieldTags") }),
            (VaultPrintFields.UpdatedAt, new CheckBox { Content = Text("ColUpdatedAt") })
        };
        var content = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 8 };
        content.Children.Add(new TextBlock { Text = Text("PrintReportSummary"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = Text("PrintReportWarning"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = Text("PrintReportScope"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(scope);
        content.Children.Add(new TextBlock { Text = Text("PrintReportMode"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(mode);
        content.Children.Add(new TextBlock { Text = Text("PrintReportFields"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        var fieldPanel = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        foreach (var field in fields) { field.CheckBox.Margin = new Avalonia.Thickness(0, 0, 14, 6); fieldPanel.Children.Add(field.CheckBox); }
        content.Children.Add(fieldPanel); content.Children.Add(passwordWarning);
        var dialog = new Window { Title = Text("PrintReportTitle"), Width = 560, SizeToContent = SizeToContent.Height,
            CanResize = true, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var accept = new Button { Content = Text("Continue"), IsDefault = true };
        var cancel = new Button { Content = Text("Cancel"), IsCancel = true };
        var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
        buttons.Children.Add(cancel); buttons.Children.Add(accept); content.Children.Add(buttons); dialog.Content = content;
        VaultPrintOptions? result = null;
        cancel.Click += (_, _) => dialog.Close();
        accept.Click += async (_, _) =>
        {
            VaultPrintFields selected = fields.Where(item => item.CheckBox.IsChecked == true).Aggregate(VaultPrintFields.None, (current, item) => current | item.Field);
            if (selected == VaultPrintFields.None) return;
            if (scope.SelectedItem is not PrintChoice selectedScope || mode.SelectedItem is not PrintChoice selectedMode) return;
            if (password.IsChecked == true && !await ConfirmAsync(Text("PrintReportTitle"), Text("PrintReportPasswordWarning"))) return;
            result = new VaultPrintOptions((VaultPrintMode)selectedMode.Value, selected, (VaultPrintScope)selectedScope.Value,
                groupId, true, entryIds, AllowPlaintextPassword: password.IsChecked == true);
            dialog.Close();
        };
        await ShowOwnedAsync(dialog);
        return result;
    }

    private async Task ShowPrintPreviewAsync(VaultPrintDocument report, CancellationToken token)
    {
        var preview = new TextBox { Text = report.Text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
            FontFamily = "Consolas", FontSize = 12, MinHeight = 400 };
        var dialog = new Window { Title = Text("PrintReportPreviewTitle"), Width = 900, Height = 720, MinWidth = 650, MinHeight = 500,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var print = new Button { Content = Text("PrintReportPrint"), IsDefault = true };
        var cancel = new Button { Content = Text("Cancel"), IsCancel = true };
        var content = new DockPanel { Margin = new Avalonia.Thickness(14), LastChildFill = true };
        var header = new StackPanel { Spacing = 8 }; header.Children.Add(new TextBlock { Text = Text("PrintReportPreviewSummary", report.EntryCount, report.GroupCount), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Margin = new Avalonia.Thickness(0, 10, 0, 0) };
        buttons.Children.Add(cancel); buttons.Children.Add(print); header.Children.Add(buttons); DockPanel.SetDock(header, Dock.Top); content.Children.Add(header); content.Children.Add(preview); dialog.Content = content;
        using var printing = CancellationTokenSource.CreateLinkedTokenSource(token);
        cancel.Click += (_, _) => dialog.Close();
        print.Click += async (_, _) =>
        {
            if (!print.IsEnabled) return;
            print.IsEnabled = false;
            try { await PrintReportLauncher.PrintAsync(report.Text, Text("PrintReportTitle"), printing.Token); dialog.Close(); }
            catch (OperationCanceledException) when (printing.IsCancellationRequested) { }
            catch (Exception exception) { StatusText.Text = exception.Message; }
            finally { print.IsEnabled = true; }
        };
        try { await ShowOwnedAsync(dialog); }
        finally { printing.Cancel(); preview.Text = string.Empty; }
    }

    private sealed record PrintChoice(object Value, string Label)
    {
        public override string ToString() => Label;
    }
}
