using Avalonia.Controls;
using Avalonia.Interactivity;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class PasswordGeneratorDialog : Window
{
    private readonly Func<string, object[], string> _text;
    private readonly Func<string, Task<string>>? _copy;
    private readonly Func<IReadOnlyList<PasswordGeneratorProfile>> _loadProfiles;
    private readonly Action<PasswordGeneratorProfile> _saveProfile;
    private readonly Func<string, bool> _deleteProfile;
    private IReadOnlyList<PasswordGeneratorProfile> _profiles = [];
    private bool _initializing = true;
    private bool _copying;
    private string _accepted = "";

    public PasswordGeneratorDialog() : this((key, _) => key, null, false) { }

    internal PasswordGeneratorDialog(Func<string, object[], string> text, Func<string, Task<string>>? copy, bool allowUse,
        Func<IReadOnlyList<PasswordGeneratorProfile>>? loadProfiles = null,
        Action<PasswordGeneratorProfile>? saveProfile = null,
        Func<string, bool>? deleteProfile = null)
    {
        _text = text;
        _copy = copy;
        _loadProfiles = loadProfiles ?? AppSettingsManager.GetPasswordGeneratorProfiles;
        _saveProfile = saveProfile ?? AppSettingsManager.SavePasswordGeneratorProfile;
        _deleteProfile = deleteProfile ?? AppSettingsManager.DeletePasswordGeneratorProfile;
        InitializeComponent();
        Title = text("GeneratorTitle", []);
        ResultLabel.Text = text("GenResult", []);
        LengthLabel.Text = text("GenLength", []);
        Upper.Content = text("GenUpper", []);
        Lower.Content = text("GenLower", []);
        Digits.Content = text("GenDigits", []);
        Symbols.Content = text("GenSymbols", []);
        Brackets.Content = text("GenBrackets", []);
        ExcludeAmbiguous.Content = text("GenExcludeAmbiguous", []);
        EachCharacterAtMostOnce.Content = text("GenEachCharacterAtMostOnce", []);
        RequireEachClass.Content = text("GenRequireEachClass", []);
        CustomCharactersLabel.Text = text("GenCustomCharacters", []);
        CustomCharacters.PlaceholderText = text("GenCustomCharactersHint", []);
        ExcludedCharactersLabel.Text = text("GenExcludedCharacters", []);
        ExcludedCharacters.PlaceholderText = text("GenExcludedCharactersHint", []);
        ProfileLabel.Text = text("GenProfiles", []);
        UseForNewEntries.Content = text("GenUseForNewEntries", []);
        ProfileName.PlaceholderText = text("GenProfileNameHint", []);
        SaveProfile.Content = text("GenSaveProfile", []);
        DeleteProfile.Content = text("GenDeleteProfile", []);
        UsePattern.Content = text("GenUsePattern", []);
        PatternLabel.Text = text("GenPatternLabel", []);
        PatternText.PlaceholderText = text("GenPatternHint", []);
        PermutePattern.Content = text("GenPermutePattern", []);
        Regenerate.Content = text("GenRegenerate", []);
        CopyPassword.Content = text("Copy", []);
        CopyPassword.IsVisible = copy != null;
        UsePassword.Content = text("GenUse", []);
        UsePassword.IsVisible = allowUse;
        Dismiss.Content = text(allowUse ? "Cancel" : "Close", []);
        Closed += (_, _) =>
        {
            _initializing = true;
            Result.Text = "";
            CustomCharacters.Clear();
            ExcludedCharacters.Clear();
            PatternText.Clear();
            ProfileName.Clear();
            ProfileSelector.ItemsSource = null;
            _profiles = [];
        };
        _initializing = false;
        RefreshProfiles();
        UpdateModeState();
        Generate();
    }

    internal string TakePassword()
    {
        string result = _accepted;
        _accepted = "";
        return result;
    }

    private void Options_Changed(object? sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        UpdateModeState();
        Generate();
    }

    private void CustomCharacters_Changed(object? sender, TextChangedEventArgs e)
    {
        if (!_initializing) Generate();
    }

    private void ExcludedCharacters_Changed(object? sender, TextChangedEventArgs e)
    {
        if (!_initializing) Generate();
    }

    private void PatternText_Changed(object? sender, TextChangedEventArgs e)
    {
        if (!_initializing) Generate();
    }

    private void Profile_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        DeleteProfile.IsEnabled = ProfileSelector.SelectedItem is string;
        if (_initializing || ProfileSelector.SelectedItem is not string name) return;
        PasswordGeneratorProfile? selected = _profiles.FirstOrDefault(profile => string.Equals(profile.Name, name, StringComparison.Ordinal));
        if (selected is null) return;
        _initializing = true;
        try
        {
            ProfileName.Text = selected.Name;
            UseForNewEntries.IsChecked = selected.UseForNewEntries;
            Length.Value = selected.Options.Length;
            Upper.IsChecked = selected.Options.IncludeUpperCase;
            Lower.IsChecked = selected.Options.IncludeLowerCase;
            Digits.IsChecked = selected.Options.IncludeDigits;
            Symbols.IsChecked = selected.Options.IncludeSpecial;
            Brackets.IsChecked = selected.Options.IncludeBrackets;
            ExcludeAmbiguous.IsChecked = selected.Options.ExcludeLookAlike;
            EachCharacterAtMostOnce.IsChecked = selected.Options.EachCharacterAtMostOnce;
            RequireEachClass.IsChecked = selected.Options.RequireEachClass;
            CustomCharacters.Text = selected.Options.CustomCharacters;
            ExcludedCharacters.Text = selected.Options.ExcludedCharacters;
            UsePattern.IsChecked = selected.Options.UsePattern;
            PatternText.Text = selected.Options.Pattern;
            PermutePattern.IsChecked = selected.Options.RandomlyPermutePattern;
            UpdateModeState();
            ProfileStatus.IsVisible = false;
        }
        finally { _initializing = false; }
        Generate();
    }

    private void SaveProfile_Click(object? sender, RoutedEventArgs e)
    {
        var profile = new PasswordGeneratorProfile
        {
            Name = ProfileName.Text?.Trim() ?? string.Empty,
            UseForNewEntries = UseForNewEntries.IsChecked == true,
            Options = CurrentOptions()
        };
        if (!PasswordGeneratorProfile.TryNormalize(profile, out var normalized))
        {
            ShowProfileStatus(_text("GenProfileInvalid", []));
            return;
        }
        if (profile.UseForNewEntries && string.IsNullOrEmpty(Result.Text))
        {
            ShowProfileStatus(_text("GenAutomaticProfileInvalid", []));
            return;
        }

        try
        {
            _saveProfile(normalized);
            RefreshProfiles(normalized.Name);
            ShowProfileStatus(_text("GenProfileSaved", []));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLogger.LogError("Unable to save a password generator profile", error);
            ShowProfileStatus(_text("GenProfileSaveFailed", []));
        }
    }

    private void DeleteProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (ProfileSelector.SelectedItem is not string selected ||
            !string.Equals(ProfileName.Text?.Trim(), selected, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            if (!_deleteProfile(selected)) return;
            ProfileName.Clear();
            UseForNewEntries.IsChecked = false;
            RefreshProfiles();
            ShowProfileStatus(_text("GenProfileDeleted", []));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            AppLogger.LogError("Unable to delete a password generator profile", error);
            ShowProfileStatus(_text("GenProfileSaveFailed", []));
        }
    }

    private PasswordGeneratorOptions CurrentOptions() => new()
    {
        Length = (int)(Length.Value ?? 20),
        IncludeUpperCase = Upper.IsChecked == true,
        IncludeLowerCase = Lower.IsChecked == true,
        IncludeDigits = Digits.IsChecked == true,
        IncludeSpecial = Symbols.IsChecked == true,
        IncludeBrackets = Brackets.IsChecked == true,
        ExcludeLookAlike = ExcludeAmbiguous.IsChecked == true,
        EachCharacterAtMostOnce = EachCharacterAtMostOnce.IsChecked == true,
        RequireEachClass = RequireEachClass.IsChecked == true,
        CustomCharacters = CustomCharacters.Text ?? string.Empty,
        ExcludedCharacters = ExcludedCharacters.Text ?? string.Empty,
        UsePattern = UsePattern.IsChecked == true,
        Pattern = PatternText.Text ?? string.Empty,
        RandomlyPermutePattern = PermutePattern.IsChecked == true
    };

    private void UpdateModeState()
    {
        bool patternMode = UsePattern.IsChecked == true;
        Length.IsEnabled = !patternMode;
        LengthLabel.IsEnabled = !patternMode;
        Upper.IsEnabled = !patternMode;
        Lower.IsEnabled = !patternMode;
        Digits.IsEnabled = !patternMode;
        Symbols.IsEnabled = !patternMode;
        Brackets.IsEnabled = !patternMode;
        ExcludeAmbiguous.IsEnabled = true;
        EachCharacterAtMostOnce.IsEnabled = true;
        RequireEachClass.IsEnabled = !patternMode;
        CustomCharacters.IsEnabled = !patternMode;
        PatternText.IsEnabled = patternMode;
        PermutePattern.IsEnabled = patternMode;
    }

    private void RefreshProfiles(string? select = null)
    {
        _profiles = _loadProfiles().Select(profile => profile.Copy()).ToArray();
        ProfileSelector.ItemsSource = _profiles.Select(profile => profile.Name).ToArray();
        ProfileSelector.SelectedItem = select is not null && _profiles.Any(profile => profile.Name == select) ? select : null;
        DeleteProfile.IsEnabled = ProfileSelector.SelectedItem is string;
    }

    private void ShowProfileStatus(string message)
    {
        ProfileStatus.Text = message;
        ProfileStatus.IsVisible = true;
    }

    private void Generate()
    {
        string password = "";
        bool validCustomCharacters = PasswordGenerator.IsValidCustomCharacterSet(CustomCharacters.Text);
        bool validExcludedCharacters = (ExcludedCharacters.Text?.Length ?? 0) <= 256 &&
            PasswordGenerator.IsValidCustomCharacterSet(ExcludedCharacters.Text);
        bool patternMode = UsePattern.IsChecked == true;
        bool rejectedOptions = false;
        try
        {
            if (validExcludedCharacters && (patternMode || validCustomCharacters))
                password = PasswordGenerator.Generate(CurrentOptions());
        }
        catch (ArgumentException) { rejectedOptions = true; }
        Result.Text = password;
        bool generated = password.Length > 0;
        double score = PasswordGenerator.CalculateEntropy(password);
        Quality.Text = generated ? _text("QualityScore", [score]) :
            _text(!validExcludedCharacters ? "GenExcludedCharactersInvalid" :
                !patternMode && !validCustomCharacters ? "GenCustomCharactersInvalid" :
                rejectedOptions && !patternMode && EachCharacterAtMostOnce.IsChecked == true ? "GenEachCharacterAtMostOnceInvalid" :
                patternMode ? "GenPatternInvalid" :
                rejectedOptions && !string.IsNullOrEmpty(ExcludedCharacters.Text) ? "GenExcludedCharactersNoChoices" : "GeneratorChooseClass", []);
        QualityBar.Value = score;
        ClipboardStatus.IsVisible = false;
        CopyPassword.IsEnabled = generated && !_copying;
        UsePassword.IsEnabled = generated;
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (_copying || _copy == null || Result.Text is not { Length: > 0 } password) return;
        _copying = true;
        CopyPassword.IsEnabled = false;
        try
        {
            string message = await _copy(password);
            if (!IsVisible) return;
            ClipboardStatus.Text = message;
            ClipboardStatus.IsVisible = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            AppLogger.LogError("Unable to copy a generated password", error);
            ClipboardStatus.Text = _text("ClipboardBusy", []);
            ClipboardStatus.IsVisible = IsVisible;
        }
        finally
        {
            _copying = false;
            CopyPassword.IsEnabled = !string.IsNullOrEmpty(Result.Text);
        }
    }

    private void Use_Click(object? sender, RoutedEventArgs e)
    {
        if (Result.Text is not { Length: > 0 } password) return;
        _accepted = password;
        Close(true);
    }

    private void Dismiss_Click(object? sender, RoutedEventArgs e) => Close(false);
}
