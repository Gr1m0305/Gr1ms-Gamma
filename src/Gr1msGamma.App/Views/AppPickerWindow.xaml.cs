using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Gr1msGamma.App.Engine;
using Gr1msGamma.App.Native;
using Gr1msGamma.App.Services;
using Gr1msGamma.App.ViewModels;
using Microsoft.Win32;

namespace Gr1msGamma.App.Views;

/// <summary>A program with a window open now, as the picker lists it.</summary>
public sealed record RunningApp(string Name, string ExeName, string? ExePath, ImageSource? Icon, bool Fullscreen, bool CanAdd)
{
    public string Detail => ExePath ?? ExeName;

    public string Badge => !CanAdd ? "has a profile" : Fullscreen ? "fullscreen" : "";
}

public partial class AppPickerWindow : Window
{
    // Windows' own shell windows: never games.
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "ApplicationFrameHost.exe", "TextInputHost.exe", "SystemSettings.exe", "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe", "SearchHost.exe", "LockApp.exe",
    };

    private readonly List<RunningApp> _all;
    private AppCandidate? _result;

    private AppPickerWindow(IReadOnlyCollection<string> taken)
    {
        InitializeComponent();
        _all = RunningApps(taken);
        List.ItemsSource = _all;
        SourceInitialized += (_, _) =>
        {
            var on = 1;
            _ = NativeMethods.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        };
        Loaded += (_, _) => Search.Focus();
    }

    /// <param name="taken">Exe names that already have a profile (shown greyed out).</param>
    internal static AppCandidate? Pick(Window owner, IReadOnlyCollection<string> taken)
    {
        var window = new AppPickerWindow(taken) { Owner = owner };
        window.ShowDialog();
        return window._result;
    }

    private static List<RunningApp> RunningApps(IReadOnlyCollection<string> taken)
    {
        var self = Environment.ProcessId;
        var found = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero
                || (NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64() & NativeMethods.WS_EX_TOOLWINDOW) != 0
                || (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0))
            {
                return true;
            }

            var title = new StringBuilder(256);
            NativeMethods.GetWindowText(hwnd, title, title.Capacity);
            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            if (title.Length == 0 || pid == self)
            {
                return true;
            }

            var (exe, path) = ForegroundWatcher.ExeOf(pid);
            if (exe is null || Skip.Contains(exe) || found.ContainsKey(exe))
            {
                return true;
            }

            var fullscreen = NativeMethods.GetWindowRect(hwnd, out var r) && NativeMethods.MonitorOf(hwnd) is { Bounds: var m }
                && r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
            var name = path is null ? title.ToString() : MainViewModel.FriendlyName(path);
            found[exe] = new RunningApp(name, exe, path, AppIcons.For(path), fullscreen, !taken.Contains(exe, StringComparer.OrdinalIgnoreCase));
            return true;
        }, IntPtr.Zero);

        return found.Values.OrderByDescending(a => a.CanAdd).ThenByDescending(a => a.Fullscreen).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        var text = Search.Text.Trim();
        List.ItemsSource = text.Length == 0 ? _all
            : _all.Where(a => a.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || a.ExeName.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => AddButton.IsEnabled = List.SelectedItem is RunningApp { CanAdd: true };

    private void OnDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OnAdd(sender, e);

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is RunningApp { CanAdd: true } app)
        {
            _result = new AppCandidate(app.Name, app.ExeName, app.ExePath);
            DialogResult = true;
        }
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Pick the game's .exe", Filter = "Programs (*.exe)|*.exe" };
        if (dialog.ShowDialog(this) == true)
        {
            _result = new AppCandidate(MainViewModel.FriendlyName(dialog.FileName), Path.GetFileName(dialog.FileName), dialog.FileName);
            DialogResult = true;
        }
    }
}
