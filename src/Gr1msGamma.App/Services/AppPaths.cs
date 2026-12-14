using System.IO;

namespace Gr1msGamma.App.Services;

/// <summary>Every file location the app uses.</summary>
internal static class AppPaths
{
    public static string Root { get; private set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gr1msGamma");

    /// <summary><c>--data-dir</c> (testing): settings, logs and downloads go in this folder instead.</summary>
    public static void UseRoot(string directory) => Root = Path.GetFullPath(directory);

    public static string SettingsFile => Path.Combine(Root, "settings.json");

    public static string LogsDir => Path.Combine(Root, "logs");

    /// <summary>Downloaded updates wait here until they are installed.</summary>
    public static string UpdatesDir => Path.Combine(Root, "updates");

    /// <summary>One screenshot per game, for its before/after preview.</summary>
    public static string CapturesDir => Path.Combine(Root, "captures");

    /// <summary>Exists while monitors show a preset; still there at start means the last run crashed.</summary>
    public static string EffectsMarker => Path.Combine(Root, "effects-active");

    public static string CaptureFor(string exeName) => Path.Combine(CapturesDir, Path.GetFileNameWithoutExtension(exeName) + ".jpg");
}
