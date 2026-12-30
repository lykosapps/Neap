using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Neap.Core;
using Neap.Core.Audio;
using Neap.Core.Connection;
using Neap.Core.Hid;
using Neap.Core.Presets;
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
public sealed class HeadsetService : IDisposable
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

    // -- the owner thread --------------------------------------------------

    private void Run()
    {
        HeadsetClient? client = null;
        bool primed = false;
        long nextBeat = 0;
        long nextLinkCheck = 0;
        bool linkCheckEnabled = false;
        int unanswered = 0;
        int beats = 0;
        long nextWatch = 0, lastAsk = 0;
        int watches = 0;
        string[] watched = Watched;
        string carrying = "";
        string product = "";
        bool elsewhere = false;

        while (!_stopping.IsCancellationRequested)
        {
            if (_suspended)
            {
                ReleaseSwarmActive(client);
                LetGo(ref client);
                primed = false;
                Interlocked.Exchange(ref _suspendDone, null)?.TrySetResult();
                try { _resumed.Wait(_stopping.Token); }
                catch (OperationCanceledException) { break; }
                continue;
            }

            try
            {
                if (client is null)
                {
                    // Announced only on the way down from a working link.
                    // Announcing it on every retry flickers the header between
                    // "Connecting" and whatever is actually wrong, three
                    // seconds apart, so the real state is never on screen
                    // long enough to read.
                    Publish(_link.Reconnecting());
                    client = Open(out int present);
                    if (client is null)
                    {
                        Forget();
                        Unreachable();
                        _stopping.Token.WaitHandle.WaitOne(SilentRetry);
                        continue;
                    }
                    primed = false;
                }

                var route = LinkTracker.RouteOf(client.ProductId);
                string adapter = AdapterName(route);

                if (!primed)
                {
                    // Clear anything left on the wire before the first read,
                    // or a stale reply answers the first question asked.
                    client.Drain();
                    var silent = new List<(string Category, string? Heard, string? Unparsed)>();
                    var everything = client.ReadAll(categories: Categories(), unanswered: silent);

                    // Opening the transmitter proves only that the
                    // transmitter is there. If nothing came back, the headset
                    // is off or out of range, which is what this state reports.
                    if (everything.Count == 0)
                    {
                        Forget();
                        Unreachable();
                        _stopping.Token.WaitHandle.WaitOne(SilentRetry);

                        // Let go, so the next try asks every device again.
                        // See the note on silence in the heartbeat below.
                        LetGo(ref client);
                        continue;
                    }

                    Merge(everything, authoritative: true);
                    // Each group asked and not answered, judged from the reply
                    // itself: judged from the keys reported, a group sharing a
                    // key range with another that answered, as the Atlas Air's
                    // noise gate shares 0x7xx, reads as answered.
                    foreach (var (group, heard, unparsed) in silent)
                        AppLog.Write(unparsed is not null
                            ? $"headset: its reply for its {group} settings did not parse, so they have no reading until it reports them: {unparsed}"
                            : $"headset: no answer for its {group} settings, which have no reading until it reports them"
                              + (heard is null ? "" : $"; it sent {heard} instead"));
                    primed = true;
                    // Only the groups this headset has: one it lacks costs a
                    // whole window each time, unanswered.
                    watched = [.. Watched.Intersect(Categories())];
                    unanswered = 0;
                    beats = 0;
                    nextBeat = Stopwatch.GetTimestamp() + BeatTicks;
                    linkCheckEnabled = route is Route.ChargingDock or Route.UsbTransmitter;
                    nextLinkCheck = Stopwatch.GetTimestamp() + LinkCheckTicks;
                    ProbeLoudness(client);
                    ProbeLight(client);
                    ReadMonitoringBack(client);
                    LogParametricBands(client);
                    LogInputs(client);
                    SyncSwarmActive(client);
                    var held = Carrying(client);
                    carrying = held?.Name ?? adapter;
                    product = held?.Product ?? client.ProductId.ToString("X4", CultureInfo.InvariantCulture);
                    elsewhere = held is not null && !held.Value.Here;

                    // Ask on the way in, not only when it changes. The state
                    // this catches is one the app can start up already in.
                    _lastLinkFlag = null;
                    LinkFlagMoved();
                    Publish(_link.Answering(elsewhere, route, adapter, carrying, product));
                }

                // Queued work first: a slider write waiting behind a poll
                // feels like lag, and there is never much of it.
                while (_jobs.TryTake(out var job)) Serve(job, client);
                Publish(_link.Refresh());

                // An answer held back as possibly stale: ask the other devices
                // first now and then, in case the headset came back on one of
                // them while this one goes on answering from memory.
                if (_link.TimeToAskOthers())
                {
                    _askLast = client.ProductId;
                    LetGo(ref client);
                    continue;
                }
                Publish(_link.Cable(elsewhere, route, adapter, carrying, product));

                var events = client.ReadOnce();
                if (events.Count > 0)
                {
                    foreach (var evt in events)
                    {
                        Heard?.Invoke(evt);
                        if (Merge(evt.Values, authoritative: false)) SyncSwarmActive(client);
                        TakeSlot(evt);
                    }
                    unanswered = 0;
                    nextBeat = Stopwatch.GetTimestamp() + BeatTicks;
                }
                else
                {
                    Thread.Sleep(4);
                }

                // Ask a wireless transmitter directly whether the headset is
                // still linked so power-off is noticed in a couple of seconds
                // rather than after two missed heartbeats. Confirm with GSI
                // before disconnecting so a disagreeing transmitter falls back
                // cleanly to the heartbeat.
                long checkAt = Stopwatch.GetTimestamp();
                if (primed && client is not null && linkCheckEnabled && checkAt >= nextLinkCheck
                    && checkAt - lastAsk >= AskGap.TotalSeconds * Stopwatch.Frequency)
                {
                    var (answer, reply) = client.ReadLinkState(LinkCheckWindow);
                    lastAsk = Stopwatch.GetTimestamp();
                    nextLinkCheck = lastAsk + LinkCheckTicks;

                    if (answer == LinkAnswer.NotLinked)
                    {
                        Thread.Sleep(AskGap);
                        var confirm = client.ReadCategory("GSI", BeatWindow);
                        lastAsk = Stopwatch.GetTimestamp();
                        if (confirm.Count == 0)
                        {
                            AppLog.Write("headset: the transmitter reported no headset linked and GSI gave no answer, so it reads as not connected");
                            primed = false;
                            Forget();
                            Unreachable();
                            LetGo(ref client);
                        }
                        else
                        {
                            if (Merge(confirm, authoritative: false)) SyncSwarmActive(client);
                            AppLog.Write("headset: the transmitter reported not linked while the headset still answered, so power-off detection stays on the heartbeat");
                            linkCheckEnabled = false;
                        }
                    }
                    else if (answer == LinkAnswer.None)
                    {
                        AppLog.Write("headset: the transmitter did not answer the link check, so power-off detection stays on the heartbeat");
                        linkCheckEnabled = false;
                    }
                    else if (answer == LinkAnswer.Unreadable)
                    {
                        AppLog.Write($"headset: the transmitter answered the link check with a reply Neap cannot read ({reply}), so power-off detection stays on the heartbeat");
                        linkCheckEnabled = false;
                    }
                }

                // A headset switched off sends nothing, and so does one
                // sitting on the desk untouched: silence on its own proves
                // nothing either way, so ask something cheap now and then.
                // One missed answer is not enough — a reply can be lost
                // behind a long read — but two in a row is.
                // Not straight after another request, which it would drop.
                long now = Stopwatch.GetTimestamp();
                if (primed && client is not null && now >= nextBeat
                    && now - lastAsk >= AskGap.TotalSeconds * Stopwatch.Frequency)
                {
                    // One request per beat, alternating GSI and Inf. The
                    // headset drops requests sent back to back (see
                    // HeadsetClient.ReadAll); asking both in one beat makes a
                    // connected, working headset cycle through Connected,
                    // Settings unavailable and Not connected roughly every
                    // two beats.
                    //
                    // Inf carries 0x150 and only has to be timely, not
                    // immediate — it moves when the headset changes
                    // transmitter, which a person does by hand. Every other
                    // beat is soon enough.
                    var beat = client.ReadCategory(
                        ++beats % 2 == 0 ? "Inf" : "GSI", BeatWindow);
                    nextBeat = lastAsk = Stopwatch.GetTimestamp();
                    nextBeat += BeatTicks;

                    // Whatever it said on the way past is worth keeping —
                    // battery and volume live in the GSI block, 0x150 in Inf.
                    if (beat.Count > 0 && Merge(beat, authoritative: false)) SyncSwarmActive(client);

                    // Silence is counted on its own. Any answer resets the
                    // counter, even one with nothing new in it; otherwise one
                    // dropped read followed by a good one reports the headset
                    // as gone.
                    unanswered = beat.Count > 0 ? 0 : unanswered + 1;

                    if (unanswered >= 2)
                    {
                        AppLog.Write("headset: no answer to two heartbeats in a row, so it reads as not connected");
                        primed = false;
                        Forget();
                        Unreachable();

                        // Silence is a reason to look again, not to keep asking
                        // the same device. A headset switched off on the
                        // Charging Dock can come back on the USB Transmitter,
                        // and asking only the dock leaves the app on "Settings
                        // unavailable" for ever. Letting go makes the next try
                        // ask every device, the way a first connect does.
                        LetGo(ref client);
                    }
                    // Reading the slots costs four round trips, so it is done
                    // when 0x150 says something moved, and on a slow timer in
                    // case a change is ever missed — not every beat.
                    else if (beat.Count > 0 && (LinkFlagMoved() || beats % 16 == 0))
                    {
                        var held = Carrying(client);
                        carrying = held?.Name ?? adapter;
                        product = held?.Product ?? client.ProductId.ToString("X4", CultureInfo.InvariantCulture);
                        elsewhere = held is not null && !held.Value.Here;
                        // Keep the open device when the headset selects a
                        // different transmitter. The controls do not move with
                        // the selection: the device answering goes on answering
                        // (measured every time), so reopening only finds it
                        // again after four seconds of "Connecting" on screen.
                        Publish(_link.Answering(elsewhere, route, adapter, carrying, product));
                    }
                }

                // The values the headset may not announce, asked for in turn.
                // Not straight after another request, which it would drop.
                long asking = Stopwatch.GetTimestamp();
                if (primed && client is not null && watched.Length > 0 && asking >= nextWatch
                    && asking - lastAsk >= AskGap.TotalSeconds * Stopwatch.Frequency)
                {
                    // A group a write has changed without the headset saying so
                    // goes first.
                    string group = Interlocked.Exchange(ref _readNext, null) ?? watched[watches++ % watched.Length];
                    var seen = client.ReadCategory(group, BeatWindow);
                    if (seen.Count > 0 && Merge(seen, authoritative: false)) SyncSwarmActive(client);
                    lastAsk = Stopwatch.GetTimestamp();
                    nextWatch = lastAsk + (long)(WatchEvery.TotalSeconds * Stopwatch.Frequency);
                }
            }
            catch (DeviceNotFoundException)
            {
                SetAccessDenied(false);
                Drop(ref client, ref primed, Strings.Get("Headset_NothingPluggedIn"));
            }
            catch (TransportException)
            {
                Drop(ref client, ref primed, Strings.Get("Headset_LostContact"));
            }
            catch (Exception ex)
            {
                // A fault of ours, not a device going away. Log it, or it
                // retries every second and a half with nothing to say why.
                NoteFault("headset loop", ex);
                Drop(ref client, ref primed, ex.Message);
            }
        }

        ReleaseSwarmActive(client);
        client?.Dispose();
    }

    private string _lastFault = "";

    /// <summary>One line in the log per fault, not one per retry.</summary>
    private void NoteFault(string where, Exception ex)
    {
        string frame = ex.StackTrace?.Split('\n', 2)[0].Trim() ?? "";
        string line = $"{where} failed: {ex.GetType().Name}: {ex.Message} {frame}";
        if (line == _lastFault) return;
        _lastFault = line;
        AppLog.Write(line);
    }

    /// <summary>
    /// Close the device without reporting anything, so the next pass through
    /// the loop opens whichever device answers.
    /// </summary>
    private static void LetGo(ref HeadsetClient? client)
    {
        client?.Dispose();
        client = null;
    }

    private static void Serve(Job job, HeadsetClient client)
    {
        try { job.Done.TrySetResult(job.Work(client)); }
        catch (Exception ex) { job.Done.TrySetException(ex); }
    }

    /// <summary>
    /// Let the device go, and fail anything queued rather than leaving it
    /// waiting on a reply that will never come.
    /// </summary>
    private void Drop(ref HeadsetClient? client, ref bool primed, string detail)
    {
        ushort? was = client?.ProductId;
        client?.Dispose();
        client = null;
        primed = false;
        Forget();

        // What is actually plugged in is a question with an answer: ask it,
        // rather than taking one device going for all of them going.
        Publish(_link.Lost(was, Plugged(), detail));
        FailWaiting(detail);
        _stopping.Token.WaitHandle.WaitOne(1500);
    }

    /// <summary>
    /// Fail everything queued. Done whenever nothing answers for the headset,
    /// so work asked for then fails at once, as its callers expect, rather
    /// than waiting for the headset to come back and then all running
    /// together ahead of the chat wheel.
    /// </summary>
    private void FailWaiting(string why)
    {
        while (_jobs.TryTake(out var waiting))
            waiting.Done.TrySetException(new HeadsetUnavailableException(why));
    }

    /// <summary>
    /// Take values in, except ones the person is currently holding. A full
    /// read is authoritative and overrides that.
    /// </summary>
    /// <returns>Whether the lower dial's function assignment changed on a non-authoritative update.</returns>
    private bool Merge(IReadOnlyDictionary<string, JsonElement> incoming, bool authoritative)
    {
        incoming = AtStandardKeys(incoming);
        bool moved = false;
        bool dialChanged = false;
        int? previousSwarmHearing = NumberByKey(SwarmChatWheel.HearingFlagKey);
        int? incomingSwarmHearing = null;
        long now = Stopwatch.GetTimestamp();
        string wheel = Hex(WheelKey);
        foreach (var pair in incoming)
        {
            if (pair.Key == wheel)
            {
                if (TryRead(pair.Value, out int position))
                    _ui.Post(() => WheelMoved?.Invoke(position));
                continue;
            }
            if (!_owned.Takes(pair.Key, now, authoritative)) continue;
            bool had = _values.TryGetValue(pair.Key, out var existing);
            if (had
                && existing.ValueKind == pair.Value.ValueKind
                && existing.ToString() == pair.Value.ToString()) continue;
            if (pair.Key == SoundLinkHex) NoteSoundLink(had ? existing : null, pair.Value);
            if (pair.Key == BatteryHex) NoteBattery(had ? existing : null, pair.Value);
            if (pair.Key == SwarmHearingHex && TryRead(pair.Value, out int shh)) incomingSwarmHearing = shh;
            if (!authoritative && pair.Key == DialFunctionHex) dialChanged = true;
            _values[pair.Key] = pair.Value.Clone();
            moved = true;
        }
        if (moved) Raise();
        if (incomingSwarmHearing is { } nextShh
            && SwarmChatWheel.ForwardHearing(
                Model, authoritative,
                NumberByKey(SwarmChatWheel.FlagKey),
                previousSwarmHearing, nextShh,
                NumberByKey(SwarmChatWheel.HearingKey)) is { } target)
        {
            AppLog.Write(FormattableString.Invariant($"headset: physical Superhuman Hearing button (0x530 -> {nextShh}) set Superhuman Hearing to {target}"));
            SetKey(SwarmChatWheel.HearingKey, target, hold: false);
        }
        return dialChanged;
    }

    /// <summary>Where a lighting brightness actually has to be written.</summary>
    /// <remarks>
    /// <para>
    /// The app shows the active transmitter's brightnesses under 0x401/0x402,
    /// so writes are translated to the active slot's block; see
    /// <see cref="Transmitters.LightingKeyFor"/>. The keys then mean "the LEDs
    /// of the transmitter you are using" for reads and writes alike.
    /// </para>
    /// <para>
    /// A headset that keeps its light elsewhere, as the Atlas Air does, has
    /// it in <see cref="HeadsetModel.OwnKeys"/>, which comes first.
    /// </para>
    /// </remarks>
    private int OnTheWire(int key) =>
        SlotLight(key) && _lightingSlot is int slot
            ? Transmitters.LightingKeyFor(key, slot)
            : HeadsetModels.KeyOnHeadset(Model, key);

    /// <summary>Whether a key is one of the two lighting roles that belong in the active slot's block; see <see cref="OnTheWire"/>.</summary>
    /// <remarks>Until a slot read finds the slot in use, a write to one is not sent: in the first slot's block it would change another transmitter's light.</remarks>
    private bool SlotLight(int key) => key is 0x401 or 0x402 && Model?.OwnKeys.ContainsKey(key) != true;

    /// <summary>The groups of settings to ask the connected headset for; see <see cref="HeadsetModels.CategoriesOf"/>.</summary>
    private IEnumerable<string> Categories() => HeadsetModels.CategoriesOf(Model);

    private IReadOnlyDictionary<string, JsonElement> AtStandardKeys(IReadOnlyDictionary<string, JsonElement> reported) =>
        HeadsetModels.AtStandardKeys(Model, reported);

    /// <summary>Throw away everything the headset told us.</summary>
    /// <remarks>
    /// A stale reading shown as a live one is worse than no reading: the
    /// controls look right and are wrong. When the link goes, so do the
    /// values, and every control that depends on one has nothing to draw
    /// rather than something untrue.
    /// </remarks>
    private void Forget()
    {
        _link.Forget();
        _lightingSlot = null;
        _swarmActiveRaised = false;
        TestBuildModel = null;
        _batteryTrend.Reset();
        FileLoudness(null);
        if (_values.IsEmpty && _owned.IsEmpty) return;
        _values.Clear();
        _owned.Clear();
        Raise();
    }

    /// <summary>Open the device the headset is actually behind, by asking each one.</summary>
    /// <remarks>
    /// <para>
    /// What is plugged in does not say where the headset is. The headset pairs
    /// with one transmitter at a time, and the others open cleanly and answer
    /// nothing. Measured with the USB Transmitter and the Charging Dock both
    /// connected: the transmitter returned no values while the dock returned
    /// everything, so picking by product id would report a connected headset
    /// as off.
    /// </para>
    /// <para>
    /// Each candidate is asked one cheap question and the first that replies
    /// is kept.
    /// </para>
    /// </remarks>
    /// <returns>
    /// The client, or null when devices are present but none of them has the
    /// headset.
    /// </returns>
    /// <exception cref="DeviceNotFoundException">Nothing is plugged in at all.</exception>
    /// <summary>Whether the devices have been asked since the app started.</summary>
    private bool _askedBefore;

    /// <summary>How long each device is given the first time: longer than later, so a slow answer is not taken for silence.</summary>
    private static readonly TimeSpan FirstAsk = TimeSpan.FromSeconds(3);

    private HeadsetClient? Open(out int present)
    {
        bool denied = false;
        var silent = new List<string>();
        // Settings are changed only on a headset where changing them has been
        // confirmed; any other is read and nothing more.
        var client = HeadsetClient.Behind(product => HeadsetModels.Of(product) is { Writable: true },
            out present, _askLast, _devices, (device, ex) =>
        {
            denied |= ex is AccessDeniedException;
            if (ex is TimeoutException) silent.Add(device);
            if (ex is InvalidDataException or TimeoutException && !_toldQuiet.Add(ex.GetType())) return;
            NoteFault($"asking {device}", ex);
        }, _askedBefore ? null : FirstAsk);
        _askedBefore = true;
        _askLast = null;
        bool outOfDate = false, stopped = false;
        if (client is null && OperatingSystem.IsLinux() && _devices is SystemDevices)
        {
            var (refused, old, still) = RestartSilent(silent);
            denied |= refused;
            outOfDate = old && !denied;
            stopped = still && !denied;
        }
        if (client is not null)
        {
            _toldQuiet.Clear();
            _channelStopped = false;
            SetUnsupportedUsb(false, null);
            client.Wrote += attempt => Wrote?.Invoke(attempt);
            client.Undecoded += fragment =>
            {
                if (_toldUndecoded.Add(fragment)) AppLog.Write($"headset: a reply did not parse: {fragment}");
            };
            Model = HeadsetModels.Of(client.ProductId);
            TestBuildModel = Model is null ? HeadsetModels.TestBuildMatch(client.ProductId) : null;
            if (client.Name != DeviceName)
                AppLog.Write(client.Name.Length > 0
                    ? $"headset: its firmware calls it {client.Name}"
                    : $"headset: {client.Device} gives no name, so the model's is shown");
            DeviceName = client.Name;
            _readOnly = !client.AllowWrites;
            _refused.Clear();
            if (_readOnly)
                AppLog.Write($"headset: {Model?.Name ?? TestBuildModel?.Name ?? "one Neap doesn't know"}, whose settings Neap only reads for now");
        }
        else if (present == 0 && !Pretend.Active)
        {
            try
            {
                var all = SystemDevices.List(usagePage: null);
                var named = all.Select(d => d.ProductName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
                SetUnsupportedUsb(all.Count > 0, named);
            }
            catch (Exception ex)
            {
                NoteFault("checking unsupported USB devices", ex);
                SetUnsupportedUsb(false, null);
            }
        }
        else
        {
            SetUnsupportedUsb(false, null);
        }

        // Said only when nothing could be opened: one transmitter that will
        // not open beside another that does is not the person's problem.
        SetAccessDenied(client is null && (denied || outOfDate), client is null && outOfDate);
        SetTransmitterStopped(stopped);
        return client;
    }

    /// <summary>Restarts each silent transmitter that is due a restart, reading it as it comes back; see <see cref="SilentRestarts"/>.</summary>
    /// <remarks>
    /// <para>
    /// Each is asked first whether the headset is linked to it, a question it
    /// answers itself (<see cref="LinkInquiry"/>). One that answers no has a
    /// working channel and no headset to speak for, and is asked again next
    /// time rather than restarted: the restart switches the headset off. One
    /// whose answer cannot be read has a working channel too, and is treated
    /// the same way.
    /// </para>
    /// <para>
    /// The next ask, a few seconds later, finds out whether a restart worked: a
    /// restarted transmitter's replies last through closing and reopening it.
    /// One restarted already that is silent again is asked the link question
    /// once more. No answer means the restart did not bring its channel back,
    /// as on one tester's Atlas Air under CachyOS, where only unplugging it
    /// and plugging it in again did.
    /// </para>
    /// </remarks>
    /// <returns>Whether the system refused to let this user restart one, whether the access rule needs bringing up to date, and whether one still gives no answer after its restart.</returns>
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private (bool Refused, bool OutOfDate, bool Stopped) RestartSilent(IReadOnlyList<string> silent)
    {
        var present = _devices.Candidates();
        bool denied = false;
        var due = _restarts.Due(silent, present.Select(device => device.Path));
        foreach (string path in due)
        {
            var device = present.First(d => d.Path == path);
            try
            {
                var (answer, reply) = HidrawTransport.AskLinked(device, LinkWait);
                bool stopped = SilentRestarts.ChannelStopped(answer);
                _channelStopped |= stopped;
                if (!SilentRestarts.Needed(answer, stopped && RuleOutOfDate()))
                {
                    _restarts.Retry(path);
                    if (_toldUnlinked.Add(path))
                        AppLog.Write(answer switch
                        {
                            LinkAnswer.None => $"headset: the transmitter at {path} gave no answer to the link question, so it is restarted once this version's access rule is in",
                            LinkAnswer.Unreadable => $"headset: the transmitter at {path} answered the link question with a reply Neap cannot read ({reply}), so it is left as it is",
                            _ => $"headset: the transmitter at {path} answers, and says no headset is linked to it, so it is left as it is",
                        });
                    continue;
                }
                _toldUnlinked.Remove(path);
                AppLog.Write($"headset: the transmitter at {path} "
                    + (answer == LinkAnswer.None ? "gave no answer to the link question" : "says the headset is linked, and answers nothing else")
                    + ", so it is restarted");
                var heard = HidrawTransport.Restart(device, RestartListen);
                AppLog.Write($"headset: restarted the silent transmitter at {path}, and read {heard.Count} reports with something in them as it came back"
                    + (heard.Count == 0 ? "" : $", the first {Math.Min(heard.Count, 5)}: {string.Join(" ", heard.Take(5))}"));
            }
            catch (AccessDeniedException ex)
            {
                // Tried again once the person allows it.
                denied = true;
                _restarts.Retry(path);
                NoteFault($"restarting {path}", ex);
            }
            catch (TransportException ex)
            {
                NoteFault($"restarting {path}", ex);
            }
        }
        bool still = present.Any(device => silent.Contains(device.Path) && !due.Contains(device.Path)
            && _restarts.Restarted(device.Path) && StillStopped(device));
        // Asked every time, not only when a restart is due, so the offer stays
        // on screen until the person takes it or the headset answers.
        return (denied, _channelStopped && RuleOutOfDate(), still);
    }

    /// <summary>Whether a transmitter gives no answer to the link question, which it answers itself.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private bool StillStopped(HidDeviceInfo device)
    {
        try
        {
            return SilentRestarts.ChannelStopped(HidrawTransport.AskLinked(device, LinkWait).Answer);
        }
        catch (TransportException ex)
        {
            NoteFault($"asking {device.Path} the link question", ex);
            return false;
        }
    }

    /// <summary>How long a restarted transmitter is read after it comes back: the start-up messages come within the first second or two.</summary>
    private static readonly TimeSpan RestartListen = TimeSpan.FromSeconds(2);

    /// <summary>How long a transmitter is given to answer the link question, which it answers itself.</summary>
    private static readonly TimeSpan LinkWait = TimeSpan.FromMilliseconds(700);

    /// <summary>The transmitters the log has said are left as they are, for now or for good, until one is restarted or answers.</summary>
    private readonly HashSet<string> _toldUnlinked = new(StringComparer.Ordinal);

    private bool _toldRuleOutOfDate;

    /// <summary>Whether a silent transmitter has given no answer to the link question since the headset last answered; see <see cref="SilentRestarts.ChannelStopped"/>.</summary>
    private bool _channelStopped;

    /// <summary>Whether the access rule installed is an older one than this version's.</summary>
    /// <remarks>
    /// An older rule still gives access, so nothing else would notice it; but
    /// it lets the system put a transmitter to sleep, which can leave it
    /// answering nothing until it is reset. So once a transmitter has stopped
    /// answering, the person is offered the new rule the same way as a first
    /// one; a headset that is only switched off is no reason to ask.
    /// </remarks>
    private bool RuleOutOfDate()
    {
        try
        {
            bool old = File.Exists(UdevRule.InstalledPath) && !UdevRule.IsCurrent(File.ReadAllText(UdevRule.InstalledPath));
            if (old && !_toldRuleOutOfDate)
                AppLog.Write($"headset access: {UdevRule.InstalledPath} is an older rule, which lets the system put the transmitter to sleep; offering this version's");
            _toldRuleOutOfDate = old;
            return old;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private readonly SilentRestarts _restarts = new();

    /// <summary>The ways a device has failed to answer that the log already says, since the headset last answered: no answer at all, or something other than the reply asked for.</summary>
    /// <remarks>Asked every few seconds while the headset reads as off, one line of each is enough.</remarks>
    private readonly HashSet<Type> _toldQuiet = [];

    /// <summary>A device whose answer is in doubt, to ask after the others next time.</summary>
    private ushort? _askLast;

    private static string AdapterName(Route route) => route switch
    {
        Route.ChargingDock => Strings.Get("Adapter_ChargingDock"),
        Route.UsbTransmitter => Strings.Get("Adapter_UsbTransmitter"),
        Route.DirectUsb => Strings.Get("Adapter_Cable"),
        _ => Strings.Get("Adapter_Transmitter"),
    };

    /// <summary>Takes in a transmitter slot the headset sent on its own.</summary>
    /// <remarks>
    /// The slots are read only now and then, and the headset sends a slot
    /// when it changes, so taking it in shows a spare battery going in or out
    /// of the Charging Dock at once rather than minutes later.
    /// </remarks>
    private void TakeSlot(DeviceEvent evt)
    {
        if (!Verbs.TransmitterCategories.Contains(evt.Category)) return;
        if (Transmitters.FromEvent(evt) is not { } slot)
        {
            AppLog.Write($"a {evt.Category} record from the headset did not parse, so the transmitter list was left as it was");
            return;
        }
        var known = Transmitters.With(_known, slot);
        NoteSpare(_known, known, pushed: true);
        _known = known;
        _ui.Post(() => TransmittersChanged?.Invoke());
    }

    /// <summary>
    /// Which transmitter the headset has selected, and whether that is the one
    /// we are talking through. See <see cref="Transmitters.Active"/>.
    /// </summary>
    private (string Name, string Product, bool Here)? Carrying(HeadsetClient client)
    {
        var all = Transmitters.ReadAll(client, TimeSpan.FromMilliseconds(500));

        // A dropped read comes back as four empty slots. Keeping that
        // would wipe the list the moment a reply went missing, so only a
        // read that found something replaces what we knew, and a slot whose
        // record did not parse keeps what we knew of it.
        foreach (var slot in all)
            if (!slot.Unreadable) _toldUnreadable.Remove(slot.Slot);
            else if (_toldUnreadable.Add(slot.Slot))
                AppLog.Write($"headset: transmitter slot {slot.Slot}'s record did not parse, so what Neap knew of it is kept");
        if (all.Any(t => t.Paired))
        {
            var known = Transmitters.AfterRead(_known, all);
            NoteSpare(_known, known, pushed: false);
            _known = known;
            _ui.Post(() => TransmittersChanged?.Invoke());
        }

        // The dock's two lighting brightnesses come back inside its slot and
        // nowhere else, so take them out here or both LED rows have no value.
        var active = all.FirstOrDefault(t => t.Active);
        if (active is not null) _lightingSlot = active.Slot;

        var lighting = Transmitters.Lighting(all);
        if (lighting.Count > 0)
        {
            var values = new Dictionary<string, JsonElement>();
            foreach (var (key, value) in lighting)
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
                    values[key] = JsonSerializer.SerializeToElement(number);
            if (values.Count > 0) Merge(values, authoritative: false);
        }

        if (string.IsNullOrEmpty(active?.Kind)) return null;

        // Compared, not inferred. The slot says which transmitter the headset
        // selected and the transport says which one we opened; if they are
        // the same piece of hardware, the headset is on this one. Both halves
        // are things the device states outright.
        bool here = ushort.TryParse(active!.ProductId,
                        System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out ushort selected)
                    && selected == client.ProductId;

        return (active.Kind, active.ProductId, here);
    }

    /// <summary>
    /// Whether 0x150 has moved since the last look. The first reading only
    /// records it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// That it changed is usable; what it equals is not. It does not mean "2
    /// is on this transmitter": with the Charging Dock the only transmitter
    /// plugged in, the only one paired and the one the headset had selected,
    /// over a headset playing music with its wheels working, 0x150 read 1.
    /// </para>
    /// <para>
    /// It may be the slot number the headset is using (the dock sat in slot 1
    /// and it said 1, and an earlier 2-to-1 change fits a dock in slot 2), but
    /// nothing here depends on that. When it moves, something happened, so the
    /// slots are read, and they say outright which transmitter is selected.
    /// </para>
    /// </remarks>
    private bool LinkFlagMoved()
    {
        if (!TryGetNumberByKey(LinkState.TransmitterFlagKey, out int now)) return false;
        if (now == _lastLinkFlag) return false;
        bool first = _lastLinkFlag is null;
        _lastLinkFlag = now;
        return !first;
    }

    /// <summary>
    /// Say that the headset's settings cannot be reached, and fail whatever
    /// was waiting for them.
    /// </summary>
    private void Unreachable()
    {
        Publish(_link.Unreachable(Plugged() ?? []));
        FailWaiting(_link.Status.Detail);
    }

    /// <summary>The product ids of everything plugged in, or null if they could not be listed.</summary>
    private List<ushort>? Plugged()
    {
        try
        {
            return _devices.Candidates().Select(device => device.ProductId).ToList();
        }
        catch (Exception ex)
        {
            NoteFault("listing devices", ex);
            return null;
        }
    }

    private static string QuietDetail =>
        Strings.Format("Text_ThreeSentences", StateCopy.WhatOff, StateCopy.FixOff, StateCopy.FallbackOff);

    /// <summary>The detail shown when the headset's settings cannot be reached.</summary>
    /// <remarks>
    /// <para>
    /// It leads only with what is true in every case of this state. The
    /// headset may have lost only its settings, with its sound still playing
    /// through the transmitter that is left, so it does not say "if you cannot
    /// hear it". No sound at all, or the headset switched off, is covered by
    /// the last sentence, not led with.
    /// </para>
    /// <para>
    /// Switching off and on comes before CrossPlay because CrossPlay moves
    /// only the sound. The settings stay on the transmitter the headset was
    /// switched on with, and when that one has gone, only switching it off and
    /// on brings them to one that is here.
    /// </para>
    /// </remarks>
    private static string UnreachableDetail =>
        Strings.Format("Text_TwoSentences", StateCopy.WhatUnreachable, StateCopy.FixUnreachable);

    private static string UnreachableNoSoundDetail =>
        Strings.Format("Text_TwoSentences", StateCopy.WhatUnreachableNoSound, StateCopy.FixUnreachable);

    /// <summary>Show a new status, when the tracker decided one.</summary>
    private void Publish(HeadsetStatus? next)
    {
        if (next is null) return;
        var was = _status;

        // Kept across restarts; see LinkTracker.SettingsLeftEarlierWith.
        ushort? left = _link.SettingsLeftWith;
        if (AppSettings.Current.SettingsLeftWith != left)
            AppSettings.Update(s => s.SettingsLeftWith = left);

        // The detail is wording and changes without the state changing, so
        // only a change of state is recorded.
        if (was.Link != next.Link || was.Route != next.Route || was.Adapter != next.Adapter
            || was.Product != next.Product || was.ControlVia != next.ControlVia
            || was.NoSound != next.NoSound)
            AppLog.Write("headset: " + next.Summary);

        _status = next;
        _ui.Post(() => StatusChanged?.Invoke(next));
    }

    /// <summary>Tell the UI, at most once per coalesce window.</summary>
    private void Raise()
    {
        if (Interlocked.Exchange(ref _pendingRaise, 1) == 1) return;

        long due = _lastRaise + (long)(CoalesceWindow.TotalSeconds * Stopwatch.Frequency);
        long now = Stopwatch.GetTimestamp();
        int delay = now >= due ? 0 : (int)((due - now) * 1000 / Stopwatch.Frequency);

        void Fire()
        {
            _lastRaise = Stopwatch.GetTimestamp();
            Interlocked.Exchange(ref _pendingRaise, 0);
            Changed?.Invoke();
        }

        if (delay <= 0) _ui.Post(Fire);
        else _ = Task.Delay(delay).ContinueWith(_ => _ui.Post(Fire));
    }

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

