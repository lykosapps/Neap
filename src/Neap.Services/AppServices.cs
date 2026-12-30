using Neap.Core;
using Neap.Core.Audio;
using Neap.Core.Hid;

namespace Neap.Services;

/// <summary>
/// The app's long-lived services, in one place.
/// </summary>
/// <remarks>
/// There is exactly one of each and they outlive every page, because the
/// headset connection does: navigating between tabs must not drop the link
/// or re-do the 1.2-second full read. Created once on the UI thread when the
/// main window is constructed.
/// </remarks>
public static class AppServices
{
    public static HeadsetService Headset { get; private set; } = null!;
    public static MixService Mix { get; private set; } = null!;
    public static NoiseService Noise { get; private set; } = null!;
    public static PresetService Presets { get; private set; } = null!;
    public static ProfileService Profiles { get; private set; } = null!;
    public static AutoSwitchService AutoSwitch { get; private set; } = null!;
    public static IHotkeys Hotkeys { get; private set; } = null!;
    public static AudioRoute AudioRoute { get; private set; } = null!;
    public static IRing Ring { get; private set; } = null!;
    public static SessionRecorder Recorder { get; private set; } = null!;
    public static MicFollowsHeadset MicFollow { get; private set; } = null!;
    public static AudioAutoSwitchService AudioAutoSwitch { get; private set; } = null!;
    public static UpdateService Updates { get; private set; } = null!;
    public static FirmwareEditService Firmware { get; private set; } = null!;
    public static ParametricService Parametric { get; private set; } = null!;
    public static ParametricSetup ParametricOn { get; private set; } = null!;
    public static SwarmService Swarm { get; private set; } = null!;

    /// <summary>Where the headset's transmitters are looked for.</summary>
    public static IDeviceSource Devices { get; } = (IDeviceSource?)Pretend.Headset ?? SystemDevices.Instance;

    public static void Start()
    {
        if (Headset is not null) return;

        // Before anything else: put back volumes a previous run left turned
        // down. An unclean exit is the one case where somebody is left with
        // a quiet application and no idea why.
        _ = MixService.Recover();

        ToneOutput.Trouble = line => AppLog.Write($"tone: {line}");

        Pretend.Start();
        HeadsetModels.IncludeTestBuilds = Pretend.Active || HeadsetModels.IsTestBuild(AppInfo.Version);

        // A practice run asked for the Parametric mode starts with it turned on, so a picture of it can be taken.
        if (Pretend.Parametric) AppSettings.Update(settings => (settings.ParametricOn, settings.ParametricActive, settings.ParametricTakenOver) = (true, true, false));

        AudioRoute = new AudioRoute();
        Ring = Platform.Current.CreateRing(AudioRoute);
        Headset = new HeadsetService(Devices, cabled: () => Pretend.Wired || AudioRoute.Cable.Length > 0);
        Mix = new MixService(Headset);
        Firmware = new FirmwareEditService(Headset, Pretend.Active ? Pretend.Firmware : new BootRomFirmwareWriter(),
            Pretend.Windows is { } pretendWindows ? pretendWindows.Programs : AutoSwitchService.RunningPrograms);
        Swarm = Pretend.Windows is { } pretendSwarm
            ? new SwarmService(pretendSwarm.Programs, () => SwarmService.ClosePretend(pretendSwarm))
            : new SwarmService(AutoSwitchService.RunningPrograms, SwarmService.CloseProcesses);
        Noise = new NoiseService(Headset, Firmware);
        Presets = new PresetService(Headset);
        Parametric = new ParametricService(Headset);
        Parametric.Watch();
        ParametricOn = new ParametricSetup(Headset, Parametric);
        Profiles = new ProfileService(Headset);
        AutoSwitch = Pretend.Windows is { } windows
            ? new AutoSwitchService(Profiles, Headset, windows.Programs, windows.Recording)
            : new AutoSwitchService(Profiles, Headset, AutoSwitchService.RunningPrograms, MicrophoneUsers.Now);
        Recorder = new SessionRecorder(Headset);
        MicFollow = new MicFollowsHeadset(Headset, AudioRoute);
        AudioAutoSwitch = new AudioAutoSwitchService(Headset, AudioRoute);
        Hotkeys = Platform.Current.CreateHotkeys(Mix, Profiles);
        Hotkeys.Enable(Hotkeys.Supported && AppSettings.Current.MixHotkeys && !Pretend.Active);
        Hotkeys.Refresh();
        Updates = new UpdateService();

        // Pick up where the last run left off. Otherwise the mix starts only
        // when somebody opens Home and chooses an application
        // again, and a login launch, which never shows a window, sits there
        // with the chat wheel doing nothing.
        if (Mix.ChatApps.Count > 0) Mix.Start();
    }

    private static bool _stopped;

    /// <summary>Puts everything back and lets go of the headset, once however many times it is asked.</summary>
    /// <remarks>The window stops the app before it closes, and the app's exit stops it again.</remarks>
    public static void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        // Before the headset is let go, and waited for, so a curve taken off
        // for a comparison goes back on: letting go stops the queue first.
        if (Presets?.EndAllCompares() == true && Headset?.Flush(TimeSpan.FromSeconds(2)) == false)
            AppLog.Write("equaliser: closing before the curve taken off for a comparison was all put back");
        Updates?.Dispose();
        Swarm?.Dispose();
        Recorder?.Dispose();
        AudioAutoSwitch?.Dispose();
        MicFollow?.Dispose();
        Hotkeys?.Dispose();
        Mix?.Dispose();
        Noise?.Dispose();
        AutoSwitch?.Dispose();
        Profiles?.Dispose();
        Headset?.Dispose();
        Ring?.Dispose();
        AudioRoute?.Dispose();
        Pretend.Stop();
    }
}
