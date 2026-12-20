using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop;

public sealed partial class PasswordGeneratorDialog : Window
{
    private const int MaximumPreviewPasswordCount = 50;
    private static readonly TimeSpan PreviewTimeLimit = TimeSpan.FromMilliseconds(1500);
    private readonly Func<string, object[], string> _text;
    private readonly Func<string, Task<string>>? _copy;
    private readonly Func<IReadOnlyList<PasswordGeneratorProfile>> _loadProfiles;
    private readonly Action<PasswordGeneratorProfile> _saveProfile;
    private readonly Func<string, bool> _deleteProfile;
    private IReadOnlyList<PasswordGeneratorProfile> _profiles = [];
    private PasswordGeneratorOptions? _derivedPreviousOptions;
    private string _derivedPreviousProfileName = string.Empty;
    private bool _initializing = true;
    private bool _copying;
    private bool _updatingPreviewSelection;
    private CancellationTokenSource? _previewGenerationCancellation;
    private long _previewGenerationVersion;
    private string[] _previewPasswords = [];
    private string _accepted = "";

    public PasswordGeneratorDialog() : this((key, _) => key, null, false) { }

    internal PasswordGeneratorDialog(Func<string, object[], string> text, Func<string, Task<string>>? copy, bool allowUse,
        Func<IReadOnlyList<PasswordGeneratorProfile>>? loadProfiles = null,
        Action<PasswordGeneratorProfile>? saveProfile = null,
        Func<string, bool>? deleteProfile = null,
        string? previousPassword = null)
    {
        _text = text;
        _copy = copy;
        _loadProfiles = loadProfiles ?? AppSettingsManager.GetPasswordGeneratorProfiles;
        _saveProfile = saveProfile ?? AppSettingsManager.SavePasswordGeneratorProfile;
        _deleteProfile = deleteProfile ?? AppSettingsManager.DeletePasswordGeneratorProfile;
        if (PasswordGenerator.TryDeriveOptionsFromPreviousPassword(previousPassword, out PasswordGeneratorOptions derivedOptions))
        {
            _derivedPreviousOptions = derivedOptions;
            _derivedPreviousProfileName = text("GenDeriveFromPrevious", []);
        }
        InitializeComponent();
        Title = text("GeneratorTitle", []);
        ResultLabel.Text = text("GenResult", []);
        PreviewLabel.Text = text("GenPreviewPasswords", []);
        QualityNote.Text = text("GenQualityNote", []);
        LengthLabel.Text = text("GenLength", []);
        Upper.Content = text("GenUpper", []);
        Lower.Content = text("GenLower", []);
        Digits.Content = text("GenDigits", []);
        Symbols.Content = text("GenSymbols", []);
        KeePassSpecial.Content = text("GenKeePassSpecial", []);
        Brackets.Content = text("GenBrackets", []);
        Minus.Content = text("GenMinus", []);
        Underline.Content = text("GenUnderline", []);
        Space.Content = text("GenSpace", []);
        Latin1Supplement.Content = text("GenLatin1Supplement", []);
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
            CancelPreviewGeneration();
            _initializing = true;
            Result.Text = "";
            PreviewPasswords.ItemsSource = null;
            PreviewPasswords.SelectedIndex = -1;
            _previewPasswords = [];
            Quality.Text = "";
            AverageQuality.Text = "";
            CustomCharacters.Clear();
            ExcludedCharacters.Clear();
            PatternText.Clear();
            ProfileName.Clear();
            ProfileSelector.ItemsSource = null;
            _profiles = [];
            if (_derivedPreviousOptions is not null) _derivedPreviousOptions.CustomCharacters = string.Empty;
            _derivedPreviousOptions = null;
            _derivedPreviousProfileName = string.Empty;
        };
        _initializing = false;
        RefreshProfiles(_derivedPreviousOptions is null ? null : _derivedPreviousProfileName);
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

    private void PreviewPasswords_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _updatingPreviewSelection || PreviewPasswords.SelectedItem is not string password) return;
        SetSelectedPassword(password);
    }

    private void Profile_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (ProfileSelector.SelectedItem is not string name)
        {
            UpdateProfileActions();
            return;
        }
        bool deriving = _derivedPreviousOptions is not null && string.Equals(name, _derivedPreviousProfileName, StringComparison.Ordinal);
        PasswordGeneratorProfile? selected = deriving ? null : _profiles.FirstOrDefault(profile => string.Equals(profile.Name, name, StringComparison.Ordinal));
        if (!deriving && selected is null) return;
        _initializing = true;
        try
        {
            PasswordGeneratorOptions options = deriving ? _derivedPreviousOptions! : selected!.Options;
            ProfileName.Text = deriving ? string.Empty : selected!.Name;
            UseForNewEntries.IsChecked = !deriving && selected!.UseForNewEntries;
            Length.Minimum = deriving ? 1 : 6;
            Length.Maximum = deriving ? Math.Max(64, options.Length) : 64;
            Length.Value = options.Length;
            Upper.IsChecked = options.IncludeUpperCase;
            Lower.IsChecked = options.IncludeLowerCase;
            Digits.IsChecked = options.IncludeDigits;
            Symbols.IsChecked = options.IncludeSpecial;
            KeePassSpecial.IsChecked = options.IncludeKeePassSpecial;
            Brackets.IsChecked = options.IncludeBrackets;
            Minus.IsChecked = options.IncludeMinus;
            Underline.IsChecked = options.IncludeUnderline;
            Space.IsChecked = options.IncludeSpace;
            Latin1Supplement.IsChecked = options.IncludeLatin1Supplement;
            ExcludeAmbiguous.IsChecked = options.ExcludeLookAlike;
            EachCharacterAtMostOnce.IsChecked = options.EachCharacterAtMostOnce;
            RequireEachClass.IsChecked = options.RequireEachClass;
            CustomCharacters.MaxLength = deriving ? Math.Max(256, options.CustomCharacters.Length) : 256;
            CustomCharacters.Text = options.CustomCharacters;
            ExcludedCharacters.Text = options.ExcludedCharacters;
            UsePattern.IsChecked = options.UsePattern;
            PatternText.Text = options.Pattern;
            PermutePattern.IsChecked = options.RandomlyPermutePattern;
            UpdateModeState();
            ProfileStatus.IsVisible = false;
        }
        finally { _initializing = false; }
        UpdateProfileActions();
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
        if (_derivedPreviousOptions is not null &&
            string.Equals(normalized.Name, _derivedPreviousProfileName, StringComparison.OrdinalIgnoreCase))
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
            string.Equals(selected, _derivedPreviousProfileName, StringComparison.Ordinal) ||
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
        IncludeKeePassSpecial = KeePassSpecial.IsChecked == true,
        IncludeBrackets = Brackets.IsChecked == true,
        IncludeMinus = Minus.IsChecked == true,
        IncludeUnderline = Underline.IsChecked == true,
        IncludeSpace = Space.IsChecked == true,
        IncludeLatin1Supplement = Latin1Supplement.IsChecked == true,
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
        KeePassSpecial.IsEnabled = !patternMode;
        Brackets.IsEnabled = !patternMode;
        Minus.IsEnabled = !patternMode;
        Underline.IsEnabled = !patternMode;
        Space.IsEnabled = !patternMode;
        Latin1Supplement.IsEnabled = !patternMode;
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
        if (_derivedPreviousOptions is not null)
        {
            string baseName = _text("GenDeriveFromPrevious", []);
            string candidate = baseName;
            int suffix = 2;
            while (_profiles.Any(profile => string.Equals(profile.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                candidate = $"{baseName} ({suffix++})";
            _derivedPreviousProfileName = candidate;
        }
        var names = new List<string>();
        if (_derivedPreviousOptions is not null) names.Add(_derivedPreviousProfileName);
        names.AddRange(_profiles.Select(profile => profile.Name));
        ProfileSelector.ItemsSource = names.ToArray();
        select ??= _derivedPreviousOptions is null ? null : _derivedPreviousProfileName;
        ProfileSelector.SelectedItem = select is not null && names.Any(name => name == select) ? select : null;
        UpdateProfileActions();
    }

    private void UpdateProfileActions() => DeleteProfile.IsEnabled = ProfileSelector.SelectedItem is string selected &&
        !string.Equals(selected, _derivedPreviousProfileName, StringComparison.Ordinal);

    private void ShowProfileStatus(string message)
    {
        ProfileStatus.Text = message;
        ProfileStatus.IsVisible = true;
    }

    private void Generate()
    {
        long version = CancelPreviewGeneration();
        var cancellation = new CancellationTokenSource();
        _previewGenerationCancellation = cancellation;
        bool validCustomCharacters = PasswordGenerator.IsValidCustomCharacterSet(CustomCharacters.Text);
        bool validExcludedCharacters = (ExcludedCharacters.Text?.Length ?? 0) <= 256 &&
            PasswordGenerator.IsValidCustomCharacterSet(ExcludedCharacters.Text);
        bool patternMode = UsePattern.IsChecked == true;
        if (!validExcludedCharacters || (!patternMode && !validCustomCharacters))
        {
            cancellation.Dispose();
            _previewGenerationCancellation = null;
            ClearPreviewResults();
            Quality.Text = GetGenerationErrorMessage(validCustomCharacters, validExcludedCharacters, patternMode, rejectedOptions: false);
            return;
        }

        ClearPreviewResults();
        Quality.Text = _text("GenGeneratingPreview", []);
        _ = GeneratePreviewAsync(CurrentOptions(), version, cancellation, validCustomCharacters, validExcludedCharacters, patternMode);
    }

    private async Task GeneratePreviewAsync(PasswordGeneratorOptions options, long version,
        CancellationTokenSource cancellation, bool validCustomCharacters, bool validExcludedCharacters, bool patternMode)
    {
        try
        {
            PreviewGenerationResult result = await Task.Run(
                () => GeneratePreviewPasswords(options, cancellation.Token), cancellation.Token).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!IsCurrentPreviewGeneration(version, cancellation)) return;
                if (result.RejectedOptions)
                {
                    Quality.Text = GetGenerationErrorMessage(validCustomCharacters, validExcludedCharacters, patternMode, rejectedOptions: true);
                    return;
                }

                _previewPasswords = result.Passwords;
                _updatingPreviewSelection = true;
                try
                {
                    PreviewPasswords.ItemsSource = _previewPasswords;
                    PreviewPasswords.SelectedIndex = _previewPasswords.Length > 0 ? 0 : -1;
                }
                finally { _updatingPreviewSelection = false; }

                if (_previewPasswords.Length == 0)
                {
                    Quality.Text = _text("GeneratorChooseClass", []);
                    return;
                }

                SetSelectedPassword(_previewPasswords[0]);
                AverageQuality.Text = result.QualityAvailable ? _text("QualityAverageScore", [result.AverageQuality]) :
                    _text("QualityNotEstimated", []);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            AppLogger.LogError("Unable to generate password previews", error);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!IsCurrentPreviewGeneration(version, cancellation)) return;
                ClearPreviewResults();
                Quality.Text = _text("GenPreviewFailed", []);
            });
        }
        finally
        {
            if (ReferenceEquals(_previewGenerationCancellation, cancellation))
                _previewGenerationCancellation = null;
            cancellation.Dispose();
        }
    }

    private static PreviewGenerationResult GeneratePreviewPasswords(PasswordGeneratorOptions options, CancellationToken cancellationToken)
    {
        var passwords = new List<string>(MaximumPreviewPasswordCount);
        double qualityTotal = 0;
        int generatedCount = 0;
        bool qualityAvailable = true;
        var elapsed = Stopwatch.StartNew();
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (generatedCount >= 2 && elapsed.Elapsed >= PreviewTimeLimit) break;
                string password = PasswordGenerator.Generate(options);
                if (passwords.Count < MaximumPreviewPasswordCount) passwords.Add(password);
                if (password.Length <= PasswordGenerator.MaximumQualityEstimateLength)
                    qualityTotal += PasswordGenerator.EstimateQualityBits(password);
                else qualityAvailable = false;
                generatedCount++;
            }
        }
        catch (ArgumentException)
        {
            return new PreviewGenerationResult([], 0, true, false);
        }

        return new PreviewGenerationResult(passwords.ToArray(), generatedCount == 0 ? 0 : qualityTotal / generatedCount,
            false, qualityAvailable);
    }

    private bool IsCurrentPreviewGeneration(long version, CancellationTokenSource cancellation) =>
        version == Volatile.Read(ref _previewGenerationVersion) &&
        ReferenceEquals(_previewGenerationCancellation, cancellation) && !cancellation.IsCancellationRequested;

    private long CancelPreviewGeneration()
    {
        long version = Interlocked.Increment(ref _previewGenerationVersion);
        CancellationTokenSource? previous = _previewGenerationCancellation;
        _previewGenerationCancellation = null;
        if (previous is not null)
        {
            try { previous.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        return version;
    }

    private void ClearPreviewResults()
    {
        _previewPasswords = [];
        _updatingPreviewSelection = true;
        try
        {
            PreviewPasswords.ItemsSource = null;
            PreviewPasswords.SelectedIndex = -1;
        }
        finally { _updatingPreviewSelection = false; }
        Result.Text = "";
        QualityBar.Value = 0;
        QualityBar.IsVisible = true;
        AverageQuality.Text = "";
        ClipboardStatus.IsVisible = false;
        CopyPassword.IsEnabled = false;
        UsePassword.IsEnabled = false;
    }

    private string GetGenerationErrorMessage(bool validCustomCharacters, bool validExcludedCharacters,
        bool patternMode, bool rejectedOptions) => _text(!validExcludedCharacters ? "GenExcludedCharactersInvalid" :
            !patternMode && !validCustomCharacters ? "GenCustomCharactersInvalid" :
            rejectedOptions && !patternMode && EachCharacterAtMostOnce.IsChecked == true ? "GenEachCharacterAtMostOnceInvalid" :
            patternMode ? "GenPatternInvalid" :
            rejectedOptions && !string.IsNullOrEmpty(ExcludedCharacters.Text) ? "GenExcludedCharactersNoChoices" : "GeneratorChooseClass", []);

    private sealed record PreviewGenerationResult(string[] Passwords, double AverageQuality, bool RejectedOptions,
        bool QualityAvailable);

    private void SetSelectedPassword(string password)
    {
        Result.Text = password;
        bool qualityAvailable = password.Length <= PasswordGenerator.MaximumQualityEstimateLength;
        double score = qualityAvailable ? PasswordGenerator.EstimateQualityBits(password) : 0;
        QualityBar.IsVisible = qualityAvailable;
        QualityBar.Value = Math.Min(score, 128);
        if (password.Length > 0) Quality.Text = qualityAvailable ? _text("QualityScore", [score]) : _text("QualityNotEstimated", []);
        CopyPassword.IsEnabled = password.Length > 0 && !_copying;
        UsePassword.IsEnabled = password.Length > 0;
        ClipboardStatus.IsVisible = false;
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
