using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Gr1msGamma.App.Native;
using Gr1msGamma.App.Services;
using Gr1msGamma.App.ViewModels;
using Gr1msGamma.Core.Config;
using Microsoft.Win32;

namespace Gr1msGamma.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private Button? _recording;

    internal MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        vm.PickApp = taken => AppPickerWindow.Pick(this, taken);
        vm.PickImportFile = () =>
        {
            var dialog = new OpenFileDialog { Title = "Import a profile", Filter = "Gr1m's Gamma profile (*.gamma.json;*.json)|*.gamma.json;*.json" };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        };
        vm.ShowMessage = text => MessageBox.Show(this, text, AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Information);
        vm.ConfigureEditor = editor =>
        {
            editor.PickImage = () =>
            {
                var dialog = new OpenFileDialog { Title = "Pick a picture to compare on", Filter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
            editor.PickExportFile = name =>
            {
                var dialog = new SaveFileDialog { Title = "Export profile", FileName = string.Concat(name.Split(System.IO.Path.GetInvalidFileNameChars())), Filter = "Gr1m's Gamma profile (*.gamma.json)|*.gamma.json" };
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
            editor.Confirm = text => MessageBox.Show(this, text, AppInfo.Name, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
        };
        vm.ConfigureEditor(vm.Editor!);

        SourceInitialized += (_, _) =>
        {
            var on = 1;
            _ = NativeMethods.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        };
        PreviewKeyDown += OnPreviewKeyDown;
        Drop += OnDrop;
        Deactivated += (_, _) => StopRecording();
    }

    /// <summary>Closing only hides the window: the app keeps applying presets from the notification area.</summary>
    public bool AllowClose { get; set; }

    public event Action? HiddenToTray;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            _vm.Editor?.StopScreenPreview();
            Hide();
            HiddenToTray?.Invoke();
        }

        base.OnClosing(e);
    }

    /// <summary>Brings the window back from the tray, in front.</summary>
    public void ShowInFront()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void OnProfileClicked(object sender, MouseButtonEventArgs e) => _vm.ShowSettings = false;

    private void OnSliderDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SliderViewModel slider })
        {
            slider.ResetCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>Enter in a name field saves it (the binding updates on focus loss).</summary>
    private void OnEnterCommits(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box)
        {
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            Keyboard.ClearFocus();
            ProfileListBox.Focus();
        }
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            _vm.AddFromFile(files[0]);
        }
    }

    // ---- Shortcut recording ----

    private void OnKeyFieldClick(object sender, RoutedEventArgs e)
    {
        StopRecording();
        _recording = (Button)sender;
        _recording.Tag = "recording";
        _vm.Settings.HotkeyMessage = "Press the new shortcut…";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_recording is null)
        {
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            StopRecording();
            _vm.Settings.HotkeyMessage = "";
            return;
        }

        var target = _recording == NextKeyField ? AppHotkey.NextPreset : _recording == PreviousKeyField ? AppHotkey.PreviousPreset : AppHotkey.ToggleEffects;
        if (key is Key.Back or Key.Delete)
        {
            StopRecording();
            _vm.Settings.SetHotkey(target, "");
            return;
        }

        var modifiers = HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows))
        {
            modifiers |= HotkeyModifiers.Windows;
        }

        if (HotkeyGesture.FromKeyPress(modifiers, key.ToString()) is { } gesture)
        {
            StopRecording();
            _vm.Settings.SetHotkey(target, gesture.ToString());
        }
        else if (modifiers == HotkeyModifiers.None && key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin))
        {
            _vm.Settings.HotkeyMessage = "Hold Ctrl, Alt, Shift or Win with the key, so normal typing in games isn't taken.";
        }
    }

    private void StopRecording()
    {
        if (_recording is not null)
        {
            _recording.Tag = "";
            _recording = null;
        }
    }
}
