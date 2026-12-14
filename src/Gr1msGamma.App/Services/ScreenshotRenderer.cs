using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gr1msGamma.App.Engine;
using Gr1msGamma.App.ViewModels;
using Gr1msGamma.App.Views;
using Gr1msGamma.Core.Profiles;
using Gr1msGamma.Core.Updates;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gr1msGamma.App.Services;

/// <summary>
/// The README pictures (<c>--screenshots dir</c>): before/after comparisons of the starter presets on the sample
/// photos, and the main window with made-up games. Nothing is applied to the monitors (the coordinator never starts).
/// </summary>
internal static class ScreenshotRenderer
{
    public static IReadOnlyList<string> RenderAll(string directory)
    {
        Directory.CreateDirectory(directory);
        var presets = Preset.Premade().ToDictionary(p => p.Name);
        var files = new List<string>
        {
            Compare(directory, "alley", presets["Shadow boost"]),
            Compare(directory, "street", presets["Shadow boost"]),
            Compare(directory, "neon", presets["Vibrant"]),
            Compare(directory, "neon", presets["Night (warm)"]),
        };
        files.AddRange(RenderMainWindow(directory));
        return files;
    }

    /// <summary>The whole photo twice, as it is and with the preset, side by side (a JPEG, to keep the repo small).</summary>
    private static string Compare(string directory, string sample, Preset preset)
    {
        var renderer = PreviewRenderer.Load($"pack://application:,,,/Assets/Samples/{sample}.jpg")
            ?? throw new InvalidOperationException($"Sample picture {sample} is missing");
        renderer.Render(preset.Color);
        double w = renderer.Before.PixelWidth, h = renderer.Before.PixelHeight, gap = 8;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 2 * w + gap, h));
            dc.DrawImage(renderer.Before, new Rect(0, 0, w, h));
            dc.DrawImage(renderer.After, new Rect(w + gap, 0, w, h));
            Label(dc, "BEFORE", 24);
            Label(dc, "AFTER · " + preset.Name.ToUpperInvariant(), w + gap + 24);
        }

        var slug = string.Concat(preset.Name.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ')).Replace(' ', '-');
        return Save(visual, (int)(2 * w + gap), (int)h, Path.Combine(directory, $"{sample}-{slug}.jpg"));
    }

    private static void Label(DrawingContext dc, string text, double x)
    {
        var font = new Typeface((FontFamily)Application.Current.FindResource("UiFont"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, 28, Brushes.White, 1.0);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), null, new Rect(x, 24, formatted.Width + 36, formatted.Height + 18), 10, 10);
        dc.DrawText(formatted, new Point(x + 18, 33));
    }

    /// <summary>The main window on a game profile, then on the Settings page, with settings in a throwaway folder.</summary>
    private static IEnumerable<string> RenderMainWindow(string directory)
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "Gr1msGamma-screenshots");
        AppPaths.UseRoot(sandbox);
        var settings = new AppSettings { SeenWelcome = true };
        settings.Profiles.Add(Game("Hollow Streets", "hollowstreets.exe", "sample:alley", 1));
        settings.Profiles.Add(Game("Neon Drift", "neondrift.exe", "sample:neon", 2));
        settings.Profiles.Add(Game("Deep Mine", "deepmine.exe", "sample:street", 1));

        using var coordinator = new Coordinator(settings, new SettingsStore(Path.Combine(sandbox, "settings.json")), NullLoggerFactory.Instance);
        using var updates = new UpdateService(new UpdateOptions(UpdateFeed.LatestRelease, false, null, null), () => true, () => false, () => { },
            NullLogger<UpdateService>.Instance);
        var settingsVm = new SettingsViewModel(coordinator, updates);
        var vm = new MainViewModel(coordinator, settingsVm);
        vm.Selected = vm.Profiles[1];
        var window = new MainWindow(vm) { Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, AllowClose = true };
        window.Show();

        var shots = new List<string> { Capture(window, Path.Combine(directory, "main-window.png")) };
        vm.Editor!.OpenNewPresetMenuCommand.Execute(null);
        var menu = (System.Windows.Controls.Primitives.Popup)window.FindName("NewPresetMenu");
        shots.Add(CaptureOnBackdrop((FrameworkElement)menu.Child, Path.Combine(directory, "new-preset-menu.png")));
        vm.Editor.NewPresetMenuOpen = false;
        vm.ShowSettings = true;
        shots.Add(Capture(window, Path.Combine(directory, "settings.png")));
        window.Close();

        var tray = new TrayViewModel(coordinator, settingsVm);
        var flyout = new TrayFlyout(tray) { ShowActivated = false };
        tray.Open();
        tray.Shown = tray.Profiles[1];
        flyout.Show();
        shots.Add(CaptureOnBackdrop((FrameworkElement)flyout.Content, Path.Combine(directory, "tray.png")));
        flyout.Close();
        return shots;
    }

    private static AppProfile Game(string name, string exe, string picture, int preset)
    {
        var profile = AppProfile.ForApp(name, exe, null);
        profile.Presets.AddRange(Preset.Premade().Where(p => p.Name is "Shadow boost" or "Vibrant" or "Night (warm)"));
        profile.PreviewImage = picture;
        profile.ActivePreset = preset;
        return profile;
    }

    private static string Capture(Window window, string path)
    {
        // Let bindings, layout and the preview's first render finish.
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        var content = (FrameworkElement)window.Content;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(window.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
            dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
        }

        return Save(visual, (int)content.ActualWidth, (int)content.ActualHeight, path);
    }

    /// <summary>A see-through panel (the tray panel, a menu) on a dark backdrop.</summary>
    private static string CaptureOnBackdrop(FrameworkElement content, string path)
    {
        content.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        content.UpdateLayout();
        double pad = 36, w = content.ActualWidth + 2 * pad, h = content.ActualHeight + 2 * pad;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x22, 0x26, 0x3A), Color.FromRgb(0x0B, 0x0D, 0x12), 90), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(content), null, new Rect(pad, pad, content.ActualWidth, content.ActualHeight));
        }

        return Save(visual, (int)w, (int)h, path);
    }

    private static string Save(Visual visual, int width, int height, string path)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        BitmapEncoder encoder = path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? new JpegBitmapEncoder { QualityLevel = 88 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(encoder is JpegBitmapEncoder ? new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0) : bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
        return Path.GetFullPath(path);
    }
}
