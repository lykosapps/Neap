namespace Neap.Core.Profiles;

/// <summary>A global key combination kept on a profile: RegisterHotKey modifier flags and a virtual-key code.</summary>
public readonly record struct KeyChord(uint Modifiers, uint Key)
{
    public const uint Alt = 0x0001, Control = 0x0002, Shift = 0x0004, Windows = 0x0008;

    /// <summary>Whether the combination has at least one modifier so a bare key is never taken from other programs.</summary>
    public bool Sane => (Modifiers & (Alt | Control | Shift | Windows)) != 0;
}

/// <summary>Rules for assigning global keyboard shortcuts to profiles.</summary>
public static class ProfileHotkeys
{
    /// <summary>The other profile that already holds this combination, or null when none does.</summary>
    public static Profile? UsedBy(IReadOnlyList<Profile> profiles, string profileId, KeyChord chord) =>
        profiles.FirstOrDefault(p => p.Id != profileId && p.Hotkey == chord);

    /// <summary>Sets or clears a profile's shortcut, refusing a bare key with no modifier.</summary>
    public static IReadOnlyList<Profile> Set(IReadOnlyList<Profile> profiles, string profileId, KeyChord? chord)
    {
        if (chord is { Sane: false }) return profiles;
        return profiles.Select(p => p.Id == profileId ? p with { Hotkey = chord } : p).ToList();
    }
}
