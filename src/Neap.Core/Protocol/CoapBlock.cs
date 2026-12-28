namespace Neap.Core.Protocol;

/// <summary>One CoAP Block2 payload chunk extracted from a RACE <c>0x9902</c> reply.</summary>
/// <param name="Number">The zero-based block index.</param>
/// <param name="More">Whether the sender has more blocks to follow (<c>M</c> bit).</param>
/// <param name="Szx">The block size exponent (block size is <c>2^(Szx + 4)</c> bytes, valid range 0–6).</param>
/// <param name="Payload">The raw CoAP payload bytes for this block.</param>
public readonly record struct CoapBlock(int Number, bool More, int Szx, ReadOnlyMemory<byte> Payload)
{
    private const byte ContentCode = 0x45; // CoAP 2.05 Content
    private const byte Block2Option = 23;
    private const byte PayloadMarker = 0xFF;

    /// <summary>Finds and parses the first complete CoAP Block2 <c>2.05 Content</c> reply inside a RACE byte stream.</summary>
    /// <param name="buffer">The inbound byte stream gathered from HID reports.</param>
    /// <param name="block">The decoded Block2 metadata and payload when found.</param>
    /// <param name="start">The inclusive start offset of the RACE frame inside <paramref name="buffer"/>.</param>
    /// <param name="end">The exclusive end offset of the RACE frame inside <paramref name="buffer"/>.</param>
    /// <returns><c>true</c> if a complete Block2 reply was found; otherwise <c>false</c>.</returns>
    /// <remarks>
    /// Only frames that are complete in <paramref name="buffer"/> and carry a valid CoAP Block2
    /// option (option 23) with a payload marker match. Ordinary single-message replies are left
    /// untouched for <see cref="EventParser"/>.
    /// </remarks>
    public static bool TryTake(ReadOnlySpan<byte> buffer, out CoapBlock block, out int start, out int end)
    {
        for (int i = 0; i + 6 <= buffer.Length; i++)
        {
            if (buffer[i] != Frames.RaceStart || buffer[i + 1] != Frames.RaceReply) continue;
            int inner = buffer[i + 2] | (buffer[i + 3] << 8);
            if (inner < 6 || i + 4 + inner > buffer.Length) continue;
            if (buffer[i + 4] != 0x02 || buffer[i + 5] != 0x99) continue;

            var pdu = buffer.Slice(i + 6, inner - 2);
            if (TryParsePdu(pdu, out block))
            {
                start = i;
                end = i + 4 + inner;
                return true;
            }
        }

        block = default;
        start = 0;
        end = 0;
        return false;
    }

    private static bool TryParsePdu(ReadOnlySpan<byte> pdu, out CoapBlock block)
    {
        block = default;
        if (pdu.Length < 4) return false;
        int version = pdu[0] >> 6;
        int tkl = pdu[0] & 0x0F;
        if (version != 1 || tkl > 8 || 4 + tkl > pdu.Length) return false;
        if (pdu[1] != ContentCode) return false;

        int pos = 4 + tkl;
        int optionNumber = 0;
        bool hasBlock2 = false;
        int number = 0;
        bool more = false;
        int szx = 0;

        while (pos < pdu.Length && pdu[pos] != PayloadMarker)
        {
            int header = pdu[pos++];
            int delta = header >> 4;
            int length = header & 0x0F;
            if (!TryReadExtended(pdu, ref pos, ref delta) || !TryReadExtended(pdu, ref pos, ref length))
                return false;
            if (pos + length > pdu.Length) return false;

            optionNumber += delta;
            if (optionNumber == Block2Option)
            {
                if (length > 3) return false;
                uint raw = 0;
                for (int k = 0; k < length; k++)
                    raw = (raw << 8) | pdu[pos + k];
                szx = (int)(raw & 0x07);
                if (szx > 6) return false;
                more = (raw & 0x08) != 0;
                number = (int)(raw >> 4);
                hasBlock2 = true;
            }

            pos += length;
        }

        if (!hasBlock2 || pos >= pdu.Length || pdu[pos] != PayloadMarker) return false;

        block = new CoapBlock(number, more, szx, pdu[(pos + 1)..].ToArray());
        return true;
    }

    private static bool TryReadExtended(ReadOnlySpan<byte> pdu, ref int pos, ref int nibble)
    {
        if (nibble < 13) return true;
        if (nibble == 15) return false;
        if (nibble == 13)
        {
            if (pos >= pdu.Length) return false;
            nibble = 13 + pdu[pos++];
            return true;
        }

        if (pos + 2 > pdu.Length) return false;
        nibble = 269 + ((pdu[pos] << 8) | pdu[pos + 1]);
        pos += 2;
        return true;
    }
}
