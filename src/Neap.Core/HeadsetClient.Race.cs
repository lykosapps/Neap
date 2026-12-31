using System.Diagnostics;
using System.Globalization;
using Neap.Core.Audio;
using Neap.Core.Firmware;
using Neap.Core.Hid;
using Neap.Core.Presets;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Core;

public sealed partial class HeadsetClient : IDisposable
{
    // -- the loudness level (a RACE command, not a set_kvp key) -------------

    /// <summary>
    /// Whether a command must be relayed to the headset over the air: true for
    /// a dock or transmitter, false only on the wired headset itself.
    /// </summary>
    private bool RelayThroughBase => Transmitters.PieceOf(ProductId) != Transmitters.Piece.Headset;

    /// <summary>How long to wait for a loudness reply before giving up.</summary>
    /// <remarks>A base only replies while it is being polled from when it enumerated, which the standing reader does; a missing reply is not proof the set did not land.</remarks>
    private static readonly TimeSpan LoudnessWait = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// Reads the headset's playback loudness level in decibels, or null when it
    /// gives no valid reply — which also means the feature is not usable here.
    /// </summary>
    public float? ReadLoudness(TimeSpan? wait = null) =>
        Exchange(LoudnessBoost.ReadFrame(RelayThroughBase),
            report => LoudnessBoost.LevelInReply(report), wait ?? LoudnessWait);

    /// <summary>
    /// Sets the headset's playback loudness level, held to the firmware's
    /// range. The headset sends no reply; confirm it with <see cref="ReadLoudness"/>.
    /// </summary>
    /// <exception cref="WritesDisabledException">The client is read-only.</exception>
    /// <exception cref="InvalidOperationException">The headset is not one the command is known for.</exception>
    /// <remarks>
    /// The level is kept by the headset, so it is sent only to a headset known
    /// to take it, as <see cref="Set"/> sends only a key known to be safe.
    /// </remarks>
    public void SetLoudness(float db)
    {
        float level = LoudnessBoost.ClampLevel(db);
        string value = string.Create(CultureInfo.InvariantCulture, $"{level:0.#} dB");
        SendDsp(LoudnessName, value, "the loudness level",
            HeadsetModels.Of(ProductId) is { HasLoudnessBoost: true },
            () => _transport.SendOutput(LoudnessBoost.SetFrame(level, RelayThroughBase)));
    }

    /// <summary>What a recording calls the loudness level, which no setting key holds.</summary>
    public const string LoudnessName = "loudness_level";

    /// <summary>How long to wait for a band's reply before giving up.</summary>
    /// <remarks>A dock sends no reply, so a missing one is not proof the set did not land.</remarks>
    private static readonly TimeSpan BandWait = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// Reads one game equaliser band's frequency, width, gain or filter, or
    /// null when the headset gives no valid reply.
    /// </summary>
    /// <param name="band">The band, counted from zero.</param>
    /// <param name="parameter">What to read.</param>
    /// <param name="wait">How long to wait for the reply; a short while when not given.</param>
    public double? ReadBand(int band, BandParameter parameter, TimeSpan? wait = null) =>
        Exchange(BandFrames.ReadFrame(band, parameter, RelayThroughBase),
            report => BandFrames.ValueInReply(report, band, parameter), wait ?? BandWait);

    /// <summary>
    /// Sets one game equaliser band's frequency, width, gain or filter. The
    /// headset keeps the change and sends no reply; confirm it with
    /// <see cref="ReadBand"/> where the headset answers.
    /// </summary>
    /// <param name="write">The band, the parameter and its value.</param>
    /// <exception cref="WritesDisabledException">The client is read-only.</exception>
    /// <exception cref="InvalidOperationException">The headset is not one the command is known for.</exception>
    /// <exception cref="ArgumentException">The value is not one a band may hold; see <see cref="BandWrites.InRange"/>.</exception>
    public void SetBand(BandWrite write)
    {
        string value = string.Create(CultureInfo.InvariantCulture, $"{write.Value:0.####}");
        SendDsp($"parametric_band_{write.Band}_{write.Parameter}".ToLowerInvariant(), value, "a parametric band",
            HeadsetModels.Of(ProductId) is { HasParametricBands: true },
            () =>
            {
                if (!BandWrites.InRange(write))
                    throw new ArgumentException($"refusing to set a parametric band: band {write.Band}'s {write.Parameter} cannot be {value}");
                _transport.SendOutput(BandFrames.SetFrame(write, RelayThroughBase));
            });
    }

    /// <summary>How long to listen for a stored record, and how many times to ask.</summary>
    /// <remarks>About half of single reads get no reply, so a missing one is asked again.</remarks>
    private static readonly TimeSpan RecordWait = TimeSpan.FromSeconds(2);

    private const int RecordTries = 3;

    /// <summary>The pause between the reports of a long write.</summary>
    private static readonly TimeSpan BetweenReports = TimeSpan.FromMilliseconds(10);

    /// <summary>What a recording calls a write of the game equaliser's stored record.</summary>
    public const string GameEqRecordName = "game_eq_record";

    /// <summary>
    /// The stored record the last <see cref="ReadGameEqRecord"/> was given and
    /// did not understand, in hex; null when it understood it or none came.
    /// </summary>
    public string? UnreadableRecord { get; private set; }

    /// <summary>
    /// Reads the game equaliser's stored record, or null when the headset gives
    /// none or one Neap does not understand.
    /// </summary>
    /// <remarks>
    /// Proven over the cable and through the Charging Dock, which passes the
    /// reply back. A record that comes but is not understood is kept in
    /// <see cref="UnreadableRecord"/>, so it is not taken for no reply.
    /// </remarks>
    public GameEqRecord? ReadGameEqRecord()
    {
        UnreadableRecord = null;
        for (int attempt = 0; attempt < RecordTries; attempt++)
        {
            var reader = new NvKeyReader(GameEqRecord.Length);
            foreach (var report in NvKey.ReadReports(GameEqRecord.Key, GameEqRecord.Length, RelayThroughBase))
                _transport.SendOutput(report);

            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < RecordWait)
            {
                var input = _transport.GetInput();
                reader.Add(input);
                if (reader.Record(GameEqRecord.Header) is { } bytes)
                {
                    _lastReport = input;
                    var record = GameEqRecord.Parse(bytes);
                    if (record is null) UnreadableRecord = Convert.ToHexString(bytes);
                    return record;
                }
                foreach (var evt in Ingest(input))
                    if (evt.Kind == "UP") _setAside.Add(evt);
                Thread.Sleep(4);
            }
        }

        return null;
    }

    /// <summary>
    /// Writes the game equaliser's whole stored record. The headset keeps it;
    /// confirm it by reading it back.
    /// </summary>
    /// <param name="record">The record to write.</param>
    /// <exception cref="WritesDisabledException">The client is read-only.</exception>
    /// <exception cref="InvalidOperationException">The headset is not one the record is known for.</exception>
    public void WriteGameEqRecord(GameEqRecord record)
    {
        string value = record.GainCorrectionOn ? "gain correction on" : "gain correction off";
        SendDsp(GameEqRecordName, value, "the game equaliser's record",
            HeadsetModels.Of(ProductId) is { HasParametricBands: true },
            () =>
            {
                foreach (var report in NvKey.WriteReports(GameEqRecord.Key, record.Bytes, RelayThroughBase))
                {
                    _transport.SendOutput(report);
                    Thread.Sleep(BetweenReports);
                }
            });
    }

    /// <summary>Sends a stored sound parameter to a headset known to take it, and tells the log either way.</summary>
    private void SendDsp(string name, string value, string what, bool headsetTakesIt, Action send)
    {
        try
        {
            if (!AllowWrites)
                throw new WritesDisabledException($"refusing to set {what}: this client is read-only");
            if (!headsetTakesIt)
                throw new InvalidOperationException($"refusing to set {what}: this headset is not known to take it");
            send();
            _lastSet = Stopwatch.GetTimestamp();
        }
        catch (Exception ex)
        {
            Wrote?.Invoke(new WriteAttempt(0, value, ex.Message, Name: name));
            throw;
        }
        Wrote?.Invoke(new WriteAttempt(0, value, null, Name: name));
    }

    /// <summary>Reads the gain the headset stores for mic monitoring, or null when it gives none; see <see cref="Sidetone"/>.</summary>
    public float? ReadSidetone(TimeSpan wait) =>
        Exchange(Sidetone.ReadFrame(RelayThroughBase), report => Sidetone.GainInReply(report), wait);

    /// <summary>Reads what the headset's buttons and switches have done, or null when it gives no reading; see <see cref="HeadsetInputs"/>.</summary>
    public InputReading? ReadInputs(TimeSpan wait) =>
        Exchange(HeadsetInputs.ReadFrame(RelayThroughBase), report => HeadsetInputs.InReply(report), wait);

    /// <summary>Reads the transmitter's light level as the transmitter gives it, or null when it gives none; see <see cref="TransmitterLight"/>.</summary>
    public int? ReadTransmitterLight(TimeSpan wait) =>
        Exchange(TransmitterLight.ReadFrame, report => TransmitterLight.LevelInReply(report), wait);

    /// <summary>
    /// Asks the transmitter directly whether the headset is linked to it,
    /// keeping any notification that arrives while waiting; see <see cref="LinkInquiry"/>.
    /// </summary>
    /// <remarks>
    /// The reply is matched on the raw report before the text event parser
    /// sees it, as <see cref="Exchange{T}"/> does, so a wheel turn or button
    /// press arriving meanwhile is set aside for <see cref="ReadOnce"/>.
    /// </remarks>
    /// <returns>The link answer, and the reply in hex without trailing zeros (empty on timeout).</returns>
    public (LinkAnswer Answer, string Reply) ReadLinkState(TimeSpan wait)
    {
        var sinceWrite = Stopwatch.GetElapsedTime(_lastSet);
        if (_lastSet != 0 && sinceWrite < AfterWrite) Thread.Sleep(AfterWrite - sinceWrite);
        _transport.SendOutput(LinkInquiry.Frame);

        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < wait)
        {
            var report = _transport.GetInput();
            var answer = LinkInquiry.Answer(report);
            if (answer != LinkAnswer.None)
            {
                _lastReport = report;
                return (answer, Convert.ToHexString(report, 0, report.AsSpan().LastIndexOfAnyExcept((byte)0) + 1));
            }
            foreach (var evt in Ingest(report))
                if (evt.Kind == "UP") _setAside.Add(evt);
            Thread.Sleep(3);
        }
        return (LinkAnswer.None, "");
    }

    /// <summary>Reads a run of flash from the headset or transmitter, or null when any part of it gives no reply; see <see cref="FlashRead"/>.</summary>
    /// <param name="address">Where the run starts.</param>
    /// <param name="length">How many bytes.</param>
    /// <param name="wait">How long to wait for each four-byte read.</param>
    /// <param name="target">Which device's flash to read: the headset (0x1680) or the transmitter (0x0201).</param>
    public byte[]? ReadFlash(int address, int length, TimeSpan wait, EditTarget target = EditTarget.Headset)
    {
        if (target == EditTarget.Transmitter && !RelayThroughBase) return null;
        var run = new List<byte>();
        int first = address & ~(FlashRead.WordSize - 1);
        foreach (int word in FlashRead.Words(address, length))
        {
            uint? read = null;
            for (int attempt = 0; attempt < FlashTries && read is null; attempt++)
                read = target == EditTarget.Transmitter
                    ? Exchange(FlashRead.TransmitterReadFrame(word), report => FlashRead.TransmitterWordInReply(report, word), wait)
                    : Exchange(FlashRead.ReadFrame(word, RelayThroughBase), report => FlashRead.WordInReply(report, word), wait);
            if (read is not uint bytes) return null;
            run.AddRange(BitConverter.GetBytes(bytes));
        }
        return run.GetRange(address - first, length).ToArray();
    }

    /// <summary>How many times a four-byte flash read is asked before it is taken as unanswered.</summary>
    /// <remarks>Reads through the dock go unanswered now and then (SP2Tools: about one in a thousand).</remarks>
    private const int FlashTries = 3;

    /// <summary>How long to wait for a Bluetooth RACE reply before giving up.</summary>
    private static readonly TimeSpan BluetoothWait = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// Reads the live slave Bluetooth state byte from master RAM via RACE 0x1680,
    /// or null when the headset gives no valid reply; see <see cref="Settings.BluetoothControl"/>.
    /// </summary>
    public (LiveBluetoothState State, byte Raw)? ReadBluetoothState(TimeSpan? wait = null) =>
        Exchange(BluetoothControl.StateReadFrame(RelayThroughBase),
            report => BluetoothControl.StateInReply(report), wait ?? BluetoothWait);

    /// <summary>
    /// Checks whether the slave partner chip is reachable over RACE 0x0D00,
    /// returning null when the headset gives no reply.
    /// </summary>
    public bool? CheckBluetoothPartner(TimeSpan? wait = null) =>
        Exchange(BluetoothControl.PartnerCheckFrame(RelayThroughBase),
            report => BluetoothControl.PartnerReachableInReply(report), wait ?? BluetoothWait);

    /// <summary>
    /// Relays an allowlisted volatile Bluetooth command to the slave chip via
    /// RACE 0x0D01 -> 0x0F92 and returns the 0x0D01 status byte (0x00 = queued),
    /// or null when the headset gives no reply.
    /// </summary>
    /// <exception cref="WritesDisabledException">The client is read-only.</exception>
    /// <exception cref="InvalidOperationException">The headset is not one the command is known for.</exception>
    public byte? SendBluetoothCommand(BluetoothCommand command, TimeSpan? wait = null)
    {
        string value = BluetoothControl.AtCommand(command);
        byte? status;
        try
        {
            if (!AllowWrites)
                throw new WritesDisabledException("refusing to send a Bluetooth command: this client is read-only");
            if (HeadsetModels.Of(ProductId) is not { HasBluetoothControl: true })
                throw new InvalidOperationException("refusing to send a Bluetooth command: this headset is not known to take it");

            status = Exchange(BluetoothControl.CommandFrame(command, RelayThroughBase),
                report => BluetoothControl.CommandStatusInReply(report), wait ?? BluetoothWait);
            _lastSet = Stopwatch.GetTimestamp();
        }
        catch (Exception ex)
        {
            Wrote?.Invoke(new WriteAttempt(0, value, ex.Message, Name: BluetoothControl.WriteName));
            throw;
        }

        string? error = status switch
        {
            0x00 => null,
            null => "no reply to partner relay",
            byte code => $"partner relay returned status 0x{code:x2}",
        };
        Wrote?.Invoke(new WriteAttempt(0, value, error, Name: BluetoothControl.WriteName));
        return status;
    }

    /// <summary>
    /// Sends one request and watches the input report for a reply the matcher
    /// accepts, keeping any notification that arrives meanwhile.
    /// </summary>
    /// <remarks>
    /// The reply is a RACE command reply, not the text event protocol, so it is
    /// matched on the raw report before the report reaches the event parser. A
    /// report that is not the reply is taken in as usual, so a notification in
    /// it is not lost to the exchange.
    /// </remarks>
    private T? Exchange<T>(byte[] request, Func<byte[], T?> match, TimeSpan wait) where T : struct
    {
        var sinceWrite = Stopwatch.GetElapsedTime(_lastSet);
        if (_lastSet != 0 && sinceWrite < AfterWrite) Thread.Sleep(AfterWrite - sinceWrite);
        _transport.SendOutput(request);

        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < wait)
        {
            var report = _transport.GetInput();
            if (match(report) is { } hit)
            {
                _lastReport = report;
                return hit;
            }
            foreach (var evt in Ingest(report))
                if (evt.Kind == "UP") _setAside.Add(evt);
            Thread.Sleep(3);
        }
        return null;
    }
}
