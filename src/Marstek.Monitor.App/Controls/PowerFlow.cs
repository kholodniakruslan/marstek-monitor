using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Marstek.Monitor.App.Controls;

/// <summary>
/// Mains, battery and home as three small icons joined by two wires. A wire with current shows moving beads:
/// green towards the battery while charging, red away from it while it feeds the load.
/// </summary>
public sealed class PowerFlow : Control
{
    public static readonly StyledProperty<bool> IsChargingProperty = AvaloniaProperty.Register<PowerFlow, bool>(nameof(IsCharging));
    public static readonly StyledProperty<bool> IsDischargingProperty = AvaloniaProperty.Register<PowerFlow, bool>(nameof(IsDischarging));
    public static readonly StyledProperty<double> LevelProperty = AvaloniaProperty.Register<PowerFlow, double>(nameof(Level));
    public static readonly StyledProperty<bool> AnimateProperty = AvaloniaProperty.Register<PowerFlow, bool>(nameof(Animate), true);

    private static readonly Color ChargeColor = Color.Parse("#3DE09A");
    private static readonly Color LoadColor = Color.Parse("#F0505F");

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DateTime _t0 = DateTime.UtcNow;
    private bool _attached;

    static PowerFlow() => AffectsRender<PowerFlow>(IsChargingProperty, IsDischargingProperty, LevelProperty);

    public PowerFlow()
    {
        _timer.Tick += (_, _) => InvalidateVisual();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsChargingProperty || e.Property == IsDischargingProperty || e.Property == AnimateProperty) UpdateTimer();
        };
    }

    public bool IsCharging { get => GetValue(IsChargingProperty); set => SetValue(IsChargingProperty, value); }
    public bool IsDischarging { get => GetValue(IsDischargingProperty); set => SetValue(IsDischargingProperty, value); }
    /// <summary>Battery fill, percent.</summary>
    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public bool Animate { get => GetValue(AnimateProperty); set => SetValue(AnimateProperty, value); }

    private void UpdateTimer()
    {
        var needed = Animate && (IsCharging || IsDischarging) && _attached;
        if (needed && !_timer.IsEnabled) _timer.Start();
        else if (!needed && _timer.IsEnabled) _timer.Stop();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _attached = true; UpdateTimer(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { _attached = false; _timer.Stop(); base.OnDetachedFromVisualTree(e); }

    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, 56);

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var cy = Bounds.Height / 2;
        var third = w / 3;
        var xs = new[] { third / 2, w / 2, w - third / 2 };
        var idle = (this.FindResource("OfflineBrush") as IBrush) ?? Brushes.Gray;
        var text = (this.FindResource("TextBrush") as IBrush) ?? Brushes.White;
        var seconds = (DateTime.UtcNow - _t0).TotalSeconds;

        // wires, drawn between the icon edges
        DrawWire(context, xs[0] + 22, xs[1] - 24, cy, IsCharging, ChargeColor, idle, seconds, forward: true);
        DrawWire(context, xs[1] + 24, xs[2] - 22, cy, IsDischarging, LoadColor, idle, seconds, forward: true);

        DrawPlug(context, xs[0], cy, IsCharging ? new SolidColorBrush(ChargeColor) : idle);
        DrawBattery(context, xs[1], cy, text, Level, IsCharging ? ChargeColor : IsDischarging ? LoadColor : (idle as ISolidColorBrush)?.Color ?? Colors.Gray);
        DrawHome(context, xs[2], cy, IsDischarging ? new SolidColorBrush(LoadColor) : idle);
    }

    private void DrawWire(DrawingContext ctx, double x0, double x1, double y, bool active, Color color, IBrush idle, double seconds, bool forward)
    {
        var pen = new Pen(active ? new SolidColorBrush(color, 0.35) : idle, 2, lineCap: PenLineCap.Round);
        ctx.DrawLine(pen, new Point(x0, y), new Point(x1, y));
        if (!active) return;
        const int beads = 4;
        var len = x1 - x0;
        var phase = Animate ? seconds * 0.9 % 1.0 : 0.5;
        for (var i = 0; i < beads; i++)
        {
            var t = (i / (double)beads + phase) % 1.0;
            var x = x0 + len * (forward ? t : 1 - t);
            var fade = Math.Sin(t * Math.PI);                 // beads appear and vanish softly at the ends
            ctx.DrawEllipse(new SolidColorBrush(color, 0.25 * fade), null, new Point(x, y), 7, 7);
            ctx.DrawEllipse(new SolidColorBrush(color, 0.4 + 0.6 * fade), null, new Point(x, y), 3.2, 3.2);
        }
    }

    private static void DrawPlug(DrawingContext ctx, double cx, double cy, IBrush brush)
    {
        var pen = new Pen(brush, 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var body = new StreamGeometry();
        using (var g = body.Open())
        {
            g.BeginFigure(new Point(cx - 9, cy - 3), false);
            g.LineTo(new Point(cx + 9, cy - 3)); g.LineTo(new Point(cx + 9, cy + 3));
            g.ArcTo(new Point(cx - 9, cy + 3), new Size(9, 9), 0, false, SweepDirection.Clockwise);
            g.EndFigure(true);
        }
        ctx.DrawGeometry(null, pen, body);
        ctx.DrawLine(pen, new Point(cx - 4, cy - 3), new Point(cx - 4, cy - 10));
        ctx.DrawLine(pen, new Point(cx + 4, cy - 3), new Point(cx + 4, cy - 10));
        ctx.DrawLine(pen, new Point(cx, cy + 12), new Point(cx, cy + 17));
    }

    private static void DrawBattery(DrawingContext ctx, double cx, double cy, IBrush outline, double level, Color fill)
    {
        var pen = new Pen(outline, 2.2, lineJoin: PenLineJoin.Round);
        var body = new Rect(cx - 20, cy - 11, 40, 22);
        ctx.DrawRectangle(null, pen, body, 5, 5);
        ctx.DrawRectangle(outline, null, new Rect(cx + 21.5, cy - 4, 3.5, 8), 1.5, 1.5);
        var inner = new Rect(body.X + 4, body.Y + 4, (body.Width - 8) * Math.Clamp(level, 0, 100) / 100.0, body.Height - 8);
        if (inner.Width > 1) ctx.DrawRectangle(new SolidColorBrush(fill), null, inner, 2, 2);
    }

    private static void DrawHome(DrawingContext ctx, double cx, double cy, IBrush brush)
    {
        var pen = new Pen(brush, 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(cx - 11, cy + 1), false);
            c.LineTo(new Point(cx, cy - 10)); c.LineTo(new Point(cx + 11, cy + 1));
            c.EndFigure(false);
            c.BeginFigure(new Point(cx - 8, cy - 2), false);
            c.LineTo(new Point(cx - 8, cy + 11)); c.LineTo(new Point(cx + 8, cy + 11)); c.LineTo(new Point(cx + 8, cy - 2));
            c.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, g);
    }
}
