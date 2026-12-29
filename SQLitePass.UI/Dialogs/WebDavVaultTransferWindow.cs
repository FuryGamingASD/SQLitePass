using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class WebDavVaultTransferWindow : Window
{
    private readonly Func<string, string> _text;
    private readonly TextBox _resourceUrl = new() { Name = "WebDavResourceUrl" };
    private readonly TextBox _username = new() { Name = "WebDavUsername" };
    private readonly PasswordBox _password = new() { Name = "WebDavPassword" };
    private readonly TextBlock _validation = new() { Name = "WebDavTransferValidation" };

    public WebDavTransferRequest? Request { get; private set; }
    public WebDavTransferRequest? TakeRequest()
    {
        WebDavTransferRequest? request = Request;
        Request = null;
        return request;
    }

    public WebDavVaultTransferWindow(Func<string, string> text, bool allowUpload = true)
    {
        _text = text;
        Title = text("WebDavTransferTitle");
        Width = 560;
        SizeToContent = SizeToContent.Height;
        MinWidth = 480;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var introduction = new TextBlock
        {
            Text = text("WebDavTransferIntro"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = SystemColors.GrayTextBrush
        };
        _resourceUrl.MinHeight = 32;
        _resourceUrl.ToolTip = "https://server.example/dav/vault.kpd";
        _username.MinHeight = 32;
        _password.MinHeight = 32;
        AutomationProperties.SetName(_resourceUrl, text("WebDavTransferUrl"));
        AutomationProperties.SetName(_username, text("WebDavTransferUsername"));
        AutomationProperties.SetName(_password, text("WebDavTransferPassword"));

        var fields = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int row = 0; row < 3; row++) fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddField(fields, 0, text("WebDavTransferUrl"), _resourceUrl);
        AddField(fields, 1, text("WebDavTransferUsername"), _username);
        AddField(fields, 2, text("WebDavTransferPassword"), _password);

        _validation.Foreground = Brushes.Firebrick;
        _validation.TextWrapping = TextWrapping.Wrap;
        _validation.Visibility = Visibility.Collapsed;
        var upload = new Button { Name = "WebDavUploadCurrent", Content = text("WebDavTransferUpload"), MinHeight = 34, Padding = new Thickness(12, 4, 12, 4) };
        var download = new Button { Name = "WebDavDownloadCopy", Content = text("WebDavTransferDownload"), MinHeight = 34, Padding = new Thickness(12, 4, 12, 4) };
        var cancel = new Button { Content = text("WebDavTransferCancel"), IsCancel = true, MinWidth = 90, MinHeight = 34 };
        upload.Click += (_, _) => Accept(WebDavTransferAction.UploadCurrentVault);
        download.Click += (_, _) => Accept(WebDavTransferAction.DownloadRemoteCopy);
        cancel.Click += (_, _) => Close();
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 4, 0, 0)
        };
        if (allowUpload) actions.Children.Add(upload);
        actions.Children.Add(download);
        actions.Children.Add(cancel);
        foreach (Button button in actions.Children.OfType<Button>()) button.Margin = new Thickness(4, 0, 0, 0);

        var body = new StackPanel { Margin = new Thickness(18) };
        body.Children.Add(new TextBlock { Text = text("WebDavTransferTitle"), FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        body.Children.Add(introduction);
        body.Children.Add(fields);
        body.Children.Add(_validation);
        body.Children.Add(actions);
        Content = body;
        Closed += (_, _) => _password.Clear();
        Loaded += (_, _) => _resourceUrl.Focus();
    }

    private void Accept(WebDavTransferAction action)
    {
        if (!TryPrepareRequest(action)) return;
        DialogResult = true;
    }

    internal bool TryPrepareRequest(WebDavTransferAction action)
    {
        string url = _resourceUrl.Text.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            _validation.Text = _text("WebDavTransferInvalidUrl");
            _validation.Visibility = Visibility.Visible;
            return false;
        }
        Request = new WebDavTransferRequest(url, _username.Text.Trim(), _password.Password, action);
        _password.Clear();
        return true;
    }

    private static void AddField(Grid grid, int row, string labelText, Control editor)
    {
        var label = new TextBlock { Text = labelText, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 8, 5) };
        Grid.SetRow(label, row);
        grid.Children.Add(label);
        Grid.SetRow(editor, row);
        Grid.SetColumn(editor, 1);
        editor.Margin = new Thickness(0, 4, 0, 4);
        grid.Children.Add(editor);
    }
}
