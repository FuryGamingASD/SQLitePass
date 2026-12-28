using System;
using System.IO;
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
        public string ResultPassword { get; private set; } = string.Empty;

        public PasswordGeneratorDialog()
        {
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
                TxtGeneratedPassword.Clear();
                TxtCustom.Clear();
                TxtExcluded.Clear();
                TxtPattern.Clear();
                ProfileName.Clear();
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
            ResultPassword = string.Empty;
            TxtGeneratedPassword.Clear();
            PbEntropy.Value = 0;
            TxtEntropy.Text = string.Empty;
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
            try
            {
                string password = await Task.Run(() => PasswordGenerator.Generate(options));
                if (_closed || generation != _generation) return;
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
            catch (ArgumentException)
            {
                if (_closed || generation != _generation) return;
                TxtGeneratedPassword.Text = LocalizationManager.GetString(options.UsePattern ? "GenPatternInvalid" : "GeneratorChooseClass");
            }
            catch (InvalidOperationException)
            {
                if (_closed || generation != _generation) return;
                TxtGeneratedPassword.Text = LocalizationManager.GetString("GenPreviewFailed");
            }
        }

        private void RefreshProfiles(string? selected = null)
        {
            var profiles = AppSettingsManager.GetPasswordGeneratorProfiles();
            ProfileSelector.ItemsSource = profiles;
            ProfileSelector.SelectedItem = profiles is null ? null :
                System.Linq.Enumerable.FirstOrDefault(profiles, p => string.Equals(p.Name, selected, StringComparison.OrdinalIgnoreCase));
            UpdateDeleteAction();
        }

        private void UpdateDeleteAction() => BtnDeleteProfile.IsEnabled =
            ProfileSelector.SelectedItem is PasswordGeneratorProfile profile &&
            string.Equals(ProfileName.Text.Trim(), profile.Name, StringComparison.OrdinalIgnoreCase);

        private void Profile_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            if (ProfileSelector.SelectedItem is PasswordGeneratorProfile profile)
            {
                _isInitialized = false;
                try
                {
                    ProfileName.Text = profile.Name;
                    ChkAutomatic.IsChecked = profile.UseForNewEntries;
                    SetOptions(profile.Options);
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
            if (!BtnDeleteProfile.IsEnabled || ProfileSelector.SelectedItem is not PasswordGeneratorProfile profile) return;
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
    }
}
