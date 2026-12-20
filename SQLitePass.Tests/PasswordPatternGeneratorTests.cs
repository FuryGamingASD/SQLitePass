using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class PasswordPatternGeneratorTests
{
    [Fact]
    public void PatternRepeatProducesTheRequestedDigitCount()
    {
        string generated = Generate("d{4}");
        Assert.Equal(4, generated.Length);
        Assert.All(generated, character => Assert.Contains(character, PasswordGenerator.DigitChars));
    }

    [Theory]
    [InlineData("a", "abcdefghijklmnopqrstuvwxyz0123456789")]
    [InlineData("A", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789")]
    [InlineData("U", "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")]
    [InlineData("d", "0123456789")]
    [InlineData("h", "0123456789abcdef")]
    [InlineData("H", "0123456789ABCDEF")]
    [InlineData("l", "abcdefghijklmnopqrstuvwxyz")]
    [InlineData("L", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz")]
    [InlineData("u", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("v", "aeiou")]
    [InlineData("V", "AEIOUaeiou")]
    [InlineData("Z", "AEIOU")]
    [InlineData("c", "bcdfghjklmnpqrstvwxyz")]
    [InlineData("C", "BCDFGHJKLMNPQRSTVWXYZbcdfghjklmnpqrstvwxyz")]
    [InlineData("z", "BCDFGHJKLMNPQRSTVWXYZ")]
    [InlineData("p", ",.;:")]
    [InlineData("b", "()[]{}<>")]
    [InlineData("s", "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~")]
    [InlineData("S", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~")]
    public void PatternPlaceholdersUseKeePassCharacterSets(string pattern, string characterSet)
    {
        string generated = Generate(pattern);
        Assert.Single(generated);
        Assert.Contains(generated[0], characterSet);
    }

    [Fact]
    public void PatternEscapesPlaceholderCharactersAsLiterals()
    {
        string generated = Generate(@"\H\e\x\:\ H{4}");
        Assert.StartsWith("Hex: ", generated, StringComparison.Ordinal);
        Assert.Equal(9, generated.Length);
        Assert.All(generated[5..], character => Assert.Contains(character, "0123456789ABCDEF"));
        Assert.Equal("d", Generate(@"\d"));
    }

    [Fact]
    public void PatternCustomCharacterSetSupportsIncludesAndExclusions()
    {
        string generated = Generate(@"[d\m\@^\3]{5}", excludeLookAlike: true);
        Assert.Equal(5, generated.Length);
        Assert.All(generated, character => Assert.Contains(character, "012456789m@"));
        Assert.DoesNotContain('3', generated);
    }

    [Fact]
    public void PatternCustomCharacterSetHonorsAmbiguousCharacterExclusion()
    {
        string generated = Generate(@"[d\0\1]{32}", excludeLookAlike: true);
        Assert.Equal(32, generated.Length);
        Assert.DoesNotContain('0', generated);
        Assert.DoesNotContain('1', generated);
        Assert.All(generated, character => Assert.Contains(character, "23456789"));
    }

    [Fact]
    public void PatternSupportsLatin1AndCustomUnicodeScalars()
    {
        string latin1 = Generate("x", excludeLookAlike: false);
        int value = char.ConvertToUtf32(latin1, 0);
        Assert.InRange(value, 0x00A1, 0x00FF);
        Assert.NotEqual(0x00AD, value);

        Assert.Equal("🔑", Generate(@"\🔑"));
    }

    [Fact]
    public void PermutedPatternPreservesTheRequiredCharacterCounts()
    {
        string generated = Generate("uulldd", randomlyPermute: true);
        Assert.Equal(6, generated.Length);
        Assert.Equal(2, generated.Count(char.IsUpper));
        Assert.Equal(2, generated.Count(char.IsLower));
        Assert.Equal(2, generated.Count(char.IsDigit));
    }

    [Fact]
    public void PatternCanGenerateTheMaximumSupportedOutputLength()
    {
        string generated = Generate("H{1024}");
        Assert.Equal(1024, generated.Length);
        Assert.All(generated, character => Assert.Contains(character, "0123456789ABCDEF"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\\")]
    [InlineData("d{0}")]
    [InlineData("d{1025}")]
    [InlineData("{4}")]
    [InlineData("[d")]
    [InlineData("[]")]
    [InlineData("]")]
    [InlineData("d{4")]
    [InlineData("[^d]")]
    public void InvalidPatternsAreRejected(string pattern) =>
        Assert.Throws<ArgumentException>(() => Generate(pattern));

    private static string Generate(string pattern, bool excludeLookAlike = false, bool randomlyPermute = false) =>
        PasswordGenerator.Generate(new PasswordGeneratorOptions
        {
            Length = 6,
            IncludeUpperCase = false,
            IncludeLowerCase = false,
            IncludeDigits = false,
            IncludeSpecial = false,
            IncludeBrackets = false,
            ExcludeLookAlike = excludeLookAlike,
            UsePattern = true,
            Pattern = pattern,
            RandomlyPermutePattern = randomlyPermute
        });
}
