using Neap.Core.Updates;

namespace Neap.Core;

/// <summary>What a running copy of Neap should do when another launch reaches it.</summary>
public enum CopyAction
{
    /// <summary>Bring the running copy's window to the front.</summary>
    Show,

    /// <summary>Release the lock and exit so a newer copy can take over.</summary>
    Yield,
}

/// <summary>Decides whether a newly launched copy of Neap should focus or replace the running one.</summary>
/// <remarks>
/// A second launch of the same or an older version just wants the running
/// window back from the notification area. A strictly newer version (such as
/// a newly downloaded test build) replaces the older running copy instead of
/// silently bouncing the user back into the old version.
/// </remarks>
public static class CopyHandover
{
    private const string ReplacePrefix = "replace ";

    /// <summary>Returns whether <paramref name="incoming"/> is strictly newer than <paramref name="running"/>.</summary>
    public static bool ShouldTakeOver(Version? running, Version? incoming) =>
        running is not null && incoming is not null && Normalize(incoming) > Normalize(running);

    /// <summary>Formats the pipe message asking an older running copy to step aside for <paramref name="incoming"/>.</summary>
    public static string FormatReplace(Version incoming) => $"{ReplacePrefix}{Release.Display(incoming)}";

    /// <summary>Parses a version string written to disk or sent over the pipe, returning null when missing or invalid.</summary>
    public static Version? ParseVersion(string? text) =>
        !string.IsNullOrWhiteSpace(text) && Version.TryParse(text.Trim(), out var version) ? version : null;

    /// <summary>Decides how the running copy should respond to a message from another launch.</summary>
    public static CopyAction Decide(Version? running, string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return CopyAction.Show;
        string trimmed = message.Trim();
        if (!trimmed.StartsWith(ReplacePrefix, StringComparison.OrdinalIgnoreCase)) return CopyAction.Show;
        var incoming = ParseVersion(trimmed[ReplacePrefix.Length..]);
        return ShouldTakeOver(running, incoming) ? CopyAction.Yield : CopyAction.Show;
    }

    private static Version Normalize(Version version) => new(
        version.Major,
        version.Minor,
        Math.Max(0, version.Build),
        Math.Max(0, version.Revision));
}
