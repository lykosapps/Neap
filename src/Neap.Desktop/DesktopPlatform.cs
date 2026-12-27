using Avalonia.Threading;
using Neap.Core.Audio;
using Neap.Core.Audio.Pulse;

namespace Neap.Desktop;

/// <summary>What the app runs on when it runs through Avalonia, on Windows or Linux.</summary>
/// <remarks>
/// What a system cannot offer yet is left out through <see cref="Unsupported"/>
/// and says so, so the screens leave the control out rather than show one
/// that does nothing.
/// </remarks>
public sealed class DesktopPlatform : IPlatform
{
    public IUiThread Ui { get; } = new AvaloniaUi();

    public IRouteSource Routes => SystemRoutes.Instance;

    /// <remarks>Only the build made for Windows can reach Windows' spatial sound.</remarks>
    public ISpatialAudio Spatial { get; } =
#if WINDOWS
        OperatingSystem.IsWindows() ? new Neap.WinRt.WindowsSpatial() : Unsupported.Spatial;
#else
        Unsupported.Spatial;
#endif

    /// <remarks>A Linux desktop with no X display, or no library to reach it, has no keys to take, and the log says why.</remarks>
    public IHotkeys CreateHotkeys(MixService mix, ProfileService profiles)
    {
        if (OperatingSystem.IsWindows()) return new HotkeyService(mix, profiles);
        if (OperatingSystem.IsLinux())
        {
            if (X11Hotkeys.Unavailable is not { } why) return new X11Hotkeys(mix, profiles);
            AppLog.Write($"keyboard shortcuts: not offered, as {why}");
        }
        return Unsupported.Hotkeys(mix, profiles);
    }

    public IRing CreateRing(AudioRoute route) =>
        OperatingSystem.IsWindows() ? new RingService(route) : Unsupported.Ring;

    public SoundSurvey Survey(TimeSpan listen, Func<uint, string> name) =>
        OperatingSystem.IsWindows()
            ? Routing.Survey(listen, name)
            : OperatingSystem.IsLinux()
                ? PulseRouting.Survey()
                : throw new InvalidOperationException("this system cannot yet say where its sound is going, for a problem report");

    public string ProgramName(uint pid) => SystemTools.ProgramName(pid);

    public Task Open(Uri link) => SystemTools.Open(link);

    public void Reveal(string path) => SystemTools.Reveal(path);

    public string Downloads() => SystemTools.Downloads();

    /// <summary>Avalonia's UI thread.</summary>
    private sealed class AvaloniaUi : IUiThread
    {
        public void Post(Action action) => Dispatcher.UIThread.Post(action);

        public IDisposable Every(TimeSpan interval, Action tick)
        {
            var timer = new DispatcherTimer(interval, DispatcherPriority.Normal, (_, _) => tick());
            timer.Start();
            return new Stop(timer);
        }

        private sealed class Stop(DispatcherTimer timer) : IDisposable
        {
            public void Dispose() => timer.Stop();
        }
    }
}
