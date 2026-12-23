using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Marstek.Monitor.App.Controls;

/// <summary>
/// A 270 degree progress ring. Animate <see cref="Value"/> with a DoubleTransition for the sweep.
/// <see cref="IsBusy"/> shows a comet running along the track (connecting); <see cref="IsPulsing"/> breathes the arc (charging).
/// </summary>
public sealed class ChargeRing : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<ChargeRing, double>(nameof(Value));
    public static readonly StyledProperty<IBrush?> RingBrushProperty = AvaloniaProperty.Register<ChargeRing, IBrush?>(nameof(RingBrush));
    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<ChargeRing, IBrush?>(nameof(TrackBrush));
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<ChargeRing, double>(nameof(Thickness), 14);
    public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<ChargeRing, bool>(nameof(IsBusy));
    public static readonly StyledProperty<bool> IsPulsingProperty = AvaloniaProperty.Register<ChargeRing, bool>(nameof(IsPulsing));
    public static readonly StyledProperty<bool> AnimateProperty = AvaloniaProperty.Register<ChargeRing, bool>(nameof(Animate), true);

    public static readonly StyledProperty<bool> ColorByValueProperty = AvaloniaProperty.Register<ChargeRing, bool>(nameof(ColorByValue));

    private const double StartAngle = 135;   // degrees, clockwise from 3 o'clock
    private const double Sweep = 270;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private bool _attached;
    private DateTime _t0 = DateTime.UtcNow;

    static ChargeRing()
        => AffectsRender<ChargeRing>(ColorByValueProperty, ValueProperty, RingBrushProperty, TrackBrushProperty, ThicknessProperty, IsBusyProperty, IsPulsingProperty);

    public ChargeRing()
    {
        _timer.Tick += (_, _) => InvalidateVisual();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsBusyProperty || e.Property == IsPulsingProperty || e.Property == AnimateProperty) UpdateTimer();
        };
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public IBrush? RingBrush { get => GetValue(RingBrushProperty); set => SetValue(RingBrushProperty, value); }
    public IBrush? TrackBrush { get => GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    /// <summary>Colour follows the charge level smoothly instead of the state brush.</summary>
    public bool ColorByValue { get => GetValue(ColorByValueProperty); set => SetValue(ColorByValueProperty, value); }
    public bool IsBusy { get => GetValue(IsBusyProperty); set => SetValue(IsBusyProperty, value); }
    public bool IsPulsing { get => GetValue(IsPulsingProperty); set => SetValue(IsPulsingProperty, value); }
    /// <summary>False removes the running animations (reduce motion); the busy state then shows a static partial arc.</summary>
    public bool Animate { get => GetValue(AnimateProperty); set => SetValue(AnimateProperty, value); }

    private void UpdateTimer()
    {
        var needed = Animate && (IsBusy || IsPulsing) && _attached;
        if (needed && !_timer.IsEnabled) { _t0 = DateTime.UtcNow; _timer.Start(); }
        else if (!needed && _timer.IsEnabled) _timer.Stop();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _attached = true; UpdateTimer(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { _attached = false; _timer.Stop(); base.OnDetachedFromVisualTree(e); }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        var radius = (size - Thickness) / 2;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);

        if (TrackBrush is { } track)
            context.DrawGeometry(null, new Pen(track, Thickness, lineCap: PenLineCap.Round), Arc(center, radius, StartAngle, Sweep));

        var ring = ColorByValue && !IsBusy ? new SolidColorBrush(ColorAt(Value)) : RingBrush;
        if (ring is null) return;
        var seconds = (DateTime.UtcNow - _t0).TotalSeconds;

        if (IsBusy)
        {
            const double comet = 70;
            var p = Animate ? (seconds / 1.6) % 1.0 : 0.15;
            var eased = p < 0.5 ? 2 * p * p : 1 - Math.Pow(-2 * p + 2, 2) / 2;   // ease in and out along the track
            var start = StartAngle + eased * (Sweep - comet);
            using (context.PushOpacity(0.9))
                context.DrawGeometry(null, new Pen(ring, Thickness, lineCap: PenLineCap.Round), Arc(center, radius, start, comet));
            return;
        }

        var fraction = Math.Clamp(Value, 0, 100) / 100.0;
        if (fraction <= 0.001) return;
        var opacity = IsPulsing && Animate ? 0.78 + 0.22 * (0.5 + 0.5 * Math.Sin(seconds * 2 * Math.PI / 3.0)) : 1.0;
        using (context.PushOpacity(opacity))
            context.DrawGeometry(null, new Pen(ring, Thickness, lineCap: PenLineCap.Round), Arc(center, radius, StartAngle, Sweep * fraction));
    }

    /// <summary>Pure red at 20% and below, pure green at 95% and above, the hue moves evenly through orange, yellow and lime between.</summary>
    private static Color ColorAt(double percent)
    {
        var t = Math.Clamp((percent - 20) / 75.0, 0, 1);
        return FromHsv(t * 135, 0.80, 0.93);
    }

    private static Color FromHsv(double hue, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = hue switch { < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), _ => (0.0, c, x) };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private static StreamGeometry Arc(Point center, double radius, double startDeg, double sweepDeg)
    {
        static Point At(Point c, double r, double deg)
        {
            var rad = deg * Math.PI / 180;
            return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
        }
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(At(center, radius, startDeg), false);
        ctx.ArcTo(At(center, radius, startDeg + sweepDeg), new Size(radius, radius), 0, sweepDeg > 180, SweepDirection.Clockwise);
        ctx.EndFigure(false);
        return geometry;
    }
}
