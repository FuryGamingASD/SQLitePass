using SkiaSharp;
using SQLitePass.Core.Services;
using SQLitePass.Desktop;
using ZXing;
using ZXing.QrCode;

namespace SQLitePass.Tests;

public sealed class OtpQrImageDecoderTests
{
    [Fact]
    public void DecodesOtpAuthQrImageAndPreservesUriParameters()
    {
        string uri = $"otpauth://totp/SQLitePass%3Atest?secret={TestOtpData.Base32Secret}&algorithm=SHA256&digits=8&period=45";
        byte[] image = CreateQrPng(uri);
        try
        {
            string decoded = OtpQrImageDecoder.DecodeImage(image);
            OtpAuthSettings settings = OtpAuthUriParser.Parse(decoded);

            Assert.Equal(uri, decoded);
            Assert.Equal(OtpAuthKind.TimeBased, settings.Kind);
            Assert.Equal(TestOtpData.Base32Secret, settings.Base32Secret);
            Assert.Equal(8, settings.Digits);
            Assert.Equal(45u, settings.PeriodSeconds);
            Assert.Equal("HMAC-SHA-256", settings.KeePassAlgorithm);
        }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(image); }
    }

    [Fact]
    public void DecodesHotpQrImageAndPreservesCounter()
    {
        string uri = $"otpauth://hotp/SQLitePass%3Atest?secret={TestOtpData.Base32Secret}&counter=9";
        byte[] image = CreateQrPng(uri);
        try
        {
            OtpAuthSettings settings = OtpAuthUriParser.Parse(OtpQrImageDecoder.DecodeImage(image));

            Assert.Equal(OtpAuthKind.CounterBased, settings.Kind);
            Assert.Equal(TestOtpData.Base32Secret, settings.Base32Secret);
            Assert.Equal(9ul, settings.Counter);
            Assert.Equal(6, settings.Digits);
            Assert.Equal("HMAC-SHA-1", settings.KeePassAlgorithm);
        }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(image); }
    }

    [Fact]
    public void RejectsAnImageWithoutExactlyOneQrCode()
    {
        using var bitmap = new SKBitmap(240, 240, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bitmap.Erase(SKColors.White);
        using SKData encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        Assert.Throws<InvalidDataException>(() => OtpQrImageDecoder.DecodeImage(encoded.ToArray()));
    }

    [Fact]
    public void RejectsAnImageContainingTwoQrCodes()
    {
        byte[] image = CreateTwoQrPng($"otpauth://totp/SQLitePass?secret={TestOtpData.Base32Secret}");
        try { Assert.Throws<InvalidDataException>(() => OtpQrImageDecoder.DecodeImage(image)); }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(image); }
    }

    [Fact]
    public void RejectsEmptyAndOversizedEncodedImagesBeforeDecoding()
    {
        Assert.Throws<InvalidDataException>(() => OtpQrImageDecoder.DecodeImage([]));
        Assert.Throws<InvalidDataException>(() => OtpQrImageDecoder.DecodeImage(new byte[16 * 1024 * 1024 + 1]));
    }

    private static byte[] CreateQrPng(string value)
    {
        var matrix = new QRCodeWriter().encode(value, BarcodeFormat.QR_CODE, 320, 320);
        using var bitmap = new SKBitmap(320, 320, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (int y = 0; y < 320; y++)
            for (int x = 0; x < 320; x++)
                bitmap.SetPixel(x, y, matrix[x, y] ? SKColors.Black : SKColors.White);

        using SKData encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    private static byte[] CreateTwoQrPng(string value)
    {
        var matrix = new QRCodeWriter().encode(value, BarcodeFormat.QR_CODE, 320, 320);
        using var bitmap = new SKBitmap(660, 320, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bitmap.Erase(SKColors.White);
        for (int y = 0; y < 320; y++)
            for (int x = 0; x < 320; x++)
            {
                SKColor color = matrix[x, y] ? SKColors.Black : SKColors.White;
                bitmap.SetPixel(x, y, color);
                bitmap.SetPixel(x + 340, y, color);
            }

        using SKData encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }
}
