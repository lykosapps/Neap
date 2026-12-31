using System.Globalization;
using Neap.Core;
using Neap.Core.Connection;
using Neap.Core.Firmware;

namespace Neap.Services;

/// <summary>How applying the edits, or restoring a backup, ended.</summary>
public enum ApplyResult
{
    /// <summary>Every section was written and read back as written.</summary>
    Done,

    /// <summary>Every section was written, but could not be read back to check it.</summary>
    NotReadBack,

    /// <summary>The person stopped while Neap was waiting for the headset in download mode, before anything was written.</summary>
    Cancelled,

    /// <summary>The person stopped while Neap was waiting to plug in again, after part of the change was written.</summary>
    StoppedPartWritten,

    /// <summary>The person stopped before a section that did not read back as written could be put back.</summary>
    StoppedBeforePutBack,

    /// <summary>The firmware on the chip is not the build the edits are made for, so nothing was written.</summary>
    Refused,

    /// <summary>A section did not read back as written, and the headset put stock back in it itself.</summary>
    Reverted,

    /// <summary>Putting back one section alone would leave an edit half on, so nothing was written; see <see cref="FirmwareEdit.LeftHalfOn"/>.</summary>
    LeavesHalfOn,

    /// <summary>A step failed before anything was written to the headset; the app log says why.</summary>
    FailedBeforeWrite,

    /// <summary>A section did not read back as written, and putting back what was there did not read back either.</summary>
    PutBackFailed,

    /// <summary>A step failed after writing began; the app log says why.</summary>
    Failed,
}

/// <summary>Where applying has got to.</summary>
/// <param name="Step">The step under way.</param>
/// <param name="Session">Which session in download mode, from 1, or 0 before the first.</param>
/// <param name="Sessions">How many sessions the plan needs.</param>
/// <param name="Since">When the step started, for a step whose progress is told by time.</param>
/// <param name="Again">Whether this plug-in comes after a write to the same device, so the cable is to be unplugged and plugged in again.</param>
/// <param name="Target">Which device this step asks for: the headset or its transmitter.</param>
public sealed record ApplyProgress(EditStep Step, int Session, int Sessions, DateTime Since, bool Again = false, EditTarget Target = EditTarget.Headset);

/// <summary>How applying ended, and where.</summary>
/// <param name="Result">How it ended.</param>
/// <param name="Stopped">The step it stopped at, or null if every step finished.</param>
/// <param name="Backups">The backups made on the way.</param>
/// <param name="Target">Which device the outcome instructions refer to: headset when any headset edit ran, else transmitter.</param>
public sealed record ApplyOutcome(ApplyResult Result, EditStep? Stopped, IReadOnlyList<string> Backups, EditTarget Target = EditTarget.Headset);

/// <summary>
/// Firmware edits on the connected headset: which fit it, which are on, and
/// applying the ones ticked.
/// </summary>
/// <remarks>
/// <para>
/// The rules are <see cref="FirmwareEdit"/>'s. This runs the plan on the
/// headset's <see cref="IFirmwareWriter"/> a session at a time, says each step
/// in the app log, so a recording shows exactly what was written, and stops at
/// the first step that fails. The plan's order leaves a headset that starts
/// wherever it stops.
/// </para>
/// <para>
/// A headset with no writer can be looked at but not changed: its edits are
/// listed with their state read from its flash, and <see cref="CanWrite"/> is false.
/// </para>
/// </remarks>
/// <param name="headset">The headset whose firmware is read and written.</param>
/// <param name="writer">What writes it, or null for a headset this build cannot write.</param>
/// <param name="programs">Every program running, by process name, to look for Swarm II.</param>
public sealed class FirmwareEditService(HeadsetService headset, IFirmwareWriter? writer, Func<IReadOnlyCollection<string>> programs)
{
    /// <summary>The flash read or the running state changed.</summary>
    public event Action? Changed;

    /// <summary>Gets whether this headset's firmware can be written by this build of Neap.</summary>
    public bool CanWrite => writer is not null;

    /// <summary>Gets whether applying or a restore is under way.</summary>
    public bool Busy { get; private set; }

    /// <summary>Gets the bytes last read at each place an edit changes, by address, or null where the flash could not be read.</summary>
    public IReadOnlyDictionary<int, byte[]>? Flash { get; private set; }

    /// <summary>Gets the firmware version the headset reports, or the one it last reported while it is off.</summary>
    public string? Build => Seen().Build;

    /// <summary>Gets the edits made for the headset, connected or last seen.</summary>
    public IReadOnlyList<FirmwareEdit> Edits => FirmwareEdit.For(Seen().Model);

    /// <summary>Gets the edits made for one device on this headset, connected or last seen.</summary>
    public IReadOnlyList<FirmwareEdit> EditsFor(EditTarget target) =>
        Edits.Where(edit => edit.Target == target).ToList();

    /// <summary>Gets the edits on now across all devices, or null where any is not known.</summary>
    public IReadOnlySet<FirmwareEdit>? Installed => FirmwareEdit.InstalledIn(Edits, Build, Flash);

    /// <summary>Gets the edits on now for one device, or null where any edit for that device is not known.</summary>
    public IReadOnlySet<FirmwareEdit>? InstalledFor(EditTarget target) =>
        FirmwareEdit.InstalledIn(EditsFor(target), Build, Flash);

    /// <summary>Gets the edits confirmed as installed across all devices.</summary>
    public IReadOnlySet<FirmwareEdit> KnownInstalled => FirmwareEdit.KnownInstalledIn(Edits, Build, Flash);

    /// <summary>Gets the edits confirmed as installed for one device.</summary>
    public IReadOnlySet<FirmwareEdit> KnownInstalledFor(EditTarget target) =>
        FirmwareEdit.KnownInstalledIn(EditsFor(target), Build, Flash);

    /// <summary>Gets the installed choice id for each multi-choice edit that is currently installed.</summary>
    public IReadOnlyDictionary<FirmwareEdit, string> InstalledChoicesFor(EditTarget target)
    {
        var map = new Dictionary<FirmwareEdit, string>();
        foreach (var edit in EditsFor(target))
            if (edit.ChoiceIn(Build, Flash) is { } choice)
                map[edit] = choice.Id;
        return map;
    }

    /// <summary>Gets what Neap knows of the headset before writing.</summary>
    /// <remarks>
    /// <para>
    /// The person need not have the headset on to apply: what was last seen of
    /// it stands in while it is off, for <see cref="BatteryFresh"/>, and the
    /// sections themselves are read in download mode before anything is written.
    /// </para>
    /// <para>
    /// Swarm II is not looked for here, as this is asked for on every redraw
    /// and looking lists every program: see <see cref="SwarmRunning"/>.
    /// </para>
    /// </remarks>
    public EditReadiness Readiness
    {
        get
        {
            var seen = Seen();
            bool fresh = seen.At is { } at && DateTime.UtcNow - at < BatteryFresh;
            bool transmitter = headset.Status.Route is Route.ChargingDock or Route.UsbTransmitter
                && headset.Status.Link is Link.Connected or Link.Quiet or Link.Silent;
            return new(Connected || (fresh && seen.Build is not null), seen.Build, fresh ? seen.Battery : null, SwarmRunning: false, TransmitterConnected: transmitter);
        }
    }

    /// <summary>Whether a backup can be put back on the headset as it is now; see <see cref="FirmwareBackup.Judge"/>.</summary>
    public BackupFit Fit(FirmwareBackup? named, ReadOnlySpan<byte> bytes) =>
        FirmwareBackup.Judge(named, bytes, Build, writer?.FactorySections ?? FirmwareEdit.FactorySections, Flash);

    /// <summary>Whether Swarm II is running, and could talk to the headset during a write.</summary>
    /// <remarks>Looked for as a write is asked for and again as it starts, not on every redraw.</remarks>
    public bool SwarmRunning() => FirmwareEdit.SwarmIn(programs());

    /// <summary>How long what was last seen of a headset that is off still counts.</summary>
    public static readonly TimeSpan BatteryFresh = TimeSpan.FromMinutes(30);

    private bool Connected => headset.Status.Link == Link.Connected;

    private (HeadsetModel? Model, string? Build, int? Battery, DateTime? At) _seen = (
        HeadsetModels.All.FirstOrDefault(model => model.Name == AppSettings.Current.FirmwareSeenHeadset),
        AppSettings.Current.FirmwareSeenBuild, null, null);

    /// <summary>Gets whether firmware edits are offered: in a release that has them, for the headset connected or last seen.</summary>
    /// <remarks>
    /// The headset last seen counts across a restart, as one an edit has
    /// stopped starting never connects again, and the page is the way to
    /// restore it. Its battery is not kept, so the edits cannot be applied
    /// until it connects.
    /// </remarks>
    public bool Offered => FirmwareEdit.Released && Edits.Count > 0;

    /// <summary>The headset as it is now, remembered so it still stands once the headset is switched off.</summary>
    /// <remarks>A headset with edits made for it is also kept in the settings; see <see cref="Offered"/>.</remarks>
    private (HeadsetModel? Model, string? Build, int? Battery, DateTime? At) Seen()
    {
        if (!Connected) return _seen;
        var model = headset.Model ?? _seen.Model;
        string? build = headset.GetText("firmware_version") ?? _seen.Build;
        int? level = headset.TryGetNumberByKey(Battery.Key, out int battery) ? battery : _seen.Battery;
        _seen = (model, build, level, DateTime.UtcNow);
        var saved = AppSettings.Current;
        if (FirmwareEdit.For(model).Count > 0 && (saved.FirmwareSeenHeadset != model!.Name || saved.FirmwareSeenBuild != build))
            AppSettings.Update(settings => (settings.FirmwareSeenHeadset, settings.FirmwareSeenBuild) = (model.Name, build));
        return _seen;
    }

    /// <summary>Gets the folder backups are saved in.</summary>
    public static string BackupFolder => Path.Combine(AppFolder.Path, "Firmware backups");

    /// <summary>Gets the backups saved so far, newest first.</summary>
    public static IReadOnlyList<FirmwareBackup> Backups => Directory.Exists(BackupFolder)
        ? Directory.EnumerateFiles(BackupFolder, "*.bin")
            .Select(FirmwareBackup.Of)
            .OfType<FirmwareBackup>()
            .OrderByDescending(backup => backup.Taken)
            .ToList()
        : [];

    /// <summary>Whether an edit is on the connected device.</summary>
    public EditStatus StatusOf(FirmwareEdit edit) => edit.StatusIn(Build, Flash);

    /// <summary>Which non-factory choice is installed for a multi-choice edit, or null.</summary>
    public EditChoice? ChoiceOf(FirmwareEdit edit) => edit.ChoiceIn(Build, Flash);

    /// <summary>What applying these edits would write for one device.</summary>
    public EditPlan Plan(EditTarget target, IReadOnlySet<FirmwareEdit> wanted, IReadOnlyDictionary<FirmwareEdit, string>? wantedChoices = null) =>
        FirmwareEdit.Plan(EditsFor(target), wanted, InstalledFor(target), wantedChoices, InstalledChoicesFor(target));

    /// <summary>Reads the flash again at every place the headset's edits change.</summary>
    /// <remarks>
    /// A read already under way is not started twice. While the headset is
    /// off, the last read stands, and so it does when the headset goes during
    /// the read: callers wait on this from event handlers, where a throw would
    /// end the app.
    /// </remarks>
    public async Task ReadFlash()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            var read = await ReadEditedFlash();
            if (Connected) Flash = read;
            else if (read is not null)
            {
                var merged = Flash is null ? new Dictionary<int, byte[]>() : new Dictionary<int, byte[]>(Flash);
                foreach (var (address, bytes) in read) merged[address] = bytes;
                Flash = merged;
            }
        }
        catch (Exception ex) when (ex is HeadsetUnavailableException or IOException or TimeoutException)
        {
            AppLog.Write($"firmware edits: the flash read stopped, so the last read stands: {ex.Message}");
        }
        finally
        {
            _reading = false;
        }
        Changed?.Invoke();
    }

    private bool _reading;

    private static readonly TimeSpan FlashWait = TimeSpan.FromMilliseconds(500);

    /// <summary>The bytes at every place the headset's or transmitter's edits change, or null when none could be read.</summary>
    private async Task<IReadOnlyDictionary<int, byte[]>?> ReadEditedFlash()
    {
        var link = headset.Status.Link;
        bool hasTransmitter = headset.Status.Route is Route.ChargingDock or Route.UsbTransmitter
            && link is Link.Connected or Link.Quiet or Link.Silent;
        var edits = Edits;
        if (edits.Count == 0 || (link != Link.Connected && !hasTransmitter))
        {
            AppLog.Write(edits.Count == 0
                ? "firmware edits: the flash is not read, as no edits are known for this headset yet"
                : "firmware edits: the flash is not read while neither headset nor transmitter is connected");
            return null;
        }
        var read = await headset.Post(client =>
        {
            var bytes = new Dictionary<int, byte[]>();
            foreach (var edit in edits)
            {
                if (edit.Target == EditTarget.Headset && link != Link.Connected) continue;
                var editBytes = new Dictionary<int, byte[]>();
                bool ok = true;
                foreach (var change in edit.Changes)
                {
                    if (client.ReadFlash(change.Address, change.Factory.Count, FlashWait, edit.Target) is not { } run)
                    {
                        ok = false;
                        break;
                    }
                    // A read can come back wrong, most often straight after the headset connects, and would show
                    // an edit that is intact as changed by something else. So a read that fits neither is asked again.
                    if (!edit.Accounts(change, run))
                    {
                        AppLog.Write(string.Create(CultureInfo.InvariantCulture,
                            $"firmware edits: {change.Address:X8} read as neither the factory's bytes nor the edit's, so it is read again"));
                        if (client.ReadFlash(change.Address, change.Factory.Count, FlashWait, edit.Target) is not { } again)
                        {
                            ok = false;
                            break;
                        }
                        run = again;
                    }
                    editBytes[change.Address] = run;
                }
                if (ok)
                    foreach (var (address, run) in editBytes) bytes[address] = run;
                else
                    AppLog.Write($"firmware edits: {edit.Id} could not be read");
            }
            return bytes.Count == 0 ? null : bytes;
        });
        if (read is null) AppLog.Write("firmware edits: the flash could not be read");
        else AppLog.Write($"firmware edits: read {string.Join(", ", edits.Select(edit => $"{edit.Id} {edit.StatusIn(Build, read)}"))}");
        return read;
    }

    /// <summary>Writes what it takes to have exactly these edits and choices on for one device, one step at a time.</summary>
    /// <param name="target">Which device to write: the headset or its transmitter.</param>
    /// <param name="wanted">The edits ticked or set to a non-factory choice for this device. None is restoring factory.</param>
    /// <param name="wantedChoices">For multi-choice edits in <paramref name="wanted"/>, the chosen option id.</param>
    /// <param name="report">Told each step as it starts, and how far the write has got.</param>
    /// <param name="cancel">Stops a wait for the device in download mode; nothing else can be stopped part way.</param>
    public async Task<ApplyOutcome> Apply(EditTarget target, IReadOnlySet<FirmwareEdit> wanted,
        IReadOnlyDictionary<FirmwareEdit, string>? wantedChoices, Action<ApplyProgress> report, CancellationToken cancel)
    {
        if (writer is null) throw new InvalidOperationException("this headset's firmware cannot be written by this build");
        var deviceEdits = EditsFor(target);
        bool reachable = target == EditTarget.Headset ? Connected : Readiness.TransmitterConnected;
        var plan = reachable
            ? Plan(target, wanted, wantedChoices)
            : FirmwareEdit.Plan(deviceEdits, wanted, null, wantedChoices);
        var sessions = FirmwareEdit.Sessions(plan);
        string build = Build ?? "unknown";
        AppLog.Write(string.Create(CultureInfo.InvariantCulture,
            $"firmware edits ({target}): applying [{string.Join(", ", wanted.Select(edit => edit.Id))}], {plan.Sectors.Count} sections in {sessions.Count} sessions: {string.Join(", ", plan.Sectors.Select(sector => sector.ToString("X8", CultureInfo.InvariantCulture)))}"));

        return await Run(sessions.Count, target, report, cancel: cancel, steps: async say =>
        {
            _target = target;
            say(EditStep.Check, 0);
            var blockers = FirmwareEdit.Blockers(plan.Changing, Readiness with { SwarmRunning = SwarmRunning() });
            if (blockers.Count > 0) return Stop(ApplyResult.FailedBeforeWrite, $"not ready: {string.Join(", ", blockers)}");

            int session = 0;
            foreach (var group in sessions)
            {
                session++;
                if (writer.Held && _target != group.Target) writer.LetGo();
                _target = group.Target;
                // The chip stays held after a session that wrote nothing; after a write it has restarted.
                if (!writer.Held) await PlugIn(group.Target, say, session, cancel);
                say(EditStep.Backup, session);
                var before = new List<(int Sector, byte[] Bytes)>();
                var after = new List<(int Sector, byte[] Bytes)>();
                foreach (int sector in group.Sectors)
                {
                    byte[] held = await writer.Read(sector);
                    // Checked before it is saved: a refused section is not written, so needs no backup, and saved it
                    // would become the newest one, which the page lists as the way back and Restore then refuses.
                    if (FirmwareEdit.Compose(sector, held, wanted, writer.FactorySections, wantedChoices) is not { } section)
                        return Stop(ApplyResult.Refused, Hex($"section {sector:X8} holds something other than the factory firmware and Neap's edits, so it is neither saved nor written"));
                    Backed(SaveBackup(sector, held, build));
                    before.Add((sector, held));
                    after.Add((sector, section));
                }
                if (after.Zip(before).All(pair => pair.First.Bytes.AsSpan().SequenceEqual(pair.Second.Bytes)))
                {
                    AppLog.Write($"firmware edits: session {session} already holds what is wanted; nothing written");
                    Known(before);
                    continue;
                }

                if (await WriteAndCheck(after, group.Target, say, session)) continue;
                AppLog.Write($"firmware edits: session {session} did not read back as written; putting back what was there");
                _puttingBack = true;
                await PlugIn(group.Target, say, session, cancel);
                return await WriteAndCheck(before, group.Target, say, session)
                    ? Stop(ApplyResult.Reverted, "a section did not read back as written; what was there before is back")
                    : Stop(ApplyResult.PutBackFailed, "a section did not read back as written, and putting back what was there did not read back either");
            }
            return Stop(ApplyResult.Done, "every section written and read back");
        });
    }

    /// <summary>Writes a section back as a backup holds it, for a headset or transmitter an edit has left unwell.</summary>
    public async Task<ApplyOutcome> Restore(FirmwareBackup backup, Action<ApplyProgress> report, CancellationToken cancel)
    {
        if (writer is null) throw new InvalidOperationException("this headset's firmware cannot be written by this build");
        AppLog.Write($"firmware edits: restoring {Path.GetFileName(backup.File)}");
        var target = FirmwareEdit.TargetOf(backup.Sector);

        return await Run(1, target, report, cancel: cancel, steps: async say =>
        {
            _target = target;
            byte[] saved = await File.ReadAllBytesAsync(backup.File, cancel);
            if (saved.Length != FirmwareEdit.SectorSize) return Stop(ApplyResult.Refused, $"{Path.GetFileName(backup.File)} is not a whole section");
            if (!writer.FactorySections.ContainsKey(backup.Sector))
                return Stop(ApplyResult.Refused, Hex($"section {backup.Sector:X8} is not a section Neap writes"));
            if (Build is { } build && backup.FirmwareBuild != build)
                return Stop(ApplyResult.Refused, $"{Path.GetFileName(backup.File)} is from firmware {backup.FirmwareBuild}, not {build}");
            if (!FirmwareEdit.IsKnownSection(backup.Sector, saved, writer.FactorySections))
                return Stop(ApplyResult.Refused, $"{Path.GetFileName(backup.File)} holds something other than the factory firmware and Neap's edits");
            if (SwarmRunning()) return Stop(ApplyResult.FailedBeforeWrite, "not ready: SwarmRunning");
            await PlugIn(target, say, 1, cancel);
            say(EditStep.Backup, 1);
            // The sections an edit shares with this one are read as the device holds them now, to see what putting this one back leaves.
            var after = new Dictionary<int, byte[]> { [backup.Sector] = saved };
            foreach (int other in FirmwareEdit.All.Where(edit => edit.Sectors.Contains(backup.Sector))
                .SelectMany(edit => edit.Sectors).Where(sector => sector != backup.Sector).Distinct())
                after[other] = await writer.Read(other);
            if (FirmwareEdit.LeftHalfOn(after) is { } split)
                return Stop(ApplyResult.LeavesHalfOn, $"putting back {Path.GetFileName(backup.File)} alone would leave {split.Id} half on, so nothing is written");
            Backed(SaveBackup(backup.Sector, await writer.Read(backup.Sector), Build ?? "unknown"));
            return await WriteAndCheck([(backup.Sector, saved)], target, say, 1)
                ? Stop(ApplyResult.Done, "restored and read back")
                : Stop(ApplyResult.Failed, "the backup did not read back as written");
        });
    }

    /// <summary>Asks for the device in download mode: plugged in the first time, plugged in again after a write to the same device.</summary>
    private async Task PlugIn(EditTarget target, Action<EditStep, int> say, int session, CancellationToken cancel)
    {
        _target = target;
        _again = _writtenTargets.Contains(target);
        say(EditStep.Plug, session);
        await writer!.WaitForDownloadMode(cancel);
        _again = false;
        say(EditStep.Connect, session);
    }

    /// <summary>Writes sections and reads them back, and says whether every one reads back as written.</summary>
    /// <remarks>
    /// The write program restarts the chip into the firmware with the cable still in. Each section is read back
    /// whole over USB once the firmware is up (cable for the headset, RACE 0x0201 for the transmitter; SP2Tools
    /// F318, F319, F336). What is read becomes the page's edit states.
    /// </remarks>
    /// <exception cref="NotReadBackException">The sections were written but could not be read back.</exception>
    private async Task<bool> WriteAndCheck(IReadOnlyList<(int Sector, byte[] Bytes)> sections, EditTarget target, Action<EditStep, int> say, int session)
    {
        // What the page showed of these sections is no longer known until they are read back.
        Flash = null;
        Changed?.Invoke();
        say(EditStep.Write, session);
        _written = true;
        _writtenTargets.Add(target);
        await writer!.Write(sections);
        var read = new List<(int Sector, byte[] Bytes)>();
        foreach (var (sector, bytes) in sections)
            read.Add((sector, await ReadBack(sector, bytes.Length, target) ?? throw new NotReadBackException(Hex($"written, but section {sector:X8} could not be read back"))));
        bool all = true;
        var known = new List<(int Sector, byte[] Bytes)>();
        foreach (var ((sector, wantedBytes), (_, got)) in sections.Zip(read))
        {
            // A word that read differently is read again before it is believed (SP2Tools F320).
            int? differs = await headset.Post(client =>
                FlashRead.FirstDifference(sector, wantedBytes, got, at => client.ReadFlash(at, FlashRead.WordSize, FlashWait, target)));
            if (differs is null)
            {
                AppLog.Write(Hex($"firmware edits: section {sector:X8} reads back as written"));
                known.Add((sector, wantedBytes));
                continue;
            }
            AppLog.Write(Hex($"firmware edits: section {sector:X8} does not read back as written, first at {differs:X8}: read {Convert.ToHexString(got, (int)differs - sector, FlashRead.WordSize)}, written {Convert.ToHexString(wantedBytes, (int)differs - sector, FlashRead.WordSize)}"));
            known.Add((sector, got));
            all = false;
        }
        Known(known);
        return all;
    }

    /// <summary>Takes whole sections as read as what the device now holds, for the page's edit states.</summary>
    private void Known(IEnumerable<(int Sector, byte[] Bytes)> sections)
    {
        foreach (var (sector, bytes) in sections) _sections[sector] = bytes;
        Flash = FirmwareEdit.FlashFrom(Edits, _sections, _flashBefore);
        Changed?.Invoke();
    }

    private static readonly TimeSpan ReadBackWait = TimeSpan.FromMinutes(2);

    /// <summary>Reads a section once the firmware is up, or null if it cannot within two minutes.</summary>
    /// <remarks>
    /// After the write program restarts it, a switched-off headset answers flash reads on its cable while showing as
    /// not connected, and a transmitter answers RACE 0x0201 reads on its USB cable even while the headset is off
    /// (SP2Tools F336). So the read is tried whatever the connection says, until it answers.
    /// </remarks>
    private async Task<byte[]?> ReadBack(int sector, int length, EditTarget target)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < ReadBackWait)
        {
            try
            {
                if (await headset.Post(client => client.ReadFlash(sector, length, FlashWait, target)) is { } read) return read;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                AppLog.Write($"firmware edits: reading back {sector:X8} not yet: {ex.Message}");
            }
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
        return null;
    }

    /// <summary>The sections were written, but could not be read back to check them.</summary>
    private sealed class NotReadBackException(string message) : IOException(message);

    /// <summary>Saves a section as it was read, and gives the file.</summary>
    /// <remarks>
    /// A section that holds what its newest backup already holds is not saved
    /// again: a run reads every section a change could touch, and most of them
    /// are as they were last time.
    /// </remarks>
    private static string SaveBackup(int sector, byte[] held, string build)
    {
        if (FirmwareBackup.NewestOf(Backups, sector, build) is { } newest && File.ReadAllBytes(newest.File).AsSpan().SequenceEqual(held))
        {
            AppLog.Write($"firmware edits: {sector:X8} is as its newest backup holds it, so it is not saved again");
            return newest.File;
        }
        Directory.CreateDirectory(BackupFolder);
        string file = Path.Combine(BackupFolder, FirmwareBackup.FileName(DateTime.Now, sector, build));
        File.WriteAllBytes(file, held);
        return file;
    }

    private static string Hex(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private List<string> _backups = [];
    private EditStep? _at;
    private EditTarget _target;
    private EditTarget _outcomeTarget;
    private bool _written;
    private readonly HashSet<EditTarget> _writtenTargets = [];
    private bool _again;
    private bool _puttingBack;
    private readonly Dictionary<int, byte[]> _sections = [];
    private IReadOnlyDictionary<int, byte[]>? _flashBefore;

    private void Backed(string file)
    {
        _backups.Add(file);
        AppLog.Write($"firmware edits: backed up to {Path.GetFileName(file)}");
    }

    private ApplyOutcome Stop(ApplyResult result, string why)
    {
        AppLog.Write($"firmware edits: {result} at {_at}: {why}");
        var target = result is ApplyResult.Done ? _outcomeTarget : _target;
        return new ApplyOutcome(result, result is ApplyResult.Done ? null : _at, _backups, target);
    }

    /// <summary>Runs the steps with the page told of each, and ends a cancel or a fault as an outcome rather than a throw.</summary>
    private async Task<ApplyOutcome> Run(int sessions, EditTarget outcomeTarget, Action<ApplyProgress> report,
        Func<Action<EditStep, int>, Task<ApplyOutcome>> steps, CancellationToken cancel)
    {
        Busy = true;
        _backups = [];
        _at = null;
        _target = outcomeTarget;
        _outcomeTarget = outcomeTarget;
        _written = false;
        _writtenTargets.Clear();
        _again = false;
        _puttingBack = false;
        _sections.Clear();
        _flashBefore = Flash;
        Changed?.Invoke();
        try
        {
            return await steps((step, session) =>
            {
                AppLog.Write(string.Create(CultureInfo.InvariantCulture, $"firmware edits: {step}, session {session} of {sessions} ({_target})"));
                _at = step;
                report(new ApplyProgress(step, session, sessions, DateTime.UtcNow, _again, _target));
            });
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested && _at == EditStep.Plug)
        {
            // Stopped while waiting to plug in again: something is already written, and while putting a section
            // back, what is on the headset is not what was wanted.
            return _puttingBack
                ? Stop(ApplyResult.StoppedBeforePutBack, "stopped before a section that did not read back could be put back")
                : _written
                    ? Stop(ApplyResult.StoppedPartWritten, "stopped while waiting to plug in again; part of the change is written")
                    : Stop(ApplyResult.Cancelled, "stopped while waiting for the headset in download mode");
        }
        catch (NotReadBackException ex)
        {
            return Stop(ApplyResult.NotReadBack, ex.Message);
        }
        catch (Exception ex)
        {
            AppLog.Write($"firmware edits: {ex}");
            return Stop(_written ? ApplyResult.Failed : ApplyResult.FailedBeforeWrite, ex.Message);
        }
        finally
        {
            writer?.LetGo();
            Busy = false;
            Changed?.Invoke();
        }
    }
}
