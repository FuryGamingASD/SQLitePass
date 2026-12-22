using System.Windows;
using System.Windows.Controls;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs;

internal sealed class AutoTypePickCharsDialog : Window
{
    public AutoTypePickCharsResult? Result { get; private set; }

    public AutoTypePickCharsDialog(AutoTypePickCharsRequest request)
    {
        string T(string key, params object[] args) => LocalizationManager.GetString(key, args);
        char[] source = request.Source.ToArray();
        bool[] selected = new bool[source.Length];
        Title = T("AutoTypePickCharsTitle"); Width = 620; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBg");
        WindowSecurityService.ApplyProtection(this, AppSettingsManager.Load().ProtectScreenCapture);

        var selectedLabel = new TextBlock { Text = T("AutoTypePickCharsSelected", 0), Margin = new Thickness(0, 8, 0, 8) };
        var characters = new WrapPanel();
        var accept = new Button { Content = T("AutoTypePickCharsAccept"), IsEnabled = request.Count is null, IsDefault = true, MinWidth = 100 };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true, MinWidth = 100 };
        void UpdateSelection()
        {
            int count = selected.Count(value => value);
            selectedLabel.Text = T("AutoTypePickCharsSelected", count);
            accept.IsEnabled = request.Count is null ? count > 0 : count == request.Count;
        }

        for (int index = 0; index < source.Length; index++)
        {
            int position = index;
            var button = new Button { Width = 36, Height = 36, Margin = new Thickness(2),
                Content = request.Hide ? "●" : source[index].ToString() };
            button.Click += (_, _) => { selected[position] = !selected[position]; button.IsDefault = selected[position]; UpdateSelection(); };
            characters.Children.Add(button);
        }
        accept.Click += (_, _) =>
        {
            Result = AutoTypePickCharsResult.FromText(string.Concat(source.Where((_, index) => selected[index])));
            DialogResult = true;
        };
        cancel.Click += (_, _) => DialogResult = false;
        Content = new StackPanel { Margin = new Thickness(18), Children =
        {
            new TextBlock { Text = $"{request.EntryTitle} — {request.FieldName}", FontWeight = FontWeights.Bold },
            new TextBlock { Text = T("AutoTypePickCharsPrompt", request.FieldName, request.Count?.ToString() ?? T("AutoTypePickCharsAny")), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) },
            selectedLabel, characters,
            new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, accept } }
        }};
        Closed += (_, _) => Array.Clear(source, 0, source.Length);
    }
}
