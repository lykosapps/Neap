using System.Diagnostics;
using System.Text;
using Neap.Core.Pretend;

namespace Neap.Core.Tests;

public class HeadsetClientTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(200);

    [Fact]
    public void ReadsACategoryAndStopsAtItsReply()
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(transport: headset.Open());

        var values = client.ReadCategory("GSI", Window);

        Assert.Equal("76", values["240"].GetString());
        Assert.Equal(PretendHeadset.HeadsetName, values["220"].GetString());
        Assert.Equal("SGSI", Encoding.ASCII.GetString(Assert.Single(headset.Sent)[23..]));
    }

    [Fact]
    public void OtherCategoriesArrivingFirstAreNotMistakenForTheReply()
    {
        var headset = new PretendHeadset();
        headset.Push("{\"UP\":\"3DT\",\"KVP\":{\"510\":\"40\"}}");
        using var client = new HeadsetClient(transport: headset.Open());

        var values = client.ReadCategory("SAF", Window);

        Assert.Contains("750", values.Keys);
        Assert.DoesNotContain("510", values.Keys);
    }

    [Fact]
    public void ANotificationArrivingDuringAReadIsKeptForTheNext()
    {
        var headset = new PretendHeadset();
        headset.Push("{\"UP\":\"3DT\",\"KVP\":{\"510\":\"40\"}}");
        using var client = new HeadsetClient(transport: headset.Open());

        client.ReadCategory("SAF", Window);

        var kept = Assert.Single(client.ReadOnce());
        Assert.Equal("3DT", kept.Category);
        Assert.Equal("40", kept.Values["510"].GetString());
    }

    [Fact]
    public void ASilentDeviceLeavesNothingToReport()
    {
        using var client = new HeadsetClient(transport: new PretendHeadset { On = false }.Open());

        Assert.Empty(client.ReadCategory("GSI", Window));
        Assert.Null(client.Unanswered);
    }

    [Fact]
    public void ASilentDeviceIsAskedNoFasterThanWindowsAsks()
    {
        var told = new List<Exception>();

        HeadsetClient.Behind(_ => false, out _, devices: new PretendHeadset { On = false },
            failed: (_, ex) => told.Add(ex), window: TimeSpan.FromMilliseconds(300));

        int reads = int.Parse(System.Text.RegularExpressions.Regex.Match(Assert.Single(told).Message, @"(\d+) reads").Groups[1].Value,
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(reads, 1, 300 / HeadsetClient.ReadInterval.Milliseconds + 1);
    }

    [Fact]
    public void ADeviceThatOpensAndSaysNothingIsToldWithWhatWasTried()
    {
        var told = new List<Exception>();

        var client = HeadsetClient.Behind(_ => false, out _, devices: new PretendHeadset { On = false },
            failed: (_, ex) => told.Add(ex), window: TimeSpan.FromMilliseconds(100));

        Assert.Null(client);
        var silent = Assert.IsType<TimeoutException>(Assert.Single(told));
        Assert.Matches(@"gave no answer: \d+ reads of \d+ bytes with nothing in them, to a request of \d+ bytes", silent.Message);
    }

    [Fact]
    public void SomethingOtherThanTheReplyIsReportedRatherThanTakenForSilence()
    {
        var headset = new PretendHeadset { On = false };
        headset.Push("{\"UP\":\"3DT\",\"KVP\":{\"510\":\"40\"}}");
        using var client = new HeadsetClient(transport: headset.Open());

        Assert.Empty(client.ReadCategory("GSI", Window));
        string heard = Encoding.Latin1.GetString(Convert.FromHexString(client.Unanswered!));
        Assert.Contains("\"UP\":\"3DT\"", heard, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnsweredReadReportsNothing()
    {
        var headset = new PretendHeadset();
        headset.Push("{\"UP\":\"3DT\",\"KVP\":{\"510\":\"40\"}}");
        using var client = new HeadsetClient(transport: headset.Open());

        Assert.NotEmpty(client.ReadCategory("GSI", Window));
        Assert.Null(client.Unanswered);
    }

    [Fact]
    public void AReplySpanningSeveralReportsArrivesWhole()
    {
        using var client = new HeadsetClient(transport: new PretendHeadset().Open());

        var values = client.ReadCategory("CG1", Window);

        Assert.Equal(10, values["1700"].GetProperty("bands").GetArrayLength());
    }

    [Fact]
    public void AReadOnlyClientSendsNothing()
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: false, transport: headset.Open());

        Assert.Throws<WritesDisabledException>(() => client.Set(0x750, 1));
        Assert.Empty(headset.Sent);
    }

    [Fact]
    public void AWriteSendsTheSetting()
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: true, transport: headset.Open());

        client.Set(0x760, 55);

        Assert.Equal(new PretendWrite(0x760, "55"), Assert.Single(headset.Writes));
    }

    [Theory]
    [InlineData(0x999)]  // not in the registry
    [InlineData(0x240)]  // battery: reported, not set
    [InlineData(0x400)]  // a transmitter slot's base address
    [InlineData(0x420)]
    [InlineData(0x423)]  // inside a slot, but not a brightness
    public void AWriteThatIsNotConfirmedIsRefused(int key)
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: true, transport: headset.Open());

        Assert.Throws<ArgumentException>(() => client.Set(key, 1));
        Assert.Empty(headset.Sent);
    }

    [Theory]
    [InlineData(0x760, 101)]  // past its range
    [InlineData(0x750, 2)]    // a toggle
    [InlineData(0xA20, 0)]    // not one of the dial's options
    public void AValueOutsideTheSettingIsRefused(int key, int value)
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: true, transport: headset.Open());

        Assert.Throws<ArgumentException>(() => client.Set(key, value));
        Assert.Empty(headset.Sent);
    }

    [Fact]
    public void AWriteCheckedAsAnotherSettingIsSentWithinThatSettingsRange()
    {
        var headset = new PretendHeadset(atlas: true);
        using var client = new HeadsetClient(allowWrites: true, transport: headset.Open());

        client.Set(0x630, 65, checkedAs: 0x620);

        Assert.Equal(new PretendWrite(0x630, "65"), Assert.Single(headset.Writes));
    }

    [Theory]
    [InlineData(0x430, 50)]  // the Atlas Air's transmitter light, inside the second slot's block
    [InlineData(0x800, 1)]   // the Atlas Air's Superhuman Hearing
    [InlineData(0xC00, 10)]  // the Atlas Air's voice prompt volume
    public void AStealthProIINeverGetsTheAtlasAirsOwnKeys(int key, int value)
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: true, transport: headset.Open());
        var told = new List<WriteAttempt>();
        client.Wrote += told.Add;

        Assert.Throws<ArgumentException>(() => client.Set(key, value));
        Assert.Empty(headset.Sent);
        Assert.NotNull(Assert.Single(told).Refused);
    }

    [Theory]
    [InlineData(0x400, 1, 0x620)]   // a slot's base address, whatever it is checked as
    [InlineData(0x630, 101, 0x620)] // past the range it is checked against
    public void AWriteCheckedAsAnotherSettingIsStillRefusedWhereNotConfirmed(int key, int value, int checkedAs)
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: true, transport: headset.Open());

        Assert.Throws<ArgumentException>(() => client.Set(key, value, checkedAs));
        Assert.Empty(headset.Sent);
    }

    [Fact]
    public void EachWriteIsToldWithWhetherItWasSent()
    {
        using var client = new HeadsetClient(allowWrites: true, transport: new PretendHeadset().Open());
        var told = new List<WriteAttempt>();
        client.Wrote += told.Add;

        client.Set(0x760, 55);
        Assert.Throws<ArgumentException>(() => client.Set(0x760, 101));

        Assert.Equal(new WriteAttempt(0x760, "55", null), told[0]);
        Assert.Equal((0x760, "101"), (told[1].Key, told[1].Value));
        Assert.False(string.IsNullOrEmpty(told[1].Refused));
    }

    [Fact]
    public void AWriteFromAReadOnlyClientIsToldAsRefused()
    {
        using var client = new HeadsetClient(allowWrites: false, transport: new PretendHeadset().Open());
        var told = new List<WriteAttempt>();
        client.Wrote += told.Add;

        Assert.Throws<WritesDisabledException>(() => client.Set(0x750, 1));

        Assert.Contains("read-only", Assert.Single(told).Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void EachTransmitterSlotsLightingCanBeSet()
    {
        var headset = new PretendHeadset();
        using var client = new HeadsetClient(allowWrites: true, transport: headset.Open());

        client.Set(0x422, 60);
        client.Set(0x461, 20);

        Assert.Equal([new PretendWrite(0x422, "60"), new PretendWrite(0x461, "20")], headset.Writes);
    }

    /// <summary>A read straight after a write waits out the pause, and no longer than that.</summary>
    /// <remarks>
    /// The clock starts before the write, so time spent inside it counts towards the pause and the
    /// lower bound holds however slow the machine is; the one millisecond allows for the sleep
    /// rounding down to whole milliseconds. The upper bound is loose enough for a busy machine.
    /// </remarks>
    [Fact]
    public void AReadRightAfterAWriteWaitsBeforeItIsSent()
    {
        using var client = new HeadsetClient(allowWrites: true, transport: new PretendHeadset().Open());

        var clock = Stopwatch.StartNew();
        client.Set(0x760, 55);
        client.ReadCategory("GSI", Window);

        Assert.InRange(clock.Elapsed,
            HeadsetClient.AfterWrite - TimeSpan.FromMilliseconds(1),
            HeadsetClient.AfterWrite + TimeSpan.FromMilliseconds(250));
    }

    [Fact]
    public void DrainDiscardsWhatIsWaiting()
    {
        var headset = new PretendHeadset();
        headset.Push("{\"UP\":\"GSI\",\"KVP\":{\"240\":\"88\"}}");
        using var client = new HeadsetClient(transport: headset.Open());

        Assert.Equal(1, client.Drain());
        Assert.Empty(client.ReadOnce());
    }

    [Fact]
    public void AReadOfEveryCategoryNamesTheOnesThatGaveNoAnswer()
    {
        using var client = new HeadsetClient(transport: new PretendHeadset().Open());
        var unanswered = new List<(string Category, string? Heard, string? Unparsed)>();

        var values = client.ReadAll(Window, ["GSI", "NG"], unanswered);

        Assert.Contains("240", values.Keys);
        Assert.Equal([("NG", (string?)null, (string?)null)], unanswered);
    }

    [Fact]
    public void AReportHandedBackAgainWhileARequestWaitsIsTakenOnce()
    {
        using var client = new HeadsetClient(transport: new Repeating("{\"UP\":\"BT\",\"KVP\":{\"310\":\"-56\"}}"));

        Assert.Null(client.ReadInputs(TimeSpan.FromMilliseconds(500)));

        var kept = Assert.Single(client.ReadOnce());
        Assert.Equal("-56", kept.Values["310"].GetString());
    }

    [Fact]
    public void AReplyWhoseFirstPartIsHandedBackAgainIsStillRead()
    {
        var transmitter = new Scripted();
        transmitter.Answer(Fragments(LongReply, repeatFirst: 5));
        transmitter.Answer(Fragments("{\"OR\":\"GSI\",\"KVP\":{\"240\":\"72\"}}"));
        using var client = new HeadsetClient(transport: transmitter);

        Assert.Equal("50", client.ReadCategory("Prm", Slow)["c00"].GetString());
        Assert.Equal("72", client.ReadCategory("GSI", Slow)["240"].GetString());
    }

    [Fact]
    public void BackToBackRelayedExchangesDoNotReplayOrReadTailBytes()
    {
        var sidetone = RelayedDspReply(0x03020000, -96f, "{\"OR\":\"Swm\",\"KVP\":{\"500\":\"0\",\"510");
        var band = RelayedDspReply(Core.Presets.BandWrites.Id(0, Core.Presets.BandParameter.Frequency, toSoundNow: false), 31.5f, "0\"}}");
        var transmitter = new Scripted();
        transmitter.Answer([sidetone]);
        transmitter.Answer([sidetone, band]);
        using var client = new HeadsetClient(transport: transmitter);
        var undecoded = new List<string>();
        client.Undecoded += undecoded.Add;

        Assert.Equal(-96f, client.ReadSidetone(Slow));
        Assert.Equal(31.5, client.ReadBand(0, Core.Presets.BandParameter.Frequency, Slow));
        Assert.Empty(undecoded);
    }

    private static byte[] RelayedDspReply(uint parameter, float value, string staleTail)
    {
        var report = new byte[62];
        report[0] = Core.Hid.HidControl.InReportId;
        report[1] = 14;
        report[2] = 0x80;
        report[3] = Core.Protocol.Frames.RaceStart;
        report[4] = Core.Protocol.Frames.RaceReply;
        report[5] = 10;
        report[6] = 0;
        report[7] = 0x0A;
        report[8] = 0x00;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(report.AsSpan(9), parameter);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(report.AsSpan(13), BitConverter.SingleToUInt32Bits(value));
        Encoding.ASCII.GetBytes(staleTail).CopyTo(report, 17);
        return report;
    }

    [Fact]
    public void AReplyThatDoesNotDecodeIsToldApartFromSilence()
    {
        const string broken = "{\"OR\":\"GSI\",\"KVP\":{\"240\":72x}}";
        var transmitter = new Scripted();
        // A report after it is read with it still in the buffer, so it is found twice.
        transmitter.Answer([.. Fragments(broken), .. Fragments("{\"UP\":")]);
        using var client = new HeadsetClient(transport: transmitter);
        var told = new List<string>();
        client.Undecoded += told.Add;

        Assert.Empty(client.ReadCategory("GSI", Window));
        Assert.Equal(broken, client.Unparsed);
        Assert.Equal([broken], told);
    }

    [Fact]
    public void AnAnsweredReadLeavesNothingUnparsed()
    {
        var transmitter = new Scripted();
        transmitter.Answer(Fragments("{\"OR\":\"GSI\",\"KVP\":{\"240\":72x}}"));
        transmitter.Answer(Fragments("{\"OR\":\"GSI\",\"KVP\":{\"240\":\"72\"}}"));
        using var client = new HeadsetClient(transport: transmitter);

        client.ReadCategory("GSI", Window);
        Assert.NotEmpty(client.ReadCategory("GSI", Slow));
        Assert.Null(client.Unparsed);
    }

    [Fact]
    public void AReplyCutShortDoesNotStopTheNextOneBeingRead()
    {
        var transmitter = new Scripted();
        transmitter.Answer([Fragments(LongReply)[0]]);
        transmitter.Answer(Fragments("{\"OR\":\"GSI\",\"KVP\":{\"240\":\"72\"}}"));
        using var client = new HeadsetClient(transport: transmitter);

        Assert.Empty(client.ReadCategory("Prm", Window));
        Assert.Equal("72", client.ReadCategory("GSI", Slow)["240"].GetString());
    }

    [Fact]
    public void ABlock2ReplyIsReassembledAcrossFollowUpRequests()
    {
        const string inf = "{\"OR\":\"Inf\",\"KVP\":{\"100\":\"10F5\",\"110\":\"2264\",\"120\":\"000000000000\",\"130\":\"6.163.1646.0\",\"140\":\"10F5\",\"150\":\"2262\",\"160\":\"000000000000\",\"170\":\"6.163.1646.0\",\"180\":\"10F5\",\"190\":\"2262\",\"1a0\":\"\",\"1b0\":\"\"}}";
        var bytes = Encoding.ASCII.GetBytes(inf);
        Assert.Equal(200, bytes.Length);
        var block0 = Block2Frame(bytes[..128], number: 0, more: true, szx: 3, totalSize: bytes.Length);
        var block1 = Block2Frame(bytes[128..], number: 1, more: false, szx: 3);

        var transmitter = new Scripted();
        transmitter.Answer(Fragments(block0, repeatFirst: 2));
        transmitter.Answer(Fragments(block1));
        using var client = new HeadsetClient(transport: transmitter);

        var values = client.ReadCategory("Inf", Slow);

        Assert.Equal(12, values.Count);
        Assert.Equal("10F5", values["180"].GetString());
        Assert.Equal("2262", values["190"].GetString());
        Assert.Equal(2, transmitter.Sent.Count);
        Assert.Equal(Core.Protocol.Frames.BuildBlock("Inf", 1, 3, counter: 2), transmitter.Sent[1]);
    }

    [Fact]
    public void ANotificationBetweenBlock2FragmentsIsKept()
    {
        const string inf = "{\"OR\":\"Inf\",\"KVP\":{\"100\":\"10F5\",\"110\":\"2264\",\"120\":\"000000000000\",\"130\":\"6.163.1646.0\",\"140\":\"10F5\",\"150\":\"2262\",\"160\":\"000000000000\",\"170\":\"6.163.1646.0\",\"180\":\"10F5\",\"190\":\"2262\",\"1a0\":\"\",\"1b0\":\"\"}}";
        var bytes = Encoding.ASCII.GetBytes(inf);
        var block0 = Block2Frame(bytes[..128], number: 0, more: true, szx: 3, totalSize: bytes.Length);
        var block1 = Block2Frame(bytes[128..], number: 1, more: false, szx: 3);
        var notify = Encoding.ASCII.GetBytes("{\"UP\":\"BT\",\"KVP\":{\"310\":\"-42\"}}");

        var transmitter = new Scripted();
        transmitter.Answer(Fragments(block0));
        transmitter.Answer(Fragments([.. notify, .. block1]));
        using var client = new HeadsetClient(transport: transmitter);

        var values = client.ReadCategory("Inf", Slow);
        var kept = Assert.Single(client.ReadOnce());

        Assert.Equal("2262", values["190"].GetString());
        Assert.Equal("BT", kept.Category);
        Assert.Equal("-42", kept.Values["310"].GetString());
    }

    [Fact]
    public void ReadLinkStateReturnsLinkedAndKeepsQueuedNotification()
    {
        var notify = Fragments("{\"UP\":\"BT\",\"KVP\":{\"310\":\"-42\"}}");
        byte[] reply = [Core.Hid.HidControl.InReportId, 7, 0, 0x05, 0x5B, 3, 0, 0x31, 0x99, 1];
        var padded = new byte[64];
        reply.CopyTo(padded, 0);

        var transmitter = new Scripted();
        transmitter.Answer([.. notify, padded]);
        using var client = new HeadsetClient(transport: transmitter);

        var (answer, hex) = client.ReadLinkState(Slow);
        var kept = Assert.Single(client.ReadOnce());

        Assert.Equal(Core.Hid.LinkAnswer.Linked, answer);
        Assert.Equal(Convert.ToHexString(reply), hex);
        Assert.Equal(Core.Hid.LinkInquiry.Frame, transmitter.Sent[0]);
        Assert.Equal("BT", kept.Category);
        Assert.Equal("-42", kept.Values["310"].GetString());
    }

    [Fact]
    public void ReadLinkStateReturnsNotLinkedOnZeroPayload()
    {
        byte[] reply = [Core.Hid.HidControl.InReportId, 7, 0, 0x05, 0x5B, 3, 0, 0x31, 0x99, 0];
        var padded = new byte[64];
        reply.CopyTo(padded, 0);

        var transmitter = new Scripted();
        transmitter.Answer([padded]);
        using var client = new HeadsetClient(transport: transmitter);

        var (answer, hex) = client.ReadLinkState(Slow);

        Assert.Equal(Core.Hid.LinkAnswer.NotLinked, answer);
        Assert.Equal("070700055B03003199", hex);
    }

    [Fact]
    public void ReadLinkStateReturnsUnreadableWithHexOnUnexpectedPayload()
    {
        byte[] reply = [Core.Hid.HidControl.InReportId, 7, 0, 0x05, 0x5B, 3, 0, 0x31, 0x99, 2];
        var padded = new byte[64];
        reply.CopyTo(padded, 0);

        var transmitter = new Scripted();
        transmitter.Answer([padded]);
        using var client = new HeadsetClient(transport: transmitter);

        var (answer, hex) = client.ReadLinkState(Slow);

        Assert.Equal(Core.Hid.LinkAnswer.Unreadable, answer);
        Assert.Equal(Convert.ToHexString(reply), hex);
    }

    [Fact]
    public void ReadLinkStateReturnsNoneOnTimeout()
    {
        var transmitter = new Scripted();
        transmitter.Answer([]);
        using var client = new HeadsetClient(transport: transmitter);

        var (answer, hex) = client.ReadLinkState(Window);

        Assert.Equal(Core.Hid.LinkAnswer.None, answer);
        Assert.Equal("", hex);
    }

    [Fact]
    public void ATimedOutBlock2FollowUpReportsWhatWasHeard()
    {
        var block0 = Block2Frame(Encoding.ASCII.GetBytes("{\"OR\":\"Inf\",\"KVP\":{\"100\":\"10F5\","), number: 0, more: true, szx: 3, totalSize: 200);
        var transmitter = new Scripted();
        transmitter.Answer(Fragments(block0));
        transmitter.Answer([]);
        transmitter.Answer(Fragments(Encoding.ASCII.GetBytes("{\"OR\":\"GSI\",\"KVP\":{\"240\":\"72\"}}")));
        using var client = new HeadsetClient(transport: transmitter);

        Assert.Empty(client.ReadCategory("Inf", Window));
        Assert.NotNull(client.Unanswered);
        Assert.Equal("72", client.ReadCategory("GSI", Slow)["240"].GetString());
    }

    [Fact]
    public void ABlock2ReplyThatDoesNotDecodeIsReportedAsUnparsed()
    {
        const string broken = "{\"OR\":\"Inf\",\"KVP\":{\"100\":10x}}";
        var bytes = Encoding.ASCII.GetBytes(broken);
        var block0 = Block2Frame(bytes[..16], number: 0, more: true, szx: 0, totalSize: bytes.Length);
        var block1 = Block2Frame(bytes[16..], number: 1, more: false, szx: 0);
        var transmitter = new Scripted();
        transmitter.Answer(Fragments(block0));
        transmitter.Answer(Fragments(block1));
        using var client = new HeadsetClient(transport: transmitter);
        var told = new List<string>();
        client.Undecoded += told.Add;

        Assert.Empty(client.ReadCategory("Inf", Window));
        Assert.Equal(broken, client.Unparsed);
        Assert.Equal([broken], told);
    }

    /// <summary>Long enough for the reads of a few repeated reports however coarse the machine's sleeps.</summary>
    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(1000);

    /// <summary>A reply that takes three reports, as the Atlas Air's Prm reply does.</summary>
    private const string LongReply =
        "{\"OR\":\"Prm\",\"KVP\":{\"c00\":\"50\",\"c10\":\"1\",\"c20\":\"2\",\"c30\":\"3\",\"c40\":\"4\",\"c50\":\"5\",\"c60\":\"6\",\"c70\":\"7\",\"c80\":\"8\"}}";

    private static byte[] Block2Frame(byte[] payload, int number, bool more, int szx, int? totalSize = null)
    {
        var pdu = new List<byte> { 0x68, 0x45, 0xFB, 0x00, 0x0B, 0, 0, 0, 0, 0, 0, 0 };
        if (totalSize is not null) pdu.AddRange(Convert.FromHexString("410121026232312101"));
        pdu.Add(totalSize is not null ? (byte)0x91 : (byte)0xD1);
        if (totalSize is null) pdu.Add(0x0A); // delta 13 + 10 = option 23 (Block2)
        pdu.Add((byte)((number << 4) | (more ? 0x08 : 0) | szx));
        if (totalSize is int size)
        {
            pdu.Add(0x51);
            pdu.Add((byte)size);
        }
        pdu.Add(0xFF);
        pdu.AddRange(payload);

        int inner = 2 + pdu.Count;
        var frame = new List<byte>
        {
            Core.Protocol.Frames.RaceStart,
            Core.Protocol.Frames.RaceReply,
            (byte)(inner & 0xFF),
            (byte)((inner >> 8) & 0xFF),
            0x02,
            0x99,
        };
        frame.AddRange(pdu);
        return frame.ToArray();
    }

    /// <summary>A reply split into reports of at most 59 bytes, the first one given <paramref name="repeatFirst"/> more times, as an Atlas Air's transmitter hands back its last report while the next is on its way.</summary>
    private static List<byte[]> Fragments(string json, int repeatFirst = 0) =>
        Fragments(Encoding.ASCII.GetBytes(json), repeatFirst);

    private static List<byte[]> Fragments(byte[] bytes, int repeatFirst = 0)
    {
        var reports = new List<byte[]>();
        for (int at = 0; at < bytes.Length; at += 59)
        {
            var payload = bytes.AsSpan(at, Math.Min(59, bytes.Length - at));
            var report = new byte[62];
            report[0] = Core.Hid.HidControl.InReportId;
            report[1] = (byte)payload.Length;
            payload.CopyTo(report.AsSpan(3));
            reports.Add(report);
        }
        reports.InsertRange(1, Enumerable.Repeat(reports[0], repeatFirst));
        return reports;
    }

    /// <summary>A transmitter that answers each request in turn with the reports given for it, then empty reports.</summary>
    private sealed class Scripted : Core.Hid.IHidTransport
    {
        private readonly Queue<List<byte[]>> _answers = new();
        private readonly Queue<byte[]> _waiting = new();

        public List<byte[]> Sent { get; } = [];

        public ushort ProductId => 0x225E;

        public string Name => "";

        public void Answer(List<byte[]> reports) => _answers.Enqueue(reports);

        public string Describe() => "scripted";

        public void SendOutput(ReadOnlySpan<byte> report)
        {
            Sent.Add(report.ToArray());
            _waiting.Clear();
            if (_answers.TryDequeue(out var reports))
                foreach (var each in reports) _waiting.Enqueue((byte[])each.Clone());
        }

        public byte[] GetInput(byte reportId = Core.Hid.HidControl.InReportId) =>
            _waiting.TryDequeue(out var report) ? report : new byte[62];

        public void Dispose() { }
    }

    /// <summary>A transmitter that answers the reads after a request with the same notification, five times, as an Atlas Air's did while a request waited.</summary>
    /// <remarks>Few enough to be read within the wait however coarse the machine's sleeps: about 15 ms each on some Windows machines.</remarks>
    private sealed class Repeating(string json) : Core.Hid.IHidTransport
    {
        private readonly byte[] _report = Report(Encoding.ASCII.GetBytes(json));
        private int _left;

        public ushort ProductId => 0x225E;

        public string Name => "";

        public string Describe() => "repeating";

        public void SendOutput(ReadOnlySpan<byte> report) => _left = 5;

        public byte[] GetInput(byte reportId = Core.Hid.HidControl.InReportId) =>
            _left-- > 0 ? (byte[])_report.Clone() : new byte[_report.Length];

        public void Dispose() { }

        private static byte[] Report(byte[] payload)
        {
            var report = new byte[64];
            report[0] = Core.Hid.HidControl.InReportId;
            report[1] = (byte)payload.Length;
            payload.CopyTo(report, 3);
            return report;
        }
    }
}
