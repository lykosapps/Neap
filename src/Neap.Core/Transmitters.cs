using System.Globalization;
using System.Text.Json;
using Neap.Core.Connection;
using Neap.Core.Protocol;

namespace Neap.Core;

/// <param name="Slot">Which of the headset's four transmitter slots this is, 1 to 4.</param>
/// <param name="Paired">Whether the slot holds a real address, rather than being empty.</param>
/// <param name="Active">Whether the headset says it is actually using this one.</param>
/// <param name="Kind">What to call it on screen, or empty for an empty slot.</param>
/// <param name="ProductId">Its product id, as four hex digits.</param>
/// <param name="VendorId">Its vendor id, as four hex digits.</param>
/// <param name="Firmware">Its firmware version, as the headset reports it.</param>
/// <param name="Address">Its radio address, or empty for an empty slot.</param>
/// <param name="Info">The slot's "info" array, kept whole for whatever in it is not yet identified.</param>
/// <param name="Control">The slot's "control" array, likewise.</param>
/// <param name="Spare">A Charging Dock's spare battery; null for any other transmitter.</param>
/// <param name="Answered">Whether the headset answered for the slot; an empty slot on the Stealth Pro II gives no answer, so an unanswered one is not known to be empty.</param>
/// <param name="Unreadable">Whether the headset answered for the slot in a shape Neap does not read, so it is not known to be empty either.</param>
public sealed record Transmitter(
    int Slot, bool Paired, bool Active, string Kind, string ProductId,
    string VendorId, string Firmware, string Address,
    IReadOnlyList<string> Info, IReadOnlyList<string> Control, SpareReading? Spare = null, bool Answered = true,
    bool Unreadable = false);

/// <summary>
/// The headset pairs with up to four transmitters and keeps a slot for each.
/// </summary>
public static class Transmitters
{
    public const int Slots = 4;

    /// <summary>Where slot one's record is read; each later slot's sits one <see cref="Stride"/> on.</summary>
    public const int Block = 0x400;

    /// <summary>How far apart two slots' records sit.</summary>
    public const int Stride = 0x20;

    /// <summary>The key a slot's record is read at, for slots 1 to 4.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The slot is not one of the four.</exception>
    public static int BlockOf(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slot, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, Slots);
        return Block + Stride * (slot - 1);
    }

    /// <summary>Where a lighting brightness for the transmitter in use is written.</summary>
    /// <remarks>
    /// The two LED keys, 0x401 and 0x402, are roles, not addresses. A slot's
    /// two brightnesses sit at +1 and +2 inside its own block, so the role is
    /// moved into the active slot's block. Measured with the Charging Dock in
    /// slot two and the USB Transmitter in slot one: writing 0x421 moved the
    /// dock's values and 0x401 moved the transmitter's.
    /// </remarks>
    /// <param name="role">0x401 or 0x402.</param>
    /// <param name="activeSlot">The slot of the transmitter in use, 1 to 4.</param>
    /// <exception cref="ArgumentOutOfRangeException">The role is not a light, or the slot is not one of the four.</exception>
    public static int LightingKeyFor(int role, int activeSlot)
    {
        if (role is not (Block + ControlLed1 or Block + ControlLed2))
            throw new ArgumentOutOfRangeException(nameof(role), $"0x{role:x} is not a lighting key");
        return BlockOf(activeSlot) + (role - Block);
    }

    /// <summary>What a Turtle Beach device in this family actually is.</summary>
    public enum Piece { Unknown, Dock, Transmitter, Headset }

    /// <summary>Every piece of hardware of every headset Neap knows, by product id; see <see cref="HeadsetModels"/>.</summary>
    public static readonly IReadOnlyDictionary<string, Piece> Family =
        HeadsetModels.All.SelectMany(model => model.Hardware)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);

    public static Piece PieceOf(string product) =>
        HeadsetModels.Of(product)?.Hardware.TryGetValue(product, out var piece) == true ? piece : Piece.Unknown;

    public static Piece PieceOf(ushort product) => PieceOf(product.ToString("X4", CultureInfo.InvariantCulture));

    /// <summary>What to call it on screen.</summary>
    public static readonly IReadOnlyDictionary<string, string> Hardware =
        Family.ToDictionary(
            entry => entry.Key,
            entry => entry.Value switch
            {
                Piece.Dock => "Charging Dock",
                Piece.Transmitter => "USB Transmitter",
                Piece.Headset => "Headset",
                _ => "Transmitter",
            },
            StringComparer.OrdinalIgnoreCase);

    // Indices into "info" that are confirmed.
    private const int InfoState = 0, InfoSpare = 3, InfoVendor = 5, InfoProduct = 6,
                      InfoFirmware = 7, InfoAddress = 8;
    // Indices into "control".
    private const int ControlLed1 = 1, ControlLed2 = 2;

    private const string EmptyAddress = "00:00:00:00:00:00";

    /// <summary>
    /// The transmitter the headset says it is actually using, or null.
    /// </summary>
    /// <remarks>
    /// This is not necessarily the device being talked through. With both
    /// plugged in, the Charging Dock can answer every request while the
    /// headset's own slots report the USB Transmitter as active, and the sound
    /// comes out of the USB Transmitter. Which device answers says nothing
    /// about which one is carrying the headset; only the headset knows that.
    /// </remarks>
    public static Transmitter? Active(HeadsetClient client, TimeSpan? wait = null) =>
        ReadAll(client, wait).FirstOrDefault(t => t.Active);

    public static List<Transmitter> ReadAll(HeadsetClient client, TimeSpan? wait = null)
    {
        var window = wait ?? TimeSpan.FromSeconds(1);
        var found = new List<Transmitter>();
        for (int slot = 1; slot <= Slots; slot++)
        {
            string category = $"TX{slot}";
            var values = client.ReadCategory(category, window);
            values.TryGetValue($"{Verbs.TransmitterKey(category):x}", out var block);
            found.Add(Describe(slot, block));
        }
        return found;
    }

    /// <summary>Turns one slot's reply into a <see cref="Transmitter"/>.</summary>
    /// <remarks>
    /// A reply that is not an object with an "info" array long enough to hold
    /// the address is unreadable, not empty: an empty slot still sends its
    /// whole record, with an address of zeros.
    /// </remarks>
    public static Transmitter Describe(int slot, JsonElement block)
    {
        var info = StringsOf(block, "info");
        var control = StringsOf(block, "control");

        string address = At(info, InfoAddress);
        string product = At(info, InfoProduct).ToUpperInvariant();
        bool paired = address.Length > 0 && address != EmptyAddress;
        bool answered = block.ValueKind != JsonValueKind.Undefined;
        bool unreadable = answered && info.Count <= InfoAddress;

        return new Transmitter(
            Slot: slot,
            Paired: paired,
            Active: !unreadable && At(info, InfoState) == "2",
            // An empty slot has no hardware to name, so say nothing rather
            // than reporting "Unrecognised (0)".
            Kind: !paired ? ""
                : Hardware.TryGetValue(product, out var name) ? name
                : $"Unrecognised ({product})",
            ProductId: product,
            VendorId: At(info, InfoVendor).ToUpperInvariant(),
            Firmware: At(info, InfoFirmware),
            Address: paired ? address : "",
            // Kept whole so nothing is silently dropped while most of the
            // array is still unidentified.
            Info: info,
            Control: control,
            Spare: paired && PieceOf(product) == Piece.Dock ? SpareBattery.Parse(At(info, InfoSpare)) : null,
            Answered: answered,
            Unreadable: unreadable);
    }

    /// <summary>The slot a pushed transmitter record describes, or null when the event carries none.</summary>
    /// <remarks>
    /// The headset pushes a slot's whole record when something in it changes,
    /// such as the spare battery going in or out of the Charging Dock. An
    /// unreadable record is not taken for an empty slot.
    /// </remarks>
    public static Transmitter? FromEvent(DeviceEvent evt)
    {
        if (!Verbs.TransmitterCategories.Contains(evt.Category)
            || !evt.Values.TryGetValue($"{Verbs.TransmitterKey(evt.Category):x}", out var block)) return null;
        var slot = Describe(evt.Category[2] - '0', block);
        return slot.Unreadable ? null : slot;
    }

    /// <summary>The paired transmitters, with one slot's newer record in place of what it held.</summary>
    public static IReadOnlyList<Transmitter> With(IEnumerable<Transmitter> known, Transmitter slot) =>
        known.Where(t => t.Slot != slot.Slot).Append(slot)
             .Where(t => t.Paired).OrderBy(t => t.Slot).ToList();

    /// <summary>The paired transmitters after a read of every slot, keeping what was known of a slot whose reply is unreadable.</summary>
    public static IReadOnlyList<Transmitter> AfterRead(IEnumerable<Transmitter> known, IEnumerable<Transmitter> read) =>
        read.Select(t => t.Unreadable ? known.FirstOrDefault(k => k.Slot == t.Slot) : t)
            .OfType<Transmitter>().Where(t => t.Paired).OrderBy(t => t.Slot).ToList();

    /// <summary>Live lighting brightness, from whichever transmitter is active.</summary>
    /// <remarks>
    /// Returned under the registry's own keys so it can be merged straight
    /// into the values an interface already renders.
    /// </remarks>
    public static Dictionary<string, string> Lighting(IEnumerable<Transmitter> transmitters)
    {
        foreach (var entry in transmitters)
        {
            if (!entry.Active || entry.Control.Count <= ControlLed2) continue;
            return new Dictionary<string, string>
            {
                ["401"] = entry.Control[ControlLed1],
                ["402"] = entry.Control[ControlLed2],
            };
        }
        return new Dictionary<string, string>();
    }

    private static List<string> StringsOf(JsonElement block, string property)
    {
        var values = new List<string>();
        if (block.ValueKind != JsonValueKind.Object) return values;
        if (!block.TryGetProperty(property, out var array)
            || array.ValueKind != JsonValueKind.Array) return values;
        foreach (var item in array.EnumerateArray())
            values.Add(item.ValueKind == JsonValueKind.String
                ? item.GetString() ?? "" : item.GetRawText());
        return values;
    }

    private static string At(IReadOnlyList<string> values, int index) =>
        index >= 0 && index < values.Count ? values[index] : "";
}
