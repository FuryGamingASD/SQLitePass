using System.Buffers;
using System.Security.Cryptography;
using Avalonia.Platform.Storage;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace SQLitePass.Desktop;

internal static class OtpQrImageDecoder
{
    private const int MaximumEncodedBytes = 16 * 1024 * 1024;
    private const int MaximumDimension = 8192;
    private const long MaximumPixels = 8_000_000;

    internal static async Task<string?> PickAndDecodeAsync(IStorageProvider storageProvider, string pickerTitle,
        string imageTypeDescription)
    {
        var files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = pickerTitle,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(imageTypeDescription)
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"]
                }
            ]
        });
        if (files.Count == 0) return null;

        await using Stream imageStream = await files[0].OpenReadAsync();
        byte[] encodedImage = await ReadLimitedAsync(imageStream);
        try { return DecodeImage(encodedImage); }
        finally { CryptographicOperations.ZeroMemory(encodedImage); }
    }

    internal static string DecodeImage(byte[] encodedImage)
    {
        ArgumentNullException.ThrowIfNull(encodedImage);
        if (encodedImage.Length == 0 || encodedImage.Length > MaximumEncodedBytes)
            throw new InvalidDataException("The QR image is empty or exceeds the supported size.");

        using var encodedStream = new MemoryStream(encodedImage, writable: false);
        using SKCodec codec = SKCodec.Create(encodedStream)
            ?? throw new InvalidDataException("The selected file is not a supported image.");

        SKImageInfo sourceInfo = codec.Info;
        if (sourceInfo.Width <= 0 || sourceInfo.Height <= 0 ||
            sourceInfo.Width > MaximumDimension || sourceInfo.Height > MaximumDimension ||
            (long)sourceInfo.Width * sourceInfo.Height > MaximumPixels)
            throw new InvalidDataException("The QR image dimensions exceed the supported limit.");

        int width = sourceInfo.Width;
        int height = sourceInfo.Height;
        var pixelInfo = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        byte[] rgba = GC.AllocateUninitializedArray<byte>(checked(width * height * 4));
        byte[] luminance = GC.AllocateUninitializedArray<byte>(checked(width * height));
        try
        {
            if (codec.GetPixels(pixelInfo, rgba) != SKCodecResult.Success)
                throw new InvalidDataException("The selected image could not be decoded.");

            for (int source = 0, target = 0; target < luminance.Length; source += 4, target++)
            {
                int alpha = rgba[source + 3];
                int gray = (306 * rgba[source] + 601 * rgba[source + 1] + 117 * rgba[source + 2]) >> 10;
                luminance[target] = (byte)((gray * alpha + 255 * (255 - alpha) + 127) / 255);
            }

            var reader = new BarcodeReaderGeneric
            {
                AutoRotate = true,
                Options = new DecodingOptions
                {
                    TryHarder = true,
                    PossibleFormats = [BarcodeFormat.QR_CODE]
                }
            };
            Result[]? results = reader.DecodeMultiple(luminance, width, height, RGBLuminanceSource.BitmapFormat.Gray8);
            if (results is not { Length: 1 } || results[0].BarcodeFormat != BarcodeFormat.QR_CODE ||
                string.IsNullOrWhiteSpace(results[0].Text) || results[0].Text.Length > 8192)
                throw new InvalidDataException("The image must contain exactly one supported QR code.");

            return results[0].Text;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rgba);
            CryptographicOperations.ZeroMemory(luminance);
        }
    }

    private static async Task<byte[]> ReadLimitedAsync(Stream input)
    {
        byte[] rented = ArrayPool<byte>.Shared.Rent(MaximumEncodedBytes + 1);
        try
        {
            int total = 0;
            while (total < MaximumEncodedBytes + 1)
            {
                int read = await input.ReadAsync(rented.AsMemory(total, MaximumEncodedBytes + 1 - total));
                if (read == 0) break;
                total += read;
            }

            if (total == 0 || total > MaximumEncodedBytes)
                throw new InvalidDataException("The QR image is empty or exceeds the supported size.");
            return rented.AsSpan(0, total).ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rented);
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
