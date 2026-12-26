using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinPanel;

/// <summary>Loads the user's logo, or the built-in one when none is set or it can't be read.</summary>
public static class LogoImage
{
    /// <summary>In the text color of the theme.</summary>
    public static ImageSource BuiltIn
    {
        get
        {
            var shape = (Geometry)Application.Current.FindResource("BuiltInLogo");
            var image = new DrawingImage(new GeometryDrawing((Brush)Application.Current.FindResource("TextBrush"), null, shape));
            image.Freeze();
            return image;
        }
    }

    public static ImageSource Load(string? path) => TryLoad(path) ?? BuiltIn;

    public static ImageSource? TryLoad(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // do not keep the file locked
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.DecodePixelHeight = 128;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException
            or UriFormatException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
