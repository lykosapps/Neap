using System.Text;
using Neap.Core.Protocol;

namespace Neap.Core.Tests.Protocol;

public class CoapBlockTests
{
    private static readonly byte[] InfHeaderOptions = Convert.FromHexString(
        "4101" + "2102" + "623231" + "2101" + "910B" + "51C8");

    private static byte[] BlockFrame(byte code, byte[] options, byte[] payload, byte header = 0x68, byte[]? token = null)
    {
        token ??= [0x0B, 0, 0, 0, 0, 0, 0, 0];
        var pdu = new List<byte> { header, code, 0xFB, 0x00 };
        pdu.AddRange(token);
        pdu.AddRange(options);
        if (payload.Length > 0)
        {
            pdu.Add(0xFF);
            pdu.AddRange(payload);
        }

        int inner = 2 + pdu.Count;
        var frame = new List<byte>
        {
            Frames.RaceStart,
            Frames.RaceReply,
            (byte)(inner & 0xFF),
            (byte)((inner >> 8) & 0xFF),
            0x02,
            0x99,
        };
        frame.AddRange(pdu);
        return frame.ToArray();
    }

    [Fact]
    public void ParsesCapturedStealth700InfBlock0Frame()
    {
        var payload = Enumerable.Range(0, 128).Select(i => (byte)('0' + (i % 10))).ToArray();
        var frame = BlockFrame(0x45, InfHeaderOptions, payload);

        // Matches the captured inner length 0x009C (156 bytes).
        Assert.Equal(0x9C, frame[2] | (frame[3] << 8));
        Assert.True(CoapBlock.TryTake(frame, out var block, out int start, out int end));
        Assert.Equal(0, block.Number);
        Assert.True(block.More);
        Assert.Equal(3, block.Szx);
        Assert.Equal(payload, block.Payload.ToArray());
        Assert.Equal(0, start);
        Assert.Equal(frame.Length, end);
    }

    [Fact]
    public void ParsesFinalBlockAndSkipsLeadingNoise()
    {
        var prefix = Encoding.ASCII.GetBytes("leftover");
        var payload = Encoding.ASCII.GetBytes("\"1b0\":\"\"}");
        var block1 = BlockFrame(0x45, [0xD1, 0x0A, 0x13], payload);
        var buffer = prefix.Concat(block1).ToArray();

        Assert.True(CoapBlock.TryTake(buffer, out var block, out int start, out int end));
        Assert.Equal(1, block.Number);
        Assert.False(block.More);
        Assert.Equal(3, block.Szx);
        Assert.Equal(payload, block.Payload.ToArray());
        Assert.Equal(prefix.Length, start);
        Assert.Equal(buffer.Length, end);
    }

    [Fact]
    public void IgnoresIncompleteFrame()
    {
        var payload = new byte[128];
        var frame = BlockFrame(0x45, InfHeaderOptions, payload);

        Assert.False(CoapBlock.TryTake(frame.AsSpan(..^1), out _, out _, out _));
    }

    [Fact]
    public void IgnoresNonBlock2ContentReply()
    {
        var frame = BlockFrame(0x45, Convert.FromHexString("410121026232312101"), Encoding.ASCII.GetBytes("{}"));

        Assert.False(CoapBlock.TryTake(frame, out _, out _, out _));
    }

    [Fact]
    public void IgnoresNonContentResponse()
    {
        var frame = BlockFrame(0x84, [0xD1, 0x0A, 0x0B], Encoding.ASCII.GetBytes("Not Found"));

        Assert.False(CoapBlock.TryTake(frame, out _, out _, out _));
    }

    [Fact]
    public void IgnoresMalformedOptionHeader()
    {
        // Reserved nibble 0xF inside option delta.
        var frame = BlockFrame(0x45, [0xF0], Encoding.ASCII.GetBytes("{}"));

        Assert.False(CoapBlock.TryTake(frame, out _, out _, out _));
    }
}
