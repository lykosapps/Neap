using Neap.Core.Audio;
using Neap.Core.Connection;
using Neap.Core.Pretend;

namespace Neap.Services;

/// <summary>
/// Where the system is sending sound and taking the microphone from, kept
/// current, with an event when either moves.
/// </summary>
/// <remarks>
/// The system moves them by itself: when a transmitter is plugged in or pulled
/// out, and when the headset is plugged in with a USB-C cable, which can take
/// both the sound and the microphone with it. Anything that depends on where
/// they are has to be told, not left to find out the next time something
/// else makes it look.
/// </remarks>
public sealed class AudioRoute : IDisposable
{
    private readonly IUiThread _ui = Platform.Current.Ui;
    private readonly IDisposable? _watch;
    private readonly System.Threading.Timer _poll;
    private int _pending;

    /// <summary>
    /// How often to look anyway, in case the notifications could not be set up
    /// or one goes missing: a stale answer here is a wrong warning.
    /// </summary>
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(5);

    public AudioRoute()
    {
        (Output, Calls, Input, CallsInput, Cable) = Look();
        try
        {
            // Raised on the audio system's own thread, which must not be held
            // up: all these do is ask for a look shortly.
            _watch = Source.Watch(Soon);
        }
        catch (Exception ex)
        {
            // The poll below still notices every change, only later.
            AppLog.Write($"audio route: no device notifications, polling only: {ex.Message}");
        }
        _poll = new System.Threading.Timer(_ => Soon(), null, PollEvery, PollEvery);
    }

    /// <summary>The default output, and the headset device behind it if it is one.</summary>
    public Routed? Output { get; private set; }

    /// <summary>
    /// The default output for calls, which chat apps can use, where the system
    /// has one. It is set apart from the output, and does not move with it.
    /// </summary>
    public Routed? Calls { get; private set; }

    /// <summary>The default microphone, likewise.</summary>
    public Routed? Input { get; private set; }

    /// <summary>The default microphone for calls.</summary>
    public Routed? CallsInput { get; private set; }

    /// <summary>
    /// The headset's own device, when it is plugged in with a USB-C cable:
    /// its product id, or empty.
    /// </summary>
    public string Cable { get; private set; } = "";

    /// <summary>Whether the headset's USB-C cable is its connection; see <see cref="ConnectionLine.OverCable"/>.</summary>
    public bool OverCable(HeadsetStatus status) => ConnectionLine.OverCable(status, Cable);

    /// <summary>Any of these moved. Raised on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>
    /// Whether the system sends sound to a device the headset is not listening
    /// on, by the same rules as the routing warning.
    /// </summary>
    /// <remarks>
    /// Kept until the route or the status changes: Home asks on every headset
    /// reading, several a second while the wheel turns, and answering means
    /// asking the system for its devices.
    /// </remarks>
    public bool SoundElsewhere(HeadsetStatus status)
    {
        if (_elsewhere is { } known && known.Status == status) return known.Result;
        bool result = RoutingCheck.Judge(status, Output, Calls, Input, CallsInput, Cable,
                Belonging, microphone: false)
            is { } verdict && verdict.Wrong.Any(w => w.Role == AudioRole.Sound);
        _elsewhere = (status, result);
        return result;
    }

    private (HeadsetStatus Status, bool Result)? _elsewhere;

    /// <summary>
    /// Look again in a moment. The system sends a burst of these for one change —
    /// a notice per role, per flow — and one look covers them all.
    /// </summary>
    private void Soon()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 1) return;
        _ = Task.Delay(300).ContinueWith(_ =>
        {
            Interlocked.Exchange(ref _pending, 0);
            var seen = Look();
            _ui.Post(() =>
            {
                if (seen == (Output, Calls, Input, CallsInput, Cable)) return;
                (Output, Calls, Input, CallsInput, Cable) = seen;
                _elsewhere = null;
                Changed?.Invoke();
            });
        }, TaskScheduler.Default);
    }

    /// <summary>The names of one transmitter's devices, output or microphone.</summary>
    public static List<string> Belonging(string product, bool output) => Source.Belonging(product, output);

    /// <summary>All active playback or recording devices offered by the system.</summary>
    public static List<AudioDevice> Devices(bool output) => Source.Devices(output);

    /// <summary>Reads the system's current defaults directly without waiting for the next poll.</summary>
    public static RouteLook ReadNow() => Source.Look();

    /// <summary>Sets the system's default playback or recording device for the given role.</summary>
    public static bool SetDefault(string deviceId, bool output, bool calls) => Source.SetDefault(deviceId, output, calls);

    /// <summary>Schedules a fresh read of the system's defaults shortly.</summary>
    public void RefreshNow() => Soon();

    /// <summary>Where the routes are read from: the system's, or a pretend run's own.</summary>
    private static IRouteSource Source => Pretend.Active ? PretendRoutes.Instance : Platform.Current.Routes;

    private static (Routed?, Routed?, Routed?, Routed?, string) Look()
    {
        var look = Source.Look();
        return (look.Output, look.Calls, look.Input, look.CallsInput, look.Cable);
    }

    /// <summary>A pretend run's routes, kept strictly in memory.</summary>
    private sealed class PretendRoutes : IRouteSource
    {
        public static PretendRoutes Instance { get; } = new();

        public RouteLook Look() => Pretend.Windows is { } windows
            ? new(windows.CurrentDefault(output: true), windows.CurrentDefault(output: true, calls: true),
                windows.CurrentDefault(output: false), windows.CurrentDefault(output: false, calls: true),
                PretendWindows.Cable())
            : new(PretendWindows.Default(output: true), PretendWindows.Default(output: true),
                PretendWindows.Default(output: false), PretendWindows.Default(output: false),
                PretendWindows.Cable());

        public List<string> Belonging(string product, bool output) => PretendWindows.Belonging(product, output);

        public List<AudioDevice> Devices(bool output) => PretendWindows.ListDevices(output);

        public bool SetDefault(string deviceId, bool output, bool calls) =>
            Pretend.Windows?.SetDefault(deviceId, output, calls) ?? false;

        public IDisposable? Watch(Action moved) => null;
    }

    public void Dispose()
    {
        _poll.Dispose();
        try { _watch?.Dispose(); }
        catch (Exception ex) { AppLog.Write($"could not stop watching the sound devices: {ex.Message}"); }
    }
}
