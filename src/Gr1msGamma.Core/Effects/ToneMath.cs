namespace Gr1msGamma.Core.Effects;

/// <summary>
/// The picture math, shared by the real display (gamma ramps) and the before/after preview (the same curves applied to
/// an image), so the preview shows what the monitor will.
/// </summary>
public static class ToneMath
{
    public const int RampSize = 256;

    // Rec. 709 luma weights, as the driver and DWM use for saturation.
    private const double Wr = 0.2126, Wg = 0.7152, Wb = 0.0722;

    /// <summary>
    /// Channel <paramref name="channel"/> (0 red, 1 green, 2 blue) of the curve for input <paramref name="x"/> in 0…1.
    /// Always non-decreasing in x, so a ramp built from it is valid.
    /// </summary>
    public static double Transfer(ColorSettings s, int channel, double x)
    {
        var y = x;

        // Black level: lift black to up to 25% grey, or crush the bottom 25% to black.
        var bl = s.BlackLevel / 100 * 0.25;
        y = bl >= 0 ? bl + (1 - bl) * y : Math.Max(0, (y + bl) / (1 + bl));

        y = Math.Pow(y, 1 / s.Gamma);

        // Contrast around mid-grey: factor 0.4…2.5.
        y = (y - 0.5) * Math.Pow(2.5, s.Contrast / 100) + 0.5;

        // Highlights reshape only the top half: exponent 0.5 (brighter) … 2 (darker).
        if (y > 0.5)
        {
            var t = Math.Min(1, (y - 0.5) / 0.5);
            y = 0.5 + 0.5 * Math.Pow(t, Math.Pow(2, -s.Highlights / 100)) + Math.Max(0, y - 1);
        }

        y += s.Brightness / 100 * 0.5;
        y *= ChannelGains(s)[channel];
        return Math.Clamp(y, 0, 1);
    }

    /// <summary>Red, green and blue multipliers from temperature, tint and the channel sliders (never above 2).</summary>
    public static double[] ChannelGains(ColorSettings s)
    {
        var (r, g, b) = WhitePoint(s.Temperature);
        var tint = s.Tint / 100 * 0.3;
        if (tint > 0)
        {
            g *= 1 - tint;
        }
        else
        {
            r *= 1 + tint;
            b *= 1 + tint;
        }

        return [r * s.Red / 100, g * s.Green / 100, b * s.Blue / 100];
    }

    /// <summary>
    /// The white point of a black body at <paramref name="kelvin"/> relative to 6500 K, scaled so its strongest channel
    /// is 1 (warm and cool shifts only ever dim channels, so nothing clips).
    /// </summary>
    public static (double R, double G, double B) WhitePoint(double kelvin)
    {
        if (Math.Abs(kelvin - 6500) < 1)
        {
            return (1, 1, 1);
        }

        var k = Kelvin(kelvin);
        var d = Kelvin(6500);
        var (r, g, b) = (k.R / d.R, k.G / d.G, k.B / d.B);
        var max = Math.Max(r, Math.Max(g, b));
        return (r / max, g / max, b / max);
    }

    /// <summary>Tanner Helland's fit of black-body color (1000–40000 K), each channel 0…1.</summary>
    private static (double R, double G, double B) Kelvin(double kelvin)
    {
        var t = Math.Clamp(kelvin, 1000, 40000) / 100;
        double r, g, b;
        if (t <= 66)
        {
            r = 255;
            g = 99.4708025861 * Math.Log(t) - 161.1195681661;
            b = t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        }
        else
        {
            r = 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            g = 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
            b = 255;
        }

        // A floor keeps the blue channel from going fully dark at 1000 K (the ramp would be flat, which Windows refuses).
        static double C(double v) => Math.Clamp(v, 8, 255) / 255;
        return (C(r), C(g), C(b));
    }

    /// <summary>
    /// The 3 × 256 gamma ramp (red, then green, then blue; 0…65535) for <paramref name="s"/>, read through
    /// <paramref name="baseline"/> (the ramp that was there before, e.g. a calibration) when given.
    /// </summary>
    public static ushort[] BuildRamp(ColorSettings s, ushort[]? baseline = null)
    {
        var ramp = new ushort[RampSize * 3];
        for (var c = 0; c < 3; c++)
        {
            for (var i = 0; i < RampSize; i++)
            {
                var v = Transfer(s, c, i / 255.0);
                ramp[c * RampSize + i] = baseline is null ? ToWord(v) : Lookup(baseline, c, v);
            }
        }

        return ramp;
    }

    /// <summary>The ramp that changes nothing.</summary>
    public static ushort[] IdentityRamp() => BuildRamp(ColorSettings.Neutral);

    /// <summary>A ramp <paramref name="strength"/> (0…1) of the way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static ushort[] Blend(ushort[] from, ushort[] to, double strength)
    {
        var result = new ushort[from.Length];
        for (var i = 0; i < from.Length; i++)
        {
            result[i] = (ushort)Math.Round(from[i] + (to[i] - from[i]) * strength);
        }

        return result;
    }

    /// <summary>The largest difference between two ramps (0…65535).</summary>
    public static int MaxDifference(ushort[] a, ushort[] b)
    {
        var max = 0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            max = Math.Max(max, Math.Abs(a[i] - b[i]));
        }

        return max;
    }

    /// <summary>
    /// The 5 × 5 color matrix (row-vector convention, as the Windows Magnification API takes it) that sets saturation to
    /// <paramref name="percent"/>.
    /// </summary>
    public static float[] SaturationMatrix(double percent)
    {
        var s = (float)(percent / 100);
        float[] w = [(float)Wr, (float)Wg, (float)Wb];
        var m = new float[25];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                m[i * 5 + j] = (1 - s) * w[i] + (i == j ? s : 0);
            }
        }

        m[18] = 1; // alpha
        m[24] = 1;
        return m;
    }

    /// <summary>
    /// Applies <paramref name="s"/> to 32-bit BGRA pixels as the display would: saturation first (the driver and DWM
    /// change it before the gamma ramp), then the ramp.
    /// </summary>
    public static void Apply(ColorSettings s, ReadOnlySpan<byte> source, Span<byte> target)
    {
        var lut = new byte[3][];
        for (var c = 0; c < 3; c++)
        {
            lut[c] = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                lut[c][i] = (byte)Math.Round(Transfer(s, c, i / 255.0) * 255);
            }
        }

        var (lr, lg, lb) = (lut[0], lut[1], lut[2]);
        var sat = (int)Math.Round(s.Vibrance / 100 * 256);
        for (var p = 0; p + 3 < source.Length; p += 4)
        {
            int b = source[p], g = source[p + 1], r = source[p + 2];
            if (sat != 256)
            {
                var luma = (54 * r + 183 * g + 19 * b) >> 8;
                r = Math.Clamp(luma + ((sat * (r - luma)) >> 8), 0, 255);
                g = Math.Clamp(luma + ((sat * (g - luma)) >> 8), 0, 255);
                b = Math.Clamp(luma + ((sat * (b - luma)) >> 8), 0, 255);
            }

            target[p] = lb[b];
            target[p + 1] = lg[g];
            target[p + 2] = lr[r];
            target[p + 3] = source[p + 3];
        }
    }

    private static ushort ToWord(double v) => (ushort)Math.Round(Math.Clamp(v, 0, 1) * 65535);

    private static ushort Lookup(ushort[] baseline, int channel, double v)
    {
        var pos = Math.Clamp(v, 0, 1) * (RampSize - 1);
        var i = (int)pos;
        var j = Math.Min(i + 1, RampSize - 1);
        var a = baseline[channel * RampSize + i];
        var b = baseline[channel * RampSize + j];
        return (ushort)Math.Round(a + (b - a) * (pos - i));
    }
}
