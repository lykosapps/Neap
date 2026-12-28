using Neap.Core.Firmware;
using Neap.Core.Settings;

namespace Neap.Core.Tests.Settings;

public class ModeButtonTests
{
    [Fact]
    public void TheCycleIsOfferedStraightAfterNoiseCancellationOnOff() =>
        Assert.Equal(
            [new ModeChoice(0, false), new ModeChoice(0, true), new ModeChoice(1, false), new ModeChoice(2, false)],
            ModeButton.Choices);

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, true, false)]
    public void TheCycleShowsOnlyWhileTheHeadsetTogglesNoiseCancellation(int function, bool cycling, bool shown) =>
        Assert.Equal(new ModeChoice(function, shown), ModeButton.Shown(function, cycling, headsetCycles: false));

    [Fact]
    public void NothingIsShownUntilTheHeadsetReports() => Assert.Null(ModeButton.Shown(null, true, headsetCycles: false));

    [Fact]
    public void EditedFirmwareOffersNoCycleOfTheApps() =>
        Assert.Equal(
            [new ModeChoice(0, false), new ModeChoice(1, false), new ModeChoice(2, false)],
            ModeButton.Choices.Where(choice => ModeButton.Offered(choice, headsetCycles: true)));

    [Fact]
    public void StockFirmwareOffersEveryChoice() =>
        Assert.All(ModeButton.Choices, choice => Assert.True(ModeButton.Offered(choice, headsetCycles: false)));

    [Fact]
    public void EditedFirmwareShowsNoiseCancellationEvenWithTheAppsCycleSaved() =>
        Assert.Equal(new ModeChoice(0, false), ModeButton.Shown(0, cycling: true, headsetCycles: true));

    [Theory]
    [InlineData(true, true, EditStatus.NotInstalled, true)]
    [InlineData(true, true, EditStatus.Unknown, true)]
    [InlineData(true, false, EditStatus.Installed, true)]
    [InlineData(true, false, EditStatus.NotInstalled, false)]
    [InlineData(true, false, EditStatus.Unknown, false)]
    [InlineData(false, true, EditStatus.Installed, false)]
    public void TheFirmwaresCycleShowsWhereItsPageIsAskedForOrItIsOnTheHeadset(bool offered, bool pageShown, EditStatus edit, bool shown) =>
        Assert.Equal(shown, ModeButton.ShowsFirmwareCycle(offered, pageShown, edit));

    [Fact]
    public void Stealth600Gen3OffersNextPresetAndNoiseGateWithoutNoiseCycle()
    {
        var model = HeadsetModels.Stealth600Gen3;

        Assert.Equal([new ModeChoice(0, false), new ModeChoice(1, false)], ModeButton.ChoicesOf(model));
        Assert.Equal(ModeAction.NextPreset, ModeButton.ActionOf(model, 0));
        Assert.Equal(ModeAction.NoiseGate, ModeButton.ActionOf(model, 1));
        Assert.Null(ModeButton.ActionOf(model, 2));
    }

    [Fact]
    public void Stealth600Gen3NeverShowsAppNoiseCycleEvenWhenCyclingIsSaved() =>
        Assert.Equal(
            new ModeChoice(0, false),
            ModeButton.Shown(HeadsetModels.Stealth600Gen3, 0, cycling: true, headsetCycles: false));

    [Fact]
    public void Stealth700Gen3OffersNextPresetNoiseGateAndChatBoostWithoutNoiseCycle()
    {
        var model = HeadsetModels.Stealth700Gen3;

        Assert.Equal(
            [new ModeChoice(0, false), new ModeChoice(1, false), new ModeChoice(2, false)],
            ModeButton.ChoicesOf(model));
        Assert.Equal(ModeAction.NextPreset, ModeButton.ActionOf(model, 0));
        Assert.Equal(ModeAction.NoiseGate, ModeButton.ActionOf(model, 1));
        Assert.Equal(ModeAction.ChatBoost, ModeButton.ActionOf(model, 2));
        Assert.Equal(
            new ModeChoice(2, false),
            ModeButton.Shown(model, 2, cycling: true, headsetCycles: false));
    }
}
