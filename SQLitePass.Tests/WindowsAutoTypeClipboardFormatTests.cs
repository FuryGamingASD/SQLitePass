using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class WindowsAutoTypeClipboardFormatTests
{
    [Theory]
    [InlineData(1u)]
    [InlineData(7u)]
    [InlineData(13u)]
    [InlineData(16u)]
    public void SupportsOnlyTextAndItsLocale(uint format) =>
        Assert.True(WindowsAutoTypeClipboardSession.IsSupportedTextFormat(format));

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(8u)]
    [InlineData(15u)]
    [InlineData(0xC000u)]
    public void RejectsNonTextAndRegisteredFormats(uint format) =>
        Assert.False(WindowsAutoTypeClipboardSession.IsSupportedTextFormat(format));
}
