using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.UI.Dialogs
{
    public partial class PasswordGeneratorDialog : Window
    {
        private readonly DispatcherTimer _generationTimer;
        private bool _isInitialized;
        private long _generation;
        private bool _closed;
        private bool _updatingPreviewSelection;
        private CancellationTokenSource? _generationCancellation;
        private string[] _previewPasswords = Array.Empty<string>();
        private PasswordGeneratorOptions? _derivedPreviousOptions;
        private string _derivedPreviousProfileName = string.Empty;
        public string ResultPassword { get; private set; } = string.Empty;

        public PasswordGeneratorDialog() : this(null) { }

        public PasswordGeneratorDialog(string? previousPassword)
        {
            if (PasswordGenerator.TryDeriveOptionsFromPreviousPassword(previousPassword, out PasswordGeneratorOptions derivedOptions))
                _derivedPreviousOptions = derivedOptions;
            _generationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _generationTimer.Tick += async (_, _) =>
            {
                _generationTimer.Stop();
                await GenerateNewPasswordAsync(_generation);
            };
            InitializeComponent();
            var settings = AppSettingsManager.Load();
            WindowSecurityService.ApplyProtection(this, settings.ProtectScreenCapture);
            _isInitialized = true;
            RefreshProfiles();
            QueueGeneration();
            Closed += (_, _) =>
            {
                _closed = true;
                _generation++;
                _generationTimer.Stop();
                CancelGeneration();
                TxtGeneratedPassword.Clear();
                LstPreviewPasswords.ItemsSource = null;
                LstPreviewPasswords.SelectedIndex = -1;
                _previewPasswords = Array.Empty<string>();
                TxtCustom.Clear();
                TxtExcluded.Clear();
                TxtPattern.Clear();
                ProfileName.Clear();
                if (_derivedPreviousOptions is not null) _derivedPreviousOptions.CustomCharacters = string.Empty;
                _derivedPreviousOptions = null;
                _derivedPreviousProfileName = string.Empty;
                ProfileSelector.ItemsSource = null;
                if (DialogResult != true) ResultPassword = string.Empty;
            };
        }

        private PasswordGeneratorOptions CurrentOptions() => new()
        {
            Length = (int)SliderLength.Value,
            IncludeUpperCase = ChkUpper.IsChecked == true,
            IncludeLowerCase = ChkLower.IsChecked == true,
            IncludeDigits = ChkDigits.IsChecked == true,
            IncludeSpecial = ChkSpecial.IsChecked == true,
            IncludeKeePassSpecial = ChkKeePassSpecial.IsChecked == true,
            IncludeBrackets = ChkBrackets.IsChecked == true,
            IncludeMinus = ChkMinus.IsChecked == true,
            IncludeUnderline = ChkUnderline.IsChecked == true,
            IncludeSpace = ChkSpace.IsChecked == true,
            IncludeLatin1Supplement = ChkLatin1.IsChecked == true,
            ExcludeLookAlike = ChkExcludeLookAlike.IsChecked == true,
            RequireEachClass = ChkRequireClasses.IsChecked == true,
            EachCharacterAtMostOnce = ChkUnique.IsChecked == true,
            CustomCharacters = TxtCustom.Text,
            ExcludedCharacters = TxtExcluded.Text,
            UsePattern = ChkPattern.IsChecked == true,
            Pattern = TxtPattern.Text,
            RandomlyPermutePattern = ChkPermute.IsChecked == true
        };

        private void SetOptions(PasswordGeneratorOptions options)
        {
            SliderLength.Value = options.Length;
            ChkUpper.IsChecked = options.IncludeUpperCase;
            ChkLower.IsChecked = options.IncludeLowerCase;
            ChkDigits.IsChecked = options.IncludeDigits;
            ChkSpecial.IsChecked = options.IncludeSpecial;
            ChkKeePassSpecial.IsChecked = options.IncludeKeePassSpecial;
            ChkBrackets.IsChecked = options.IncludeBrackets;
            ChkMinus.IsChecked = options.IncludeMinus;
            ChkUnderline.IsChecked = options.IncludeUnderline;
            ChkSpace.IsChecked = options.IncludeSpace;
            ChkLatin1.IsChecked = options.IncludeLatin1Supplement;
            ChkExcludeLookAlike.IsChecked = options.ExcludeLookAlike;
            ChkRequireClasses.IsChecked = options.RequireEachClass;
            ChkUnique.IsChecked = options.EachCharacterAtMostOnce;
            TxtCustom.Text = options.CustomCharacters;
            TxtExcluded.Text = options.ExcludedCharacters;
            ChkPattern.IsChecked = options.UsePattern;
            TxtPattern.Text = options.Pattern;
            ChkPermute.IsChecked = options.RandomlyPermutePattern;
        }

        private void QueueGeneration()
        {
            if (!_isInitialized || _closed) return;
            _generation++;
            CancelGeneration();
            ResultPassword = string.Empty;
            TxtGeneratedPassword.Clear();
            LstPreviewPasswords.ItemsSource = null;
            LstPreviewPasswords.SelectedIndex = -1;
            _previewPasswords = Array.Empty<string>();
            PbEntropy.Value = 0;
            TxtEntropy.Text = string.Empty;
            TxtAverageEntropy.Text = string.Empty;
            ProfileStatus.Text = string.Empty;
            bool pattern = ChkPattern.IsChecked == true;
            SliderLength.IsEnabled = ChkUpper.IsEnabled = ChkLower.IsEnabled = ChkDigits.IsEnabled =
                ChkSpecial.IsEnabled = ChkBrackets.IsEnabled = ChkKeePassSpecial.IsEnabled =
                ChkMinus.IsEnabled = ChkUnderline.IsEnabled = ChkSpace.IsEnabled = ChkLatin1.IsEnabled =
                ChkRequireClasses.IsEnabled = TxtCustom.IsEnabled = !pattern;
            TxtPattern.IsEnabled = ChkPermute.IsEnabled = pattern;
            _generationTimer.Stop();
            _generationTimer.Start();
        }

        private async Task GenerateNewPasswordAsync(long generation)
        {
            var options = CurrentOptions();
            var cancellation = new CancellationTokenSource();
            _generationCancellation = cancellation;
            try
            {
                PasswordGeneratorPreviewResult preview = await Task.Run(
                    () => PasswordGeneratorPreview.Generate(options, cancellation.Token), cancellation.Token);
                if (!IsCurrentGeneration(generation, cancellation)) return;

                _previewPasswords = preview.Passwords.ToArray();
                _updatingPreviewSelection = true;
                try
                {
                    LstPreviewPasswords.ItemsSource = _previewPasswords;
                    LstPreviewPasswords.SelectedIndex = _previewPasswords.Length > 0 ? 0 : -1;
                }
                finally { _updatingPreviewSelection = false; }

                if (_previewPasswords.Length == 0) return;
                SetSelectedPassword(_previewPasswords[0]);
                TxtAverageEntropy.Text = preview.AverageQualityBits is double averageQuality
                    ? LocalizationManager.GetString("QualityAverageScore", averageQuality)
                    : LocalizationManager.GetString("QualityNotEstimated");
            }
            catch (OperationCanceledException) { }
            catch (ArgumentException)
            {
                if (!IsCurrentGeneration(generation, cancellation)) return;
                TxtGeneratedPassword.Text = LocalizationManager.GetString(options.UsePattern ? "GenPatternInvalid" : "GeneratorChooseClass");
            }
            catch (InvalidOperationException)
            {
                if (!IsCurrentGeneration(generation, cancellation)) return;
                TxtGeneratedPassword.Text = LocalizationManager.GetString("GenPreviewFailed");
            }
            finally
            {
                if (ReferenceEquals(_generationCancellation, cancellation)) _generationCancellation = null;
                cancellation.Dispose();
            }
        }

        private bool IsCurrentGeneration(long generation, CancellationTokenSource cancellation) =>
            !_closed && generation == _generation && ReferenceEquals(_generationCancellation, cancellation) &&
            !cancellation.IsCancellationRequested;

        private void CancelGeneration()
        {
            CancellationTokenSource? previous = _generationCancellation;
            _generationCancellation = null;
            if (previous is null) return;
            try { previous.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        private void LstPreviewPasswords_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitialized && !_updatingPreviewSelection && LstPreviewPasswords.SelectedItem is string password)
                SetSelectedPassword(password);
        }

        private void SetSelectedPassword(string password)
        {
            ResultPassword = password;
            TxtGeneratedPassword.Text = password;
            if (password.Length <= PasswordGenerator.MaximumQualityEstimateLength)
            {
                double entropy = PasswordGenerator.EstimateQualityBits(password);
                PbEntropy.Value = Math.Min(entropy, 128);
                TxtEntropy.Text = LocalizationManager.GetString("QualityScore", entropy);
            }
            else TxtEntropy.Text = LocalizationManager.GetString("QualityNotEstimated");
        }

        private void RefreshProfiles(string? selected = null)
        {
            PasswordGeneratorProfile[] profiles = AppSettingsManager.GetPasswordGeneratorProfiles().Select(profile => profile.Copy()).ToArray();
            var choices = new List<ProfileChoice>(profiles.Length + (_derivedPreviousOptions is null ? 0 : 1));
            if (_derivedPreviousOptions is not null)
            {
                string baseName = LocalizationManager.GetString("GenDeriveFromPrevious");
                string candidate = baseName;
                int suffix = 2;
                while (profiles.Any(profile => string.Equals(profile.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                    candidate = $"{baseName} ({suffix++})";
                _derivedPreviousProfileName = candidate;
                choices.Add(new ProfileChoice(candidate, null));
                selected ??= candidate;
            }
            choices.AddRange(profiles.Select(profile => new ProfileChoice(profile.Name, profile)));
            ProfileSelector.ItemsSource = choices;
            ProfileSelector.SelectedItem = selected is null ? null :
                choices.FirstOrDefault(choice => string.Equals(choice.Name, selected, StringComparison.OrdinalIgnoreCase));
            UpdateDeleteAction();
        }

        private void UpdateDeleteAction() => BtnDeleteProfile.IsEnabled =
            ProfileSelector.SelectedItem is ProfileChoice { Profile: not null } choice &&
            string.Equals(ProfileName.Text.Trim(), choice.Profile.Name, StringComparison.OrdinalIgnoreCase);

        private void Profile_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            if (ProfileSelector.SelectedItem is ProfileChoice choice)
            {
                bool deriving = choice.Profile is null && _derivedPreviousOptions is not null &&
                    string.Equals(choice.Name, _derivedPreviousProfileName, StringComparison.Ordinal);
                if (!deriving && choice.Profile is null) return;
                PasswordGeneratorOptions options = deriving ? _derivedPreviousOptions! : choice.Profile!.Options;
                _isInitialized = false;
                try
                {
                    ProfileName.Text = deriving ? string.Empty : choice.Profile!.Name;
                    ChkAutomatic.IsChecked = !deriving && choice.Profile!.UseForNewEntries;
                    SliderLength.Minimum = deriving ? 1 : 6;
                    SliderLength.Maximum = deriving ? Math.Max(64, options.Length) : 64;
                    TxtCustom.MaxLength = deriving ? Math.Max(256, options.CustomCharacters.Length) : 256;
                    SetOptions(options);
                }
                finally { _isInitialized = true; }
                QueueGeneration();
            }
            UpdateDeleteAction();
        }

        private void ProfileName_Changed(object sender, TextChangedEventArgs e)
        {
            if (_isInitialized) UpdateDeleteAction();
        }

        private void SaveProfile_Click(object sender, RoutedEventArgs e)
        {
            var profile = new PasswordGeneratorProfile
            {
                Name = ProfileName.Text.Trim(),
                UseForNewEntries = ChkAutomatic.IsChecked == true,
                Options = CurrentOptions()
            };
            if (!PasswordGeneratorProfile.TryNormalize(profile, out var normalized))
            {
                ProfileStatus.Text = LocalizationManager.GetString("GenProfileInvalid");
                return;
            }
            if (_derivedPreviousOptions is not null &&
                string.Equals(normalized.Name, _derivedPreviousProfileName, StringComparison.OrdinalIgnoreCase))
            {
                ProfileStatus.Text = LocalizationManager.GetString("GenProfileInvalid");
                return;
            }
            if (string.IsNullOrEmpty(ResultPassword))
            {
                ProfileStatus.Text = LocalizationManager.GetString("GenAutomaticProfileInvalid");
                return;
            }
            try
            {
                AppSettingsManager.SavePasswordGeneratorProfile(normalized);
                RefreshProfiles(normalized.Name);
                ProfileStatus.Text = LocalizationManager.GetString("GenProfileSaved");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                ProfileStatus.Text = LocalizationManager.GetString("GenProfileSaveFailed");
            }
        }

        private void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            if (!BtnDeleteProfile.IsEnabled || ProfileSelector.SelectedItem is not ProfileChoice { Profile: not null } choice) return;
            PasswordGeneratorProfile profile = choice.Profile;
            try
            {
                if (!AppSettingsManager.DeletePasswordGeneratorProfile(profile.Name)) return;
                ProfileName.Clear();
                ChkAutomatic.IsChecked = false;
                RefreshProfiles();
                ProfileStatus.Text = LocalizationManager.GetString("GenProfileDeleted");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                ProfileStatus.Text = LocalizationManager.GetString("GenProfileSaveFailed");
            }
        }

        private void SliderLength_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => QueueGeneration();
        private void Option_Changed(object sender, RoutedEventArgs e) => QueueGeneration();
        private void OptionText_Changed(object sender, TextChangedEventArgs e) => QueueGeneration();
        private void BtnRegenerate_Click(object sender, RoutedEventArgs e) => QueueGeneration();

        private void BtnCopy_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(ResultPassword))
                ClipboardCoordinator.Shared.CopyWithAutoClear(ResultPassword, LocalizationManager.GetString("GeneratedPassword"));
        }

        private void BtnAccept_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(ResultPassword)) return;
            ClipboardCoordinator.Shared.CopyWithAutoClear(ResultPassword, LocalizationManager.GetString("GeneratedPassword"));
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private sealed record ProfileChoice(string Name, PasswordGeneratorProfile? Profile);
    }
}
