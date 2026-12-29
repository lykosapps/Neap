using System.Globalization;
using System.Text;
using System.Text.Json;
using Neap.Core.Audio;
using Neap.Core.Hid;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Core.Diagnostics;

/// <summary>What the headset, its transmitters and Windows showed at one moment.</summary>
/// <param name="At">When it was taken.</param>
/// <param name="Status">The connection state in one line; see <see cref="Connection.HeadsetStatus.Summary"/>.</param>
/// <param name="Plugged">The Turtle Beach collections Windows has, on every usage page.</param>
/// <param name="Transmitters">The headset's four transmitter slots, or none when they could not be read.</param>
/// <param name="Values">Everything the headset reported, keyed by lowercase hex.</param>
/// <param name="Sound">Where Windows sends sound and how loud, or null when it could not be read.</param>
/// <param name="Unread">What could not be read, and why, one line each.</param>
public sealed record Snapshot(
    DateTime At, string Status, IReadOnlyList<HidDeviceInfo> Plugged,
    IReadOnlyList<Transmitter> Transmitters, IReadOnlyDictionary<string, JsonElement> Values,
    SoundSurvey? Sound, IReadOnlyList<string> Unread);

/// <summary>
/// A record of a stretch of time, for a person to send with a bug report:
/// what was there at the start, everything the headset said, every change
/// Neap asked it for and every level Windows showed in between, what was
/// there at the end, and the app's log.
/// </summary>
/// <remarks>
/// <para>
/// A problem is usually something that happens, not something that is: a
/// volume that drops, a setting that will not stay, a connection that comes
/// and goes. One reading after the fact shows where things settled, not what
/// moved them, so the headset's notifications, Neap's writes and Windows'
/// levels are kept in time order between the two snapshots.
/// </para>
/// <para>
/// A write that was refused or could not be sent says why. One that was
/// sent gets no reply from the headset; what it reports next shows whether
/// it took the value.
/// </para>
/// <para>
/// Unnamed values are kept and marked rather than dropped. They are how a
/// setting nobody has identified yet, or a headset Neap does not know, gets
/// mapped.
/// </para>
/// <para>
/// A level is noted when it changes, not every second. Windows is sampled
/// every second, and a steady level written each time fills the timeline
/// within the hour with lines that say nothing new. The peak moves every
/// second while anything plays, so only its going silent or coming back
/// counts as a change.
/// </para>
/// <para>
/// The timeline stops growing at <see cref="MostLines"/> and says so, so a
/// recording left running cannot grow without limit.
/// </para>
/// </remarks>
/// <param name="app">The app's name and version.</param>
/// <param name="system">The operating system and its version.</param>
public sealed class Recording(string app, string system)
{
    /// <summary>The most lines the timeline keeps.</summary>
    public const int MostLines = 5000;

    private readonly object _gate = new();
    private readonly List<string> _timeline = [];
    private readonly List<string> _skipped = [];
    private readonly HashSet<string> _heard = [];
    private bool _full;
    private Snapshot? _start;
    private Snapshot? _end;
    private SoundSurvey? _lastSound;
    private readonly Dictionary<(bool Output, string Name, int Nth), SoundDevice> _levels = [];
    private string? _lastFailed;
    private string? _lastStatus;

    /// <summary>Values met in the recording that identify one person's hardware: the serial number and the radio addresses.</summary>
    public IReadOnlyList<string> Secrets
    {
        get
        {
            lock (_gate)
            {
                var found = new List<string>();
                foreach (var snapshot in new[] { _start, _end })
                {
                    if (snapshot is null) continue;
                    if (snapshot.Values.TryGetValue(SerialHex, out var serial)) found.Add(DeviceEvent.Render(serial));
                    found.AddRange(snapshot.Transmitters.Select(t => t.Address));
                }
                return found.Where(s => s.Length > 0).Distinct().ToList();
            }
        }
    }

    private static readonly string SerialHex = Registry.ByName["serial_number"].Key.ToString("x", CultureInfo.InvariantCulture);

    /// <summary>Takes the snapshot the recording starts from.</summary>
    public void Began(Snapshot snapshot)
    {
        lock (_gate)
        {
            _start = snapshot;
            _lastSound = snapshot.Sound;
            _lastStatus = snapshot.Status;
        }
    }

    /// <summary>Notes a change in the headset's connection state.</summary>
    public void StatusChanged(DateTime at, string summary)
    {
        lock (_gate)
        {
            if (string.Equals(summary, _lastStatus, StringComparison.Ordinal)) return;
            _lastStatus = summary;
            Add(at, $"status   {summary}");
        }
    }

    /// <summary>Notes something the headset said.</summary>
    public void Heard(DateTime at, DeviceEvent evt)
    {
        lock (_gate)
            foreach (var pair in evt.Values.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                _heard.Add(pair.Key);
                Add(at, $"headset  {evt.Kind}/{evt.Category}  {Value(pair.Key, pair.Value)}");
            }
    }

    /// <summary>Notes a change Neap asked the headset for, and why it was not sent if it was not.</summary>
    public void Wrote(DateTime at, WriteAttempt write)
    {
        string line = write.Name is { } name
            ? $"{"",-7} {name,-26} {write.Value}"
            : Value(write.Key.ToString("x", CultureInfo.InvariantCulture), write.Value,
                write.Setting?.ToString("x", CultureInfo.InvariantCulture));
        lock (_gate) Add(at, write.Refused is null ? $"write    {line}" : $"write    {line}  not sent: {write.Refused}");
    }

    /// <summary>Notes any change to the levels Windows shows, or to where it sends sound.</summary>
    public void Sampled(DateTime at, SoundSurvey sound)
    {
        lock (_gate)
        {
            if (_lastSound is { } last)
                foreach (var now in sound.Defaults)
                {
                    var was = last.Defaults.FirstOrDefault(d => d.Output == now.Output && d.Role == now.Role);
                    if (was is null || was.Device != now.Device) Add(at, $"default  {Default(now)}");
                }
            _lastSound = sound;
            _lastFailed = null;
            var present = Keyed(sound.Devices);
            foreach (var (key, device) in present)
            {
                if (_levels.TryGetValue(key, out var was) && Steady(was) == Steady(device)) continue;
                _levels[key] = device;
                Add(at, $"sound    {Level(device)}");
            }
            foreach (var gone in _levels.Keys.Where(key => !present.ContainsKey(key)).ToList())
            {
                Add(at, $"sound    {Device(_levels[gone])}  no longer active");
                _levels.Remove(gone);
            }
        }
    }

    /// <summary>Each device under a key of its own, which a second device with the same name does not share.</summary>
    /// <remarks>
    /// A survey names no device by anything but its name, and two of the
    /// headset's outputs can share one. Told apart by their order among those
    /// of that name, each is compared with its own last reading rather than
    /// with the other's, which would report both on every second.
    /// </remarks>
    private static Dictionary<(bool Output, string Name, int Nth), SoundDevice> Keyed(IReadOnlyList<SoundDevice> devices)
    {
        var keyed = new Dictionary<(bool, string, int), SoundDevice>();
        foreach (var device in devices)
        {
            int nth = 0;
            while (keyed.ContainsKey((device.Output, device.Name, nth))) nth++;
            keyed[(device.Output, device.Name, nth)] = device;
        }
        return keyed;
    }

    /// <summary>Notes something that could not be read during the recording, once until a reading succeeds.</summary>
    /// <remarks>
    /// What a system cannot do fails the same way every second, and a line a
    /// second for it fills the timeline with one fact.
    /// </remarks>
    public void Failed(DateTime at, string what)
    {
        lock (_gate)
        {
            if (what == _lastFailed) return;
            _lastFailed = what;
            Add(at, $"failed   {what}");
        }
    }

    /// <summary>Marks the start of a guided capture step in the timeline.</summary>
    public void MarkStep(DateTime at, string step)
    {
        lock (_gate) Add(at, $"step     {step}");
    }

    /// <summary>Notes a guided capture step the person skipped, both in the timeline and for the GitHub issue form.</summary>
    public void SkipStep(DateTime at, string step)
    {
        lock (_gate)
        {
            if (!_skipped.Contains(step, StringComparer.Ordinal)) _skipped.Add(step);
            Add(at, $"skipped  {step}");
        }
    }

    /// <summary>Removes a step from the skipped list when the person goes back and completes it.</summary>
    public void UnskipStep(string step)
    {
        lock (_gate) _skipped.Remove(step);
    }

    /// <summary>Notes the headset values that changed between two snapshots around a Swarm II change.</summary>
    public void NoteDiff(DateTime at, string label, IReadOnlyList<ValueDiff> diffs)
    {
        lock (_gate)
        {
            if (diffs.Count == 0)
            {
                Add(at, $"diff     {label}: no headset values changed");
                return;
            }
            foreach (var diff in diffs)
                Add(at, $"diff     {label}: {FormatDiff(diff)}");
        }
    }

    private static string FormatDiff(ValueDiff diff) => diff switch
    {
        { Before: null, After: { } after } => $"{Value(diff.Key, after)}  (new)",
        { Before: { } before, After: null } => $"{Value(diff.Key, before)}  (no longer reported)",
        _ => $"{Value(diff.Key, diff.After ?? "")}  (was {diff.Before})",
    };

    /// <summary>Takes the snapshot the recording ends with.</summary>
    public void Ended(Snapshot snapshot)
    {
        lock (_gate) _end = snapshot;
    }

    private void Add(DateTime at, string line)
    {
        if (_full) return;
        if (_timeline.Count >= MostLines)
        {
            _timeline.Add(Invariant($"{at:HH:mm:ss.f}  later lines were not kept: the recording reached {MostLines} lines"));
            _full = true;
            return;
        }
        _timeline.Add(Invariant($"{at:HH:mm:ss.f}  {line}"));
    }

    /// <summary>Whether the hardware plugged in is Turtle Beach's but none of it is hardware Neap knows; see <see cref="IssueForm.SupportRequest"/>.</summary>
    public bool ForAnotherHeadset
    {
        get
        {
            lock (_gate) return IssueForm.SupportRequest(Plugged());
        }
    }

    /// <summary>Which of Neap's functions the headset reported the values for; see <see cref="HeadsetCheck"/>.</summary>
    public HeadsetFindings Findings()
    {
        lock (_gate)
        {
            var reported = new HashSet<string>(_heard, StringComparer.Ordinal);
            var moved = new HashSet<string>(_heard, StringComparer.Ordinal);
            foreach (var snapshot in new[] { _start, _end })
                if (snapshot is not null) reported.UnionWith(snapshot.Values.Keys);
            if (_start is { } start && _end is { } end)
                foreach (var (key, value) in end.Values)
                    if (start.Values.TryGetValue(key, out var was) && DeviceEvent.Render(was) != DeviceEvent.Render(value))
                        moved.Add(key);
            return HeadsetCheck.Of(reported, moved);
        }
    }

    /// <summary>The form on GitHub to send this recording with, filled in; see <see cref="IssueForm"/>.</summary>
    /// <remarks>A request to support another headset carries the <see cref="Findings"/> and USB product name with it.</remarks>
    public Uri Issue()
    {
        lock (_gate)
        {
            var plugged = Plugged();
            var names = ProductNames();
            string? headsetName = plugged
                .Select(p => names.TryGetValue(p, out var n) ? n : null)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
            bool support = IssueForm.SupportRequest(plugged);
            return IssueForm.For(plugged, app, system,
                support ? Findings().Summary : null,
                support && _skipped.Count > 0 ? string.Join(", ", _skipped) : null,
                names,
                support ? headsetName : null);
        }
    }

    /// <summary>USB product names by uppercase product id from the start and end snapshots. Under the gate.</summary>
    private Dictionary<string, string> ProductNames()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var device in new[] { _start, _end }.SelectMany(s => s?.Plugged ?? []))
        {
            if (string.IsNullOrWhiteSpace(device.ProductName)) continue;
            string id = device.ProductId.ToString("X4", CultureInfo.InvariantCulture);
            names.TryAdd(id, device.ProductName.Trim());
        }
        return names;
    }

    /// <summary>The product ids plugged in at the start or the end. Under the gate.</summary>
    private List<string> Plugged() => new[] { _start, _end }
        .SelectMany(s => s?.Plugged ?? [])
        .Select(d => d.ProductId.ToString("X4", CultureInfo.InvariantCulture))
        .ToList();

    /// <summary>The recording as text, with everything that identifies the person blanked.</summary>
    /// <param name="log">The app's log, oldest line first.</param>
    /// <param name="redaction">What to blank; built from <see cref="Secrets"/> and the PC.</param>
    public string Write(IReadOnlyList<string> log, Redaction redaction)
    {
        var text = new StringBuilder();
        lock (_gate)
        {
            text.AppendLine("Neap recording");
            text.AppendLine(Culture, $"App: {app}");
            text.AppendLine(Culture, $"System: {system}");
            if (_start is { } first)
            {
                text.AppendLine(Invariant($"Started: {first.At:yyyy-MM-dd HH:mm:ss}"));
                if (_end is { } last)
                    text.AppendLine(Invariant($"Ended: {last.At:yyyy-MM-dd HH:mm:ss}, {Duration(last.At - first.At)}"));
            }

            if (_start is { } start)
            {
                text.AppendLine().AppendLine("== At the start ==");
                WriteSnapshot(text, start, since: null);
            }

            text.AppendLine().AppendLine("== During ==");
            if (_timeline.Count == 0) text.AppendLine("Nothing happened.");
            foreach (string line in _timeline) text.AppendLine(line);

            if (_end is { } end)
            {
                text.AppendLine().AppendLine("== At the end ==");
                WriteSnapshot(text, end, since: _start);
            }
        }

        text.AppendLine().AppendLine("== App log ==");
        foreach (string line in log) text.AppendLine(line);
        return redaction.Apply(text.ToString());
    }

    private static void WriteSnapshot(StringBuilder text, Snapshot snapshot, Snapshot? since)
    {
        text.AppendLine(Culture, $"Headset: {snapshot.Status}");

        text.AppendLine("Plugged in:");
        if (snapshot.Plugged.Count == 0) text.AppendLine("  nothing from Turtle Beach");
        foreach (var device in snapshot.Plugged)
        {
            string name = string.IsNullOrWhiteSpace(device.ProductName) ? "" : $" \"{device.ProductName.Trim()}\"";
            text.AppendLine(Invariant($"  {Named(device.ProductId.ToString("X4", CultureInfo.InvariantCulture))}{name}, usage page {device.UsagePage:x4}"));
        }

        if (snapshot.Transmitters.Count > 0)
        {
            text.AppendLine("Transmitter slots:");
            foreach (var slot in snapshot.Transmitters)
                text.AppendLine(slot.Paired
                    ? $"  {slot.Slot}  {slot.Kind} ({slot.ProductId}), firmware {slot.Firmware}, "
                      + $"address {slot.Address}{(slot.Active ? ", in use" : "")}"
                      + $"  info [{string.Join(", ", slot.Info)}]  control [{string.Join(", ", slot.Control)}]"
                    : slot.Unreadable ? $"  {slot.Slot}  did not parse"
                    : slot.Answered ? $"  {slot.Slot}  empty" : $"  {slot.Slot}  no answer");
        }

        var values = snapshot.Values.OrderBy(p => Order(p.Key)).ThenBy(p => p.Key, StringComparer.Ordinal).ToList();
        if (since is null)
        {
            int unnamed = values.Count(p => NameOf(p.Key) is null);
            text.AppendLine(Invariant($"Headset values: {values.Count}, {unnamed} not yet identified"));
            foreach (var pair in values) text.AppendLine(Culture, $"  {Value(pair.Key, pair.Value)}");
        }
        else
        {
            var changed = values.Where(p => !since.Values.TryGetValue(p.Key, out var was)
                                            || DeviceEvent.Render(was) != DeviceEvent.Render(p.Value)).ToList();
            var gone = since.Values.Keys.Where(k => !snapshot.Values.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
            text.AppendLine(changed.Count + gone.Count == 0
                ? "Headset values: none changed since the start"
                : "Headset values changed since the start:");
            foreach (var pair in changed)
                text.AppendLine(since.Values.TryGetValue(pair.Key, out var was)
                    ? $"  {Value(pair.Key, pair.Value)}  (was {DeviceEvent.Render(was)})"
                    : $"  {Value(pair.Key, pair.Value)}  (new)");
            foreach (string key in gone) text.AppendLine(Culture, $"  0x{key,-5} {NameOf(key) ?? Unnamed,-26} no longer reported");
        }

        if (snapshot.Sound is { } sound)
        {
            text.AppendLine("Sound:");
            foreach (var role in sound.Defaults) text.AppendLine(Culture, $"  {Default(role)}");
            text.AppendLine(Culture, $"  headset output format: {sound.OutputFormat}");
            text.AppendLine(Culture, $"  headset microphone format: {sound.InputFormat}");
            if (sound.Devices.Count == 0) text.AppendLine("  none of the headset's devices are active in Windows");
            foreach (var device in sound.Devices) text.AppendLine(Culture, $"  {Level(device)}");
        }

        if (snapshot.Unread.Count > 0)
        {
            text.AppendLine("Could not read:");
            foreach (string line in snapshot.Unread) text.AppendLine(Culture, $"  {line}");
        }
    }

    private const string Unnamed = "not yet identified";

    private static string Value(string key, JsonElement value) => Value(key, DeviceEvent.Render(value));

    /// <param name="key">The key, as lowercase hex.</param>
    /// <param name="value">The value, as written.</param>
    /// <param name="named">The key to name it by, where that is another; see <see cref="WriteAttempt.Setting"/>.</param>
    private static string Value(string key, string value, string? named = null) =>
        $"0x{key,-5} {NameOf(named ?? key) ?? Unnamed,-26} {value}";

    private static string? NameOf(string key) =>
        int.TryParse(key, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int number)
        && Registry.ByKey.TryGetValue(number, out var setting) ? setting.Name : null;

    /// <summary>Numeric order for hex keys; anything else after them.</summary>
    private static int Order(string key) =>
        int.TryParse(key, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue;

    /// <summary>The device Windows uses for a role, named only when it is the headset's.</summary>
    /// <remarks>
    /// A device a person named, such as their own earbuds, often carries their
    /// name, and Redaction cannot tell it apart. That the default is not the
    /// headset is what a report needs.
    /// </remarks>
    private static string Default(SoundDefault role) =>
        $"{(role.Output ? "output" : "input"),-6} {role.Role,-14} "
        + (role.Device.Length == 0 ? "(none)"
            : role.Product.Length == 0 ? "another device"
            : $"{role.Device}  [{Named(role.Product)}]");

    private static string Device(SoundDevice device) =>
        $"{(device.Output ? "output" : "input")} {device.Name} [{Named(device.Product)}]";

    /// <summary>A device's level with its peak cut to sound or silence, for telling whether it changed.</summary>
    private static string Steady(SoundDevice device) => Level(device with { Peak = device.Peak < Quietest ? 0 : 1 });

    /// <summary>The quietest peak a level line shows as anything but silence.</summary>
    private const float Quietest = 0.0005f;

    private static string Level(SoundDevice device)
    {
        string line = Invariant(
            $"{Device(device)}  {device.Percent}%{(device.Muted ? " muted" : "")}  peak {device.Peak:0.000}");
        if (device.Apps.Count == 0) return line;
        return line + "  apps: " + string.Join(", ", device.Apps.Select(a =>
            Invariant($"{a.Name} {a.Percent}%{(a.Muted ? " muted" : "")}{(a.Playing ? " playing" : "")}")));
    }

    private static string Named(string product) =>
        Transmitters.Hardware.TryGetValue(product, out var name) ? $"{name} {product}" : product;

    private static string Duration(TimeSpan length) =>
        length.TotalMinutes >= 1
            ? Invariant($"{(int)length.TotalMinutes} min {length.Seconds} s")
            : Invariant($"{length.Seconds} s");

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
