using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace SQLitePass.Core.Services;

internal static class PasswordPatternGenerator
{
    private const int MaximumOutputLength = 1024;
    private const string PrintableSpecialChars = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";
    private static readonly string Upper = PasswordGenerator.UpperCaseChars;
    private static readonly string Lower = PasswordGenerator.LowerCaseChars;
    private static readonly string Digits = PasswordGenerator.DigitChars;
    private static readonly string HexLower = "0123456789abcdef";
    private static readonly string HexUpper = "0123456789ABCDEF";
    private static readonly string LowerVowels = "aeiou";
    private static readonly string UpperVowels = "AEIOU";
    private static readonly string LowerConsonants = "bcdfghjklmnpqrstvwxyz";
    private static readonly string UpperConsonants = "BCDFGHJKLMNPQRSTVWXYZ";

    public static string Generate(string? pattern, bool excludeLookAlike, bool randomlyPermute,
        string excludedCharacters, bool eachCharacterAtMostOnce)
    {
        if (string.IsNullOrEmpty(pattern) || pattern.Length > 4096)
            throw InvalidPattern();

        HashSet<Rune> excluded = excludedCharacters.EnumerateRunes().ToHashSet();
        var parts = Parse(pattern, excludeLookAlike, excluded);
        if (parts.Count is < 1 or > MaximumOutputLength) throw InvalidPattern();
        var generated = new Rune[parts.Count];
        var used = eachCharacterAtMostOnce ? new HashSet<Rune>() : null;
        for (int index = 0; index < parts.Count; index++)
        {
            Rune[] choices = parts[index].Choices;
            if (used is null)
            {
                generated[index] = choices[RandomNumberGenerator.GetInt32(choices.Length)];
                continue;
            }

            Rune[] unusedChoices = choices.Where(character => !used.Contains(character)).ToArray();
            if (unusedChoices.Length == 0)
                throw new ArgumentException("Il pattern non offre abbastanza caratteri distinti per applicare il vincolo di unicità.");
            Rune selected = unusedChoices[RandomNumberGenerator.GetInt32(unusedChoices.Length)];
            generated[index] = selected;
            used.Add(selected);
        }

        if (randomlyPermute)
        {
            for (int index = generated.Length - 1; index > 0; index--)
            {
                int other = RandomNumberGenerator.GetInt32(index + 1);
                (generated[index], generated[other]) = (generated[other], generated[index]);
            }
        }

        var result = new StringBuilder();
        foreach (Rune rune in generated) result.Append(rune.ToString());
        return result.ToString();
    }

    private static List<PatternPart> Parse(string pattern, bool excludeLookAlike, HashSet<Rune> excluded)
    {
        var parts = new List<PatternPart>();
        int position = 0;
        while (position < pattern.Length)
        {
            Rune rune = ReadRune(pattern, ref position);
            switch (rune.Value)
            {
                case '\\':
                    AddLiteral(parts, ReadRune(pattern, ref position), excluded);
                    break;
                case '[':
                    AddPlaceholder(parts, ParseCustomSet(pattern, ref position, excludeLookAlike, excluded));
                    break;
                case ']':
                    throw InvalidPattern();
                case '{':
                    RepeatPrevious(parts, pattern, ref position);
                    break;
                case '}':
                    throw InvalidPattern();
                default:
                    if (TryGetPlaceholder(rune, excludeLookAlike, excluded, out Rune[] choices)) AddPlaceholder(parts, choices);
                    else AddLiteral(parts, rune, excluded);
                    break;
            }
        }
        return parts;
    }

    private static Rune[] ParseCustomSet(string pattern, ref int position, bool excludeLookAlike, HashSet<Rune> excluded)
    {
        var characters = new HashSet<Rune>();
        bool closed = false;
        while (position < pattern.Length)
        {
            Rune rune = ReadRune(pattern, ref position);
            if (rune.Value == ']')
            {
                closed = true;
                break;
            }
            if (rune.Value == '^')
            {
                if (position >= pattern.Length) throw InvalidPattern();
                Rune removed = ReadRune(pattern, ref position);
                Rune[] toRemove = removed.Value == '\\'
                    ? [ReadRune(pattern, ref position)]
                    : TryGetPlaceholder(removed, excludeLookAlike, excluded, out Rune[] excludedChoices)
                        ? excludedChoices
                        : [removed];
                characters.ExceptWith(toRemove);
                continue;
            }
            if (rune.Value == '\\')
            {
                characters.Add(ReadRune(pattern, ref position));
                continue;
            }
            if (TryGetPlaceholder(rune, excludeLookAlike, excluded, out Rune[] choices)) characters.UnionWith(choices);
            else characters.Add(rune);
        }

        if (!closed || characters.Count == 0) throw InvalidPattern();
        return FilterAndDeduplicate(characters, excludeLookAlike, excluded);
    }

    private static void RepeatPrevious(List<PatternPart> parts, string pattern, ref int position)
    {
        if (parts.Count == 0 || !parts[^1].IsPlaceholder) throw InvalidPattern();
        int count = 0;
        int digitsStart = position;
        while (position < pattern.Length && pattern[position] is >= '0' and <= '9')
        {
            int digit = pattern[position] - '0';
            if (count > (MaximumOutputLength - digit) / 10) throw InvalidPattern();
            count = count * 10 + digit;
            if (count > MaximumOutputLength) throw InvalidPattern();
            position++;
        }
        if (position == digitsStart || position >= pattern.Length || pattern[position] != '}' || count < 1)
            throw InvalidPattern();
        position++;
        int additional = count - 1;
        if (parts.Count + additional > MaximumOutputLength) throw InvalidPattern();
        PatternPart previous = parts[^1];
        for (int index = 0; index < additional; index++) parts.Add(previous);
    }

    private static void AddPlaceholder(List<PatternPart> parts, Rune[] choices)
    {
        if (choices.Length == 0 || parts.Count >= MaximumOutputLength) throw InvalidPattern();
        parts.Add(new PatternPart(true, choices));
    }

    private static void AddLiteral(List<PatternPart> parts, Rune literal, HashSet<Rune> excluded)
    {
        if (Rune.IsControl(literal) || excluded.Contains(literal) || parts.Count >= MaximumOutputLength) throw InvalidPattern();
        parts.Add(new PatternPart(false, [literal]));
    }

    private static bool TryGetPlaceholder(Rune placeholder, bool excludeLookAlike, HashSet<Rune> excluded, out Rune[] choices)
    {
        string? characterSet = placeholder.Value switch
        {
            'a' => Lower + Digits,
            'A' => Upper + Lower + Digits,
            'U' => Upper + Digits,
            'd' => Digits,
            'h' => HexLower,
            'H' => HexUpper,
            'l' => Lower,
            'L' => Upper + Lower,
            'u' => Upper,
            'v' => LowerVowels,
            'V' => UpperVowels + LowerVowels,
            'Z' => UpperVowels,
            'c' => LowerConsonants,
            'C' => UpperConsonants + LowerConsonants,
            'z' => UpperConsonants,
            'p' => ",.;:",
            'b' => PasswordGenerator.BracketChars,
            's' => PrintableSpecialChars,
            'S' => Upper + Lower + Digits + PrintableSpecialChars,
            'x' => null,
            _ => null
        };

        if (placeholder.Value == 'x')
        {
            var latin1 = new List<Rune>();
            for (int value = 0x00A1; value <= 0x00FF; value++)
                if (value != 0x00AD) latin1.Add(new Rune(value));
            choices = FilterAndDeduplicate(latin1, excludeLookAlike, excluded);
            return true;
        }
        if (characterSet is null)
        {
            choices = [];
            return false;
        }
        choices = FilterAndDeduplicate(characterSet.EnumerateRunes(), excludeLookAlike, excluded);
        return true;
    }

    private static Rune[] FilterAndDeduplicate(IEnumerable<Rune> characters, bool excludeLookAlike, HashSet<Rune> excluded)
    {
        HashSet<Rune> ambiguous = excludeLookAlike
            ? PasswordGenerator.LookAlikeChars.EnumerateRunes().ToHashSet()
            : new HashSet<Rune>();
        return characters.Where(rune => !excluded.Contains(rune) && (!excludeLookAlike || !ambiguous.Contains(rune)))
            .Distinct().ToArray();
    }

    private static Rune ReadRune(string text, ref int position)
    {
        if (position >= text.Length) throw InvalidPattern();
        OperationStatus status = Rune.DecodeFromUtf16(text.AsSpan(position), out Rune rune, out int consumed);
        if (status != OperationStatus.Done || Rune.IsControl(rune)) throw InvalidPattern();
        position += consumed;
        return rune;
    }

    private static ArgumentException InvalidPattern() => new("Il pattern del generatore non è valido o supera 1024 caratteri generati.");

    private sealed record PatternPart(bool IsPlaceholder, Rune[] Choices);
}
