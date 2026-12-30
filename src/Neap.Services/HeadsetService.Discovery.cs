using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Neap.Core;
using Neap.Core.Connection;
using Neap.Core.Hid;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Services;

public sealed partial class HeadsetService : IDisposable
{
    /// <summary>Whether the devices have been asked since the app started.</summary>
    private bool _askedBefore;

    /// <summary>How long each device is given the first time: longer than later, so a slow answer is not taken for silence.</summary>
    private static readonly TimeSpan FirstAsk = TimeSpan.FromSeconds(3);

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
}
