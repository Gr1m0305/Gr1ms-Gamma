using System.IO;
using System.Windows.Threading;
using Gr1msGamma.App.Native;
using Gr1msGamma.App.Services;
using Gr1msGamma.App.Views;
using Gr1msGamma.Core.Effects;
using Gr1msGamma.Core.Profiles;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Gr1msGamma.App.Engine;

/// <summary>
/// Decides what every monitor shows and puts it there: the foreground app's profile (its active preset) on the
/// monitor it is on, the desktop profile everywhere else; the hotkeys cycle and toggle; an on-screen note says what
/// changed. Everything runs on the UI thread.
/// </summary>
internal sealed class Coordinator : IDisposable
{
    private static readonly TimeSpan CaptureAfter = TimeSpan.FromSeconds(10);

    private readonly SettingsStore _store;
    private readonly GammaEngine _gamma;
    private readonly VibranceEngine _vibrance;
    private readonly ForegroundWatcher _watcher = new();
    private readonly HotkeyManager _hotkeys;
    private readonly ILogger _logger;
    private readonly DispatcherTimer _slow = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly HashSet<string> _captured = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _lastDevice = [];
    private OsdWindow? _osd;
    private ColorSettings? _preview;
    private DateTime _frontSince;
    private string? _frontExe;
    private bool _disposed;

    public Coordinator(AppSettings settings, SettingsStore store, ILoggerFactory loggers)
    {
        Settings = settings;
        _store = store;
        _logger = loggers.CreateLogger<Coordinator>();
        _gamma = new GammaEngine(loggers.CreateLogger<GammaEngine>());
        _vibrance = new VibranceEngine(loggers.CreateLogger<VibranceEngine>(), File.Exists(AppPaths.EffectsMarker));
        _hotkeys = new HotkeyManager(loggers.CreateLogger<HotkeyManager>());
        Active = settings.Desktop;

        _watcher.Changed += () => Evaluate(announce: true);
        _hotkeys.Pressed += OnHotkey;
        _slow.Tick += (_, _) => SlowTick();
        _save.Tick += (_, _) => SaveNow();
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
    }

    public AppSettings Settings { get; }

    /// <summary>The profile in effect now.</summary>
    public AppProfile Active { get; private set; }

    /// <summary>The monitor of the profile in effect (null for the desktop profile).</summary>
    public string? ActiveDevice { get; private set; }

    public ForegroundApp? Foreground => _watcher.Current;

    public bool IsPreviewing => _preview is not null;

    public IReadOnlyDictionary<AppHotkey, string> HotkeyFailures => _hotkeys.Failures;

    public GammaEngine Gamma => _gamma;

    public string VibranceMethod => _vibrance.Method(Devices());

    /// <summary>Raised after anything a window or the tray shows may have changed.</summary>
    public event Action? StateChanged;

    /// <summary>A game screenshot was saved (its exe name).</summary>
    public event Action<string>? CaptureSaved;

    public void Start()
    {
        ApplyHotkeys();
        _watcher.Start();
        _slow.Start();
    }

    public static IReadOnlyList<string> Devices() => Forms.Screen.AllScreens.Select(s => s.DeviceName).ToList();

    /// <summary>The editor's "Preview on my screen": shows <paramref name="color"/> on every monitor until set to null.</summary>
    public void SetPreview(ColorSettings? color)
    {
        _preview = color;
        Evaluate();
    }

    /// <summary>Makes a preset the one in use for its profile (the editor's chips, the tray menu).</summary>
    public void SelectPreset(AppProfile profile, int index)
    {
        profile.ActivePreset = Math.Clamp(index, 0, profile.Presets.Count - 1);
        Changed();
    }

    /// <summary>Anything in <see cref="Settings"/> changed: save soon and show it.</summary>
    public void Changed()
    {
        _save.Stop();
        _save.Start();
        Evaluate();
    }

    public void ApplyHotkeys()
    {
        _hotkeys.SetBindings(new Dictionary<AppHotkey, string>
        {
            [AppHotkey.NextPreset] = Settings.NextPresetHotkey,
            [AppHotkey.PreviousPreset] = Settings.PreviousPresetHotkey,
            [AppHotkey.ToggleEffects] = Settings.ToggleEffectsHotkey,
        });
        StateChanged?.Invoke();
    }

    public void ToggleEffects()
    {
        Settings.EffectsEnabled = !Settings.EffectsEnabled;
        Changed();
        Announce(Settings.EffectsEnabled ? $"Effects on · {Active.Active.Name}" : "Effects off", Settings.EffectsEnabled ? Active.Name : "Normal picture on every monitor", -1);
    }

    /// <summary>The next (+1) or previous (−1) preset of the profile in effect.</summary>
    public void Cycle(int direction)
    {
        Settings.EffectsEnabled = true;
        var preset = Active.Cycle(direction);
        Changed();
        Announce(preset.Name, $"{Active.Name} · {Active.ActivePreset + 1} of {Active.Presets.Count}", Active.ActivePreset);
    }

    /// <summary>True while nothing is going on that an update restart would interrupt.</summary>
    public bool IsQuietMoment() => Active.IsDesktop && _preview is null;

    public void SaveNow()
    {
        _save.Stop();
        try
        {
            _store.Save(Settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Couldn't save settings");
        }
    }

    /// <summary>Puts every monitor back to normal (on quit and before setup replaces the app).</summary>
    public void RestoreDisplays()
    {
        _gamma.RestoreAll();
        _vibrance.RestoreAll();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _slow.Stop();
        _watcher.Dispose();
        _hotkeys.Dispose();
        SaveNow();
        RestoreDisplays();
        _vibrance.Dispose();
        _osd?.Close();
    }

    private void Evaluate(bool announce = false)
    {
        if (_disposed)
        {
            return;
        }

        var front = _watcher.Current;
        List<string>? running = null; // one process list per evaluation, and only if a profile needs it
        var profile = Settings.Resolve(front?.ExeName, exe => (running ??= ForegroundWatcher.RunningExes()).Any(n => AppProfile.SameGame(exe, n)));
        var inFront = !profile.IsDesktop && profile.Matches(front?.ExeName);
        if (inFront)
        {
            if (front!.ExePath is { } path)
            {
                profile.ExePath = path;
            }

            if (front.Device is { } d)
            {
                _lastDevice[profile.Id] = d;
            }
        }

        var switched = profile != Active;
        Active = profile;
        ActiveDevice = profile.IsDesktop ? null : _lastDevice.GetValueOrDefault(profile.Id);

        var on = Settings.EffectsEnabled;
        var desktop = on && Settings.Desktop.Enabled ? Settings.Desktop.Active.Color : null;
        var game = on && !profile.IsDesktop ? profile.Active.Color : null;
        var targets = new Dictionary<string, ColorSettings?>(StringComparer.OrdinalIgnoreCase);
        foreach (var device in Devices())
        {
            var onGameMonitor = Settings.ApplyToAllMonitors || ActiveDevice is null || string.Equals(device, ActiveDevice, StringComparison.OrdinalIgnoreCase);
            targets[device] = _preview ?? (game is not null && onGameMonitor ? game : desktop);
        }

        _gamma.Apply(targets);
        _vibrance.Apply(targets, ActiveDevice);

        if (switched)
        {
            _logger.LogInformation("Profile in effect: {Profile} ({Preset})", profile.Name, profile.Active.Name);
            if (announce && !profile.IsDesktop && on)
            {
                Announce(profile.Active.Name, $"{profile.Name} · {profile.ActivePreset + 1} of {profile.Presets.Count}", profile.ActivePreset);
            }
        }

        StateChanged?.Invoke();
    }

    private void SlowTick()
    {
        if (Settings.KeepWhileInBackground)
        {
            Evaluate(); // a game in the background may have closed
        }

        _gamma.Reassert();
        CaptureIfDue();
    }

    /// <summary>One screenshot per game per run, once it has been in front for a while (the preview's "your game" picture).</summary>
    private void CaptureIfDue()
    {
        var front = _watcher.Current;
        // Named after the profile's exe, which may be the launcher of the exe in front.
        var exe = !Active.IsDesktop && Active.Matches(front?.ExeName) ? Active.ExeName : null;
        if (exe != _frontExe)
        {
            _frontExe = exe;
            _frontSince = DateTime.UtcNow;
            return;
        }

        if (exe is null || !Settings.CaptureGameScreenshots || _captured.Contains(exe) || front!.Device is null
            || DateTime.UtcNow - _frontSince < CaptureAfter)
        {
            return;
        }

        _captured.Add(exe);
        try
        {
            if (ScreenCapture.TryCapture(front.Device, AppPaths.CaptureFor(exe)))
            {
                _logger.LogInformation("Saved a preview screenshot of {Exe}", exe);
                CaptureSaved?.Invoke(exe);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException)
        {
            _logger.LogDebug(ex, "Couldn't capture {Exe}", exe);
        }
    }

    private void OnHotkey(AppHotkey hotkey)
    {
        switch (hotkey)
        {
            case AppHotkey.NextPreset:
                Cycle(+1);
                break;
            case AppHotkey.PreviousPreset:
                Cycle(-1);
                break;
            case AppHotkey.ToggleEffects:
                ToggleEffects();
                break;
        }
    }

    private void Announce(string title, string subtitle, int index)
    {
        if (!Settings.ShowNotifications)
        {
            return;
        }

        _osd ??= new OsdWindow();
        NativeMethods.RECT? monitor = null;
        if (_watcher.Current is { Window: var w } && w != IntPtr.Zero && NativeMethods.MonitorOf(w) is { } m)
        {
            monitor = m.Bounds;
        }

        _osd.Flash(title, subtitle, index, Active.Presets.Count, monitor);
    }

    private void OnDisplaysChanged(object? sender, EventArgs e)
    {
        // Windows resets every ramp on a display change; read them again and put the presets back.
        _gamma.DisplaysChanged(Devices());
        Evaluate();
    }
}
