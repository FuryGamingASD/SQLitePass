using System.Buffers.Binary;
using System.Text;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI.Services;

namespace SQLitePass.Tests;

public sealed class CustomIconPresentationTests
{
    [Fact]
    public void PreviewPolicyAcceptsBoundedPngDimensions()
    {
        byte[] png = PngHeader(64, 32);

        Assert.True(CustomIconImagePolicy.TryGetPreviewDimensions(png, out int width, out int height));
        Assert.Equal(64, width);
        Assert.Equal(32, height);
    }

    [Theory]
    [InlineData(4097, 1)]
    [InlineData(4096, 4097)]
    public void PreviewPolicyRejectsUnboundedOrOversizedPngDimensions(int width, int height)
    {
        Assert.False(CustomIconImagePolicy.TryGetPreviewDimensions(PngHeader(width, height), out _, out _));
    }

    [Fact]
    public void PreviewPolicyRejectsUnknownOrTruncatedBytes()
    {
        Assert.False(CustomIconImagePolicy.TryGetPreviewDimensions([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], out _, out _));
    }

    [Fact]
    public void CustomIconChoicesPutNoneFirstAndSortNames()
    {
        var first = new PwCustomIcon { Name = "Zulu", Data = [1] };
        var second = new PwCustomIcon { Name = "Alpha", Data = [2] };

        var choices = CustomIconChoice.CreateChoices([first, second], "No icon");

        Assert.True(choices[0].IsNone);
        Assert.Equal("Alpha", choices[1].Name);
        Assert.Equal(second.Uuid, choices[1].Uuid);
        Assert.Equal(first.Uuid, choices[2].Uuid);
    }

    private static byte[] PngHeader(int width, int height)
    {
        byte[] data = new byte[24];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(data, 0);
        Encoding.ASCII.GetBytes("IHDR").CopyTo(data, 12);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20, 4), (uint)height);
        return data;
    }
}
