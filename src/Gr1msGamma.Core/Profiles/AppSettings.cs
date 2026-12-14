using System.Text.Json.Serialization;
using Gr1msGamma.Core.Effects;

namespace Gr1msGamma.Core.Profiles;

/// <summary>A named set of picture settings. A profile has one or more; the hotkey cycles through them.</summary>
public sealed class Preset
{
    public string Name { get; set; } = "Preset";

    public ColorSettings Color { get; set; } = new();

    public Preset Copy(string? name = null) => new() { Name = name ?? Name, Color = Color };

    /// <summary>Ready-made presets offered by "New preset" (a new list each call, so they can be changed freely).</summary>
    public static List<Preset> Premade() =>
    [
        new() { Name = "Shadow boost", Color = new() { Gamma = 1.45, BlackLevel = 8, Brightness = 3, Vibrance = 115 } },
        new() { Name = "Max visibility", Color = new() { Gamma = 1.7, BlackLevel = 12, Brightness = 5, Contrast = -4, Vibrance = 120 } },
        new() { Name = "Vibrant", Color = new() { Vibrance = 150, Contrast = 8, Gamma = 1.1 } },
        new() { Name = "Crisp", Color = new() { Contrast = 14, Vibrance = 125, Highlights = -6 } },
        new() { Name = "Night (warm)", Color = new() { Temperature = 4200, Brightness = -6, Gamma = 1.1 } },
        new() { Name = "Cool", Color = new() { Temperature = 7800, Vibrance = 110, Contrast = 4 } },
    ];
}

/// <summary>
/// The settings for one application (matched by its exe file name), or for the desktop: what applies when no profile's
/// app is in front.
/// </summary>
public sealed class AppProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Shown in the list, e.g. "Counter-Strike 2".</summary>
    public string Name { get; set; } = "";

    /// <summary>"cs2.exe" (matched case-insensitively); null for the desktop profile.</summary>
    public string? ExeName { get; set; }

    /// <summary>Where the exe was last seen, for its icon and the screenshot preview. Not used for matching.</summary>
    public string? ExePath { get; set; }

    /// <summary>Off: the app is treated as if it had no profile.</summary>
    public bool Enabled { get; set; } = true;

    public List<Preset> Presets { get; set; } = [];

    /// <summary>Index into <see cref="Presets"/> of the one in use (remembered between runs).</summary>
    public int ActivePreset { get; set; }

    /// <summary>The before/after preview's picture: "sample:alley", "sample:street", "sample:neon", "capture" or an image file path.</summary>
    public string? PreviewImage { get; set; }

    [JsonIgnore]
    public bool IsDesktop => ExeName is null;

    [JsonIgnore]
    public Preset Active => Presets[Math.Clamp(ActivePreset, 0, Presets.Count - 1)];

    /// <summary>Moves to the next (+1) or previous (−1) preset, wrapping around. Returns the preset now in use.</summary>
    public Preset Cycle(int direction)
    {
        var n = Presets.Count;
        ActivePreset = ((Math.Clamp(ActivePreset, 0, n - 1) + direction) % n + n) % n;
        return Active;
    }

    public bool Matches(string? exeName) => ExeName is not null && exeName is not null && SameGame(ExeName, exeName);

    /// <summary>
    /// The same exe (any case), or the game a launcher starts under Unreal Engine's naming: DeadByDaylight.exe starts
    /// DeadByDaylight-Win64-Shipping.exe, which owns the game window, and exits.
    /// </summary>
    public static bool SameGame(string profileExe, string exeName)
    {
        if (string.Equals(profileExe, exeName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var stem = Path.GetFileNameWithoutExtension(profileExe);
        var other = Path.GetFileNameWithoutExtension(exeName);
        return other.StartsWith(stem + "-Win", StringComparison.OrdinalIgnoreCase) && other.EndsWith("-Shipping", StringComparison.OrdinalIgnoreCase);
    }

    public static AppProfile CreateDesktop() => new()
    {
        Id = "desktop",
        Name = "Desktop",
        Presets = [new() { Name = "Normal" }, new() { Name = "Night (warm)", Color = new() { Temperature = 4000, Brightness = -8 } }],
    };

    public static AppProfile ForApp(string name, string exeName, string? exePath) => new()
    {
        Name = name,
        ExeName = exeName,
        ExePath = exePath,
        Presets = [new() { Name = "Normal" }], // blank: "New preset" adds premade, pasted or blank ones
    };

    /// <summary>Repairs what a hand-edited or older file could get wrong: no presets, an index out of range, wild values.</summary>
    internal void Normalize()
    {
        Presets = Presets.Where(p => p is not null).ToList();
        if (Presets.Count == 0)
        {
            Presets.Add(new Preset { Name = "Normal" });
        }

        foreach (var p in Presets)
        {
            p.Color = (p.Color ?? new()).Clamped();
            p.Name = string.IsNullOrWhiteSpace(p.Name) ? "Preset" : p.Name.Trim();
        }

        ActivePreset = Math.Clamp(ActivePreset, 0, Presets.Count - 1);
        if (string.IsNullOrWhiteSpace(Name))
        {
            Name = ExeName is { } exe ? Path.GetFileNameWithoutExtension(exe) : "Desktop";
        }
    }
}

/// <summary>Everything saved in settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>2: <see cref="KeepWhileInBackground"/> is on by default (files from 1.x are moved to it).</summary>
    public int FileVersion { get; set; } = 2;

    public AppProfile Desktop { get; set; } = AppProfile.CreateDesktop();

    public List<AppProfile> Profiles { get; set; } = [];

    /// <summary>Master switch (the toggle hotkey). Off: every monitor shows its normal picture.</summary>
    public bool EffectsEnabled { get; set; } = true;

    public string NextPresetHotkey { get; set; } = "Ctrl+Alt+G";

    /// <summary>Empty: no shortcut.</summary>
    public string PreviousPresetHotkey { get; set; } = "Ctrl+Alt+Shift+G";

    public string ToggleEffectsHotkey { get; set; } = "Ctrl+Alt+H";

    /// <summary>A small on-screen note (preset name) when a preset or profile changes.</summary>
    public bool ShowNotifications { get; set; } = true;

    /// <summary>Off (default): a game's preset is applied only to the monitor the game is on; the others keep the desktop's.</summary>
    public bool ApplyToAllMonitors { get; set; }

    /// <summary>On (default): a game's preset stays while the game is open, also when you alt-tab out of it.</summary>
    public bool KeepWhileInBackground { get; set; } = true;

    /// <summary>Saves one screenshot per game (on this PC only) to use as its before/after preview picture.</summary>
    public bool CaptureGameScreenshots { get; set; } = true;

    public bool UpdateAutomatically { get; set; } = true;

    /// <summary>Set once the first-run tips have been dismissed.</summary>
    public bool SeenWelcome { get; set; }

    [JsonIgnore]
    public IEnumerable<AppProfile> AllProfiles => Profiles.Prepend(Desktop);

    /// <summary>The profile for an exe; one for exactly that exe wins over one for its launcher.</summary>
    public AppProfile? FindByExe(string? exeName) =>
        Profiles.FirstOrDefault(p => string.Equals(p.ExeName, exeName, StringComparison.OrdinalIgnoreCase)) ?? Profiles.FirstOrDefault(p => p.Matches(exeName));

    /// <summary>
    /// The profile in effect: the foreground app's (when it has an enabled one), else with
    /// <see cref="KeepWhileInBackground"/> the first enabled profile whose app is still running, else the desktop's.
    /// </summary>
    public AppProfile Resolve(string? foregroundExe, Func<string, bool> isRunning)
    {
        if (FindByExe(foregroundExe) is { Enabled: true } front)
        {
            return front;
        }

        if (KeepWhileInBackground)
        {
            foreach (var p in Profiles)
            {
                if (p.Enabled && isRunning(p.ExeName!))
                {
                    return p;
                }
            }
        }

        return Desktop;
    }

    internal AppSettings Normalize()
    {
        Desktop ??= AppProfile.CreateDesktop();
        Desktop.ExeName = null;
        Desktop.Id = "desktop";
        Desktop.Normalize();
        Profiles = (Profiles ?? []).Where(p => p is not null && !string.IsNullOrWhiteSpace(p.ExeName))
            .GroupBy(p => p.ExeName!, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        foreach (var p in Profiles)
        {
            p.ExeName = p.ExeName!.Trim();
            p.Normalize();
        }

        if (FileVersion < 2)
        {
            // 1.x applied a game's preset only while the game was in front: a preset that vanished whenever you
            // looked at another window or this app's own panel. Now it stays until the game closes.
            KeepWhileInBackground = true;
            FileVersion = 2;
        }

        NextPresetHotkey ??= "";
        PreviousPresetHotkey ??= "";
        ToggleEffectsHotkey ??= "";
        return this;
    }
}
