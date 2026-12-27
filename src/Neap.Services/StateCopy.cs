using Neap.Core.Connection;
using Neap.Core.Mix;

namespace Neap.Services;

/// <summary>
/// The words for each state the headset can be in, kept in one place.
/// </summary>
/// <remarks>
/// <para>
/// Written once so they cannot drift. Each state is explained in up to three
/// places (Home, the notice in the mix, and the header's tooltip), and
/// separately written copies disagree: one names the keyboard and another does
/// not, or one says the mix "still works" without saying the wheel does not.
/// Everything that explains a state takes its sentences from here.
/// </para>
/// <para>
/// The shape is the same for every state: what is happening, what still
/// works, the one thing to do, and a fallback in case that is not enough.
/// </para>
/// </remarks>
public static class StateCopy
{
    /// <summary>The few words for a state, in the header and on Home alike.</summary>
    public static string Label(Headline headline) => headline switch
    {
        Headline.Connected => Strings.Get("State_Connected"),
        Headline.NoSound => Strings.Get("State_NoSound"),
        Headline.SettingsUnavailable => Strings.Get("State_SettingsUnavailable"),
        Headline.HeadsetOff => Strings.Get("State_HeadsetOff"),
        Headline.NotConnected => Strings.Get("State_NotConnected"),
        Headline.Connecting => Strings.Get("State_Connecting"),
        Headline.NoAccess => Strings.Get("State_NoAccess"),
        _ => Strings.Get("State_NothingPluggedIn"),
    };

    public static string WhatReadOnly => Strings.Get("State_WhatReadOnly");

    // -- settings out of reach ---------------------------------------------

    public static string WhatUnreachable => Strings.Get("State_WhatUnreachable");

    public static string FixUnreachable => Strings.Get("State_FixUnreachable");

    /// <summary>
    /// Settings out of reach, with the transmitter that carried the sound gone
    /// too.
    /// </summary>
    /// <remarks>
    /// One fix is offered, and it is the whole one: switching off and on
    /// brings back sound, microphone, settings and the chat wheel together.
    /// CrossPlay would bring back only the sound.
    /// </remarks>
    public static string WhatUnreachableNoSound => Strings.Get("State_WhatUnreachableNoSound");

    // -- connected, no sound -----------------------------------------------

    public static string WhatNoSound => Strings.Get("State_WhatNoSound");

    public static string FixNoSound => Strings.Get("State_FixNoSound");

    public static string FallbackNoSound => Strings.Get("State_FallbackNoSound");

    // -- switched off or out of range ----------------------------------------

    public static string WhatOff => Strings.Get("State_WhatOff");

    public static string FixOff => Strings.Get("State_FixOff");

    public static string FallbackOff => Strings.Get("State_FallbackOff");

    // -- a transmitter that has stopped answering ----------------------------

    public static string WhatStopped => Strings.Get("State_WhatStopped");

    public static string FixStopped => Strings.Get("State_FixStopped");

    // -- switched off, on its cable -------------------------------------------

    /// <summary>
    /// Said plainly, unlike <see cref="WhatOff"/>: over the cable the app can
    /// see the headset is off, because its sound device goes, and a cable has
    /// no out of range.
    /// </summary>
    public static string WhatOffOnCable => Strings.Get("State_WhatOffOnCable");

    // -- the mix, without the wheel ------------------------------------------

    /// <summary>Windows is sending sound to a device the headset is not listening on.</summary>
    public static string SoundElsewhere => Strings.Get("State_SoundElsewhere");

    /// <summary>The word on the dial's cap for how the mix leans.</summary>
    public static string MixLeanText(int mix) => MixLevels.Lean(mix) switch
    {
        MixLean.GameOnly => Strings.Get("Mix_GameOnly"),
        MixLean.TowardGame => Strings.Get("Mix_TowardGame"),
        MixLean.Balanced => Strings.Get("Mix_Balanced"),
        MixLean.TowardChat => Strings.Get("Mix_TowardChat"),
        _ => Strings.Get("Mix_ChatOnly"),
    };

    /// <summary>The mix in plain words, for screen readers.</summary>
    public static string MixSummary(int mix) =>
        Strings.Format("Mix_Levels", MixLeanText(mix), MixLevels.Game(mix), MixLevels.Chat(mix));

    /// <summary>What still moves the mix when the wheel cannot.</summary>
    /// <remarks>
    /// The keyboard is named precisely. The shortcuts ship off, so this gives
    /// the actual keys when they are on, and when they are not, says where
    /// they are turned on: the Settings button on Home's Game and chat card,
    /// which nothing else in the window points to.
    /// </remarks>
    public static string MixWithoutWheel()
    {
        var keys = AppServices.Hotkeys;
        if (!keys.Supported) return Strings.Get("State_MixWithDial");
        if (!keys.Enabled) return Strings.Get("State_MixKeysInSettings");
        // A key the system refused does nothing, so it is not offered.
        var working = new[] { MixKey.TowardGame, MixKey.TowardChat }.Where(which => keys.Trouble(which) is null).ToList();
        return working.Count switch
        {
            2 => Strings.Format("State_MixWithKeys", keys.Key(MixKey.TowardGame), keys.Key(MixKey.TowardChat)),
            1 => Strings.Format("State_MixWithKey", keys.Key(working[0])),
            _ => Strings.Get("State_MixWithDial"),
        };
    }
}
