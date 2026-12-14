using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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

    /// <summary>"sample:alley" → the photo's pack URI.</summary>
    internal static string SampleUri(string key) => $"pack://application:,,,/Gr1msGamma;component/Assets/Samples/{key["sample:".Length..]}.jpg";

    private readonly Coordinator _coordinator;
    private readonly Action _profileChanged;
    private readonly DispatcherTimer _messageTimer = new() { Interval = TimeSpan.FromSeconds(6) };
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
        _messageTimer.Tick += (_, _) =>
        {
            _messageTimer.Stop();
            CodeMessage = "";
        };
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

    /// <summary>The "New preset" menu is open.</summary>
    [ObservableProperty]
    private bool _newPresetMenuOpen;

    /// <summary>The menu's ready-made presets, drawn on the current preview picture.</summary>
    public ObservableCollection<PresetTileViewModel> Premade { get; } = [];

    /// <summary>What Copy code / Paste code did; clears itself after a few seconds.</summary>
    [ObservableProperty]
    private string _codeMessage = "";

    /// <summary>Asks the view to confirm removing the profile.</summary>
    public Func<string, bool>? Confirm { get; set; }

    public event Action? RemoveRequested;

    /// <summary>The hotkey cycled (or the tray picked) another preset of this profile: show it.</summary>
    public void SyncFromModel()
    {
        // Also when the tray's quick sliders changed the values.
        if (Presets.Count != Profile.Presets.Count || !Presets[Profile.ActivePreset].IsSelected
            || LightSliders.Concat(ColorSliders).Any(s => s.Value != s.Spec.Get(Profile.Active.Color)))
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
    private void OpenNewPresetMenu()
    {
        var premade = Preset.Premade();
        var thumbs = PreviewSource is { } source ? PreviewRenderer.Load(source.Uri, 160) : null;
        Premade.Clear();
        for (var i = 0; i < premade.Count; i++)
        {
            var tile = new PresetTileViewModel(i, premade[i].Name);
            if (thumbs is not null)
            {
                thumbs.Render(premade[i].Color);
                var copy = new WriteableBitmap(thumbs.After);
                copy.Freeze();
                tile.Thumbnail = copy;
            }

            Premade.Add(tile);
        }

        NewPresetMenuOpen = true;
    }

    [RelayCommand]
    private void AddBlankPreset() => AddNewPresets([new Preset { Name = $"Preset {Profile.Presets.Count + 1}" }]);

    [RelayCommand]
    private void AddPremadePreset(PresetTileViewModel tile) => AddNewPresets([Preset.Premade()[tile.Index]]);

    [RelayCommand]
    private void PastePresetCode()
    {
        string? text = null;
        try
        {
            text = System.Windows.Clipboard.GetText();
        }
        catch (ExternalException)
        {
            // Another app has the clipboard open: treated as "no code".
        }

        if (PresetCode.TryDecode(text, out var presets))
        {
            AddNewPresets(presets);
            ShowCodeMessage(presets.Count == 1 ? $"Added \"{presets[0].Name}\" from the pasted code." : $"Added {presets.Count} presets from the pasted code.");
            return;
        }

        NewPresetMenuOpen = false;
        ShowCodeMessage($"The clipboard doesn't hold a preset code. Copy one first (it starts with {PresetCode.Prefix}).");
    }

    [RelayCommand]
    private void CopyPresetCode() => CopyCode(PresetCode.Encode(Profile.Active),
        $"Copied the code for \"{Profile.Active.Name}\". Paste it with New preset → Paste a code, on any PC.");

    [RelayCommand]
    private void CopyAllPresets() => CopyCode(PresetCode.Encode(Profile.Presets),
        $"Copied all {Profile.Presets.Count} presets as one code. Paste it with \"Paste a profile code\" (under Add app), then pick the app.");

    private void CopyCode(string code, string done)
    {
        try
        {
            System.Windows.Clipboard.SetText(code);
            ShowCodeMessage(done);
        }
        catch (ExternalException)
        {
            ShowCodeMessage("Couldn't copy: another app is using the clipboard. Try again.");
        }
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

    private void AddNewPresets(IReadOnlyList<Preset> presets)
    {
        Profile.Presets.AddRange(presets);
        Profile.ActivePreset = Profile.Presets.Count - presets.Count;
        NewPresetMenuOpen = false;
        AfterPresetListChange();
    }

    private void ShowCodeMessage(string text)
    {
        CodeMessage = text;
        _messageTimer.Stop();
        _messageTimer.Start();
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
            PreviewSources.Add(new(key, label, SampleUri(key)));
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
