using Neap.Core;
using Neap.Core.Audio;
using Neap.Core.Connection;
using Neap.Core.Mix;
using Neap.Core.Presets;
using Neap.Core.Profiles;
using Neap.Core.Settings;

namespace Neap.Services;

/// <summary>
/// Profiles: switched from the header bar, edited from Settings. Saved on this
/// PC; see <see cref="AppSettings.StoredProfile"/>.
/// </summary>
/// <remarks>
/// <para>
/// Everything a profile holds is either a plain headset setting, read and
/// written by name through <see cref="HeadsetService"/>, or one of the three
/// things with a rule of their own: noise control goes through
/// <see cref="NoiseService"/> so a profile's write is never taken for a press
/// of the Mode button, the equaliser presets go through
/// <see cref="PresetService"/> so the baseline it tracks stays right, and
/// spatial sound goes through <see cref="ISpatialAudio"/>, which is the system's
/// setting rather than the headset's.
/// </para>
/// <para>
/// <see cref="Current"/> is read fresh by <see cref="Refresh"/> rather than
/// kept live from every headset notification: reading it touches the system for
/// the spatial format, which is not cheap enough to do on every change. A
/// screen that wants to know whether it is current calls <see cref="Refresh"/>
/// itself, the same way <see cref="PresetService"/>'s callers ask it to load.
/// </para>
/// <para>
/// Spatial sound can also change with nothing here asking for it: from
/// Sound settings itself, or from the spatial sound tile. Every
/// refresh rewatches whichever endpoint it just read, the same way
/// the tile does, so that catches up too rather
/// than waiting for the next unrelated headset notification.
/// </para>
/// </remarks>
public sealed class ProfileService : IDisposable
{
    private readonly HeadsetService _headset;
    private readonly IUiThread _ui = Platform.Current.Ui;
    private Task? _refreshing;
    private IDisposable? _spatialWatch;
    private string? _watchedEndpoint;
    private string? _waitingFor;

    public ProfileService(HeadsetService headset) => _headset = headset;

    public void Dispose() => _spatialWatch?.Dispose();

    /// <summary>The profiles, current settings or active profile changed.</summary>
    public event Action? Changed;

    /// <summary>The person chose a profile themselves: switched to one, or saved a new one.</summary>
    /// <remarks>Not raised for a switch the apps made, nor for discarding back to the same profile.</remarks>
    public event Action? Chosen;

    // Both read the settings file only, with nothing of the instance's own to
    // touch, but stay instance members so every caller reaches profiles the
    // same way, through AppServices.Profiles.
#pragma warning disable CA1822
    public IReadOnlyList<Profile> All => AppSettings.Current.Profiles.Select(ToProfile).ToList();

    public string? ActiveId => AppSettings.Current.ActiveProfileId;

    /// <summary>The profile for the desktop, which comes back when the last app with a profile of its own closes; null if none is set.</summary>
    public string? DefaultId => AppSettings.Current.DefaultProfileId;
#pragma warning restore CA1822

    public Profile? Active => All.FirstOrDefault(p => p.Id == ActiveId);

    /// <summary>The headset's settings right now, as a profile would hold them. Null until fully read.</summary>
    public ProfileSettings? Current { get; private set; }

    /// <summary>Whether the current settings differ from the active profile's.</summary>
    public bool IsEdited => Active is { } active && Current is { } live && ProfileEdits.IsEdited(active.Settings, live);

    /// <summary>Whether a profile can be switched to or saved now, and if not, why.</summary>
    public ProfileReadiness Ready => ProfileGate.Of(_headset.Status.Link, Current is not null, _headset.ReadOnly);

    /// <summary>
    /// Re-reads the current settings. A read already under way is shared
    /// rather than started again.
    /// </summary>
    public Task Refresh() => _refreshing is { IsCompleted: false } running ? running : (_refreshing = RefreshCore());

    private async Task RefreshCore()
    {
        Current = await ReadCurrent();
        Changed?.Invoke();
    }

    private async Task<ProfileSettings?> ReadCurrent()
    {
        var model = _headset.Model;
        var mode = NoiseMode.Off;
        if (ProfileGate.Holds(model, "anc"))
        {
            if (AppServices.Noise.Mode is not { } noise) return Waiting("anc");
            mode = noise;
        }
        if (!Number(model, "anc_level", out int level)) return null;
        if (!Number(model, "superhuman_hearing", out int shh)) return null;
        if (!Number(model, "shh_preset", out int shhPreset)) return null;
        if (!Number(model, "shh_level", out int shhLevel)) return null;
        if (!Number(model, "noise_gate", out int gate)) return null;
        if (!Number(model, "noise_gate_threshold", out int gateThreshold)) return null;
        if (!Number(model, "ai_noise_reduction", out int ai)) return null;
        if (!Number(model, "mic_monitoring", out int monitoring)) return null;
        if (!Number(model, "auto_shutoff", out int autoShutoff)) return null;
        if (!Number(model, "dial_function", out int dial)) return null;
        if (!Number(model, "mode_button_function", out int modeFunction)) return null;
        _waitingFor = null;

        // Both equaliser banks are read here, in the background, rather than
        // on the first switch: saving without them stores no preset, and
        // switching waits several seconds for them with nothing on screen.
        try { await EnsureBanks(); }
        catch (Exception ex)
        {
            AppLog.Write($"profiles: could not read the equalisers: {ex.Message}");
            return null;
        }

        var spatial = await Platform.Current.Spatial.Read();
        Rewatch(spatial.EndpointId);

        // Where the system has no spatial sound, a profile keeps whatever it
        // was saved with, so that is never what makes it read as edited.
        SpatialFormat format;
        if (!Platform.Current.Spatial.Supported) format = Active?.Settings.Spatial ?? SpatialFormat.Off;
        else if (spatial.Active is { } active) format = active;
        else return null;

        return ProfileEdits.Keeping(new ProfileSettings(mode, level, shh != 0, shhPreset, shhLevel, gate != 0, gateThreshold, ai != 0,
            monitoring, AppServices.Presets.State(Bank.Game)?.Baseline?.Name,
            AppServices.Presets.State(Bank.Mic)?.Baseline?.Name, format, autoShutoff,
            new ModeChoice(modeFunction, AppServices.Noise.Cycling), dial,
            ProfileGate.HoldsMix(model) && AppServices.Mix.Running ? AppServices.Mix.Mix : null,
            model is { HasParametricBands: true } && ParametricService.Offered && AppSettings.Current.ParametricOn && ParametricService.Active
                ? ParametricShape.Of(ParametricService.Shown) : null), Active?.Settings, model, AppServices.Noise.HeadsetCycles);
    }

    private static async Task<(BankState Game, BankState Mic)> EnsureBanks() => (
        AppServices.Presets.State(Bank.Game) ?? await AppServices.Presets.Load(Bank.Game),
        AppServices.Presets.State(Bank.Mic) ?? await AppServices.Presets.Load(Bank.Mic));

    /// <summary>Keeps the watch on whichever endpoint was just read, as the spatial sound tile does.</summary>
    private void Rewatch(string? endpointId)
    {
        if (endpointId == _watchedEndpoint) return;
        _spatialWatch?.Dispose();
        _watchedEndpoint = endpointId;
        _spatialWatch = endpointId is null
            ? null
            : Platform.Current.Spatial.Watch(endpointId, () => _ui.Post(() => _ = Refresh()));
    }

    /// <summary>Reads a setting a profile holds on this headset, or 0 for one it does not; see <see cref="ProfileGate.Holds"/>.</summary>
    /// <returns>False while a setting it holds has not been read yet.</returns>
    private bool Number(HeadsetModel? model, string name, out int value)
    {
        value = 0;
        if (!ProfileGate.Holds(model, name) || _headset.TryGetNumber(name, out value)) return true;
        Waiting(name);
        return false;
    }

    /// <summary>Notes in the log, once, the setting the current settings wait on, so a profile that is never ready says why.</summary>
    private ProfileSettings? Waiting(string name)
    {
        if (_waitingFor != name) AppLog.Write($"profiles: waiting for the headset's {name}");
        _waitingFor = name;
        return null;
    }

    /// <summary>
    /// Switches to a profile the person chose: every setting it holds, then
    /// whichever of its saved equaliser presets are still there.
    /// </summary>
    /// <returns>The names of any saved presets that could not be found, applied or not.</returns>
    public Task<IReadOnlyList<string>> Apply(Profile profile)
    {
        Chosen?.Invoke();
        return ApplyCore(profile);
    }

    /// <summary>Switches to a profile because its global keyboard shortcut was pressed.</summary>
    public async Task ApplyByHotkey(Profile profile)
    {
        if (_headset.Status.Link != Link.Connected)
        {
            AppLog.Write($"profiles: shortcut for {profile.Name} ignored while the headset is not connected");
            return;
        }

        try
        {
            var missing = await Apply(profile);
            AppLog.Write($"profiles: switched to {profile.Name} by keyboard shortcut");
            if (missing.Count > 0)
                AppLog.Write($"profiles: {profile.Name}'s saved presets are no longer on the headset: {string.Join(", ", missing)}");
        }
        catch (Exception ex)
        {
            AppLog.Write($"profiles: shortcut for {profile.Name} failed: {ex.Message}");
        }
    }

    /// <summary>Switches to a profile because an app started or closed.</summary>
    /// <returns>The names of any saved presets that could not be found, applied or not.</returns>
    public Task<IReadOnlyList<string>> ApplyAutomatically(Profile profile) => ApplyCore(profile);

    private async Task<IReadOnlyList<string>> ApplyCore(Profile profile)
    {
        if (_headset.Status.Link != Link.Connected)
            throw new HeadsetUnavailableException(Strings.Get("Profile_NeedsHeadset"));

        var s = profile.Settings;
        // Already-loaded state is reused rather than asked for again: a full
        // read costs about 1.2 seconds a bank, and switching or discarding a
        // profile should feel as immediate as choosing a preset does.
        var (game, mic) = await EnsureBanks();
        var missing = ProfileCheck.Missing(s, game.Presets.Select(p => p.Name).ToList(),
            mic.Presets.Select(p => p.Name).ToList());

        // A profile's parametric shape is what is heard, so its ten-band
        // preset is not chosen: that would change the gains the Parametric
        // mode follows from other apps. Without one, Parametric is left
        // before the preset is chosen, for the same reason.
        var model = _headset.Model;
        bool parametric = model is { HasParametricBands: true } && ParametricService.Offered;
        bool shapeHeard = parametric && s.GameShape is not null && AppSettings.Current.ParametricOn;
        if (parametric)
        {
            if (shapeHeard) AppServices.Parametric.Use(s.GameShape!);
            else if (s.GameShape is not null) missing = [.. missing, Strings.Get("Profile_ParametricOff")];
            else if (ParametricService.Active)
                AppServices.Parametric.UseBands(AppServices.Presets.LiveBands(Bank.Game) ?? new int[BandWrites.Bands]);
        }

        if (!shapeHeard && s.GamePreset is { } gp && game.Presets.FirstOrDefault(p => p.Name == gp) is { } gamePreset)
            await AppServices.Presets.Select(Bank.Game, gamePreset);
        if (s.MicPreset is { } mp && mic.Presets.FirstOrDefault(p => p.Name == mp) is { } micPreset)
            await AppServices.Presets.Select(Bank.Mic, micPreset);

        void Set(string name, int value)
        {
            if (ProfileGate.Holds(model, name)) _headset.Set(name, value);
        }

        if (ProfileGate.Holds(model, "anc")) AppServices.Noise.Choose(s.NoiseMode, s.NoiseLevel);
        Set("superhuman_hearing", s.SuperhumanHearing ? 1 : 0);
        Set("shh_preset", s.ShhPreset);
        Set("shh_level", s.ShhLevel);
        Set("noise_gate", s.NoiseGate ? 1 : 0);
        Set("noise_gate_threshold", s.NoiseGateThreshold);
        Set("ai_noise_reduction", s.AiNoiseReduction ? 1 : 0);
        Set("mic_monitoring", s.MicMonitoring);
        Set("auto_shutoff", s.AutoShutoff);
        Set("dial_function", s.DialFunction);
        Set("mode_button_function", s.ModeButton.Function);
        if (ProfileGate.Holds(model, "mode_button_function")) AppServices.Noise.SetCycling(s.ModeButton.Cycles);
        if (ProfileGate.HoldsMix(model) && s.Mix is { } mix) AppServices.Mix.Apply(mix, MixCause.Profile, profile.Name);
        await Platform.Current.Spatial.Apply(s.Spatial);

        AppSettings.Update(a => a.ActiveProfileId = profile.Id);
        await Refresh();
        return missing;
    }

    /// <summary>Puts the headset back to the active profile, undoing whatever changed since.</summary>
    public Task<IReadOnlyList<string>> Discard() =>
        Active is { } active ? ApplyCore(active) : Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>Saves the current settings as a new profile, and makes it the active one.</summary>
    /// <returns>Null on success, or what went wrong.</returns>
    public string? SaveNew(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return Strings.Get("Profile_GiveName");
        if (Current is not { } settings) return Strings.Get("Profile_NotRead");
        if (AppSettings.Current.Profiles.Any(p => Same(p.Name, name)))
            return Strings.Format("Profile_NameTaken", name);

        string id = Guid.NewGuid().ToString("N");
        AppSettings.Update(a =>
        {
            a.Profiles.Add(ToStored(new Profile(id, name, [], [], settings)));
            a.ActiveProfileId = id;
        });
        Chosen?.Invoke();
        Changed?.Invoke();
        return null;
    }

    /// <summary>Saves the current settings back over the active profile.</summary>
    public void SaveOverActive()
    {
        if (Active is not { } active || Current is not { } settings) return;
        AppSettings.Update(a =>
        {
            int index = a.Profiles.FindIndex(p => p.Id == active.Id);
            if (index >= 0) a.Profiles[index] = ToStored(active with { Settings = settings });
        });
        Changed?.Invoke();
    }

    /// <summary>Renames a saved profile.</summary>
    /// <returns>Null on success, or what went wrong.</returns>
    public string? Rename(string id, string name)
    {
        name = name.Trim();
        if (name.Length == 0) return Strings.Get("Profile_GiveName");
        if (AppSettings.Current.Profiles.Any(p => p.Id != id && Same(p.Name, name)))
            return Strings.Format("Profile_NameTaken", name);

        AppSettings.Update(a =>
        {
            var stored = a.Profiles.FirstOrDefault(p => p.Id == id);
            if (stored is not null) stored.Name = name;
        });
        Changed?.Invoke();
        return null;
    }

    /// <summary>Deletes a saved profile. Deleting the active one leaves none active, and deleting the default leaves none set.</summary>
    public void Delete(string id)
    {
        AppSettings.Update(a =>
        {
            a.Profiles.RemoveAll(p => p.Id == id);
            if (a.ActiveProfileId == id) a.ActiveProfileId = null;
            if (a.DefaultProfileId == id) a.DefaultProfileId = null;
        });
        Changed?.Invoke();
    }

    /// <summary>Sets or clears a profile's global keyboard shortcut.</summary>
    public void SetHotkey(string id, KeyChord? hotkey)
    {
        if (hotkey is { Sane: false }) return;
        AppSettings.Update(a =>
        {
            if (a.Profiles.FirstOrDefault(p => p.Id == id) is { } stored)
                stored.Hotkey = hotkey is { } h ? [(int)h.Modifiers, (int)h.Key] : null;
        });
        Changed?.Invoke();
    }

    /// <summary>Sets the profile for the desktop, or clears it with null.</summary>
    public void SetDefault(string? id)
    {
        if (id == DefaultId) return;
        AppSettings.Update(a => a.DefaultProfileId = id);
        Changed?.Invoke();
    }

    /// <summary>Assigns an app to a profile, taking it away from whichever profile had it.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="app">The app's process name.</param>
    /// <param name="display">What a person would call it, kept for when it is not running to say so.</param>
    public void Assign(string profileId, string app, string display)
    {
        AppSettings.Update(a => a.AppNames[app] = display);
        Persist(ProfileAssignment.Assign(All, profileId, app));
        Changed?.Invoke();
    }

    /// <summary>What a person would call an assigned app, or its process name if it was never seen running.</summary>
#pragma warning disable CA1822
    public string DisplayName(string app) => AppSettings.Current.AppNames.GetValueOrDefault(app, Programs.Readable(app));
#pragma warning restore CA1822

    /// <summary>Takes an app away from whichever profile it is assigned to.</summary>
    public void Unassign(string app)
    {
        Persist(ProfileAssignment.Unassign(All, app));
        Changed?.Invoke();
    }

    /// <summary>Sets whether an assigned app switches to its profile only while it is using a microphone, or while it is open.</summary>
    public void SwitchOnMicrophone(string app, bool onMicrophone)
    {
        Persist(ProfileAssignment.SwitchOnMicrophone(All, app, onMicrophone));
        Changed?.Invoke();
    }

    private static void Persist(IReadOnlyList<Profile> profiles) => AppSettings.Update(a =>
    {
        foreach (var profile in profiles)
            if (a.Profiles.FirstOrDefault(p => p.Id == profile.Id) is { } stored)
            {
                stored.AssignedApps = profile.AssignedApps.ToList();
                stored.MicrophoneApps = profile.MicrophoneApps.ToList();
            }
    });

    private static bool Same(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static Profile ToProfile(AppSettings.StoredProfile s) => new(s.Id, s.Name, s.AssignedApps, s.MicrophoneApps, new ProfileSettings(
        s.NoiseMode, s.NoiseLevel, s.SuperhumanHearing, s.ShhPreset, s.ShhLevel,
        s.NoiseGate, s.NoiseGateThreshold, s.AiNoiseReduction, s.MicMonitoring,
        s.GamePreset, s.MicPreset, s.Spatial, s.AutoShutoff,
        new ModeChoice(s.ModeButtonFunction, s.ModeButtonCycles), s.DialFunction, s.Mix,
        s.GameShape is { } shape ? new ParametricShape(shape) : null),
        s.Hotkey is { Length: 2 } h && new KeyChord((uint)h[0], (uint)h[1]) is { Sane: true } chord ? chord : null);

    private static AppSettings.StoredProfile ToStored(Profile profile) => new()
    {
        Id = profile.Id,
        Name = profile.Name,
        AssignedApps = profile.AssignedApps.ToList(),
        MicrophoneApps = profile.MicrophoneApps.ToList(),
        Hotkey = profile.Hotkey is { } h ? [(int)h.Modifiers, (int)h.Key] : null,
        NoiseMode = profile.Settings.NoiseMode,
        NoiseLevel = profile.Settings.NoiseLevel,
        SuperhumanHearing = profile.Settings.SuperhumanHearing,
        ShhPreset = profile.Settings.ShhPreset,
        ShhLevel = profile.Settings.ShhLevel,
        NoiseGate = profile.Settings.NoiseGate,
        NoiseGateThreshold = profile.Settings.NoiseGateThreshold,
        AiNoiseReduction = profile.Settings.AiNoiseReduction,
        MicMonitoring = profile.Settings.MicMonitoring,
        GamePreset = profile.Settings.GamePreset,
        MicPreset = profile.Settings.MicPreset,
        Spatial = profile.Settings.Spatial,
        AutoShutoff = profile.Settings.AutoShutoff,
        ModeButtonFunction = profile.Settings.ModeButton.Function,
        ModeButtonCycles = profile.Settings.ModeButton.Cycles,
        DialFunction = profile.Settings.DialFunction,
        Mix = profile.Settings.Mix,
        GameShape = profile.Settings.GameShape is { } shape ? [.. shape.Bands] : null,
    };
}
