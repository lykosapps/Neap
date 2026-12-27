using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Neap.Core.Firmware;
using Neap.Desktop.Controls;

namespace Neap.Desktop.Views;

/// <summary>
/// Firmware edits for the connected headset and its transmitter: separate cards
/// for each device with their own Apply and Remove edits buttons, plus the
/// backups each write leaves.
/// </summary>
public partial class FirmwarePage : UserControl
{
    private readonly Dictionary<EditTarget, HashSet<FirmwareEdit>?> _wanted = new()
    {
        [EditTarget.Headset] = null,
        [EditTarget.Transmitter] = null,
    };

    private readonly Dictionary<FirmwareEdit, string> _wantedChoices = [];

    private string? _drawn;
    private readonly Dictionary<EditTarget, string?> _rowsFor = new()
    {
        [EditTarget.Headset] = null,
        [EditTarget.Transmitter] = null,
    };

    private readonly Dictionary<EditTarget, List<Action>> _paintRows = new()
    {
        [EditTarget.Headset] = [],
        [EditTarget.Transmitter] = [],
    };

    private bool _painting;
    private readonly Dictionary<string, string> _backupHolds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _readingBackups = new(StringComparer.OrdinalIgnoreCase);

    public FirmwarePage()
    {
        InitializeComponent();
        HeadsetApplyButton.Click += async (_, _) => await AskToApply(EditTarget.Headset, WantedFor(EditTarget.Headset).ToHashSet(), toFactory: false);
        HeadsetFactoryButton.Click += async (_, _) => await AskToApply(EditTarget.Headset, [], toFactory: true);
        HeadsetCheckAgainButton.Click += async (_, _) => await CheckAgain();
        AutomationProperties.SetName(HeadsetApplyButton, Strings.Get("Firmware_ApplyHeadsetName"));
        AutomationProperties.SetName(HeadsetFactoryButton, Strings.Get("Firmware_RemoveHeadsetName"));

        TransmitterApplyButton.Click += async (_, _) => await AskToApply(EditTarget.Transmitter, WantedFor(EditTarget.Transmitter).ToHashSet(), toFactory: false);
        TransmitterFactoryButton.Click += async (_, _) => await AskToApply(EditTarget.Transmitter, [], toFactory: true);
        TransmitterCheckAgainButton.Click += async (_, _) => await CheckAgain();
        AutomationProperties.SetName(TransmitterApplyButton, Strings.Get("Firmware_ApplyTransmitterName"));
        AutomationProperties.SetName(TransmitterFactoryButton, Strings.Get("Firmware_RemoveTransmitterName"));

        RestoreFileButton.Click += async (_, _) => await RestoreFromFile();
        ShowFolderButton.Click += (_, _) => Platform.Current.Reveal(FirmwareEditService.Backups[0].File);
        FlashEdits.IsVisible = FirmwareEdit.Released || Pretend.Active;
        Intro.IsVisible = FirmwareEdit.Released || Pretend.Active;
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        AppServices.Firmware.Changed += Paint;
        AppServices.Headset.Changed += Paint;
        AppServices.Headset.StatusChanged += OnStatus;
        Paint();
        await AppServices.Firmware.ReadFlash();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        AppServices.Firmware.Changed -= Paint;
        AppServices.Headset.Changed -= Paint;
        AppServices.Headset.StatusChanged -= OnStatus;
    }

    private async void OnStatus(Core.Connection.HeadsetStatus status)
    {
        bool connected = status.Link == Core.Connection.Link.Connected;
        bool justConnected = connected && !_connected;
        _connected = connected;
        Paint();
        if (justConnected && !AppServices.Firmware.Busy) await AppServices.Firmware.ReadFlash();
    }

    private async Task CheckAgain()
    {
        _checking = true;
        Paint();
        try
        {
            await AppServices.Firmware.ReadFlash();
        }
        finally
        {
            _checking = false;
            Paint();
        }
    }

    private bool _checking;
    private bool _connected = AppServices.Headset.Status.Link == Core.Connection.Link.Connected;

    private IReadOnlySet<FirmwareEdit> WantedFor(EditTarget target) =>
        _wanted[target] ?? AppServices.Firmware.KnownInstalledFor(target);

    private string? WantedChoiceFor(FirmwareEdit edit)
    {
        if (_wantedChoices.TryGetValue(edit, out string? chosen)) return chosen;
        return AppServices.Firmware.ChoiceOf(edit)?.Id;
    }

    private IReadOnlyDictionary<FirmwareEdit, string> ChoicesMapFor(EditTarget target)
    {
        var map = new Dictionary<FirmwareEdit, string>();
        foreach (var edit in AppServices.Firmware.EditsFor(target).Where(e => e.Choices is not null))
            if (WantedChoiceFor(edit) is { } id)
                map[edit] = id;
        return map;
    }

    private void Paint()
    {
        var firmware = AppServices.Firmware;
        var allEdits = firmware.Edits;
        var backups = FirmwareBackup.NewestOfEach(FirmwareEditService.Backups);
        string shown = string.Join("|",
            firmware.CanWrite, firmware.Busy, firmware.Build, firmware.Readiness, _connected, _checking,
            string.Join(",", allEdits.Select(firmware.StatusOf)),
            string.Join(",", allEdits.Select(edit => firmware.ChoiceOf(edit)?.Id ?? "")),
            string.Join(",", WantedFor(EditTarget.Headset).Select(edit => edit.Id).Order()),
            string.Join(",", WantedFor(EditTarget.Transmitter).Select(edit => edit.Id).Order()),
            string.Join(",", _wantedChoices.OrderBy(pair => pair.Key.Id).Select(pair => $"{pair.Key.Id}={pair.Value}")),
            _wanted[EditTarget.Headset] is not null, _wanted[EditTarget.Transmitter] is not null,
            string.Join(",", allEdits.Select(edit => edit.Id)),
            string.Join(",", backups.Select(backup => $"{backup.File}={CachedHolds(backup)}")));
        if (shown == _drawn) return;
        _drawn = shown;

        CannotWrite.IsOpen = !firmware.CanWrite;
        NoEdits.IsVisible = allEdits.Count == 0;
        bool free = firmware.CanWrite && !firmware.Busy;

        PaintDeviceCard(EditTarget.Headset, HeadsetSection, HeadsetEditList, HeadsetPlanText, HeadsetBlockersText,
            HeadsetApplyButton, HeadsetFactoryButton, HeadsetCheckAgainButton, free);
        PaintDeviceCard(EditTarget.Transmitter, TransmitterSection, TransmitterEditList, TransmitterPlanText, TransmitterBlockersText,
            TransmitterApplyButton, TransmitterFactoryButton, TransmitterCheckAgainButton, free);

        LoadBackupHolds(backups);
        Refill(BackupList, () =>
        {
            foreach (var backup in backups) BackupList.Children.Add(BackupRow(backup, free));
        });
        BackupList.IsVisible = backups.Count > 0;
        NoBackups.IsVisible = backups.Count == 0;
        RestoreFileButton.IsEnabled = free;
        ShowFolderButton.IsVisible = backups.Count > 0;
    }

    private void PaintDeviceCard(EditTarget target, StackPanel section, StackPanel editList, TextBlock planText, TextBlock blockersText,
        Button applyButton, Button factoryButton, Button checkAgainButton, bool free)
    {
        var firmware = AppServices.Firmware;
        var edits = firmware.EditsFor(target);
        section.IsVisible = edits.Count > 0;
        if (edits.Count == 0) return;

        string rowsFor = string.Join(",", edits.Select(edit => edit.Id));
        if (rowsFor != _rowsFor[target])
        {
            _rowsFor[target] = rowsFor;
            _paintRows[target].Clear();
            Refill(editList, () =>
            {
                foreach (var edit in edits) editList.Children.Add(edit.Choices is not null ? ChoiceRow(edit, target) : TickRow(edit, target));
            });
        }

        _painting = true;
        foreach (var paintRow in _paintRows[target]) paintRow();
        _painting = false;

        var wanted = WantedFor(target);
        var choices = ChoicesMapFor(target);
        var plan = firmware.Plan(target, wanted, choices);
        var blockers = FirmwareEdit.Blockers(plan.Changing, firmware.Readiness);
        bool chosen = firmware.InstalledFor(target) is not null || _wanted[target] is not null;

        planText.Text = chosen ? PlanWords(target, plan) : Strings.Get("Firmware_PlanUnknown");
        planText.IsVisible = !firmware.Busy;
        blockersText.Text = blockers.Count == 0
            ? ""
            : blockers.Select(BlockerWords).Aggregate((before, next) => Strings.Format("Firmware_BlockersJoin", before, next));
        blockersText.IsVisible = !firmware.Busy && chosen && !plan.Nothing && blockers.Count > 0;

        applyButton.IsEnabled = free && chosen && !plan.Nothing && blockers.Count == 0;
        var factory = firmware.Plan(target, new HashSet<FirmwareEdit>());
        factoryButton.IsEnabled = free && !factory.Nothing
            && FirmwareEdit.Blockers(factory.Changing, firmware.Readiness).Count == 0;

        bool reachable = target == EditTarget.Headset ? _connected : firmware.Readiness.TransmitterConnected;
        checkAgainButton.IsVisible = FirmwareEdit.OffersCheckAgain(edits.Select(firmware.StatusOf), reachable);
        checkAgainButton.IsEnabled = free && !_checking;
    }

    private void Refill(Panel list, Action fill)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        int row = focused is null
            ? -1
            : list.Children.ToList().FindIndex(child => ReferenceEquals(child, focused) || focused.GetVisualAncestors().Contains(child));
        list.Children.Clear();
        fill();
        if (row < 0 || row >= list.Children.Count) return;
        list.Children[row].GetVisualDescendants().Prepend(list.Children[row])
            .OfType<InputElement>()
            .FirstOrDefault(element => element.Focusable && element.IsEffectivelyEnabled)
            ?.Focus(NavigationMethod.Tab);
    }

    private Control TickRow(FirmwareEdit edit, EditTarget target)
    {
        var tick = new CheckBox { Content = EditName(edit) };
        AutomationProperties.SetName(tick, Strings.Format("Firmware_EditAccessibleName", DeviceName(target), EditName(edit)));
        tick.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            var wanted = WantedFor(target).ToHashSet();
            if (tick.IsChecked == true) wanted.Add(edit);
            else wanted.Remove(edit);
            _wanted[target] = wanted;
            Paint();
        };

        var (state, dot, word) = StateChip();
        var about = new TextBlock { Classes = { "caption", "secondary" }, TextWrapping = TextWrapping.Wrap };

        _paintRows[target].Add(() =>
        {
            var firmware = AppServices.Firmware;
            var status = firmware.StatusOf(edit);
            tick.IsChecked = WantedFor(target).Contains(edit);
            tick.IsEnabled = firmware.CanWrite && !firmware.Busy && status != EditStatus.DoesNotFit;
            dot.Classes.Replace(["statusdot", StateTone(status)]);
            word.Text = StateWords(status);
            AutomationProperties.SetName(state, Strings.Format("Firmware_EditState", EditName(edit), word.Text));
            about.Text = status is EditStatus.Installed or EditStatus.NotInstalled ? "" : StatusWords(status, firmware.Build, edit, target, _connected);
            about.IsVisible = about.Text.Length > 0;
            AutomationProperties.SetHelpText(tick, Strings.Format("Firmware_TickHelp", Description(edit), word.Text, about.Text));
        });

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Space.M };
        header.Children.Add(tick);
        Grid.SetColumn(state, 1);
        header.Children.Add(state);

        var details = new StackPanel { Classes = { "checkdetail" } };
        details.Children.Add(new TextBlock { Text = Description(edit), Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap });
        details.Children.Add(about);
        return new StackPanel { Spacing = Space.XS, Children = { header, details } };
    }

    /// <summary>A multi-choice edit row: same CheckBox as every other edit, with the option ComboBox revealed underneath once ticked.</summary>
    private Control ChoiceRow(FirmwareEdit edit, EditTarget target)
    {
        var choices = edit.Choices!;
        var tick = new CheckBox { Content = EditName(edit) };
        AutomationProperties.SetName(tick, Strings.Format("Firmware_EditAccessibleName", DeviceName(target), EditName(edit)));

        var picker = new ComboBox
        {
            ItemsSource = choices.Select(c => ChoiceLabel(edit, c.Id)).ToList(),
            MinWidth = 170,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, Space.XS, 0, 0),
        };
        AutomationProperties.SetName(picker, Strings.Format("Firmware_EditAccessibleName", DeviceName(target), EditName(edit)));

        tick.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            var wanted = WantedFor(target).ToHashSet();
            if (tick.IsChecked == true)
            {
                wanted.Add(edit);
                if (!_wantedChoices.ContainsKey(edit))
                    _wantedChoices[edit] = AppServices.Firmware.ChoiceOf(edit)?.Id ?? choices[0].Id;
            }
            else
            {
                wanted.Remove(edit);
                _wantedChoices.Remove(edit);
            }
            _wanted[target] = wanted;
            Paint();
        };

        picker.SelectionChanged += (_, _) =>
        {
            if (_painting || picker.SelectedIndex < 0 || picker.SelectedIndex >= choices.Count) return;
            var wanted = WantedFor(target).ToHashSet();
            wanted.Add(edit);
            _wantedChoices[edit] = choices[picker.SelectedIndex].Id;
            _wanted[target] = wanted;
            Paint();
        };

        var (state, dot, word) = StateChip();
        var about = new TextBlock { Classes = { "caption", "secondary" }, TextWrapping = TextWrapping.Wrap };

        _paintRows[target].Add(() =>
        {
            var firmware = AppServices.Firmware;
            var status = firmware.StatusOf(edit);
            bool ticked = WantedFor(target).Contains(edit);
            bool enabled = firmware.CanWrite && !firmware.Busy && status != EditStatus.DoesNotFit;
            tick.IsChecked = ticked;
            tick.IsEnabled = enabled;
            string selected = WantedChoiceFor(edit) ?? choices[0].Id;
            int idx = choices.ToList().FindIndex(c => c.Id == selected);
            picker.SelectedIndex = idx >= 0 ? idx : 0;
            picker.IsVisible = ticked;
            picker.IsEnabled = enabled;
            dot.Classes.Replace(["statusdot", StateTone(status)]);
            word.Text = StateWords(status);
            AutomationProperties.SetName(state, Strings.Format("Firmware_EditState", EditName(edit), word.Text));
            about.Text = status is EditStatus.Installed or EditStatus.NotInstalled ? "" : StatusWords(status, firmware.Build, edit, target, _connected);
            about.IsVisible = about.Text.Length > 0;
            AutomationProperties.SetHelpText(tick, Strings.Format("Firmware_TickHelp", Description(edit), word.Text, about.Text));
        });

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Space.M };
        header.Children.Add(tick);
        Grid.SetColumn(state, 1);
        header.Children.Add(state);

        var details = new StackPanel { Classes = { "checkdetail" } };
        details.Children.Add(new TextBlock { Text = Description(edit), Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap });
        details.Children.Add(picker);
        details.Children.Add(about);
        return new StackPanel { Spacing = Space.XS, Children = { header, details } };
    }

    private static (Border State, Ellipse Dot, TextBlock Word) StateChip()
    {
        var dot = new Ellipse { VerticalAlignment = VerticalAlignment.Center };
        var word = new TextBlock();
        var state = new Border
        {
            Classes = { "chip" },
            Child = new StackPanel { Classes = { "gaprow" }, Children = { dot, word } },
        };
        AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
        return (state, dot, word);
    }

    internal static string StateTone(EditStatus status) => status switch
    {
        EditStatus.Installed => "good",
        EditStatus.NotInstalled => "neutral",
        EditStatus.Altered => "critical",
        _ => "caution",
    };

    internal static string StateWords(EditStatus status) => status switch
    {
        EditStatus.Installed => Strings.Get("Firmware_Installed"),
        EditStatus.NotInstalled => Strings.Get("Firmware_NotInstalled"),
        EditStatus.Altered => Strings.Get("Firmware_StateAltered"),
        EditStatus.DoesNotFit => Strings.Get("Firmware_StateDoesNotFit"),
        _ => Strings.Get("Firmware_StateUnknown"),
    };

    private async Task AskToApply(EditTarget target, HashSet<FirmwareEdit> wanted, bool toFactory)
    {
        if (await SwarmInTheWay()) return;
        var choices = toFactory ? new Dictionary<FirmwareEdit, string>() : ChoicesMapFor(target);
        var plan = AppServices.Firmware.Plan(target, wanted, choices);
        var body = new StackPanel { MaxWidth = 440, Spacing = Space.S };
        foreach (string line in ChangeSummary(plan, wanted, choices))
            body.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = PlanWords(target, plan), Classes = { "bodystrong" }, TextWrapping = TextWrapping.Wrap });
        string warningKey = target == EditTarget.Transmitter ? "Firmware_ApplyWarningTransmitter" : "Firmware_ApplyWarning";
        body.Children.Add(new TextBlock { Text = Strings.Get(warningKey), TextWrapping = TextWrapping.Wrap });

        bool go = await new NeapDialog
        {
            Heading = Strings.Get(toFactory ? "Firmware_RestoreStockTitle" : "Firmware_ApplyTitle"),
            Body = body,
            PrimaryButtonText = Strings.Get(toFactory ? "Firmware_RestoreStock" : "Firmware_Apply"),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        }.ShowAsync(this);
        if (!go) return;

        var outcome = await Running(
            toFactory ? "Firmware_RunRestoringStock" : "Firmware_RunApplying",
            toFactory ? "Firmware_RunRestoredStock" : "Firmware_RunApplied",
            toFactory ? "Firmware_RunEndedStock" : "Firmware_RunEndedApply",
            (report, cancel) => AppServices.Firmware.Apply(target, wanted, choices, report, cancel));
        if (outcome.Result is ApplyResult.Done || toFactory)
        {
            _wanted[target] = null;
            foreach (var edit in AppServices.Firmware.EditsFor(target)) _wantedChoices.Remove(edit);
        }
        else
        {
            _wanted[target] = wanted.ToHashSet();
        }
        Paint();
    }

    private static List<string> ChangeSummary(EditPlan plan, HashSet<FirmwareEdit> wanted, IReadOnlyDictionary<FirmwareEdit, string> choices)
    {
        string DescribeOn(FirmwareEdit edit) =>
            edit.Choices is not null && choices.TryGetValue(edit, out string? id)
                ? Strings.Format("Firmware_EditWithChoice", EditName(edit), ChoiceLabel(edit, id))
                : EditName(edit);

        var lines = new List<string>();
        var on = plan.Changing.Where(wanted.Contains).Select(DescribeOn).ToList();
        var off = plan.Changing.Where(edit => !wanted.Contains(edit)).Select(EditName).ToList();
        if (on.Count > 0)
            lines.Add(Strings.Format(plan.UpToSectors ? "Firmware_ConfirmKeepOn" : "Firmware_ConfirmOn", Strings.List(on)));
        if (off.Count > 0)
            lines.Add(Strings.Format(plan.UpToSectors ? "Firmware_ConfirmRemoveIfOn" : "Firmware_ConfirmOff", Strings.List(off)));
        return lines;
    }

    private async Task AskToRestore(FirmwareBackup backup)
    {
        if (await SwarmInTheWay() || !await Fits(backup)) return;
        string warningKey = FirmwareEdit.TargetOf(backup.Sector) == EditTarget.Transmitter
            ? "Firmware_RestoreWarningTransmitter"
            : "Firmware_RestoreWarning";
        bool go = await new NeapDialog
        {
            Heading = Strings.Get("Firmware_RestoreTitle"),
            Body = new TextBlock { Text = Strings.Get(warningKey), TextWrapping = TextWrapping.Wrap, MaxWidth = 440 },
            PrimaryButtonText = Strings.Get("Firmware_Restore"),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        }.ShowAsync(this);
        if (!go) return;

        var target = FirmwareEdit.TargetOf(backup.Sector);
        await Running("Firmware_RunRestoring", "Firmware_RunRestored", "Firmware_RunEndedRestore",
            (report, cancel) => AppServices.Firmware.Restore(backup, report, cancel));
        _wanted[target] = null;
        foreach (var edit in AppServices.Firmware.EditsFor(target)) _wantedChoices.Remove(edit);
        Paint();
    }

    private async Task RestoreFromFile()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = Strings.Get("Firmware_PickBackupTitle"),
            SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(FirmwareEditService.BackupFolder),
            FileTypeFilter = [new FilePickerFileType(Strings.Get("Firmware_BackupFileType")) { Patterns = ["*.bin"] }, FilePickerFileTypes.All],
        });
        if (picked.Count == 0) return;
        if (picked[0].TryGetLocalPath() is { } path && FirmwareBackup.Of(path) is { } backup) await AskToRestore(backup);
        else await Refuse(BackupFit.NotABackup, null);
    }

    private async Task<bool> Fits(FirmwareBackup backup)
    {
        var fit = AppServices.Firmware.Fit(backup, Read(backup.File));
        if (fit == BackupFit.Fits) return true;
        await Refuse(fit, backup);
        return false;
    }

    private static byte[] Read(string file)
    {
        try
        {
            return new FileInfo(file).Length == FirmwareEdit.SectorSize ? File.ReadAllBytes(file) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"firmware edits: could not read {System.IO.Path.GetFileName(file)}: {ex.Message}");
            return [];
        }
    }

    private async Task Refuse(BackupFit fit, FirmwareBackup? backup)
    {
        AppLog.Write($"firmware edits: not restoring {(backup is null ? "a file" : System.IO.Path.GetFileName(backup.File))}: {fit}");
        await new NeapDialog
        {
            Heading = Strings.Get("Firmware_CantRestoreTitle"),
            Body = new TextBlock { Text = FitWords(fit, backup), TextWrapping = TextWrapping.Wrap, MaxWidth = 440 },
            CloseButtonText = Strings.Get("Dialog_OK"),
        }.ShowAsync(this);
    }

    private static string FitWords(BackupFit fit, FirmwareBackup? backup) => fit switch
    {
        BackupFit.NoHeadset => Strings.Get("Firmware_BlockedNotConnected"),
        BackupFit.OtherFirmware => Strings.Format("Firmware_BackupOtherFirmware", backup?.FirmwareBuild, AppServices.Firmware.Build),
        BackupFit.Unknown => Strings.Get("Firmware_BackupUnknown"),
        BackupFit.LeavesHalfOn => Strings.Get("Firmware_BackupLeavesHalfOn"),
        _ => Strings.Get("Firmware_NotABackup"),
    };

    private async Task<bool> SwarmInTheWay()
    {
        if (!AppServices.Firmware.SwarmRunning()) return false;
        AppLog.Write("firmware edits: not started, as Swarm II is running");
        await new NeapDialog
        {
            Heading = Strings.Get("Firmware_BlockedSwarm"),
            Body = new TextBlock { Text = Strings.Get("Firmware_SwarmRunning"), TextWrapping = TextWrapping.Wrap, MaxWidth = 440 },
            CloseButtonText = Strings.Get("Dialog_OK"),
        }.ShowAsync(this);
        return true;
    }

    private async Task<ApplyOutcome> Running(string doingKey, string doneKey, string endedKey,
        Func<Action<ApplyProgress>, CancellationToken, Task<ApplyOutcome>> run)
    {
        var takeover = (TopLevel.GetTopLevel(this) as MainWindow)?.TakeoverLayer
            ?? throw new InvalidOperationException("the Firmware page runs a write only from the main window");
        using var stopping = new CancellationTokenSource();
        var shown = new FirmwareRun();
        shown.Stopping += stopping.Cancel;
        var closed = takeover.Hold(Strings.Get(doingKey), shown);
        var outcome = await run(shown.Report, stopping.Token);
        takeover.Heading = Strings.Get(outcome.Result == ApplyResult.Done ? doneKey : endedKey);
        shown.Finish(outcome);
        takeover.CanClose = true;
        await closed;
        return outcome;
    }

    private Border BackupRow(FirmwareBackup backup, bool free)
    {
        string what = BackupWords(backup);
        string holds = CachedHolds(backup);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = what, TextWrapping = TextWrapping.Wrap });
        if (holds.Length > 0)
        {
            words.Children.Add(new TextBlock { Text = holds, Classes = { "caption", "secondary" }, TextWrapping = TextWrapping.Wrap });
            what = Strings.Format("Firmware_BackupSpoken", what, holds);
        }
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Space.M };
        grid.Children.Add(words);
        var restore = new Button { Content = Strings.Get("Firmware_Restore"), IsEnabled = free };
        AutomationProperties.SetName(restore, Strings.Format("Firmware_RestoreName", what));
        restore.Click += async (_, _) => await AskToRestore(backup);
        Grid.SetColumn(restore, 1);
        grid.Children.Add(restore);
        return new Border { Classes = { "insetrow" }, Child = grid };
    }

    private static string BackupWords(FirmwareBackup backup)
    {
        string saved = backup.Taken.ToString("g", CultureInfo.CurrentCulture);
        if (EditOf(backup) is not { } edit)
            return Strings.Format("Firmware_BackupLineOther", backup.Sector.ToString("X8", CultureInfo.InvariantCulture), saved);
        string device = DeviceName(edit.Target);
        if (edit.Sectors.Count == 1) return Strings.Format("Firmware_BackupLine", device, EditName(edit), saved);
        int part = edit.Sectors.ToList().IndexOf(backup.Sector) + 1;
        return Strings.Format("Firmware_BackupLinePart", device, EditName(edit), part, edit.Sectors.Count, saved);
    }

    private string CachedHolds(FirmwareBackup backup) =>
        EditOf(backup) is { } edit && _backupHolds.TryGetValue(BackupKey(backup, edit), out string? holds) ? holds : "";

    private static string BackupKey(FirmwareBackup backup, FirmwareEdit edit) => $"{backup.File}|{edit.Id}";

    private void LoadBackupHolds(IReadOnlyList<FirmwareBackup> backups)
    {
        var missing = new List<(string Key, FirmwareBackup Backup, FirmwareEdit Edit)>();
        foreach (var backup in backups)
        {
            if (EditOf(backup) is not { } edit) continue;
            string key = BackupKey(backup, edit);
            if (_backupHolds.ContainsKey(key) || !_readingBackups.Add(key)) continue;
            missing.Add((key, backup, edit));
        }

        if (missing.Count == 0) return;
        _ = Task.Run(() =>
        {
            var found = new List<(string Key, string Words)>(missing.Count);
            foreach (var (key, backup, edit) in missing)
                found.Add((key, HoldsWords(backup, edit)));
            Dispatcher.UIThread.Post(() =>
            {
                foreach (var (key, words) in found)
                {
                    _backupHolds[key] = words;
                    _readingBackups.Remove(key);
                }

                if (this.InWindow()) Paint();
            });
        });
    }

    private static string HoldsWords(FirmwareBackup backup, FirmwareEdit edit)
    {
        byte[] bytes = Read(backup.File);
        if (bytes.Length == 0) return "";
        return edit.HeldIn(backup.Sector, bytes) switch
        {
            true => Strings.Get("Firmware_BackupHoldsEdit"),
            false => Strings.Get("Firmware_BackupHoldsFactory"),
            null => Strings.Get("Firmware_BackupHoldsOther"),
        };
    }

    private static FirmwareEdit? EditOf(FirmwareBackup backup) => AppServices.Firmware.Edits.FirstOrDefault(edit =>
        edit.FirmwareBuild == backup.FirmwareBuild && edit.Sectors.Contains(backup.Sector));

    private static string PlanWords(EditTarget target, EditPlan plan)
    {
        if (plan.Nothing) return Strings.Get("Firmware_PlanNothing");
        if (target == EditTarget.Transmitter)
            return Strings.Format(plan.UpToSectors ? "Firmware_PlanUpToTransmitter" : "Firmware_PlanWritesTransmitter", plan.Sessions);
        return Strings.Format(plan.UpToSectors ? "Firmware_PlanUpTo" : "Firmware_PlanWrites", plan.Sessions);
    }

    private static string DeviceName(EditTarget target) => Strings.Get(target == EditTarget.Transmitter
        ? "Firmware_TransmitterHeading.Text"
        : "Firmware_HeadsetHeading.Text");

    private static string EditName(FirmwareEdit edit) => edit.Id switch
    {
        "noise_cycle" => Strings.Get("Firmware_NoiseCycle"),
        "light_off_disconnected" => Strings.Get("Firmware_LightOff"),
        "transmitter_light_off_disconnected" => Strings.Get("Firmware_TransmitterLightOff"),
        "transmitter_mute_light" => Strings.Get("Firmware_TransmitterMuteLight"),
        _ => edit.Id,
    };

    private static string Description(FirmwareEdit edit) => edit.Id switch
    {
        "noise_cycle" => Strings.Get("Firmware_NoiseCycleDescription"),
        "light_off_disconnected" => Strings.Get("Firmware_LightOffDescription"),
        "transmitter_light_off_disconnected" => Strings.Get("Firmware_TransmitterLightOffDescription"),
        "transmitter_mute_light" => Strings.Get("Firmware_TransmitterMuteLightDescription"),
        _ => "",
    };

    private static string ChoiceLabel(FirmwareEdit edit, string choiceId) => (edit.Id, choiceId) switch
    {
        ("transmitter_mute_light", "steady_red") => Strings.Get("Firmware_MuteLightSteadyRed"),
        ("transmitter_mute_light", "steady_orange") => Strings.Get("Firmware_MuteLightSteadyOrange"),
        ("transmitter_mute_light", "off") => Strings.Get("Firmware_MuteLightOff"),
        _ => choiceId,
    };

    private static string StatusWords(EditStatus status, string? build, FirmwareEdit edit, EditTarget target, bool connected) => status switch
    {
        EditStatus.DoesNotFit => Strings.Format("Firmware_DoesNotFit", build, edit.FirmwareBuild),
        EditStatus.Altered => Strings.Get("Firmware_Altered"),
        _ => Strings.Get(target == EditTarget.Transmitter
            ? (AppServices.Firmware.Readiness.TransmitterConnected ? "Firmware_UnknownTransmitter" : "Firmware_BlockedNotConnected")
            : (connected ? "Firmware_Unknown" : "Firmware_BlockedNotConnected")),
    };

    private static string BlockerWords(EditBlocker blocker) => blocker switch
    {
        EditBlocker.NotConnected => Strings.Get("Firmware_BlockedNotConnected"),
        EditBlocker.DoesNotFit => Strings.Get("Firmware_BlockedDoesNotFit"),
        EditBlocker.LowBattery => Strings.Format("Firmware_BlockedBattery", FirmwareEdit.MinimumBattery),
        EditBlocker.BatteryUnknown => Strings.Get("Firmware_BlockedBatteryUnknown"),
        _ => Strings.Get("Firmware_BlockedSwarm"),
    };
}
