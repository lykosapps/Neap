using Neap.Core.Audio;
using Neap.Core.Connection;
using Neap.Core.Presets;
using Neap.Core.Profiles;
using Neap.Core.Settings;

namespace Neap.Core.Tests.Profiles;

public class ProfileEditsTests
{
    private static ProfileSettings With(string? game, string? mic, int monitoring = 50) => new(
        NoiseMode.Cancelling, 80, false, 0, 0, false, 0, false, monitoring,
        game, mic, SpatialFormat.Off, 0, new ModeChoice(0, false), 1);

    [Fact]
    public void AProfileThatAsksForTheAppsCycleIsNotEditedWhileTheHeadsetCycles()
    {
        var saved = With("Bass Boost", "Clarity") with { ModeButton = new ModeChoice(0, true) };
        var live = With("Bass Boost", "Clarity");
        Assert.True(ProfileEdits.IsEdited(saved, ProfileEdits.Keeping(live, saved, HeadsetModels.StealthProII)));
        Assert.False(ProfileEdits.IsEdited(saved, ProfileEdits.Keeping(live, saved, HeadsetModels.StealthProII, headsetCycles: true)));
    }

    [Fact]
    public void TheSameSettingsAreNotEdited() =>
        Assert.False(ProfileEdits.IsEdited(With("Bass Boost", "Clarity"), With("Bass Boost", "Clarity")));

    [Fact]
    public void AChangedSettingIsEdited() =>
        Assert.True(ProfileEdits.IsEdited(With("Bass Boost", "Clarity"), With("Bass Boost", "Clarity", monitoring: 60)));

    [Fact]
    public void ADifferentPresetIsEdited() =>
        Assert.True(ProfileEdits.IsEdited(With("Bass Boost", "Clarity"), With("Vocal Boost", "Clarity")));

    [Fact]
    public void APresetTheProfileNeverSavedIsNotAnEdit() =>
        Assert.False(ProfileEdits.IsEdited(With(null, null), With("Signature Sound", "Clarity")));

    [Fact]
    public void ASavedPresetThatIsNowUnnamedIsAnEdit() =>
        Assert.True(ProfileEdits.IsEdited(With("Bass Boost", "Clarity"), With(null, "Clarity")));

    private static ParametricShape Shape(double gain) =>
        ParametricShape.Of([.. StockBands.Game.Select((band, i) => i == 2 ? band with { Gain = gain } : band)]);

    [Fact]
    public void TheSameParametricShapeIsNotEdited() =>
        Assert.False(ProfileEdits.IsEdited(With("Bass Boost", "Clarity") with { GameShape = Shape(3) },
            With("Bass Boost", "Clarity") with { GameShape = Shape(3) }));

    [Theory]
    [InlineData(3.5)]
    [InlineData(null)]
    public void AMovedShapeOrTheTenBandsInsteadIsEdited(double? gain) =>
        Assert.True(ProfileEdits.IsEdited(With("Bass Boost", "Clarity") with { GameShape = Shape(3) },
            With("Bass Boost", "Clarity") with { GameShape = gain is double g ? Shape(g) : null }));

    [Fact]
    public void InParametricTheTenBandPresetIsNotAnEdit() =>
        Assert.False(ProfileEdits.IsEdited(With("Bass Boost", "Clarity") with { GameShape = Shape(3) },
            With("Vocal Boost", "Clarity") with { GameShape = Shape(3) }));

    [Fact]
    public void AHeadsetWithNoParametricEqualiserKeepsTheProfilesShape()
    {
        var saved = With("Bass Boost", "Clarity") with { GameShape = Shape(3) };
        Assert.Equal(Shape(3), ProfileEdits.Keeping(OnAnAtlasAir(), saved, HeadsetModels.AtlasAir with { HasParametricBands = false }).GameShape);
        Assert.Null(ProfileEdits.Keeping(With("Bass Boost", "Clarity"), saved, HeadsetModels.StealthProII).GameShape);
    }

    /// <summary>An Atlas Air has no noise cancellation, AI noise reduction, dial or Mode button, and reads them as nothing.</summary>
    private static ProfileSettings OnAnAtlasAir(int autoShutoff = 0) => new(
        NoiseMode.Off, 0, false, 0, 0, false, 0, false, 50,
        "Bass Boost", "Clarity", SpatialFormat.Off, autoShutoff, new ModeChoice(0, false), 0);

    [Fact]
    public void AStealthProIIsProfileIsNotEditedByWhatTheAtlasAirLacks()
    {
        var saved = With("Bass Boost", "Clarity");

        var live = ProfileEdits.Keeping(OnAnAtlasAir(), saved, HeadsetModels.AtlasAir);

        Assert.False(ProfileEdits.IsEdited(saved, live));
        Assert.Equal((NoiseMode.Cancelling, 80, 1), (live.NoiseMode, live.NoiseLevel, live.DialFunction));
    }

    [Fact]
    public void WhatTheAtlasAirHasStillCountsAsAnEdit() =>
        Assert.True(ProfileEdits.IsEdited(With("Bass Boost", "Clarity"),
            ProfileEdits.Keeping(OnAnAtlasAir(autoShutoff: 2), With("Bass Boost", "Clarity"), HeadsetModels.AtlasAir)));

    [Fact]
    public void AHeadsetThatHoldsEverythingKeepsItsOwnSettings() =>
        Assert.Equal(OnAnAtlasAir(), ProfileEdits.Keeping(OnAnAtlasAir(), With("Bass Boost", "Clarity"), HeadsetModels.StealthProII));

    [Fact]
    public void OnAHeadsetWithNoChatWheelTheMixIsHeld()
    {
        Assert.True(ProfileGate.HoldsMix(HeadsetModels.AtlasAir));
        Assert.False(ProfileGate.HoldsMix(HeadsetModels.StealthProII));
        Assert.False(ProfileGate.HoldsMix(null));
    }

    [Fact]
    public void AMovedMixIsAnEditOnAnAtlasAir()
    {
        var saved = OnAnAtlasAir() with { Mix = 50 };

        var live = ProfileEdits.Keeping(OnAnAtlasAir() with { Mix = 70 }, saved, HeadsetModels.AtlasAir);

        Assert.True(ProfileEdits.IsEdited(saved, live));
    }

    [Fact]
    public void OnAStealthProIITheProfilesMixIsKeptAndTheWheelsIsNotAnEdit()
    {
        var saved = With("Bass Boost", "Clarity") with { Mix = 50 };

        var live = ProfileEdits.Keeping(With("Bass Boost", "Clarity") with { Mix = 80 }, saved, HeadsetModels.StealthProII);

        Assert.Equal(50, live.Mix);
        Assert.False(ProfileEdits.IsEdited(saved, live));
    }

    [Fact]
    public void AMixTheProfileNeverSavedIsNotAnEdit() =>
        Assert.False(ProfileEdits.IsEdited(OnAnAtlasAir(), OnAnAtlasAir() with { Mix = 30 }));

    [Fact]
    public void WithNoProfileTheLiveSettingsStand() =>
        Assert.Equal(OnAnAtlasAir(), ProfileEdits.Keeping(OnAnAtlasAir(), null, HeadsetModels.AtlasAir));

    [Theory]
    [InlineData(Link.Connected, true, false, ProfileReadiness.Ready)]
    [InlineData(Link.Connected, false, false, ProfileReadiness.Reading)]
    [InlineData(Link.Connected, true, true, ProfileReadiness.ReadOnly)]
    [InlineData(Link.Connected, false, true, ProfileReadiness.ReadOnly)]
    [InlineData(Link.Quiet, true, false, ProfileReadiness.HeadsetNotAnswering)]
    [InlineData(Link.Silent, false, false, ProfileReadiness.HeadsetNotAnswering)]
    [InlineData(Link.Absent, false, false, ProfileReadiness.HeadsetNotAnswering)]
    [InlineData(Link.Connecting, false, false, ProfileReadiness.HeadsetNotAnswering)]
    public void AProfileNeedsTheHeadsetAnsweringReadAndWritable(Link link, bool read, bool readOnly, ProfileReadiness expected) =>
        Assert.Equal(expected, ProfileGate.Of(link, read, readOnly));

    /// <summary>A profile that waited on a setting the headset lacks or Neap cannot read would never be ready.</summary>
    [Theory]
    [InlineData("auto_shutoff", true)]
    [InlineData("ai_noise_reduction", false)]
    [InlineData("anc", false)]
    [InlineData("mode_button_function", false)]
    [InlineData("dial_function", false)]
    [InlineData("superhuman_hearing", true)]
    [InlineData("voice_prompt_volume", true)]
    [InlineData("noise_gate", false)]
    [InlineData("mic_monitoring", true)]
    public void AnAtlasAirsProfileHoldsOnlyWhatItCanRead(string setting, bool held) =>
        Assert.Equal(held, ProfileGate.Holds(HeadsetModels.AtlasAir, setting));

    [Theory]
    [InlineData("anc")]
    [InlineData("mode_button_function")]
    [InlineData("superhuman_hearing")]
    [InlineData("mic_monitoring")]
    public void AStealthProIIsProfileHoldsEverySetting(string setting)
    {
        Assert.True(ProfileGate.Holds(HeadsetModels.StealthProII, setting));
        Assert.True(ProfileGate.Holds(null, setting));
    }

    [Theory]
    [InlineData("Games", "witcher3.exe", "witcher3")]
    [InlineData("Steam/steamapps/common/Some Game", "Some Game.exe", "Some Game")]
    [InlineData("", "chrome.exe", "chrome")]
    public void APickedProgramIsNamedByItsProcess(string folder, string file, string process) =>
        Assert.Equal(process, ProgramName.Of(Path.Combine(folder.Length == 0 ? "" : Path.GetTempPath(), folder, file)));
}
