using System.Globalization;
using System.Text;

namespace Neap.Core.Protocol;

public class ProtocolException : Exception
{
    public ProtocolException(string message) : base(message) { }
}

/// <summary>
/// Builds outbound frames and unwraps inbound reports.
/// </summary>
/// <remarks>
/// <para>
/// Turtle Beach layer a text protocol over Airoha's RACE transport. Every
/// frame seen so far looks like this:
/// </para>
/// <code>
///   06              HID output report id
///   LL LL           total length, little-endian, from the next byte
///   05              RACE start
///   5A              command
///   ll ll           inner length, little-endian, from the next byte
///   02 99           RACE command id 0x9902 (Turtle Beach vendor command)
///   48              constant
///   01 / 03         01 = verb with no argument, 03 = verb with an argument
///   FB c1 c2        message counter, not validated by the device
///   00 x7           padding
///   &lt;tag&gt;&lt;verb&gt;     tag is 61 00 for reads, B7 for set_kvp; not yet understood
///   [FF &lt;json&gt;]     argument, when present
/// </code>
/// <para>
/// All of it is derived from captured traffic; FINDINGS.md at the repository
/// root describes how.
/// </para>
/// </remarks>
public static class Frames
{
    public const byte RaceStart = 0x05;
    public const byte RaceCommand = 0x5A;

    /// <summary>The command byte a RACE command reply carries, in place of <see cref="RaceCommand"/>.</summary>
    public const byte RaceReply = 0x5B;

    public const byte OutReportId = 0x06;
    public const byte InReportId = 0x07;

    private static readonly byte[] RaceCommandId = { 0x02, 0x99 };
    private static readonly byte[] ReadTag = { 0x61, 0x00 };
    private static readonly byte[] SetTag = { 0xB7 };

    /// <summary>The output report length both control collections declare.</summary>
    public const int ReportLength = 62;

    public static byte[] Build(
        string verb, IReadOnlyDictionary<string, string>? argument = null, int counter = 0)
    {
        bool takesArgument = Verbs.TakesArgument(verb);
        byte[] tag = Verbs.Tag(verb);

        if (takesArgument && argument is null)
            throw new ProtocolException($"verb '{verb}' requires an argument");
        if (!takesArgument && argument is not null)
            throw new ProtocolException($"verb '{verb}' takes no argument");

        var body = new List<byte>();
        body.AddRange(RaceCommandId);
        body.Add(0x48);
        body.Add(takesArgument ? (byte)0x03 : (byte)0x01);
        body.Add(0xFB);
        body.Add((byte)((counter >> 8) & 0xFF));
        body.Add((byte)(counter & 0xFF));
        body.AddRange(new byte[7]);
        body.AddRange(tag);
        body.AddRange(Encoding.ASCII.GetBytes(verb));
        if (takesArgument)
        {
            body.Add(0xFF);
            body.AddRange(Encoding.ASCII.GetBytes(Encode(argument!)));
        }

        var frame = new List<byte> { OutReportId };
        int inner = body.Count;
        int total = 4 + inner;              // RACE header is 4 bytes
        frame.Add((byte)(total & 0xFF));
        frame.Add((byte)((total >> 8) & 0xFF));
        frame.Add(RaceStart);
        frame.Add(RaceCommand);
        frame.Add((byte)(inner & 0xFF));
        frame.Add((byte)((inner >> 8) & 0xFF));
        frame.AddRange(body);
        return frame.ToArray();
    }

    /// <summary>Frame for <c>set_kvp {"0x&lt;key&gt;":"&lt;value&gt;"}</c>.</summary>
    public static byte[] SetKey(int key, object value, int counter = 0) =>
        Build("set_kvp",
              new Dictionary<string, string>
              {
                  // The headset reads "-30", never a language's own minus sign.
                  [$"0x{key:x}"] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
              },
              counter);

    /// <summary>Frame requesting block <paramref name="blockNumber"/> of a CoAP Block2 category read.</summary>
    /// <param name="category">The confirmed category name from <see cref="Verbs.Readers"/>.</param>
    /// <param name="blockNumber">The zero-based block index to fetch (1 or higher).</param>
    /// <param name="szx">The block size exponent (0–6) advertised in the previous Block2 reply.</param>
    /// <param name="counter">The message counter placed in the CoAP header.</param>
    /// <remarks>
    /// RFC 7641 section 3.6 forbids sending an Observe option when requesting follow-up blocks, so
    /// this encodes only Uri-Path (option 11) and Block2 (option 23, delta 12) with the <c>M</c> bit cleared.
    /// </remarks>
    public static byte[] BuildBlock(string category, int blockNumber, int szx, int counter = 0)
    {
        if (!Verbs.Readers.ContainsKey(category))
            throw new ProtocolException(
                $"unknown category '{category}' — anything not confirmed against the "
                + "device is refused rather than guessed at");
        ArgumentOutOfRangeException.ThrowIfLessThan(blockNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blockNumber, 0xFFFFF);
        ArgumentOutOfRangeException.ThrowIfNegative(szx);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(szx, 6);

        var body = new List<byte>();
        body.AddRange(RaceCommandId);
        body.Add(0x48);
        body.Add(0x01);
        body.Add(0xFB);
        body.Add((byte)((counter >> 8) & 0xFF));
        body.Add((byte)(counter & 0xFF));
        body.AddRange(new byte[7]);
        body.Add((byte)(0xB0 | category.Length));
        body.AddRange(Encoding.ASCII.GetBytes(category));

        uint raw = ((uint)blockNumber << 4) | ((uint)szx & 0x07);
        if (raw <= 0xFF)
        {
            body.Add(0xC1);
            body.Add((byte)raw);
        }
        else if (raw <= 0xFFFF)
        {
            body.Add(0xC2);
            body.Add((byte)(raw >> 8));
            body.Add((byte)(raw & 0xFF));
        }
        else
        {
            body.Add(0xC3);
            body.Add((byte)(raw >> 16));
            body.Add((byte)((raw >> 8) & 0xFF));
            body.Add((byte)(raw & 0xFF));
        }

        var frame = new List<byte> { OutReportId };
        int inner = body.Count;
        int total = 4 + inner;
        frame.Add((byte)(total & 0xFF));
        frame.Add((byte)((total >> 8) & 0xFF));
        frame.Add(RaceStart);
        frame.Add(RaceCommand);
        frame.Add((byte)(inner & 0xFF));
        frame.Add((byte)((inner >> 8) & 0xFF));
        frame.AddRange(body);
        return frame.ToArray();
    }

    /// <summary>
    /// Builds a raw RACE command frame: a command id and a binary payload,
    /// wrapped in the same report-6 envelope as <see cref="Build"/>.
    /// </summary>
    /// <remarks>
    /// For the commands that are not the <c>set_kvp</c> text protocol, such as
    /// the DSP playback level (<see cref="Neap.Core.Audio.LoudnessBoost"/>).
    /// When <paramref name="relayThroughBase"/> is set, bit 15 of the report's
    /// length field (byte 2 = <c>0x80</c>) tells a base to relay the frame to
    /// the headset over the air; a wired headset takes the same frame with the
    /// bit clear.
    /// </remarks>
    public static byte[] Command(ushort commandId, ReadOnlySpan<byte> payload, bool relayThroughBase)
    {
        int inner = 2 + payload.Length;     // the command id, then the payload
        int total = 4 + inner;              // RACE header is 4 bytes
        var frame = new byte[3 + total];
        frame[0] = OutReportId;
        frame[1] = (byte)(total & 0xFF);
        frame[2] = (byte)(((total >> 8) & 0xFF) | (relayThroughBase ? 0x80 : 0x00));
        frame[3] = RaceStart;
        frame[4] = RaceCommand;
        frame[5] = (byte)(inner & 0xFF);
        frame[6] = (byte)((inner >> 8) & 0xFF);
        frame[7] = (byte)(commandId & 0xFF);
        frame[8] = (byte)((commandId >> 8) & 0xFF);
        payload.CopyTo(frame.AsSpan(9));
        return frame;
    }

    /// <summary>Whether a report is a RACE command reply (<see cref="RaceReply"/>) for a given command id, whatever its payload.</summary>
    public static bool IsCommandReply(ReadOnlySpan<byte> report, ushort commandId) =>
        report.Length >= 9 && report[0] == InReportId && report[3] == RaceStart && report[4] == RaceReply
        && (report[7] | (report[8] << 8)) == commandId;

    /// <summary>
    /// The payload of a RACE command reply (<see cref="RaceReply"/>) for a
    /// given command id, or an empty span when the report is not that reply.
    /// </summary>
    /// <remarks>
    /// The reply's outer length field carries the same relay bit as the
    /// request, so it is not read; the frame is found by its markers and sized
    /// by the inner length, which is clean. The command id is counted in the
    /// inner length, so the payload is what follows it.
    /// </remarks>
    public static ReadOnlySpan<byte> CommandReply(ReadOnlySpan<byte> report, ushort commandId)
    {
        if (!IsCommandReply(report, commandId)) return default;
        int inner = report[5] | (report[6] << 8);
        int payloadLength = inner - 2;
        if (payloadLength <= 0 || 9 + payloadLength > report.Length) return default;
        return report.Slice(9, payloadLength);
    }

    /// <summary>
    /// The argument object as compact JSON: no spaces, and strings escaped
    /// only where JSON requires it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// System.Text.Json cannot be used here. Its encoder escapes
    /// <c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c>, <c>'</c> and <c>+</c> as
    /// \uXXXX for HTML safety, six bytes where one is expected. The headset
    /// stores what it is given, so a preset named "Bass &amp; Treble Boost"
    /// would go out longer than the report can hold and be stored spelled
    /// wrong. Nothing here is ever rendered as HTML.
    /// </para>
    /// <para>
    /// Anything outside printable ASCII goes out as \uXXXX, which keeps the
    /// frame ASCII-encodable.
    /// </para>
    /// </remarks>
    private static string Encode(IReadOnlyDictionary<string, string> values)
    {
        var json = new StringBuilder("{");
        bool first = true;
        foreach (var pair in values)
        {
            if (!first) json.Append(',');
            first = false;
            EncodeString(json, pair.Key);
            json.Append(':');
            EncodeString(json, pair.Value);
        }
        return json.Append('}').ToString();
    }

    internal static void EncodeString(StringBuilder json, string value)
    {
        json.Append('"');
        foreach (char c in value)
            switch (c)
            {
                case '"': json.Append("\\\""); break;
                case '\\': json.Append("\\\\"); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                case '\b': json.Append("\\b"); break;
                case '\f': json.Append("\\f"); break;
                default:
                    if (c is < ' ' or > '~')
                        json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else json.Append(c);
                    break;
            }
        json.Append('"');
    }

    /// <summary>
    /// Strips the report id and length from an inbound report, returning an
    /// empty span when it is not one.
    /// </summary>
    /// <remarks>
    /// The inbound length is 16-bit little-endian, exactly like outbound,
    /// except bit 7 (<c>0x80</c>) of byte 2 is the base-relay flag rather than
    /// part of the length (matching <see cref="Command"/> and
    /// <see cref="NvKeyReader.Add"/>). Reading byte 2 unmasked lets a relayed
    /// reply pull stale tail bytes from the report buffer into the stream, and
    /// reading it as a single byte truncates every fragment by one.
    /// </remarks>
    public static ReadOnlySpan<byte> PayloadOf(ReadOnlySpan<byte> report)
    {
        if (report.Length < 3 || report[0] != InReportId) return ReadOnlySpan<byte>.Empty;
        int length = report[1] | ((report[2] & 0x7F) << 8);
        length = Math.Min(length, report.Length - 3);
        return length <= 0 ? ReadOnlySpan<byte>.Empty : report.Slice(3, length);
    }

    internal static byte[] TagFor(bool takesArgument) => takesArgument ? SetTag : ReadTag;
}
