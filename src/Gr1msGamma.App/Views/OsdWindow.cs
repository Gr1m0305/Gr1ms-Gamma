using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Gr1msGamma.App.Native;

namespace Gr1msGamma.App.Views;

/// <summary>
/// The note at the top of the game's monitor when a preset changes ("Shadow boost · 2 of 4"). Click-through, never
/// takes focus from the game, fades out after two seconds. Exclusive-fullscreen games draw over it.
/// </summary>
internal sealed class OsdWindow : Window
{
    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _subtitle = new() { FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0) };
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 9, 0, 0) };
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(2) };

    public OsdWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Left = -10000;
        Top = -10000;
        FontFamily = (FontFamily)Application.Current.Resources["UiFont"];
        Foreground = (Brush)Application.Current.Resources["TextPrimary"];
        _subtitle.Foreground = (Brush)Application.Current.Resources["TextSecondary"];
        _title.HorizontalAlignment = _subtitle.HorizontalAlignment = HorizontalAlignment.Center;

        var panel = new StackPanel();
        panel.Children.Add(_title);
        panel.Children.Add(_subtitle);
        panel.Children.Add(_dots);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x12, 0x14, 0x1B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x7C, 0x5C, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(26, 12, 26, 13),
            MinWidth = 220,
            Margin = new Thickness(12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.5 },
            Child = panel,
        };

        _hide.Tick += (_, _) =>
        {
            _hide.Stop();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
            fade.Completed += (_, _) =>
            {
                if (Opacity == 0)
                {
                    Hide();
                }
            };
            BeginAnimation(OpacityProperty, fade);
        };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            style |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_LAYERED;
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
        };
    }

    /// <param name="index">0-based position of the preset in its profile (dots), or −1 for none.</param>
    /// <param name="monitor">The monitor to show on, in screen pixels (null: the primary one).</param>
    public void Flash(string title, string subtitle, int index, int count, NativeMethods.RECT? monitor)
    {
        _title.Text = title;
        _subtitle.Text = subtitle;
        _dots.Children.Clear();
        for (var i = 0; index >= 0 && count > 1 && i < count; i++)
        {
            _dots.Children.Add(new Ellipse
            {
                Width = 7,
                Height = 7,
                Margin = new Thickness(3, 0, 3, 0),
                Fill = i == index ? (Brush)Application.Current.Resources["Accent"] : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            });
        }

        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        if (!IsVisible)
        {
            Show();
        }

        // Twice: the first move can land on a monitor with another DPI, which changes the window's pixel size.
        Place(monitor);
        Place(monitor);
        _hide.Stop();
        _hide.Start();
    }

    private void Place(NativeMethods.RECT? monitor)
    {
        UpdateLayout();
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1;
        var area = monitor ?? new NativeMethods.RECT
        {
            Left = 0,
            Top = 0,
            Right = (int)(SystemParameters.PrimaryScreenWidth * scale),
            Bottom = (int)(SystemParameters.PrimaryScreenHeight * scale),
        };
        var width = (int)(ActualWidth * scale);
        var x = area.Left + (area.Right - area.Left - width) / 2;
        var y = area.Top + (int)(36 * scale);
        NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, x, y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }
}
