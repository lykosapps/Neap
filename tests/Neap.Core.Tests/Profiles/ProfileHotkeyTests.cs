using Neap.Core.Audio;
using Neap.Core.Profiles;
using Neap.Core.Settings;

namespace Neap.Core.Tests.Profiles;

public class ProfileHotkeyTests
{
    private static readonly ProfileSettings Blank = new(
        NoiseMode.Off, 0, false, 0, 0, false, 0, false, 0, null, null,
        SpatialFormat.Off, 0, new ModeChoice(0, false), 1);

    private static Profile With(string id, string name, KeyChord? hotkey = null) =>
        new(id, name, [], [], Blank, hotkey);

    [Fact]
    public void SettingStoresAValidChordAndClearingRemovesIt()
    {
        var chord = new KeyChord(KeyChord.Control | KeyChord.Alt, 0x31);
        var profiles = new[] { With("1", "Gaming"), With("2", "Chill") };

        var bound = ProfileHotkeys.Set(profiles, "1", chord);
        Assert.Equal(chord, bound.Single(p => p.Id == "1").Hotkey);
        Assert.Null(bound.Single(p => p.Id == "2").Hotkey);

        var cleared = ProfileHotkeys.Set(bound, "1", null);
        Assert.Null(cleared.Single(p => p.Id == "1").Hotkey);
    }

    [Fact]
    public void BareKeyWithoutModifierIsRefused()
    {
        var bare = new KeyChord(0, 0x31);
        Assert.False(bare.Sane);

        var profiles = new[] { With("1", "Gaming") };
        var after = ProfileHotkeys.Set(profiles, "1", bare);
        Assert.Null(after.Single().Hotkey);
    }

    [Fact]
    public void ConflictFindsAnotherProfileHoldingTheSameChord()
    {
        var chord = new KeyChord(KeyChord.Control | KeyChord.Shift, 0x31);
        var profiles = new[] { With("1", "Gaming", chord), With("2", "Chill") };

        Assert.Equal("Gaming", ProfileHotkeys.UsedBy(profiles, "2", chord)?.Name);
        Assert.Null(ProfileHotkeys.UsedBy(profiles, "1", chord));
        Assert.Null(ProfileHotkeys.UsedBy(profiles, "2", new KeyChord(KeyChord.Control | KeyChord.Shift, 0x32)));
    }
}
