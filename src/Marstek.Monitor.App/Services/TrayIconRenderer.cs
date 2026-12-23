using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Marstek.Monitor.App.Services;

/// <summary>
/// Draws the menu bar / tray badge as a bitmap. Avalonia's TrayIcon has no text API, so the text is part of the image.
/// A filled rounded badge keeps the text readable on any menu bar colour (no template image tricks).
/// </summary>
public static class TrayIconRenderer
{
    public const double Height = 16; // points (Windows tray icons are square, about 16 to 32 px)

    public static WindowIcon Render(string text, Color background, Color foreground, double scale = 2)
    {
        var typeface = new Typeface(new FontFamily("-apple-system, Segoe UI, Helvetica Neue, Arial"), FontStyle.Normal, FontWeight.SemiBold);
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, new SolidColorBrush(foreground));
        var widthPt = Math.Max(Height, Math.Ceiling(formatted.Width) + 8);
        var size = new PixelSize((int)Math.Ceiling(widthPt * scale), (int)Math.Ceiling(Height * scale));
        var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            var rect = new Rect(0, 0, widthPt, Height);
            ctx.DrawRectangle(new SolidColorBrush(background), null, new RoundedRect(rect, 5));
            ctx.DrawText(formatted, new Point((widthPt - formatted.Width) / 2, (Height - formatted.Height) / 2));
        }
        return new WindowIcon(bitmap);
    }
}
