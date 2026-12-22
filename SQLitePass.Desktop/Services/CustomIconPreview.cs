using System.IO;
using Avalonia.Media.Imaging;
using SQLitePass.Core.Services;

namespace SQLitePass.Desktop.Services;

internal static class CustomIconPreview
{
    internal static Bitmap? TryDecode(byte[]? data)
    {
        if (data is null || !CustomIconImagePolicy.TryGetPreviewDimensions(data, out _, out _)) return null;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            return new Bitmap(stream);
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        catch (InvalidDataException) { return null; }
    }
}
