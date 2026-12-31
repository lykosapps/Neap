using System.Globalization;
using System.Text.Json;
using Neap.Core;
using Neap.Core.Audio;
using Neap.Core.Hid;
using Neap.Core.Presets;
using Neap.Core.Settings;

namespace Neap.Services;

public sealed partial class HeadsetService : IDisposable
{
    /// <summary>
    /// Sets the headset's level before its equaliser (Pre-gain), in decibels
    /// from stock, and confirms it with a read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The headset sends no reply to the set, so the level shows at once at the
    /// asked value and is then corrected to whatever the headset reports. Does
    /// nothing useful on a headset where <see cref="Loudness"/> is unavailable;
    /// the control is hidden there.
    /// </para>
    /// <para>
    /// Each set and its read-back take most of a second through the dock, so a
    /// slider dragged across several steps would queue a round trip per step,
    /// and each late confirmation would pull the slider back to a step it had
    /// passed. Only the latest level is ever waiting to be sent, and a read-back
    /// is dropped when a newer level is already waiting.
    /// </para>
    /// </remarks>
    public void SetLoudnessBoost(float boostDb)
    {
        float level = LoudnessBoost.LevelForBoost(boostDb);
        FileLoudness(new LoudnessReading(true, level));
        _loudnessWanted = level;
        if (Interlocked.Exchange(ref _loudnessQueued, 1) == 1) return;

        var job = Post(client =>
        {
            Interlocked.Exchange(ref _loudnessQueued, 0);
            float latest = _loudnessWanted;
            client.SetLoudness(latest);
            if (client.ReadLoudness() is { } confirmed && Volatile.Read(ref _loudnessQueued) == 0)
                FileLoudness(new LoudnessReading(true, confirmed));
            return true;
        });

        // A job failed before it ran never clears its own mark, which would stop
        // every later change; clear it here.
        job.ContinueWith(failed =>
        {
            Interlocked.Exchange(ref _loudnessQueued, 0);
            if (failed.Exception?.GetBaseException() is { } ex) NoteFault("set loudness", ex);
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>The latest loudness level asked for, waiting to be sent.</summary>
    private volatile float _loudnessWanted;

    /// <summary>1 while a loudness change is waiting to be sent.</summary>
    private int _loudnessQueued;

    /// <summary>Reads the transmitter's light level on connect, on a headset that never answers for it; see <see cref="HeadsetModel.LightReadFromTransmitter"/>.</summary>
    /// <remarks>Filed as the headset's own key for the light, so it shows where a reported level would, and is said in the log when it gives none.</remarks>
    private void ProbeLight(HeadsetClient client)
    {
        if (Model?.LightReadFromTransmitter is not { } key) return;
        int? level;
        try { level = client.ReadTransmitterLight(TimeSpan.FromMilliseconds(500)); }
        catch (Exception) { level = null; }
        if (level is null)
        {
            AppLog.Write("headset: the transmitter gave no light level when asked");
            return;
        }
        Merge(new Dictionary<string, JsonElement>
        {
            [Hex(key)] = JsonSerializer.SerializeToElement(level.Value.ToString(CultureInfo.InvariantCulture)),
        }, authoritative: true);
    }

    /// <summary>Says in the log, on connect, the gain the headset stores for mic monitoring, on a headset where a level can be accepted and change nothing; see <see cref="HeadsetModel.ReadsMonitoringBack"/>.</summary>
    /// <remarks>
    /// Once per connect only. A RACE request in the steady loop competes with
    /// the heartbeat, which the headset drops when asked too often.
    /// </remarks>
    private void ReadMonitoringBack(HeadsetClient client)
    {
        if (Model is not { ReadsMonitoringBack: true }) return;
        float? stored;
        try { stored = client.ReadSidetone(TimeSpan.FromMilliseconds(500)); }
        catch (Exception) { stored = null; }
        AppLog.Write(stored is float db
            ? string.Create(CultureInfo.InvariantCulture, $"mic monitoring: at connect, the headset stores {db:0.0} dB")
            : "mic monitoring: at connect, the headset gave no reading of the gain it stores");
    }

    /// <summary>Writes in the log, on connect, what the headset's first and sixth game bands hold, on a headset that asks for it; see <see cref="HeadsetModel.LogsParametricBands"/>.</summary>
    private void LogParametricBands(HeadsetClient client)
    {
        if (Model is not { LogsParametricBands: true }) return;
        string Read(int band, BandParameter parameter)
        {
            double? value;
            try { value = client.ReadBand(band, parameter) ?? client.ReadBand(band, parameter); }
            catch (Exception) { value = null; }
            return value?.ToString("0.###", CultureInfo.InvariantCulture) ?? "no reading";
        }
        AppLog.Write($"parametric: band 1 reads {Read(0, BandParameter.Frequency)} Hz, width {Read(0, BandParameter.Q)}, filter {Read(0, BandParameter.Type)}; band 6 reads {Read(5, BandParameter.Frequency)} Hz; nothing is changed");
    }

    /// <summary>Writes in the log, on connect, what the headset's buttons and switches have done, on a headset that keeps it; see <see cref="HeadsetModel.LogsInputs"/>.</summary>
    /// <remarks>
    /// Once per connect only. Read after every report, it asks the headset
    /// several times a second, and the headset then drops the heartbeat often
    /// enough to read as not connected.
    /// </remarks>
    private void LogInputs(HeadsetClient client)
    {
        if (Model is not { LogsInputs: true }) return;
        InputReading? reading;
        try { reading = client.ReadInputs(TimeSpan.FromMilliseconds(500)); }
        catch (Exception) { reading = null; }
        if (reading is not { } r)
        {
            AppLog.Write("inputs: the headset gave no reading of its buttons and switches");
            return;
        }
        var said = HeadsetInputs.Describe(r.Flags);
        AppLog.Write(string.Create(CultureInfo.InvariantCulture,
            $"inputs: flags 0x{r.Flags:x8} ({(said.Count == 0 ? "nothing yet" : string.Join(", ", said))}); wheels {r.Wheel0}, {r.Wheel1}, {r.Wheel2}"));
    }

    private void SyncSwarmActive(HeadsetClient client, int? dialOverride = null)
    {
        if (_readOnly) return;
        int? want = SwarmChatWheel.DesiredFlag(
            Model,
            dialOverride ?? NumberByKey(SwarmChatWheel.DialFunctionKey),
            NumberByKey(SwarmChatWheel.FlagKey));
        if (want is not { } flag) return;
        WriteSwarmActive(client, flag);
    }

    private void WriteSwarmActive(HeadsetClient client, int value)
    {
        try
        {
            client.Set(SwarmChatWheel.FlagKey, value);
        }
        catch (Exception ex) when (ex is not TransportException)
        {
            NoteFault("write 0x500", ex);
            return;
        }
        _values[SwarmFlagHex] = JsonSerializer.SerializeToElement(value);
        _owned.Release(SwarmFlagHex);
        _swarmActiveRaised = value == 1;
        AppLog.Write(value == 1
            ? "headset: enabled SwarmActive (0x500 = 1) for lower-dial game/chat mix"
            : "headset: cleared SwarmActive (0x500 = 0)");
    }

    private void ReleaseSwarmActive(HeadsetClient? client)
    {
        if (client is null || _readOnly) return;
        if (!SwarmChatWheel.ShouldClearOnRelease(Model, NumberByKey(SwarmChatWheel.FlagKey), _swarmActiveRaised)) return;
        try
        {
            client.Set(SwarmChatWheel.FlagKey, 0);
            _values[SwarmFlagHex] = JsonSerializer.SerializeToElement(0);
            _owned.Release(SwarmFlagHex);
            _swarmActiveRaised = false;
            AppLog.Write("headset: cleared SwarmActive (0x500 = 0) on release");
        }
        catch (Exception ex)
        {
            AppLog.Write($"headset: could not clear SwarmActive (0x500) on release: {ex.Message}");
            _swarmActiveRaised = false;
        }
    }

    /// <summary>Reads the loudness level on connect and files it, hiding the feature when the headset does not answer.</summary>
    /// <remarks>Only a headset whose model has the boost is asked; any other is not sent the command at all.</remarks>
    private void ProbeLoudness(HeadsetClient client)
    {
        if (Model is not { HasLoudnessBoost: true })
        {
            FileLoudness(new LoudnessReading(false, 0f));
            return;
        }
        float? db;
        try { db = client.ReadLoudness(TimeSpan.FromMilliseconds(500)); }
        catch (Exception) { db = null; }
        FileLoudness(db is { } level ? new LoudnessReading(true, level) : new LoudnessReading(false, 0f));
    }

    /// <summary>Files a loudness reading and tells the UI, only when it changed.</summary>
    private void FileLoudness(LoudnessReading? reading)
    {
        if (_loudness == reading) return;
        _loudness = reading;
        if (reading is { Available: true } r)
            AppLog.Write($"loudness: level {r.LevelDb.ToString("0.#", CultureInfo.InvariantCulture)} dB");
        else if (reading is not null)
            AppLog.Write("loudness: not available on this headset");
        _ui.Post(() => LoudnessChanged?.Invoke());
    }

    private long _pairingStartedAt;

    /// <summary>Reads the live Bluetooth state and partner reachability on connect for models that support Bluetooth control.</summary>
    private void ProbeBluetooth(HeadsetClient client)
    {
        _pairingStartedAt = 0;
        if (Model is not { HasBluetoothControl: true })
        {
            FileBluetooth(null);
            return;
        }

        (LiveBluetoothState State, byte Raw)? read = null;
        for (int attempt = 0; attempt < 2 && read is null; attempt++)
        {
            try { read = client.ReadBluetoothState(TimeSpan.FromMilliseconds(700)); }
            catch (Exception ex)
            {
                AppLog.Write($"bluetooth: failed reading live state at 0x{BluetoothControl.StateAddress:x8}: {ex.Message}");
                FileBluetooth(null);
                return;
            }
        }

        if (read is not { } stateRead)
        {
            AppLog.Write($"bluetooth: no reply reading live state at 0x{BluetoothControl.StateAddress:x8}");
            FileBluetooth(null);
            return;
        }

        if (stateRead.State == LiveBluetoothState.Unknown)
        {
            AppLog.Write($"bluetooth: unparsed live state byte 0x{stateRead.Raw:x2} at 0x{BluetoothControl.StateAddress:x8}");
            FileBluetooth(new BluetoothReading(LiveBluetoothState.Unknown, false, false, false, false));
            return;
        }

        bool? partner = null;
        for (int attempt = 0; attempt < 2 && partner is null; attempt++)
        {
            try { partner = client.CheckBluetoothPartner(TimeSpan.FromMilliseconds(700)); }
            catch (Exception ex)
            {
                AppLog.Write($"bluetooth: partner check (0x0D00) failed: {ex.Message}");
                partner = null;
                break;
            }
        }

        if (partner != true)
            AppLog.Write(partner is null
                ? "bluetooth: no reply to partner check (0x0D00); Bluetooth controls hidden"
                : "bluetooth: partner chip reported unreachable (0x0D00); Bluetooth controls hidden");

        FileBluetooth(new BluetoothReading(stateRead.State, partner == true, PairingRequested: false, Busy: false, Failed: false));
    }

    /// <summary>Refreshes the live Bluetooth state byte after a 0x290 change or while pairing is active.</summary>
    private void RefreshBluetooth(HeadsetClient client)
    {
        if (Model is not { HasBluetoothControl: true } || _bluetooth is not { } current || current.Busy) return;

        (LiveBluetoothState State, byte Raw)? read;
        try { read = client.ReadBluetoothState(TimeSpan.FromMilliseconds(500)); }
        catch (Exception) { return; }

        if (read is not { } stateRead)
        {
            AppLog.Write($"bluetooth: no reply refreshing live state at 0x{BluetoothControl.StateAddress:x8}");
            return;
        }

        if (stateRead.State == LiveBluetoothState.Unknown)
        {
            AppLog.Write($"bluetooth: unparsed live state byte 0x{stateRead.Raw:x2} at 0x{BluetoothControl.StateAddress:x8}");
            return;
        }

        bool pairing = current.PairingRequested;
        if (pairing)
        {
            var elapsed = _pairingStartedAt == 0 ? TimeSpan.Zero : System.Diagnostics.Stopwatch.GetElapsedTime(_pairingStartedAt);
            if (BluetoothControl.ShouldClearPairing(current.State, stateRead.State, elapsed))
            {
                pairing = false;
                _pairingStartedAt = 0;
            }
        }

        FileBluetooth(current with { State = stateRead.State, PairingRequested = pairing, Failed = false });
    }

    /// <summary>Turns Bluetooth on or off on Stealth Pro II (volatile; turns back on when the headset restarts).</summary>
    public void SetBluetoothEnabled(bool enabled)
    {
        if (_bluetooth is not { PartnerReachable: true, Busy: false } current || _readOnly) return;
        _pairingStartedAt = 0;
        FileBluetooth(current with { Busy = true, Failed = false });

        var command = enabled ? BluetoothCommand.On : BluetoothCommand.Off;
        var job = Post(client =>
        {
            byte? status = client.SendBluetoothCommand(command);
            if (status != 0x00)
            {
                AppLog.Write(status is null
                    ? $"bluetooth: {BluetoothControl.AtCommand(command)} received no reply"
                    : $"bluetooth: {BluetoothControl.AtCommand(command)} rejected with status 0x{status.Value:x2}");
                FileBluetooth(current with { Busy = false, Failed = true });
                return false;
            }

            // Poll briefly so the slave finishes transitioning before we settle the UI state.
            var settled = current.State;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (client.ReadBluetoothState(TimeSpan.FromMilliseconds(500)) is { } read && read.State != LiveBluetoothState.Unknown)
                {
                    settled = read.State;
                    bool reached = enabled ? settled != LiveBluetoothState.Off : settled == LiveBluetoothState.Off;
                    if (reached) break;
                }
                Thread.Sleep(400);
            }

            FileBluetooth(new BluetoothReading(settled, PartnerReachable: true, PairingRequested: false, Busy: false, Failed: false));
            return true;
        });

        job.ContinueWith(failed =>
        {
            if (failed.Exception?.GetBaseException() is { } ex) NoteFault("set bluetooth", ex);
            if (_bluetooth is { Busy: true } stuck) FileBluetooth(stuck with { Busy = false, Failed = true });
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>Starts or stops Bluetooth pairing mode on Stealth Pro II without dropping an existing connection.</summary>
    public void SetBluetoothPairing(bool start)
    {
        if (_bluetooth is not { PartnerReachable: true, Busy: false } current || _readOnly) return;
        FileBluetooth(current with { Busy = true, Failed = false });

        var command = start ? BluetoothCommand.StartPairing : BluetoothCommand.StopPairing;
        var job = Post(client =>
        {
            byte? status = client.SendBluetoothCommand(command);
            if (status != 0x00)
            {
                AppLog.Write(status is null
                    ? $"bluetooth: {BluetoothControl.AtCommand(command)} received no reply"
                    : $"bluetooth: {BluetoothControl.AtCommand(command)} rejected with status 0x{status.Value:x2}");
                FileBluetooth(current with { Busy = false, Failed = true });
                return false;
            }

            var settled = current.State;
            if (client.ReadBluetoothState(TimeSpan.FromMilliseconds(500)) is { } read && read.State != LiveBluetoothState.Unknown)
                settled = read.State;

            _pairingStartedAt = start ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            FileBluetooth(new BluetoothReading(settled, PartnerReachable: true, PairingRequested: start, Busy: false, Failed: false));
            return true;
        });

        job.ContinueWith(failed =>
        {
            if (failed.Exception?.GetBaseException() is { } ex) NoteFault("set bluetooth pairing", ex);
            if (_bluetooth is { Busy: true } stuck) FileBluetooth(stuck with { Busy = false, Failed = true });
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>Files a Bluetooth reading and tells the UI, only when it changed.</summary>
    private void FileBluetooth(BluetoothReading? reading)
    {
        if (_bluetooth == reading) return;
        _bluetooth = reading;
        if (reading is null) _pairingStartedAt = 0;
        else
            AppLog.Write($"bluetooth: state {reading.State}, partner {(reading.PartnerReachable ? "reachable" : "unreachable")}, pairing {(reading.PairingRequested ? "requested" : "idle")}");
        _ui.Post(() => BluetoothChanged?.Invoke());
    }
}

/// <summary>Live Bluetooth state and control availability for the connected headset.</summary>
public sealed record BluetoothReading(
    LiveBluetoothState State,
    bool PartnerReachable,
    bool PairingRequested,
    bool Busy,
    bool Failed);
