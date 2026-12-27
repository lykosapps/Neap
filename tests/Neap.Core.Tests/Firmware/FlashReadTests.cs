using Neap.Core.Firmware;
using Neap.Core.Pretend;

namespace Neap.Core.Tests.Firmware;

public class FlashReadTests
{
    private static readonly FirmwareEdit Cycle = FirmwareEdit.NoiseCycle;
    private static readonly FlashChange Call = Cycle.Changes[1];
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(200);

    [Fact]
    public void AReadThroughTheDockMatchesSp2ToolsFrame() =>
        // SP2Tools' dock_read.py, read of 0x08232094 relayed by the dock.
        Assert.Equal(Convert.FromHexString("060C80055A08008016000094202308"), FlashRead.ReadFrame(0x08232094, relayThroughBase: true)[..15]);

    [Fact]
    public void ATransmitterReadMatchesSp2ToolsFrame() =>
        // SP2Tools' dock_read.py, direct RACE 0x0201 read of 0x08203FE4 on the dock.
        Assert.Equal(Convert.FromHexString("060C00055A0800010201E43F200804"), FlashRead.TransmitterReadFrame(0x08203FE4)[..15]);

    [Fact]
    public void ATransmitterReplyGivesTheBytesInFlashOrder()
    {
        var report = Input(FlashRead.TransmitterReply(0x08203FE4, [0x02, 0x01, 0xC0, 0x00]), relay: false);
        Assert.Equal(0x00C00102u, FlashRead.TransmitterWordInReply(report, 0x08203FE4));
        Assert.Null(FlashRead.TransmitterWordInReply(report, 0x08203FE0));
    }

    [Fact]
    public void ThePretendTransmittersFlashReadsFactoryAndFollowsWritesEvenWhenHeadsetIsOff()
    {
        var headset = new PretendHeadset();
        var txEdit = FirmwareEdit.TransmitterLightOffWhenDisconnected;
        using var client = new HeadsetClient(transport: headset.Open());

        Assert.Equal(txEdit.Changes[0].Factory, client.ReadFlash(txEdit.Changes[0].Address, txEdit.Changes[0].Factory.Count, Wait, EditTarget.Transmitter));

        headset.Flash.Write(0x08203000, FirmwareEdit.Compose(0x08203000, headset.Flash.Read(0x08203000),
            new HashSet<FirmwareEdit> { txEdit }, headset.Flash.FactorySections)!);
        headset.On = false;

        Assert.Equal(txEdit.Changes[0].Active, client.ReadFlash(txEdit.Changes[0].Address, txEdit.Changes[0].Factory.Count, Wait, EditTarget.Transmitter));
        Assert.Equal(txEdit.Changes[1].Active, client.ReadFlash(txEdit.Changes[1].Address, txEdit.Changes[1].Factory.Count, Wait, EditTarget.Transmitter));
    }

    [Fact]
    public void ATransmitterReadOnAWiredHeadsetReturnsNull()
    {
        var headset = new PretendHeadset(wired: true);
        using var client = new HeadsetClient(transport: headset.Open());

        Assert.Null(client.ReadFlash(0x08203FE4, 6, Wait, EditTarget.Transmitter));
    }

    [Fact]
    public void TheReplyGivesTheBytesInFlashOrder()
    {
        var report = Input(FlashRead.Reply(0x08232094, [0x16, 0xF1, 0xB4, 0xFF]));
        Assert.Equal(0xFFB4F116u, FlashRead.WordInReply(report, 0x08232094));
    }

    [Fact]
    public void AReplyForAnotherAddressIsNotTheOne() =>
        Assert.Null(FlashRead.WordInReply(Input(FlashRead.Reply(0x08232090, [1, 2, 3, 4])), 0x08232094));

    [Fact]
    public void AFailedReadIsNotTakenForBytes()
    {
        var reply = FlashRead.Reply(0x08232094, [1, 2, 3, 4]);
        reply[6] = 1;
        Assert.Null(FlashRead.WordInReply(Input(reply), 0x08232094));
    }

    [Fact]
    public void TheReadsCoverARunThatStartsPartWayIntoAWord() =>
        Assert.Equal([0x082F9B94], FlashRead.Words(0x082F9B94, 1));

    [Fact]
    public void ARunOfManyWordsIsReadWordByWord() =>
        Assert.Equal(27, FlashRead.Words(0x08349000, 108).Count());

    [Fact]
    public void ThePretendHeadsetsFlashReadsFactoryUntilAnEditIsWritten()
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(transport: headset.Open());

        Assert.Equal(Call.Factory, client.ReadFlash(Call.Address, Call.Factory.Count, Wait));

        var flash = headset.Flash;
        flash.Write(0x08232000, FirmwareEdit.Compose(0x08232000, flash.Read(0x08232000), new HashSet<FirmwareEdit> { Cycle }, flash.FactorySections)!);
        Assert.Equal(Call.Active, client.ReadFlash(Call.Address, Call.Factory.Count, Wait));
    }

    [Fact]
    public void ARunNotOnAWordBoundaryIsCutFromTheWordsRead()
    {
        var headset = new PretendHeadset();
        headset.Flash.Write(0x082F9000, FirmwareEdit.Compose(0x082F9000, headset.Flash.Read(0x082F9000),
            new HashSet<FirmwareEdit> { FirmwareEdit.LightOffWhenDisconnected }, headset.Flash.FactorySections)!);
        using var client = new HeadsetClient(transport: headset.Open());

        Assert.Equal([0x00], client.ReadFlash(0x082F9B94, 1, Wait));
    }

    [Fact]
    public void ThePretendFactorySectionsPassTheirOwnFactoryCheck()
    {
        var flash = new PretendFlash();
        Assert.All(FirmwareEdit.FactorySections.Keys, sector =>
            Assert.Equal(flash.Read(sector), FirmwareEdit.Compose(sector, flash.Read(sector), new HashSet<FirmwareEdit>(), flash.FactorySections)));
    }

    [Fact]
    public void ThePretendSectionOfNewCodeIsEmptyFlashAsOnAHeadset() =>
        Assert.Equal(FirmwareEdit.FactorySections[0x08349000], new PretendFlash().FactorySections[0x08349000]);

    [Fact]
    public void TheStatusFollowsWhatThePretendFlashHolds()
    {
        var headset = new PretendHeadset();
        headset.Flash.Write(0x08349000, FirmwareEdit.Compose(0x08349000, headset.Flash.Read(0x08349000),
            new HashSet<FirmwareEdit> { Cycle }, headset.Flash.FactorySections)!);
        using var client = new HeadsetClient(transport: headset.Open());
        var flash = Cycle.Changes.ToDictionary(change => change.Address, change => client.ReadFlash(change.Address, change.Factory.Count, Wait)!);

        Assert.Equal(EditStatus.NotInstalled, Cycle.StatusIn(Cycle.FirmwareBuild, flash));
    }

    private static byte[] Input(byte[] message, bool relay = true)
    {
        var report = new byte[62];
        report[0] = 0x07;
        report[1] = (byte)message.Length;
        report[2] = relay ? (byte)0x80 : (byte)0x00;
        message.CopyTo(report, 3);
        return report;
    }
}
