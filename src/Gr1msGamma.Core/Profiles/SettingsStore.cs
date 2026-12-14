using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gr1msGamma.Core.Profiles;

/// <summary>Reads and writes settings.json. Writes go to a temporary file first, so a crash never leaves half a file.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public string Path => path;

    /// <summary>
    /// The saved settings, or defaults when there are none. A file that can't be read is kept as settings.json.bad
    /// (so nothing is lost) and defaults are used; <paramref name="problem"/> says so.
    /// </summary>
    public AppSettings Load(out string? problem)
    {
        problem = null;
        if (!File.Exists(path))
        {
            return new AppSettings().Normalize();
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options);
            if (settings is not null)
            {
                return settings.Normalize();
            }

            problem = "the settings file was empty";
        }
        catch (JsonException ex)
        {
            problem = $"the settings file couldn't be read ({ex.Message})";
        }

        try
        {
            File.Copy(path, path + ".bad", overwrite: true);
            problem += "; it was kept as settings.json.bad";
        }
        catch (IOException)
        {
        }

        return new AppSettings().Normalize();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>One profile as a shareable .json file (export / import).</summary>
    public static string ExportProfile(AppProfile profile) => JsonSerializer.Serialize(profile, Options);

    /// <summary>A profile from an exported file, with a new id; null if the text isn't one.</summary>
    public static AppProfile? ImportProfile(string json)
    {
        try
        {
            var p = JsonSerializer.Deserialize<AppProfile>(json, Options);
            if (p is null || string.IsNullOrWhiteSpace(p.ExeName))
            {
                return null;
            }

            p.Id = Guid.NewGuid().ToString("N");
            p.Normalize();
            return p;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
