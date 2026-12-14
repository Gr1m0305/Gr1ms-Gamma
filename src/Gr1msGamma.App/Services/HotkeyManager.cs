using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Gr1msGamma.App.Native;
using Gr1msGamma.Core.Config;
using Microsoft.Extensions.Logging;

namespace Gr1msGamma.App.Services;

public enum AppHotkey
{
    NextPreset = 0xC001,
    PreviousPreset = 0xC002,
    ToggleEffects = 0xC003,
}

/// <summary>Global hotkeys via <c>RegisterHotKey</c> on a hidden message window; they work while any game is in front.</summary>
internal sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _source = new(new HwndSourceParameters("Gr1msGamma.Hotkeys") { Width = 0, Height = 0, WindowStyle = 0 });
    private readonly ILogger _logger;
    private readonly List<AppHotkey> _registered = [];

    public HotkeyManager(ILogger<HotkeyManager> logger)
    {
        _logger = logger;
        _source.AddHook(WndProc);
    }

    public event Action<AppHotkey>? Pressed;

    /// <summary>Shortcuts that could not be registered (taken by another app or invalid), for the settings page.</summary>
    public IReadOnlyDictionary<AppHotkey, string> Failures { get; private set; } = new Dictionary<AppHotkey, string>();

    /// <summary>Replaces every binding; an empty or unparsable text means no shortcut.</summary>
    public void SetBindings(IReadOnlyDictionary<AppHotkey, string> bindings)
    {
        foreach (var id in _registered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, (int)id);
        }

        _registered.Clear();
        var failures = new Dictionary<AppHotkey, string>();
        foreach (var (id, text) in bindings)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (!HotkeyGesture.TryParse(text, out var gesture) || VirtualKey(gesture) is not (> 0 and var vk))
            {
                failures[id] = "not a valid shortcut";
                continue;
            }

            if (NativeMethods.RegisterHotKey(_source.Handle, (int)id, (uint)gesture.Modifiers | NativeMethods.MOD_NOREPEAT, vk))
            {
                _registered.Add(id);
            }
            else
            {
                failures[id] = "another app already uses it";
                _logger.LogWarning("Could not register hotkey {Gesture} (Win32 error {Error})", gesture, Marshal.GetLastPInvokeError());
            }
        }

        Failures = failures;
    }

    /// <summary>A gesture's key name as a Win32 virtual-key code (0 if it is not a valid WPF key).</summary>
    public static uint VirtualKey(HotkeyGesture gesture) =>
        Enum.TryParse<Key>(gesture.Key, ignoreCase: true, out var key) && key != Key.None
            ? (uint)KeyInterop.VirtualKeyFromKey(key)
            : 0;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && Enum.IsDefined(typeof(AppHotkey), wParam.ToInt32()))
        {
            handled = true;
            Pressed?.Invoke((AppHotkey)wParam.ToInt32());
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        SetBindings(new Dictionary<AppHotkey, string>());
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
