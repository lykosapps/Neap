using System.Globalization;
using System.Text;
using Neap.Core.Audio;
using Neap.Core.Connection;
using Neap.Core.Hid;
using Neap.Core.Presets;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Core.Pretend;

/// <summary>A write the pretend headset accepted and applied, in wire form.</summary>
public sealed record PretendWrite(int Key, string Value);

/// <summary>A frame the pretend headset would not act on, and why.</summary>
/// <param name="Frame">The frame as sent, in hex.</param>
/// <param name="Reason">What was wrong with it.</param>
public sealed record PretendRefusal(string Frame, string Reason);

/// <summary>
/// A Stealth Pro II with no hardware behind it: a headset on a Charging Dock
/// that answers the protocol from state it keeps, and records every frame
/// sent to it.
/// </summary>
/// <remarks>
/// <para>
/// It answers each read verb with the reply FINDINGS.md documents for it,
/// applies a write only when <see cref="Registry.WireValue"/> confirms it,
/// and records anything else as a refusal rather than acting on it: an
/// unconfirmed key, a value out of range, a transmitter slot's base address,
/// a verb the headset does not know, and any frame that is not a Turtle Beach
/// command, which covers Airoha's own firmware commands. The app's client
/// refuses all of these before they are sent, so a refusal here means a check
/// on the app's side has been bypassed.
/// </para>
/// <para>
/// The effects of writes follow what was measured on the hardware: writing a
/// band clears the selected preset, writing a name saves a preset into the
/// lowest free slot whatever id was asked for, writing a name to a delete
/// register frees that preset's slot, and a lighting write lands in the slot
/// it addresses. Each accepted write is pushed back as a notification.
/// </para>
/// <para>
/// Everything it reports is made up: the name, the serial, the firmware
/// versions and the transmitters' addresses, which are locally administered.
/// </para>
/// </remarks>
public sealed partial class PretendHeadset : IDeviceSource
{
    public const ushort DockProduct = 0x229B;
    public const ushort HeadsetProduct = 0x229E;
    public const ushort AtlasTransmitterProduct = 0x225E;
    public const ushort AtlasHeadsetProduct = 0x2260;
    public const ushort UnknownProduct = 0x224C;

    /// <summary>With the pretend flag, pretends to be an Atlas Air; see the constructor.</summary>
    public const string AtlasFlag = "--atlas";

    /// <summary>With the pretend flag, pretends to be an unrecognised Swarm II headset.</summary>
    public const string UnknownFlag = "--unknown";
    public const string UnknownName = "Stealth 600 Gen 3";
    public const string HeadsetName = "Pretend Headset";

    /// <summary>The USB product string the Atlas Air's transmitter gives, as a tester's system logged it.</summary>
    public const string AtlasTransmitterName = "Atlas Air";
    public const string Serial = "PRETEND-0000001";

    /// <summary>Bytes of payload one inbound report carries after its id and length.</summary>
    private const int PayloadPerReport = Frames.ReportLength - 3;

    /// <summary>Keys the headset reports that the registry does not list.</summary>
    /// <remarks>
    /// FINDINGS.md shows a general-state reply opening with these three;
    /// only the name, 0x220, is identified.
    /// </remarks>
    private static readonly IReadOnlyDictionary<int, string> Unlisted = new Dictionary<int, string>
    {
        [0x200] = "GSI",
        [0x210] = "GSI",
        [0x220] = "GSI",
    };

    /// <summary>The keys one owner's Atlas Air did not report, of those the Stealth Pro II does.</summary>
    private static readonly int[] AtlasLacks = [0x2E0, 0x510, 0x640, 0x650, 0x700, 0x710, 0x730, 0x740, 0x750, 0x760];

    /// <summary>The category one owner's Atlas Air gave no answer for, asked twice.</summary>
    private const string AtlasSilent = "3DT";

    private const int NameKey = 0x220;

    // The Charging Dock's slot, and where in it the spare battery's charge sits.
    private const int DockSlot = 0;
    private const int SpareEntry = 3;

    private readonly object _gate = new();
    private readonly Dictionary<int, string> _values;
    private readonly Preset?[] _game = new Preset?[PresetStore.CustomSlots];
    private readonly Preset?[] _mic = new Preset?[PresetStore.CustomSlots];
    private readonly string[][] _info;
    private readonly string[][] _control;
    private readonly Queue<byte[]> _incoming = new();
    private readonly List<byte[]> _sent = new();
    private readonly Dictionary<string, int> _reads = new(StringComparer.Ordinal);
    private readonly List<PretendWrite> _writes = new();
    private readonly List<PretendRefusal> _refusals = new();
    private readonly List<PretendRefusal> _unraised = new();
    private bool _on = true;
    private bool _atlas;
    private bool _unknown;

    /// <summary>The playback loudness level the headset holds, in decibels; the Atlas Air does not answer for it.</summary>
    private float _loudnessDb = LoudnessBoost.StockDb;

    /// <summary>The game equaliser's ten bands as the headset holds them, from the stock table until they are set.</summary>
    private readonly ParametricBand[] _bands = [.. StockBands.Game];

    /// <summary>The game equaliser's stored record, as shipped until it is written.</summary>
    private GameEqRecord _record = GameEqRecord.Shipped;

    /// <summary>The frame of a stored-record write that has begun and is waiting for its later reports.</summary>
    private List<byte>? _recordFrame;

    /// <summary>The live slave Bluetooth state byte mirrored at master RAM 0x1423ebf0.</summary>
    private byte _bluetoothState = 0x03;

    /// <summary>Whether the slave is currently discoverable (pairing mode requested).</summary>
    private bool _bluetoothDiscoverable;

    /// <summary>The live slave Bluetooth state byte mirrored at master RAM 0x1423ebf0.</summary>
    public byte BluetoothState
    {
        get { lock (_gate) return _bluetoothState; }
        set { lock (_gate) _bluetoothState = value; }
    }

    /// <summary>Whether the slave partner chip reports reachable on RACE 0x0D00.</summary>
    public bool BluetoothPartnerReachable { get; set; } = true;

    /// <summary>Whether pairing mode is currently active on the pretend headset.</summary>
    public bool BluetoothDiscoverable
    {
        get { lock (_gate) return _bluetoothDiscoverable; }
    }

    /// <summary>The product id of the device it is opened through: the Charging Dock, or the Atlas Air's transmitter.</summary>
    private readonly ushort _product;

    /// <param name="wired">Be reached over the headset's own cable, not through a dock.</param>
    /// <param name="atlas">
    /// Be an Atlas Air, as one owner's recording showed it: through its own
    /// transmitter, with no transmitter slots in use, no answer for the game
    /// and chat mix, its volume mirrored at 0x260 with 0x2a0 at 100, 0x290 at
    /// 1 on its transmitter, and 0x620 turning on and off with the mute.
    /// </param>
    /// <param name="unknown">Be an unrecognised Swarm II headset that Neap only reads.</param>
    public PretendHeadset(bool atlas = false, bool wired = false, bool unknown = false)
    {
        _unknown = unknown;
        _product = unknown ? UnknownProduct : atlas ? AtlasTransmitterProduct : wired ? HeadsetProduct : DockProduct;
        _values = Defaults();
        _game[0] = new Preset(PresetStore.FirstCustomId, "Night Raid",
            new[] { 30, 20, 0, -10, 0, 10, 30, 40, 30, 20 }, Bank.Game, true);
        _game[1] = new Preset(PresetStore.FirstCustomId + 1, "Footstep Focus",
            new[] { -20, -20, -10, 0, 20, 40, 50, 40, 20, 0 }, Bank.Game, true);
        _mic[0] = new Preset(PresetStore.FirstCustomId, "Broadcast",
            new[] { -30, -10, 10, 20, 20, 10, 20, 30, 20, 0 }, Bank.Mic, true);
        _values[PresetStore.Game.CountKey] = "2";
        _values[PresetStore.Microphone.CountKey] = "1";

        // Slot one is the Charging Dock the headset is using, with a spare
        // battery charging in it, slot two a USB Transmitter it is paired
        // with, and the others are empty.
        _info =
        [
            ["2", "17", "1", "64", "1", "10F5", "229B", "0.0.0.0", "02:00:00:00:00:01"],
            ["1", "33", "0", "0", "1", "10F5", "229D", "0.0.0.0", "02:00:00:00:00:02"],
            ["0", "0", "0", "0", "0", "0", "0", "0", "00:00:00:00:00:00"],
            ["0", "0", "0", "0", "0", "0", "0", "0", "00:00:00:00:00:00"],
        ];
        _control = [["2", "80", "60"], ["1", "100", "100"], ["0", "0", "0"], ["0", "0", "0"]];
        if (atlas) BeAtlasAir();
        else if (unknown)
        {
            _values[NameKey] = UnknownName;
            _values[0x110] = UnknownProduct.ToString("X4", CultureInfo.InvariantCulture);
        }
    }

    private void BeAtlasAir()
    {
        _atlas = true;
        foreach (int key in AtlasLacks) _values.Remove(key);
        _values[0x110] = AtlasHeadsetProduct.ToString("X4", CultureInfo.InvariantCulture);
        _values[0x130] = "6.163.1646.0";
        _values[0x260] = _values[0x2A0];
        _values[0x2A0] = "100";
        _values[0x290] = "1";
        _values[0x2D0] = "0";
        _values[0x800] = "0";
        _values[0x810] = "1";
        _values[0x820] = "50";
        _values[0xC00] = "12";
        _values[0x430] = "50";
        _values[0x620] = _values[0x600];
        _values[0x630] = "20";
        for (int slot = 0; slot < _info.Length; slot++)
        {
            _info[slot] = ["0", "0", "0", "0", "0", "0", "0", "0", "00:00:00:00:00:00"];
            _control[slot] = ["0", "0", "0"];
        }
    }

    /// <summary>
    /// The system's output or microphone level moved, and the headset's
    /// mirror of it follows and is reported, as the headset's does.
    /// </summary>
    public void Follow(Flow flow, int percent)
    {
        int key = flow == Flow.Input ? Registry.ByName["mic_volume"].Key
            : (_atlas ? HeadsetModels.AtlasAir : HeadsetModels.StealthProII).VolumeKey;
        string value = Math.Clamp(percent, 0, 100).ToString(CultureInfo.InvariantCulture);
        lock (_gate)
        {
            _values[key] = value;
            if (_on) Notify(new Dictionary<int, string> { [key] = value });
        }
    }

    /// <summary>A frame was refused. Raised on the thread that sent it.</summary>
    public event Action<PretendRefusal>? Refused;

    /// <summary>
    /// Whether the headset is switched on. Switched off, the dock stays
    /// plugged in and answers nothing.
    /// </summary>
    public bool On
    {
        get { lock (_gate) return _on; }
        set { lock (_gate) _on = value; }
    }

    /// <summary>The playback loudness level the headset currently holds, in decibels.</summary>
    public float LoudnessDb { get { lock (_gate) return _loudnessDb; } }

    /// <summary>The game equaliser's bands as the headset currently holds them.</summary>
    public IReadOnlyList<ParametricBand> Bands { get { lock (_gate) return [.. _bands]; } }

    /// <summary>The game equaliser's stored record as the headset currently holds it; set to start from another.</summary>
    public GameEqRecord Record { get { lock (_gate) return _record; } init => _record = value; }

    /// <summary>Whether it answers and takes the live band commands, as a firmware with them does; off, it ignores them, as one without them would.</summary>
    public bool AnswersBands { get; init; } = true;

    /// <summary>Bytes given in place of the stored record when it is read, for a record Neap does not understand.</summary>
    public byte[]? UnknownRecord { get; init; }

    /// <summary>The flash the firmware edits touch, which flash reads are answered from.</summary>
    public PretendFlash Flash { get; } = new();

    /// <summary>Every frame sent, in order.</summary>
    public IReadOnlyList<byte[]> Sent
    {
        get { lock (_gate) return _sent.Select(frame => frame.ToArray()).ToList(); }
    }

    /// <summary>How many times each group of settings has been read.</summary>
    public IReadOnlyDictionary<string, int> Reads
    {
        get { lock (_gate) return new Dictionary<string, int>(_reads, StringComparer.Ordinal); }
    }

    /// <summary>Every write accepted, in order.</summary>
    public IReadOnlyList<PretendWrite> Writes
    {
        get { lock (_gate) return _writes.ToList(); }
    }

    /// <summary>Every frame refused, in order.</summary>
    public IReadOnlyList<PretendRefusal> Refusals
    {
        get { lock (_gate) return _refusals.ToList(); }
    }

    /// <summary>Forgets the frames, reads, writes and refusals recorded so far.</summary>
    public void ClearRecord()
    {
        lock (_gate)
        {
            _sent.Clear();
            _reads.Clear();
            _writes.Clear();
            _refusals.Clear();
        }
    }

    /// <summary>A value as the headset holds it, or null when it holds none.</summary>
    /// <remarks>A transmitter's lighting is held in its slot, at +1 and +2.</remarks>
    public string? Value(int key)
    {
        int inSlot = key - Transmitters.Block;
        lock (_gate)
            return inSlot is >= 0 and < Transmitters.Slots * Transmitters.Stride && inSlot % Transmitters.Stride is 1 or 2
                ? _control[inSlot / Transmitters.Stride][inSlot % Transmitters.Stride]
                : _values.GetValueOrDefault(key);
    }

    /// <summary>The custom presets stored in one bank, by slot, with nulls for empty slots.</summary>
    public IReadOnlyList<Preset?> Customs(Bank bank)
    {
        lock (_gate) return Slots(bank).ToArray();
    }

    /// <summary>
    /// Changes a value the way the headset does itself, from a button, a
    /// wheel or the battery, and notifies it.
    /// </summary>
    /// <remarks>
    /// Any key the headset reports can change this way, including ones the
    /// app may not write, but the value is checked against the registry so a
    /// change the real headset could not make is not reported.
    /// </remarks>
    /// <exception cref="ArgumentException">The key is not one the headset reports, or the value is not valid for it.</exception>
    public void Report(int key, string value)
    {
        if (!Registry.ByKey.TryGetValue(key, out var setting) || !IsPlainValue(key))
            throw new ArgumentException($"0x{key:x} is not a value the headset reports on its own");
        string wire = setting.Validate(value);
        lock (_gate)
        {
            var changed = new Dictionary<int, string> { [key] = wire };
            if (_atlas && key == 0x600) changed[0x620] = wire;
            foreach (var (at, to) in changed) _values[at] = to;
            if (_on) Notify(changed);
        }
    }

    /// <summary>
    /// Puts a spare battery in the Charging Dock's slot, or takes it out, and
    /// sends the dock's slot the way the headset does.
    /// </summary>
    /// <param name="percent">The spare's charge, or null for an empty slot.</param>
    /// <exception cref="ArgumentOutOfRangeException">The charge is outside 0 to 100.</exception>
    public void Spare(int? percent)
    {
        if (percent is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "a spare battery's charge is 0 to 100");
        lock (_gate)
        {
            _info[DockSlot][SpareEntry] = percent?.ToString(CultureInfo.InvariantCulture) ?? SpareBattery.EmptySlot;
            if (!_on) return;
            var kvp = new StringBuilder();
            Append(kvp, Hex(Transmitters.Block), SlotRecord(DockSlot));
            Enqueue($"{{\"UP\":\"TX1\",\"KVP\":{{{kvp}}}}}", reply: false);
        }
    }

    /// <summary>Queues a raw inbound message, split into reports the way the headset splits them.</summary>
    public void Push(string json)
    {
        lock (_gate) Enqueue(json, reply: false);
    }

    // -- the device source -------------------------------------------------

    public IReadOnlyList<HidDeviceInfo> Candidates() =>
        [new HidDeviceInfo($"pretend:{_product:X4}", HidControl.VendorId, _product,
            HidControl.UsagePage, Frames.ReportLength, 0, Frames.ReportLength,
            _unknown ? UnknownName : _atlas ? AtlasTransmitterName : "")];

    /// <summary>Whether opening the dock is refused, as Linux does until its udev rule is in place.</summary>
    public bool Refusing { get; init; }

    public IHidTransport Open(HidDeviceInfo device) =>
        Refusing ? throw new AccessDeniedException("pretend: no permission to open the dock")
        : device.ProductId == _product
            ? new Link(this)
            : throw new TransportException($"no pretend device 0x{device.ProductId:x4}");

    /// <summary>Opens the Charging Dock.</summary>
    public IHidTransport Open() => new Link(this);

    /// <summary>One open handle on the dock. Closing it leaves the headset as it was.</summary>
    private sealed class Link(PretendHeadset headset) : IHidTransport
    {
        public ushort ProductId => headset._product;

        public string Name => headset._unknown ? UnknownName
            : headset._product == AtlasTransmitterProduct ? AtlasTransmitterName
            : HeadsetName;

        public string Describe() => $"pretend 0x{HidControl.VendorId:x4}:0x{headset._product:x4}";

        public void SendOutput(ReadOnlySpan<byte> report) => headset.Receive(report);

        public byte[] GetInput(byte reportId = HidControl.InReportId) => headset.NextReport(reportId);

        public void Dispose() { }
    }

    // -- frames in ----------------------------------------------------------

    /// <exception cref="TransportException">The frame is longer than the output report.</exception>
    private void Receive(ReadOnlySpan<byte> report)
    {
        if (report.Length > Frames.ReportLength)
            throw new TransportException(
                $"frame is {report.Length} bytes and the output report holds {Frames.ReportLength}");

        byte[] frame = report.ToArray();
        PretendRefusal[] raised;
        lock (_gate)
        {
            _sent.Add(frame);
            if (StoredRecord(frame))
            {
            }
            else if (IsLoudnessCommand(frame))
                Loudness(frame);
            else if (IsLinkInquiry(frame))
                ReplyLinkState();
            else if (IsFlashRead(frame))
                ReplyFlash(frame);
            else if (IsTransmitterFlashRead(frame))
                ReplyTransmitterFlash(frame);
            else if (IsBluetoothPartnerCheck(frame))
                ReplyBluetoothPartner();
            else if (IsBluetoothPartnerRelay(frame))
                ReplyBluetoothRelay(frame);
            else if (_atlas && IsLightRead(frame))
                ReplyLight();
            else if (_atlas && IsInputsRead(frame))
                ReplyInputs();
            else if (Unwrap(frame, out string? verb, out string? argument) is string wrong)
                Refuse(frame, wrong);
            else if (argument is null)
                Answer(verb!);
            else
                Write(frame, argument);
            raised = _unraised.ToArray();
            _unraised.Clear();
        }
        foreach (var refusal in raised) Refused?.Invoke(refusal);
    }

    /// <summary>Takes a frame apart, the reverse of <see cref="Frames.Build"/>.</summary>
    /// <returns>Null when it is a Turtle Beach command, or what is wrong with it.</returns>
    private static string? Unwrap(byte[] frame, out string? verb, out string? argument)
    {
        verb = argument = null;
        if (frame.Length < 7 || frame[0] != Frames.OutReportId
            || frame[3] != Frames.RaceStart || frame[4] != Frames.RaceCommand)
            return "not a RACE command";

        int total = frame[1] | (frame[2] << 8);
        int inner = frame[5] | (frame[6] << 8);
        if (total != inner + 4 || 7 + inner > frame.Length) return "the lengths do not match the frame";

        var body = frame.AsSpan(7, inner);
        if (body.Length < 2 || body[0] != 0x02 || body[1] != 0x99)
            return "not a Turtle Beach command; Airoha's own commands, the firmware layer "
                + "and the update path are never sent";
        if (body.Length < 16 || body[2] != 0x48 || body[4] != 0xFB) return "the command header is malformed";

        if (body[3] == 0x01 && body[14] == 0x61 && body[15] == 0x00)
        {
            verb = Encoding.ASCII.GetString(body[16..]);
            return Verbs.Readers.Values.Contains(verb)
                ? null : $"unknown verb '{verb}'; the headset does not answer it";
        }

        const string SetVerb = "set_kvp";
        int json = 15 + SetVerb.Length + 1;
        if (body[3] == 0x03 && body[14] == 0xB7 && body.Length > json
            && Encoding.ASCII.GetString(body.Slice(15, SetVerb.Length)) == SetVerb
            && body[json - 1] == 0xFF)
        {
            verb = SetVerb;
            argument = Encoding.ASCII.GetString(body[json..]);
            return null;
        }
        return "the verb and its argument are malformed";
    }

    private void Refuse(byte[] frame, string reason)
    {
        var refusal = new PretendRefusal(Convert.ToHexString(frame), reason);
        _refusals.Add(refusal);
        _unraised.Add(refusal);
    }

    /// <summary>
    /// Queues one message as the headset sends it: a RACE header, then the
    /// text, cut into reports that each hold as much as fits.
    /// </summary>
    /// <remarks>
    /// Only the first report carries the header; the rest are raw
    /// continuation bytes, split wherever the report fills, mid-string
    /// included.
    /// </remarks>
    private void Enqueue(string json, bool reply)
    {
        byte[] text = Encoding.ASCII.GetBytes(json);
        int inner = 2 + text.Length;
        var message = new byte[4 + inner];
        message[0] = Frames.RaceStart;
        message[1] = reply ? (byte)0x5B : (byte)0x5D;
        message[2] = (byte)(inner & 0xFF);
        message[3] = (byte)(inner >> 8);
        message[4] = 0x02;
        message[5] = 0x99;
        text.CopyTo(message, 6);
        Fragment(message);
    }

    /// <summary>Cuts one RACE message into inbound reports, each holding as much as fits.</summary>
    private void Fragment(byte[] message)
    {
        for (int at = 0; at < message.Length; at += PayloadPerReport)
        {
            int length = Math.Min(PayloadPerReport, message.Length - at);
            var report = new byte[Frames.ReportLength];
            report[0] = Frames.InReportId;
            report[1] = (byte)length;
            message.AsSpan(at, length).CopyTo(report.AsSpan(3));
            _incoming.Enqueue(report);
        }
    }

    private byte[] NextReport(byte reportId)
    {
        lock (_gate)
        {
            if (_incoming.Count > 0) return _incoming.Dequeue();
        }
        var empty = new byte[Frames.ReportLength];
        empty[0] = reportId;
        return empty;
    }

    private static void Append(StringBuilder kvp, string key, string json)
    {
        if (kvp.Length > 0) kvp.Append(',');
        kvp.Append('"').Append(key).Append("\":").Append(json);
    }

    private static string ArrayOf<T>(IEnumerable<T> values) =>
        "[" + string.Join(",", values.Select(v => Quote(Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""))) + "]";

    /// <summary>A JSON string escaped the way the app escapes what it sends.</summary>
    private static string Quote(string value)
    {
        var json = new StringBuilder();
        Frames.EncodeString(json, value);
        return json.ToString();
    }

    private static string Hex(int key) => key.ToString("x", CultureInfo.InvariantCulture);
}
