using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;

namespace SQLitePass.Tests;

public sealed partial class AvaloniaVaultTests
{
    private static async Task WaitForPasswordPreviewsAsync(PasswordGeneratorDialog dialog, CancellationToken token)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            var previews = dialog.FindControl<ListBox>("PreviewPasswords")!;
            if (previews.ItemCount >= 2 &&
                !string.IsNullOrWhiteSpace(dialog.FindControl<TextBlock>("AverageQuality")!.Text)) return;
            await Task.Delay(20, token);
        }
        throw new TimeoutException("Password previews were not generated before the test deadline.");
    }

    [Fact]
    public async Task GeneratorDialogPreviewsMultiplePasswordsAndUsesTheSelectedCandidate()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            string copiedPassword = string.Empty;
            var dialog = new PasswordGeneratorDialog((key, _) => key,
                password =>
                {
                    copiedPassword = password;
                    return Task.FromResult("Copied");
                }, allowUse: true);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            await WaitForPasswordPreviewsAsync(dialog, timeout.Token);

            var previews = dialog.FindControl<ListBox>("PreviewPasswords")!;
            Assert.InRange(previews.ItemCount, 2, 50);
            Assert.False(string.IsNullOrWhiteSpace(dialog.FindControl<TextBlock>("AverageQuality")!.Text));
            Assert.False(string.IsNullOrWhiteSpace(dialog.FindControl<TextBlock>("QualityNote")!.Text));
            previews.SelectedIndex = Math.Min(2, previews.ItemCount - 1);
            string selected = Assert.IsType<string>(previews.SelectedItem);
            Assert.Equal(selected, dialog.FindControl<TextBlock>("Result")!.Text);

            dialog.FindControl<Button>("CopyPassword")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(selected, copiedPassword);
            dialog.FindControl<Button>("UsePassword")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await operation);
            Assert.Equal(selected, dialog.TakePassword());
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task GeneratorDialogCancelsSupersededPreviewWork()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var dialog = new PasswordGeneratorDialog((key, _) => key, null, allowUse: true);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);

            dialog.FindControl<CheckBox>("UsePattern")!.IsChecked = true;
            dialog.FindControl<TextBox>("PatternText")!.Text = "\\x";
            await WaitForPasswordPreviewsAsync(dialog, timeout.Token);

            var previews = dialog.FindControl<ListBox>("PreviewPasswords")!;
            Assert.Equal(50, previews.ItemCount);
            Assert.All(previews.Items.Cast<string>(), password => Assert.Equal("x", password));

            dialog.Close(false);
            Assert.False(await operation);
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task GeneratorDialogKeepsLongPatternPreviewWithoutEstimatingQuality()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var dialog = new PasswordGeneratorDialog((key, _) => key, null, allowUse: true);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<CheckBox>("UsePattern")!.IsChecked = true;
            dialog.FindControl<TextBox>("PatternText")!.Text = $"H{{{PasswordGenerator.MaximumQualityEstimateLength + 1}}}";

            await WaitForPasswordPreviewsAsync(dialog, timeout.Token);

            var preview = dialog.FindControl<ListBox>("PreviewPasswords")!;
            Assert.InRange(preview.ItemCount, 2, 50);
            Assert.Equal(PasswordGenerator.MaximumQualityEstimateLength + 1,
                dialog.FindControl<TextBlock>("Result")!.Text!.Length);
            Assert.False(dialog.FindControl<ProgressBar>("QualityBar")!.IsVisible);
            Assert.False(string.IsNullOrWhiteSpace(dialog.FindControl<TextBlock>("Quality")!.Text));
            Assert.False(string.IsNullOrWhiteSpace(dialog.FindControl<TextBlock>("AverageQuality")!.Text));

            dialog.Close(false);
            Assert.False(await operation);
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task GeneratorDialogOffersDerivedPreviousPasswordProfile()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var owner = new Window();
            owner.Show();
            var dialog = new PasswordGeneratorDialog((key, _) => key, null, allowUse: true, previousPassword: "A1");
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            await WaitForPasswordPreviewsAsync(dialog, timeout.Token);

            Assert.Equal("GenDeriveFromPrevious", dialog.FindControl<ComboBox>("ProfileSelector")!.SelectedItem);
            Assert.False(dialog.FindControl<CheckBox>("UseForNewEntries")!.IsChecked);
            string generated = dialog.FindControl<TextBlock>("Result")!.Text!;
            Assert.Equal(2, generated.Length);
            Assert.All(generated, character => Assert.True(PasswordGenerator.UpperCaseChars.Contains(character) ||
                PasswordGenerator.DigitChars.Contains(character)));
            Assert.False(dialog.FindControl<Button>("DeleteProfile")!.IsEnabled);

            dialog.Close(false);
            Assert.False(await operation);
            owner.Close();
        }, timeout.Token);
    }

    [Fact]
    public async Task GeneratorDialogSavesLoadsAndDeletesNamedProfiles()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var desktop = HeadlessUnitTestSession.StartNew(typeof(HeadlessStartup));
        await desktop.Dispatch(async () =>
        {
            var profiles = new List<PasswordGeneratorProfile>();
            var owner = new Window();
            owner.Show();
            var dialog = new PasswordGeneratorDialog((key, _) => key, null, false,
                () => profiles.Select(profile => profile.Copy()).ToArray(),
                profile =>
                {
                    profiles.RemoveAll(existing => string.Equals(existing.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
                    profiles.Add(profile.Copy());
                },
                name => profiles.RemoveAll(profile => profile.Name == name) > 0);
            Task<bool> operation = dialog.ShowDialog<bool>(owner);
            dialog.FindControl<TextBox>("ProfileName")!.Text = "Work";
            dialog.FindControl<CheckBox>("UseForNewEntries")!.IsChecked = true;
            dialog.FindControl<NumericUpDown>("Length")!.Value = 32;
            dialog.FindControl<TextBox>("CustomCharacters")!.Text = "@é";
            dialog.FindControl<TextBox>("ExcludedCharacters")!.Text = "0";
            dialog.FindControl<CheckBox>("KeePassSpecial")!.IsChecked = true;
            dialog.FindControl<CheckBox>("Minus")!.IsChecked = true;
            dialog.FindControl<CheckBox>("Underline")!.IsChecked = true;
            dialog.FindControl<CheckBox>("Space")!.IsChecked = true;
            dialog.FindControl<CheckBox>("Latin1Supplement")!.IsChecked = true;
            dialog.FindControl<CheckBox>("RequireEachClass")!.IsChecked = false;
            dialog.FindControl<CheckBox>("UsePattern")!.IsChecked = true;
            dialog.FindControl<TextBox>("PatternText")!.Text = "d{4}";
            dialog.FindControl<CheckBox>("PermutePattern")!.IsChecked = true;
            await WaitForPasswordPreviewsAsync(dialog, timeout.Token);
            dialog.FindControl<Button>("SaveProfile")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            var saved = Assert.Single(profiles);
            Assert.Equal("Work", saved.Name);
            Assert.True(saved.UseForNewEntries);
            Assert.Equal(32, saved.Options.Length);
            Assert.Equal("@é", saved.Options.CustomCharacters);
            Assert.Equal("0", saved.Options.ExcludedCharacters);
            Assert.True(saved.Options.IncludeKeePassSpecial);
            Assert.True(saved.Options.IncludeMinus);
            Assert.True(saved.Options.IncludeUnderline);
            Assert.True(saved.Options.IncludeSpace);
            Assert.True(saved.Options.IncludeLatin1Supplement);
            Assert.False(saved.Options.RequireEachClass);
            Assert.True(saved.Options.UsePattern);
            Assert.Equal("d{4}", saved.Options.Pattern);
            Assert.True(saved.Options.RandomlyPermutePattern);

            dialog.FindControl<TextBox>("CustomCharacters")!.Text = "#";
            var selector = dialog.FindControl<ComboBox>("ProfileSelector")!;
            selector.SelectedItem = null;
            selector.SelectedItem = "Work";
            Assert.Equal(32m, dialog.FindControl<NumericUpDown>("Length")!.Value);
            Assert.True(dialog.FindControl<CheckBox>("UseForNewEntries")!.IsChecked);
            Assert.Equal("@é", dialog.FindControl<TextBox>("CustomCharacters")!.Text);
            Assert.Equal("0", dialog.FindControl<TextBox>("ExcludedCharacters")!.Text);
            Assert.True(dialog.FindControl<CheckBox>("KeePassSpecial")!.IsChecked);
            Assert.True(dialog.FindControl<CheckBox>("Minus")!.IsChecked);
            Assert.True(dialog.FindControl<CheckBox>("Underline")!.IsChecked);
            Assert.True(dialog.FindControl<CheckBox>("Space")!.IsChecked);
            Assert.True(dialog.FindControl<CheckBox>("Latin1Supplement")!.IsChecked);
            Assert.False(dialog.FindControl<CheckBox>("RequireEachClass")!.IsChecked);
            Assert.True(dialog.FindControl<CheckBox>("UsePattern")!.IsChecked);
            Assert.Equal("d{4}", dialog.FindControl<TextBox>("PatternText")!.Text);
            Assert.True(dialog.FindControl<CheckBox>("PermutePattern")!.IsChecked);

            dialog.FindControl<Button>("DeleteProfile")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(profiles);
            Assert.False(dialog.FindControl<CheckBox>("UseForNewEntries")!.IsChecked);

            dialog.FindControl<CheckBox>("UsePattern")!.IsChecked = false;
            dialog.FindControl<CheckBox>("EachCharacterAtMostOnce")!.IsChecked = true;
            dialog.FindControl<TextBox>("ProfileName")!.Text = "Unique";
            dialog.FindControl<Button>("SaveProfile")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(Assert.Single(profiles).Options.EachCharacterAtMostOnce);
            dialog.FindControl<CheckBox>("UsePattern")!.IsChecked = true;
            Assert.True(dialog.FindControl<CheckBox>("EachCharacterAtMostOnce")!.IsEnabled);
            Assert.True(dialog.FindControl<CheckBox>("EachCharacterAtMostOnce")!.IsChecked);
            dialog.Close(false);
            Assert.False(await operation);
            owner.Close();
        }, timeout.Token);
    }
}
