namespace Neap.Core.Protocol;

/// <summary>
/// The verbs the device answers to, and which category each one returns.
/// </summary>
/// <remarks>
/// <para>
/// Every one is confirmed: either captured from Swarm II or probed and
/// answered. Anything else is refused rather than guessed at.
/// </para>
/// <para>
/// A request verb's leading byte is the CoAP Uri-Path header (0x50 | length):
/// "S" (0x53) for three-character groups such as <c>SGSI</c> or <c>SMic</c>,
/// and "R" (0x52) for two-character groups (<c>RBT</c>, <c>RTX</c>, <c>RNG</c>).
/// Sending "S" with a two-character group is malformed and rejected by the
/// headset (SP2Tools F227). Guessed forms such as <c>SEQ</c> get no reply.
/// </para>
/// <para>
/// The chat-mix category <c>3DT</c> contains a digit, so a pattern that
/// matches letters only drops its replies silently.
/// </para>
/// </remarks>
public static class Verbs
{
    /// <summary>Settings categories. A full read is these and only these.</summary>
    public static readonly IReadOnlyList<string> SettingCategories = new[]
    {
        "GSI",  // general state,                0x2xx
        "BT",   // bluetooth,                    0x3xx
        "Mic",  // microphone,                   0x6xx
        "SAF",  // ANC / gate / Superhuman,      0x7xx
        "Enc",  // dial assignments,             0xaxx
        "Btn",  // button assignments,           0xbxx
        "AQG",  // game equaliser,               0x12xx
        "AQM",  // microphone equaliser,         0x13xx
        "Ver",  // protocol version
        "Inf",  // identity and firmware,        0x1xx
        "CEC",  // preset counts and deletes,    0x16xx
        "3DT",  // game/chat mix,                0x5xx
    };

    /// <summary>The five custom equaliser slots per bank, each its own category.</summary>
    /// <remarks>
    /// Each answers with that slot's name and all ten bands in one reply,
    /// which is how the presets are listed without selecting them.
    /// </remarks>
    public static readonly IReadOnlyList<string> PresetSlotCategories =
        Enumerable.Range(1, 5).Select(n => $"CG{n}")
            .Concat(Enumerable.Range(1, 5).Select(n => $"CM{n}")).ToArray();

    /// <summary>The headset pairs with up to four transmitters, one slot each.</summary>
    public static readonly IReadOnlyList<string> TransmitterCategories =
        Enumerable.Range(1, 4).Select(n => $"TX{n}").ToArray();

    /// <summary>Category to request verb, for everything readable.</summary>
    public static readonly IReadOnlyDictionary<string, string> Readers =
        BuildReaders();

    private static Dictionary<string, string> BuildReaders()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GSI"] = "SGSI",
            ["BT"] = "RBT",       // 2-character group: CoAP Uri-Path header 0x52 ('R')
            ["Mic"] = "SMic",
            ["SAF"] = "SSAF",
            ["Enc"] = "SEnc",
            ["Btn"] = "SBtn",
            ["AQG"] = "SAQG",
            ["AQM"] = "SAQM",
            ["Ver"] = "SVer",
            ["Inf"] = "SInf",
            ["CEC"] = "SCEC",
            ["3DT"] = "S3DT",
            ["SHH"] = "SSHH",     // Superhuman Hearing on v6 headsets, 0x8xx
            ["Prm"] = "SPrm",     // voice prompts on v6 headsets, 0xcxx
            ["TX"] = "RTX",       // transmitter light on v6 headsets, 0x4xx (SP2Tools F227)
            ["NG"] = "RNG",       // noise gate on v6 headsets, 0x7xx (SP2Tools F125, F227)
            ["Swm"] = "SSwm",     // Swarm app flags and chat wheel on v6 headsets, 0x5xx (SP2Tools F121)
        };
        foreach (var category in PresetSlotCategories) map[category] = "S" + category;
        foreach (var category in TransmitterCategories) map[category] = "S" + category;
        return map;
    }

    /// <summary>Custom slot n reads at 0x1700 (game) / 0x1800 (mic) + 0x20*(n-1).</summary>
    public static int PresetSlotKey(string category)
    {
        int n = category[2] - '0';
        return (category[1] == 'G' ? 0x1700 : 0x1800) + 0x20 * (n - 1);
    }

    /// <summary>Transmitter slot n reads at its block; see <see cref="Transmitters.BlockOf"/>.</summary>
    public static int TransmitterKey(string category) =>
        Transmitters.BlockOf(category[2] - '0');

    internal static bool TakesArgument(string verb) => verb == "set_kvp";

    internal static byte[] Tag(string verb)
    {
        if (verb == "set_kvp") return Frames.TagFor(true);
        if (Readers.Values.Contains(verb)) return Frames.TagFor(false);
        throw new ProtocolException(
            $"unknown verb '{verb}' — anything not confirmed against the "
            + "device is refused rather than guessed at");
    }
}
