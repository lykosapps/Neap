using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Microsoft.Win32;
using Neap.Core;
using Neap.Core.Connection;

namespace Neap.Desktop;

/// <summary>
/// Draws the notification-area icon: Neap's mark, a battery gauge, or the
/// battery percentage, coloured for the taskbar's shade.
/// </summary>
/// <remarks>
/// Windows has a taskbar shade set apart from the app's own theme, and reports
/// the small icon's exact pixel size for the display's scale. Rendering at
/// that size avoids scaling blur on 100% to 200% taskbars. On Linux a 32 px
/// bitmap is handed to the status notifier host.
/// </remarks>
internal static class TrayPicture
{
    private const int SmCxSmIcon = 49;
    private const int DefaultLinuxSize = 32;

    private static readonly Typeface NumberFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    /// <summary>Whether the taskbar or panel where the icon sits is light.</summary>
    public static bool IsLightTaskbar() => OperatingSystem.IsWindows()
        ? TaskbarIsLight()
        : PanelShade.IsLight(Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"),
            Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Light);

    /// <summary>The pixel size to render a dynamic icon at for this system.</summary>
    public static int IconSize() => OperatingSystem.IsWindows()
        ? Math.Clamp(GetSystemMetrics(SmCxSmIcon), 16, 64)
        : DefaultLinuxSize;

    /// <summary>Draws the notification-area icon for <paramref name="look"/>.</summary>
    public static WindowIcon Draw(TrayIconLook look, bool lightTaskbar, int size)
    {
        if (look.Style == TrayIconStyle.Mark || look.Percent is null)
        {
            string shade = lightTaskbar ? "light" : "dark";
            return new WindowIcon(AssetLoader.Open(new Uri($"avares://Neap.Desktop/Assets/tray-{shade}.ico")));
        }

        using var bitmap = RenderBitmap(look, lightTaskbar, size);
        return new WindowIcon(bitmap);
    }

    /// <summary>Renders a battery icon or percentage to a bitmap of <paramref name="size"/> pixels square.</summary>
    internal static RenderTargetBitmap RenderBitmap(TrayIconLook look, bool lightTaskbar, int size)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        var variant = PaletteVariant(lightTaskbar);
        var foreground = Brush("NeapTextBrush", variant);
        var accent = ToneBrush(look.Tone, variant);

        using var ctx = bitmap.CreateDrawingContext();
        // Transparent bitmaps must use grayscale antialiasing: subpixel LCD
        // rendering assumes an opaque surface and mangles dark text on alpha 0.
        using var text = ctx.PushTextOptions(new TextOptions { TextRenderingMode = TextRenderingMode.Antialias });
        int percent = Math.Clamp(look.Percent ?? 0, 0, 100);

        if (look.Style == TrayIconStyle.Percentage)
            DrawPercentage(ctx, size, percent, look.Charging, accent);
        else
            DrawBattery(ctx, size, percent, look.Charging, foreground, accent, lightTaskbar);

        return bitmap;
    }

    private static void DrawBattery(
        DrawingContext ctx,
        int size,
        int percent,
        bool charging,
        IBrush foreground,
        IBrush fillBrush,
        bool lightTaskbar)
    {
        double stroke = Math.Max(1, Math.Round(size / 16.0));
        double left = Math.Round(size * 0.04);
        double nubWidth = Math.Max(2, Math.Round(size * 0.12));
        double bodyWidth = size - left * 2 - nubWidth;
        double bodyHeight = Math.Round(size * 0.62);
        double bodyTop = Math.Floor((size - bodyHeight) / 2.0);
        double radius = Math.Max(1.5, Math.Round(size * 0.1));

        // Battery outline snapped to whole pixels so the 1 px border stays sharp at 16 px.
        var bodyRect = new Rect(
            left + stroke / 2.0,
            bodyTop + stroke / 2.0,
            bodyWidth - stroke,
            bodyHeight - stroke);
        ctx.DrawRectangle(null, new Pen(foreground, stroke), bodyRect, radius, radius);

        // Positive terminal nub on the right end.
        double nubHeight = Math.Max(4, Math.Round(bodyHeight * 0.42));
        double nubTop = Math.Round((size - nubHeight) / 2.0);
        double nubRadius = Math.Max(1, nubWidth * 0.4);
        ctx.DrawRectangle(
            foreground,
            null,
            new RoundedRect(new Rect(left + bodyWidth, nubTop, nubWidth, nubHeight), 0, nubRadius, nubRadius, 0));

        // Inner charge bar inset by one stroke width inside the outline.
        double inset = stroke * 2.0;
        double innerWidth = Math.Max(0, bodyWidth - inset * 2.0);
        double innerHeight = Math.Max(0, bodyHeight - inset * 2.0);
        if (percent > 0 && innerWidth > 0 && innerHeight > 0)
        {
            double fillWidth = Math.Max(1, Math.Round(innerWidth * percent / 100.0));
            double fillRadius = Math.Max(0.5, Math.Round(size / 32.0));
            var fillRect = new Rect(left + inset, bodyTop + inset, fillWidth, innerHeight);
            ctx.DrawRectangle(fillBrush, null, fillRect, fillRadius, fillRadius);
        }

        // A bolt over the centre while charging so charging is never shown by colour alone.
        if (charging)
        {
            double boltSize = Math.Round(bodyHeight * 0.95);
            double boltLeft = left + (bodyWidth - boltSize) / 2.0;
            double boltTop = bodyTop + (bodyHeight - boltSize) / 2.0;
            var bolt = new StreamGeometry();
            using (var g = bolt.Open())
            {
                Point At(double x, double y) => new(boltLeft + x * boltSize, boltTop + y * boltSize);
                g.BeginFigure(At(0.58, 0.04), isFilled: true);
                g.LineTo(At(0.18, 0.56));
                g.LineTo(At(0.46, 0.56));
                g.LineTo(At(0.40, 0.96));
                g.LineTo(At(0.82, 0.44));
                g.LineTo(At(0.54, 0.44));
                g.EndFigure(isClosed: true);
            }

            // A thin halo in the taskbar's ground shade keeps the bolt crisp over both filled and empty halves.
            var halo = Brush("NeapGroundBrush", lightTaskbar ? ThemeVariant.Light : ThemeVariant.Dark);
            ctx.DrawGeometry(foreground, new Pen(halo, Math.Max(1, stroke), lineJoin: PenLineJoin.Round), bolt);
            ctx.DrawGeometry(foreground, null, bolt);
        }
    }

    private static void DrawPercentage(DrawingContext ctx, int size, int percent, bool charging, IBrush brush)
    {
        string text = percent.ToString(CultureInfo.InvariantCulture);
        double barHeight = charging ? Math.Max(1.5, Math.Round(size * 0.11)) : 0;
        double barGap = charging ? Math.Max(1, Math.Round(size * 0.06)) : 0;
        double availableHeight = size - barHeight - barGap;

        double fontSize = percent >= 100 ? size * 0.56 : size * 0.80;
        var formatted = Measure(text, fontSize, brush);
        if (formatted.Width > size)
        {
            fontSize *= size / formatted.Width;
            formatted = Measure(text, fontSize, brush);
        }

        // Digits sit above the baseline with no descenders, so centring by baseline
        // avoids the upward drift that using full line height produces.
        double capHeight = formatted.Baseline * 0.72;
        double x = Math.Round((size - formatted.Width) / 2.0);
        double y = Math.Round((availableHeight - capHeight) / 2.0 - (formatted.Baseline - capHeight));
        ctx.DrawText(formatted, new Point(x, y));

        if (charging)
        {
            double barWidth = Math.Round(size * 0.76);
            double barX = Math.Round((size - barWidth) / 2.0);
            double barY = size - barHeight;
            double barRadius = barHeight / 2.0;
            ctx.DrawRectangle(brush, null, new Rect(barX, barY, barWidth, barHeight), barRadius, barRadius);
        }
    }

    private static FormattedText Measure(string text, double fontSize, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NumberFace, fontSize, brush);

    private static ThemeVariant PaletteVariant(bool lightTaskbar)
    {
        if (Application.Current is { } app && HighContrast.Variant(app) is { } contrast)
            return contrast;
        return lightTaskbar ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    private static IBrush ToneBrush(Tone tone, ThemeVariant variant) => tone switch
    {
        Tone.Good => Brush("NeapToneGoodBrush", variant),
        Tone.Caution => Brush("NeapToneCautionBrush", variant),
        Tone.Critical => Brush("NeapToneCriticalBrush", variant),
        _ => Brush("NeapTextBrush", variant),
    };

    private static IBrush Brush(string key, ThemeVariant variant) =>
        Application.Current?.TryGetResource(key, variant, out object? value) == true && value is IBrush brush
            ? brush
            : variant == ThemeVariant.Light ? Brushes.Black : Brushes.White;

    [SupportedOSPlatform("windows")]
    private static bool TaskbarIsLight() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;

    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
}
