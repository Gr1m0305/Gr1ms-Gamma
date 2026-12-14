using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Gr1msGamma.App.Native;
using Gr1msGamma.App.ViewModels;
using Forms = System.Windows.Forms;

namespace Gr1msGamma.App.Views;

/// <summary>The panel that opens from the tray icon, next to it. Closes when it loses focus or on Esc.</summary>
public partial class TrayFlyout : Window
{
    private readonly TrayViewModel _vm;
    private DateTime _closedAt;

    public TrayFlyout(TrayViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        Deactivated += (_, _) => Dismiss();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Dismiss();
            }
        };
        SourceInitialized += (_, _) =>
        {
            // Not in Alt+Tab.
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64() | NativeMethods.WS_EX_TOOLWINDOW;
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
        };
        vm.OpenProfileRequested += _ => Dismiss();
        vm.OpenSettingsRequested += Dismiss;
    }

    /// <summary>The icon was clicked: open next to it, or close if it is open (or that click just closed it).</summary>
    public void Toggle()
    {
        if (IsVisible)
        {
            Dismiss();
            return;
        }

        // Clicking the icon takes focus first, which already closed the panel: that click means "close".
        if (DateTime.UtcNow - _closedAt < TimeSpan.FromMilliseconds(400))
        {
            return;
        }

        _vm.Open();
        Opacity = 0;
        Show();
        // Twice: the first move can land on a monitor with another DPI, which changes the window's pixel size.
        Place();
        Place();
        Activate();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void Dismiss()
    {
        if (!IsVisible)
        {
            return;
        }

        _closedAt = DateTime.UtcNow;
        _vm.IsOpen = false;
        Hide();
    }

    /// <summary>Against the taskbar where the cursor is (bottom, top or side), inside the monitor's work area.</summary>
    private void Place()
    {
        UpdateLayout();
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1;
        var cursor = Forms.Cursor.Position;
        var area = Forms.Screen.FromPoint(cursor).WorkingArea;
        int w = (int)(ActualWidth * scale), h = (int)(ActualHeight * scale);
        int Fit(int value, int min, int max) => Math.Max(min, Math.Min(value, max));

        var x = cursor.X >= area.Right ? area.Right - w : cursor.X < area.Left ? area.Left : Fit(cursor.X - w / 2, area.Left, area.Right - w);
        var y = cursor.Y >= area.Bottom ? area.Bottom - h : cursor.Y < area.Top ? area.Top : Fit(cursor.Y - h / 2, area.Top, area.Bottom - h);
        NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, x, y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    private void OnSliderDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SliderViewModel slider })
        {
            slider.ResetCommand.Execute(null);
            e.Handled = true;
        }
    }
}
