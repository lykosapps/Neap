using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Neap.Core.Connection;
using Neap.Core.Presets;

namespace Neap.Desktop.Controls;

/// <summary>
/// One equaliser bank: its presets in a list, and beside it an editable
/// response curve.
/// </summary>
/// <remarks>
/// <para>
/// The bands are a curve you drag (<see cref="EqualiserCurve"/>), not ten
/// separate sliders, so the shape of the response and which way is up from
/// 0 dB read at a glance.
/// </para>
/// <para>
/// Every band also has its own numeric field (<see cref="DecibelBox"/>), stepped
/// by the arrow keys, for exact values and for use without a mouse.
/// </para>
/// <para>
/// Where the curve differs from the stored preset, the preset is drawn behind
/// it and each moved band gets a ring; clicking the ring reverts that band
/// alone.
/// </para>
/// <para>
/// The panel marks a curve as edited itself. The headset clears its
/// selected-preset value as soon as a band changes, so without this an edited
/// curve is indistinguishable from the preset it came from.
/// </para>
/// <para>
/// The presets are always on screen, beside the curve or above it when the
/// window is narrow, with the chosen one marked and, once changed, tagged
/// Edited. How many slots are free is said under them: there are five, and
/// how many are left matters when deciding whether to save over one.
/// Deleting confirms in place: the preset's row becomes Delete and Cancel,
/// with no dialog.
/// </para>
/// <para>
/// Undo and Redo step through the edits made to the curve since the page
/// was opened: each drag, typed value, preset
/// chosen or discarded is one step, and a burst of slider or key edits is
/// one. They go back through the same writes an edit uses. The steps are
/// forgotten on choosing the other bank, saving, deleting, starting a new
/// preset or changing how the curve is shaped, since the curve they would
/// put back no longer exists.
/// </para>
/// <para>
/// Compare plays the headset flat for as long as it is held, or until it
/// is pressed again; see <see cref="CompareHold"/>. The curve is put back on release, and
/// whenever the button, the page, the window or the app is left.
/// </para>
/// </remarks>
public partial class EqualiserPanel : UserControl
{
    public static readonly StyledProperty<Bank> BankProperty =
        AvaloniaProperty.Register<EqualiserPanel, Bank>(nameof(Bank), Core.Presets.Bank.Game);

    /// <summary>The room kept at the end of a custom preset's row for its delete button.</summary>
    private const double DeleteWidth = 32;

    /// <summary>The narrowest a band's column can be and still show a value such as "+4.5" whole.</summary>
    private const double NarrowestBand = 56;

    /// <summary>The narrowest width at which the presets and the editor sit side by side.</summary>
    private const double BesideFrom = 720;

    /// <summary>The shortest and tallest the curve is drawn, whatever the window.</summary>
    private const double CurveLeast = 280, CurveMost = 580;

    private readonly List<BandCell> _cells = new();
    private ScrollViewer? _scroller;

    /// <summary>How many panels have been made, for each one's own group of mode buttons.</summary>
    private static int _panels;

    private BankState? _state;
    private string? _confirmingDelete;
    private bool _folded;
    private bool _beside = true;
    private bool _painting;
    private readonly EditHistory _history = new();
    private EqualiserSnapshot? _current;
    private EqualiserSnapshot? _dragFrom;
    private Window? _window;
    private bool _comparing;
    private bool _restoring;

    private sealed record BandCell(DecibelBox Field, MenuItem Revert);

    /// <summary>A preset's row: the preset, its button and the tag that says it has been edited.</summary>
    private sealed record Row(Preset Preset, Button Chip, Border Pill);

    private enum Wait { None, Reading, Unreadable }

    public EqualiserPanel()
    {
        InitializeComponent();
        // A group of its own: both panels are on the page at once, and buttons
        // sharing a group name are one choice, so the hidden panel's buttons
        // would clear this panel's.
        string group = $"EqualiserMode{++_panels}";
        ModeBands.GroupName = group;
        ModeParametric.GroupName = group;
        OverwriteButton.Content = Strings.Get("Equaliser_OverwriteAny");
        SaveButton.Content = Strings.Get("Equaliser_SaveAsNew");
        AutomationProperties.SetName(Presets, Strings.Get(Bank == Bank.Game ? "Equaliser_GamePresets" : "Equaliser_MicPresets"));

        DiscardButton.Click += async (_, _) =>
        {
            var before = _current;
            await AppServices.Presets.Discard(Bank);
            Paint();
            Record(before);
        };
        NewButton.Click += (_, _) =>
        {
            _confirmingDelete = null;
            AppServices.Presets.StartNew(Bank);
            ClearHistory();
        };
        UndoButton.Click += async (_, _) => await Go(undo: true);
        RedoButton.Click += async (_, _) => await Go(undo: false);
        CompareHold.Wire(CompareButton, () => _comparing, StartCompare, StopCompare);
        SaveButton.Click += async (_, _) => await SaveAsNew();

        // Overwriting deletes the preset before saving over it, so it asks
        // first, in place, with the safe answer focused.
        OverwriteButton.Flyout!.Opened += (_, _) => OverwriteNo.Focus();
        OverwriteNo.Click += (_, _) => OverwriteButton.Flyout?.Hide();
        OverwriteYes.Click += async (_, _) =>
        {
            OverwriteButton.Flyout?.Hide();
            await Overwrite();
        };

        // Once here, not on each load: a section can load the panel twice,
        // and every band step would then be set twice.
        // A drag is one step, however many bands it writes on the way.
        Response.BandChanged += (index, tenths) =>
        {
            AppServices.Presets.SetBand(Bank, index, tenths);
            Paint();
        };
        Response.DragStarted += () => _dragFrom = _current;
        Response.DragEnded += EndDrag;
        Response.BandNudged += (index, tenths) =>
            Edit(() => AppServices.Presets.SetBand(Bank, index, tenths), $"band{index}");
        Response.BandReverted += index => Edit(() => AppServices.Presets.RevertBand(Bank, index));
        Bands.SizeChanged += (_, _) => FoldBands();
        Layout.SizeChanged += (_, _) => Arrange();
        EditorCard.SizeChanged += (_, _) => FitCurve();

        // Each button is acted on as ticked, not through the group, which
        // changes only after painting and would send the mode just shown
        // back again.
        ModeBands.IsCheckedChanged += (_, _) =>
        {
            if (_painting || ModeBands.IsChecked != true) return;
            if (ParametricService.Active) AppServices.Parametric.Leave(AppServices.Presets.LiveBands(Bank) ?? new int[BandWrites.Bands]);
            _parametricWanted = false;
            ClearHistory();
            Paint();
        };
        ModeParametric.IsCheckedChanged += async (_, _) =>
        {
            if (_painting || ModeParametric.IsChecked != true) return;
            _parametricWanted = true;
            ParametricSaid.Text = string.Empty;
            ClearHistory();
            if (AppSettings.Current.ParametricOn) EnterParametric();
            else
            {
                Paint();
                await TurnParametricOn(askedFromMode: true);
            }
        };
        ParametricTurnOn.Click += async (_, _) => await TurnParametricOn(askedFromMode: false);
        Parametric.TurnOffAsked += async () => await TurnParametricOff();
        ParametricTools.Content = Parametric.Tools;
        TakenOverNotice.ActionInvoked += (_, _) => ModeParametric.IsChecked = true;
    }

    /// <summary>Which of the headset's equalisers this panel shapes.</summary>
    public Bank Bank
    {
        get => GetValue(BankProperty);
        set => SetValue(BankProperty, value);
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        AppServices.Headset.Changed += Paint;
        AppServices.Parametric.Reset += Paint;
        AppServices.Parametric.ShapeChanged += Paint;
        AppServices.Parametric.TakenOver += OnTakenOver;
        ShowWaiting(Wait.Reading);
        BuildBands();
        await Reload();

        // A headset that turns up late still gets its presets read, once,
        // unless the page was left while they were being read.
        if (_state is null && this.InWindow())
            AppServices.Headset.StatusChanged += OnStatusChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroller = this.FindAncestorOfType<ScrollViewer>();
        if (_scroller is not null) _scroller.SizeChanged += OnScrollerSized;
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window is not null) _window.Deactivated += OnWindowDeactivated;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_scroller is not null) _scroller.SizeChanged -= OnScrollerSized;
        _scroller = null;
        if (_window is not null) _window.Deactivated -= OnWindowDeactivated;
        _window = null;
        StopCompare();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => StopCompare();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && !IsVisible) StopCompare();
    }

    private void OnScrollerSized(object? sender, SizeChangedEventArgs e) => FitCurve();

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        AppServices.Headset.Changed -= Paint;
        AppServices.Parametric.Reset -= Paint;
        AppServices.Parametric.ShapeChanged -= Paint;
        AppServices.Parametric.TakenOver -= OnTakenOver;
        AppServices.Headset.StatusChanged -= OnStatusChanged;
        StopCompare();
    }

    /// <remarks>
    /// A read that fails, as one can just after the headset reconnects, is
    /// tried again at the next status, since the page then says to try again.
    /// </remarks>
    private async void OnStatusChanged(HeadsetStatus status)
    {
        if (status.Link != Link.Connected) return;
        AppServices.Headset.StatusChanged -= OnStatusChanged;
        await Reload();
        if (_state is null && this.InWindow()) AppServices.Headset.StatusChanged += OnStatusChanged;
    }

    private async Task Reload()
    {
        try { _state = await AppServices.Presets.Load(Bank); }
        catch (Exception ex)
        {
            // The headset is not answering. The status strip already says why;
            // what matters here is not showing a curve we cannot vouch for.
            AppLog.Write($"could not read the {Bank} equaliser's presets: {ex.Message}");
            ShowWaiting(Wait.Unreadable);
            return;
        }
        BuildSlots();
        ClearHistory();
    }

    /// <summary>Shows the bank as the preset service holds it, which a save or a delete has just read back.</summary>
    /// <remarks>Reading the bank again would take as long as the save or delete did, for the same answer.</remarks>
    private void ShowStored()
    {
        _state = AppServices.Presets.State(Bank);
        BuildSlots();
        ClearHistory();
    }

    private void ShowWaiting(Wait wait)
    {
        bool waiting = wait != Wait.None;
        Waiting.IsVisible = waiting;
        WaitingRing.IsVisible = wait == Wait.Reading;
        WaitingText.Text = wait switch
        {
            Wait.Reading => Strings.Get("Equaliser_Reading"),
            Wait.Unreadable => Strings.Get("Equaliser_Unreadable"),
            _ => "",
        };
        Layout.IsVisible = !waiting;
        // Hidden only while waiting, never blinked on a repaint: hiding the
        // parametric panel stops its test tone.
        if (waiting) Parametric.IsVisible = false;
        Mode.IsVisible = !waiting && ParametricOffered;
    }

    /// <summary>
    /// Grows the curve, in either mode, so the editor card reaches the page's
    /// bottom margin: as tall as the window allows, between the least and the
    /// most that read well.
    /// </summary>
    /// <remarks>
    /// The card's other contents are measured as its height less the curve's,
    /// so the answer is the same however often it is worked out.
    /// </remarks>
    private void FitCurve()
    {
        if (_scroller is null || EditorCard.Bounds.Height <= 0) return;
        if (EditorCard.TranslatePoint(default, _scroller) is not { } at) return;

        double now = Response.Height;
        double around = EditorCard.Bounds.Height - now;
        double top = at.Y + _scroller.Offset.Y;
        double height = Math.Clamp(_scroller.Viewport.Height - Space.XL - top - around, CurveLeast, CurveMost);
        if (Math.Abs(height - now) < 0.5) return;

        Response.Height = height;
    }

    /// <summary>Puts the presets beside the editor when there is room for both, and above it when there is not.</summary>
    private void Arrange()
    {
        bool beside = Layout.Bounds.Width >= BesideFrom;
        if (beside == _beside) return;
        _beside = beside;

        Layout.ColumnDefinitions = beside ? new ColumnDefinitions("200,*") : new ColumnDefinitions("*");
        PlaceEditor();
    }

    /// <summary>Puts the editor beside or below the presets, or across the whole width when the presets are hidden.</summary>
    private void PlaceEditor()
    {
        bool alone = !PresetsCard.IsVisible;
        Grid.SetColumn(EditorCard, _beside && !alone ? 1 : 0);
        Grid.SetColumnSpan(EditorCard, _beside && alone ? 2 : 1);
        Grid.SetRow(EditorCard, _beside || alone ? 0 : 1);
        Layout.RowSpacing = _beside || alone ? 0 : Space.S;
    }

    // -- the bands ---------------------------------------------------------

    private void BuildBands()
    {
        var spec = PresetStore.Spec(Bank);
        var labels = spec.Hertz.Select(hertz => FrequencyText.Of(hertz)).ToList();

        Response.Minimum = PresetService.BandFloor;
        Response.Maximum = PresetService.BandCeiling;
        Response.Frequencies = labels;

        Bands.ColumnDefinitions.Clear();
        Bands.RowDefinitions.Clear();
        Bands.Children.Clear();
        _cells.Clear();
        _folded = false;

        for (int i = 0; i < labels.Count; i++)
        {
            // Star columns, so the readouts stay under their own points
            // until the card is too narrow for them; see FoldBands.
            Bands.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            int index = i;

            var field = new DecibelBox
            {
                Minimum = PresetService.BandFloor / 10.0,
                Maximum = PresetService.BandCeiling / 10.0,
                Margin = new Thickness(Space.Hairline, 0),
            };
            // Without a name, a screen reader announces ten identical controls.
            AutomationProperties.SetName(field, labels[i]);
            field.Changed += decibels =>
                Edit(() => AppServices.Presets.SetBand(Bank, index, (int)Math.Round(decibels * 10)), $"band{index}");

            // The keyboard and screen-reader equivalent of the ring on the
            // curve: the field's own menu puts the band back.
            var revert = new MenuItem { Icon = new PathIcon { Data = (Avalonia.Media.Geometry)Application.Current!.FindResource("IconUndo")! } };
            revert.Click += (_, _) => Edit(() => AppServices.Presets.RevertBand(Bank, index));
            field.Menu = new ContextMenu { Items = { revert } };

            var hz = new TextBlock
            {
                Text = labels[i],
                HorizontalAlignment = HorizontalAlignment.Center,
                Classes = { "caption", "secondary" },
            };

            var column = new StackPanel { Spacing = Space.XS, Children = { field, hz } };
            Grid.SetColumn(column, i);
            Bands.Children.Add(column);
            _cells.Add(new BandCell(field, revert));
        }
        FoldBands();
    }

    /// <summary>
    /// Puts the values on one row under their points, or on two rows of five
    /// when the card is too narrow for ten readable values.
    /// </summary>
    /// <remarks>Decided on the card's width only, so the height the fold adds never undoes it.</remarks>
    private void FoldBands()
    {
        int count = Bands.Children.Count;
        double width = Bands.Bounds.Width;
        if (count == 0 || width <= 0) return;
        bool fold = width < count * NarrowestBand;
        if (fold == _folded) return;
        _folded = fold;

        int columns = fold ? (count + 1) / 2 : count;
        Bands.ColumnDefinitions.Clear();
        for (int c = 0; c < columns; c++)
            Bands.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        Bands.RowDefinitions.Clear();
        for (int r = 0; r < (fold ? 2 : 1); r++)
            Bands.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < count; i++)
        {
            Grid.SetColumn(Bands.Children[i], i % columns);
            Grid.SetRow(Bands.Children[i], i / columns);
        }
    }

    // -- painting ----------------------------------------------------------

    private void Paint()
    {
        // The curve on screen is the person's while the headset plays flat.
        if (_state is null || _comparing) return;

        // The presets can be listed before the headset reports its bands: a
        // USB Transmitter plugged in with the headset off answers the preset
        // slots and nothing else. A blank plot over ten empty fields would
        // read as a broken equaliser rather than an absent headset.
        var live = AppServices.Presets.LiveBands(Bank);
        ShowWaiting(live is null ? Wait.Unreadable : Wait.None);
        if (live is null) return;

        for (int i = 0; i < _cells.Count && i < live.Length; i++)
        {
            var cell = _cells[i];
            cell.Field.Show(live[i] / 10.0);

            // Said as well as drawn: a band moved from its preset says so,
            // and its menu offers the way back.
            int? stored = AppServices.Presets.StoredBand(Bank, i);
            bool moved = stored is int s && s != live[i];
            string was = moved ? Db.Text(stored!.Value) : "";
            cell.Revert.IsEnabled = moved;
            cell.Revert.Header = moved
                ? Strings.Format("Equaliser_PutBack", was)
                : Strings.Get("Equaliser_NotChanged");
            AutomationProperties.SetHelpText(cell.Field, moved ? Strings.Format("Equaliser_ChangedFrom", was) : "");
        }

        // The curve is given the preset behind it as well, so it can
        // draw where each band was before it was moved.
        Response.Show(live, _state.Baseline?.Bands.ToArray());

        bool parametric = ParametricOffered && (ParametricService.Active || _parametricWanted);
        bool on = AppSettings.Current.ParametricOn;
        _painting = true;
        ModeBands.IsChecked = !parametric;
        ModeParametric.IsChecked = parametric;
        _painting = false;
        Curve.IsVisible = !parametric;
        Parametric.IsVisible = parametric && on;
        ParametricTools.IsVisible = parametric && on;
        TakenOverNotice.IsOpen = !parametric && ParametricOffered && AppSettings.Current.ParametricTakenOver;
        ParametricOff.IsVisible = parametric && !on;
        if (parametric && !on) PaintParametricOff();
        PresetsCard.IsVisible = !parametric;
        Actions.IsVisible = !parametric;
        PlaceEditor();

        bool edited = AppServices.Presets.IsEdited(Bank);
        Draft.IsVisible = _state.Baseline is null;
        PresetName.Text = AppServices.Presets.CurrentName(Bank);
        DraftPill.IsVisible = edited;

        var can = EqualiserActions.For(edited, _state.Baseline);
        DiscardButton.IsVisible = can.Discard;
        SaveButton.IsEnabled = can.Save;
        SaveButton.Content = Strings.Get(can.Duplicate ? "Equaliser_Duplicate" : "Equaliser_SaveAsNew");
        SaveButton.Classes.Set("accent", can.SaveLeads);
        OverwriteButton.IsVisible = can.OfferOverwrite;
        OverwriteButton.IsEnabled = can.Overwrite;
        // Named for the preset it replaces whenever there is one of yours
        // behind the curve, so it says what it would do before it can.
        OverwriteButton.Content = _state.Baseline is { Custom: true } over
            ? Strings.Format("Equaliser_Overwrite", over.Name)
            : Strings.Get("Equaliser_OverwriteAny");
        if (_state.Baseline is { Custom: true } replacing)
            OverwriteQuestion.Text = Strings.Format("Equaliser_OverwriteQuestion", replacing.Name);

        PaintSlotStates(edited);
        _current = AppServices.Presets.Snapshot(Bank);
        PaintHistory();
    }

    /// <summary>Says why Parametric is off; the button beside it turns it on.</summary>
    private void PaintParametricOff() =>
        ParametricOffText.Text = Strings.Get(Core.Presets.ParametricOff.Say(AppSettings.Current.ParametricReset) == ParametricOffSaying.ResetBySwarm
            ? "Equaliser_ParametricResetBySwarm"
            : "Parametric_IsOff");

    // -- undo and redo -----------------------------------------------------

    /// <summary>Makes a change to the curve, then repaints and records it as a step.</summary>
    /// <param name="change">The change, made through the preset service.</param>
    /// <param name="burst">Names edits that should join one step when made close together.</param>
    private void Edit(Action change, string? burst = null)
    {
        if (_comparing) return;
        var before = _current;
        change();
        Paint();
        Record(before, burst);
    }

    private void Record(EqualiserSnapshot? before, string? burst = null)
    {
        if (before is not null && _current is not null)
            _history.Record(before, _current, DateTime.UtcNow, burst);
        PaintHistory();
    }

    private void EndDrag()
    {
        if (_dragFrom is { } from) Record(from);
        _dragFrom = null;
    }

    /// <summary>Forgets the steps, for a curve they no longer fit, and repaints.</summary>
    public void ClearHistory()
    {
        _history.Clear();
        Paint();
        PaintHistory();
    }

    private void PaintHistory()
    {
        UndoButton.IsEnabled = _history.CanUndo && !_comparing;
        RedoButton.IsEnabled = _history.CanRedo && !_comparing;
    }

    private async Task Go(bool undo)
    {
        if (_restoring || _comparing) return;
        if ((undo ? _history.Undo() : _history.Redo()) is not { } target) return;

        _restoring = true;
        try { await AppServices.Presets.Restore(Bank, target); }
        finally { _restoring = false; }
        Paint();
    }

    /// <summary>Undoes on Ctrl+Z and redoes on Ctrl+Y or Ctrl+Shift+Z, anywhere on the page but in a text box, which has its own.</summary>
    public void HandleKey(KeyEventArgs e)
    {
        if (e.Handled || !IsVisible || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return;

        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool? undo = e.Key switch
        {
            Key.Z when !shift => true,
            Key.Z or Key.Y => false,
            _ => null,
        };
        if (undo is not bool wanted) return;
        e.Handled = true;
        _ = Go(wanted);
    }

    // -- compare -----------------------------------------------------------

    private async void StartCompare()
    {
        if (_comparing || _state is null) return;
        _comparing = true;
        CompareTrouble.IsVisible = false;
        ShowFlat(true);
        PaintHistory();

        if (await AppServices.Presets.BeginCompare(Bank) || !_comparing) return;
        // Nothing is playing flat, so nothing says it is; letting go still puts the curve back.
        ShowFlat(false);
        CompareTrouble.Text = Strings.Get("Equaliser_CompareFlatFailed");
        CompareTrouble.IsVisible = true;
    }

    /// <summary>Puts the curve back, and says so on screen if the headset would not take it. Safe to call whenever.</summary>
    private async void StopCompare()
    {
        bool was = _comparing;
        _comparing = false;
        ShowFlat(false);

        bool restored = await AppServices.Presets.EndCompare(Bank);
        if (!restored)
        {
            CompareTrouble.Text = Strings.Get("Equaliser_CompareRestoreFailed");
            CompareTrouble.IsVisible = true;
        }
        else if (was) CompareTrouble.IsVisible = false;
        if (was || !restored) Paint();
        PaintHistory();
    }

    /// <summary>Dims the curve and says the headset is playing flat, or puts it back.</summary>
    private void ShowFlat(bool flat)
    {
        Response.Opacity = flat ? 0.35 : 1;
        Response.IsHitTestVisible = !flat;
        FlatCaption.IsVisible = flat;
    }

}
