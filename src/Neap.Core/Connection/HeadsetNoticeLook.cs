namespace Neap.Core.Connection;

/// <summary>Which top-of-page notice a headset page shows, if any.</summary>
public enum HeadsetNoticeKind
{
    /// <summary>Nothing to explain at the top of the page.</summary>
    None,

    /// <summary>The system will not let Neap open the headset until access is granted.</summary>
    AccessDenied,

    /// <summary>Swarm II is running and can interfere with Neap's readings.</summary>
    SwarmRunning,

    /// <summary>A known headset whose support is currently gated to test builds.</summary>
    TestBuildOnly,

    /// <summary>A connected headset Neap does not yet support writing to.</summary>
    ReadOnly,

    /// <summary>Turtle Beach USB hardware is plugged in, with no Swarm II control channel.</summary>
    UnsupportedUsb,

    /// <summary>Nothing from Turtle Beach is plugged in.</summary>
    NoHeadset,
}

/// <summary>Decides which single notice banner sits at the top of headset pages.</summary>
/// <remarks>
/// Keeping the priority here ensures every page says the same thing in the
/// same order, and never stacks two contradicting banners.
/// </remarks>
public static class HeadsetNoticeLook
{
    /// <param name="accessDenied">Whether the operating system denied access to the headset.</param>
    /// <param name="swarmRunning">Whether Swarm II is currently running.</param>
    /// <param name="link">The headset link state.</param>
    /// <param name="readOnly">Whether the connected headset is read-only in this build.</param>
    /// <param name="testBuildModel">The test-build-only model matching the connected hardware, if any.</param>
    /// <param name="hasUnsupportedUsb">Whether any Turtle Beach USB device is present with no Swarm II control channel.</param>
    public static HeadsetNoticeKind Of(
        bool accessDenied,
        bool swarmRunning,
        Link link,
        bool readOnly,
        HeadsetModel? testBuildModel = null,
        bool hasUnsupportedUsb = false)
    {
        if (accessDenied) return HeadsetNoticeKind.AccessDenied;
        if (swarmRunning) return HeadsetNoticeKind.SwarmRunning;
        if (link == Link.Connected && readOnly && testBuildModel is not null) return HeadsetNoticeKind.TestBuildOnly;
        if (link == Link.Connected && readOnly) return HeadsetNoticeKind.ReadOnly;
        if (link == Link.Absent && hasUnsupportedUsb) return HeadsetNoticeKind.UnsupportedUsb;
        if (link == Link.Absent) return HeadsetNoticeKind.NoHeadset;
        return HeadsetNoticeKind.None;
    }
}
