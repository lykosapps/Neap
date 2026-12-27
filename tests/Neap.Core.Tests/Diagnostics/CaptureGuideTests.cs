using Neap.Core.Diagnostics;

namespace Neap.Core.Tests.Diagnostics;

public class CaptureGuideTests
{
    [Fact]
    public void StepsIncludeSwarmDiffOnlyWhenAsked()
    {
        var without = CaptureGuide.Steps(includeSwarmDiff: false);
        Assert.DoesNotContain(without, step => step.Kind == CaptureStepKind.SwarmDiff);
        Assert.Equal(5, without.Count);

        var with = CaptureGuide.Steps(includeSwarmDiff: true);
        Assert.Equal(6, with.Count);
        Assert.Equal(CaptureStepKind.SwarmDiff, with[^1].Kind);
        Assert.Equal("swarm_diff", with[^1].Id);
    }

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
