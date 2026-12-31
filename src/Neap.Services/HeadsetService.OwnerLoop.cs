using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Neap.Core;
using Neap.Core.Connection;
using Neap.Core.Hid;
using Neap.Core.Settings;

namespace Neap.Services;

public sealed partial class HeadsetService : IDisposable
{
    private void Run()
    {
        HeadsetClient? client = null;
        bool primed = false;
        long nextBeat = 0;
        long nextLinkCheck = 0;
        bool linkCheckEnabled = false;
        int unanswered = 0;
        int beats = 0;
        long nextWatch = 0, lastAsk = 0, nextPairingPoll = 0;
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
                    ProbeBluetooth(client);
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
                        if (evt.Values.ContainsKey("290")) RefreshBluetooth(client);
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

                // While pairing mode is active, check live Bluetooth state every
                // couple of seconds so pairing clears automatically when a device
                // connects or the headset's discoverable window expires.
                long pairAt = Stopwatch.GetTimestamp();
                if (primed && client is not null && _bluetooth is { PairingRequested: true, Busy: false }
                    && pairAt >= nextPairingPoll
                    && pairAt - lastAsk >= AskGap.TotalSeconds * Stopwatch.Frequency)
                {
                    RefreshBluetooth(client);
                    lastAsk = Stopwatch.GetTimestamp();
                    nextPairingPoll = lastAsk + LinkCheckTicks;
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
                    if (beat.Count > 0)
                    {
                        if (Merge(beat, authoritative: false)) SyncSwarmActive(client);
                        if (beat.ContainsKey("290")) RefreshBluetooth(client);
                    }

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
        FileBluetooth(null);
        if (_values.IsEmpty && _owned.IsEmpty) return;
        _values.Clear();
        _owned.Clear();
        Raise();
    }
}
