using System.Globalization;

namespace Neap.Core.Diagnostics;

/// <summary>What kind of action a guided headset capture step asks for.</summary>
public enum CaptureStepKind
{
    Physical,
    SwarmDiff,
}

/// <summary>One prompted step in a guided headset capture.</summary>
/// <param name="Id">Stable step identifier.</param>
/// <param name="Kind">Whether the person uses a physical control or runs a Swarm II comparison.</param>
public sealed record CaptureStep(string Id, CaptureStepKind Kind);

/// <summary>One headset setting that changed between two snapshots.</summary>
/// <param name="Key">The key as lowercase hex.</param>
/// <param name="Before">The value before the change, or null when newly reported.</param>
/// <param name="After">The value after the change, or null when no longer reported.</param>
public sealed record ValueDiff(string Key, string? Before, string? After);

/// <summary>
/// The ordered steps for recording an unrecognised headset, and the diff rule
/// for comparing snapshots before and after changing a setting in Swarm II.
/// </summary>
public static class CaptureGuide
{
    /// <summary>Link signal strength keys that fluctuate constantly and would pollute a Swarm II comparison or step feedback.</summary>
    private static readonly HashSet<string> VolatileKeys = new(StringComparer.OrdinalIgnoreCase) { "320", "330" };

    /// <summary>Whether a key is routine wireless telemetry that should not count as user input or a Swarm II diff.</summary>
    public static bool IsNoise(string key) => VolatileKeys.Contains(key);

    /// <summary>The steps to walk through during a guided capture.</summary>
    /// <param name="includeSwarmDiff">Whether to include the Windows-only Swarm II before/after comparison step.</param>
    public static IReadOnlyList<CaptureStep> Steps(bool includeSwarmDiff)
    {
        var steps = new List<CaptureStep>
        {
            new("volume_wheel", CaptureStepKind.Physical),
            new("second_wheel", CaptureStepKind.Physical),
            new("mic_mute", CaptureStepKind.Physical),
            new("mode_button", CaptureStepKind.Physical),
            new("other_buttons", CaptureStepKind.Physical),
            new("power_cycle", CaptureStepKind.Physical),
        };
        if (includeSwarmDiff) steps.Add(new("swarm_diff", CaptureStepKind.SwarmDiff));
        return steps;
    }

    /// <summary>Finds every non-volatile key that changed, appeared, or disappeared between two snapshots.</summary>
    public static IReadOnlyList<ValueDiff> Diff(
        IReadOnlyDictionary<string, string> before,
        IReadOnlyDictionary<string, string> after)
    {
        var keys = before.Keys.Union(after.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(key => !VolatileKeys.Contains(key))
            .OrderBy(Order)
            .ThenBy(key => key, StringComparer.OrdinalIgnoreCase);

        var diffs = new List<ValueDiff>();
        foreach (string key in keys)
        {
            bool hadBefore = before.TryGetValue(key, out string? oldValue);
            bool hasAfter = after.TryGetValue(key, out string? newValue);
            if (hadBefore && hasAfter && string.Equals(oldValue, newValue, StringComparison.Ordinal)) continue;
            diffs.Add(new ValueDiff(key.ToLowerInvariant(), hadBefore ? oldValue : null, hasAfter ? newValue : null));
        }
        return diffs;
    }

    private static int Order(string key) =>
        int.TryParse(key, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue;
}
