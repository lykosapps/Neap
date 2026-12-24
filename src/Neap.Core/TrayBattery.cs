using Neap.Core.Connection;

namespace Neap.Core;

/// <summary>What the notification-area icon shows when the headset has a battery reading.</summary>
public enum TrayIconStyle
{
    /// <summary>Neap's own mark.</summary>
    Mark,

    /// <summary>A battery drawn to the headset's charge.</summary>
    Icon,

    /// <summary>The headset's charge as a number.</summary>
    Percentage,
}

/// <summary>What the notification-area icon draws right now.</summary>
/// <param name="Style">Whether to draw Neap's mark, a battery icon, or the percentage.</param>
/// <param name="Percent">The charge to draw (0 to 100), or null when <see cref="Style"/> is <see cref="TrayIconStyle.Mark"/>.</param>
/// <param name="Charging">Whether the headset is charging.</param>
/// <param name="Tone">The tone for the charge: good while charging, critical at or below 10%, caution at or below 20%, neutral otherwise.</param>
public readonly record struct TrayIconLook(
    TrayIconStyle Style,
    int? Percent = null,
    bool Charging = false,
    Tone Tone = Tone.Neutral);

/// <summary>Decides what the notification-area icon shows from the person's preference and the headset's battery.</summary>
/// <remarks>
/// <para>
/// The choice is kept by name, so a name no longer known falls back to Neap's
/// mark rather than failing. Without a trusted battery reading, or while the
/// charge sits above a chosen threshold, the icon falls back to Neap's mark so
/// the app stays recognisable in the notification area.
/// </para>
/// <para>
/// The low and critical levels match the battery bar on Home: caution at a
/// fifth, critical at a tenth, and good while charging.
/// </para>
/// </remarks>
public static class TrayBattery
{
    /// <summary>The lowest threshold offered, in percent.</summary>
    public const int MinimumThreshold = 10;

    /// <summary>The highest threshold offered, in percent.</summary>
    public const int MaximumThreshold = 90;

    /// <summary>The step between threshold values, in percent.</summary>
    public const int ThresholdStep = 5;

    /// <summary>The threshold used before the person changes it, in percent.</summary>
    public const int DefaultThreshold = 20;

    /// <summary>The charge at or below which the battery reads as low.</summary>
    public const int Low = 20;

    /// <summary>The charge at or below which the battery reads as critical.</summary>
    public const int Critical = 10;

    /// <summary>The name a style is kept under.</summary>
    public static string NameOf(TrayIconStyle style) => style switch
    {
        TrayIconStyle.Icon => "icon",
        TrayIconStyle.Percentage => "percentage",
        _ => "mark",
    };

    /// <summary>The style a saved name stands for, or <see cref="TrayIconStyle.Mark"/> when none is known.</summary>
    public static TrayIconStyle Parse(string? saved) => saved?.ToLowerInvariant() switch
    {
        "icon" => TrayIconStyle.Icon,
        "percentage" => TrayIconStyle.Percentage,
        _ => TrayIconStyle.Mark,
    };

    /// <summary>Keeps a saved or chosen threshold within the offered range.</summary>
    public static int ClampThreshold(int threshold) => Math.Clamp(threshold, MinimumThreshold, MaximumThreshold);

    /// <summary>The tone for a battery reading: good while charging, critical at or below 10%, caution at or below 20%, neutral otherwise.</summary>
    public static Tone ToneOf(int percent, bool charging) =>
        charging ? Tone.Good
        : percent <= Critical ? Tone.Critical
        : percent <= Low ? Tone.Caution
        : Tone.Neutral;

    /// <summary>What the notification-area icon should draw for the chosen settings and the headset's current reading.</summary>
    /// <param name="style">The person's chosen style.</param>
    /// <param name="onlyBelow">Whether to show the battery only at or below <paramref name="threshold"/>.</param>
    /// <param name="threshold">The charge at or below which the battery shows when <paramref name="onlyBelow"/> is true.</param>
    /// <param name="reading">The headset's current battery reading, or null when unavailable.</param>
    public static TrayIconLook Look(TrayIconStyle style, bool onlyBelow, int threshold, BatteryReading? reading)
    {
        if (style == TrayIconStyle.Mark || reading is not { Settling: false } battery)
            return new TrayIconLook(TrayIconStyle.Mark);

        int percent = Math.Clamp(battery.Percent, 0, 100);
        if (onlyBelow && percent > ClampThreshold(threshold))
            return new TrayIconLook(TrayIconStyle.Mark);

        return new TrayIconLook(style, percent, battery.Charging, ToneOf(percent, battery.Charging));
    }
}
