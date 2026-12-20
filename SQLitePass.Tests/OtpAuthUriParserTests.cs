using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class OtpAuthUriParserTests
{
    [Fact]
    public void ParsesTotpUriSettingsAndKeePassAlgorithm()
    {
        OtpAuthSettings settings = OtpAuthUriParser.Parse(
            $"otpauth://totp/Example%3Aalice%40example.com?secret={TestOtpData.Base32Secret}&issuer=Example&algorithm=SHA256&digits=8&period=60");

        Assert.Equal(OtpAuthKind.TimeBased, settings.Kind);
        Assert.Equal(TestOtpData.Base32Secret, settings.Base32Secret);
        Assert.Equal(8, settings.Digits);
        Assert.Equal(60u, settings.PeriodSeconds);
        Assert.Equal("HMAC-SHA-256", settings.KeePassAlgorithm);
        Assert.Equal(0ul, settings.Counter);
    }

    [Fact]
    public void ParsesHotpUriCounterAndDefaultsToSixDigitSha1()
    {
        OtpAuthSettings settings = OtpAuthUriParser.Parse(
            $"otpauth://hotp/Example%3Aalice?secret={TestOtpData.Base32Secret}&issuer=Example&counter=9");

        Assert.Equal(OtpAuthKind.CounterBased, settings.Kind);
        Assert.Equal(TestOtpData.Base32Secret, settings.Base32Secret);
        Assert.Equal(6, settings.Digits);
        Assert.Equal(30u, settings.PeriodSeconds);
        Assert.Equal("HMAC-SHA-1", settings.KeePassAlgorithm);
        Assert.Equal(9ul, settings.Counter);
    }

    [Theory]
    [MemberData(nameof(InvalidUris))]
    public void RejectsUnsupportedOrAmbiguousUriSettings(string uri)
    {
        Assert.Throws<InvalidDataException>(() => OtpAuthUriParser.Parse(uri));
    }

    public static IEnumerable<object[]> InvalidUris
    {
        get
        {
            string secret = TestOtpData.Base32Secret;
            return
            [
                [$"otpauth://totp/entry?secret={secret}&secret={secret}"],
                [$"otpauth://totp/entry?secret={secret}&counter=1"],
                [$"otpauth://hotp/entry?secret={secret}&period=30"],
                [$"otpauth://hotp/entry?secret={secret}&algorithm=SHA256&counter=1"],
                [$"otpauth://hotp/entry?secret={secret}&digits=8&counter=1"],
                ["otpauth://totp/entry?secret=not-valid-base32"],
                [$"otpauth://totp/entry?secret={secret}&unknown=value"],
                [$"otpauth://totp/entry?secret={secret}&period=0"],
                [$"otpauth://totp/%ZZ?secret={secret}"],
                [$"otpauth://totp/entry?secret={secret}&digits=9"],
                [$"otpauth://hotp/entry?secret={secret}&counter=18446744073709551615"],
                [$"https://totp/entry?secret={secret}"]
            ];
        }
    }
}
