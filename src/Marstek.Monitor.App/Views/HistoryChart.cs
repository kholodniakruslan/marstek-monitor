using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Marstek.Monitor.Storage;
using ScottPlot;
using ScottPlot.Avalonia;
using ScottPlot.Plottables;

namespace Marstek.Monitor.App.Views;

public enum ChartRange { Day, Week, Month }

/// <summary>Charge (area, left axis) and load (line, right axis) over a day, week or month, with a hover read-out.</summary>
public sealed class HistoryChart
{
    private readonly AvaPlot _plot;
    private readonly TextBlock _empty;
    private readonly TextBlock _hover;
    private readonly SampleStore _store;
    private readonly Func<string, string> _localise;
    private double[] _xs = [];
    private double[] _soc = [];
    private double[] _load = [];
    private Crosshair? _crosshair;
    private ScottPlot.AxisPanels.RightAxis? _rightAxis;
    public ChartRange Range { get; private set; } = ChartRange.Day;

    public HistoryChart(AvaPlot plot, TextBlock empty, TextBlock hover, SampleStore store, Func<string, string> localise)
    {
        _plot = plot;
        _empty = empty;
        _hover = hover;
        _store = store;
        _localise = localise;
        _plot.UserInputProcessor.Disable();
        _plot.PointerMoved += OnPointerMoved;
        _plot.PointerExited += (_, _) => { _hover.Text = ""; if (_crosshair is not null) { _crosshair.IsVisible = false; _plot.Refresh(); } };
    }

    public void SetRange(ChartRange range)
    {
        Range = range;
        Refresh();
    }

    public void Refresh()
    {
        var now = DateTimeOffset.UtcNow;
        var xs = new List<double>();
        var soc = new List<double>();
        var load = new List<double>();
        if (Range == ChartRange.Day)
        {
            foreach (var r in _store.QueryRaw(now.AddHours(-24), now))
            {
                if (r.Soc is not { } s) continue;
                xs.Add(r.TimestampUtc.LocalDateTime.ToOADate());
                soc.Add(s);
                load.Add(r.LoadW ?? 0);
            }
        }
        else
        {
            var days = Range == ChartRange.Week ? 7 : 30;
            foreach (var b in _store.QueryCombined5m(now.AddDays(-days), now))
            {
                if (b.SocAvg is not { } s) continue;
                xs.Add(b.BucketUtc.LocalDateTime.ToOADate());
                soc.Add(s);
                load.Add(b.LoadAvg ?? 0);
            }
        }
        _xs = xs.ToArray(); _soc = soc.ToArray(); _load = load.ToArray();
        Draw();
    }

    public void Draw()
    {
        var dark = _plot.ActualThemeVariant == ThemeVariant.Dark;
        var p = _plot.Plot;
        p.Clear();
        var text = dark ? Color.FromHex("#9AA4B2") : Color.FromHex("#566070");
        var good = dark ? Color.FromHex("#3DDC97") : Color.FromHex("#0F8F5F");
        var blue = dark ? Color.FromHex("#5AB0FF") : Color.FromHex("#1565C0");
        p.FigureBackground.Color = Colors.Transparent;
        p.DataBackground.Color = Colors.Transparent;
        p.Grid.MajorLineColor = text.WithAlpha(0.18);
        p.Axes.Color(text);

        _empty.IsVisible = _xs.Length < 2;
        _plot.IsVisible = _xs.Length >= 2;
        if (_xs.Length >= 2)
        {
            var area = p.Add.Scatter(_xs, _soc);
            area.Color = good;
            area.MarkerSize = 0;
            area.LineWidth = 2;
            area.FillY = true;
            area.FillYColor = good.WithAlpha(0.16);
            area.FillYValue = 0;

            var right = _rightAxis ??= p.Axes.AddRightAxis();
            var line = p.Add.Scatter(_xs, _load);
            line.Axes.YAxis = right;
            line.Color = blue;
            line.MarkerSize = 0;
            line.LineWidth = 1.5f;
            right.LabelText = "W";
            right.LabelFontColor = blue;
            right.Color(blue);
            p.Axes.Left.Label.Text = "%";
            p.Axes.Left.Label.ForeColor = good;
            p.Axes.DateTimeTicksBottom();
            p.Axes.Color(text);   // the date axis is a new object and does not inherit the colours set above
            right.Color(blue);
            right.LabelFontColor = blue;
            p.Axes.Left.Label.ForeColor = good;
            if (p.Axes.Bottom.TickGenerator is ScottPlot.TickGenerators.DateTimeAutomatic dt)
            {
                var span = _xs[^1] - _xs[0];
                dt.LabelFormatter = d => span <= 2 ? d.ToString("HH:mm") : d.ToString("dd.MM");
            }
            p.Axes.SetLimitsY(0, 100, p.Axes.Left);
            p.Axes.SetLimitsX(_xs[0], _xs[^1]);
            right.Min = 0;
            right.Max = Math.Max(300, _load.Max() * 1.2);

            _crosshair = p.Add.Crosshair(_xs[0], 0);
            _crosshair.IsVisible = false;
            _crosshair.LineColor = text.WithAlpha(0.6);
            _crosshair.LineWidth = 1f;
        }
        _plot.Refresh();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_xs.Length < 2 || _crosshair is null) return;
        var pos = e.GetPosition(_plot);
        var scale = _plot.DisplayScale;
        var coords = _plot.Plot.GetCoordinates(new Pixel((float)(pos.X * scale), (float)(pos.Y * scale)));
        var i = Array.BinarySearch(_xs, coords.X);
        if (i < 0) i = ~i;
        i = Math.Clamp(i, 0, _xs.Length - 1);
        if (i > 0 && Math.Abs(_xs[i - 1] - coords.X) < Math.Abs(_xs[i] - coords.X)) i--;
        _crosshair.Position = new Coordinates(_xs[i], 0);
        _crosshair.IsVisible = true;
        var when = DateTime.FromOADate(_xs[i]);
        _hover.Text = $"{when:g}   {Math.Round(_soc[i]):0}%   {Math.Round(_load[i]):0} W";
        _plot.Refresh();
    }
}
