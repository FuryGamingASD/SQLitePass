using System.Buffers.Binary;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>Bounds untrusted custom-icon bytes before a desktop toolkit decodes them.</summary>
public static class CustomIconImagePolicy
{
    public const int MaximumPreviewDimension = 4096;
    public const long MaximumPreviewPixels = 16_777_216;

    public static bool TryGetPreviewDimensions(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        if (data.Length is < 10 or > PwCustomIcon.MaximumDataBytes) return false;

        if (data.Length >= 24 && data[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            data[12..16].SequenceEqual("IHDR"u8))
        {
            width = ReadPositiveInt32(data[16..20]);
            height = ReadPositiveInt32(data[20..24]);
        }
        else if (data.Length >= 10 && data[..6].SequenceEqual("GIF89a"u8) ||
                 data.Length >= 10 && data[..6].SequenceEqual("GIF87a"u8))
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(data[6..8]);
            height = BinaryPrimitives.ReadUInt16LittleEndian(data[8..10]);
        }
        else if (data.Length >= 26 && data[..2].SequenceEqual("BM"u8))
        {
            width = ReadPositiveInt32(data[18..22]);
            height = Math.Abs(ReadPositiveInt32(data[22..26]));
        }
        else if (data.Length >= 24 && data[..2].SequenceEqual(new byte[] { 0xFF, 0xD8 }))
        {
            return TryGetJpegDimensions(data, out width, out height);
        }
        else return false;

        return IsBounded(width, height);
    }

    private static bool TryGetJpegDimensions(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        int offset = 2;
        while (offset + 9 < data.Length)
        {
            if (data[offset] != 0xFF) { offset++; continue; }
            while (offset < data.Length && data[offset] == 0xFF) offset++;
            if (offset >= data.Length) return false;
            byte marker = data[offset++];
            if (marker is 0xD8 or 0xD9) continue;
            if (offset + 2 > data.Length) return false;
            int segmentLength = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
            if (segmentLength < 2 || offset + segmentLength > data.Length) return false;
            bool hasDimensions = marker is >= 0xC0 and <= 0xC3 or >= 0xC5 and <= 0xC7 or
                >= 0xC9 and <= 0xCB or >= 0xCD and <= 0xCF;
            if (hasDimensions && segmentLength >= 7)
            {
                height = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 3)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 5)..]);
                return IsBounded(width, height);
            }
            offset += segmentLength;
        }
        return false;
    }

    private static int ReadPositiveInt32(ReadOnlySpan<byte> data)
    {
        uint value = BinaryPrimitives.ReadUInt32BigEndian(data);
        return value > int.MaxValue ? 0 : (int)value;
    }

    private static bool IsBounded(int width, int height) => width > 0 && height > 0 &&
        width <= MaximumPreviewDimension && height <= MaximumPreviewDimension &&
        (long)width * height <= MaximumPreviewPixels;
}
