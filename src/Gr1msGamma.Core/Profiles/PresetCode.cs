using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gr1msGamma.Core.Effects;

namespace Gr1msGamma.Core.Profiles;

/// <summary>
/// Presets as one line of text to copy and paste ("GG1-…"): one preset, or all of a profile's. Each holds only its name
/// and the slider values that differ from normal; never an app, a file path or anything else from the PC it came from.
/// </summary>
public static class PresetCode
{
    public const string Prefix = "GG1-";

    /// <summary>More than any real profile has; a code with more is refused.</summary>
    public const int MaxPresets = 30;

    /// <summary>Longer than any real code; anything bigger is refused before it is decoded.</summary>
    private const int MaxLength = 12000;

    private const int MaxNameLength = 40;

    public static string Encode(Preset preset) => Encode([preset]);

    /// <summary>One preset as {"n":…,"Gamma":…}; several as {"p":[…]}.</summary>
    public static string Encode(IReadOnlyList<Preset> presets)
    {
        JsonNode body = presets.Count == 1 ? ToJson(presets[0]) : new JsonObject { ["p"] = new JsonArray(presets.Select(p => (JsonNode?)ToJson(p)).ToArray()) };
        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(body.ToJsonString()));
        return Prefix + base64.TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>
    /// Reads a pasted code, one preset or several (spaces and line breaks a chat app added are ignored). Values outside a
    /// slider's range are brought into it, unknown fields are ignored. False when the text isn't a preset code.
    /// </summary>
    public static bool TryDecode(string? text, out List<Preset> presets)
    {
        presets = [];
        var code = string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));
        if (code.Length > MaxLength || !code.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var base64 = code[Prefix.Length..].Replace('-', '+').Replace('_', '/');
        base64 += new string('=', (4 - base64.Length % 4) % 4);
        try
        {
            var root = JsonNode.Parse(Convert.FromBase64String(base64)) as JsonObject;
            List<JsonNode?> items = root is null ? [] : root["p"] is JsonArray list ? list.ToList() : [root];
            if (items.Count is 0 or > MaxPresets || items.Any(i => i is not JsonObject))
            {
                return false;
            }

            presets = items.Select(i => FromJson((JsonObject)i!)).ToList();
            return true;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static JsonObject ToJson(Preset preset)
    {
        var json = new JsonObject { ["n"] = preset.Name };
        foreach (var spec in ColorSettings.Sliders)
        {
            var value = spec.Get(preset.Color);
            if (value != spec.Default)
            {
                json[spec.Property] = value;
            }
        }

        return json;
    }

    private static Preset FromJson(JsonObject json)
    {
        var color = new ColorSettings();
        foreach (var spec in ColorSettings.Sliders)
        {
            if (json[spec.Property] is JsonValue v && v.TryGetValue<double>(out var number))
            {
                color = spec.Set(color, number);
            }
        }

        var name = json["n"] is JsonValue n && n.TryGetValue<string>(out var s) ? CleanName(s) : "";
        return new Preset { Name = name.Length > 0 ? name : "Pasted preset", Color = color.Clamped() };
    }

    /// <summary>Printable characters only, at most 40 of them.</summary>
    private static string CleanName(string name)
    {
        var clean = new string(name.Where(c => !char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray()).Trim();
        return clean.Length > MaxNameLength ? clean[..MaxNameLength].TrimEnd() : clean;
    }
}
