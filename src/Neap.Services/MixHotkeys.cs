using Neap.Core.Mix;
using Neap.Core.Profiles;

namespace Neap.Services;

/// <summary>
/// Global keyboard shortcuts that move the mix and switch profiles, whichever
/// system takes the keys.
/// </summary>
/// <remarks>
/// <para>
/// What the keys are, which are on, what each does and what is said when one
/// is refused is the same on every system, so it is kept here once. A system
/// supplies only how to take a set of keys by integer id and how to let them
/// go again.
/// </para>
/// <para>
/// Mix shortcuts use ids 0 to 2 and are held only while enabled and a chat app
/// is chosen. Profile shortcuts use ids from 100 upward and are held whenever
/// a profile has one set, unless paused for capture or running in pretend mode.
/// </para>
/// </remarks>
public abstract class MixHotkeys : IHotkeys
{
    /// <summary>How far one press moves the mix, on the same 0-100 scale.</summary>
    private const int Step = 10;

    /// <summary>First integer id reserved for profile shortcuts; lower ids belong to <see cref="MixKey"/>.</summary>
    private const int ProfileIdBase = 100;

    private readonly MixService _mix;
    private readonly ProfileService _profiles;
    private readonly object _gate = new();
    private readonly Dictionary<MixKey, Shortcut> _keys = new();
    private readonly Dictionary<MixKey, string> _trouble = new();
    private readonly Dictionary<string, string> _profileTrouble = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _profileById = new();
    private Dictionary<int, Shortcut> _active = new();
    private bool _paused;

    protected MixHotkeys(MixService mix, ProfileService profiles)
    {
        _mix = mix;
        _profiles = profiles;
        foreach (var (which, shortcut) in MixShortcuts.Defaults) _keys[which] = shortcut;
        foreach (var (which, shortcut) in AppSettings.Current.Shortcuts())
            if (shortcut.Sane) _keys[which] = shortcut;
        _mix.Changed += Sync;
        _profiles.Changed += Sync;
    }

    /// <summary>A key was registered, refused, changed, or given up.</summary>
    public event Action? Changed;

    public bool Supported => true;

    public bool Enabled { get; private set; }

    public Shortcut Key(MixKey which)
    {
        lock (_gate) return _keys[which];
    }

    /// <summary>What the system said when it refused this one, or null.</summary>
    public string? Trouble(MixKey which)
    {
        lock (_gate) return _trouble.GetValueOrDefault(which);
    }

    /// <summary>What the system said when it refused this profile's shortcut, or null.</summary>
    public string? ProfileTrouble(string profileId)
    {
        lock (_gate) return _profileTrouble.GetValueOrDefault(profileId);
    }

    public string? UsedByProfile(Shortcut shortcut, string? ignoreProfileId = null) =>
        ProfileHotkeys.UsedBy(_profiles.All, ignoreProfileId ?? "", new KeyChord(shortcut.Modifiers, shortcut.Key))?.Name;

    public MixKey? UsedByMix(Shortcut shortcut, MixKey? ignoreMix = null)
    {
        foreach (var which in Enum.GetValues<MixKey>())
            if (which != ignoreMix && Key(which) == shortcut)
                return which;
        return null;
    }

    public virtual string? Limit => null;

    public void Enable(bool enabled)
    {
        if (enabled == Enabled) return;
        Enabled = enabled;
        Sync(notifyAlways: true);
    }

    public void Pause(bool paused)
    {
        if (paused == _paused) return;
        _paused = paused;
        Sync(notifyAlways: false);
    }

    public void Refresh() => Sync(notifyAlways: false);

    /// <summary>
    /// Rebind one of the mix shortcuts. Takes the lot again rather than the one,
    /// which is simpler than asking a system to change a key it holds. A pause ends here.
    /// </summary>
    public void Rebind(MixKey which, Shortcut shortcut)
    {
        if (!shortcut.Sane) return;
        _paused = false;
        lock (_gate) _keys[which] = shortcut;
        AppSettings.Update(s => s.SetShortcut(which, shortcut));
        Sync(notifyAlways: true);
    }

    public void ResetToDefaults()
    {
        _paused = false;
        lock (_gate)
            foreach (var (which, shortcut) in MixShortcuts.Defaults) _keys[which] = shortcut;
        AppSettings.Update(s => s.ClearShortcuts());
        Sync(notifyAlways: true);
    }

    /// <summary>Takes these keys, and says which could not be taken and why. Calls <see cref="Pressed"/> for each press from then on.</summary>
    protected abstract IReadOnlyDictionary<int, string> Start(IReadOnlyDictionary<int, Shortcut> wanted);

    /// <summary>Lets the keys go.</summary>
    protected abstract void LetGo();

    /// <summary>One of the keys was pressed; may be called from any thread.</summary>
    protected void Pressed(int id) => Platform.Post(() => Act(id));

    private void Sync() => Sync(notifyAlways: false);

    /// <summary>
    /// Reconciles the registered OS hotkeys with the current mix and profile
    /// shortcuts, doing nothing when the wanted set has not changed.
    /// </summary>
    private void Sync(bool notifyAlways)
    {
        var wanted = new Dictionary<int, Shortcut>();
        var profileById = new Dictionary<int, string>();

        if (!_paused && !Pretend.Active)
        {
            if (Enabled && _mix.Running)
            {
                lock (_gate)
                    foreach (var (which, shortcut) in _keys)
                        wanted[(int)which] = shortcut;
            }

            int nextId = ProfileIdBase;
            foreach (var profile in _profiles.All)
            {
                if (profile.Hotkey is not { Sane: true } chord) continue;
                var shortcut = new Shortcut(chord.Modifiers, chord.Key);
                // Skip duplicates defensively so one profile never steals another's id.
                if (wanted.ContainsValue(shortcut)) continue;
                int id = nextId++;
                wanted[id] = shortcut;
                profileById[id] = profile.Id;
            }
        }

        bool same = wanted.Count == _active.Count
            && wanted.All(pair => _active.TryGetValue(pair.Key, out var current) && current == pair.Value)
            && profileById.Count == _profileById.Count
            && profileById.All(pair => _profileById.TryGetValue(pair.Key, out var currentId) && currentId == pair.Value);

        if (same)
        {
            if (notifyAlways) Changed?.Invoke();
            return;
        }

        if (_active.Count > 0) LetGo();

        var refused = wanted.Count > 0 ? Start(wanted) : new Dictionary<int, string>();
        lock (_gate)
        {
            _active = wanted;
            _profileById.Clear();
            foreach (var (id, profileId) in profileById) _profileById[id] = profileId;

            _trouble.Clear();
            _profileTrouble.Clear();
            foreach (var (id, why) in refused)
            {
                if (id < ProfileIdBase && Enum.IsDefined((MixKey)id)) _trouble[(MixKey)id] = why;
                else if (profileById.TryGetValue(id, out string? profileId)) _profileTrouble[profileId] = why;
            }
        }

        Changed?.Invoke();
    }

    private void Act(int id)
    {
        if (id < ProfileIdBase)
        {
            var which = (MixKey)id;
            if (Enum.IsDefined(which)) Move(which);
            return;
        }

        string? profileId;
        lock (_gate) _profileById.TryGetValue(id, out profileId);
        if (profileId is null) return;
        if (_profiles.All.FirstOrDefault(p => p.Id == profileId) is { } profile)
            _ = _profiles.ApplyByHotkey(profile);
    }

    /// <summary>
    /// Move the mix one step. It goes through <see cref="MixService.Apply"/>,
    /// so a press lands in the centre detent, cue included.
    /// </summary>
    private void Move(MixKey which)
    {
        if (!_mix.Running) return;
        int now = _mix.Mix;
        _mix.Apply(which switch
        {
            MixKey.TowardGame => now - Step,
            MixKey.TowardChat => now + Step,
            _ => 50,
        }, MixCause.Keys);
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Lets the keys go; a system with more to let go of adds to it.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing) return;
        _mix.Changed -= Sync;
        _profiles.Changed -= Sync;
        _paused = true;
        if (_active.Count > 0)
        {
            LetGo();
            lock (_gate)
            {
                _active.Clear();
                _profileById.Clear();
                _trouble.Clear();
                _profileTrouble.Clear();
            }
        }
    }
}
