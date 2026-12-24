using Neap.Core.Connection;

namespace Neap.Core.Tests;

public class TrayBatteryTests
{
    [Fact]
    public void EveryStyleSurvivesBeingSavedAndRead()
    {
        foreach (var style in Enum.GetValues<TrayIconStyle>())
            Assert.Equal(style, TrayBattery.Parse(TrayBattery.NameOf(style)));
    }

    [Fact]
    public void EveryStyleHasItsOwnName() =>
        Assert.Equal(Enum.GetValues<TrayIconStyle>().Length,
            Enum.GetValues<TrayIconStyle>().Select(TrayBattery.NameOf).Distinct().Count());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tomorrow")]
    public void UnknownOrMissingStyleFallsBackToTheMark(string? saved) =>
        Assert.Equal(TrayIconStyle.Mark, TrayBattery.Parse(saved));

    [Theory]
    [InlineData(0, TrayBattery.MinimumThreshold)]
    [InlineData(10, 10)]
    [InlineData(35, 35)]
    [InlineData(90, 90)]
    [InlineData(100, TrayBattery.MaximumThreshold)]
    public void ThresholdStaysWithinTheOfferedRange(int value, int expected) =>
        Assert.Equal(expected, TrayBattery.ClampThreshold(value));

    [Fact]
    public void MarkStyleAlwaysShowsTheMark()
    {
        var look = TrayBattery.Look(TrayIconStyle.Mark, onlyBelow: false, 20, new BatteryReading(50, Charging: false));
        Assert.Equal(new TrayIconLook(TrayIconStyle.Mark), look);
    }

    [Theory]
    [InlineData(TrayIconStyle.Icon)]
    [InlineData(TrayIconStyle.Percentage)]
    public void WithoutAReadingTheIconFallsBackToTheMark(TrayIconStyle style)
    {
        var look = TrayBattery.Look(style, onlyBelow: false, 20, reading: null);
        Assert.Equal(new TrayIconLook(TrayIconStyle.Mark), look);
    }

    [Theory]
    [InlineData(TrayIconStyle.Icon)]
    [InlineData(TrayIconStyle.Percentage)]
    public void SettlingReadingFallsBackToTheMark(TrayIconStyle style)
    {
        var look = TrayBattery.Look(style, onlyBelow: false, 20, new BatteryReading(42, Charging: false, Settling: true));
        Assert.Equal(new TrayIconLook(TrayIconStyle.Mark), look);
    }

    [Theory]
    [InlineData(TrayIconStyle.Icon)]
    [InlineData(TrayIconStyle.Percentage)]
    public void AboveThresholdShowsTheMarkWhenThresholdIsOn(TrayIconStyle style)
    {
        var look = TrayBattery.Look(style, onlyBelow: true, threshold: 30, new BatteryReading(31, Charging: false));
        Assert.Equal(new TrayIconLook(TrayIconStyle.Mark), look);
    }

    [Theory]
    [InlineData(TrayIconStyle.Icon, 30)]
    [InlineData(TrayIconStyle.Icon, 15)]
    [InlineData(TrayIconStyle.Percentage, 30)]
    [InlineData(TrayIconStyle.Percentage, 10)]
    public void AtOrBelowThresholdShowsTheBattery(TrayIconStyle style, int percent)
    {
        var look = TrayBattery.Look(style, onlyBelow: true, threshold: 30, new BatteryReading(percent, Charging: false));
        Assert.Equal(style, look.Style);
        Assert.Equal(percent, look.Percent);
    }

    [Fact]
    public void WithThresholdOffAnyChargeShowsTheBattery()
    {
        var look = TrayBattery.Look(TrayIconStyle.Percentage, onlyBelow: false, threshold: 20, new BatteryReading(95, Charging: false));
        Assert.Equal(new TrayIconLook(TrayIconStyle.Percentage, 95, Charging: false, Tone.Neutral), look);
    }

    [Theory]
    [InlineData(100, false, Tone.Neutral)]
    [InlineData(21, false, Tone.Neutral)]
    [InlineData(20, false, Tone.Caution)]
    [InlineData(11, false, Tone.Caution)]
    [InlineData(10, false, Tone.Critical)]
    [InlineData(0, false, Tone.Critical)]
    [InlineData(5, true, Tone.Good)]
    [InlineData(80, true, Tone.Good)]
    public void ToneFollowsChargeAndChargingState(int percent, bool charging, Tone expected)
    {
        var look = TrayBattery.Look(TrayIconStyle.Icon, onlyBelow: false, threshold: 20, new BatteryReading(percent, charging));
        Assert.Equal(expected, look.Tone);
        Assert.Equal(charging, look.Charging);
    }

    [Fact]
    public void ChargingAboveThresholdStillRespectsTheThreshold()
    {
        var look = TrayBattery.Look(TrayIconStyle.Icon, onlyBelow: true, threshold: 25, new BatteryReading(60, Charging: true));
        Assert.Equal(new TrayIconLook(TrayIconStyle.Mark), look);
    }
}
