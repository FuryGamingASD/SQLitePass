using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class UrlOverrideConfirmationDialog : Window
{
    internal TextBox PreviewTextBox { get; }
    internal Button OpenButton { get; }
    internal Button CancelButton { get; }

    internal UrlOverrideConfirmationDialog(Uri destination, bool protectScreenCapture)
    {
        Title = LocalizationManager.GetString("LblOverrideUrl");
        Width = 560;
        MinWidth = 460;
        MaxHeight = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");

        var panel = new StackPanel { Margin = new Thickness(22) };
        var message = new TextBlock
        {
            Text = LocalizationManager.GetString("UrlOverrideConfirm", destination.GetLeftPart(UriPartial.Authority)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        };
        AutomationProperties.SetName(message, message.Text);
        panel.Children.Add(message);

        var previewLabel = new TextBlock
        {
            Text = LocalizationManager.GetString("LblOverrideUrl"),
            Margin = new Thickness(0, 0, 0, 5)
        };
        panel.Children.Add(previewLabel);

        PreviewTextBox = new TextBox
        {
            Text = destination.AbsoluteUri,
            IsReadOnly = true,
            IsUndoEnabled = false,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 120
        };
        AutomationProperties.SetName(PreviewTextBox, LocalizationManager.GetString("LblOverrideUrl"));
        panel.Children.Add(PreviewTextBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0)
        };
        CancelButton = new Button { IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 0, 10, 0) };
        CancelButton.SetResourceReference(ContentControl.ContentProperty, "Cancel");
        OpenButton = new Button { IsDefault = true, MinWidth = 90 };
        OpenButton.SetResourceReference(ContentControl.ContentProperty, "TbOpenUrl");
        CancelButton.Click += (_, _) => DialogResult = false;
        OpenButton.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(CancelButton);
        buttons.Children.Add(OpenButton);
        panel.Children.Add(buttons);
        Content = panel;

        Closed += (_, _) => PreviewTextBox.Clear();
        WindowSecurityService.ApplyProtection(this, protectScreenCapture);
    }
}
