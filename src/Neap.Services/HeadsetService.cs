using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Neap.Core;
using Neap.Core.Audio;
using Neap.Core.Connection;
using Neap.Core.Hid;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Services;

/// <summary>Work asked of the headset while nothing is answering for it.</summary>
public sealed class HeadsetUnavailableException(string message) : Exception(message);

/// <summary>
/// The one thing in the app that talks to the headset: it owns the connection,
/// reads the headset's notifications, runs queued requests and tracks the link.
/// </summary>
/// <remarks>
/// <para>
/// One thread owns the HID handle. The protocol is request/response over a
/// single report pair with no request ids to match on, so two callers
/// interleaving would read each other's replies. Every read, write and
/// inventory call is queued onto the owner thread.
/// </para>
/// <para>
/// A standing reader replaces polling. The headset pushes notifications when
/// anything changes on the hardware (the chat wheel, the mode button, the boom
/// arm, battery), so reading continuously keeps the whole UI current. A full
/// read costs about 1.2 seconds because each of the twelve categories waits on
/// the device, so it is done once at connect and on an explicit refresh only.
/// </para>
/// <para>
/// Values the person is touching are theirs. Moving a slider writes
/// immediately, but the headset's own notification for that value arrives a
/// moment later carrying whatever it had before. Without an ownership window
/// the control jumps backwards under the finger.
/// </para>
/// </remarks>
public sealed partial class HeadsetService : IDisposable
{
    /// <summary>How long a value the person just set is theirs, not the headset's.</summary>
    private static readonly TimeSpan OwnershipWindow = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// Shortest gap between two change notifications to the UI. Notifications
    /// arrive in bursts, and redrawing once per value is wasted work.
    /// </summary>
    private static readonly TimeSpan CoalesceWindow = TimeSpan.FromMilliseconds(60);

    /// <summary>Closest together two writes to the same key are allowed to be.</summary>
    private const int WriteGapMs = 30;

    /// <summary>
    /// How often to ask the headset whether it is still there.
    /// <see cref="BeatWindow"/> is how long to wait for the answer.
    /// </summary>
    /// <remarks>
    /// A category read returns the moment that category replies, so a live
    /// headset costs a few milliseconds. Only a silent one costs the whole
    /// window, and then there is nothing else to do.
    /// </remarks>
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(8);

    private static readonly TimeSpan BeatWindow = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// How often to ask a wireless transmitter directly whether the headset is
    /// still linked; <see cref="LinkCheckWindow"/> is how long to wait.
    /// </summary>
    /// <remarks>
    /// The transmitter answers this itself in a few milliseconds, so power-off
    /// is noticed well before two missed heartbeats. A transmitter that does
    /// not answer, disagrees with the headset, or sends something unreadable
    /// drops back to the heartbeat.
    /// </remarks>
    private static readonly TimeSpan LinkCheckEvery = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan LinkCheckWindow = TimeSpan.FromMilliseconds(250);

    private static long LinkCheckTicks => (long)(LinkCheckEvery.TotalSeconds * Stopwatch.Frequency);

    /// <summary>How often to ask for the values the headset may not announce, one category each time.</summary>
    /// <remarks>
    /// Through the USB Transmitter the headset says nothing when the boom arm
    /// moves or the Mode button is pressed, though it answers correctly when
    /// asked (measured on a Steam Deck). Asking the microphone and the noise
    /// categories in turn keeps both within a second, which a press of the Mode
    /// button needs: the noise service answers it by setting the third mode, and
    /// a press answered seconds late feels broken. It is the service's
    /// job, not a screen's, so the answer is current whichever screen shows
    /// it, or none does.
    /// </remarks>
    private static readonly TimeSpan WatchEvery = TimeSpan.FromMilliseconds(350);

    private static readonly string[] Watched = ["SAF", "Mic"];

    /// <summary>A group to read at the next watch, ahead of <see cref="Watched"/>: one a write changed without the headset saying so; see <see cref="HeadsetModel.HearingOffAfterEqualiser"/>.</summary>
    private string? _readNext;

    /// <summary>Closest together two requests to the headset are sent; it drops one sent straight after another.</summary>
    private static readonly TimeSpan AskGap = TimeSpan.FromMilliseconds(300);

    /// <summary>How long to leave a silent transmitter alone before asking again.</summary>
    private static readonly TimeSpan SilentRetry = TimeSpan.FromSeconds(3);

    private static long BeatTicks => (long)(Beat.TotalSeconds * Stopwatch.Frequency);

    private readonly IUiThread _ui;
    private readonly BlockingCollection<Job> _jobs = new(new ConcurrentQueue<Job>());
    private readonly CancellationTokenSource _stopping = new();
    private readonly ManualResetEventSlim _resumed = new(initialState: true);
    private volatile bool _suspended;
    private TaskCompletionSource? _suspendDone;
    private readonly ConcurrentDictionary<string, JsonElement> _values = new();
    private readonly WriteHold _owned = new((long)(OwnershipWindow.TotalSeconds * Stopwatch.Frequency));
    private readonly ConcurrentDictionary<int, int> _pending = new();
    private readonly ConcurrentDictionary<int, bool> _inFlight = new();
    private readonly ConcurrentDictionary<int, long> _lastWrite = new();
    private readonly Thread _worker;
    private readonly IDeviceSource _devices;

    private static string Looking => Strings.Get("Headset_Looking");

    private static readonly LinkWords Words = new(
        Looking, QuietDetail, UnreachableDetail, UnreachableNoSoundDetail, OffDetail, AdapterName);

    /// <summary>Decides the state. Only touched on the headset thread.</summary>
    private readonly LinkTracker _link;

    // Written on the headset thread and read on the UI thread.
    private volatile HeadsetStatus _status;
    private long _lastRaise;

    /// <summary>Which slot the lighting writes belong in, or null until a slot read finds the one in use. See <see cref="OnTheWire"/>.</summary>
    /// <remarks>Only the headset thread reads or sets it.</remarks>
    private int? _lightingSlot;

    /// <summary>Last seen 0x150, for spotting that it moved. See <see cref="LinkFlagMoved"/>.</summary>
    private int? _lastLinkFlag;
    private int _pendingRaise;

    private sealed record Job(Func<HeadsetClient, object?> Work, TaskCompletionSource<object?> Done);

    /// <param name="devices">Where the headset's transmitters are looked for.</param>
    /// <param name="cabled">
    /// Whether the headset's own sound device is in Windows, which it is only
    /// while connected by its USB-C cable. See <see cref="LinkTracker"/>.
    /// </param>
    public HeadsetService(IDeviceSource devices, Func<bool>? cabled = null)
    {
        _devices = devices;
        var running = Stopwatch.StartNew();
        _link = new LinkTracker(Words, () => running.Elapsed, cabled ?? (() => false));
        if (AppSettings.Current.SettingsLeftWith is ushort left) _link.SettingsLeftEarlierWith(left);
        _status = _link.Status;
        _ui = Platform.Current.Ui;
        _worker = new Thread(Run) { IsBackground = true, Name = "headset" };
        _worker.Start();
    }

    /// <summary>Something in the value store moved. Raised on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>The link came up, went away, or changed its detail. Raised on the UI thread.</summary>
    public event Action<HeadsetStatus>? StatusChanged;

    /// <summary>
    /// Whether the headset is there and needs the access rule before Neap can
    /// use it, which no switching on or plugging in will change: the system
    /// will not let this user open it, or see <see cref="AccessOutOfDate"/>.
    /// </summary>
    public bool AccessDenied { get; private set; }

    /// <summary>
    /// Of <see cref="AccessDenied"/>, whether this user can open the headset,
    /// and the rule installed is an older one under which its transmitter has
    /// stopped answering; see <see cref="RuleOutOfDate"/>.
    /// </summary>
    public bool AccessOutOfDate { get; private set; }

    /// <summary>
    /// Whether a transmitter still gives no answer of its own after Neap
    /// restarted it, which only plugging it in again puts right; see
    /// <see cref="RestartSilent"/>.
    /// </summary>
    public bool TransmitterStopped { get; private set; }

    /// <summary><see cref="AccessDenied"/>, <see cref="AccessOutOfDate"/>, <see cref="TransmitterStopped"/> or unsupported USB detection changed. Raised on the UI thread.</summary>
    public event Action? AccessChanged;

    /// <summary>Whether any Turtle Beach USB device is plugged in with no Swarm II control channel.</summary>
    public bool HasUnsupportedUsb { get; private set; }

    /// <summary>The USB product name of an unsupported Turtle Beach device, when reported.</summary>
    public string? UnsupportedUsbName { get; private set; }

    private void SetUnsupportedUsb(bool present, string? name)
    {
        string? trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (HasUnsupportedUsb == present && UnsupportedUsbName == trimmed) return;
        HasUnsupportedUsb = present;
        UnsupportedUsbName = trimmed;
        AppLog.Write(!present
            ? "headset: no unsupported Turtle Beach USB device detected"
            : trimmed is not null
                ? $"headset: found Turtle Beach USB device \"{trimmed}\" with no Swarm II control channel"
                : "headset: found an unsupported Turtle Beach USB device with no Swarm II control channel");
        _ui.Post(() => AccessChanged?.Invoke());
    }

    private void SetAccessDenied(bool denied, bool outOfDate = false)
    {
        if (AccessDenied == denied && AccessOutOfDate == outOfDate) return;
        AccessDenied = denied;
        AccessOutOfDate = outOfDate;
        AppLog.Write(!denied ? "headset: the system lets this user open it"
            : outOfDate ? "headset: the access rule needs bringing up to date before the transmitter can answer"
            : "headset: the system does not let this user open it");
        _ui.Post(() => AccessChanged?.Invoke());
    }

    private void SetTransmitterStopped(bool stopped)
    {
        if (TransmitterStopped == stopped) return;
        TransmitterStopped = stopped;
        AppLog.Write(stopped
            ? "headset: the transmitter still gives no answer after its restart, so the person is asked to plug it in again"
            : "headset: the transmitter answers again");
        _ui.Post(() => AccessChanged?.Invoke());
    }

    /// <summary>
    /// <see cref="KnownTransmitters"/> was replaced, from a read of the slots
    /// that found one paired or from a slot the headset sent. Raised on the UI
    /// thread.
    /// </summary>
    public event Action? TransmittersChanged;

    /// <summary>
    /// The transmitters the headset last reported, kept after the device that
    /// reported them has gone. What is plugged in now is a separate question;
    /// see <see cref="IDeviceSource.Candidates"/>.
    /// </summary>
    public IReadOnlyList<Transmitter> KnownTransmitters => _known;

    private volatile IReadOnlyList<Transmitter> _known = Array.Empty<Transmitter>();

    /// <summary>The slots whose record the log has said did not parse, until one parses again.</summary>
    private readonly HashSet<int> _toldUnreadable = [];

    /// <summary>The replies the log has said did not parse, each said once while the app runs.</summary>
    private readonly HashSet<string> _toldUndecoded = new(StringComparer.Ordinal);

    /// <summary>
    /// The chat wheel reported a position. Raised on the UI thread with the
    /// raw counter, which is deliberately not a mix value: see
    /// <see cref="WheelKey"/>.
    /// </summary>
    public event Action<int>? WheelMoved;

    /// <summary>
    /// The headset said something without being asked. Raised on the headset
    /// thread, so a handler must be quick and must not touch the interface.
    /// </summary>
    /// <remarks>
    /// Raised before the value store takes it in, and for values the store
    /// keeps out, such as the chat wheel's counter: a recording needs what was
    /// said, not what the store made of it.
    /// </remarks>
    public event Action<DeviceEvent>? Heard;

    /// <summary>
    /// A change was sent to the headset, or was refused or failed before it
    /// could be. Raised on the headset thread, or on the caller's when Neap
    /// only reads this headset, so a handler must be quick.
    /// </summary>
    public event Action<WriteAttempt>? Wrote;

    /// <summary>The chat wheel's absolute counter.</summary>
    /// <remarks>
    /// Kept out of the value store. It is a free-spinning encoder whose counter
    /// cannot be written, so it drifts away from the mix the app is applying;
    /// stored as a value, it would snap the mix dial to the wheel's physical
    /// position on the first notch. The mix handles it as movement instead.
    /// </remarks>
    public const int WheelKey = 0x510;

    public HeadsetStatus Status => _status;

    /// <summary>The headset connected, or last connected, or null for one Neap does not know.</summary>
    public HeadsetModel? Model { get; private set; }

    /// <summary>The test-build-only model matching the connected headset when test builds are off, or null.</summary>
    public HeadsetModel? TestBuildModel { get; private set; }

    /// <summary>The name the firmware of the device connected, or last connected, gives itself, or empty when it gives none.</summary>
    public string DeviceName { get; private set; } = "";

    /// <summary>Whether the headset connected is one whose settings Neap only reads; see <see cref="HeadsetModel.Writable"/>.</summary>
    public bool ReadOnly => _readOnly;

    private volatile bool _readOnly;

    /// <summary>
    /// The headset's playback loudness level, or null when it has not been read
    /// or the headset is gone. <see cref="LoudnessReading.Available"/> is false
    /// on a headset that does not answer the loudness command.
    /// </summary>
    /// <remarks>
    /// Read on connect and after a set, because the level lives on the headset
    /// and a Swarm recover or firmware update can reset it. See
    /// <see cref="LoudnessBoost"/>.
    /// </remarks>
    public LoudnessReading? Loudness => _loudness;

    private volatile LoudnessReading? _loudness;

    /// <summary><see cref="Loudness"/> changed. Raised on the UI thread.</summary>
    public event Action? LoudnessChanged;

    /// <summary>Live Bluetooth state and control availability on Stealth Pro II, or null when unavailable.</summary>
    public BluetoothReading? Bluetooth => _bluetooth;

    private volatile BluetoothReading? _bluetooth;

    /// <summary><see cref="Bluetooth"/> changed. Raised on the UI thread.</summary>
    public event Action? BluetoothChanged;

    /// <summary>The keys whose refused change has been logged since the headset connected, so each is said once.</summary>
    private readonly ConcurrentDictionary<int, bool> _refused = new();

    /// <summary>Everything the headset has reported, keyed by lowercase hex.</summary>
    public IReadOnlyDictionary<string, JsonElement> Values => _values;

    // -- reading the store -------------------------------------------------

    public bool TryGetNumber(string name, out int value)
    {
        value = 0;
        return Registry.ByName.TryGetValue(name, out var key)
            && TryGetNumberByKey(key.Key, out value);
    }

    public bool TryGetNumberByKey(int key, out int value)
    {
        value = 0;
        return _values.TryGetValue(Hex(key), out var element) && TryRead(element, out value);
    }

    /// <summary>What the headset has reported of its microphones; see <see cref="HeadsetMic"/>.</summary>
    public HeadsetMic Microphone => new(Number(Core.Settings.Microphone.ArmSetting),
        Number(Core.Settings.Microphone.BuiltInSetting), Number(Core.Settings.Microphone.InUseSetting));

    private int? Number(string setting) => TryGetNumber(setting, out int value) ? value : null;

    /// <summary>The battery reading worth showing, or null when there is none; see <see cref="Core.Connection.Battery"/>.</summary>
    public BatteryReading? Battery => Core.Connection.Battery.Of(_status,
        TryGetNumberByKey(Core.Connection.Battery.Key, out int charge) ? charge : null,
        TryGetNumberByKey(LinkState.ChargingKey, out int power) ? power : null,
        _batteryTrend.IsSettling(DateTimeOffset.UtcNow));

    public string? GetText(string name)
    {
        if (!Registry.ByName.TryGetValue(name, out var key)) return null;
        if (!_values.TryGetValue(Hex(key.Key), out var element)) return null;
        return element.ValueKind == JsonValueKind.String
            ? element.GetString() : element.ToString();
    }

    private static bool TryRead(JsonElement element, out int value)
    {
        value = 0;
        switch (element.ValueKind)
        {
            case JsonValueKind.Number: return element.TryGetInt32(out value);
            case JsonValueKind.String:
                return int.TryParse(element.GetString(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value);
            case JsonValueKind.True: value = 1; return true;
            case JsonValueKind.False: value = 0; return true;
            default: return false;
        }
    }

    private static string Hex(int key) => key.ToString("x", CultureInfo.InvariantCulture);

    private static readonly string SoundLinkHex = Hex(LinkTracker.SoundLinkKey);

    private static readonly string BatteryHex = Hex(Core.Connection.Battery.Key);

    private static readonly string SwarmFlagHex = Hex(SwarmChatWheel.FlagKey);

    private static readonly string SwarmHearingHex = Hex(SwarmChatWheel.HearingFlagKey);

    private static readonly string DialFunctionHex = Hex(SwarmChatWheel.DialFunctionKey);

    private bool _swarmActiveRaised;

    private int? NumberByKey(int key) => TryGetNumberByKey(key, out int value) ? value : null;

    /// <summary>What the headset has been reading for its battery lately, to tell a reading that is still settling.</summary>
    private readonly BatteryTrend _batteryTrend = new();

    private static string OffDetail => Strings.Format("Text_TwoSentences", StateCopy.WhatOffOnCable, StateCopy.FixOff);

    /// <summary>Logs each battery reading with the one before it, and feeds the trend, so settling can be measured across swaps.</summary>
    private void NoteBattery(JsonElement? was, JsonElement now)
    {
        if (!TryRead(now, out int percent)) return;
        if (!Core.Connection.Battery.IsPercentage(percent))
        {
            AppLog.Write($"battery: headset reported {percent}%, which is not a charge, so it is not shown");
            return;
        }
        _batteryTrend.Add(DateTimeOffset.UtcNow, percent);
        AppLog.Write(was is JsonElement e && TryRead(e, out int before)
            ? $"battery: headset {percent}% (was {before}%)"
            : $"battery: headset {percent}%");
    }

    /// <summary>Logs a change in the Charging Dock's spare battery reading, and how it arrived.</summary>
    /// <remarks>
    /// Whether the headset sent the change or a timed read of the slots found
    /// it says how long the screen lagged behind the slot.
    /// </remarks>
    private static void NoteSpare(IReadOnlyList<Transmitter> before, IReadOnlyList<Transmitter> after, bool pushed)
    {
        var was = before.FirstOrDefault(t => t.Spare is not null)?.Spare;
        if (after.FirstOrDefault(t => t.Spare is not null)?.Spare is not { } now || now == was) return;
        static string Say(SpareReading reading) => reading.State switch
        {
            SpareState.InSlot => $"{reading.Percent}%",
            SpareState.Empty => "empty",
            _ => "unreadable",
        };
        string how = pushed ? "sent by the headset" : "found reading the slots";
        AppLog.Write(was is { } previous
            ? $"battery: dock spare {Say(now)} (was {Say(previous)}), {how}"
            : $"battery: dock spare {Say(now)}, {how}");
    }

    private void NoteSoundLink(JsonElement? was, JsonElement now)
    {
        string before = was is JsonElement e ? Neap.Core.Protocol.DeviceEvent.Render(e) : "-";
        string after = Neap.Core.Protocol.DeviceEvent.Render(now);
        if (before == after) return;
        _link.SoundLink(int.TryParse(after, NumberStyles.Integer, CultureInfo.InvariantCulture,
            out int value) ? value : null);
        AppLog.Write($"headset sound link (0x230): {before} -> {after}");
    }

    // -- writing -----------------------------------------------------------

    /// <summary>
    /// Set a headset setting. The store moves at once and the write is
    /// queued, so the control the person is holding answers immediately
    /// rather than after a round trip.
    /// </summary>
    public void Set(string name, int value)
    {
        if (Registry.ByName.TryGetValue(name, out var key)) SetKey(key.Key, value);
        else AppLog.Write($"headset: a change to {name} was not sent: no setting has that name");
    }

    /// <summary>Set a value, coalescing rapid changes to the same key.</summary>
    /// <remarks>
    /// <para>
    /// A slider dragged across its range raises a change per pixel. Sending
    /// every one builds a backlog the headset answers long after the finger
    /// has stopped, so only the latest value for a key is ever in flight and
    /// writes to one key are spaced by <see cref="WriteGapMs"/>. The last value
    /// always lands.
    /// </para>
    /// <para>
    /// A value set is held as the person's for a moment, so a late report of
    /// the old one does not pull a slider back under their finger. A value
    /// the app sets on its own account, such as finishing a Mode button step,
    /// passes <paramref name="hold"/> false: the headset's own buttons must be
    /// heard straight away.
    /// </para>
    /// <para>
    /// A write the registry refuses is refused here, before the store moves,
    /// so the screen keeps showing what the headset holds rather than a value
    /// that was never sent.
    /// </para>
    /// </remarks>
    public void SetKey(int key, int value, bool hold = true)
    {
        string? why = null;
        if (_readOnly) why = $"Neap only reads the {Model?.Name ?? "headset"}'s settings for now";
        else
        {
            try { Registry.WireValue(OnTheWire(key), value, HeadsetModels.CheckedAs(Model, key), Model); }
            catch (ArgumentException refused) { why = refused.Message; }
        }
        if (why is not null)
        {
            if (_refused.TryAdd(key, true))
                AppLog.Write($"headset: a change to 0x{key:x} was not sent: {why}");
            Wrote?.Invoke(new WriteAttempt(key, value.ToString(CultureInfo.InvariantCulture), why));
            Raise();
            return;
        }
        Store(key, value, hold);
        _pending[key] = value;
        if (!_inFlight.TryAdd(key, true)) return;

        var write = Post(client =>
        {
            _inFlight.TryRemove(key, out _);
            if (!_pending.TryRemove(key, out int latest)) return true;

            if (_lastWrite.TryGetValue(key, out long previous))
            {
                int since = (int)((Stopwatch.GetTimestamp() - previous) * 1000 / Stopwatch.Frequency);
                if (since < WriteGapMs) Thread.Sleep(WriteGapMs - since);
            }
            if (SlotLight(key) && _lightingSlot is null)
            {
                const string why = "no transmitter slot reads as the one in use, so Neap does not know whose light it is";
                AppLog.Write($"headset: a change to 0x{key:x} was not sent: {why}");
                Wrote?.Invoke(new WriteAttempt(key, latest.ToString(CultureInfo.InvariantCulture), why));
                return true;
            }
            client.Set(OnTheWire(key), latest, HeadsetModels.CheckedAs(Model, key));
            _lastWrite[key] = Stopwatch.GetTimestamp();
            if (Model?.HearingOffAfterEqualiser is { } hearing && HeadsetModel.IsEqualiserKey(key)) _readNext = hearing;
            if (key == SwarmChatWheel.DialFunctionKey && Model is { SwarmActiveForChatWheel: true })
            {
                Thread.Sleep(WriteGapMs);
                SyncSwarmActive(client, dialOverride: latest);
            }
            return true;
        });

        // A write that fails before it runs never clears its own in-flight
        // mark, which would block that key until restart. Clear it here; the
        // latest value stays pending for the next write. A write the registry
        // refuses is a bug in the caller, so it is logged; a headset that is
        // not there is already on screen, but is still told to a recording,
        // as the write never reached the client that tells the rest.
        write.ContinueWith(failed =>
        {
            if (failed.Exception?.GetBaseException() is ArgumentException refused)
                NoteFault($"write 0x{key:x}", refused);
            if (failed.Exception?.GetBaseException() is HeadsetUnavailableException gone)
                Wrote?.Invoke(new WriteAttempt(key, value.ToString(CultureInfo.InvariantCulture), gone.Message));
            _inFlight.TryRemove(key, out _);
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>
    /// Move a value in the store without writing it, for changes the headset
    /// makes on its own behalf.
    /// </summary>
    /// <remarks>
    /// Selecting an equaliser preset needs it: the headset reloads all ten
    /// bands itself, so writing them would be ten pointless round trips, but
    /// the UI should not sit on the old curve for the 1.2 seconds a full read
    /// takes to confirm it.
    /// </remarks>
    public void SetKeyLocally(int key, int value) => Store(key, value, hold: true);

    private void Store(int key, int value, bool hold)
    {
        string hex = Hex(key);
        _values[hex] = JsonSerializer.SerializeToElement(value);
        if (hold) _owned.Hold(hex, Stopwatch.GetTimestamp());
        else _owned.Release(hex);
        Raise();
    }

    // -- work on the owner thread ------------------------------------------

    /// <summary>
    /// Run something against the headset on the thread that owns it. Presets,
    /// transmitters and anything else needing a round trip goes through here
    /// rather than opening a second handle.
    /// </summary>
    public Task<T> Post<T>(Func<HeadsetClient, T> work)
    {
        var done = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        try { _jobs.Add(new Job(client => work(client), done)); }
        catch (Exception ex) { done.TrySetException(ex); }
        return Unwrap<T>(done.Task);
    }

    private static async Task<T> Unwrap<T>(Task<object?> task) => (T)(await task)!;

    /// <summary>Waits, up to <paramref name="wait"/>, for the work queued so far to be done.</summary>
    /// <remarks>
    /// For closing: the worker stops at the next turn of its loop, ahead of
    /// anything still queued. The wait is on the job itself rather than an
    /// await, so it can be made from the UI thread without waiting on that
    /// thread to run a continuation.
    /// </remarks>
    /// <returns>Whether it was done in time. Work that failed for want of a headset counts as done.</returns>
    public bool Flush(TimeSpan wait)
    {
        var done = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try { _jobs.Add(new Job(_ => null, done)); }
        catch (InvalidOperationException) { return true; }
        return ((IAsyncResult)done.Task).AsyncWaitHandle.WaitOne(wait);
    }

    /// <summary>A full re-read of every settings category. Around 1.2 seconds.</summary>
    public Task Refresh() => Post(client =>
    {
        Merge(client.ReadAll(categories: Categories()), authoritative: true);
        return true;
    });

    /// <summary>Releases the headset's control collection temporarily so Swarm II can talk to it during a comparison.</summary>
    public async Task Suspend(TimeSpan? timeout = null)
    {
        if (_suspended) return;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _suspendDone = done;
        _suspended = true;
        _resumed.Reset();
        try { await done.Task.WaitAsync(timeout ?? TimeSpan.FromSeconds(5)); }
        catch (TimeoutException) { AppLog.Write("headset: timed out waiting to pause the connection for Swarm II comparison"); }
        AppLog.Write("headset: paused connection for Swarm II comparison");
    }

    /// <summary>Resumes talking to the headset after a Swarm II comparison.</summary>
    public void Resume()
    {
        if (!_suspended) return;
        _suspended = false;
        _resumed.Set();
        AppLog.Write("headset: resumed connection after Swarm II comparison");
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _resumed.Set();
        _jobs.CompleteAdding();

        // Only once the thread has stopped using them. It can be in the
        // middle of a full read, which takes over a second; disposing under
        // it makes its next step throw, and its error handling throw again,
        // which crashes the process on the way out. If it is still busy, the
        // process exit takes it and them together.
        if (!_worker.Join(TimeSpan.FromSeconds(2))) return;
        _stopping.Dispose();
        _resumed.Dispose();
        _jobs.Dispose();
    }
}
