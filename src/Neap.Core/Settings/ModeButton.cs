using Neap.Core.Firmware;

namespace Neap.Core.Settings;

/// <summary>What a Mode button assignment does on the headset.</summary>
public enum ModeAction
{
    NoiseCancellation,
    NextPreset,
    NoiseGate,
    ChatBoost,
}

/// <summary>A job the Mode button can be given.</summary>
/// <param name="Function">The value written to the headset, a key of <see cref="Registry.ModeButtonOptions"/>.</param>
/// <param name="Cycles">Whether the app turns noise cancellation's on and off into the three-step cycle.</param>
public readonly record struct ModeChoice(int Function, bool Cycles);

/// <summary>The jobs the Mode button can be given, the headset's own and the app's.</summary>
/// <remarks>
/// The three-step cycle through noise control is not a function the headset
/// has. On the headset it is noise cancellation on/off, and the app does the
/// rest; see <see cref="NoiseControl"/>. So it is offered next to that one,
/// and shown only while the headset's function is noise cancellation.
/// Edited firmware has the cycle as its own noise cancellation function, so
/// there the app's cycle is not offered at all. Headsets without noise
/// cancellation supply their own wire-value mapping in
/// <see cref="HeadsetModel.ModeButtonActions"/>.
/// </remarks>
public static class ModeButton
{
    /// <summary>The Stealth Pro II's function that toggles noise cancellation.</summary>
    public const int NoiseCancellation = 0;

    /// <summary>The Stealth Pro II's Mode button assignments, used when a headset defines none of its own.</summary>
    public static readonly IReadOnlyDictionary<int, ModeAction> DefaultActions =
        new Dictionary<int, ModeAction>
        {
            [0] = ModeAction.NoiseCancellation,
            [1] = ModeAction.NextPreset,
            [2] = ModeAction.NoiseGate,
        };

    /// <summary>The wire-value assignments for a headset's Mode button.</summary>
    public static IReadOnlyDictionary<int, ModeAction> ActionsOf(HeadsetModel? model) =>
        model?.ModeButtonActions ?? DefaultActions;

    /// <summary>What a wire value does on a headset's Mode button, or null if not listed for it.</summary>
    public static ModeAction? ActionOf(HeadsetModel? model, int function) =>
        ActionsOf(model).TryGetValue(function, out var action) ? action : null;

    /// <summary>Gets every choice for the Stealth Pro II, in the order they are offered.</summary>
    public static IReadOnlyList<ModeChoice> Choices { get; } = ChoicesOf(null);

    /// <summary>Gets every choice for a headset, in the order they are offered.</summary>
    public static IReadOnlyList<ModeChoice> ChoicesOf(HeadsetModel? model)
    {
        var actions = ActionsOf(model);
        return actions.Keys.Order()
            .SelectMany(function => actions[function] == ModeAction.NoiseCancellation
                ? new[] { new ModeChoice(function, false), new ModeChoice(function, true) }
                : new[] { new ModeChoice(function, false) })
            .ToList();
    }

    /// <summary>Whether a choice is offered for the headset's firmware.</summary>
    /// <param name="choice">One of <see cref="Choices"/>.</param>
    /// <param name="headsetCycles">Whether the headset's own firmware runs the noise cycle.</param>
    public static bool Offered(ModeChoice choice, bool headsetCycles) => !(headsetCycles && choice.Cycles);

    /// <summary>The choice in effect on the Stealth Pro II, or null until the headset reports its function.</summary>
    public static ModeChoice? Shown(int? function, bool cycling, bool headsetCycles) =>
        Shown(null, function, cycling, headsetCycles);

    /// <summary>The choice in effect for a headset, or null until the headset reports its function.</summary>
    public static ModeChoice? Shown(HeadsetModel? model, int? function, bool cycling, bool headsetCycles) =>
        function is int f
            ? new ModeChoice(f, ActionOf(model, f) == ModeAction.NoiseCancellation && cycling && !headsetCycles)
            : null;

    /// <summary>Whether the firmware's own cycle is shown under the Mode button's jobs, with its state.</summary>
    /// <param name="offered">Whether firmware edits are offered for the headset.</param>
    /// <param name="pageShown">Whether the Firmware page is in the menu.</param>
    /// <param name="edit">The state of the edit that adds the cycle.</param>
    /// <remarks>
    /// The Firmware page is asked for in Settings, so an edit is not put in
    /// front of someone who has not asked for it. One already on the headset
    /// is shown all the same, as it is why the button does what it does.
    /// </remarks>
    public static bool ShowsFirmwareCycle(bool offered, bool pageShown, EditStatus edit) =>
        offered && (pageShown || edit == EditStatus.Installed);
}
