using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.UI.Converters;

public sealed class CustomIconImageConverter : IValueConverter
{
    private IReadOnlyDictionary<Guid, byte[]> _catalog = new Dictionary<Guid, byte[]>();

    public void SetCatalog(IReadOnlyList<PwCustomIcon> icons) =>
        _catalog = icons.Where(icon => icon.Data.Length > 0).ToDictionary(icon => icon.Uuid, icon => icon.Data);

    public object? Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is not Guid uuid || uuid == Guid.Empty || !_catalog.TryGetValue(uuid, out byte[]? data) ||
            !CustomIconImagePolicy.TryGetPreviewDimensions(data, out _, out _)) return null;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            var image = new BitmapImage();
            image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 32;
            image.StreamSource = stream; image.EndInit(); image.Freeze();
            return image;
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException or InvalidDataException)
        {
            return null;
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class CustomIconVisibilityConverter : IValueConverter
{
    private IReadOnlyDictionary<Guid, byte[]> _catalog = new Dictionary<Guid, byte[]>();

    public void SetCatalog(IReadOnlyList<PwCustomIcon> icons) =>
        _catalog = icons.Where(icon => icon.Data.Length > 0).ToDictionary(icon => icon.Uuid, icon => icon.Data);

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        bool hasUuid = value is Guid uuid && uuid != Guid.Empty && _catalog.TryGetValue(uuid, out byte[]? data) &&
            CustomIconImagePolicy.TryGetPreviewDimensions(data, out _, out _);
        return hasUuid == string.Equals(parameter?.ToString(), "inverse", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
