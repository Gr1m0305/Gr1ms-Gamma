using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gr1msGamma.App.Engine;
using Gr1msGamma.App.Services;
using Gr1msGamma.App.Views;
using Gr1msGamma.Core.Effects;
using Gr1msGamma.Core.Profiles;

namespace Gr1msGamma.App.ViewModels;

/// <summary>A preset tile (tray panel, New preset menu): its name and a thumbnail of a picture with the preset applied.</summary>
public sealed partial class PresetTileViewModel(int index, string name) : ObservableObject
{
    public int Index => index;

    public string Name => name;

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private ImageSource? _thumbnail;

    /// <summary>The settings <see cref="Thumbnail"/> was drawn with.</summary>
    internal ColorSettings? Drawn { get; set; }
}

/// <summary>
/// The tray panel: effects on/off, the presets of a profile (the one in use when it opens), quick sliders for the
/// selected preset, the everyday switches, and a way into the window.
/// </summary>
public sealed partial class TrayViewModel : ObservableObject
{
    private static readonly string[] QuickSliders =
        [nameof(ColorSettings.Gamma), nameof(ColorSettings.Brightness), nameof(ColorSettings.Vibrance), nameof(ColorSettings.Temperature)];

    private readonly Coordinator _coordinator;
    private PreviewRenderer? _thumbs;
    private string? _thumbsUri;
    private bool _opening;

    internal TrayViewModel(Coordinator coordinator, SettingsViewModel settings)
    {
        _coordinator = coordinator;
        Settings = settings;
        Sliders = ColorSettings.Sliders.Where(s => QuickSliders.Contains(s.Property)).Select(s => new SliderViewModel(s, s.Default, OnSlider)).ToList();
        coordinator.StateChanged += () =>
        {
            if (IsOpen)
            {
                Refresh();
            }
        };
    }

    public SettingsViewModel Settings { get; }

    public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];

    public ObservableCollection<PresetTileViewModel> Presets { get; } = [];

    public IReadOnlyList<SliderViewModel> Sliders { get; }

    /// <summary>The profile whose presets are shown.</summary>
    [ObservableProperty]
    private ProfileItemViewModel? _shown;

    [ObservableProperty]
    private bool _effectsOn;

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private string _subtitle = "";

    [ObservableProperty]
    private string _adjustHeader = "";

    public string ToggleHotkey => _coordinator.Settings.ToggleEffectsHotkey;

    public string NextHotkey => _coordinator.Settings.NextPresetHotkey;

    public bool IsOpen { get; set; }

    public event Action<AppProfile>? OpenProfileRequested;

    public event Action? OpenSettingsRequested;

    public event Action? QuitRequested;

    /// <summary>Called as the panel opens: shows the profile in use.</summary>
    public void Open()
    {
        IsOpen = true;
        _opening = true;
        Profiles.Clear();
        foreach (var p in _coordinator.Settings.AllProfiles)
        {
            Profiles.Add(new ProfileItemViewModel(p));
        }

        Shown = Profiles.First(i => i.Profile == _coordinator.Active);
        _opening = false;
        Settings.Refresh();
        Refresh();
    }

    partial void OnShownChanged(ProfileItemViewModel? value)
    {
        if (!_opening)
        {
            Refresh();
        }
    }

    public void Refresh()
    {
        if (Shown?.Profile is not { } p)
        {
            return;
        }

        var s = _coordinator.Settings;
        var inUse = p == _coordinator.Active;
        EffectsOn = s.EffectsEnabled;
        Title = EffectsOn ? p.Active.Name : "Effects off";
        Subtitle = !EffectsOn ? "Normal picture on every monitor"
            : !inUse ? "Not in front right now"
            : p.IsDesktop ? "Desktop · every monitor"
            : $"{p.Name} · {(s.ApplyToAllMonitors || _coordinator.ActiveDevice is null ? "every monitor" : DisplayName(_coordinator.ActiveDevice))}";
        AdjustHeader = $"ADJUST · {p.Active.Name.ToUpperInvariant()}";
        OnPropertyChanged(nameof(ToggleHotkey));
        OnPropertyChanged(nameof(NextHotkey));

        if (Presets.Count != p.Presets.Count || Presets.Where((t, i) => t.Name != p.Presets[i].Name).Any())
        {
            Presets.Clear();
            for (var i = 0; i < p.Presets.Count; i++)
            {
                Presets.Add(new PresetTileViewModel(i, p.Presets[i].Name));
            }
        }

        foreach (var tile in Presets)
        {
            tile.IsActive = tile.Index == p.ActivePreset;
        }

        DrawThumbnails(p);
        foreach (var slider in Sliders)
        {
            var value = slider.Spec.Get(p.Active.Color);
            if (slider.Value != value)
            {
                slider.Load(value);
            }
        }
    }

    [RelayCommand]
    private void ToggleEffects() => _coordinator.ToggleEffects();

    [RelayCommand]
    private void SelectPreset(PresetTileViewModel tile)
    {
        if (Shown?.Profile is { } p)
        {
            _coordinator.Settings.EffectsEnabled = true;
            _coordinator.SelectPreset(p, tile.Index);
        }
    }

    [RelayCommand]
    private void OpenProfile()
    {
        if (Shown?.Profile is { } p)
        {
            OpenProfileRequested?.Invoke(p);
        }
    }

    [RelayCommand]
    private void OpenSettings() => OpenSettingsRequested?.Invoke();

    [RelayCommand]
    private void Quit() => QuitRequested?.Invoke();

    /// <summary>"\\.\DISPLAY2" → "Display 2".</summary>
    internal static string DisplayName(string device) => device.TrimStart('\\', '.').Replace("DISPLAY", "Display ", StringComparison.OrdinalIgnoreCase);

    private void OnSlider(SliderSpec spec, double value)
    {
        if (Shown?.Profile is { } p)
        {
            p.Active.Color = spec.Set(p.Active.Color, value);
            _coordinator.Changed();
        }
    }

    /// <summary>Each tile shows the profile's picture (its game screenshot or the editor's choice) with that preset applied.</summary>
    private void DrawThumbnails(AppProfile p)
    {
        var uri = PictureFor(p);
        if (uri != _thumbsUri)
        {
            _thumbsUri = uri;
            _thumbs = PreviewRenderer.Load(uri, 160);
            foreach (var tile in Presets)
            {
                tile.Drawn = null;
            }
        }

        if (_thumbs is null)
        {
            return;
        }

        foreach (var tile in Presets)
        {
            var color = p.Presets[tile.Index].Color;
            if (tile.Drawn == color)
            {
                continue;
            }

            _thumbs.Render(color);
            var copy = new WriteableBitmap(_thumbs.After);
            copy.Freeze();
            tile.Thumbnail = copy;
            tile.Drawn = color;
        }
    }

    /// <summary>The editor's rules: the chosen picture, else the game's screenshot, else a sample that suits the presets.</summary>
    private static string PictureFor(AppProfile p)
    {
        var capture = p.ExeName is { } exe ? AppPaths.CaptureFor(exe) : null;
        return p.PreviewImage switch
        {
            { } key when key.StartsWith("sample:", StringComparison.Ordinal) => ProfileEditorViewModel.SampleUri(key),
            ProfileEditorViewModel.CaptureKey when File.Exists(capture) => capture!,
            { } path when path != ProfileEditorViewModel.CaptureKey && File.Exists(path) => path,
            _ when File.Exists(capture) => capture!,
            _ => ProfileEditorViewModel.SampleUri(p.Presets.Any(x => x.Color.NeedsRamp) ? "sample:alley" : "sample:neon"),
        };
    }
}
