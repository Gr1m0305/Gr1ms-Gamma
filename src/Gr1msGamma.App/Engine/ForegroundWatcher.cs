using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Gr1msGamma.App.Native;
using System.Text;
using Gr1msGamma.Core.Profiles;

namespace Gr1msGamma.App.Engine;

/// <param name="Device">The monitor the window is on (\\.\DISPLAY1).</param>
internal sealed record ForegroundApp(IntPtr Window, string? ExeName, string? ExePath, string? Device);

/// <summary>
/// Watches the foreground window (four times a second: cheap, and quick enough that a preset is on before a game has
/// finished its first frames) and says when it, or the monitor it is on, changes.
/// </summary>
internal sealed class ForegroundWatcher : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private IntPtr _window = IntPtr.MinValue;
    private string? _device;

    public ForegroundWatcher() => _timer.Tick += (_, _) => Poll();

    public ForegroundApp? Current { get; private set; }

    public event Action? Changed;

    public void Start()
    {
        Poll();
        _timer.Start();
    }

    /// <summary>The exe file name and full path of a process (the path is null for some protected processes).</summary>
    public static (string? Name, string? Path) ExeOf(int pid)
    {
        if (pid <= 0)
        {
            return (null, null);
        }

        if (NativeMethods.ProcessPath(pid) is { } path)
        {
            return (System.IO.Path.GetFileName(path), path);
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            return (process.ProcessName + ".exe", null);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return (null, null);
        }
    }

    /// <summary>The exe file name of every running process.</summary>
    public static List<string> RunningExes()
    {
        var processes = Process.GetProcesses();
        var names = processes.Select(p => p.ProcessName + ".exe").ToList();
        foreach (var p in processes)
        {
            p.Dispose();
        }

        return names;
    }

    public void Dispose() => _timer.Stop();

    private static bool IsTaskbar(IntPtr window)
    {
        var name = new StringBuilder(64);
        NativeMethods.GetClassName(window, name, name.Capacity);
        return name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland";
    }

    private void Poll()
    {
        var window = NativeMethods.GetForegroundWindow();
        NativeMethods.GetWindowThreadProcessId(window, out var pid);

        // This app's own window and panel, and the taskbar (clicking the tray icon), don't change which app is in use:
        // tuning a game's preset must not swap it for the desktop's. Unless the app that was in front has closed since.
        if (window != IntPtr.Zero && (pid == Environment.ProcessId || IsTaskbar(window)))
        {
            if (_window == IntPtr.Zero || NativeMethods.IsWindow(_window))
            {
                return;
            }

            window = IntPtr.Zero;
        }

        var device = window == IntPtr.Zero ? null : NativeMethods.MonitorOf(window)?.Device;
        if (window == _window && device == _device)
        {
            return;
        }

        _window = window;
        _device = device;
        var (name, path) = window == IntPtr.Zero ? (null, null) : ExeOf(pid);
        Current = new ForegroundApp(window, name, path, device);
        Changed?.Invoke();
    }
}
