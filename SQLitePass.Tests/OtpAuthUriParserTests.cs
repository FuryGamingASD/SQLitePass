using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class OtpAuthUriParserTests
{
    private const string Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    [Fact]
    public void ParsesTotpUriSettingsAndKeePassAlgorithm()
    {
        OtpAuthSettings settings = OtpAuthUriParser.Parse(
            $"otpauth://totp/Example%3Aalice%40example.com?secret={Secret}&issuer=Example&algorithm=SHA256&digits=8&period=60");

        Assert.Equal(OtpAuthKind.TimeBased, settings.Kind);
        Assert.Equal(Secret, settings.Base32Secret);
        Assert.Equal(8, settings.Digits);
        Assert.Equal(60u, settings.PeriodSeconds);
        Assert.Equal("HMAC-SHA-256", settings.KeePassAlgorithm);
        Assert.Equal(0ul, settings.Counter);
    }

    [Fact]
    public void ParsesHotpUriCounterAndDefaultsToSixDigitSha1()
    {
        OtpAuthSettings settings = OtpAuthUriParser.Parse(
            $"otpauth://hotp/Example%3Aalice?secret={Secret}&issuer=Example&counter=9");

        Assert.Equal(OtpAuthKind.CounterBased, settings.Kind);
        Assert.Equal(Secret, settings.Base32Secret);
        Assert.Equal(6, settings.Digits);
        Assert.Equal(30u, settings.PeriodSeconds);
        Assert.Equal("HMAC-SHA-1", settings.KeePassAlgorithm);
        Assert.Equal(9ul, settings.Counter);
    }

    [Theory]
    [InlineData("otpauth://totp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")]
    [InlineData("otpauth://totp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&counter=1")]
    [InlineData("otpauth://hotp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&period=30")]
    [InlineData("otpauth://hotp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&algorithm=SHA256&counter=1")]
    [InlineData("otpauth://hotp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&digits=8&counter=1")]
    [InlineData("otpauth://totp/entry?secret=not-valid-base32")]
    [InlineData("otpauth://totp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&unknown=value")]
    [InlineData("otpauth://totp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&period=0")]
    [InlineData("otpauth://totp/%ZZ?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")]
    [InlineData("otpauth://totp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&digits=9")]
    [InlineData("otpauth://hotp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&counter=18446744073709551615")]
    [InlineData("https://totp/entry?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")]
    public void RejectsUnsupportedOrAmbiguousUriSettings(string uri)
    {
        Assert.Throws<InvalidDataException>(() => OtpAuthUriParser.Parse(uri));
    }
}
