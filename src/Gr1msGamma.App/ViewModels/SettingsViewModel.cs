using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gr1msGamma.App.Engine;
using Gr1msGamma.App.Services;
using Gr1msGamma.Core.Profiles;
using Microsoft.Extensions.Logging.Abstractions;
using Forms = System.Windows.Forms;

namespace Gr1msGamma.App.ViewModels;

/// <summary>The Settings page: general switches, shortcuts, display status, updates, about.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly Coordinator _coordinator;
    private readonly UpdateService _updates;
    private readonly StartupRegistration _startup = new(NullLogger<StartupRegistration>.Instance);

    internal SettingsViewModel(Coordinator coordinator, UpdateService updates)
    {
        _coordinator = coordinator;
        _updates = updates;
        updates.StateChanged += () => OnPropertyChanged(nameof(Update));
        coordinator.StateChanged += () =>
        {
            OnPropertyChanged(nameof(NextFailure));
            OnPropertyChanged(nameof(PreviousFailure));
            OnPropertyChanged(nameof(ToggleFailure));
        };
    }

    private AppSettings S => _coordinator.Settings;

    public bool StartWithWindows
    {
        get => _startup.IsEnabled;
        set
        {
            _startup.Set(value);
            OnPropertyChanged();
        }
    }

    public bool ShowNotifications
    {
        get => S.ShowNotifications;
        set => Set(v => S.ShowNotifications = v, value);
    }

    public bool ApplyToAllMonitors
    {
        get => S.ApplyToAllMonitors;
        set => Set(v => S.ApplyToAllMonitors = v, value);
    }

    public bool KeepWhileInBackground
    {
        get => S.KeepWhileInBackground;
        set => Set(v => S.KeepWhileInBackground = v, value);
    }

    public bool CaptureGameScreenshots
    {
        get => S.CaptureGameScreenshots;
        set => Set(v => S.CaptureGameScreenshots = v, value);
    }

    public bool UpdateAutomatically
    {
        get => S.UpdateAutomatically;
        set => Set(v => S.UpdateAutomatically = v, value);
    }

    public string NextHotkey => S.NextPresetHotkey;

    public string PreviousHotkey => S.PreviousPresetHotkey;

    public string ToggleHotkey => S.ToggleEffectsHotkey;

    public string NextFailure => Failure(AppHotkey.NextPreset);

    public string PreviousFailure => Failure(AppHotkey.PreviousPreset);

    public string ToggleFailure => Failure(AppHotkey.ToggleEffects);

    [ObservableProperty]
    private string _hotkeyMessage = "";

    /// <summary>One line per monitor: its name, size, and whether the gamma ramp works there.</summary>
    public IReadOnlyList<string> Monitors => Forms.Screen.AllScreens.Select(s =>
    {
        var state = _coordinator.Gamma.Unsupported.Contains(s.DeviceName) ? "no gamma control (HDR on, or a virtual display)"
            : _coordinator.Gamma.Limited.TryGetValue(s.DeviceName, out var strength) ? strength == 0 ? "Windows refused the current preset" : $"Windows limited the current preset to {strength:P0}"
            : "ready";
        return $"{s.DeviceName.TrimStart('\\', '.')}{(s.Primary ? " (main)" : "")} · {s.Bounds.Width} × {s.Bounds.Height} · {state}";
    }).ToList();

    public string VibranceMethod => _coordinator.VibranceMethod;

    public bool RangeUnlocked => GammaRange.IsUnlocked;

    public string RangeText => RangeUnlocked
        ? "Allowed: Windows accepts any preset."
        : "Windows refuses very strong gamma changes (deep darkening, very warm temperatures) unless this is allowed. Needs admin rights once.";

    [ObservableProperty]
    private string _rangeMessage = "";

    public UpdateState Update => _updates.State;

    public string Version => $"Version {AppInfo.Version}";

    public string DataFolder => AppPaths.Root;

    /// <summary>Re-reads what other code may have changed (shown each time the page opens).</summary>
    public void Refresh()
    {
        OnPropertyChanged(string.Empty);
    }

    /// <summary>A recorded shortcut ("" = none). Refused when another of ours already uses it.</summary>
    public void SetHotkey(AppHotkey which, string text)
    {
        var others = new Dictionary<AppHotkey, string>
        {
            [AppHotkey.NextPreset] = S.NextPresetHotkey,
            [AppHotkey.PreviousPreset] = S.PreviousPresetHotkey,
            [AppHotkey.ToggleEffects] = S.ToggleEffectsHotkey,
        };
        others.Remove(which);
        if (text.Length > 0 && others.Values.Contains(text, StringComparer.OrdinalIgnoreCase))
        {
            HotkeyMessage = $"{text} is already used by another shortcut here.";
            return;
        }

        HotkeyMessage = "";
        switch (which)
        {
            case AppHotkey.NextPreset:
                S.NextPresetHotkey = text;
                break;
            case AppHotkey.PreviousPreset:
                S.PreviousPresetHotkey = text;
                break;
            case AppHotkey.ToggleEffects:
                S.ToggleEffectsHotkey = text;
                break;
        }

        _coordinator.ApplyHotkeys();
        _coordinator.Changed();
        Refresh();
    }

    [RelayCommand]
    private void UnlockRange()
    {
        RangeMessage = GammaRange.RequestUnlock()
            ? "Done. Stronger presets work after you restart Windows (sometimes straight away)."
            : "Nothing changed (the Windows prompt was declined).";
        _coordinator.Changed();
        Refresh();
    }

    [RelayCommand]
    private Task CheckForUpdates() => _updates.CheckAsync();

    [RelayCommand]
    private void InstallUpdate() => _updates.InstallNow();

    [RelayCommand]
    private static void OpenFolder(string which)
    {
        var path = which == "logs" ? AppPaths.LogsDir : AppPaths.Root;
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    private string Failure(AppHotkey which) =>
        _coordinator.HotkeyFailures.TryGetValue(which, out var why) ? $"Not working: {why}." : "";

    private void Set(Action<bool> apply, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        apply(value);
        _coordinator.Changed();
        OnPropertyChanged(name);
    }
}
