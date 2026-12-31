using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Neap.Core.Audio;
using Neap.Core.Firmware;
using Neap.Core.Hid;
using Neap.Core.Presets;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Core.Pretend;

public sealed partial class PretendHeadset : IDeviceSource
{
    // -- the stored record (RACE commands 0x0A00 and 0x0A01) -----------------

    /// <summary>Takes in a report of a stored-record read or write, and says whether it was one.</summary>
    /// <remarks>A write arrives in several reports, so the later ones are taken as its continuation.</remarks>
    private bool StoredRecord(byte[] report)
    {
        int length = report[1];
        if (_recordFrame is not null)
        {
            _recordFrame.AddRange(report.AsSpan(3, length).ToArray());
            FinishRecordWrite();
            return true;
        }

        bool race = report.Length >= 9 && report[0] == Frames.OutReportId && report[3] == Frames.RaceStart && report[4] == Frames.RaceCommand;
        int command = race ? report[7] | (report[8] << 8) : 0;
        if (command == NvKey.WriteCommand)
        {
            _recordFrame = [.. report.AsSpan(3, length).ToArray()];
            FinishRecordWrite();
            return true;
        }

        if (command != NvKey.ReadCommand || BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(9, 2)) != GameEqRecord.Key)
            return false;

        if (_on)
        {
            var reply = new List<byte> { Frames.RaceStart, Frames.RaceReply, 0xBE, 0x00, 0x00, 0x0A, 0xBA, 0x00 };
            reply.AddRange(UnknownRecord ?? _record.Bytes.ToArray());
            Fragment([.. reply]);
        }

        return true;
    }

    /// <summary>Applies a stored-record write once all of its reports have arrived.</summary>
    private void FinishRecordWrite()
    {
        var frame = _recordFrame!;
        int total = 4 + (frame[2] | (frame[3] << 8));
        if (frame.Count < total) return;

        _recordFrame = null;
        var payload = frame.GetRange(6, total - 6);
        if (_on && BinaryPrimitives.ReadUInt16LittleEndian(payload.ToArray()) == GameEqRecord.Key
            && GameEqRecord.Parse(payload.GetRange(2, payload.Count - 2).ToArray()) is { } record)
        {
            _record = record;
        }
    }

    // -- the loudness command (a RACE command, not a set_kvp write) ----------

    private const ushort SetOp = 0;

    /// <summary>Whether a frame is the DSP loudness command (id 0x000A).</summary>
    private static bool IsLoudnessCommand(byte[] frame) =>
        frame.Length >= 9 && frame[0] == Frames.OutReportId
        && frame[3] == Frames.RaceStart && frame[4] == Frames.RaceCommand
        && (frame[7] | (frame[8] << 8)) == LoudnessBoost.CommandId;

    /// <summary>Answers or applies RACE command 0x000A: the loudness level is read and set, as SP2Tools found on both headsets (F114), and the Atlas Air's monitoring gain is read (F120).</summary>
    private void Loudness(byte[] frame)
    {
        if (frame.Length < 19) return;              // the id, then op(2), parameter(4) and value(4)
        ushort op = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(9, 2));
        uint param = BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(11, 4));
        float value = BinaryPrimitives.ReadSingleBigEndian(frame.AsSpan(15, 4));
        if (!_on) return;

        // The Atlas Air's stored monitoring gain is only ever read, as its firmware has it (F120).
        if (param == Sidetone.GainParam && _atlas && op != SetOp)
            ReplyLevel(param, Sidetone.GainFor(int.Parse(_values[0x630], CultureInfo.InvariantCulture)));
        if (BandWrites.TryParse(param, out int band, out var parameter))
        {
            if (!AnswersBands) return;
            Band(op, param, band, parameter, BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(15, 4)));
            return;
        }

        if (param != LoudnessBoost.InputLevelParam) return;

        if (op == SetOp) _loudnessDb = LoudnessBoost.ClampLevel(value);
        else ReplyLevel(param, _loudnessDb);
    }

    /// <summary>Applies or answers one game band's parameter, as SP2Tools found the Stealth Pro II does and read in the Atlas Air's firmware.</summary>
    private void Band(ushort op, uint param, int band, BandParameter parameter, uint raw)
    {
        var held = _bands[band];
        if (op != SetOp)
        {
            ReplyRaw(param, parameter switch
            {
                BandParameter.Type => (uint)held.Type,
                BandParameter.Frequency => BitConverter.SingleToUInt32Bits((float)held.Hertz),
                BandParameter.Q => BitConverter.SingleToUInt32Bits((float)held.Q),
                _ => BitConverter.SingleToUInt32Bits((float)held.Gain),
            });
            return;
        }

        float number = BitConverter.UInt32BitsToSingle(raw);
        _bands[band] = parameter switch
        {
            BandParameter.Type => held with { Type = (BandType)raw },
            BandParameter.Frequency => held with { Hertz = number },
            BandParameter.Q => held with { Q = number },
            _ => held with { Gain = number },
        };
    }

    /// <summary>Queues the reply to a read of the command: the parameter, then its level.</summary>
    private void ReplyLevel(uint param, float db) => ReplyRaw(param, BitConverter.SingleToUInt32Bits(db));

    /// <summary>Queues the reply to a read of the command: the parameter, then its raw value.</summary>
    private void ReplyRaw(uint param, uint raw)
    {
        var payload = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(payload, param);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(4), raw);

        int inner = 2 + payload.Length;
        var message = new byte[4 + inner];
        message[0] = Frames.RaceStart;
        message[1] = Frames.RaceReply;
        message[2] = (byte)(inner & 0xFF);
        message[3] = (byte)(inner >> 8);
        message[4] = (byte)(LoudnessBoost.CommandId & 0xFF);
        message[5] = (byte)(LoudnessBoost.CommandId >> 8);
        payload.CopyTo(message, 6);
        Fragment(message);
    }

    // -- flash reads (RACE command 0x1680) ------------------------------------

    private static bool IsFlashRead(byte[] frame) =>
        frame.Length >= 15 && frame[0] == Frames.OutReportId
        && frame[3] == Frames.RaceStart && frame[4] == Frames.RaceCommand
        && (frame[7] | (frame[8] << 8)) == FlashRead.CommandId;

    /// <summary>Queues the headset's answer to a flash or RAM read, from <see cref="Flash"/> or the live Bluetooth state byte.</summary>
    private void ReplyFlash(byte[] frame)
    {
        if (_atlas || !_on) return;
        int address = BinaryPrimitives.ReadInt32LittleEndian(frame.AsSpan(11, 4));
        if (address == BluetoothControl.StateAddress)
        {
            Fragment(FlashRead.Reply(address, [_bluetoothState, 0, 0, 0]));
            return;
        }
        Fragment(FlashRead.Reply(address, Flash.Word(address)));
    }

    // -- transmitter flash reads (RACE command 0x0201) -----------------------

    private static bool IsTransmitterFlashRead(byte[] frame) =>
        frame.Length >= 15 && frame[0] == Frames.OutReportId
        && frame[3] == Frames.RaceStart && frame[4] == Frames.RaceCommand
        && (frame[7] | (frame[8] << 8)) == FlashRead.TransmitterCommandId;

    /// <summary>Queues the transmitter's answer to a flash read, from <see cref="Flash"/>.</summary>
    /// <remarks>The transmitter answers itself even while the headset is off.</remarks>
    private void ReplyTransmitterFlash(byte[] frame)
    {
        if (_atlas || _product != DockProduct) return;
        int address = BinaryPrimitives.ReadInt32LittleEndian(frame.AsSpan(10, 4));
        Fragment(FlashRead.TransmitterReply(address, Flash.Word(address)));
    }

    // -- Bluetooth partner relay (RACE 0x0D00 and 0x0D01 -> slave 0x0F92) ----

    private static bool IsBluetoothPartnerCheck(byte[] frame) =>
        frame.Length >= 9 && frame[0] == Frames.OutReportId
        && frame[3] == Frames.RaceStart && frame[4] == Frames.RaceCommand
        && (frame[7] | (frame[8] << 8)) == BluetoothControl.PartnerCheckCommandId;

    private void ReplyBluetoothPartner()
    {
        if (_atlas || _unknown || !_on) return;
        Fragment(BluetoothPartnerReachable
            ? BluetoothControl.PartnerCheckReply()
            : BluetoothControl.PartnerCheckReply(status: 0x01, destination: 0x00));
    }

    private static bool IsBluetoothPartnerRelay(byte[] frame) =>
        frame.Length >= 9 && frame[0] == Frames.OutReportId
        && frame[3] == Frames.RaceStart && frame[4] == Frames.RaceCommand
        && (frame[7] | (frame[8] << 8)) == BluetoothControl.PartnerRelayCommandId;

    private void ReplyBluetoothRelay(byte[] frame)
    {
        if (_atlas || _unknown || !_on) return;
        int outerLen = BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(5, 2));
        int payloadLen = outerLen - 2;
        if (payloadLen < 8 || 9 + payloadLen > frame.Length)
        {
            Refuse(frame, "malformed partner relay frame");
            return;
        }

        var payload = frame.AsSpan(9, payloadLen);
        if (payload[0] != 0x00 || payload[1] != 0x00)
        {
            Refuse(frame, "unexpected partner relay destination prefix");
            return;
        }

        var inner = payload[2..];
        if (inner.Length < 6 || inner[0] != Frames.RaceStart || inner[1] != Frames.RaceCommand)
        {
            Refuse(frame, "malformed inner RACE frame in partner relay");
            return;
        }

        int innerLen = BinaryPrimitives.ReadUInt16LittleEndian(inner[2..4]);
        ushort innerCmd = BinaryPrimitives.ReadUInt16LittleEndian(inner[4..6]);
        if (innerLen + 4 != inner.Length || innerCmd != BluetoothControl.SlaveAtciCommandId)
        {
            Refuse(frame, $"unexpected inner RACE command 0x{innerCmd:X4} in partner relay");
            return;
        }

        string at = Encoding.ASCII.GetString(inner[6..]);
        if (at.Contains('\r') || at.Contains('\n') || !BluetoothControl.TryParseAtCommand(at, out var command))
        {
            Refuse(frame, $"not an allowlisted Bluetooth AT command: {at}");
            return;
        }

        if (!BluetoothPartnerReachable)
        {
            Fragment(BluetoothControl.CommandReply(0x01));
            return;
        }

        switch (command)
        {
            case BluetoothCommand.Off:
                _bluetoothState = 0x00;
                _bluetoothDiscoverable = false;
                if (_values.TryGetValue(LinkState.Key, out string? rawLink) && int.TryParse(rawLink, CultureInfo.InvariantCulture, out int link))
                    _values[LinkState.Key] = (link & ~1).ToString(CultureInfo.InvariantCulture);
                break;
            case BluetoothCommand.On:
                _bluetoothState = 0x01;
                _bluetoothDiscoverable = false;
                break;
            case BluetoothCommand.StartPairing:
                _bluetoothDiscoverable = true;
                if (_bluetoothState == 0x01) _bluetoothState = 0x02;
                break;
            case BluetoothCommand.StopPairing:
                _bluetoothDiscoverable = false;
                if (_bluetoothState == 0x02) _bluetoothState = 0x01;
                break;
        }

        Fragment(BluetoothControl.CommandReply(0x00));
    }

    // -- the transmitter's light (a RACE command the transmitter answers) -----

    /// <summary>Whether a frame is the read of the transmitter's light level; see <see cref="TransmitterLight"/>.</summary>
    private static bool IsLightRead(byte[] frame) => frame.AsSpan().StartsWith(TransmitterLight.ReadFrame);

    /// <summary>Whether a frame is a direct transmitter link check; see <see cref="LinkInquiry"/>.</summary>
    private static bool IsLinkInquiry(byte[] frame) => frame.AsSpan().StartsWith(LinkInquiry.Frame);

    /// <summary>Queues the transmitter's answer to a link check, whether or not the headset is on.</summary>
    private void ReplyLinkState()
    {
        var message = new byte[] { Frames.RaceStart, Frames.RaceReply, 3, 0, 0x31, 0x99, _on ? (byte)1 : (byte)0 };
        Fragment(message);
    }

    /// <summary>Queues the transmitter's answer to a light read: the level it shows, as a little-endian number.</summary>
    /// <remarks>The transmitter answers itself, so it does whether or not the headset is on.</remarks>
    private void ReplyLight()
    {
        int level = int.Parse(_values[0x430], CultureInfo.InvariantCulture);
        var message = new byte[] { Frames.RaceStart, Frames.RaceReply, 6, 0, 0x06, 0x00, (byte)level, 0, 0, 0 };
        Fragment(message);
    }

    private static bool IsInputsRead(byte[] frame) =>
        frame.AsSpan().StartsWith(HeadsetInputs.ReadFrame(true)) || frame.AsSpan().StartsWith(HeadsetInputs.ReadFrame(false));

    /// <summary>Queues the headset's answer to a read of its inputs: no presses yet and every wheel at rest.</summary>
    private void ReplyInputs()
    {
        if (!_on) return;
        var message = new byte[4 + 18];
        new byte[] { Frames.RaceStart, Frames.RaceReply, 18, 0, 0x00, 0x00 }.CopyTo(message, 0);
        Fragment(message);
    }
}
