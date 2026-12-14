using System.Globalization;

namespace Gr1msGamma.App.Services;

/// <summary>Command-line flags.</summary>
internal sealed record AppArgs
{
    /// <summary>Start in the notification area without opening the window (the Windows startup entry uses this).</summary>
    public bool Tray { get; init; }

    /// <summary>Show the installer (also implied when the exe's file name contains "setup").</summary>
    public bool Setup { get; init; }

    /// <summary>Remove the installed copy (Apps &amp; features runs this).</summary>
    public bool Uninstall { get; init; }

    /// <summary>With <see cref="Setup"/> / <see cref="Uninstall"/>: no windows, default choices.</summary>
    public bool Quiet { get; init; }

    /// <summary>With <see cref="Quiet"/> setup: start the installed app when done (updates use this).</summary>
    public bool LaunchWhenDone { get; init; }

    /// <summary>Setup first waits (up to 20 s) for this process to exit: the copy being updated.</summary>
    public int? WaitForProcess { get; init; }

    /// <summary>Testing only: setup puts the install folder, shortcuts and registry entries under this folder.</summary>
    public string? SetupSandbox { get; init; }

    /// <summary>Testing: keep settings, logs and downloads in this folder.</summary>
    public string? DataDir { get; init; }

    /// <summary>Testing: read releases from this address (a GitHub-style "latest release" JSON) instead of GitHub.</summary>
    public string? UpdateFeed { get; init; }

    /// <summary>Never look for updates.</summary>
    public bool NoUpdateCheck { get; init; }

    /// <summary>Render the windows and before/after pictures to PNGs in this folder, then exit (documentation).</summary>
    public string? ScreenshotsDir { get; init; }

    /// <summary>Quit after this many seconds (automation).</summary>
    public double? ExitAfterSeconds { get; init; }

    /// <summary>Elevated helper: write GdiICMGammaRange and exit.</summary>
    public bool UnlockGammaRange { get; init; }

    public IReadOnlyList<string> Unknown { get; init; } = [];

    public static AppArgs Parse(IReadOnlyList<string> args)
    {
        var result = new AppArgs();
        var unknown = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            string? Next() => i + 1 < args.Count ? args[++i] : null;
            switch (args[i].ToLowerInvariant())
            {
                case "--tray":
                    result = result with { Tray = true };
                    break;
                case "--setup":
                    result = result with { Setup = true };
                    break;
                case "--uninstall":
                    result = result with { Uninstall = true };
                    break;
                case "--quiet":
                    result = result with { Quiet = true };
                    break;
                case "--launch":
                    result = result with { LaunchWhenDone = true };
                    break;
                case "--wait-for":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid) && pid > 0)
                    {
                        result = result with { WaitForProcess = pid };
                    }

                    break;
                case "--setup-sandbox":
                    result = result with { SetupSandbox = Next() };
                    break;
                case "--data-dir":
                    result = result with { DataDir = Next() };
                    break;
                case "--update-feed":
                    result = result with { UpdateFeed = Next() };
                    break;
                case "--no-update-check":
                    result = result with { NoUpdateCheck = true };
                    break;
                case "--screenshots":
                    result = result with { ScreenshotsDir = Next() ?? "docs/screenshots" };
                    break;
                case "--exit-after":
                    if (double.TryParse(Next(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
                    {
                        result = result with { ExitAfterSeconds = seconds };
                    }

                    break;
                case "--unlock-gamma-range":
                    result = result with { UnlockGammaRange = true };
                    break;
                default:
                    unknown.Add(args[i]);
                    break;
            }
        }

        return result with { Unknown = unknown };
    }
}
