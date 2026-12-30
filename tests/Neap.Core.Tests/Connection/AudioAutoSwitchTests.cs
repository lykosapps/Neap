using Neap.Core.Audio;
using Neap.Core.Connection;

namespace Neap.Core.Tests.Connection;

public class AudioAutoSwitchTests
{
    private static readonly HeadsetStatus Quiet = new(Link.Quiet, Route.ChargingDock, "Charging Dock", "", Product: "229B");
    private static readonly HeadsetStatus Connecting = new(Link.Connecting, Route.Unknown, "", "");
    private static readonly HeadsetStatus ConnectedDock = new(Link.Connected, Route.ChargingDock, "Charging Dock", "", Product: "229B");
    private static readonly HeadsetStatus ConnectedDongle = new(Link.Connected, Route.UsbTransmitter, "USB Transmitter", "", Product: "229D");
    private static readonly HeadsetStatus ConnectedNoSound = new(Link.Connected, Route.ChargingDock, "Charging Dock", "", Product: "229B", NoSound: true);
    private static readonly HeadsetStatus Silent = new(Link.Silent, Route.ChargingDock, "Charging Dock", "", Product: "229B");
    private static readonly HeadsetStatus Absent = new(Link.Absent, Route.Unknown, "", "");

    private static readonly AudioDevice DockOut = new("dock-out", "Headset (Dock)", "229B");
    private static readonly AudioDevice DongleOut = new("dongle-out", "Headset (Dongle)", "229D");
    private static readonly AudioDevice CableOut = new("cable-out", "Headset (USB)", "229E");
    private static readonly AudioDevice Speakers = new("speakers", "Speakers", "");
    private static readonly AudioDevice Monitor = new("monitor", "Monitor HDMI", "");

    private static readonly AudioDevice DockIn = new("dock-in", "Headset Mic (Dock)", "229B");
    private static readonly AudioDevice DongleIn = new("dongle-in", "Headset Mic (Dongle)", "229D");
    private static readonly AudioDevice DeskMic = new("desk-mic", "Desk Mic", "");

    private static readonly Routed OnDockOut = new(DockOut.Name, DockOut.Product, DockOut.Id);
    private static readonly Routed OnDongleOut = new(DongleOut.Name, DongleOut.Product, DongleOut.Id);
    private static readonly Routed OnSpeakers = new(Speakers.Name, "", Speakers.Id);
    private static readonly Routed OnMonitor = new(Monitor.Name, "", Monitor.Id);
    private static readonly Routed OnDockIn = new(DockIn.Name, DockIn.Product, DockIn.Id);
    private static readonly Routed OnDeskMic = new(DeskMic.Name, "", DeskMic.Id);

    private static readonly AudioSwitchOptions OnWithCalls = new(true, SwitchCalls: true, SwitchMicrophone: false, null, null);
    private static readonly AudioSwitchOptions OnWithCallsAndMic = new(true, SwitchCalls: true, SwitchMicrophone: true, null, null);
    private static readonly AudioSwitchOptions OnPlaybackOnly = new(true, SwitchCalls: false, SwitchMicrophone: false, null, null);
    private static readonly AudioSwitchOptions Off = new(false, SwitchCalls: true, SwitchMicrophone: true, null, null);

    [Fact]
    public void StartupSettledStateNeverSwitches()
    {
        var switcher = new AudioAutoSwitch(hasCallsRole: true);

        var decision = switcher.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCallsAndMic);

        Assert.Empty(decision.Commands);
        Assert.Equal(Speakers.Id, decision.Remembered.OutputId);
        Assert.Equal(DeskMic.Id, decision.Remembered.InputId);
    }

    [Fact]
    public void TransientConnectingPreservesPreviousSettledState()
    {
        var switcher = new AudioAutoSwitch(hasCallsRole: true);
        switcher.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCalls);

        var connecting = switcher.OnStatus(Connecting, "", OnDockOut, OnDockOut, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCalls);
        Assert.Empty(connecting.Commands);

        var off = switcher.OnStatus(Quiet, "", OnDockOut, OnDockOut, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCalls);
        Assert.Equal(
            [
                new AudioSwitchCommand(Speakers.Id, Speakers.Name, Output: true, Calls: false),
                new AudioSwitchCommand(Speakers.Id, Speakers.Name, Output: true, Calls: true),
            ],
            off.Commands);
    }

    [Fact]
    public void DisabledModeTracksStateAndRememberedDefaultsWithoutSwitching()
    {
        var switcher = new AudioAutoSwitch(hasCallsRole: true);
        switcher.OnStatus(Quiet, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], Off);

        var connected = switcher.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], Off);

        Assert.Empty(connected.Commands);
        Assert.Equal(Speakers.Id, connected.Remembered.OutputId);
        Assert.Equal(DeskMic.Id, connected.Remembered.InputId);
    }

    [Fact]
    public void ConnectingSwitchesAccordingToCallsMicrophoneAndPlatformRoles()
    {
        var windowsCalls = new AudioAutoSwitch(hasCallsRole: true);
        windowsCalls.OnStatus(Quiet, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic, [], [], OnWithCalls);
        var d1 = windowsCalls.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCalls);
        Assert.Equal(
            [
                new AudioSwitchCommand(DockOut.Id, DockOut.Name, Output: true, Calls: false),
                new AudioSwitchCommand(DockOut.Id, DockOut.Name, Output: true, Calls: true),
            ],
            d1.Commands);

        var windowsAll = new AudioAutoSwitch(hasCallsRole: true);
        windowsAll.OnStatus(Quiet, "", OnDockOut, OnSpeakers, OnDeskMic, OnDeskMic, [], [], OnWithCallsAndMic);
        var d2 = windowsAll.OnStatus(ConnectedDock, "", OnDockOut, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCallsAndMic);
        Assert.Equal(
            [
                new AudioSwitchCommand(DockOut.Id, DockOut.Name, Output: true, Calls: true),
                new AudioSwitchCommand(DockIn.Id, DockIn.Name, Output: false, Calls: false),
                new AudioSwitchCommand(DockIn.Id, DockIn.Name, Output: false, Calls: true),
            ],
            d2.Commands);

        var windowsPlaybackOnly = new AudioAutoSwitch(hasCallsRole: true);
        windowsPlaybackOnly.OnStatus(Quiet, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic, [], [], OnPlaybackOnly);
        var d3 = windowsPlaybackOnly.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnPlaybackOnly);
        Assert.Equal([new AudioSwitchCommand(DockOut.Id, DockOut.Name, Output: true, Calls: false)], d3.Commands);

        var linux = new AudioAutoSwitch(hasCallsRole: false);
        linux.OnStatus(Quiet, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic, [], [], OnWithCallsAndMic);
        var d4 = linux.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCallsAndMic);
        Assert.Equal(
            [
                new AudioSwitchCommand(DockOut.Id, DockOut.Name, Output: true, Calls: false),
                new AudioSwitchCommand(DockIn.Id, DockIn.Name, Output: false, Calls: false),
            ],
            d4.Commands);
    }

    [Fact]
    public void PowerOffReturnsToPreviousOutputAndMicrophoneOrPinnedFallback()
    {
        var previous = new AudioAutoSwitch(hasCallsRole: true);
        previous.OnStatus(Quiet, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic, [], [], OnWithCallsAndMic);
        previous.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCallsAndMic);

        var backPrevious = previous.OnStatus(Quiet, "", OnDockOut, OnDockOut, OnDockIn, OnDockIn,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCallsAndMic);
        Assert.Equal(
            [
                new AudioSwitchCommand(Speakers.Id, Speakers.Name, Output: true, Calls: false),
                new AudioSwitchCommand(Speakers.Id, Speakers.Name, Output: true, Calls: true),
                new AudioSwitchCommand(DeskMic.Id, DeskMic.Name, Output: false, Calls: false),
                new AudioSwitchCommand(DeskMic.Id, DeskMic.Name, Output: false, Calls: true),
            ],
            backPrevious.Commands);

        var pinnedById = new AudioSwitchOptions(true, SwitchCalls: true, SwitchMicrophone: false, Monitor.Id, Monitor.Name);
        var pinned = new AudioAutoSwitch(hasCallsRole: true);
        pinned.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers, Monitor], [DockIn, DeskMic], pinnedById);
        var backPinned = pinned.OnStatus(Quiet, "", OnDockOut, OnDockOut, OnDeskMic, OnDeskMic,
            [DockOut, Speakers, Monitor], [DockIn, DeskMic], pinnedById);
        Assert.Equal(
            [
                new AudioSwitchCommand(Monitor.Id, Monitor.Name, Output: true, Calls: false),
                new AudioSwitchCommand(Monitor.Id, Monitor.Name, Output: true, Calls: true),
            ],
            backPinned.Commands);
        Assert.Null(backPinned.Note);
    }

    [Fact]
    public void PinnedFallbackMatchesByNameWhenIdChangesAndFallsBackToPreviousWhenMissing()
    {
        var byName = new AudioSwitchOptions(true, SwitchCalls: true, SwitchMicrophone: false, "old-monitor-id", Monitor.Name);
        var s1 = new AudioAutoSwitch(hasCallsRole: true);
        s1.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers, Monitor], [], byName);
        var d1 = s1.OnStatus(Quiet, "", OnDockOut, OnDockOut, OnDeskMic, OnDeskMic,
            [DockOut, Speakers, Monitor], [], byName);
        Assert.All(d1.Commands, c => Assert.Equal(Monitor.Id, c.DeviceId));
        Assert.Null(d1.Note);

        var missing = new AudioSwitchOptions(true, SwitchCalls: true, SwitchMicrophone: false, "gone-id", "USB Speakers");
        var s2 = new AudioAutoSwitch(hasCallsRole: true);
        s2.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [], missing);
        var d2 = s2.OnStatus(Quiet, "", OnDockOut, OnDockOut, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [], missing);
        Assert.All(d2.Commands, c => Assert.Equal(Speakers.Id, c.DeviceId));
        Assert.NotNull(d2.Note);
        Assert.Contains("USB Speakers", d2.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void ManualOverrideAndSilentOrAbsentStatesAreRespected()
    {
        var switcher = new AudioAutoSwitch(hasCallsRole: true);
        switcher.OnStatus(ConnectedDock, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCallsAndMic);

        // User already moved output back to monitor before turning off.
        var off = switcher.OnStatus(Quiet, "", OnMonitor, OnDockOut, OnDeskMic, OnDockIn,
            [DockOut, Speakers, Monitor], [DockIn, DeskMic], OnWithCallsAndMic);
        Assert.Equal(
            [
                new AudioSwitchCommand(Speakers.Id, Speakers.Name, Output: true, Calls: true),
                new AudioSwitchCommand(DeskMic.Id, DeskMic.Name, Output: false, Calls: true),
            ],
            off.Commands);

        var staying = new AudioAutoSwitch(hasCallsRole: true);
        staying.OnStatus(ConnectedDock, "", OnDockOut, OnDockOut, OnDockIn, OnDockIn, [], [], OnWithCalls);
        Assert.Empty(staying.OnStatus(Silent, "", OnDockOut, OnDockOut, OnDockIn, OnDockIn,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCalls).Commands);

        var unplugged = new AudioAutoSwitch(hasCallsRole: true);
        unplugged.OnStatus(ConnectedDock, "", OnDockOut, OnDockOut, OnDockIn, OnDockIn, [], [], OnWithCalls);
        Assert.Empty(unplugged.OnStatus(Absent, "", OnDockOut, OnDockOut, OnDockIn, OnDockIn,
            [Speakers], [DeskMic], OnWithCalls).Commands);
    }

    [Fact]
    public void CrossPlayAndCableSwitchMoveOnlyRolesOnOldTransmitter()
    {
        var switcher = new AudioAutoSwitch(hasCallsRole: true);
        switcher.OnStatus(ConnectedDock, "", OnDockOut, OnSpeakers, OnDockIn, OnDeskMic,
            [DockOut, DongleOut, CableOut, Speakers], [DockIn, DongleIn, DeskMic], OnWithCallsAndMic);

        var crossPlay = switcher.OnStatus(ConnectedDongle, "", OnDockOut, OnSpeakers, OnDockIn, OnDeskMic,
            [DockOut, DongleOut, CableOut, Speakers], [DockIn, DongleIn, DeskMic], OnWithCallsAndMic);
        Assert.Equal(
            [
                new AudioSwitchCommand(DongleOut.Id, DongleOut.Name, Output: true, Calls: false),
                new AudioSwitchCommand(DongleIn.Id, DongleIn.Name, Output: false, Calls: false),
            ],
            crossPlay.Commands);

        var cabled = switcher.OnStatus(ConnectedDongle, "229E", OnDongleOut, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, DongleOut, CableOut, Speakers], [DockIn, DongleIn, DeskMic], OnWithCallsAndMic);
        Assert.Equal(
            [new AudioSwitchCommand(CableOut.Id, CableOut.Name, Output: true, Calls: false)],
            cabled.Commands);
    }

    [Fact]
    public void ConnectedWithNoSoundDoesNotSwitch()
    {
        var switcher = new AudioAutoSwitch(hasCallsRole: true);
        switcher.OnStatus(Quiet, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic, [], [], OnWithCalls);

        var decision = switcher.OnStatus(ConnectedNoSound, "", OnSpeakers, OnSpeakers, OnDeskMic, OnDeskMic,
            [DockOut, Speakers], [DockIn, DeskMic], OnWithCalls);

        Assert.Empty(decision.Commands);
        Assert.NotNull(decision.Note);
    }

    [Fact]
    public void FallbackChoicesOrdersOtherOutputsAndKeepsUnavailableSavedDevice()
    {
        var choices = AudioAutoSwitch.FallbackChoices(
            [DockOut, Speakers, Monitor],
            savedId: "gone-id",
            savedName: "USB DAC",
            previousLabel: "Previous output",
            name => $"{name} (not connected)");

        Assert.Equal(
            [
                new FallbackChoice("", "", "Previous output"),
                new FallbackChoice(Monitor.Id, Monitor.Name, Monitor.Name),
                new FallbackChoice(Speakers.Id, Speakers.Name, Speakers.Name),
                new FallbackChoice("gone-id", "USB DAC", "USB DAC (not connected)", Unavailable: true),
            ],
            choices);
    }
}
