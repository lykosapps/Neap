namespace Neap.Core.Settings;

/// <summary>
/// Decides when Neap sets or clears the app-present flag (0x500) on v6 headsets
/// whose lower dial only reports game/chat mix (0x510) while that flag is 1,
/// and how to keep the physical Superhuman Hearing button working while it is.
/// </summary>
/// <remarks>
/// On v6 firmware, setting 0x500 (SwarmActive) to 1 lets the lower dial emit
/// 0x510 when assigned to game/chat mix (0xA20 = 2), but also redirects the
/// physical Superhuman Hearing button from 0x800 to the RAM-only 0x530 flag
/// (SP2Tools F121, F122). Keeping 0x500 at 1 only while 0xA20 is 2, clearing
/// it on release, and forwarding 0x530 changes onto Superhuman Hearing preserves
/// the headset button's normal behaviour.
/// </remarks>
public static class SwarmChatWheel
{
    /// <summary>The app-present flag key in the Swm group (SwarmActive).</summary>
    public const int FlagKey = 0x500;

    /// <summary>The RAM-only Superhuman Hearing flag toggled while 0x500 is 1 (SwarmSHH).</summary>
    public const int HearingFlagKey = 0x530;

    /// <summary>The lower dial's function assignment key (Enc).</summary>
    public const int DialFunctionKey = 0xA20;

    /// <summary>The wire value of 0xA20 for game and chat mix.</summary>
    public const int ChatMixFunction = 2;

    /// <summary>The standard Superhuman Hearing key mapped to 0x800 on v6 headsets.</summary>
    public const int HearingKey = 0x720;

    /// <summary>The value to write to 0x500 so it matches the lower dial's function, or null to send nothing.</summary>
    /// <param name="model">The connected headset model, or null when unrecognised.</param>
    /// <param name="dialFunction">The current 0xA20 dial function, or null when unread.</param>
    /// <param name="currentFlag">The current 0x500 flag reported by the headset, or null when Swm gave no answer.</param>
    public static int? DesiredFlag(HeadsetModel? model, int? dialFunction, int? currentFlag)
    {
        if (model is not { SwarmActiveForChatWheel: true } || currentFlag is null) return null;
        int want = dialFunction == ChatMixFunction ? 1 : 0;
        return currentFlag == want ? null : want;
    }

    /// <summary>Whether 0x500 should be cleared to 0 when suspending or closing the connection.</summary>
    /// <param name="model">The connected headset model, or null when unrecognised.</param>
    /// <param name="currentFlag">The current 0x500 flag reported by the headset, or null when unread.</param>
    /// <param name="raisedByApp">Whether this session wrote 0x500 to 1.</param>
    public static bool ShouldClearOnRelease(HeadsetModel? model, int? currentFlag, bool raisedByApp) =>
        model is { SwarmActiveForChatWheel: true } && (raisedByApp || currentFlag == 1);

    /// <summary>The Superhuman Hearing value (0 or 1) to write when 0x530 moves while 0x500 is 1, or null to do nothing.</summary>
    /// <param name="model">The connected headset model, or null when unrecognised.</param>
    /// <param name="authoritative">Whether the reading came from a full authoritative read rather than a live update.</param>
    /// <param name="swarmActive">The current 0x500 flag.</param>
    /// <param name="previousSwarmHearing">The previous 0x530 reading, or null if not yet read.</param>
    /// <param name="incomingSwarmHearing">The new 0x530 reading from the update.</param>
    /// <param name="currentHearing">The current standard Superhuman Hearing state (0x720, mapped to 0x800).</param>
    /// <remarks>
    /// A move from 0 to 1 toggles Superhuman Hearing even if the app had already
    /// turned it on. A move from 1 to 0 only turns Superhuman Hearing off if it
    /// is currently on, so an equaliser change clearing both flags never flips
    /// Superhuman Hearing back on.
    /// </remarks>
    public static int? ForwardHearing(
        HeadsetModel? model,
        bool authoritative,
        int? swarmActive,
        int? previousSwarmHearing,
        int incomingSwarmHearing,
        int? currentHearing)
    {
        if (model is not { SwarmActiveForChatWheel: true } || authoritative || swarmActive != 1) return null;
        if (previousSwarmHearing is null || previousSwarmHearing == incomingSwarmHearing) return null;
        return incomingSwarmHearing switch
        {
            1 => currentHearing == 1 ? 0 : 1,
            0 => currentHearing == 1 ? 0 : null,
            _ => null,
        };
    }
}
