using System;
using System.Buffers;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace SQLitePass.Core.Services
{
    public class PasswordGeneratorOptions
    {
        public int Length { get; set; } = 20;
        public bool IncludeUpperCase { get; set; } = true;
        public bool IncludeLowerCase { get; set; } = true;
        public bool IncludeDigits { get; set; } = true;
        public bool IncludeSpecial { get; set; } = true;
        public bool IncludeBrackets { get; set; } = false;
        public bool ExcludeLookAlike { get; set; } = true;
        public string CustomCharacters { get; set; } = string.Empty;

        public PasswordGeneratorOptions Copy() => new()
        {
            Length = Length,
            IncludeUpperCase = IncludeUpperCase,
            IncludeLowerCase = IncludeLowerCase,
            IncludeDigits = IncludeDigits,
            IncludeSpecial = IncludeSpecial,
            IncludeBrackets = IncludeBrackets,
            ExcludeLookAlike = ExcludeLookAlike,
            CustomCharacters = CustomCharacters ?? string.Empty
        };
    }

    public sealed class PasswordGeneratorProfile
    {
        public string Name { get; set; } = string.Empty;
        public PasswordGeneratorOptions Options { get; set; } = new();

        public PasswordGeneratorProfile Copy() => new()
        {
            Name = Name,
            Options = (Options ?? new PasswordGeneratorOptions()).Copy()
        };

        public static bool TryNormalize(PasswordGeneratorProfile? source, out PasswordGeneratorProfile profile)
        {
            profile = new PasswordGeneratorProfile();
            if (source is null || source.Options is null) return false;
            string name = (source.Name ?? string.Empty).Trim();
            string customCharacters = source.Options.CustomCharacters ?? string.Empty;
            if (name.Length is < 1 or > 64 || name.Any(char.IsControl) ||
                source.Options.Length is < 4 or > 1024 || customCharacters.Length > 256 || !PasswordGenerator.IsValidCustomCharacterSet(customCharacters))
                return false;

            profile = new PasswordGeneratorProfile
            {
                Name = name,
                Options = source.Options.Copy()
            };
            return true;
        }
    }

    public static class PasswordGenerator
    {
        public const string UpperCaseChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        public const string LowerCaseChars = "abcdefghijklmnopqrstuvwxyz";
        public const string DigitChars = "0123456789";
        public const string SpecialChars = "!@#$%^&*_-+=~|:;,.?";
        public const string BracketChars = "()[]{}<>";
        public const string LookAlikeChars = "Il1O0|";
        private static readonly string[] CommonPasswordFragments =
            ["password", "qwerty", "123456", "abcdef", "letmein", "admin", "welcome", "ciao", "iloveyou"];

        public static string Generate(PasswordGeneratorOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (options.Length is < 4 or > 1024) throw new ArgumentOutOfRangeException(nameof(options), "La lunghezza deve essere tra 4 e 1024 caratteri.");
            if (!IsValidCustomCharacterSet(options.CustomCharacters)) throw new ArgumentException("L'insieme personalizzato contiene caratteri di controllo o Unicode non valido.", nameof(options));

            var charSets = new List<Rune[]>();

            if (options.IncludeUpperCase) charSets.Add(ToUniqueRunes(FilterLookAlike(UpperCaseChars, options.ExcludeLookAlike)));
            if (options.IncludeLowerCase) charSets.Add(ToUniqueRunes(FilterLookAlike(LowerCaseChars, options.ExcludeLookAlike)));
            if (options.IncludeDigits) charSets.Add(ToUniqueRunes(FilterLookAlike(DigitChars, options.ExcludeLookAlike)));
            if (options.IncludeSpecial) charSets.Add(ToUniqueRunes(FilterLookAlike(SpecialChars, options.ExcludeLookAlike)));
            if (options.IncludeBrackets) charSets.Add(ToUniqueRunes(FilterLookAlike(BracketChars, options.ExcludeLookAlike)));

            if (!string.IsNullOrEmpty(options.CustomCharacters))
            {
                charSets.Add(ToUniqueRunes(FilterLookAlike(options.CustomCharacters, options.ExcludeLookAlike)));
            }

            charSets.RemoveAll(set => set.Length == 0);
            if (charSets.Count == 0) throw new ArgumentException("Selezionare almeno un insieme di caratteri.");
            if (options.Length < charSets.Count) throw new ArgumentException("La lunghezza non permette di includere tutte le classi selezionate.");

            Rune[] pool = charSets.SelectMany(set => set).Distinct().ToArray();

            var resultChars = new List<Rune>(options.Length);

            // Ensure at least one character from each active charset
            foreach (var set in charSets)
            {
                if (set.Length > 0 && resultChars.Count < options.Length)
                {
                    int index = RandomNumberGenerator.GetInt32(set.Length);
                    resultChars.Add(set[index]);
                }
            }

            // Fill remaining characters from the entire pool
            while (resultChars.Count < options.Length)
            {
                int index = RandomNumberGenerator.GetInt32(pool.Length);
                resultChars.Add(pool[index]);
            }

            // Cryptographic Fisher-Yates shuffle
            for (int i = resultChars.Count - 1; i > 0; i--)
            {
                int j = RandomNumberGenerator.GetInt32(i + 1);
                (resultChars[i], resultChars[j]) = (resultChars[j], resultChars[i]);
            }

            var result = new StringBuilder();
            foreach (Rune rune in resultChars) result.Append(rune.ToString());
            return result.ToString();
        }

        public static bool IsValidCustomCharacterSet(string? characters)
        {
            if (characters is null) return true;
            ReadOnlySpan<char> remaining = characters.AsSpan();
            while (!remaining.IsEmpty)
            {
                OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune, out int consumed);
                if (status != OperationStatus.Done || Rune.IsControl(rune)) return false;
                remaining = remaining[consumed..];
            }
            return true;
        }

        private static Rune[] ToUniqueRunes(string characters) => characters.EnumerateRunes().Distinct().ToArray();

        public static double CalculateEntropy(string password)
        {
            if (string.IsNullOrEmpty(password))
                return 0.0;

            int poolSize = 0;
            bool hasUpper = false, hasLower = false, hasDigits = false, hasSpecial = false;
            bool hasDifferentCharacters = false;
            char first = password[0];

            foreach (char c in password)
            {
                hasDifferentCharacters |= c != first;
                if (char.IsUpper(c)) hasUpper = true;
                else if (char.IsLower(c)) hasLower = true;
                else if (char.IsDigit(c)) hasDigits = true;
                else hasSpecial = true;
            }

            if (hasUpper) poolSize += 26;
            if (hasLower) poolSize += 26;
            if (hasDigits) poolSize += 10;
            if (hasSpecial) poolSize += 32;

            if (!hasDifferentCharacters) return 0.0;
            // Compatibility name: the UI presents this as a heuristic score, never measured entropy.
            double bits = Math.Log2(poolSize) * password.Length;
            for (int period = 1; period <= password.Length / 2; period++)
                if (password.Length % period == 0 && Enumerable.Range(0, password.Length).All(i => password[i] == password[i % period]))
                { bits = Math.Min(bits, Math.Log2(poolSize) * period); break; }
            double score = Math.Min(100, bits * 100 / 128);
            foreach (string fragment in CommonPasswordFragments)
            {
                if (password.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                    return Math.Round(Math.Min(score, 20), 1);
            }
            return Math.Round(score, 1);
        }

        private static string FilterLookAlike(string input, bool exclude)
        {
            if (!exclude) return input;
            var sb = new StringBuilder();
            foreach (char c in input)
            {
                if (!LookAlikeChars.Contains(c))
                    sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
