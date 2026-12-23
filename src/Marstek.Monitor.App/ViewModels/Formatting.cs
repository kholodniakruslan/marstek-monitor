using Marstek.Monitor.App.Localization;

namespace Marstek.Monitor.App.ViewModels;

public static class Formatting
{
    public static string Duration(TimeSpan t)
    {
        var total = (int)Math.Round(t.TotalMinutes);
        if (total < 1) return Loc.F("fmt.minutes", 0);
        var h = total / 60;
        var m = total % 60;
        if (h == 0) return Loc.F("fmt.minutes", m);
        if (h >= 48) return Loc.F("fmt.days", Math.Round(h / 24.0, 1));
        if (h >= 10) return Loc.F("fmt.hours", h);
        return m == 0 ? Loc.F("fmt.hours", h) : Loc.F("fmt.hoursMinutes", h, m);
    }

    public static string Ago(TimeSpan t)
    {
        var s = (int)Math.Max(0, t.TotalSeconds);
        if (s < 5) return Loc.Instance["fmt.justNow"];
        if (s < 60) return Loc.F("fmt.secondsAgo", s);
        if (s < 3600) return Loc.F("fmt.minutesAgo", s / 60);
        return Loc.F("fmt.hoursAgo", s / 3600);
    }

    public static string Watts(double? w) => w is { } v ? $"{Math.Round(v):0} W" : "\u2014";
    public static string Kwh(double? wh) => wh is { } v ? $"{v / 1000:0.00}" : "\u2014";
}
