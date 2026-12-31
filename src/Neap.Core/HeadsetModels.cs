using System.Globalization;
using System.Text.Json;
using Neap.Core.Diagnostics;
using Neap.Core.Protocol;
using Neap.Core.Settings;
using static Neap.Core.Transmitters;

namespace Neap.Core;

/// <summary>A control on a headset that does one thing, which Neap describes rather than sets.</summary>
public enum FixedControl
{
    VolumeWheel,

    /// <summary>The microphone mutes when flipped up.</summary>
    FlipToMute,

    /// <summary>Switches between the transmitters it is paired with.</summary>
    CrossPlay,

    /// <summary>The Stealth Pro II's: Bluetooth on and off, and pairing.</summary>
    BluetoothButton,

    /// <summary>Switches between the transmitter and Bluetooth.</summary>
    QuickSwitch,

    /// <summary>The Atlas Air's: pairing, and answering and ending calls.</summary>
    BluetoothCallButton,
}

/// <summary>A headset Neap knows, and what it knows of it.</summary>
/// <param name="Name">The name on the box, for what a person reads.</param>
/// <param name="SoundName">The words its speakers and microphone carry in their names on the PC, lowercase.</param>
/// <param name="Writable">Whether changing its settings has been confirmed on the headset; until it has, Neap only reads them.</param>
/// <param name="Hardware">Its headset, docks and transmitters, by USB product id.</param>
/// <param name="Features">What it has of what Neap does.</param>
/// <param name="Unread">Of <paramref name="Features"/>, those Neap cannot yet read on it, offered without a reading so they can be tried.</param>
/// <param name="Controls">Its controls that do one thing, in the order they are listed.</param>
public sealed record HeadsetModel(
    string Name, string SoundName, bool Writable,
    IReadOnlyDictionary<string, Piece> Hardware, IReadOnlySet<Feature> Features,
    IReadOnlySet<Feature> Unread, IReadOnlyList<FixedControl> Controls)
{
    /// <summary>Whether it pairs with several transmitters, a Charging Dock among them, and switches between them with its CrossPlay button.</summary>
    public bool CrossPlay => Controls.Contains(FixedControl.CrossPlay);

    /// <summary>The key of its copy of the system's output level, which the master volume follows between polls.</summary>
    public int VolumeKey { get; init; } = 0x2A0;

    /// <summary>Whether its link state says what it is listening through rather than whether Bluetooth is connected; see <see cref="Settings.LinkState.BluetoothOf"/>.</summary>
    public bool LinkStateIsSource { get; init; }

    /// <summary>Where it keeps a setting the Stealth Pro II keeps elsewhere, by the Stealth Pro II's key.</summary>
    public IReadOnlyDictionary<int, int> OwnKeys { get; init; } = new Dictionary<int, int>();

    /// <summary>The groups of settings it has besides those every headset is asked for.</summary>
    public IReadOnlyList<string> ExtraCategories { get; init; } = [];

    /// <summary>The groups every headset is asked for that it does not have.</summary>
    /// <remarks>A group it does not have is never answered, so asking for one only delays the read at start.</remarks>
    public IReadOnlyList<string> MissingCategories { get; init; } = [];

    /// <summary>Whether it has Pre-gain, the level before its equaliser; see <see cref="Audio.LoudnessBoost"/>.</summary>
    /// <remarks>
    /// Pre-gain writes a level the headset keeps, so a headset is sent it,
    /// even to ask, only where the command is known: confirmed on the Stealth
    /// Pro II, and read from the Atlas Air's firmware (SP2Tools F114: the same
    /// command, parameter and stock level), for its testers to confirm by ear.
    /// </remarks>
    public bool HasLoudnessBoost { get; init; }

    /// <summary>Whether its game equaliser's bands can be set live, each with a filter, frequency, width and gain; see <see cref="Audio.BandFrames"/>.</summary>
    /// <remarks>
    /// Proven on the Stealth Pro II by SP2Tools, wired and through the dock.
    /// Each change is saved in the headset, so a headset is sent one only where
    /// that is known.
    /// </remarks>
    public bool HasParametricBands { get; init; }

    /// <summary>Whether its mic monitoring is turned down while the app has the microphone muted; see <see cref="Settings.MonitoringWhileMuted"/>.</summary>
    public bool QuietsMonitoringWhileMuted { get; init; }

    /// <summary>The group its Superhuman Hearing is in, where a change to the equaliser turns Superhuman Hearing off without saying so, or null.</summary>
    /// <remarks>The Atlas Air does this (SP2Tools F122), so the group is read again after every equaliser write.</remarks>
    public string? HearingOffAfterEqualiser { get; init; }

    /// <summary>The key on the headset its transmitter's light level is kept at, where only the transmitter gives a reading, or null; see <see cref="Hid.TransmitterLight"/>.</summary>
    public int? LightReadFromTransmitter { get; init; }

    /// <summary>Whether the gain it stores for mic monitoring is read back into the log at connect and after each change; see <see cref="Audio.Sidetone"/>.</summary>
    /// <remarks>On the Atlas Air a monitoring level can be accepted and still change nothing (SP2Tools F120), which only the stored gain shows.</remarks>
    public bool ReadsMonitoringBack { get; init; }

    /// <summary>Whether what its buttons and switches have done is read into the log at connect and after each change it reports; see <see cref="Hid.HeadsetInputs"/>.</summary>
    /// <remarks>
    /// On the Atlas Air no key says where the boom is or which button a
    /// setting belongs to (SP2Tools F120, F126); a tester's log shows both.
    /// </remarks>
    public bool LogsInputs { get; init; }

    /// <summary>Whether its game equaliser's first and sixth bands are read into the log at connect, without being changed; see <see cref="Audio.BandFrames"/>.</summary>
    /// <remarks>
    /// The Atlas Air's firmware has the Stealth Pro II's live band controls and
    /// the same stored bands, read from its code, not yet from a headset. A
    /// tester's log showing the stock bands proves the route before any band
    /// is sent.
    /// </remarks>
    public bool LogsParametricBands { get; init; }

    /// <summary>The jobs its Mode button can be given, by wire value, where they differ from the Stealth Pro II's.</summary>
    public IReadOnlyDictionary<int, ModeAction>? ModeButtonActions { get; init; }

    /// <summary>Whether the chat wheel reports only while 0x500 (SwarmActive) is 1, diverting the Superhuman Hearing button to 0x530; see <see cref="Settings.SwarmChatWheel"/>.</summary>
    public bool SwarmActiveForChatWheel { get; init; }

    /// <summary>Whether this headset is recognised only in test builds (four-number versions) and pretend runs.</summary>
    public bool TestBuildOnly { get; init; }

    /// <summary>Whether Neap can read live Bluetooth state and send volatile on/off and pairing commands over RACE; see <see cref="Settings.BluetoothControl"/>.</summary>
    public bool HasBluetoothControl { get; init; }

    /// <summary>Whether a key is one of the equalisers', game, microphone or Bluetooth: presets, bands and saving.</summary>
    public static bool IsEqualiserKey(int key) => key is >= 0x1200 and < 0x1500;
}

/// <summary>The headsets Neap knows.</summary>
public static class HeadsetModels
{
    /// <summary>The headset Neap is built for, whose every setting has been confirmed on it.</summary>
    /// <remarks>
    /// <para>
    /// The ids come out of Swarm II's own product catalogue rather than being
    /// guessed at. The catalogue is in Swarm's settings.json, zlib-compressed
    /// behind a four-byte header. It is the authority for which id is which;
    /// the order of firmware folders is not. It confirms 229B as the white Xbox
    /// dock and 229D as its transmitter, and names 2283 as the black Xbox dock.
    /// </para>
    /// <para>
    /// Swarm calls the docking device a base; the box calls it a "CrossPlay
    /// 2.0 Transmitter Dock". The box wins for anything a person reads,
    /// because that is the word they were sold.
    /// </para>
    /// </remarks>
    public static readonly HeadsetModel StealthProII = new(
        "Stealth Pro II", "stealth pro", Writable: true,
        new Dictionary<string, Piece>(StringComparer.OrdinalIgnoreCase)
        {
            // Xbox, black
            ["2283"] = Piece.Dock,
            ["2284"] = Piece.Dock,
            ["2285"] = Piece.Transmitter,
            ["2286"] = Piece.Headset,
            ["229F"] = Piece.Transmitter,
            // Xbox, white
            ["229B"] = Piece.Dock,
            ["229C"] = Piece.Dock,
            ["229D"] = Piece.Transmitter,
            ["229E"] = Piece.Headset,
            ["22A0"] = Piece.Transmitter,
            // PC
            ["2287"] = Piece.Dock,
            ["2288"] = Piece.Transmitter,
            ["2289"] = Piece.Headset,
        },
        Enum.GetValues<Feature>().ToHashSet(),
        new HashSet<Feature>(),
        [FixedControl.VolumeWheel, FixedControl.FlipToMute, FixedControl.CrossPlay, FixedControl.BluetoothButton])
    {
        HasLoudnessBoost = true,
        HasParametricBands = true,
        HasBluetoothControl = true,
    };

    /// <summary>The Atlas Air, from its testers' recordings and Turtle Beach's support pages for it.</summary>
    /// <remarks>
    /// <para>
    /// Its transmitter is 225E and the headset reports itself as 2260, from a
    /// recording an owner sent. It answered for the same settings, under the
    /// same keys, as the Stealth Pro II, so its values are read and written as
    /// the Stealth Pro II's. It ships with every function Neap has for it, as
    /// DECISIONS.md says.
    /// </para>
    /// <para>
    /// What it has is from Turtle Beach's support articles for it: the Swarm II
    /// app's desktop and mobile versions, and the quick start guide, which is
    /// the word on its physical controls (see FINDINGS.md). It has no chat
    /// wheel, Mode button, second wheel, noise cancellation, wake on motion or
    /// dock. Superhuman Hearing, the noise gate, voice prompts and the
    /// transmitter's light gave no reading in the owner's recording, so they
    /// are offered unread for the tester to try.
    /// </para>
    /// <para>
    /// A second recording, of an hour's use, showed three keys meaning
    /// something else on it. 0x260 follows the system's output level while
    /// 0x2a0 stays at 100. 0x290 is 1 on its transmitter and 0 while it is
    /// switched to Bluetooth. And 0x620, the Stealth Pro II's mic monitoring,
    /// turns on and off with the mute, so it is not the Atlas Air's.
    /// </para>
    /// <para>
    /// Swarm II's settings file for it, from the same owner, lists Superhuman
    /// Hearing at 0x800 to 0x820 and voice prompts at 0xC00, in groups of
    /// their own, and none of 0x720 to 0x740 or 0x2D0 (see FINDINGS.md). Which
    /// of those is which is read from the order and values in that file, so
    /// <see cref="HeadsetModel.OwnKeys"/> is a test of it, to be confirmed by ear.
    /// </para>
    /// <para>
    /// Swarm II's plugin for it, read without running it, settles four more
    /// (see FINDINGS.md). Its AI noise reduction switch writes nothing, and
    /// Turtle Beach's list for the headset has no such feature, so it is not
    /// offered. 0x630, the Stealth Pro II's AI noise reduction, is its mic
    /// monitoring level. Its transmitter's light is 0x430, in a group of its
    /// own. And Swarm always names it "Atlas Air", whatever name it holds.
    /// </para>
    /// </remarks>
    public static readonly HeadsetModel AtlasAir = new(
        "Atlas Air", "atlas air", Writable: true,
        new Dictionary<string, Piece>(StringComparer.OrdinalIgnoreCase)
        {
            ["225E"] = Piece.Transmitter,
            ["2260"] = Piece.Headset,
        },
        new HashSet<Feature>
        {
            Feature.Battery, Feature.MasterVolume, Feature.GameEqualiser, Feature.Microphone,
            Feature.MicMonitoring, Feature.MicrophoneEqualiser,
            Feature.AutoShutOff, Feature.SuperhumanHearing, Feature.NoiseGate,
            Feature.VoicePrompts, Feature.Lights,
        },
        // Reported by the headset, seen in testers' recordings: Superhuman
        // Hearing and voice prompts. Not yet seen in a read: the noise gate,
        // which the firmware serves as group NG (SP2Tools F125), and the light,
        // which 0.2.1.7 reads from the transmitter.
        new HashSet<Feature> { Feature.NoiseGate, Feature.Lights },
        [FixedControl.VolumeWheel, FixedControl.FlipToMute, FixedControl.QuickSwitch, FixedControl.BluetoothCallButton])
    {
        VolumeKey = 0x260,
        LinkStateIsSource = true,
        OwnKeys = new Dictionary<int, int>
        {
            [0x720] = 0x800,
            [0x730] = 0x810,
            [0x740] = 0x820,
            [0x2D0] = 0xC00,
            [0x620] = 0x630,
            [0x401] = 0x430,
        },
        ExtraCategories = ["SHH", "Prm", "TX", "NG"],
        // Not among the 25 groups its firmware serves (SP2Tools F125): the
        // noise gate is in NG, and the game and chat mix in GSI.
        MissingCategories = ["SAF", "3DT"],
        QuietsMonitoringWhileMuted = true,
        HearingOffAfterEqualiser = "SHH",
        LightReadFromTransmitter = 0x430,
        ReadsMonitoringBack = true,
        LogsInputs = true,
        LogsParametricBands = true,
        HasParametricBands = true,
    };

    /// <summary>The Stealth 600 Gen 3, from owners' recordings (issues #25 and #27) and Turtle Beach's support pages.</summary>
    /// <remarks>
    /// <para>
    /// Both recorded editions — the 600X (transmitter 2232, headset 2235) and
    /// the 600PC (transmitter 224C, headset 224E) — run firmware 6.173.1669.0
    /// and share the Atlas Air's key layout: volume mirror at 0x260, source in
    /// 0x290, mic monitoring level at 0x630 with mute flag at 0x620, Superhuman
    /// Hearing in SHH (0x800–0x820, turned off by equaliser changes), voice
    /// prompts in Prm (0xC00), and no SAF or 3DT groups.
    /// </para>
    /// <para>
    /// Unlike the Atlas Air it has a lower dial (0xA20, with 1 confirmed as mic
    /// monitoring and 2 gated behind 0x500 in Swm) and a Mode button (0xB20,
    /// where 0 cycles game equaliser presets rather than ANC, matching SP2Tools
    /// F126 on v6 firmware). Recordings from 0.6.1.1 and 0.6.1.3 confirmed NG
    /// and TX readbacks, Ver missing, and stock 0x500B parametric bands
    /// matching the Atlas Air, Stealth Pro II and Stealth 700 Gen 3. Gated
    /// behind <see cref="HeadsetModel.TestBuildOnly"/> until testers confirm
    /// writes on real hardware.
    /// </para>
    /// </remarks>
    public static readonly HeadsetModel Stealth600Gen3 = new(
        "Stealth 600 Gen 3", "stealth 600", Writable: true,
        new Dictionary<string, Piece>(StringComparer.OrdinalIgnoreCase)
        {
            // Xbox (600X), issue #27
            ["2232"] = Piece.Transmitter,
            ["2235"] = Piece.Headset,
            // PC (600PC), issue #25
            ["224C"] = Piece.Transmitter,
            ["224E"] = Piece.Headset,
        },
        new HashSet<Feature>
        {
            Feature.Battery, Feature.MasterVolume, Feature.GameEqualiser, Feature.Microphone,
            Feature.MicMonitoring, Feature.MicrophoneEqualiser,
            Feature.AutoShutOff, Feature.SuperhumanHearing, Feature.NoiseGate,
            Feature.VoicePrompts, Feature.Lights, Feature.ModeButton, Feature.LowerDial,
            Feature.ChatWheel,
        },
        new HashSet<Feature>(),
        [FixedControl.VolumeWheel, FixedControl.FlipToMute, FixedControl.QuickSwitch, FixedControl.BluetoothCallButton])
    {
        VolumeKey = 0x260,
        LinkStateIsSource = true,
        OwnKeys = new Dictionary<int, int>
        {
            [0x720] = 0x800,
            [0x730] = 0x810,
            [0x740] = 0x820,
            [0x2D0] = 0xC00,
            [0x620] = 0x630,
            [0x401] = 0x430,
        },
        ExtraCategories = ["SHH", "Prm", "TX", "NG", "Swm"],
        MissingCategories = ["SAF", "3DT", "Ver"],
        ModeButtonActions = new Dictionary<int, ModeAction>
        {
            [0] = ModeAction.NextPreset,
            [1] = ModeAction.NoiseGate,
        },
        QuietsMonitoringWhileMuted = true,
        HearingOffAfterEqualiser = "SHH",
        LightReadFromTransmitter = 0x430,
        ReadsMonitoringBack = true,
        LogsInputs = true,
        LogsParametricBands = true,
        HasParametricBands = true,
        SwarmActiveForChatWheel = true,
        TestBuildOnly = true,
    };

    /// <summary>The Stealth 700 Gen 3, from owners' Windows recordings (issue #19) and Turtle Beach's support pages.</summary>
    /// <remarks>
    /// <para>
    /// The recorded PC (700PC: transmitter 2262, headset 2264) and Xbox (700X:
    /// transmitter 2251, headset 2253) editions both run firmware 6.163.1646.0
    /// (the Atlas Air's) and answer for the same extra groups (SHH, Prm, TX,
    /// NG, Swm) without SAF, 3DT or Ver. Unlike the Atlas Air and 600 Gen 3,
    /// turning the upper dial moves 0x2A0 (WindowsVolume) with Windows Speakers
    /// while 0x260 stays fixed, and 0x290 stays 0 on the transmitter with
    /// simultaneous Bluetooth (0x310 RSSI and 0x340 live).
    /// </para>
    /// <para>
    /// Its Mode button (0xB20) maps 0 to next game equaliser preset, 1 to noise
    /// gate and 2 to Chat Boost (0x270 toggled live on hardware, matching
    /// SP2Tools F126). When its lower dial is set to game/chat mix (0xA20 = 2),
    /// it reports 0x510 only while 0x500 in Swm is 1. Stock parametric bands
    /// (0x500B) match the Atlas Air and Stealth Pro II on hardware. Gated behind
    /// <see cref="HeadsetModel.TestBuildOnly"/> until testers confirm writes on
    /// real hardware.
    /// </para>
    /// </remarks>
    public static readonly HeadsetModel Stealth700Gen3 = new(
        "Stealth 700 Gen 3", "stealth 700", Writable: true,
        new Dictionary<string, Piece>(StringComparer.OrdinalIgnoreCase)
        {
            // PC (700PC), issue #19
            ["2262"] = Piece.Transmitter,
            ["2264"] = Piece.Headset,
            // Xbox (700X), issue #34
            ["2251"] = Piece.Transmitter,
            ["2253"] = Piece.Headset,
        },
        new HashSet<Feature>
        {
            Feature.Battery, Feature.MasterVolume, Feature.GameEqualiser, Feature.Microphone,
            Feature.MicMonitoring, Feature.MicrophoneEqualiser,
            Feature.AutoShutOff, Feature.SuperhumanHearing, Feature.NoiseGate,
            Feature.VoicePrompts, Feature.Lights, Feature.ModeButton, Feature.LowerDial,
            Feature.ChatWheel,
        },
        new HashSet<Feature>(),
        [FixedControl.VolumeWheel, FixedControl.FlipToMute, FixedControl.CrossPlay, FixedControl.BluetoothCallButton])
    {
        VolumeKey = 0x2A0,
        LinkStateIsSource = false,
        OwnKeys = new Dictionary<int, int>
        {
            [0x720] = 0x800,
            [0x730] = 0x810,
            [0x740] = 0x820,
            [0x2D0] = 0xC00,
            [0x620] = 0x630,
            [0x401] = 0x430,
        },
        ExtraCategories = ["SHH", "Prm", "TX", "NG", "Swm"],
        MissingCategories = ["SAF", "3DT", "Ver"],
        ModeButtonActions = new Dictionary<int, ModeAction>
        {
            [0] = ModeAction.NextPreset,
            [1] = ModeAction.NoiseGate,
            [2] = ModeAction.ChatBoost,
        },
        QuietsMonitoringWhileMuted = true,
        HearingOffAfterEqualiser = "SHH",
        LightReadFromTransmitter = 0x430,
        ReadsMonitoringBack = true,
        LogsInputs = true,
        LogsParametricBands = true,
        HasParametricBands = true,
        SwarmActiveForChatWheel = true,
        TestBuildOnly = true,
    };

    public static readonly IReadOnlyList<HeadsetModel> All = [StealthProII, AtlasAir, Stealth600Gen3, Stealth700Gen3];

    /// <summary>Whether models marked <see cref="HeadsetModel.TestBuildOnly"/> are active in this run.</summary>
    public static bool IncludeTestBuilds { get; set; }

    /// <summary>Gets the models active in this run, excluding test-build-only models unless <see cref="IncludeTestBuilds"/> is set.</summary>
    public static IReadOnlyList<HeadsetModel> Active =>
        All.Where(model => !model.TestBuildOnly || IncludeTestBuilds).ToList();

    /// <summary>Whether an app version is a four-number test build (a revision greater than zero).</summary>
    public static bool IsTestBuild(Version? version) => version is { Revision: > 0 };

    /// <summary>Every known headset's <see cref="HeadsetModel.SoundName"/>, apart by |, for finding its speakers and microphone.</summary>
    /// <remarks>Written out rather than built from <see cref="All"/>, as it is the default of many a parameter; a test keeps the two the same.</remarks>
    public const string SoundNames = "stealth pro|atlas air|stealth 600|stealth 700";

    /// <summary>Whether a speaker or microphone's name holds any of the fragments in <paramref name="match"/>, apart by |.</summary>
    public static bool SoundMatches(string name, string match = SoundNames) =>
        match.Split('|').Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a function is shown for a headset: any is while the headset is not known, as it was before Neap knew more than one.</summary>
    public static bool Shows(HeadsetModel? model, Feature feature) =>
        model is null || model.Features.Contains(feature);

    /// <summary>Whether what goes with CrossPlay is shown: the dock, its ring and switching transmitters; see <see cref="HeadsetModel.CrossPlay"/>.</summary>
    public static bool ShowsCrossPlay(HeadsetModel? model) => model is null || model.CrossPlay;

    /// <summary>The groups of settings to ask a headset for: every headset's it has, and any of its own.</summary>
    public static IEnumerable<string> CategoriesOf(HeadsetModel? model) =>
        Verbs.SettingCategories.Except(model?.MissingCategories ?? []).Concat(model?.ExtraCategories ?? []);

    /// <summary>Every model-specific setting group known across all headsets, for probing an unrecognised headset during a recording.</summary>
    public static IReadOnlyList<string> AllExtraCategories =>
        All.SelectMany(model => model.ExtraCategories).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Whether a group of settings is another headset's own, which this one does not have: the Atlas Air's Superhuman Hearing for a Stealth Pro II.</summary>
    /// <remarks>
    /// A headset keeps its own settings at keys another may use for something
    /// else, so they go to no headset that does not ask for their group,
    /// including one Neap does not know.
    /// </remarks>
    public static bool AnothersOwn(HeadsetModel? model, string category) =>
        All.Any(other => other.ExtraCategories.Contains(category)) && !CategoriesOf(model).Contains(category);

    /// <summary>The key of a headset's copy of the system's output level: the Stealth Pro II's while it is not known.</summary>
    public static int VolumeKeyOf(HeadsetModel? model) => (model ?? StealthProII).VolumeKey;

    /// <summary>The key to write a setting to on a headset: its own where it keeps the setting elsewhere, else the one given.</summary>
    public static int KeyOnHeadset(HeadsetModel? model, int key) =>
        model is not null && model.OwnKeys.TryGetValue(key, out int own) ? own : key;

    /// <summary>The registry's entry for where a headset keeps a setting, whose range is the one its controls offer.</summary>
    /// <remarks>
    /// Only an entry of the same kind counts: the Atlas Air keeps its mic
    /// monitoring level at the Stealth Pro II's AI noise reduction switch, and
    /// a level is not shown as a switch.
    /// </remarks>
    public static SettingKey OnHeadset(HeadsetModel? model, SettingKey key) =>
        Registry.ByKey.TryGetValue(KeyOnHeadset(model, key.Key), out var own) && own.Kind == key.Kind ? own : key;

    /// <summary>The key whose range a write of a setting to a headset is checked against: that of <see cref="OnHeadset"/>.</summary>
    /// <remarks>
    /// The Atlas Air's mic monitoring level is sent to the key of the Stealth
    /// Pro II's AI noise reduction switch, and is checked as a level.
    /// </remarks>
    public static int CheckedAs(HeadsetModel? model, int key) =>
        Registry.ByKey.TryGetValue(key, out var setting) ? OnHeadset(model, setting).Key : key;

    /// <summary>The name shown above a headset's status: the one its firmware gives the device connected, else its model's.</summary>
    /// <remarks>
    /// The firmware's name is the one the system and a phone show, such as
    /// "Stealth Pro II Xbox", so it says which edition is connected. A name
    /// someone gives it in a phone's or the system's settings stays there.
    /// </remarks>
    /// <returns>Null while no known headset is connected and its device gives no name.</returns>
    public static string? Label(HeadsetModel? model, string? firmware) =>
        string.IsNullOrWhiteSpace(firmware) ? model?.Name : firmware.Trim();

    /// <summary>What a headset reported, with each setting it keeps elsewhere moved to the Stealth Pro II's key, where the app looks for it.</summary>
    /// <remarks>
    /// The key a headset has no use for of its own, which it may still answer
    /// with a value of another meaning, is dropped so the moved one is not
    /// overwritten.
    /// </remarks>
    public static IReadOnlyDictionary<string, JsonElement> AtStandardKeys(
        HeadsetModel? model, IReadOnlyDictionary<string, JsonElement> reported)
    {
        if (model is null || model.OwnKeys.Count == 0) return reported;
        var standard = new Dictionary<string, JsonElement>(reported);
        foreach (int key in model.OwnKeys.Keys)
            standard.Remove(key.ToString("x", CultureInfo.InvariantCulture));
        foreach (var (key, own) in model.OwnKeys)
            if (reported.TryGetValue(own.ToString("x", CultureInfo.InvariantCulture), out var value))
                standard[key.ToString("x", CultureInfo.InvariantCulture)] = value;
        return standard;
    }

    /// <summary>The controls that do one thing to list for a headset: the Stealth Pro II's while it is not known.</summary>
    public static IReadOnlyList<FixedControl> ControlsOf(HeadsetModel? model) => (model ?? StealthProII).Controls;

    /// <summary>Whether a setting is offered without a reading, as one of the functions a headset has that Neap cannot yet read.</summary>
    public static bool Unread(HeadsetModel? model, string setting) =>
        model is not null && HeadsetCheck.Needs.Any(need => need.Value.Contains(setting) && model.Unread.Contains(need.Key));

    /// <summary>Whether a setting is shown for a headset: one that belongs to no function always is; see <see cref="HeadsetCheck.Needs"/>.</summary>
    public static bool Shows(HeadsetModel? model, string setting) =>
        HeadsetCheck.Needs.Where(need => need.Value.Contains(setting)).All(need => Shows(model, need.Key));

    /// <summary>The headset a piece of hardware belongs to, by its USB product id, or null for one Neap does not know.</summary>
    public static HeadsetModel? Of(ushort product) =>
        Of(product.ToString("X4", CultureInfo.InvariantCulture));

    /// <summary>The test-build-only model a piece of hardware belongs to when test builds are off, or null.</summary>
    public static HeadsetModel? TestBuildMatch(ushort product) =>
        TestBuildMatch(product.ToString("X4", CultureInfo.InvariantCulture));

    /// <summary>The test-build-only model a piece of hardware belongs to when test builds are off, or null.</summary>
    public static HeadsetModel? TestBuildMatch(string product) =>
        IncludeTestBuilds ? null : All.FirstOrDefault(model => model.TestBuildOnly && model.Hardware.ContainsKey(product));

    /// <inheritdoc cref="Of(ushort)"/>
    public static HeadsetModel? Of(string product) =>
        All.FirstOrDefault(model => (!model.TestBuildOnly || IncludeTestBuilds) && model.Hardware.ContainsKey(product));
}
