using System.Buffers.Binary;
using System.Text;
using Neap.Core.Firmware;
using Neap.Core.Protocol;

namespace Neap.Core.Settings;

/// <summary>Live Bluetooth state read from the Stealth Pro II's master RAM mirror.</summary>
public enum LiveBluetoothState
{
    /// <summary>The byte read back was not one of the known states.</summary>
    Unknown,
    /// <summary>Bluetooth radio is off (standby; 2.4 GHz stays active).</summary>
    Off,
    /// <summary>Bluetooth radio is on and idle.</summary>
    On,
    /// <summary>Bluetooth is in pairing (discoverable) mode.</summary>
    Pairing,
    /// <summary>Bluetooth is connected to a device (idle or streaming audio).</summary>
    Connected,
}

/// <summary>Allowlisted volatile Bluetooth actions relayed to the Stealth Pro II's slave chip.</summary>
public enum BluetoothCommand
{
    /// <summary>Turn Bluetooth off while keeping 2.4 GHz and headset settings alive.</summary>
    Off,
    /// <summary>Turn Bluetooth back on.</summary>
    On,
    /// <summary>Enter Bluetooth pairing mode without dropping an existing connection.</summary>
    StartPairing,
    /// <summary>Leave Bluetooth pairing mode without dropping an existing connection.</summary>
    StopPairing,
}

/// <summary>What status label the Bluetooth card should show.</summary>
public enum BluetoothDisplayStatus
{
    Unknown,
    Off,
    On,
    Pairing,
    Connected,
    ConnectedPairing,
    NotConnected,
    InUse,
    NotInUse,
}

/// <summary>What the Device page's Bluetooth card should show for the current headset state.</summary>
public sealed record BluetoothCardState(
    BluetoothDisplayStatus Status,
    bool HighlightStatus,
    bool ShowControls,
    bool IsBluetoothOn,
    bool ShowPairingButton,
    bool IsPairingActive,
    bool ControlsEnabled,
    bool ShowError);

/// <summary>
/// Stealth Pro II live Bluetooth state and volatile control commands over RACE:
/// reads slave state from master RAM via 0x1680 and relays allowlisted ATCI
/// commands to the slave chip via 0x0D00 / 0x0D01 -> 0x0F92.
/// </summary>
/// <remarks>
/// <para>
/// CoAP key 0x290 reports 2 for both Bluetooth off and Bluetooth on/idle, so
/// master RAM address 0x1423ebf0 is read via RACE 0x1680 to distinguish them.
/// </para>
/// <para>
/// Commands are relayed through master RACE 0x0D01 (standard 05 5A header,
/// HID relay bit 0x80 when going through a dock or transmitter) wrapping an
/// inner slave RACE 0x0F92 ATCI frame with no trailing CR or LF. All commands
/// are volatile: Bluetooth turns back on when the headset restarts.
/// </para>
/// </remarks>
public static class BluetoothControl
{
    /// <summary>Master RAM address mirroring the slave chip's live Bluetooth state byte.</summary>
    public const int StateAddress = 0x1423ebf0;

    /// <summary>RACE command id that checks whether the slave partner chip is reachable (0x0D00).</summary>
    public const ushort PartnerCheckCommandId = 0x0D00;

    /// <summary>RACE command id that relays an inner RACE frame to the slave partner chip (0x0D01).</summary>
    public const ushort PartnerRelayCommandId = 0x0D01;

    /// <summary>Inner slave RACE command id for the ATCI command bridge (0x0F92).</summary>
    public const ushort SlaveAtciCommandId = 0x0F92;

    /// <summary>Partner destination byte returned by 0x0D00 when the slave chip is reachable.</summary>
    public const byte PartnerDestination = 0x02;

    /// <summary>What a recording calls a Bluetooth control command, which no setting key holds.</summary>
    public const string WriteName = "bluetooth_control";

    /// <summary>Interprets the raw byte read from <see cref="StateAddress"/>.</summary>
    public static LiveBluetoothState ParseState(byte raw) => raw switch
    {
        0x00 => LiveBluetoothState.Off,
        0x01 => LiveBluetoothState.On,
        0x02 => LiveBluetoothState.Pairing,
        0x03 or 0x18 => LiveBluetoothState.Connected,
        _ => LiveBluetoothState.Unknown,
    };

    /// <summary>A frame that reads the live Bluetooth state word from master RAM via RACE 0x1680.</summary>
    public static byte[] StateReadFrame(bool relayThroughBase) =>
        FlashRead.ReadFrame(StateAddress, relayThroughBase);

    /// <summary>The live Bluetooth state and raw byte in a RACE 0x1680 reply, or null when the report is not that reply.</summary>
    public static (LiveBluetoothState State, byte Raw)? StateInReply(ReadOnlySpan<byte> report)
    {
        if (FlashRead.WordInReply(report, StateAddress) is not uint word) return null;
        byte raw = (byte)(word & 0xFF);
        return (ParseState(raw), raw);
    }

    /// <summary>A frame that checks whether the slave partner chip is reachable (RACE 0x0D00).</summary>
    public static byte[] PartnerCheckFrame(bool relayThroughBase) =>
        Frames.Command(PartnerCheckCommandId, [], relayThroughBase);

    /// <summary>
    /// Whether a RACE 0x0D00 reply reports the slave partner as reachable, or
    /// null when the report is not a 0x0D00 reply.
    /// </summary>
    public static bool? PartnerReachableInReply(ReadOnlySpan<byte> report)
    {
        var payload = Frames.CommandReply(report, PartnerCheckCommandId);
        if (payload.Length == 0) return null;
        return payload.Length >= 2 && payload[0] == 0x00 && payload[1] == PartnerDestination;
    }

    /// <summary>The reply the headset gives to a RACE 0x0D00 partner check.</summary>
    public static byte[] PartnerCheckReply(byte status = 0x00, byte destination = PartnerDestination) =>
        [Frames.RaceStart, Frames.RaceReply, 0x04, 0x00, 0x00, 0x0D, status, destination];

    /// <summary>The allowlisted AT command string for a Bluetooth action, with no trailing CR or LF.</summary>
    public static string AtCommand(BluetoothCommand command) => command switch
    {
        BluetoothCommand.Off => "AT+BTCMIT=BT_STANDBY",
        BluetoothCommand.On => "AT+BTCMIT=BT_ACTIVE",
        BluetoothCommand.StartPairing => "AT+BTCMIT=DSC",
        BluetoothCommand.StopPairing => "AT+BTCMIT=EXIT-DSC",
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "not an allowlisted Bluetooth command"),
    };

    /// <summary>Matches an AT command string against the allowlist.</summary>
    public static bool TryParseAtCommand(string text, out BluetoothCommand command)
    {
        switch (text)
        {
            case "AT+BTCMIT=BT_STANDBY":
                command = BluetoothCommand.Off;
                return true;
            case "AT+BTCMIT=BT_ACTIVE":
                command = BluetoothCommand.On;
                return true;
            case "AT+BTCMIT=DSC":
                command = BluetoothCommand.StartPairing;
                return true;
            case "AT+BTCMIT=EXIT-DSC":
                command = BluetoothCommand.StopPairing;
                return true;
            default:
                command = default;
                return false;
        }
    }

    /// <summary>The inner slave RACE 0x0F92 ATCI frame for an allowlisted command.</summary>
    public static byte[] SlaveAtciFrame(BluetoothCommand command)
    {
        var ascii = Encoding.ASCII.GetBytes(AtCommand(command));
        int innerLen = 2 + ascii.Length;
        var frame = new byte[4 + innerLen];
        frame[0] = Frames.RaceStart;
        frame[1] = Frames.RaceCommand;
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), (ushort)innerLen);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(4), SlaveAtciCommandId);
        ascii.CopyTo(frame, 6);
        return frame;
    }

    /// <summary>A HID output report wrapping an allowlisted slave ATCI command in RACE 0x0D01.</summary>
    public static byte[] CommandFrame(BluetoothCommand command, bool relayThroughBase)
    {
        var inner = SlaveAtciFrame(command);
        var payload = new byte[2 + inner.Length];
        inner.CopyTo(payload, 2);
        return Frames.Command(PartnerRelayCommandId, payload, relayThroughBase);
    }

    /// <summary>
    /// The status byte from a RACE 0x0D01 reply (0x00 means queued to the slave),
    /// or null when the report is not a 0x0D01 reply.
    /// </summary>
    public static byte? CommandStatusInReply(ReadOnlySpan<byte> report)
    {
        var payload = Frames.CommandReply(report, PartnerRelayCommandId);
        return payload.Length >= 1 ? payload[0] : null;
    }

    /// <summary>The reply the headset gives to a RACE 0x0D01 partner relay command.</summary>
    public static byte[] CommandReply(byte status = 0x00) =>
        [Frames.RaceStart, Frames.RaceReply, 0x03, 0x00, 0x01, 0x0D, status];

    /// <summary>How long the headset stays discoverable before exiting pairing mode on its own.</summary>
    public static readonly TimeSpan PairingTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Whether Neap should clear its active pairing indicator after a live
    /// Bluetooth state refresh or timeout.
    /// </summary>
    public static bool ShouldClearPairing(LiveBluetoothState previous, LiveBluetoothState current, TimeSpan elapsed)
    {
        if (current == LiveBluetoothState.Off) return true;
        if (previous == LiveBluetoothState.Pairing && current is LiveBluetoothState.Connected or LiveBluetoothState.On) return true;
        return elapsed >= PairingTimeout;
    }

    /// <summary>Decides what the Device page's Bluetooth card displays.</summary>
    public static BluetoothCardState Decide(
        HeadsetModel? model,
        LiveBluetoothState? liveState,
        bool partnerReachable,
        bool pairingRequested,
        int? linkStateValue,
        bool readOnly,
        bool busy,
        bool failed)
    {
        bool canControl = model is { HasBluetoothControl: true }
            && liveState is not null and not LiveBluetoothState.Unknown
            && partnerReachable
            && !readOnly;

        if (liveState is { } live and not LiveBluetoothState.Unknown)
        {
            bool isOn = live != LiveBluetoothState.Off;
            bool isPairing = live == LiveBluetoothState.Pairing || (pairingRequested && isOn);
            var status = (live, isPairing) switch
            {
                (LiveBluetoothState.Off, _) => BluetoothDisplayStatus.Off,
                (LiveBluetoothState.Connected, true) => BluetoothDisplayStatus.ConnectedPairing,
                (LiveBluetoothState.Connected, false) => BluetoothDisplayStatus.Connected,
                (_, true) => BluetoothDisplayStatus.Pairing,
                (LiveBluetoothState.On, false) => BluetoothDisplayStatus.On,
                _ => BluetoothDisplayStatus.Unknown,
            };
            bool highlight = live == LiveBluetoothState.Connected || isPairing;
            return new BluetoothCardState(
                Status: status,
                HighlightStatus: highlight,
                ShowControls: canControl,
                IsBluetoothOn: isOn,
                ShowPairingButton: canControl && isOn,
                IsPairingActive: isPairing,
                ControlsEnabled: canControl && !busy,
                ShowError: canControl && failed);
        }

        var fallback = linkStateValue is int link
            ? LinkState.BluetoothOf(model, link) switch
            {
                BluetoothState.Connected => BluetoothDisplayStatus.Connected,
                BluetoothState.InUse => BluetoothDisplayStatus.InUse,
                BluetoothState.NotInUse => BluetoothDisplayStatus.NotInUse,
                _ => BluetoothDisplayStatus.NotConnected,
            }
            : BluetoothDisplayStatus.Unknown;

        return new BluetoothCardState(
            Status: fallback,
            HighlightStatus: false,
            ShowControls: false,
            IsBluetoothOn: false,
            ShowPairingButton: false,
            IsPairingActive: false,
            ControlsEnabled: false,
            ShowError: false);
    }
}
