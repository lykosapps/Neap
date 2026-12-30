using System.Globalization;
using System.Text;
using System.Text.Json;
using Neap.Core.Hid;
using Neap.Core.Presets;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Core.Pretend;

public sealed partial class PretendHeadset : IDeviceSource
{
    // -- reads --------------------------------------------------------------

    private void Answer(string verb)
    {
        string category = Verbs.Readers.First(pair => pair.Value == verb).Key;
        _reads[category] = _reads.GetValueOrDefault(category) + 1;
        if (!_on || (_atlas && category == AtlasSilent)) return;
        var kvp = new StringBuilder();

        if (Verbs.TransmitterCategories.Contains(category))
        {
            Append(kvp, Hex(Verbs.TransmitterKey(category)), SlotRecord(category[2] - '1'));
        }
        else if (Verbs.PresetSlotCategories.Contains(category))
        {
            var bank = category[1] == 'G' ? Bank.Game : Bank.Mic;
            // An empty slot does not answer at all.
            if (Slots(bank)[category[2] - '1'] is not { } preset) return;
            Append(kvp, Hex(Verbs.PresetSlotKey(category)),
                $"{{\"name\":{Quote(preset.Name)},\"bands\":{ArrayOf(preset.Bands)}}}");
        }
        else
        {
            // The protocol version's reply has not been captured, so Ver
            // answers with no values rather than with guessed ones.
            foreach (var (key, value) in _values.Where(v => CategoryOf(v.Key) == category).OrderBy(v => v.Key))
                Append(kvp, Hex(key), Quote(value));
        }

        Enqueue($"{{\"OR\":\"{category}\",\"KVP\":{{{kvp}}}}}", reply: true);
    }

    private string SlotRecord(int slot) =>
        $"{{\"info\":{ArrayOf(_info[slot])},\"control\":{ArrayOf(_control[slot])}}}";

    /// <summary>The category a plain value is read in, or null for one that is part of a slot.</summary>
    private static string? CategoryOf(int key) =>
        Unlisted.TryGetValue(key, out var unlisted) ? unlisted
        : IsPlainValue(key) && Registry.ByKey.TryGetValue(key, out var setting) ? setting.Category
        : null;

    /// <summary>
    /// Whether a key is read as a value of its own, rather than inside a
    /// transmitter or preset slot's reply.
    /// </summary>
    /// <remarks>The Atlas Air's transmitter group sits among the slots' keys and is read as plain values.</remarks>
    private static bool IsPlainValue(int key) =>
        (key is not (>= Transmitters.Block and < Transmitters.Block + Transmitters.Slots * Transmitters.Stride)
         || Registry.ByKey.TryGetValue(key, out var setting) && setting.Category == "TX")
        && !(key >= 0x1700 && key < 0x1900);

    // -- writes -------------------------------------------------------------

    private void Write(byte[] frame, string argument)
    {
        Dictionary<string, string>? pairs;
        try
        {
            pairs = JsonSerializer.Deserialize<Dictionary<string, string>>(argument);
        }
        catch (JsonException)
        {
            pairs = null;
        }
        if (pairs is null || pairs.Count == 0)
        {
            Refuse(frame, $"the argument is not an object of strings: {argument}");
            return;
        }

        var changed = new Dictionary<int, string>();
        foreach (var (name, value) in pairs)
        {
            if (!name.StartsWith("0x", StringComparison.Ordinal)
                || !int.TryParse(name.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int key))
            {
                Refuse(frame, $"'{name}' is not a key");
                continue;
            }

            string wire;
            try
            {
                // The Atlas Air keeps its mic monitoring level where the
                // Stealth Pro II keeps its AI noise reduction switch.
                wire = Registry.WireValue(key, value, _atlas && key == 0x630 ? 0x620 : null,
                    _atlas ? HeadsetModels.AtlasAir : HeadsetModels.StealthProII);
            }
            catch (ArgumentException ex)
            {
                Refuse(frame, ex.Message);
                continue;
            }

            // Switched off, nothing reaches the headset; the frame is still
            // checked, because what the app sends is what is being tested.
            if (!_on) continue;
            if (Apply(key, wire, changed) is string trouble)
            {
                Refuse(frame, trouble);
                continue;
            }
            _writes.Add(new PretendWrite(key, wire));
        }
        if (changed.Count > 0) Notify(changed);
    }

    /// <summary>Applies one confirmed write, noting every value it moved.</summary>
    /// <returns>Null when applied, or why the headset would not take it.</returns>
    private string? Apply(int key, string value, Dictionary<int, string> changed)
    {
        void Set(int at, string to)
        {
            _values[at] = to;
            changed[at] = to;
        }

        int inSlot = key - Transmitters.Block;
        if (!IsPlainValue(key) && inSlot is >= 0 and < Transmitters.Slots * Transmitters.Stride)
        {
            // Only +1 and +2 get this far: WireValue refuses the rest.
            _control[inSlot / Transmitters.Stride][inSlot % Transmitters.Stride] = value;
            return null;
        }

        foreach (var spec in new[] { PresetStore.Game, PresetStore.Microphone })
        {
            var slots = Slots(spec.Bank);
            if (key == spec.Select)
            {
                Set(key, value);
                int id = int.Parse(value, CultureInfo.InvariantCulture);
                int slot = id - PresetStore.FirstCustomId;
                var chosen = PresetStore.Factory(spec.Bank).FirstOrDefault(p => p.Id == id)
                    ?? (slot is >= 0 and < PresetStore.CustomSlots ? slots[slot] : null);
                if (chosen is not null)
                {
                    for (int band = 0; band < spec.Bands.Count; band++)
                        Set(spec.Bands[band], chosen.Bands[band].ToString(CultureInfo.InvariantCulture));
                }
                Set(spec.NameKey, chosen?.Name ?? "");
                return null;
            }
            if (spec.Bands.Contains(key))
            {
                // Measured: the curve is no longer the preset it was.
                Set(key, value);
                Set(spec.Select, "0");
                Set(spec.NameKey, "");
                return null;
            }
            if (key == spec.NameKey)
            {
                if (value.Trim().Length == 0)
                {
                    Set(key, "");
                    return null;
                }
                // Writing the name commits a save, into the lowest free slot.
                int free = Array.IndexOf(slots, null);
                if (free < 0) return "all five custom slots are in use";
                var bands = spec.Bands
                    .Select(band => int.Parse(_values[band], CultureInfo.InvariantCulture)).ToArray();
                slots[free] = new Preset(PresetStore.FirstCustomId + free, value, bands, spec.Bank, true);
                Set(spec.Select, (PresetStore.FirstCustomId + free).ToString(CultureInfo.InvariantCulture));
                Set(key, value);
                Set(spec.CountKey, slots.Count(p => p is not null).ToString(CultureInfo.InvariantCulture));
                return null;
            }
            if (key == spec.DeleteKey)
            {
                int found = Array.FindIndex(slots, p => p?.Name == value);
                if (found >= 0) slots[found] = null;
                Set(key, value);
                Set(spec.CountKey, slots.Count(p => p is not null).ToString(CultureInfo.InvariantCulture));
                return null;
            }
        }

        Set(key, value);
        return null;
    }

    private Preset?[] Slots(Bank bank) => bank == Bank.Game ? _game : _mic;

    // -- messages out -------------------------------------------------------

    /// <summary>Pushes changed values, one notification per category.</summary>
    private void Notify(Dictionary<int, string> changed)
    {
        foreach (var group in changed.Where(c => CategoryOf(c.Key) is not null)
                     .GroupBy(c => CategoryOf(c.Key)!))
        {
            var kvp = new StringBuilder();
            foreach (var (key, value) in group.OrderBy(c => c.Key)) Append(kvp, Hex(key), Quote(value));
            Enqueue($"{{\"UP\":\"{group.Key}\",\"KVP\":{{{kvp}}}}}", reply: false);
        }
    }

    // -- the headset as it starts -------------------------------------------

    /// <summary>Every value the headset reads back, as a headset in use might hold them.</summary>
    private static Dictionary<int, string> Defaults()
    {
        var values = new Dictionary<int, string>
        {
            // Identity. The serial is made up; the firmware is the build firmware edits are made for.
            [0x100] = "10F5",
            [0x110] = "229E",
            [0x120] = Serial,
            [0x130] = "4.107.703.0",
            [0x140] = "0",
            [0x150] = "1",
            [0x160] = "0",

            // General state: on 2.4 GHz with Bluetooth connected, sound
            // arriving, not charging.
            [0x200] = "1",
            [0x210] = "0",
            [NameKey] = HeadsetName,
            [0x230] = "2",
            [0x240] = "76",
            [0x250] = "0",
            // At 100 throughout ten days of Swarm II's logs.
            [0x260] = "100",
            [0x280] = "2",
            [0x290] = "3",
            [0x2A0] = "45",
            [0x2D0] = "60",
            [0x2E0] = "1",

            // Bluetooth, and the signal strength, unsigned as a read reports it.
            [0x300] = "0",
            [0x310] = "0",
            [0x320] = "204",
            [0x330] = "0",
            [0x340] = "0",
            [0x350] = "0",

            [0x510] = "50",

            [0x600] = "0",
            [0x610] = "70",
            [0x620] = "30",
            [0x630] = "1",
            [0x640] = "1",
            [0x650] = "0",

            [0x700] = "0",
            [0x710] = "40",
            [0x720] = "0",
            [0x730] = "1",
            [0x740] = "50",
            [0x750] = "1",
            [0x760] = "80",

            [0xA00] = "0",
            [0xA10] = "1",
            [0xA20] = "1",
            [0xA30] = "30",
            [0xB00] = "0",
            [0xB10] = "0",
            [0xB20] = "0",

            [0x1200] = "0",

            [0x1600] = "0",
            [0x1610] = "",
            [0x1620] = "0",
            [0x1630] = "",
            [0x1640] = "1",
            [0x1650] = "",
        };

        // Each bank on a factory preset.
        foreach (var (spec, preset) in new[]
                 {
                     (PresetStore.Game, PresetStore.Factory(Bank.Game)[1]),
                     (PresetStore.Microphone, PresetStore.Factory(Bank.Mic)[0]),
                 })
        {
            values[spec.Select] = preset.Id.ToString(CultureInfo.InvariantCulture);
            values[spec.NameKey] = preset.Name;
            for (int band = 0; band < spec.Bands.Count; band++)
                values[spec.Bands[band]] = preset.Bands[band].ToString(CultureInfo.InvariantCulture);
        }
        return values;
    }
}
