using Neap.Core.Audio;

namespace Neap.Core.Connection;

/// <summary>User preferences controlling automatic audio device switching.</summary>
public sealed record AudioSwitchOptions(
    bool Enabled,
    bool SwitchCalls,
    bool SwitchMicrophone,
    string? FallbackOutputId,
    string? FallbackOutputName);

/// <summary>Last observed non-headset system defaults, remembered so switching off can return to them.</summary>
public sealed record SavedAudioDefaults(
    string? OutputId = null,
    string? OutputName = null,
    string? CallsId = null,
    string? CallsName = null,
    string? InputId = null,
    string? InputName = null,
    string? CallsInputId = null,
    string? CallsInputName = null);

/// <summary>One default-device change requested by <see cref="AudioAutoSwitch"/>.</summary>
public sealed record AudioSwitchCommand(string DeviceId, string DeviceName, bool Output, bool Calls);

/// <summary>Commands to run, updated remembered defaults, and any diagnostic note.</summary>
public sealed record AudioSwitchDecision(
    IReadOnlyList<AudioSwitchCommand> Commands,
    SavedAudioDefaults Remembered,
    string? Note);

/// <summary>One entry offered in the fallback output picker.</summary>
public sealed record FallbackChoice(string Id, string Name, string Label, bool Unavailable = false);

/// <summary>
/// Decides when to move system default audio devices to the headset and back
/// to another device as the headset connects, switches route, or powers off.
/// </summary>
/// <remarks>
/// <para>
/// Only connection transitions and active route changes trigger switches, so a
/// manual choice made in the system's sound settings is never fought while the
/// headset stays on. Startup states are recorded without switching, and
/// transient <see cref="Link.Connecting"/> states leave the last settled state
/// intact.
/// </para>
/// <para>Not thread-safe: callers serialize access to each instance.</para>
/// </remarks>
public sealed class AudioAutoSwitch(bool hasCallsRole, SavedAudioDefaults? remembered = null)
{
    private Link? _lastSettled;
    private string _lastTargetProduct = "";

    public SavedAudioDefaults Remembered { get; private set; } = remembered ?? new SavedAudioDefaults();

    /// <summary>Builds the entries for the fallback output selector, keeping an unplugged saved choice visible.</summary>
    public static IReadOnlyList<FallbackChoice> FallbackChoices(
        IReadOnlyList<AudioDevice> activeOutputs,
        string? savedId,
        string? savedName,
        string previousLabel,
        Func<string, string> formatUnavailable)
    {
        var choices = new List<FallbackChoice> { new("", "", previousLabel) };
        var available = activeOutputs
            .Where(d => !d.IsHeadset && d.Id.Length > 0 && d.Name.Length > 0)
            .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var device in available)
            choices.Add(new FallbackChoice(device.Id, device.Name, device.Name));

        if (!string.IsNullOrEmpty(savedId)
            && !choices.Any(c => c.Id.Length > 0 && Same(c.Id, savedId)))
        {
            string label = string.IsNullOrWhiteSpace(savedName) ? savedId : savedName;
            choices.Add(new FallbackChoice(savedId, savedName ?? savedId, formatUnavailable(label), Unavailable: true));
        }
        return choices;
    }

    /// <summary>Remembers any active non-headset defaults without overwriting them with headset devices.</summary>
    public bool ObserveRoute(Routed? output, Routed? calls, Routed? input, Routed? callsInput)
    {
        var current = Remembered;
        if (IsOther(output)) current = current with { OutputId = output!.Id, OutputName = output.Endpoint };
        if (hasCallsRole && IsOther(calls)) current = current with { CallsId = calls!.Id, CallsName = calls.Endpoint };
        if (IsOther(input)) current = current with { InputId = input!.Id, InputName = input.Endpoint };
        if (hasCallsRole && IsOther(callsInput)) current = current with { CallsInputId = callsInput!.Id, CallsInputName = callsInput.Endpoint };

        if (current == Remembered) return false;
        Remembered = current;
        return true;
    }

    /// <summary>Evaluates a headset status update against current defaults and active devices.</summary>
    public AudioSwitchDecision OnStatus(
        HeadsetStatus status,
        string cable,
        Routed? output,
        Routed? calls,
        Routed? input,
        Routed? callsInput,
        IReadOnlyList<AudioDevice> outputs,
        IReadOnlyList<AudioDevice> inputs,
        AudioSwitchOptions options)
    {
        ObserveRoute(output, calls, input, callsInput);

        if (status.Link == Link.Connecting)
            return new AudioSwitchDecision([], Remembered, null);

        string targetProduct = cable.Length > 0 ? cable : status.Product;
        if (_lastSettled is null)
        {
            _lastSettled = status.Link;
            _lastTargetProduct = status.Link == Link.Connected ? targetProduct : "";
            return new AudioSwitchDecision([], Remembered, null);
        }

        var previous = _lastSettled.Value;
        string previousProduct = _lastTargetProduct;
        _lastSettled = status.Link;
        _lastTargetProduct = status.Link == Link.Connected ? targetProduct : "";

        if (!options.Enabled)
            return new AudioSwitchDecision([], Remembered, null);

        var commands = new List<AudioSwitchCommand>();
        var notes = new List<string>();

        if (previous != Link.Connected && status.Link == Link.Connected)
        {
            SwitchToHeadset(status, targetProduct, output, calls, input, callsInput, outputs, inputs, options,
                onlyFromProduct: null, commands, notes);
        }
        else if (previous == Link.Connected && status.Link == Link.Connected
                 && !status.NoSound && targetProduct.Length > 0 && previousProduct.Length > 0
                 && !Same(previousProduct, targetProduct))
        {
            SwitchToHeadset(status, targetProduct, output, calls, input, callsInput, outputs, inputs, options,
                onlyFromProduct: previousProduct, commands, notes);
        }
        else if (previous == Link.Connected && status.Link == Link.Quiet)
        {
            SwitchBackFromHeadset(output, calls, input, callsInput, outputs, inputs, options, commands, notes);
        }

        return new AudioSwitchDecision(commands, Remembered, notes.Count > 0 ? string.Join("; ", notes) : null);
    }

    private void SwitchToHeadset(
        HeadsetStatus status,
        string targetProduct,
        Routed? output,
        Routed? calls,
        Routed? input,
        Routed? callsInput,
        IReadOnlyList<AudioDevice> outputs,
        IReadOnlyList<AudioDevice> inputs,
        AudioSwitchOptions options,
        string? onlyFromProduct,
        List<AudioSwitchCommand> commands,
        List<string> notes)
    {
        if (status.NoSound || targetProduct.Length == 0)
        {
            notes.Add("headset connected with no sound device ready");
            return;
        }

        var headsetOutput = outputs.FirstOrDefault(d => Same(d.Product, targetProduct));
        if (headsetOutput is null)
        {
            notes.Add($"no active headset output found for {targetProduct}");
        }
        else
        {
            if (ShouldFollow(output, onlyFromProduct, headsetOutput.Id))
                commands.Add(new AudioSwitchCommand(headsetOutput.Id, headsetOutput.Name, Output: true, Calls: false));
            if (hasCallsRole && options.SwitchCalls && ShouldFollow(calls, onlyFromProduct, headsetOutput.Id))
                commands.Add(new AudioSwitchCommand(headsetOutput.Id, headsetOutput.Name, Output: true, Calls: true));
        }

        if (!options.SwitchMicrophone) return;

        var headsetInput = inputs.FirstOrDefault(d => Same(d.Product, targetProduct));
        if (headsetInput is null)
        {
            notes.Add($"no active headset microphone found for {targetProduct}");
            return;
        }

        if (ShouldFollow(input, onlyFromProduct, headsetInput.Id))
            commands.Add(new AudioSwitchCommand(headsetInput.Id, headsetInput.Name, Output: false, Calls: false));
        if (hasCallsRole && ShouldFollow(callsInput, onlyFromProduct, headsetInput.Id))
            commands.Add(new AudioSwitchCommand(headsetInput.Id, headsetInput.Name, Output: false, Calls: true));
    }

    private void SwitchBackFromHeadset(
        Routed? output,
        Routed? calls,
        Routed? input,
        Routed? callsInput,
        IReadOnlyList<AudioDevice> outputs,
        IReadOnlyList<AudioDevice> inputs,
        AudioSwitchOptions options,
        List<AudioSwitchCommand> commands,
        List<string> notes)
    {
        bool needOutput = output is { Product.Length: > 0 };
        bool needCalls = hasCallsRole && options.SwitchCalls && calls is { Product.Length: > 0 };
        bool needInput = options.SwitchMicrophone && input is { Product.Length: > 0 };
        bool needCallsInput = hasCallsRole && options.SwitchMicrophone && callsInput is { Product.Length: > 0 };

        if (needOutput || needCalls)
        {
            AudioDevice? pinned = null;
            if (!string.IsNullOrEmpty(options.FallbackOutputId))
            {
                pinned = FindOther(outputs, options.FallbackOutputId, options.FallbackOutputName);
                if (pinned is null)
                    notes.Add($"pinned fallback '{options.FallbackOutputName ?? options.FallbackOutputId}' is not active, trying previous output");
            }

            var playbackFallback = pinned ?? FindOther(outputs, Remembered.OutputId, Remembered.OutputName);
            if (needOutput)
            {
                if (playbackFallback is not null)
                {
                    if (!Same(output!.Id, playbackFallback.Id))
                        commands.Add(new AudioSwitchCommand(playbackFallback.Id, playbackFallback.Name, Output: true, Calls: false));
                }
                else
                {
                    notes.Add("no active fallback output to return to");
                }
            }

            if (needCalls)
            {
                var callsFallback = pinned
                    ?? FindOther(outputs, Remembered.CallsId, Remembered.CallsName)
                    ?? playbackFallback;
                if (callsFallback is not null)
                {
                    if (!Same(calls!.Id, callsFallback.Id))
                        commands.Add(new AudioSwitchCommand(callsFallback.Id, callsFallback.Name, Output: true, Calls: true));
                }
                else
                {
                    notes.Add("no active fallback calls output to return to");
                }
            }
        }

        if (needInput)
        {
            var inputFallback = FindOther(inputs, Remembered.InputId, Remembered.InputName);
            if (inputFallback is not null)
            {
                if (!Same(input!.Id, inputFallback.Id))
                    commands.Add(new AudioSwitchCommand(inputFallback.Id, inputFallback.Name, Output: false, Calls: false));
            }
            else
            {
                notes.Add("no active fallback microphone to return to");
            }
        }

        if (needCallsInput)
        {
            var callsInputFallback = FindOther(inputs, Remembered.CallsInputId, Remembered.CallsInputName)
                ?? FindOther(inputs, Remembered.InputId, Remembered.InputName);
            if (callsInputFallback is not null)
            {
                if (!Same(callsInput!.Id, callsInputFallback.Id))
                    commands.Add(new AudioSwitchCommand(callsInputFallback.Id, callsInputFallback.Name, Output: false, Calls: true));
            }
            else
            {
                notes.Add("no active fallback calls microphone to return to");
            }
        }
    }

    private static bool ShouldFollow(Routed? current, string? onlyFromProduct, string targetId) =>
        (onlyFromProduct is null || (current is not null && Same(current.Product, onlyFromProduct)))
        && !Same(current?.Id, targetId);

    private static AudioDevice? FindOther(IReadOnlyList<AudioDevice> devices, string? id, string? name)
    {
        if (!string.IsNullOrEmpty(id))
        {
            var byId = devices.FirstOrDefault(d => !d.IsHeadset && Same(d.Id, id));
            if (byId is not null) return byId;
        }
        if (!string.IsNullOrEmpty(name))
            return devices.FirstOrDefault(d => !d.IsHeadset && Same(d.Name, name));
        return null;
    }

    private static bool IsOther(Routed? routed) => routed is { Product.Length: 0, Id.Length: > 0 };

    private static bool Same(string? a, string? b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
