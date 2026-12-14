using System.Text;
using Gr1msGamma.Core.Effects;
using Gr1msGamma.Core.Profiles;

namespace Gr1msGamma.Tests;

public class PresetCodeTests
{
    private static string CodeOf(string json) =>
        PresetCode.Prefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [Fact]
    public void Every_premade_preset_round_trips()
    {
        foreach (var preset in Preset.Premade())
        {
            var code = PresetCode.Encode(preset);
            Assert.StartsWith(PresetCode.Prefix, code);
            Assert.DoesNotContain(code, char.IsWhiteSpace);
            Assert.True(PresetCode.TryDecode(code, out var back));
            Assert.Equal(preset.Name, Assert.Single(back).Name);
            Assert.Equal(preset.Color, back[0].Color);
        }
    }

    [Fact]
    public void Code_holds_only_name_and_changed_values()
    {
        var code = PresetCode.Encode(new Preset { Name = "Mine", Color = new ColorSettings { Gamma = 1.3 } });
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(code[PresetCode.Prefix.Length..].Replace('-', '+').Replace('_', '/').PadRight((code.Length - PresetCode.Prefix.Length + 3) / 4 * 4, '=')));
        Assert.Equal("{\"n\":\"Mine\",\"Gamma\":1.3}", json);
    }

    [Fact]
    public void Line_breaks_and_spaces_from_chat_apps_are_ignored()
    {
        var code = PresetCode.Encode(Preset.Premade()[0]);
        Assert.True(PresetCode.TryDecode($"  {code[..10]}\r\n{code[10..]} ", out var back));
        Assert.Equal(Preset.Premade()[0].Color, back[0].Color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("GG1-")]
    [InlineData("GG1-!!!!")]
    [InlineData("GG1-WzEsMiwzXQ")] // [1,2,3]: valid JSON, not an object
    [InlineData("GG1-eyJwIjpbXX0")] // {"p":[]}: no presets
    [InlineData("GG1-eyJwIjpbMV19")] // {"p":[1]}: not a preset
    public void Anything_else_is_refused(string? text) => Assert.False(PresetCode.TryDecode(text, out _));

    [Fact]
    public void Huge_text_is_refused_before_decoding() =>
        Assert.False(PresetCode.TryDecode(PresetCode.Prefix + new string('A', 5000), out _));

    [Fact]
    public void Wild_values_are_clamped_and_other_fields_ignored()
    {
        var code = CodeOf("{\"n\":\"x\",\"Gamma\":99,\"Vibrance\":-5,\"exeName\":\"cs2.exe\",\"exePath\":\"C:\\\\Games\\\\cs2.exe\",\"Contrast\":\"lots\"}");
        Assert.True(PresetCode.TryDecode(code, out var list));
        var p = Assert.Single(list);
        Assert.Equal(3.0, p.Color.Gamma);
        Assert.Equal(0, p.Color.Vibrance);
        Assert.Equal(0, p.Color.Contrast);
    }

    [Fact]
    public void Name_is_cleaned_and_kept_short()
    {
        Assert.True(PresetCode.TryDecode(CodeOf("{\"n\":\"  Bad\\u0000\\u202Ename" + new string('x', 80) + "\"}"), out var p));
        Assert.StartsWith("Badname", p[0].Name);
        Assert.True(p[0].Name.Length <= 40);

        Assert.True(PresetCode.TryDecode(CodeOf("{\"Gamma\":1.2}"), out var unnamed));
        Assert.Equal("Pasted preset", unnamed[0].Name);
    }

    [Fact]
    public void A_whole_profile_round_trips_in_order()
    {
        var presets = Preset.Premade();
        Assert.True(PresetCode.TryDecode(PresetCode.Encode(presets), out var back));
        Assert.Equal(presets.Select(p => p.Name), back.Select(p => p.Name));
        Assert.Equal(presets.Select(p => p.Color), back.Select(p => p.Color));
    }

    [Fact]
    public void Too_many_presets_are_refused()
    {
        var many = Enumerable.Range(0, PresetCode.MaxPresets + 1).Select(i => new Preset { Name = $"p{i}" }).ToList();
        Assert.False(PresetCode.TryDecode(PresetCode.Encode(many), out _));
        Assert.True(PresetCode.TryDecode(PresetCode.Encode(many.Take(PresetCode.MaxPresets).ToList()), out var max));
        Assert.Equal(PresetCode.MaxPresets, max.Count);
    }
}
