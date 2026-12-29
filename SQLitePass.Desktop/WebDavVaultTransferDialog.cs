using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using SQLitePass.UI.Services;

namespace SQLitePass.Desktop;

internal sealed class WebDavVaultTransferDialog : Window
{
    private readonly Func<string, string> _text;
    private readonly TextBox _resourceUrl;
    private readonly TextBox _username;
    private readonly TextBox _password;
    private readonly TextBlock _validation;

    public WebDavTransferRequest? Request { get; private set; }
    public WebDavTransferRequest? TakeRequest()
    {
        WebDavTransferRequest? request = Request;
        Request = null;
        return request;
    }

    public WebDavVaultTransferDialog(Func<string, string> text, bool allowUpload = true)
    {
        _text = text;
        Title = text("WebDavTransferTitle");
        Width = 560;
        SizeToContent = SizeToContent.Height;
        MinWidth = 480;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var introduction = new TextBlock
        {
            Text = text("WebDavTransferIntro"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("WorkspaceMuted")
        };
        _resourceUrl = new TextBox { Name = "WebDavResourceUrl", PlaceholderText = "https://server.example/dav/vault.kpd", MinHeight = 36 };
        _username = new TextBox { Name = "WebDavUsername", MinHeight = 36 };
        _password = new TextBox { Name = "WebDavPassword", PasswordChar = '●', IsUndoEnabled = false, MinHeight = 36 };
        AutomationProperties.SetName(_resourceUrl, text("WebDavTransferUrl"));
        AutomationProperties.SetName(_username, text("WebDavTransferUsername"));
        AutomationProperties.SetName(_password, text("WebDavTransferPassword"));

        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("155,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
            RowSpacing = 8
        };
        AddField(fields, 0, text("WebDavTransferUrl"), _resourceUrl);
        AddField(fields, 1, text("WebDavTransferUsername"), _username);
        AddField(fields, 2, text("WebDavTransferPassword"), _password);

        _validation = new TextBlock
        {
            Name = "WebDavTransferValidation",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("WorkspaceDanger")
        };
        var upload = new Button { Name = "WebDavUploadCurrent", Content = text("WebDavTransferUpload"), MinHeight = 38 };
        var download = new Button { Name = "WebDavDownloadCopy", Content = text("WebDavTransferDownload"), MinHeight = 38 };
        var cancel = new Button { Content = text("WebDavTransferCancel"), IsCancel = true, MinWidth = 100, MinHeight = 38 };
        upload.Click += (_, _) => Accept(WebDavTransferAction.UploadCurrentVault);
        download.Click += (_, _) => Accept(WebDavTransferAction.DownloadRemoteCopy);
        cancel.Click += (_, _) => Close(false);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        if (allowUpload) actions.Children.Add(upload);
        actions.Children.Add(download);
        actions.Children.Add(cancel);
        var body = new StackPanel
        {
            Margin = new Avalonia.Thickness(18),
            Spacing = 14,
            Children = { new TextBlock { Text = text("WebDavTransferTitle"), FontSize = 21, FontWeight = FontWeight.SemiBold },
                introduction, fields, _validation, actions }
        };
        Content = body;
        Closed += (_, _) => _password.Clear();
        Opened += (_, _) => _resourceUrl.Focus();
    }

    private void Accept(WebDavTransferAction action)
    {
        string url = _resourceUrl.Text?.Trim() ?? string.Empty;
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            _validation.Text = _text("WebDavTransferInvalidUrl");
            _validation.IsVisible = true;
            return;
        }
        Request = new WebDavTransferRequest(url, _username.Text?.Trim() ?? string.Empty,
            _password.Text ?? string.Empty, action);
        _password.Clear();
        Close(true);
    }

    private static void AddField(Grid grid, int row, string labelText, Control editor)
    {
        var label = new TextBlock { Text = labelText, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        Grid.SetRow(label, row);
        grid.Children.Add(label);
        Grid.SetRow(editor, row);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);
    }

    private static IBrush Brush(string key) =>
        Avalonia.Application.Current?.Resources.TryGetResource(key, null, out object? value) == true && value is IBrush brush
            ? brush
            : Brushes.Gray;
}
