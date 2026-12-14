using System.IO;
using System.Windows;
using System.Windows.Threading;
using Gr1msGamma.App.Engine;
using Gr1msGamma.App.Services;
using Gr1msGamma.App.ViewModels;
using Gr1msGamma.App.Views;
using Gr1msGamma.Core.Profiles;
using Gr1msGamma.Core.Updates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Serilog;
using Serilog.Extensions.Logging;

namespace Gr1msGamma.App;

/// <summary>
/// Starts in one of three modes: setup (install / update / uninstall), documentation screenshots, or the normal app:
/// one copy per Windows session, living in the notification area, with the window opened on demand.
/// </summary>
public partial class App : Application
{
    private AppArgs _args = new();
    private Microsoft.Extensions.Logging.ILogger _log = NullLogger.Instance;
    private Mutex? _mutex;
    private Coordinator? _coordinator;
    private TrayIconService? _tray;
    private UpdateService? _updates;
    private SettingsViewModel? _settingsVm;
    private MainWindow? _window;
    private MainViewModel? _mainVm;
    private TrayFlyout? _flyout;
    private bool _toldAboutTray;
    private bool _quitting;

    internal ILoggerFactory LoggerFactory { get; private set; } = NullLoggerFactory.Instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _args = AppArgs.Parse(e.Args);
        if (_args.DataDir is { } dataDir)
        {
            AppPaths.UseRoot(dataDir);
        }

        if (_args.UnlockGammaRange)
        {
            Shutdown(GammaRange.Unlock());
            return;
        }

        SetUpLogging();
        if (_args.Setup || _args.Uninstall || IsSetupFileName())
        {
            RunSetup();
            return;
        }

        if (_args.ScreenshotsDir is { } shots)
        {
            Dispatcher.BeginInvoke(() =>
            {
                foreach (var file in ScreenshotRenderer.RenderAll(shots))
                {
                    _log.LogInformation("Screenshot: {File}", file);
                }

                Shutdown();
            });
            return;
        }

        _mutex = new Mutex(true, InstanceSignals.MutexName, out var first);
        if (!first)
        {
            // Already running: bring its window up instead of starting a second copy.
            Signal(InstanceSignals.ShowWindowEventName);
            Shutdown();
            return;
        }

        StartApp();
    }

    private void StartApp()
    {
        var store = new SettingsStore(AppPaths.SettingsFile);
        var settings = store.Load(out var problem);
        if (problem is not null)
        {
            _log.LogWarning("Settings: {Problem}", problem);
        }

        _log.LogInformation("{App} {Version} starting ({Profiles} profiles)", AppInfo.Name, AppInfo.Version, settings.Profiles.Count);
        _coordinator = new Coordinator(settings, store, LoggerFactory);

        // A crash must not leave the monitors boosted.
        DispatcherUnhandledException += (_, e) =>
        {
            _log.LogError(e.Exception, "Unhandled error");
            _coordinator?.RestoreDisplays();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => _coordinator?.RestoreDisplays();
        SessionEnding += (_, _) => Quit();

        var feed = _args.UpdateFeed is { } f && Uri.TryCreate(f, UriKind.Absolute, out var uri) ? uri : UpdateFeed.LatestRelease;
        _updates = new UpdateService(new UpdateOptions(feed, !_args.NoUpdateCheck, _args.SetupSandbox, _args.DataDir),
            () => settings.UpdateAutomatically,
            () => _coordinator.IsQuietMoment() && _window is not { IsVisible: true },
            Quit, LoggerFactory.CreateLogger<UpdateService>());
        _settingsVm = new SettingsViewModel(_coordinator, _updates);

        var trayVm = new TrayViewModel(_coordinator, _settingsVm);
        trayVm.OpenProfileRequested += profile => OpenWindow(vm => vm.Show(profile));
        trayVm.OpenSettingsRequested += () => OpenWindow(vm => vm.ShowSettings = true);
        trayVm.QuitRequested += Quit;
        _flyout = new TrayFlyout(trayVm);
        _tray = new TrayIconService();
        _tray.Clicked += _flyout.Toggle;
        _tray.OpenRequested += OpenWindow;
        _coordinator.StateChanged += () => _tray.SetStatus(!settings.EffectsEnabled ? "effects off"
            : $"{_coordinator.Active.Name} · {_coordinator.Active.Active.Name}");
        _tray.Show();

        ListenForSignals();
        _coordinator.Start();
        _updates.Start(TimeSpan.FromMinutes(1));

        if (!_args.Tray)
        {
            OpenWindow();
        }

        if (_args.ExitAfterSeconds is { } seconds)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            timer.Tick += (_, _) => Quit();
            timer.Start();
        }
    }

    private void OpenWindow() => OpenWindow(null);

    /// <param name="go">Where to go in the window (a profile, the Settings page).</param>
    private void OpenWindow(Action<MainViewModel>? go)
    {
        if (_coordinator is null || _settingsVm is null)
        {
            return;
        }

        _flyout?.Dismiss();
        if (_window is null)
        {
            _mainVm = new MainViewModel(_coordinator, _settingsVm);
            _window = new MainWindow(_mainVm);
            _window.HiddenToTray += () =>
            {
                if (!_toldAboutTray && !_quitting)
                {
                    _toldAboutTray = true;
                    _tray?.Notify($"{AppInfo.Name} is still on", "It keeps switching your game presets from here. Click the icon for quick controls.");
                }
            };
        }

        go?.Invoke(_mainVm!);
        _window.ShowInFront();
    }

    /// <summary>Puts the monitors back, saves, and exits.</summary>
    private void Quit()
    {
        if (_quitting)
        {
            return;
        }

        _quitting = true;
        _log.LogInformation("Quitting");
        _flyout?.Dismiss();
        if (_window is not null)
        {
            _window.AllowClose = true;
            _window.Close();
        }

        _coordinator?.Dispose();
        _updates?.Dispose();
        _tray?.Dispose();
        _mutex?.ReleaseMutex();
        Log.CloseAndFlush();
        Shutdown();
    }

    /// <summary>Another copy (or setup) can ask this one to show its window or to quit.</summary>
    private void ListenForSignals()
    {
        void Listen(string name, Action action)
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
            ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => Dispatcher.BeginInvoke(action), null, Timeout.Infinite, executeOnlyOnce: false);
        }

        Listen(InstanceSignals.ShowWindowEventName, OpenWindow);
        Listen(InstanceSignals.QuitEventName, Quit);
    }

    private static void Signal(string name)
    {
        try
        {
            using var handle = EventWaitHandle.OpenExisting(name);
            handle.Set();
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
        }
    }

    private void SetUpLogging()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(Path.Combine(AppPaths.LogsDir, "gamma-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 5,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
        LoggerFactory = new SerilogLoggerFactory(Log.Logger);
        _log = LoggerFactory.CreateLogger<App>();
    }
}
