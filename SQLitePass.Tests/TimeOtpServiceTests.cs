using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class TimeOtpServiceTests
{
    [Theory]
    [InlineData("HMAC-SHA-1", "12345678901234567890", "94287082")]
    [InlineData("HMAC-SHA-256", "12345678901234567890123456789012", "46119246")]
    [InlineData("HMAC-SHA-512", "1234567890123456789012345678901234567890123456789012345678901234", "90693936")]
    public void GeneratesRfc6238TestVectorsForKeePassTimeOtpFields(string algorithm, string utf8Secret, string expected)
    {
        var entry = CreateEntry("TimeOtp-Secret", utf8Secret);
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Length", Value = "8" });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Period", Value = "30" });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Algorithm", Value = algorithm });

        TimeOtpCode code = TimeOtpService.Generate(entry, DateTimeOffset.FromUnixTimeSeconds(59));

        Assert.Equal(expected, code.Value);
        Assert.Equal(1, code.SecondsRemaining);
        Assert.Equal(TimeSpan.FromSeconds(1), code.TimeUntilExpiry);
    }

    [Theory]
    [InlineData("TimeOtp-Secret", "12345678901234567890")]
    [InlineData("TimeOtp-Secret-Hex", "3132333435363738393031323334353637383930")]
    [InlineData("TimeOtp-Secret-Base32", "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")]
    [InlineData("TimeOtp-Secret-Base64", "MTIzNDU2Nzg5MDEyMzQ1Njc4OTA=")]
    public void SupportsAllKeePassSecretEncodings(string key, string value)
    {
        var entry = CreateEntry(key, value);

        Assert.Equal("755224", TimeOtpService.Generate(entry, DateTimeOffset.UnixEpoch).Value);
    }

    [Fact]
    public void TimestepExpiryIncludesSubsecondClockPosition()
    {
        var entry = CreateEntry("TimeOtp-Secret", "12345678901234567890");

        TimeOtpCode code = TimeOtpService.Generate(entry,
            DateTimeOffset.FromUnixTimeSeconds(59).AddMilliseconds(900));

        Assert.Equal(1, code.SecondsRemaining);
        Assert.Equal(TimeSpan.FromMilliseconds(100), code.TimeUntilExpiry);
    }

    [Fact]
    public void SupportsKeePassUnsigned32BitPeriodLimit()
    {
        var entry = CreateEntry("TimeOtp-Secret", "12345678901234567890");
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Period", Value = uint.MaxValue.ToString() });

        TimeOtpCode code = TimeOtpService.Generate(entry, DateTimeOffset.UnixEpoch);

        Assert.Equal((long)uint.MaxValue, code.SecondsRemaining);
        Assert.Equal(TimeSpan.FromSeconds(uint.MaxValue), code.TimeUntilExpiry);
    }

    [Fact]
    public void RejectsMissingAmbiguousUnprotectedAndInvalidSecrets()
    {
        Assert.Throws<InvalidDataException>(() => TimeOtpService.Generate(new PwEntry()));

        var duplicate = CreateEntry("TimeOtp-Secret-Base32", "GEZDGNBVGY3TQOJQ");
        duplicate.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Secret", Value = "secret", IsProtected = true });
        Assert.Throws<InvalidDataException>(() => TimeOtpService.Generate(duplicate));

        var unprotected = CreateEntry("TimeOtp-Secret", "secret", isProtected: false);
        Assert.Throws<InvalidDataException>(() => TimeOtpService.Generate(unprotected));

        var invalidBase32 = CreateEntry("TimeOtp-Secret-Base32", "ABC!");
        Assert.Throws<InvalidDataException>(() => TimeOtpService.Generate(invalidBase32));

        var invalidBase32Padding = CreateEntry("TimeOtp-Secret-Base32", "MY=====");
        Assert.Throws<InvalidDataException>(() => TimeOtpService.Generate(invalidBase32Padding));

        var invalidBase32TrailingBits = CreateEntry("TimeOtp-Secret-Base32", "MZ");
        Assert.Throws<InvalidDataException>(() => TimeOtpService.Generate(invalidBase32TrailingBits));
    }

    [Theory]
    [InlineData("TimeOtp-Length", "9")]
    [InlineData("TimeOtp-Period", "0")]
    [InlineData("TimeOtp-Algorithm", "HMAC-MD5")]
    public void RejectsUnsupportedConfiguration(string key, string value)
    {
        var entry = CreateEntry("TimeOtp-Secret", "synthetic secret");
        entry.CustomFields.Add(new PwCustomField { Key = key, Value = value });
        Assert.Throws<InvalidDataException>(() => TimeOtpService.Generate(entry));
    }

    [Fact]
    public void AutoTypeSupportsKeePassTimeOtpPlaceholder()
    {
        var entry = CreateEntry("TimeOtp-Secret-Base32", "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");
        entry.AutoTypeSequence = "{TIMEOTP}{ENTER}";

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);
        try
        {
            Assert.Collection(steps,
                step => Assert.Matches("^\\d{6}$", step.Text),
                step => Assert.Equal(("", (ushort)13, 0), (step.Text, step.Key, step.DelayMilliseconds)));
        }
        finally
        {
            foreach (var step in steps) step.ClearSensitiveText();
        }
    }

    private static PwEntry CreateEntry(string key, string value, bool isProtected = true)
    {
        var entry = new PwEntry();
        entry.CustomFields.Add(new PwCustomField { Key = key, Value = value, IsProtected = isProtected });
        return entry;
    }
}
