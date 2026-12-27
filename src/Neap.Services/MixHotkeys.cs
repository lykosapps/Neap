using Neap.Core.Mix;

namespace Neap.Services;

/// <summary>
/// Global keyboard shortcuts that move the mix, whichever system takes the keys.
/// </summary>
/// <remarks>
/// <para>
/// What the keys are, which are on, what each does and what is said when one
/// is refused is the same on every system, so it is kept here once. A system
/// supplies only how to take a set of keys and how to let them go again.
/// </para>
/// <para>
/// A refused key says so. Another program holding a combination is the normal
/// failure, and it is invisible: the keys simply do nothing. Every key is
/// checked, and what failed is shown beside the key it failed for.
/// </para>
/// </remarks>
public abstract class MixHotkeys : IHotkeys
{
    /// <summary>How far one press moves the mix, on the same 0-100 scale.</summary>
    private const int Step = 10;

    private readonly MixService _mix;
    private readonly object _gate = new();
    private readonly Dictionary<MixKey, Shortcut> _keys = new();
    private readonly Dictionary<MixKey, string> _trouble = new();
    private bool _grabbed;
    private bool _paused;

    protected MixHotkeys(MixService mix)
    {
        _mix = mix;
        foreach (var (which, shortcut) in MixShortcuts.Defaults) _keys[which] = shortcut;
        foreach (var (which, shortcut) in AppSettings.Current.Shortcuts())
            if (shortcut.Sane) _keys[which] = shortcut;
        _mix.Changed += Sync;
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

    public virtual string? Limit => null;

    public void Enable(bool enabled)
    {
        if (enabled == Enabled) return;
        Enabled = enabled;
        if (!enabled) _paused = false;
        Sync(notifyAlways: true);
    }

    public void Pause(bool paused)
    {
        if (!Enabled || paused == _paused) return;
        _paused = paused;
        Sync(notifyAlways: false);
    }

    /// <summary>
    /// Rebind one of them. Takes the lot again rather than the one, which is
    /// simpler than asking a system to change a key it holds. A pause ends here.
    /// </summary>
    public void Rebind(MixKey which, Shortcut shortcut)
    {
        if (!shortcut.Sane) return;
        Release();
        _paused = false;
        lock (_gate) _keys[which] = shortcut;
        AppSettings.Update(s => s.SetShortcut(which, shortcut));
        Sync(notifyAlways: true);
    }

    public void ResetToDefaults()
    {
        Release();
        _paused = false;
        lock (_gate)
            foreach (var (which, shortcut) in MixShortcuts.Defaults) _keys[which] = shortcut;
        AppSettings.Update(s => s.ClearShortcuts());
        Sync(notifyAlways: true);
    }

    /// <summary>Takes these keys, and says which could not be taken and why. Calls <see cref="Pressed"/> for each press from then on.</summary>
    protected abstract IReadOnlyDictionary<MixKey, string> Start(IReadOnlyDictionary<MixKey, Shortcut> wanted);

    /// <summary>Lets the keys go.</summary>
    protected abstract void LetGo();

    /// <summary>One of the keys was pressed; may be called from any thread.</summary>
    protected void Pressed(MixKey which) => Platform.Post(() => Move(which));

    private void Sync() => Sync(notifyAlways: false);

    /// <summary>
    /// Holds the keys only while they are enabled, not paused for capture, and
    /// a chat app is chosen so the mix can actually move.
    /// </summary>
    private void Sync(bool notifyAlways)
    {
        bool want = Enabled && !_paused && _mix.Running;
        bool changed = notifyAlways;
        if (want && !_grabbed)
        {
            Dictionary<MixKey, Shortcut> wanted;
            lock (_gate) wanted = new Dictionary<MixKey, Shortcut>(_keys);

            var refused = Start(wanted);
            lock (_gate)
            {
                _trouble.Clear();
                foreach (var (which, why) in refused) _trouble[which] = why;
            }
            _grabbed = true;
            changed = true;
        }
        else if (!want && _grabbed)
        {
            Release();
            changed = true;
        }

        if (changed) Changed?.Invoke();
    }

    private void Release()
    {
        if (!_grabbed) return;
        _grabbed = false;
        LetGo();
        lock (_gate) _trouble.Clear();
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
        Enable(false);
    }
}
