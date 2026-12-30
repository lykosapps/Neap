using Neap.Core.Audio;
using Neap.Core.Connection;
using Neap.Core.Pretend;

namespace Neap.Core.Tests.Pretend;

public class PretendWindowsTests
{
    private static readonly HeadsetStatus Connected = new(
        Link.Connected, Route.ChargingDock, "Charging Dock", "", Product: "229B");

    [Fact]
    public void EveryRolePointsAtTheDockTheHeadsetIsOn()
    {
        var verdict = RoutingCheck.Judge(Connected,
            PretendWindows.Default(output: true), PretendWindows.Default(output: true),
            PretendWindows.Default(output: false), PretendWindows.Default(output: false),
            PretendWindows.Cable(), PretendWindows.Belonging);

        Assert.Empty(verdict!.Wrong);
        Assert.False(verdict.Cabled);
    }

    [Fact]
    public void OnlyTheDockHasDevices()
    {
        Assert.Equal([PretendWindows.OutputName], PretendWindows.Belonging("229B", output: true));
        Assert.Empty(PretendWindows.Belonging("229D", output: true));
    }

    [Fact]
    public void VolumeAndMuteAreKeptPerDevice()
    {
        var windows = new PretendWindows();

        windows.SetPercent(12, Flow.Output);
        windows.SetMuted(true, Flow.Input);

        Assert.Equal((12, false), (windows.Describe(Flow.Output).Percent, windows.Describe(Flow.Output).Muted));
        Assert.True(windows.Describe(Flow.Input).Muted);
        Assert.NotEqual(12, windows.Describe(Flow.Input).Percent);
    }

    [Fact]
    public void AnOfferedFormatIsAppliedAndAnotherIsRefused()
    {
        var windows = new PretendWindows();

        windows.ApplyFormat(24, 96000, Flow.Output);

        Assert.Equal(new AudioFormat(24, 96000, 2), windows.Formats(Flow.Output).Current);
        Assert.Throws<Core.Audio.FormatException>(() => windows.ApplyFormat(24, 96000, Flow.Input));
    }

    [Fact]
    public void TheMixRecordsWhatItAppliesOnlyWhileRunning()
    {
        var windows = new PretendWindows();
        var mix = windows.CreateMix(["PretendChat"]);

        mix.SetMix(70);
        Assert.Null(windows.Mix);

        mix.Start();
        mix.SetMix(130);
        Assert.Equal(100, windows.Mix);
        Assert.Equal((1, 2), (mix.Status.ChatSessions, mix.Status.GameSessions));

        mix.Dispose();
        Assert.Null(windows.Mix);
    }

    [Fact]
    public void TheSurveyShowsTheDockAndItsPrograms()
    {
        var windows = new PretendWindows();
        windows.SetPercent(30, Flow.Output);

        var survey = windows.Survey();

        Assert.All(survey.Defaults, d => Assert.Equal("229B", d.Product));
        var output = Assert.Single(survey.Devices, d => d.Output);
        Assert.Equal((PretendWindows.OutputName, 30), (output.Name, output.Percent));
        Assert.Equal(PretendWindows.Sessions.Select(s => s.Process), output.Apps.Select(a => a.Name));
    }

    [Fact]
    public void ListDevicesIncludesHeadsetAndOtherDevices()
    {
        var outputs = PretendWindows.ListDevices(output: true);
        var inputs = PretendWindows.ListDevices(output: false);

        Assert.Contains(outputs, d => d.Id == PretendWindows.DockOutputId && d.IsHeadset);
        Assert.Contains(outputs, d => d.Id == PretendWindows.SpeakersId && !d.IsHeadset);
        Assert.Contains(outputs, d => d.Id == PretendWindows.MonitorId && !d.IsHeadset);
        Assert.Contains(inputs, d => d.Id == PretendWindows.DockInputId && d.IsHeadset);
        Assert.Contains(inputs, d => d.Id == PretendWindows.DeskMicId && !d.IsHeadset);
    }

    [Fact]
    public void SetDefaultUpdatesOnlyTheRequestedRoleAndRejectsUnknownIds()
    {
        var windows = new PretendWindows();

        Assert.True(windows.SetDefault(PretendWindows.SpeakersId, output: true, calls: false));
        Assert.Equal(PretendWindows.SpeakersId, windows.CurrentDefault(output: true, calls: false).Id);
        Assert.Equal(PretendWindows.DockOutputId, windows.CurrentDefault(output: true, calls: true).Id);
        Assert.False(windows.SetDefault("missing", output: true, calls: false));

        Assert.True(windows.SetDefault(PretendWindows.DeskMicId, output: false, calls: true));
        Assert.Equal(PretendWindows.DeskMicId, windows.CurrentDefault(output: false, calls: true).Id);
        Assert.Equal(PretendWindows.DockInputId, windows.CurrentDefault(output: false, calls: false).Id);
    }
}
