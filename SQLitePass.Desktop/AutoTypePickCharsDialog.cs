using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

internal sealed class AutoTypePickCharsDialog : Window
{
    public AutoTypePickCharsResult? Result { get; private set; }

    public AutoTypePickCharsDialog(AutoTypePickCharsRequest request, Func<string, string> t)
    {
        string T(string key) => t(key);
        char[] source = request.Source.ToArray();
        bool[] selected = new bool[source.Length];
        Title = T("AutoTypePickCharsTitle"); Width = 620; MinWidth = 420; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        string required = request.Count?.ToString() ?? T("AutoTypePickCharsAny");
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Text =
            string.Format(T("AutoTypePickCharsPrompt"), request.FieldName, required) };
        var selectedLabel = new TextBlock { Text = string.Format(T("AutoTypePickCharsSelected"), 0) };
        var characters = new WrapPanel { Orientation = Orientation.Horizontal };
        var accept = new Button { Content = T("AutoTypePickCharsAccept"), IsEnabled = request.Count is null, IsDefault = true };
        var cancel = new Button { Content = T("Cancel"), IsCancel = true };

        void UpdateSelection()
        {
            int count = selected.Count(value => value);
            selectedLabel.Text = string.Format(T("AutoTypePickCharsSelected"), count);
            accept.IsEnabled = request.Count is null ? count > 0 : count == request.Count;
        }

        for (int index = 0; index < source.Length; index++)
        {
            int position = index;
            var button = new Button { Width = 36, Height = 36, Margin = new Thickness(2),
                Content = request.Hide ? "●" : source[index].ToString() };
            button.Click += (_, _) =>
            {
                selected[position] = !selected[position];
                if (selected[position]) button.Classes.Add("accent"); else button.Classes.Remove("accent");
                UpdateSelection();
            };
            characters.Children.Add(button);
        }

        accept.Click += (_, _) =>
        {
            string value = string.Concat(source.Where((_, index) => selected[index]));
            Result = AutoTypePickCharsResult.FromText(value);
            Close(true);
        };
        cancel.Click += (_, _) => Close(false);
        var content = new StackPanel { Margin = new Thickness(18), Spacing = 10, Children =
        {
            new TextBlock { Text = $"{request.EntryTitle} — {request.FieldName}", FontWeight = Avalonia.Media.FontWeight.Bold },
            summary, selectedLabel, characters,
            new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
                Children = { cancel, accept } }
        }};
        Content = content;
        Closed += (_, _) => Array.Clear(source, 0, source.Length);
    }
}
