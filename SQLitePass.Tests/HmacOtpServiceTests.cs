using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class HmacOtpServiceTests
{
    [Theory]
    [InlineData("0", "755224")]
    [InlineData("1", "287082")]
    [InlineData("2", "359152")]
    [InlineData("3", "969429")]
    [InlineData("4", "338314")]
    [InlineData("5", "254676")]
    [InlineData("6", "287922")]
    [InlineData("7", "162583")]
    [InlineData("8", "399871")]
    [InlineData("9", "520489")]
    public void GeneratesRfc4226VectorsAndReturnsNextCounter(string counter, string expected)
    {
        var entry = CreateEntry("HmacOtp-Secret", "12345678901234567890");
        entry.CustomFields.Add(new PwCustomField { Key = "HmacOtp-Counter", Value = counter });

        HmacOtpGeneration generated = HmacOtpService.GenerateNext(entry);

        Assert.Equal(expected, generated.Value);
        Assert.Equal(ulong.Parse(counter), generated.UsedCounter);
        Assert.Equal(ulong.Parse(counter) + 1, generated.NextCounter);
        Assert.Equal(counter, entry.CustomFields.Single(field => field.Key == "HmacOtp-Counter").Value);
    }

    [Fact]
    public void DefaultsMissingCounterToZeroAndAcceptsKeePassBase32Secret()
    {
        var entry = CreateEntry("HmacOtp-Secret-Base32", "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");

        HmacOtpGeneration generated = HmacOtpService.GenerateNext(entry);

        Assert.Equal("755224", generated.Value);
        Assert.Equal(0UL, generated.UsedCounter);
        Assert.Equal(1UL, generated.NextCounter);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("18446744073709551616")]
    [InlineData("not-a-counter")]
    public void RejectsInvalidCounterValues(string counter)
    {
        var entry = CreateEntry("HmacOtp-Secret", "12345678901234567890");
        entry.CustomFields.Add(new PwCustomField { Key = "HmacOtp-Counter", Value = counter });

        Assert.Throws<InvalidDataException>(() => HmacOtpService.GenerateNext(entry));
    }

    [Fact]
    public void RejectsCounterThatCannotBeAdvancedAndUnprotectedSecret()
    {
        var maximum = CreateEntry("HmacOtp-Secret", "12345678901234567890");
        maximum.CustomFields.Add(new PwCustomField { Key = "HmacOtp-Counter", Value = ulong.MaxValue.ToString() });
        Assert.Throws<InvalidDataException>(() => HmacOtpService.GenerateNext(maximum));
        Assert.Throws<InvalidDataException>(() => HmacOtpService.ValidateConfiguration(maximum));

        var unprotected = CreateEntry("HmacOtp-Secret", "synthetic", isProtected: false);
        Assert.Throws<InvalidDataException>(() => HmacOtpService.ValidateConfiguration(unprotected));
    }

    [Fact]
    public void RejectsDuplicateCounterFields()
    {
        var entry = CreateEntry("HmacOtp-Secret", "12345678901234567890");
        entry.CustomFields.Add(new PwCustomField { Key = "HmacOtp-Counter", Value = "0" });
        entry.CustomFields.Add(new PwCustomField { Key = "hmacotp-counter", Value = "1" });

        Assert.Throws<InvalidDataException>(() => HmacOtpService.GenerateNext(entry));
    }

    private static PwEntry CreateEntry(string key, string value, bool isProtected = true)
    {
        var entry = new PwEntry();
        entry.CustomFields.Add(new PwCustomField { Key = key, Value = value, IsProtected = isProtected });
        return entry;
    }
}
