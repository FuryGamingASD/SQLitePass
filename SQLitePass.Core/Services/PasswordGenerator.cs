using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;
using SQLitePass.Core.Services.KeepassQuality;

namespace SQLitePass.Core.Services
{
    public class PasswordGeneratorOptions
    {
        public int Length { get; set; } = 20;
        public bool IncludeUpperCase { get; set; } = true;
        public bool IncludeLowerCase { get; set; } = true;
        public bool IncludeDigits { get; set; } = true;
        public bool IncludeSpecial { get; set; } = true;
        public bool IncludeKeePassSpecial { get; set; }
        public bool IncludeBrackets { get; set; } = false;
        public bool IncludeMinus { get; set; }
        public bool IncludeUnderline { get; set; }
        public bool IncludeSpace { get; set; }
        public bool IncludeLatin1Supplement { get; set; }
        public bool ExcludeLookAlike { get; set; } = true;
        public bool RequireEachClass { get; set; } = true;
        public bool EachCharacterAtMostOnce { get; set; }
        public string CustomCharacters { get; set; } = string.Empty;
        public string ExcludedCharacters { get; set; } = string.Empty;
        public bool UsePattern { get; set; }
        public string Pattern { get; set; } = string.Empty;
        public bool RandomlyPermutePattern { get; set; }

        public PasswordGeneratorOptions Copy() => new()
        {
            Length = Length,
            IncludeUpperCase = IncludeUpperCase,
            IncludeLowerCase = IncludeLowerCase,
            IncludeDigits = IncludeDigits,
            IncludeSpecial = IncludeSpecial,
            IncludeKeePassSpecial = IncludeKeePassSpecial,
            IncludeBrackets = IncludeBrackets,
            IncludeMinus = IncludeMinus,
            IncludeUnderline = IncludeUnderline,
            IncludeSpace = IncludeSpace,
            IncludeLatin1Supplement = IncludeLatin1Supplement,
            ExcludeLookAlike = ExcludeLookAlike,
            RequireEachClass = RequireEachClass,
            EachCharacterAtMostOnce = EachCharacterAtMostOnce,
            CustomCharacters = CustomCharacters ?? string.Empty,
            ExcludedCharacters = ExcludedCharacters ?? string.Empty,
            UsePattern = UsePattern,
            Pattern = Pattern ?? string.Empty,
            RandomlyPermutePattern = RandomlyPermutePattern
        };
    }

    public sealed class PasswordGeneratorProfile
    {
        public string Name { get; set; } = string.Empty;
        public bool UseForNewEntries { get; set; }
        public PasswordGeneratorOptions Options { get; set; } = new();

        public PasswordGeneratorProfile Copy() => new()
        {
            Name = Name,
            UseForNewEntries = UseForNewEntries,
            Options = (Options ?? new PasswordGeneratorOptions()).Copy()
        };

        public static bool TryNormalize(PasswordGeneratorProfile? source, out PasswordGeneratorProfile profile)
        {
            profile = new PasswordGeneratorProfile();
            if (source is null || source.Options is null) return false;
            string name = (source.Name ?? string.Empty).Trim();
            string customCharacters = source.Options.CustomCharacters ?? string.Empty;
            string excludedCharacters = source.Options.ExcludedCharacters ?? string.Empty;
            string pattern = source.Options.Pattern ?? string.Empty;
            if (name.Length is < 1 or > 64 || name.Any(char.IsControl) ||
                source.Options.Length is < 6 or > 64 || customCharacters.Length > 256 || excludedCharacters.Length > 256 || pattern.Length > 4096 ||
                !PasswordGenerator.IsValidCustomCharacterSet(customCharacters) || !PasswordGenerator.IsValidCustomCharacterSet(excludedCharacters) ||
                !PasswordGenerator.IsValidCustomCharacterSet(pattern))
                return false;

            profile = new PasswordGeneratorProfile
            {
                Name = name,
                UseForNewEntries = source.UseForNewEntries,
                Options = source.Options.Copy()
            };
            return true;
        }
    }

    public static class PasswordGenerator
    {
        private const int ExactSamplingMaximumLength = 64;
        public const int MaximumQualityEstimateLength = 1024;
        public const string UpperCaseChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        public const string LowerCaseChars = "abcdefghijklmnopqrstuvwxyz";
        public const string DigitChars = "0123456789";
        public const string SpecialChars = "!@#$%^&*_-+=~|:;,.?";
        public const string KeePassSpecialChars = "!\"#$%&'*+,./:;=?@\\^`|~";
        public const string BracketChars = "()[]{}<>";
        public const string LookAlikeChars = "Il1O0|";
        public static readonly string Latin1SupplementChars = string.Concat(Enumerable.Range(0x00A1, 0x00FF - 0x00A1 + 1)
            .Where(value => value != 0x00AD).Select(value => new Rune(value).ToString()));
        private static readonly string[] CommonPasswordFragments =
            ["password", "qwerty", "123456", "abcdef", "letmein", "admin", "welcome", "ciao", "iloveyou"];
        public static string Generate(PasswordGeneratorOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            string excludedCharacters = options.ExcludedCharacters ?? string.Empty;
            if (excludedCharacters.Length > 256 || !IsValidCustomCharacterSet(excludedCharacters))
                throw new ArgumentException("L'insieme dei caratteri da escludere non è valido o supera 256 unità UTF-16.", nameof(options));
            if (options.UsePattern)
                return PasswordPatternGenerator.Generate(options.Pattern, options.ExcludeLookAlike,
                    options.RandomlyPermutePattern, excludedCharacters, options.EachCharacterAtMostOnce);
            if (options.Length is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(options), "La lunghezza deve essere tra 1 e 1024 caratteri.");
            if (!IsValidCustomCharacterSet(options.CustomCharacters)) throw new ArgumentException("L'insieme personalizzato contiene caratteri di controllo o Unicode non valido.", nameof(options));

            var charSets = new List<Rune[]>();

            if (options.IncludeUpperCase) charSets.Add(ToUniqueRunes(FilterLookAlike(UpperCaseChars, options.ExcludeLookAlike)));
            if (options.IncludeLowerCase) charSets.Add(ToUniqueRunes(FilterLookAlike(LowerCaseChars, options.ExcludeLookAlike)));
            if (options.IncludeDigits) charSets.Add(ToUniqueRunes(FilterLookAlike(DigitChars, options.ExcludeLookAlike)));
            if (options.IncludeSpecial) charSets.Add(ToUniqueRunes(FilterLookAlike(SpecialChars, options.ExcludeLookAlike)));
            if (options.IncludeKeePassSpecial) charSets.Add(ToUniqueRunes(FilterLookAlike(KeePassSpecialChars, options.ExcludeLookAlike)));
            if (options.IncludeBrackets) charSets.Add(ToUniqueRunes(FilterLookAlike(BracketChars, options.ExcludeLookAlike)));
            if (options.IncludeMinus) charSets.Add([new Rune('-')]);
            if (options.IncludeUnderline) charSets.Add([new Rune('_')]);
            if (options.IncludeSpace) charSets.Add([new Rune(' ')]);
            if (options.IncludeLatin1Supplement) charSets.Add(ToUniqueRunes(Latin1SupplementChars));

            if (!string.IsNullOrEmpty(options.CustomCharacters))
            {
                charSets.Add(ToUniqueRunes(FilterLookAlike(options.CustomCharacters, options.ExcludeLookAlike)));
            }

            charSets.RemoveAll(set => set.Length == 0);
            HashSet<Rune> excluded = excludedCharacters.EnumerateRunes().ToHashSet();
            if (excluded.Count > 0)
            {
                charSets = charSets.Select(set => set.Where(character => !excluded.Contains(character)).ToArray()).ToList();
                if (options.RequireEachClass && charSets.Any(set => set.Length == 0))
                    throw new ArgumentException("I caratteri esclusi rendono vuota una classe selezionata.", nameof(options));
                charSets.RemoveAll(set => set.Length == 0);
            }
            if (charSets.Count == 0) throw new ArgumentException("Selezionare almeno un insieme di caratteri.");
            Rune[] pool = charSets.SelectMany(set => set).Distinct().ToArray();
            Rune[][] requiredSets = RequiredSets(charSets, pool, options.RequireEachClass);
            CharacterGroup[] groups = BuildCharacterGroups(requiredSets, pool);
            int requiredMask = (1 << requiredSets.Length) - 1;
            Rune[] resultChars;
            if (options.EachCharacterAtMostOnce)
                resultChars = GenerateUniqueUniform(options.Length, groups, requiredMask);
            else
                resultChars = options.Length <= ExactSamplingMaximumLength
                    ? GenerateExactlyUniform(options.Length, groups, requiredMask)
                    : GenerateByRejection(options.Length, pool, groups, requiredMask);

            var result = new StringBuilder();
            foreach (Rune rune in resultChars) result.Append(rune.ToString());
            return result.ToString();
        }

        public static string? GenerateForNewEntry(IEnumerable<PasswordGeneratorProfile> profiles)
        {
            ArgumentNullException.ThrowIfNull(profiles);
            PasswordGeneratorProfile? profile = profiles.LastOrDefault(candidate => candidate.UseForNewEntries);
            return profile is null ? null : Generate(profile.Options);
        }

        public static bool TryDeriveOptionsFromPreviousPassword(string? previousPassword,
            out PasswordGeneratorOptions options)
        {
            options = new PasswordGeneratorOptions();
            if (string.IsNullOrEmpty(previousPassword) || !IsValidCustomCharacterSet(previousPassword)) return false;

            int previousLength = 0;
            foreach (Rune _ in previousPassword.EnumerateRunes()) previousLength++;
            if (previousLength is < 1 or > 1024) return false;

            options = new PasswordGeneratorOptions
            {
                IncludeUpperCase = false,
                IncludeLowerCase = false,
                IncludeDigits = false,
                IncludeSpecial = false,
                IncludeKeePassSpecial = false,
                IncludeBrackets = false,
                IncludeMinus = false,
                IncludeUnderline = false,
                IncludeSpace = false,
                IncludeLatin1Supplement = false
            };
            var derivedCharacters = new List<Rune>();
            var addedCharacters = new HashSet<Rune>();
            HashSet<Rune> upperCase = UpperCaseChars.EnumerateRunes().ToHashSet();
            HashSet<Rune> lowerCase = LowerCaseChars.EnumerateRunes().ToHashSet();
            HashSet<Rune> digits = DigitChars.EnumerateRunes().ToHashSet();
            HashSet<Rune> special = KeePassSpecialChars.EnumerateRunes().ToHashSet();
            HashSet<Rune> brackets = "[]{}()<>".EnumerateRunes().ToHashSet();

            foreach (Rune character in previousPassword.EnumerateRunes())
            {
                if (upperCase.Contains(character)) options.IncludeUpperCase = true;
                else if (lowerCase.Contains(character)) options.IncludeLowerCase = true;
                else if (digits.Contains(character)) options.IncludeDigits = true;
                else if (special.Contains(character)) options.IncludeKeePassSpecial = true;
                else if (character.Value == ' ') options.IncludeSpace = true;
                else if (character.Value == '-') options.IncludeMinus = true;
                else if (character.Value == '_') options.IncludeUnderline = true;
                else if (brackets.Contains(character)) options.IncludeBrackets = true;
                else if (character.Value is >= 0x00A1 and <= 0x00FF && character.Value != 0x00AD)
                    options.IncludeLatin1Supplement = true;
                else Add(character);
            }

            options.Length = previousLength;
            options.ExcludeLookAlike = false;
            options.RequireEachClass = false;
            options.CustomCharacters = string.Concat(derivedCharacters.Select(character => character.ToString()));
            return derivedCharacters.Count > 0 || options.IncludeUpperCase || options.IncludeLowerCase || options.IncludeDigits ||
                options.IncludeSpecial || options.IncludeKeePassSpecial || options.IncludeBrackets || options.IncludeMinus ||
                options.IncludeUnderline || options.IncludeSpace || options.IncludeLatin1Supplement;

            void Add(Rune character)
            {
                if (addedCharacters.Add(character)) derivedCharacters.Add(character);
            }
        }

        private static Rune[] GenerateExactlyUniform(int length, CharacterGroup[] groups, int requiredMask)
        {
            BigInteger[,] completions = BuildCompletionCounts(length, groups, requiredMask);
            if (completions[length, 0].IsZero)
                throw new ArgumentException("La lunghezza non permette di includere tutte le classi selezionate.");

            var result = new Rune[length];
            int coveredMask = 0;
            for (int position = 0; position < length; position++)
            {
                int remaining = length - position;
                BigInteger choice = GetRandomBelow(completions[remaining, coveredMask]);
                bool selected = false;
                foreach (CharacterGroup group in groups)
                {
                    int nextMask = coveredMask | group.MembershipMask;
                    BigInteger weight = completions[remaining - 1, nextMask] * group.Characters.Length;
                    if (choice >= weight)
                    {
                        choice -= weight;
                        continue;
                    }

                    result[position] = group.Characters[RandomNumberGenerator.GetInt32(group.Characters.Length)];
                    coveredMask = nextMask;
                    selected = true;
                    break;
                }
                if (!selected) throw new InvalidOperationException("The password generator could not select a valid character.");
            }
            if (coveredMask != requiredMask) throw new InvalidOperationException("The password generator returned an incomplete character set.");
            return result;
        }

        private static Rune[] GenerateByRejection(int length, Rune[] pool, CharacterGroup[] groups, int requiredMask)
        {
            while (true)
            {
                var candidate = new Rune[length];
                int coveredMask = 0;
                for (int index = 0; index < candidate.Length; index++)
                {
                    Rune character = pool[RandomNumberGenerator.GetInt32(pool.Length)];
                    candidate[index] = character;
                    coveredMask |= MembershipMask(character, groups);
                }
                if (coveredMask == requiredMask) return candidate;
            }
        }

        private static Rune[] GenerateUniqueUniform(int length, CharacterGroup[] groups, int requiredMask)
        {
            int[] availableCounts = groups.Select(group => group.Characters.Length).ToArray();
            int poolSize = availableCounts.Sum();
            if (length > poolSize)
                throw new ArgumentException("La lunghezza supera il numero di caratteri distinti disponibili.");

            BigInteger[,] permutations = BuildPermutationCounts(poolSize, length);
            var availableCharacters = groups.Select(group => new List<Rune>(group.Characters)).ToArray();
            var result = new Rune[length];
            int coveredMask = 0;

            for (int position = 0; position < length; position++)
            {
                int remaining = length - position - 1;
                int requiredAfterSelection = requiredMask & ~coveredMask;
                Dictionary<int, int> allowedCounts = BuildAllowedCounts(groups, availableCounts, requiredAfterSelection);
                var candidateGroups = new List<(int Index, BigInteger Weight)>();
                BigInteger totalWeight = BigInteger.Zero;

                for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++)
                {
                    int groupCount = availableCounts[groupIndex];
                    if (groupCount == 0) continue;

                    int nextCovered = coveredMask | groups[groupIndex].MembershipMask;
                    int stillRequired = requiredMask & ~nextCovered;
                    BigInteger completions = CountUniqueCompletions(
                        remaining, groups, stillRequired, groupIndex, allowedCounts, permutations);
                    BigInteger weight = completions * groupCount;
                    if (weight.IsZero) continue;
                    candidateGroups.Add((groupIndex, weight));
                    totalWeight += weight;
                }

                if (totalWeight.IsZero)
                    throw new ArgumentException("Non esiste una password univoca che soddisfi le classi selezionate.");

                BigInteger choice = GetRandomBelow(totalWeight);
                int selectedGroup = -1;
                foreach ((int groupIndex, BigInteger weight) in candidateGroups)
                {
                    if (choice < weight)
                    {
                        selectedGroup = groupIndex;
                        break;
                    }
                    choice -= weight;
                }
                if (selectedGroup < 0) throw new InvalidOperationException("The password generator could not select a unique character group.");

                List<Rune> characters = availableCharacters[selectedGroup];
                int selectedCharacter = RandomNumberGenerator.GetInt32(characters.Count);
                result[position] = characters[selectedCharacter];
                characters.RemoveAt(selectedCharacter);
                availableCounts[selectedGroup]--;
                coveredMask |= groups[selectedGroup].MembershipMask;
            }

            if (coveredMask != requiredMask) throw new InvalidOperationException("The password generator returned an incomplete character set.");
            return result;
        }

        private static CharacterGroup[] BuildCharacterGroups(IReadOnlyList<Rune[]> charSets, IReadOnlyList<Rune> pool)
        {
            var grouped = new Dictionary<int, List<Rune>>();
            foreach (Rune character in pool)
            {
                int mask = 0;
                for (int index = 0; index < charSets.Count; index++)
                    if (charSets[index].Contains(character)) mask |= 1 << index;
                if (!grouped.TryGetValue(mask, out List<Rune>? characters))
                    grouped.Add(mask, characters = []);
                characters.Add(character);
            }
            return grouped.Select(pair => new CharacterGroup(pair.Key, pair.Value.ToArray())).ToArray();
        }

        private static int MembershipMask(Rune character, IReadOnlyList<CharacterGroup> groups)
        {
            foreach (CharacterGroup group in groups)
                if (group.Characters.Contains(character)) return group.MembershipMask;
            return 0;
        }

        private static BigInteger[,] BuildCompletionCounts(int length, IReadOnlyList<CharacterGroup> groups, int requiredMask)
        {
            var completions = new BigInteger[length + 1, requiredMask + 1];
            for (int covered = 0; covered <= requiredMask; covered++)
                completions[0, covered] = covered == requiredMask ? BigInteger.One : BigInteger.Zero;

            for (int remaining = 1; remaining <= length; remaining++)
            {
                for (int covered = 0; covered <= requiredMask; covered++)
                {
                    BigInteger count = BigInteger.Zero;
                    foreach (CharacterGroup group in groups)
                        count += completions[remaining - 1, covered | group.MembershipMask] * group.Characters.Length;
                    completions[remaining, covered] = count;
                }
            }
            return completions;
        }

        private static BigInteger[,] BuildPermutationCounts(int maximumCharacters, int maximumLength)
        {
            var permutations = new BigInteger[maximumCharacters + 1, maximumLength + 1];
            for (int available = 0; available <= maximumCharacters; available++)
            {
                permutations[available, 0] = BigInteger.One;
                for (int length = 1; length <= Math.Min(available, maximumLength); length++)
                    permutations[available, length] = permutations[available, length - 1] * (available - length + 1);
            }
            return permutations;
        }

        private static Dictionary<int, int> BuildAllowedCounts(CharacterGroup[] groups, int[] availableCounts, int requiredMask)
        {
            var result = new Dictionary<int, int>();
            foreach (int missingMask in EnumerateSubsets(requiredMask))
            {
                int allowed = 0;
                for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++)
                    if ((groups[groupIndex].MembershipMask & missingMask) == 0) allowed += availableCounts[groupIndex];
                result.Add(missingMask, allowed);
            }
            return result;
        }

        private static BigInteger CountUniqueCompletions(int length, CharacterGroup[] groups,
            int requiredMask, int removedGroupIndex, IReadOnlyDictionary<int, int> allowedCounts, BigInteger[,] permutations)
        {
            BigInteger total = BigInteger.Zero;
            foreach (int missingMask in EnumerateSubsets(requiredMask))
            {
                int allowed = allowedCounts[missingMask];
                if (removedGroupIndex >= 0 && (groups[removedGroupIndex].MembershipMask & missingMask) == 0)
                    allowed--;
                if (allowed < length) continue;
                BigInteger count = permutations[allowed, length];
                total += (System.Numerics.BitOperations.PopCount((uint)missingMask) & 1) == 0 ? count : -count;
            }
            return total;
        }

        private static int[] EnumerateSubsets(int mask)
        {
            var result = new List<int>();
            for (int subset = mask; ; subset = (subset - 1) & mask)
            {
                result.Add(subset);
                if (subset == 0) return result.ToArray();
            }
        }

        private static BigInteger GetRandomBelow(BigInteger exclusiveUpperBound)
        {
            if (exclusiveUpperBound <= BigInteger.Zero) throw new ArgumentOutOfRangeException(nameof(exclusiveUpperBound));
            if (exclusiveUpperBound == BigInteger.One) return BigInteger.Zero;

            int bitLength = checked((int)(exclusiveUpperBound - BigInteger.One).GetBitLength());
            int byteLength = (bitLength + 7) / 8;
            int unusedBits = byteLength * 8 - bitLength;
            byte[] bytes = new byte[byteLength];
            try
            {
                while (true)
                {
                    RandomNumberGenerator.Fill(bytes);
                    bytes[0] &= (byte)(0xFF >> unusedBits);
                    var sample = new BigInteger(bytes, isUnsigned: true, isBigEndian: true);
                    if (sample < exclusiveUpperBound) return sample;
                }
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }

        internal static BigInteger CountValidStrings(IReadOnlyList<string> charSets, int length, bool requireEachSet = true,
            bool uniqueCharacters = false)
        {
            ArgumentNullException.ThrowIfNull(charSets);
            if (length is < 0 or > 1024) throw new ArgumentOutOfRangeException(nameof(length));
            Rune[][] sets = charSets.Select(ToUniqueRunes).Where(set => set.Length > 0).ToArray();
            if (sets.Length == 0) return BigInteger.Zero;
            Rune[] pool = sets.SelectMany(set => set).Distinct().ToArray();
            Rune[][] requiredSets = RequiredSets(sets, pool, requireEachSet);
            int requiredMask = (1 << requiredSets.Length) - 1;
            CharacterGroup[] groups = BuildCharacterGroups(requiredSets, pool);
            if (uniqueCharacters) return CountUniqueValidStrings(length, groups, requiredMask);
            return BuildCompletionCounts(length, groups, requiredMask)[length, 0];
        }

        private static BigInteger CountUniqueValidStrings(int length, CharacterGroup[] groups, int requiredMask)
        {
            int poolSize = groups.Sum(group => group.Characters.Length);
            if (length > poolSize) return BigInteger.Zero;
            int[] availableCounts = groups.Select(group => group.Characters.Length).ToArray();
            BigInteger[,] permutations = BuildPermutationCounts(poolSize, length);
            Dictionary<int, int> allowedCounts = BuildAllowedCounts(groups, availableCounts, requiredMask);
            return CountUniqueCompletions(length, groups, requiredMask, -1, allowedCounts, permutations);
        }

        private static Rune[][] RequiredSets(IReadOnlyList<Rune[]> charSets, Rune[] pool, bool requireEachSet) =>
            requireEachSet ? charSets.ToArray() : [pool];

        private sealed record CharacterGroup(int MembershipMask, Rune[] Characters);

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

        /// <summary>Returns KeePass-compatible estimated password strength in bits.</summary>
        public static uint EstimateQualityBits(string? password)
        {
            if (string.IsNullOrEmpty(password))
                return 0;
            if (password.Length > MaximumQualityEstimateLength)
                throw new ArgumentOutOfRangeException(nameof(password),
                    $"Quality estimation is limited to {MaximumQualityEstimateLength} UTF-16 code units.");

            char[] characters = password.ToCharArray();
            try
            {
                return KeePassQualityEstimator.EstimatePasswordBits(characters);
            }
            finally { CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(characters.AsSpan())); }
        }

        /// <summary>Returns the legacy approximate score from 0 to 100 for source compatibility.</summary>
        public static double CalculateEntropy(string password)
        {
            if (string.IsNullOrEmpty(password)) return 0;

            int poolSize = 0;
            bool hasUpper = false, hasLower = false, hasDigits = false, hasSpecial = false;
            bool hasDifferentCharacters = false;
            char first = password[0];
            foreach (char character in password)
            {
                hasDifferentCharacters |= character != first;
                if (char.IsUpper(character)) hasUpper = true;
                else if (char.IsLower(character)) hasLower = true;
                else if (char.IsDigit(character)) hasDigits = true;
                else hasSpecial = true;
            }

            if (hasUpper) poolSize += 26;
            if (hasLower) poolSize += 26;
            if (hasDigits) poolSize += 10;
            if (hasSpecial) poolSize += 32;
            if (!hasDifferentCharacters) return 0;

            double bits = Math.Log2(poolSize) * password.Length;
            for (int period = 1; period <= password.Length / 2; period++)
            {
                if (password.Length % period != 0 || !Enumerable.Range(0, password.Length)
                        .All(index => password[index] == password[index % period])) continue;
                bits = Math.Min(bits, Math.Log2(poolSize) * period);
                break;
            }

            double score = Math.Min(100, bits * 100 / 128);
            foreach (string fragment in CommonPasswordFragments)
                if (password.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                    return Math.Round(Math.Min(score, 20), 1);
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
