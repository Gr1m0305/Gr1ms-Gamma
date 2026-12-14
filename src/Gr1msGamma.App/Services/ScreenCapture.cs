using System.IO;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Gr1msGamma.App.Services;

/// <summary>
/// Saves a game's monitor as a JPEG for its before/after preview. The gamma ramp is applied after the picture leaves
/// Windows, so the capture is the "before" picture even while a preset is on.
/// </summary>
internal static class ScreenCapture
{
    /// <summary>False when the monitor is unknown or the picture is black (exclusive-fullscreen games can't be captured).</summary>
    public static bool TryCapture(string device, string file)
    {
        var screen = Forms.Screen.AllScreens.FirstOrDefault(s => string.Equals(s.DeviceName, device, StringComparison.OrdinalIgnoreCase));
        if (screen is null)
        {
            return false;
        }

        var bounds = screen.Bounds;
        using var full = new Drawing.Bitmap(bounds.Width, bounds.Height, Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Drawing.Graphics.FromImage(full))
        {
            g.CopyFromScreen(bounds.Location, Drawing.Point.Empty, bounds.Size);
        }

        if (IsBlack(full))
        {
            return false;
        }

        var scale = Math.Min(1.0, 1280.0 / bounds.Width);
        using var small = new Drawing.Bitmap(full, (int)(bounds.Width * scale), (int)(bounds.Height * scale));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var jpeg = Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == Drawing.Imaging.ImageFormat.Jpeg.Guid);
        using var quality = new Drawing.Imaging.EncoderParameters(1);
        quality.Param[0] = new Drawing.Imaging.EncoderParameter(Drawing.Imaging.Encoder.Quality, 88L);
        var temp = file + ".tmp";
        small.Save(temp, jpeg, quality);
        File.Move(temp, file, overwrite: true);
        return true;
    }

    private static bool IsBlack(Drawing.Bitmap bitmap)
    {
        long total = 0;
        var samples = 0;
        for (var y = 0; y < 24; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                var c = bitmap.GetPixel(bitmap.Width * x / 24, bitmap.Height * y / 24);
                total += c.R + c.G + c.B;
                samples++;
            }
        }

        return total / (samples * 3.0) < 3;
    }
}
