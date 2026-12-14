using Gr1msGamma.Core.Effects;
using Gr1msGamma.Core.Profiles;

namespace Gr1msGamma.Tests;

public class ToneMathTests
{
    public static TheoryData<ColorSettings> Extremes()
    {
        var data = new TheoryData<ColorSettings>();
        foreach (var spec in ColorSettings.Sliders)
        {
            data.Add(spec.Set(new ColorSettings(), spec.Min));
            data.Add(spec.Set(new ColorSettings(), spec.Max));
        }

        foreach (var preset in Preset.Starters())
        {
            data.Add(preset.Color);
        }

        data.Add(new ColorSettings { Gamma = 3, Contrast = 100, BlackLevel = -100, Highlights = 100, Brightness = 100, Temperature = 1000, Tint = -100, Red = 200 });
        return data;
    }

    [Fact]
    public void Neutral_ramp_is_linear()
    {
        var ramp = ToneMath.IdentityRamp();
        for (var c = 0; c < 3; c++)
        {
            for (var i = 0; i < 256; i++)
            {
                var expected = i * 65535 / 255;
                Assert.InRange(ramp[c * 256 + i], expected - 1, expected + 1);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Extremes))]
    public void Every_ramp_never_goes_down(ColorSettings settings)
    {
        var ramp = ToneMath.BuildRamp(settings);
        for (var c = 0; c < 3; c++)
        {
            for (var i = 1; i < 256; i++)
            {
                Assert.True(ramp[c * 256 + i] >= ramp[c * 256 + i - 1], $"{settings} channel {c} at {i}");
            }
        }
    }

    [Fact]
    public void Gamma_boost_lifts_shadows_but_keeps_black_and_white()
    {
        var boost = new ColorSettings { Gamma = 1.6 };
        Assert.Equal(0, ToneMath.Transfer(boost, 1, 0), 6);
        Assert.Equal(1, ToneMath.Transfer(boost, 1, 1), 6);
        Assert.True(ToneMath.Transfer(boost, 1, 0.1) > 0.2);
    }

    [Fact]
    public void Black_level_lifts_pure_black()
    {
        Assert.True(ToneMath.Transfer(new ColorSettings { BlackLevel = 40 }, 0, 0) > 0.05);
        Assert.Equal(0, ToneMath.Transfer(new ColorSettings { BlackLevel = -40 }, 0, 0.05), 6);
    }

    [Fact]
    public void Warm_temperature_dims_blue_and_keeps_red()
    {
        var (r, g, b) = ToneMath.WhitePoint(3000);
        Assert.Equal(1, r, 6);
        Assert.True(g < 1 && b < g);
        Assert.Equal((1.0, 1.0, 1.0), ToneMath.WhitePoint(6500));
        var (cr, _, cb) = ToneMath.WhitePoint(9500);
        Assert.True(cb == 1 && cr < 1);
    }

    [Fact]
    public void Ramp_through_a_linear_baseline_equals_plain_ramp()
    {
        var s = new ColorSettings { Gamma = 1.3, Temperature = 5000 };
        Assert.True(ToneMath.MaxDifference(ToneMath.BuildRamp(s), ToneMath.BuildRamp(s, ToneMath.IdentityRamp())) <= 1);
    }

    [Fact]
    public void Blend_goes_from_one_ramp_to_the_other()
    {
        var a = ToneMath.IdentityRamp();
        var b = ToneMath.BuildRamp(new ColorSettings { Gamma = 2 });
        Assert.Equal(a, ToneMath.Blend(a, b, 0));
        Assert.Equal(b, ToneMath.Blend(a, b, 1));
        Assert.True(ToneMath.MaxDifference(a, ToneMath.Blend(a, b, 0.5)) < ToneMath.MaxDifference(a, b));
    }

    [Fact]
    public void Saturation_matrix_at_100_is_identity_and_keeps_grey()
    {
        var m = ToneMath.SaturationMatrix(100);
        for (var i = 0; i < 5; i++)
        {
            for (var j = 0; j < 5; j++)
            {
                Assert.Equal(i == j ? 1f : 0f, m[i * 5 + j], 5);
            }
        }

        // Grey stays grey at any saturation: each output column's weights sum to 1.
        var strong = ToneMath.SaturationMatrix(180);
        for (var j = 0; j < 3; j++)
        {
            Assert.Equal(1f, strong[j] + strong[5 + j] + strong[10 + j], 5);
        }
    }

    [Fact]
    public void Apply_with_neutral_settings_changes_no_pixel()
    {
        var pixels = Enumerable.Range(0, 400).Select(i => (byte)(i * 37 % 256)).ToArray();
        var target = new byte[pixels.Length];
        ToneMath.Apply(new ColorSettings(), pixels, target);
        Assert.Equal(pixels, target);
    }

    [Fact]
    public void Apply_with_zero_vibrance_makes_grey()
    {
        byte[] red = [0, 0, 255, 255]; // BGRA
        var target = new byte[4];
        ToneMath.Apply(new ColorSettings { Vibrance = 0 }, red, target);
        Assert.Equal(target[0], target[1]);
        Assert.Equal(target[1], target[2]);
        Assert.Equal(255, target[3]);
    }

    [Fact]
    public void Clamped_brings_wild_values_into_range()
    {
        var wild = new ColorSettings { Gamma = 50, Brightness = -999, Vibrance = double.NaN }.Clamped();
        Assert.Equal(3, wild.Gamma);
        Assert.Equal(-100, wild.Brightness);
        Assert.Equal(100, wild.Vibrance);
        Assert.True(new ColorSettings().IsNeutral);
        Assert.False(new ColorSettings { Vibrance = 150 }.NeedsRamp);
        Assert.True(new ColorSettings { Gamma = 1.2 }.NeedsRamp);
    }
}
