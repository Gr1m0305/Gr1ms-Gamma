using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace Gr1msGamma.App.Services;

/// <summary>Programs' own icons for the profile list and the app picker (cached; null when there is none).</summary>
internal static class AppIcons
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? For(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath))
        {
            return null;
        }

        if (Cache.TryGetValue(exePath, out var known))
        {
            return known;
        }

        ImageSource? image = null;
        try
        {
            if (File.Exists(exePath))
            {
                using var icon = Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (icon is not null)
                {
                    var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    image = source;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
        }

        Cache[exePath] = image;
        return image;
    }
}
