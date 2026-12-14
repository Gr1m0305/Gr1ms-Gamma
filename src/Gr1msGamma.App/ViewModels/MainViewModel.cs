using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gr1msGamma.App.Engine;
using Gr1msGamma.App.Services;
using Gr1msGamma.App.Setup;
using Gr1msGamma.Core.Profiles;

namespace Gr1msGamma.App.ViewModels;

/// <summary>A row of the profile list.</summary>
public sealed partial class ProfileItemViewModel(AppProfile profile) : ObservableObject
{
    internal AppProfile Profile => profile;

    public string Name => profile.Name;

    public string Subtitle => profile.IsDesktop ? "When no game is in front"
        : !profile.Enabled ? $"{profile.ExeName} · off"
        : $"{profile.ExeName} · {profile.Presets.Count} presets";

    public string ActivePresetName => profile.Active.Name;

    public ImageSource? Icon => AppIcons.For(profile.ExePath);

    public bool IsDesktop => profile.IsDesktop;

    [ObservableProperty]
    private bool _isInUse;

    public void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(ActivePresetName));
        OnPropertyChanged(nameof(Icon));
    }
}

/// <summary>An app the picker offers: a program with a window open now, or an exe picked from disk.</summary>
public sealed record AppCandidate(string Name, string ExeName, string? ExePath);

/// <summary>The main window: profile list on the left, the selected profile's editor (or Settings) on the right.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly Coordinator _coordinator;

    internal MainViewModel(Coordinator coordinator, SettingsViewModel settings)
    {
        _coordinator = coordinator;
        Settings = settings;
        foreach (var p in coordinator.Settings.AllProfiles)
        {
            Profiles.Add(new ProfileItemViewModel(p));
        }

        Selected = Profiles[0];
        coordinator.StateChanged += Refresh;
        coordinator.CaptureSaved += exe => Editor?.CaptureSaved(exe);
        Refresh();
    }

    public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];

    public SettingsViewModel Settings { get; }

    [ObservableProperty]
    private ProfileItemViewModel? _selected;

    [ObservableProperty]
    private ProfileEditorViewModel? _editor;

    [ObservableProperty]
    private bool _showSettings;

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private bool _effectsOn;

    public string NextHotkey => _coordinator.Settings.NextPresetHotkey;

    public string ToggleHotkey => _coordinator.Settings.ToggleEffectsHotkey;

    public bool ShowWelcome => !_coordinator.Settings.SeenWelcome;

    /// <summary>The view's app picker; null when cancelled.</summary>
    public Func<IReadOnlyCollection<string>, AppCandidate?>? PickApp { get; set; }


    /// <summary>Shown when something can't be done (an import that isn't a profile).</summary>
    public Action<string>? ShowMessage { get; set; }

    /// <summary>Wires an editor's view callbacks (the window sets this).</summary>
    public Action<ProfileEditorViewModel>? ConfigureEditor { get; set; }

    partial void OnSelectedChanged(ProfileItemViewModel? value)
    {
        Editor?.StopScreenPreview();
        if (value is null)
        {
            Editor = null;
            return;
        }

        var editor = new ProfileEditorViewModel(value.Profile, _coordinator, value.Refresh);
        editor.RemoveRequested += () => RemoveProfile(value);
        ConfigureEditor?.Invoke(editor);
        Editor = editor;
        ShowSettings = false;
    }

    partial void OnShowSettingsChanged(bool value)
    {
        if (value)
        {
            Editor?.StopScreenPreview();
            Settings.Refresh();
        }
    }

    [RelayCommand]
    private void OpenSettings() => ShowSettings = true;

    /// <summary>Opens a profile's editor (from the tray).</summary>
    public void Show(AppProfile profile)
    {
        Selected = Profiles.FirstOrDefault(i => i.Profile == profile) ?? Selected;
        ShowSettings = false;
    }

    [RelayCommand]
    private void SelectProfile(ProfileItemViewModel item)
    {
        if (Selected == item)
        {
            ShowSettings = false;
        }

        Selected = item;
    }

    [RelayCommand]
    private void ToggleEffects() => _coordinator.ToggleEffects();

    [RelayCommand]
    private void AddApp()
    {
        var taken = _coordinator.Settings.Profiles.Select(p => p.ExeName!).ToList();
        if (PickApp?.Invoke(taken) is { } app)
        {
            Add(app);
        }
    }

    /// <summary>A code from "Copy all presets": its presets become a profile for the app picked next.</summary>
    [RelayCommand]
    private void PasteProfileCode()
    {
        string? text = null;
        try
        {
            text = System.Windows.Clipboard.GetText();
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Another app has the clipboard open: treated as "no code".
        }

        if (!PresetCode.TryDecode(text, out var presets))
        {
            ShowMessage?.Invoke($"The clipboard doesn't hold a profile code. Copy one first (use \"Copy all presets\" on a profile; codes start with {PresetCode.Prefix}).");
            return;
        }

        var taken = _coordinator.Settings.Profiles.Select(p => p.ExeName!).ToList();
        if (PickApp?.Invoke(taken) is not { } app)
        {
            return;
        }

        if (_coordinator.Settings.FindByExe(app.ExeName) is { } existing)
        {
            // The app already has a profile: add the presets to it rather than replacing anything.
            existing.Presets.AddRange(presets);
            _coordinator.Changed();
            Selected = null; // a fresh editor shows the new presets
            Selected = Profiles.First(i => i.Profile == existing);
            return;
        }

        var profile = AppProfile.ForApp(app.Name, app.ExeName, app.ExePath);
        profile.Presets = presets;
        AddProfile(profile);
    }

    [RelayCommand]
    private void DismissWelcome()
    {
        _coordinator.Settings.SeenWelcome = true;
        _coordinator.Changed();
        OnPropertyChanged(nameof(ShowWelcome));
    }

    [RelayCommand]
    private static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

    /// <summary>An exe or shortcut dropped on the window (or picked): adds a profile for it, or selects its existing one.</summary>
    public void AddFromFile(string path)
    {
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            path = ShellLink.ReadTarget(path) ?? "";
        }

        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            ShowMessage?.Invoke("Drop a game's .exe file or its shortcut to add a profile for it.");
            return;
        }

        Add(new AppCandidate(FriendlyName(path), Path.GetFileName(path), path));
    }

    /// <summary>A readable name for an exe: its product name or description, else its file name.</summary>
    public static string FriendlyName(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            foreach (var name in new[] { info.ProductName, info.FileDescription })
            {
                if (!string.IsNullOrWhiteSpace(name) && name.Length <= 48 && !name.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
                {
                    return name.Trim();
                }
            }
        }
        catch (FileNotFoundException)
        {
        }

        return Path.GetFileNameWithoutExtension(exePath);
    }

    private void Add(AppCandidate app)
    {
        if (_coordinator.Settings.FindByExe(app.ExeName) is { } existing)
        {
            Selected = Profiles.First(i => i.Profile == existing);
            return;
        }

        AddProfile(AppProfile.ForApp(app.Name, app.ExeName, app.ExePath));
    }

    private void AddProfile(AppProfile profile)
    {
        _coordinator.Settings.Profiles.Add(profile);
        var item = new ProfileItemViewModel(profile);
        Profiles.Add(item);
        Selected = item;
        _coordinator.Changed();
    }

    private void RemoveProfile(ProfileItemViewModel item)
    {
        Editor?.StopScreenPreview();
        _coordinator.Settings.Profiles.Remove(item.Profile);
        var index = Profiles.IndexOf(item);
        Profiles.Remove(item);
        Selected = Profiles[Math.Clamp(index - 1, 0, Profiles.Count - 1)];
        _coordinator.Changed();
    }

    private void Refresh()
    {
        var active = _coordinator.Active;
        foreach (var item in Profiles)
        {
            item.IsInUse = item.Profile == active;
            item.Refresh();
        }

        EffectsOn = _coordinator.Settings.EffectsEnabled;
        StatusText = !EffectsOn ? "Effects are off: every monitor shows its normal picture."
            : _coordinator.IsPreviewing ? "Previewing the preset on your screen."
            : active.IsDesktop ? $"In use: Desktop · {active.Active.Name}"
            : $"In use: {active.Name} · {active.Active.Name} ({active.ActivePreset + 1} of {active.Presets.Count})";
        OnPropertyChanged(nameof(NextHotkey));
        OnPropertyChanged(nameof(ToggleHotkey));
        Editor?.SyncFromModel();
    }
}
