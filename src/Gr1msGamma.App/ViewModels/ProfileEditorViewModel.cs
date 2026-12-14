using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gr1msGamma.App.Engine;
using Gr1msGamma.App.Services;
using Gr1msGamma.App.Views;
using Gr1msGamma.Core.Effects;
using Gr1msGamma.Core.Profiles;

namespace Gr1msGamma.App.ViewModels;

/// <summary>One slider of the preset editor.</summary>
public sealed partial class SliderViewModel(SliderSpec spec, double value, Action<SliderSpec, double> changed) : ObservableObject
{
    private double _value = value;

    public SliderSpec Spec => spec;

    public double Value
    {
        get => _value;
        set
        {
            value = Math.Round(Math.Clamp(value, spec.Min, spec.Max) / spec.Step) * spec.Step;
            if (SetProperty(ref _value, value))
            {
                OnPropertyChanged(nameof(Text));
                OnPropertyChanged(nameof(IsChanged));
                changed(spec, value);
            }
        }
    }

    public string Text => _value.ToString(spec.Format, System.Globalization.CultureInfo.CurrentCulture);

    public bool IsChanged => Math.Abs(_value - spec.Default) > spec.Step / 2;

    /// <summary>Sets the value without telling the editor (when a whole preset is loaded).</summary>
    public void Load(double value)
    {
        _value = value;
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsChanged));
    }

    [RelayCommand]
    private void Reset() => Value = spec.Default;
}

/// <summary>A preset's chip in the row above the editor.</summary>
public sealed partial class PresetChipViewModel(string name, int index) : ObservableObject
{
    [ObservableProperty]
    private string _name = name;

    [ObservableProperty]
    private bool _isSelected;

    public int Index { get; } = index;

    public string Number => (Index + 1).ToString();
}

/// <summary>A choice of picture for the before/after preview.</summary>
public sealed record PreviewSource(string Key, string Label, string Uri);

/// <summary>Editing one profile: its name, its presets (chips) and the selected preset's sliders, with the preview.</summary>
public sealed partial class ProfileEditorViewModel : ObservableObject
{
    /// <summary>Real photos of dark places (CC0, Wikimedia Commons: Assets/Samples/CREDITS.md). Key, label.</summary>
    private static readonly (string Key, string Label)[] Samples =
    [
        ("sample:alley", "Night alley"),
        ("sample:street", "Dark street"),
        ("sample:neon", "Neon street"),
    ];

    public const string CaptureKey = "capture";

    private readonly Coordinator _coordinator;
    private readonly Action _profileChanged;
    private PreviewRenderer? _renderer;
    private bool _loading;

    internal ProfileEditorViewModel(AppProfile profile, Coordinator coordinator, Action profileChanged)
    {
        Profile = profile;
        _coordinator = coordinator;
        _profileChanged = profileChanged;
        foreach (var spec in ColorSettings.Sliders)
        {
            var slider = new SliderViewModel(spec, spec.Default, OnSlider);
            (spec.Group == 0 ? LightSliders : ColorSliders).Add(slider);
        }

        RebuildChips();
        LoadPreset();
        RefreshPreviewSources();
    }

    internal AppProfile Profile { get; }

    public bool IsDesktop => Profile.IsDesktop;

    public string Name
    {
        get => Profile.Name;
        set
        {
            if (!IsDesktop && !string.IsNullOrWhiteSpace(value) && value != Profile.Name)
            {
                Profile.Name = value.Trim();
                OnPropertyChanged();
                Changed();
            }
        }
    }

    public string Subtitle => IsDesktop
        ? "Used whenever no app with a profile is in front. Normal changes nothing."
        : Profile.ExePath ?? Profile.ExeName ?? "";

    public ImageSource? Icon => AppIcons.For(Profile.ExePath);

    public bool Enabled
    {
        get => Profile.Enabled;
        set
        {
            if (value != Profile.Enabled)
            {
                Profile.Enabled = value;
                OnPropertyChanged();
                Changed();
            }
        }
    }

    public ObservableCollection<PresetChipViewModel> Presets { get; } = [];

    public ObservableCollection<SliderViewModel> LightSliders { get; } = [];

    public ObservableCollection<SliderViewModel> ColorSliders { get; } = [];

    public string PresetName
    {
        get => Profile.Active.Name;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && value != Profile.Active.Name)
            {
                Profile.Active.Name = value.Trim();
                Presets[Profile.ActivePreset].Name = Profile.Active.Name;
                OnPropertyChanged();
                Changed();
            }
        }
    }

    public bool CanDeletePreset => Profile.Presets.Count > 1;

    public bool CanMoveLeft => Profile.ActivePreset > 0;

    public bool CanMoveRight => Profile.ActivePreset < Profile.Presets.Count - 1;

    public ObservableCollection<PreviewSource> PreviewSources { get; } = [];

    [ObservableProperty]
    private PreviewSource? _previewSource;

    [ObservableProperty]
    private ImageSource? _beforeImage;

    [ObservableProperty]
    private ImageSource? _afterImage;

    [ObservableProperty]
    private double _split = 0.5;

    /// <summary>"Preview on my screen": the preset is shown on every monitor while this is on.</summary>
    [ObservableProperty]
    private bool _previewOnScreen;

    /// <summary>Why the screen may not match the preview (Windows limited the ramp), or empty.</summary>
    [ObservableProperty]
    private string _limitText = "";

    /// <summary>Asks the view for a picture file (the preview's "Your picture…").</summary>
    public Func<string?>? PickImage { get; set; }

    /// <summary>Asks the view where to save an exported profile.</summary>
    public Func<string, string?>? PickExportFile { get; set; }

    /// <summary>Asks the view to confirm removing the profile.</summary>
    public Func<string, bool>? Confirm { get; set; }

    public event Action? RemoveRequested;

    /// <summary>The hotkey cycled (or the tray picked) another preset of this profile: show it.</summary>
    public void SyncFromModel()
    {
        if (Presets.Count != Profile.Presets.Count || !Presets[Profile.ActivePreset].IsSelected)
        {
            RebuildChips();
            LoadPreset();
        }

        var limited = _coordinator.Gamma.Limited;
        LimitText = limited.Count == 0 ? ""
            : limited.Values.Min() == 0 ? "Windows refused this preset's gamma change on at least one monitor. Settings → Display can lift the limit."
            : $"Windows allowed only {limited.Values.Min():P0} of this preset on at least one monitor. Settings → Display can lift the limit.";
    }

    /// <summary>A new screenshot of this game was saved: show it if it is the chosen picture.</summary>
    public void CaptureSaved(string exe)
    {
        if (Profile.Matches(exe))
        {
            RefreshPreviewSources();
        }
    }

    /// <summary>Turns the on-screen preview off (window hidden or another profile selected).</summary>
    public void StopScreenPreview() => PreviewOnScreen = false;

    partial void OnPreviewOnScreenChanged(bool value) => _coordinator.SetPreview(value ? Profile.Active.Color : null);

    partial void OnPreviewSourceChanged(PreviewSource? value)
    {
        if (value is null)
        {
            return;
        }

        _renderer = PreviewRenderer.Load(value.Uri);
        BeforeImage = _renderer?.Before;
        AfterImage = _renderer?.After;
        Render();
        if (!_loading && Profile.PreviewImage != value.Key)
        {
            Profile.PreviewImage = value.Key;
            Changed();
        }
    }

    [RelayCommand]
    private void SelectPreset(PresetChipViewModel chip)
    {
        _coordinator.SelectPreset(Profile, chip.Index);
        LoadPreset();
    }

    [RelayCommand]
    private void AddPreset()
    {
        Profile.Presets.Add(new Preset { Name = $"Preset {Profile.Presets.Count + 1}" });
        Profile.ActivePreset = Profile.Presets.Count - 1;
        AfterPresetListChange();
    }

    [RelayCommand]
    private void DuplicatePreset()
    {
        Profile.Presets.Insert(Profile.ActivePreset + 1, Profile.Active.Copy($"{Profile.Active.Name} copy"));
        Profile.ActivePreset++;
        AfterPresetListChange();
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (Profile.Presets.Count <= 1)
        {
            return;
        }

        Profile.Presets.RemoveAt(Profile.ActivePreset);
        Profile.ActivePreset = Math.Min(Profile.ActivePreset, Profile.Presets.Count - 1);
        AfterPresetListChange();
    }

    [RelayCommand]
    private void MovePreset(string direction)
    {
        var from = Profile.ActivePreset;
        var to = from + (direction == "left" ? -1 : 1);
        if (to < 0 || to >= Profile.Presets.Count)
        {
            return;
        }

        (Profile.Presets[from], Profile.Presets[to]) = (Profile.Presets[to], Profile.Presets[from]);
        Profile.ActivePreset = to;
        AfterPresetListChange();
    }

    [RelayCommand]
    private void ResetPreset()
    {
        Profile.Active.Color = new ColorSettings();
        LoadPreset();
        Changed();
    }

    [RelayCommand]
    private void ChooseImage()
    {
        if (PickImage?.Invoke() is not { } path)
        {
            return;
        }

        Profile.PreviewImage = path;
        RefreshPreviewSources();
        Changed();
    }

    [RelayCommand]
    private void Export()
    {
        if (PickExportFile?.Invoke($"{Profile.Name}.gamma.json") is { } file)
        {
            File.WriteAllText(file, SettingsStore.ExportProfile(Profile));
        }
    }

    [RelayCommand]
    private void Remove()
    {
        if (!IsDesktop && Confirm?.Invoke($"Remove the profile for {Profile.Name} and its {Profile.Presets.Count} presets?") != false)
        {
            RemoveRequested?.Invoke();
        }
    }

    private void OnSlider(SliderSpec spec, double value)
    {
        if (_loading)
        {
            return;
        }

        Profile.Active.Color = spec.Set(Profile.Active.Color, value);
        Render();
        if (PreviewOnScreen)
        {
            _coordinator.SetPreview(Profile.Active.Color);
        }

        Changed();
    }

    private void AfterPresetListChange()
    {
        RebuildChips();
        LoadPreset();
        Changed();
    }

    private void RebuildChips()
    {
        Presets.Clear();
        for (var i = 0; i < Profile.Presets.Count; i++)
        {
            Presets.Add(new PresetChipViewModel(Profile.Presets[i].Name, i));
        }
    }

    private void LoadPreset()
    {
        _loading = true;
        foreach (var chip in Presets)
        {
            chip.IsSelected = chip.Index == Profile.ActivePreset;
        }

        foreach (var slider in LightSliders.Concat(ColorSliders))
        {
            slider.Load(slider.Spec.Get(Profile.Active.Color));
        }

        _loading = false;
        OnPropertyChanged(nameof(PresetName));
        OnPropertyChanged(nameof(CanDeletePreset));
        OnPropertyChanged(nameof(CanMoveLeft));
        OnPropertyChanged(nameof(CanMoveRight));
        Render();
        if (PreviewOnScreen)
        {
            _coordinator.SetPreview(Profile.Active.Color);
        }
    }

    private void RefreshPreviewSources()
    {
        _loading = true;
        PreviewSources.Clear();
        foreach (var (key, label) in Samples)
        {
            PreviewSources.Add(new(key, label, $"pack://application:,,,/Gr1msGamma;component/Assets/Samples/{key["sample:".Length..]}.jpg"));
        }

        if (Profile.ExeName is { } exe && File.Exists(AppPaths.CaptureFor(exe)))
        {
            PreviewSources.Insert(0, new(CaptureKey, $"Screenshot of {Profile.Name}", AppPaths.CaptureFor(exe)));
        }

        if (Profile.PreviewImage is { } custom && !custom.StartsWith("sample:", StringComparison.Ordinal) && custom != CaptureKey && File.Exists(custom))
        {
            PreviewSources.Add(new(custom, $"Your picture: {Path.GetFileName(custom)}", custom));
        }

        // The saved choice; else the game's screenshot; else the alley for light changes, the neon street for color-only ones.
        PreviewSource = PreviewSources.FirstOrDefault(s => s.Key == Profile.PreviewImage)
            ?? PreviewSources.FirstOrDefault(s => s.Key == CaptureKey)
            ?? PreviewSources.First(s => s.Key == (Profile.Active.Color.NeedsRamp ? "sample:alley" : "sample:neon"));
        _loading = false;
    }

    private void Render() => _renderer?.Render(Profile.Active.Color);

    private void Changed()
    {
        _coordinator.Changed();
        _profileChanged();
    }
}
