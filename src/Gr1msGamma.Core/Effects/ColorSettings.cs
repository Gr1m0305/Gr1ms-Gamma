using System.Text.Json.Serialization;

namespace Gr1msGamma.Core.Effects;

/// <summary>
/// One preset's picture settings. Every value has a neutral default, so <c>new ColorSettings()</c> changes nothing.
/// Light and color-balance values become the monitor's gamma ramp (<see cref="ToneMath"/>); vibrance goes to the
/// graphics driver (or Windows' color filter when the driver has no saturation control).
/// </summary>
public sealed record ColorSettings
{
    /// <summary>Raises (+) or lowers (−) the whole picture, −100…100.</summary>
    public double Brightness { get; init; }

    /// <summary>Spreads (+) or flattens (−) tones around mid-grey, −100…100.</summary>
    public double Contrast { get; init; }

    /// <summary>0.30…3.00; above 1 brightens shadows and mid-tones without touching black or white. The main "see in the dark" control.</summary>
    public double Gamma { get; init; } = 1.0;

    /// <summary>Lifts (+) or crushes (−) the darkest tones, −100…100.</summary>
    public double BlackLevel { get; init; }

    /// <summary>Brightens (+) or tames (−) the brightest tones, −100…100.</summary>
    public double Highlights { get; init; }

    /// <summary>Color intensity in percent, 0 (greyscale)…200; 100 is unchanged.</summary>
    public double Vibrance { get; init; } = 100;

    /// <summary>White point in kelvin, 1000 (candle-warm)…10000 (cold blue); 6500 is unchanged.</summary>
    public double Temperature { get; init; } = 6500;

    /// <summary>Green (−) to magenta (+), −100…100.</summary>
    public double Tint { get; init; }

    /// <summary>Channel gains in percent, 0…200; 100 is unchanged.</summary>
    public double Red { get; init; } = 100;

    public double Green { get; init; } = 100;

    public double Blue { get; init; } = 100;

    public static ColorSettings Neutral { get; } = new();

    /// <summary>Every slider's range, default and step, in one place for the editor and for <see cref="Clamped"/>.</summary>
    public static IReadOnlyList<SliderSpec> Sliders { get; } =
    [
        new(nameof(Gamma), "Gamma", 0, 0.30, 3.00, 1.00, 0.01, "0.00", "Brightens shadows and mid-tones without washing out black. Raise it to see into dark corners."),
        new(nameof(Brightness), "Brightness", 0, -100, 100, 0, 1, "+0;-0;0", "Shifts the whole picture lighter or darker."),
        new(nameof(Contrast), "Contrast", 0, -100, 100, 0, 1, "+0;-0;0", "Pushes darks and lights apart (+) or closer together (−)."),
        new(nameof(BlackLevel), "Black level", 0, -100, 100, 0, 1, "+0;-0;0", "Lifts pure black to grey (+) so shadow detail shows, or deepens it (−)."),
        new(nameof(Highlights), "Highlights", 0, -100, 100, 0, 1, "+0;-0;0", "Brightens or tames only the brightest parts (skies, lights)."),
        new(nameof(Vibrance), "Vibrance", 1, 0, 200, 100, 1, "0'%'", "Color intensity. 100% is unchanged, 0% is black and white."),
        new(nameof(Temperature), "Temperature", 1, 1000, 10000, 6500, 50, "0' K'", "Warmer (orange) or cooler (blue) white. 6500 K is unchanged."),
        new(nameof(Tint), "Tint", 1, -100, 100, 0, 1, "+0;-0;0", "Green (−) or magenta (+) cast."),
        new(nameof(Red), "Red", 1, 0, 200, 100, 1, "0'%'", "Strength of the red channel."),
        new(nameof(Green), "Green", 1, 0, 200, 100, 1, "0'%'", "Strength of the green channel."),
        new(nameof(Blue), "Blue", 1, 0, 200, 100, 1, "0'%'", "Strength of the blue channel."),
    ];

    [JsonIgnore]
    public bool IsNeutral => this == Neutral;

    /// <summary>True when nothing but vibrance differs from neutral (no gamma ramp is needed).</summary>
    [JsonIgnore]
    public bool NeedsRamp => (this with { Vibrance = 100 }) != Neutral;

    /// <summary>A copy with every value inside its slider's range (settings files can be edited by hand).</summary>
    public ColorSettings Clamped()
    {
        var result = this;
        foreach (var s in Sliders)
        {
            var v = s.Get(result);
            var c = double.IsFinite(v) ? Math.Clamp(v, s.Min, s.Max) : s.Default;
            if (c != v)
            {
                result = s.Set(result, c);
            }
        }

        return result;
    }
}

/// <summary>A slider in the preset editor. <see cref="Group"/>: 0 = Light, 1 = Color.</summary>
public sealed record SliderSpec(string Property, string Label, int Group, double Min, double Max, double Default, double Step, string Format, string Hint)
{
    public double Get(ColorSettings s) => Property switch
    {
        nameof(ColorSettings.Brightness) => s.Brightness,
        nameof(ColorSettings.Contrast) => s.Contrast,
        nameof(ColorSettings.Gamma) => s.Gamma,
        nameof(ColorSettings.BlackLevel) => s.BlackLevel,
        nameof(ColorSettings.Highlights) => s.Highlights,
        nameof(ColorSettings.Vibrance) => s.Vibrance,
        nameof(ColorSettings.Temperature) => s.Temperature,
        nameof(ColorSettings.Tint) => s.Tint,
        nameof(ColorSettings.Red) => s.Red,
        nameof(ColorSettings.Green) => s.Green,
        nameof(ColorSettings.Blue) => s.Blue,
        _ => throw new ArgumentOutOfRangeException(Property),
    };

    public ColorSettings Set(ColorSettings s, double v) => Property switch
    {
        nameof(ColorSettings.Brightness) => s with { Brightness = v },
        nameof(ColorSettings.Contrast) => s with { Contrast = v },
        nameof(ColorSettings.Gamma) => s with { Gamma = v },
        nameof(ColorSettings.BlackLevel) => s with { BlackLevel = v },
        nameof(ColorSettings.Highlights) => s with { Highlights = v },
        nameof(ColorSettings.Vibrance) => s with { Vibrance = v },
        nameof(ColorSettings.Temperature) => s with { Temperature = v },
        nameof(ColorSettings.Tint) => s with { Tint = v },
        nameof(ColorSettings.Red) => s with { Red = v },
        nameof(ColorSettings.Green) => s with { Green = v },
        nameof(ColorSettings.Blue) => s with { Blue = v },
        _ => throw new ArgumentOutOfRangeException(Property),
    };
}
