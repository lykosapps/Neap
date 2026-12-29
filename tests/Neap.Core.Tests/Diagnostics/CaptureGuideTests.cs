using Neap.Core.Connection;
using Neap.Core.Diagnostics;

namespace Neap.Core.Tests.Diagnostics;

public class CaptureGuideTests
{
    [Fact]
    public void StepsIncludePowerCycleAndSwarmDiffOnlyWhenAsked()
    {
        var without = CaptureGuide.Steps(includeSwarmDiff: false);
        Assert.DoesNotContain(without, step => step.Kind == CaptureStepKind.SwarmDiff);
        Assert.Equal(6, without.Count);
        Assert.Equal("power_cycle", without[^1].Id);
        Assert.Equal(CaptureStepKind.PowerCycle, without[^1].Kind);

        var with = CaptureGuide.Steps(includeSwarmDiff: true);
        Assert.Equal(7, with.Count);
        Assert.Equal("power_cycle", with[^2].Id);
        Assert.Equal(CaptureStepKind.PowerCycle, with[^2].Kind);
        Assert.Equal(CaptureStepKind.SwarmDiff, with[^1].Kind);
        Assert.Equal("swarm_diff", with[^1].Id);
    }

    [Fact]
    public void PowerCycleTracksDisconnectAndReconnectFromConnectedState()
    {
        var phase = CaptureGuide.StartPowerCycle(Link.Connected);
        Assert.Equal(PowerCyclePhase.WaitingForOff, phase);

        phase = CaptureGuide.AdvancePowerCycle(phase, Link.Connected);
        Assert.Equal(PowerCyclePhase.WaitingForOff, phase);

        phase = CaptureGuide.AdvancePowerCycle(phase, Link.Quiet);
        Assert.Equal(PowerCyclePhase.Disconnected, phase);

        phase = CaptureGuide.AdvancePowerCycle(phase, Link.Connecting);
        Assert.Equal(PowerCyclePhase.Disconnected, phase);

        phase = CaptureGuide.AdvancePowerCycle(phase, Link.Quiet);
        Assert.Equal(PowerCyclePhase.Disconnected, phase);

        phase = CaptureGuide.AdvancePowerCycle(phase, Link.Connected);
        Assert.Equal(PowerCyclePhase.Reconnected, phase);

        phase = CaptureGuide.AdvancePowerCycle(phase, Link.Quiet);
        Assert.Equal(PowerCyclePhase.Reconnected, phase);
    }

    [Fact]
    public void PowerCycleStartsDisconnectedWhenHeadsetIsNotConnected()
    {
        var phase = CaptureGuide.StartPowerCycle(Link.Quiet);
        Assert.Equal(PowerCyclePhase.Disconnected, phase);

        Assert.Equal(PowerCyclePhase.Reconnected, CaptureGuide.AdvancePowerCycle(phase, Link.Connected));
    }

    [Theory]
    [InlineData("310", true)]
    [InlineData("320", true)]
    [InlineData("330", true)]
    [InlineData("360", true)]
    [InlineData("2a0", false)]
    [InlineData("800", false)]
    public void IsNoiseFiltersVolatileSignalKeysOnly(string key, bool noise) =>
        Assert.Equal(noise, CaptureGuide.IsNoise(key));

    [Fact]
    public void DiffFindsChangedAddedAndRemovedKeysAndIgnoresSignalNoise()
    {
        var before = new Dictionary<string, string>
        {
            ["800"] = "0",
            ["240"] = "85",
            ["320"] = "200",
            ["330"] = "195",
            ["c00"] = "10",
            ["700"] = "1",
        };
        var after = new Dictionary<string, string>
        {
            ["800"] = "1",
            ["240"] = "85",
            ["320"] = "212",
            ["330"] = "180",
            ["810"] = "2",
            ["c00"] = "10",
        };

        var diffs = CaptureGuide.Diff(before, after);

        Assert.Equal(
            [
                new ValueDiff("700", "1", null),
                new ValueDiff("800", "0", "1"),
                new ValueDiff("810", null, "2"),
            ],
            diffs);
    }
}
