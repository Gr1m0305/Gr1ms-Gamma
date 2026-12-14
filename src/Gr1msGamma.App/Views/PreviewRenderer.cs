using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gr1msGamma.Core.Effects;

namespace Gr1msGamma.App.Views;

/// <summary>
/// A picture and its "after" copy: the preset's curves and vibrance applied in software with the same math as the
/// display (<see cref="ToneMath.Apply"/>), a few milliseconds per slider move.
/// </summary>
internal sealed class PreviewRenderer
{
    private readonly byte[] _source;
    private readonly byte[] _target;
    private readonly int _stride;

    private PreviewRenderer(BitmapSource before)
    {
        Before = before;
        _stride = before.PixelWidth * 4;
        _source = new byte[_stride * before.PixelHeight];
        _target = new byte[_source.Length];
        before.CopyPixels(_source, _stride, 0);
        After = new WriteableBitmap(before.PixelWidth, before.PixelHeight, 96, 96, PixelFormats.Bgra32, null);
    }

    public BitmapSource Before { get; }

    public WriteableBitmap After { get; }

    /// <summary>Loads a picture (pack URI or file path), at most <paramref name="width"/> pixels wide. Null if it can't be read.</summary>
    public static PreviewRenderer? Load(string uriOrPath, int width = 1280)
    {
        try
        {
            var uri = uriOrPath.StartsWith("pack:", StringComparison.Ordinal) ? new Uri(uriOrPath) : new Uri(Path.GetFullPath(uriOrPath));
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = uri;
            image.CacheOption = BitmapCacheOption.OnLoad; // don't keep the file open
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.DecodePixelWidth = width;
            image.EndInit();
            var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var copy = new WriteableBitmap(bgra);
            copy.Freeze();
            return new PreviewRenderer(copy);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or ArgumentException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or FileFormatException)
        {
            return null;
        }
    }

    public void Render(ColorSettings settings)
    {
        ToneMath.Apply(settings, _source, _target);
        After.WritePixels(new Int32Rect(0, 0, After.PixelWidth, After.PixelHeight), _target, _stride, 0);
    }
}
