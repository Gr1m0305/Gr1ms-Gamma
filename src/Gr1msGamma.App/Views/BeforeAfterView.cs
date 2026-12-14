using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Gr1msGamma.App.Views;

/// <summary>
/// The before/after comparison: the "after" picture over the "before" one, cut at a divider you drag (or click, or move
/// with the arrow keys). Labels in the top corners say which side is which.
/// </summary>
public sealed class BeforeAfterView : Grid
{
    public static readonly DependencyProperty BeforeProperty = DependencyProperty.Register(nameof(Before), typeof(ImageSource), typeof(BeforeAfterView),
        new PropertyMetadata(null, (d, e) => ((BeforeAfterView)d)._before.Source = (ImageSource?)e.NewValue));

    public static readonly DependencyProperty AfterProperty = DependencyProperty.Register(nameof(After), typeof(ImageSource), typeof(BeforeAfterView),
        new PropertyMetadata(null, (d, e) => ((BeforeAfterView)d)._after.Source = (ImageSource?)e.NewValue));

    public static readonly DependencyProperty SplitProperty = DependencyProperty.Register(nameof(Split), typeof(double), typeof(BeforeAfterView),
        new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((BeforeAfterView)d).PlaceDivider()));

    // The whole picture, centred (a fill would crop photos that are taller than the box).
    private readonly Image _before = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Image _after = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Rectangle _line = new() { Width = 2, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
    private readonly Border _handle;
    private readonly RectangleGeometry _clip = new();

    public BeforeAfterView()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = Cursors.SizeWE;
        Background = Brushes.Black;
        AutomationProperties.SetName(this, "Before and after comparison. Use the left and right arrow keys to move the divider.");
        // Clipped as a full-size layer, so the divider's x is the same for the layer and the view.
        var afterLayer = new Grid { Clip = _clip, Children = { _after } };
        _handle = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.5 },
            Child = new Path
            {
                Data = Geometry.Parse("M 6,0 L 0,5 L 6,10 M 12,0 L 18,5 L 12,10"),
                Stroke = new SolidColorBrush(Color.FromRgb(0x22, 0x24, 0x2C)),
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };

        Children.Add(_before);
        Children.Add(afterLayer);
        Children.Add(_line);
        Children.Add(_handle);
        Children.Add(Label("BEFORE", HorizontalAlignment.Left));
        Children.Add(Label("AFTER", HorizontalAlignment.Right));
        SizeChanged += (_, _) => PlaceDivider();
    }

    public ImageSource? Before
    {
        get => (ImageSource?)GetValue(BeforeProperty);
        set => SetValue(BeforeProperty, value);
    }

    public ImageSource? After
    {
        get => (ImageSource?)GetValue(AfterProperty);
        set => SetValue(AfterProperty, value);
    }

    /// <summary>Where the divider is, 0 (all "after") … 1 (all "before").</summary>
    public double Split
    {
        get => (double)GetValue(SplitProperty);
        set => SetValue(SplitProperty, Math.Clamp(value, 0, 1));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Split = e.GetPosition(this).X / ActualWidth;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured)
        {
            Split = e.GetPosition(this).X / ActualWidth;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.02;
        if (e.Key is Key.Left or Key.Right)
        {
            Split += e.Key == Key.Left ? -step : step;
            e.Handled = true;
        }
    }

    private void PlaceDivider()
    {
        var x = ActualWidth * Split;
        _clip.Rect = new Rect(x, 0, Math.Max(0, ActualWidth - x), ActualHeight);
        _line.Margin = new Thickness(x - 1, 0, 0, 0);
        _handle.Margin = new Thickness(x - 15, 0, 0, 0);
    }

    private static Border Label(string text, HorizontalAlignment side) => new()
    {
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(10),
        Padding = new Thickness(8, 3, 8, 4),
        CornerRadius = new CornerRadius(6),
        Background = new SolidColorBrush(Color.FromArgb(0xA0, 0x0B, 0x0D, 0x12)),
        IsHitTestVisible = false,
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
    };
}
