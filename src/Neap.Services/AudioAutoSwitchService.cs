using Neap.Core.Connection;

namespace Neap.Services;

/// <summary>
/// Moves the system's default audio devices to the headset when it connects
/// and back to a previous or pinned device when it switches off, according to
/// <see cref="AudioAutoSwitch"/>.
/// </summary>
/// <remarks>
/// Work runs serialized off the UI thread so audio enumeration and default
/// changes never block the screens and state transitions apply in order.
/// </remarks>
public sealed class AudioAutoSwitchService : IDisposable
{
    private readonly HeadsetService _headset;
    private readonly AudioRoute _route;
    private readonly AudioAutoSwitch _engine;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stopping = new();
    private string _lastCable;
    private bool _disposed;

    public AudioAutoSwitchService(HeadsetService headset, AudioRoute route)
    {
        _headset = headset;
        _route = route;
        _lastCable = route.Cable;

        var settings = AppSettings.Current;
        var saved = new SavedAudioDefaults(
            settings.LastOtherOutputId, settings.LastOtherOutputName,
            settings.LastOtherCallsId, settings.LastOtherCallsName,
            settings.LastOtherInputId, settings.LastOtherInputName,
            settings.LastOtherCallsInputId, settings.LastOtherCallsInputName);

        _engine = new AudioAutoSwitch(hasCallsRole: OperatingSystem.IsWindows(), saved);
        if (_engine.ObserveRoute(route.Output, route.Calls, route.Input, route.CallsInput))
            SaveRemembered(_engine.Remembered);

        // Seed the engine from the current state so startup never switches audio unexpectedly.
        _ = _engine.OnStatus(
            headset.Status, route.Cable,
            route.Output, route.Calls, route.Input, route.CallsInput,
            outputs: [], inputs: [],
            new AudioSwitchOptions(Enabled: false, SwitchCalls: false, SwitchMicrophone: false, null, null));

        _headset.StatusChanged += OnStatusChanged;
        _route.Changed += OnRouteChanged;
    }

    private void OnStatusChanged(HeadsetStatus status) => Queue(status);

    private void OnRouteChanged()
    {
        string cable = _route.Cable;
        bool cableChanged = !string.Equals(cable, _lastCable, StringComparison.OrdinalIgnoreCase);
        _lastCable = cable;

        var output = _route.Output;
        var calls = _route.Calls;
        var input = _route.Input;
        var callsInput = _route.CallsInput;
        var status = _headset.Status;
        bool evaluate = cableChanged && status.Link == Link.Connected;

        QueueWork(async token =>
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (_engine.ObserveRoute(output, calls, input, callsInput))
                    SaveRemembered(_engine.Remembered);
                if (evaluate)
                    EvaluateCore(status);
            }
            finally
            {
                _gate.Release();
            }
        });
    }

    private void Queue(HeadsetStatus status) =>
        QueueWork(async token =>
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                EvaluateCore(status);
            }
            finally
            {
                _gate.Release();
            }
        });

    private void QueueWork(Func<CancellationToken, Task> work)
    {
        if (_disposed) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await work(_stopping.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                AppLog.Write($"audio switch: unexpected error: {ex.Message}");
            }
        });
    }

    private void EvaluateCore(HeadsetStatus status)
    {
        var settings = AppSettings.Current;
        var options = new AudioSwitchOptions(
            settings.AutoSwitchAudio,
            settings.AutoSwitchCalls,
            settings.AutoSwitchMicrophone,
            settings.AutoSwitchFallbackId,
            settings.AutoSwitchFallbackName);

        var look = AudioRoute.ReadNow();
        var outputs = options.Enabled ? AudioRoute.Devices(output: true) : [];
        var inputs = options.Enabled && options.SwitchMicrophone ? AudioRoute.Devices(output: false) : [];

        var before = _engine.Remembered;
        var decision = _engine.OnStatus(
            status, look.Cable,
            look.Output, look.Calls, look.Input, look.CallsInput,
            outputs, inputs, options);

        if (decision.Remembered != before)
            SaveRemembered(decision.Remembered);
        if (decision.Note is { } note)
            AppLog.Write($"audio switch: {note}");

        bool switched = false;
        foreach (var command in decision.Commands)
        {
            string role = command.Output
                ? (command.Calls ? "calls output" : "output")
                : (command.Calls ? "calls microphone" : "microphone");
            try
            {
                if (AudioRoute.SetDefault(command.DeviceId, command.Output, command.Calls))
                {
                    AppLog.Write($"audio switch: moved {role} to {command.DeviceName}");
                    switched = true;
                }
                else
                {
                    AppLog.Write($"audio switch: could not move {role} to {command.DeviceName}");
                }
            }
            catch (Exception ex)
            {
                AppLog.Write($"audio switch: failed to move {role} to {command.DeviceName}: {ex.Message}");
            }
        }

        if (switched) _route.RefreshNow();
    }

    private static void SaveRemembered(SavedAudioDefaults saved) =>
        AppSettings.Update(settings =>
        {
            settings.LastOtherOutputId = saved.OutputId;
            settings.LastOtherOutputName = saved.OutputName;
            settings.LastOtherCallsId = saved.CallsId;
            settings.LastOtherCallsName = saved.CallsName;
            settings.LastOtherInputId = saved.InputId;
            settings.LastOtherInputName = saved.InputName;
            settings.LastOtherCallsInputId = saved.CallsInputId;
            settings.LastOtherCallsInputName = saved.CallsInputName;
        });

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _headset.StatusChanged -= OnStatusChanged;
        _route.Changed -= OnRouteChanged;
        _stopping.Cancel();
        _stopping.Dispose();
        _gate.Dispose();
    }
}
