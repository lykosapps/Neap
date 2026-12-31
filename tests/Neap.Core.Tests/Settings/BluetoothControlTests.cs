using System.Text;
using Neap.Core.Firmware;
using Neap.Core.Pretend;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Core.Tests.Settings;

public sealed class BluetoothControlTests
{
    [Fact]
    public void OnlyStealthProIIHasBluetoothControl() =>
        Assert.Equal(["Stealth Pro II"],
            HeadsetModels.All.Where(m => m.HasBluetoothControl).Select(m => m.Name));

    [Theory]
    [InlineData(0x00, LiveBluetoothState.Off)]
    [InlineData(0x01, LiveBluetoothState.On)]
    [InlineData(0x02, LiveBluetoothState.Pairing)]
    [InlineData(0x03, LiveBluetoothState.Connected)]
    [InlineData(0x18, LiveBluetoothState.Connected)]
    [InlineData(0x7F, LiveBluetoothState.Unknown)]
    public void ParseStateMapsKnownAndUnknownBytes(byte raw, LiveBluetoothState expected) =>
        Assert.Equal(expected, BluetoothControl.ParseState(raw));

    [Fact]
    public void StateReadFrameUses1680AtMasterRamAddressWithRelayFlag()
    {
        var relayed = BluetoothControl.StateReadFrame(relayThroughBase: true);
        var wired = BluetoothControl.StateReadFrame(relayThroughBase: false);

        // 0x1423ebf0 little-endian: f0 eb 23 14
        Assert.Equal(new byte[] { 0x06, 0x0C, 0x80, 0x05, 0x5A, 0x08, 0x00, 0x80, 0x16, 0x00, 0x00, 0xF0, 0xEB, 0x23, 0x14 }, relayed);
        Assert.Equal(0x00, wired[2]);
        Assert.Equal(relayed[3..], wired[3..]);
    }

    [Fact]
    public void PartnerCheckFrameUsesStandard055AHeaderAndRelayFlag()
    {
        var relayed = BluetoothControl.PartnerCheckFrame(relayThroughBase: true);
        var wired = BluetoothControl.PartnerCheckFrame(relayThroughBase: false);

        Assert.Equal(new byte[] { 0x06, 0x06, 0x80, 0x05, 0x5A, 0x02, 0x00, 0x00, 0x0D }, relayed);
        Assert.Equal(new byte[] { 0x06, 0x06, 0x00, 0x05, 0x5A, 0x02, 0x00, 0x00, 0x0D }, wired);
    }

    [Theory]
    [InlineData(BluetoothCommand.Off, "AT+BTCMIT=BT_STANDBY")]
    [InlineData(BluetoothCommand.On, "AT+BTCMIT=BT_ACTIVE")]
    [InlineData(BluetoothCommand.StartPairing, "AT+BTCMIT=DSC")]
    [InlineData(BluetoothCommand.StopPairing, "AT+BTCMIT=EXIT-DSC")]
    public void CommandFrameWrapsAllowlistedAtciWithoutCrLfIn0D01(BluetoothCommand command, string expectedAt)
    {
        var frame = BluetoothControl.CommandFrame(command, relayThroughBase: true);
        var ascii = Encoding.ASCII.GetBytes(expectedAt);

        Assert.Equal(Frames.OutReportId, frame[0]);
        Assert.Equal(0x80, frame[2] & 0x80);
        Assert.Equal(Frames.RaceStart, frame[3]);
        Assert.Equal(Frames.RaceCommand, frame[4]);
        Assert.Equal(0x01, frame[7]);
        Assert.Equal(0x0D, frame[8]);
        // 2-byte partner prefix 00 00
        Assert.Equal(0x00, frame[9]);
        Assert.Equal(0x00, frame[10]);
        // Inner RACE 0x0F92 frame
        Assert.Equal(Frames.RaceStart, frame[11]);
        Assert.Equal(Frames.RaceCommand, frame[12]);
        Assert.Equal(2 + ascii.Length, frame[13] | (frame[14] << 8));
        Assert.Equal(0x92, frame[15]);
        Assert.Equal(0x0F, frame[16]);
        Assert.Equal(ascii, frame[17..]);
        Assert.DoesNotContain((byte)'\r', frame[17..]);
        Assert.DoesNotContain((byte)'\n', frame[17..]);
        Assert.True(frame.Length <= Frames.ReportLength);
    }

    [Fact]
    public void RepliesParseReachableStatusAndLiveState()
    {
        static byte[] WrapInReport(byte[] raceReply)
        {
            var report = new byte[Frames.ReportLength];
            report[0] = Frames.InReportId;
            report[1] = (byte)raceReply.Length;
            report[2] = 0x80;
            raceReply.CopyTo(report, 3);
            return report;
        }

        Assert.True(BluetoothControl.PartnerReachableInReply(WrapInReport(BluetoothControl.PartnerCheckReply())));
        Assert.False(BluetoothControl.PartnerReachableInReply(WrapInReport(BluetoothControl.PartnerCheckReply(status: 0x01, destination: 0x00))));
        Assert.Null(BluetoothControl.PartnerReachableInReply(WrapInReport(BluetoothControl.CommandReply(0x00))));

        Assert.Equal((byte)0x00, BluetoothControl.CommandStatusInReply(WrapInReport(BluetoothControl.CommandReply(0x00))));
        Assert.Equal((byte)0x01, BluetoothControl.CommandStatusInReply(WrapInReport(BluetoothControl.CommandReply(0x01))));
        Assert.Null(BluetoothControl.CommandStatusInReply(WrapInReport(BluetoothControl.PartnerCheckReply())));

        var stateReply = BluetoothControl.StateInReply(WrapInReport(FlashRead.Reply(BluetoothControl.StateAddress, [0x18, 0, 0, 0])));
        Assert.Equal((LiveBluetoothState.Connected, (byte)0x18), stateReply);
    }

    [Fact]
    public void DecideRevealsPairingOnlyWhenBluetoothIsOnAndShowsConnectedPairingStatus()
    {
        var off = BluetoothControl.Decide(HeadsetModels.StealthProII, LiveBluetoothState.Off, true, false, 2, false, false, false);
        Assert.Equal(BluetoothDisplayStatus.Off, off.Status);
        Assert.True(off.ShowControls);
        Assert.False(off.IsBluetoothOn);
        Assert.False(off.ShowPairingButton);
        Assert.False(off.IsPairingActive);

        var connected = BluetoothControl.Decide(HeadsetModels.StealthProII, LiveBluetoothState.Connected, true, true, 3, false, false, false);
        Assert.Equal(BluetoothDisplayStatus.ConnectedPairing, connected.Status);
        Assert.True(connected.ShowControls);
        Assert.True(connected.IsBluetoothOn);
        Assert.True(connected.ShowPairingButton);
        Assert.True(connected.IsPairingActive);

        var atlas = BluetoothControl.Decide(HeadsetModels.AtlasAir, null, false, false, 0, false, false, false);
        Assert.Equal(BluetoothDisplayStatus.InUse, atlas.Status);
        Assert.False(atlas.ShowControls);
        Assert.False(atlas.ShowPairingButton);
    }

    [Fact]
    public void ShouldClearPairingStopsOnConnectionExitOffOrTimeout()
    {
        Assert.True(BluetoothControl.ShouldClearPairing(LiveBluetoothState.Pairing, LiveBluetoothState.Connected, TimeSpan.FromSeconds(5)));
        Assert.True(BluetoothControl.ShouldClearPairing(LiveBluetoothState.Pairing, LiveBluetoothState.On, TimeSpan.FromSeconds(5)));
        Assert.True(BluetoothControl.ShouldClearPairing(LiveBluetoothState.Connected, LiveBluetoothState.Off, TimeSpan.FromSeconds(5)));
        Assert.False(BluetoothControl.ShouldClearPairing(LiveBluetoothState.Connected, LiveBluetoothState.Connected, TimeSpan.FromSeconds(30)));
        Assert.True(BluetoothControl.ShouldClearPairing(LiveBluetoothState.Connected, LiveBluetoothState.Connected, BluetoothControl.PairingTimeout));
    }

    [Fact]
    public void PretendHeadsetHandlesReadPartnerCheckAndRepeatableOffOnAndPairing()
    {
        var pretend = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: true, pretend.Open());
        var writes = new List<WriteAttempt>();
        client.Wrote += writes.Add;

        Assert.True(client.CheckBluetoothPartner());
        Assert.Equal((LiveBluetoothState.Connected, (byte)0x03), client.ReadBluetoothState());

        // Start & stop pairing while connected keeps state 0x03
        Assert.Equal((byte)0x00, client.SendBluetoothCommand(BluetoothCommand.StartPairing));
        Assert.True(pretend.BluetoothDiscoverable);
        Assert.Equal((LiveBluetoothState.Connected, (byte)0x03), client.ReadBluetoothState());

        Assert.Equal((byte)0x00, client.SendBluetoothCommand(BluetoothCommand.StopPairing));
        Assert.False(pretend.BluetoothDiscoverable);
        Assert.Equal((LiveBluetoothState.Connected, (byte)0x03), client.ReadBluetoothState());

        // Repeated off -> on cycles
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal((byte)0x00, client.SendBluetoothCommand(BluetoothCommand.Off));
            Assert.Equal((LiveBluetoothState.Off, (byte)0x00), client.ReadBluetoothState());
            Assert.Equal((byte)0x00, client.SendBluetoothCommand(BluetoothCommand.On));
            Assert.Equal((LiveBluetoothState.On, (byte)0x01), client.ReadBluetoothState());
        }

        // Start & stop pairing while On/idle transitions 0x01 -> 0x02 -> 0x01
        Assert.Equal((byte)0x00, client.SendBluetoothCommand(BluetoothCommand.StartPairing));
        Assert.Equal((LiveBluetoothState.Pairing, (byte)0x02), client.ReadBluetoothState());
        Assert.Equal((byte)0x00, client.SendBluetoothCommand(BluetoothCommand.StopPairing));
        Assert.Equal((LiveBluetoothState.On, (byte)0x01), client.ReadBluetoothState());

        Assert.Empty(pretend.Refusals);
        Assert.All(writes, w => Assert.Null(w.Refused));
    }

    [Fact]
    public void SendBluetoothCommandRefusesReadOnlyClientAndUnsupportedModel()
    {
        var pretend = new PretendHeadset();
        using var readOnly = new HeadsetClient(allowWrites: false, pretend.Open());
        var writes = new List<WriteAttempt>();
        readOnly.Wrote += writes.Add;

        Assert.Throws<WritesDisabledException>(() => readOnly.SendBluetoothCommand(BluetoothCommand.Off));
        Assert.Single(writes);
        Assert.NotNull(writes[0].Refused);

        var atlas = new PretendHeadset(atlas: true);
        using var atlasClient = new HeadsetClient(allowWrites: true, atlas.Open());
        Assert.Throws<InvalidOperationException>(() => atlasClient.SendBluetoothCommand(BluetoothCommand.Off));
    }

    [Fact]
    public void PretendHeadsetRefusesNonAllowlistedAtCommandInPartnerRelay()
    {
        var pretend = new PretendHeadset();
        using var transport = pretend.Open();
        var ascii = Encoding.ASCII.GetBytes("AT+APPKEYACTION=0016");
        var inner = new byte[6 + ascii.Length];
        inner[0] = Frames.RaceStart;
        inner[1] = Frames.RaceCommand;
        inner[2] = (byte)(2 + ascii.Length);
        inner[4] = 0x92;
        inner[5] = 0x0F;
        ascii.CopyTo(inner, 6);
        var payload = new byte[2 + inner.Length];
        inner.CopyTo(payload, 2);

        transport.SendOutput(Frames.Command(BluetoothControl.PartnerRelayCommandId, payload, relayThroughBase: true));

        Assert.Single(pretend.Refusals);
    }
}
