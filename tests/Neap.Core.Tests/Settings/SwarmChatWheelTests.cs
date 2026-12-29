using Neap.Core.Settings;

namespace Neap.Core.Tests.Settings;

public class SwarmChatWheelTests
{
    [Theory]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, null)]
    [InlineData(1, 1, 0)]
    [InlineData(1, 0, null)]
    [InlineData(null, 1, 0)]
    [InlineData(null, 0, null)]
    [InlineData(2, null, null)]
    public void DesiredFlagTracksDialFunctionOnlyWhenCurrentFlagIsKnown(int? dial, int? current, int? expected)
    {
        Assert.Equal(expected, SwarmChatWheel.DesiredFlag(HeadsetModels.Stealth700Gen3, dial, current));
        Assert.Equal(expected, SwarmChatWheel.DesiredFlag(HeadsetModels.Stealth600Gen3, dial, current));
    }

    [Theory]
    [InlineData("Stealth Pro II")]
    [InlineData("Atlas Air")]
    [InlineData(null)]
    public void DesiredFlagLeavesUnsupportedModelsAlone(string? modelName)
    {
        var model = modelName is null ? null : HeadsetModels.All.Single(m => m.Name == modelName);
        Assert.Null(SwarmChatWheel.DesiredFlag(model, 2, 0));
        Assert.Null(SwarmChatWheel.DesiredFlag(model, 1, 1));
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(null, true, true)]
    [InlineData(1, false, true)]
    [InlineData(0, false, false)]
    [InlineData(null, false, false)]
    public void ShouldClearOnReleaseMatchesRaisedOrLiveFlag(int? current, bool raisedByApp, bool expected)
    {
        Assert.Equal(expected, SwarmChatWheel.ShouldClearOnRelease(HeadsetModels.Stealth700Gen3, current, raisedByApp));
        Assert.Equal(expected, SwarmChatWheel.ShouldClearOnRelease(HeadsetModels.Stealth600Gen3, current, raisedByApp));
    }

    [Fact]
    public void ShouldClearOnReleaseIsFalseForUnsupportedModels()
    {
        Assert.False(SwarmChatWheel.ShouldClearOnRelease(HeadsetModels.StealthProII, 1, raisedByApp: true));
        Assert.False(SwarmChatWheel.ShouldClearOnRelease(HeadsetModels.AtlasAir, 1, raisedByApp: true));
        Assert.False(SwarmChatWheel.ShouldClearOnRelease(null, 1, raisedByApp: true));
    }

    [Theory]
    [InlineData(0, 1, 0, 1)]
    [InlineData(0, 1, null, 1)]
    [InlineData(0, 1, 1, 0)]
    [InlineData(1, 0, 1, 0)]
    [InlineData(1, 0, 0, null)]
    [InlineData(1, 0, null, null)]
    [InlineData(null, 1, 0, null)]
    [InlineData(1, 1, 0, null)]
    [InlineData(0, 0, 1, null)]
    [InlineData(0, 2, 0, null)]
    public void ForwardHearingTogglesOnRiseAndOnlyClearsOnFall(int? previous, int incoming, int? current, int? expected)
    {
        Assert.Equal(expected, SwarmChatWheel.ForwardHearing(
            HeadsetModels.Stealth700Gen3, authoritative: false, swarmActive: 1, previous, incoming, current));
        Assert.Equal(expected, SwarmChatWheel.ForwardHearing(
            HeadsetModels.Stealth600Gen3, authoritative: false, swarmActive: 1, previous, incoming, current));
    }

    [Fact]
    public void ForwardHearingIgnoresAuthoritativeReadsInactiveFlagAndUnsupportedModels()
    {
        Assert.Null(SwarmChatWheel.ForwardHearing(
            HeadsetModels.Stealth700Gen3, authoritative: true, swarmActive: 1, 0, 1, 0));
        Assert.Null(SwarmChatWheel.ForwardHearing(
            HeadsetModels.Stealth700Gen3, authoritative: false, swarmActive: 0, 0, 1, 0));
        Assert.Null(SwarmChatWheel.ForwardHearing(
            HeadsetModels.Stealth700Gen3, authoritative: false, swarmActive: null, 0, 1, 0));
        Assert.Null(SwarmChatWheel.ForwardHearing(
            HeadsetModels.AtlasAir, authoritative: false, swarmActive: 1, 0, 1, 0));
        Assert.Null(SwarmChatWheel.ForwardHearing(
            HeadsetModels.StealthProII, authoritative: false, swarmActive: 1, 0, 1, 0));
        Assert.Null(SwarmChatWheel.ForwardHearing(
            null, authoritative: false, swarmActive: 1, 0, 1, 0));
    }
}
