using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Neap.Core;
using Neap.Core.Connection;
using Neap.Core.Updates;
using Neap.Desktop.Controls;

namespace Neap.Desktop.Views;

public partial class SettingsPage : UserControl
{
    /// <summary>The guide for someone with a headset Neap does not support yet.</summary>
    private const string MappingGuide = "https://github.com/lykosapps/Neap/blob/main/docs/MAPPING.md";

    /// <summary>How wide Neap's card has to be for its buttons to sit beside its name rather than under it.</summary>
    private const double CardBesideWidth = 680;

    /// <summary>Preferred width of the threshold slider, matching SettingRow.</summary>
    private const int ThresholdSliderWidth = 220;

    private readonly DispatcherTimer _ticking = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _painting;
    private int _fallbackGeneration;
    private double _stackedGap;
    private bool _beside;

    /// <summary>The three icon styles for the notification area as a segmented control.</summary>
    private Border BuildTrayIconChoices(TrayIconStyle current)
    {
        var segments = new StackPanel();
        AutomationProperties.SetName(segments, TrayIconCard.Header ?? "");
        NeapControls.AsGroup(segments);
        foreach (var (style, word) in new[]
        {
            (TrayIconStyle.Mark, "Settings_TrayIconMark"),
            (TrayIconStyle.Icon, "Settings_TrayIconBattery"),
            (TrayIconStyle.Percentage, "Settings_TrayIconPercentage"),
        })
        {
            var button = NeapControls.Segment(Strings.Get(word), "tray_icon");
            button.IsChecked = style == current;
            button.IsCheckedChanged += (_, _) =>
            {
                if (_painting || button.IsChecked != true) return;
                string name = TrayBattery.NameOf(style);
                AppSettings.Update(s => s.TrayIcon = name);
                UpdateTrayThresholdVisibility();
                AppLog.Write($"notification area icon: {name}");
                (TopLevel.GetTopLevel(this) as MainWindow)?.TrayIconSettingChanged();
            };
            segments.Children.Add(button);
        }
        return NeapControls.Pill(segments);
    }

    /// <summary>The battery threshold slider and its percentage readout.</summary>
    private SliderLine BuildTrayThresholdSlider(int current)
    {
        var slider = NeapControls.Slider();
        slider.Minimum = TrayBattery.MinimumThreshold;
        slider.Maximum = TrayBattery.MaximumThreshold;
        slider.TickFrequency = TrayBattery.ThresholdStep;
        slider.SmallChange = TrayBattery.ThresholdStep;
        slider.LargeChange = TrayBattery.ThresholdStep * 2;
        slider.IsSnapToTickEnabled = true;
        slider.Value = current;
        AutomationProperties.SetName(slider, TrayBatteryThresholdCard.Header ?? "");

        var readout = new TextBlock
        {
            Text = Strings.Format("Level_Percent", current),
            Classes = { "secondary" },
            MinWidth = 52,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            FontFeatures = FontFeatureCollection.Parse("tnum"),
        };

        slider.ValueChanged += (_, args) =>
        {
            int level = TrayBattery.ClampThreshold((int)Math.Round(args.NewValue));
            readout.Text = Strings.Format("Level_Percent", level);
            if (_painting || AppSettings.Current.TrayBatteryThreshold == level) return;
            AppSettings.Update(s => s.TrayBatteryThreshold = level);
            AppLog.Write($"notification area icon: show battery at or below {level}%");
            (TopLevel.GetTopLevel(this) as MainWindow)?.TrayIconSettingChanged();
        };

        return new SliderLine { Preferred = ThresholdSliderWidth, Flexible = slider, Children = { slider, readout } };
    }

    private void UpdateTrayThresholdVisibility()
    {
        bool batteryShown = TrayAvailability.Exists && TrayBattery.Parse(AppSettings.Current.TrayIcon) != TrayIconStyle.Mark;
        TrayBatteryLowCard.IsVisible = batteryShown;
        TrayBatteryThresholdCard.IsVisible = batteryShown && AppSettings.Current.TrayBatteryOnlyBelow;
    }

    private void UpdateAutoAudioVisibility()
    {
        bool on = AppSettings.Current.AutoSwitchAudio;
        AutoAudioFallbackCard.IsVisible = on;
        AutoAudioCallsCard.IsVisible = on && OperatingSystem.IsWindows();
        AutoAudioMicCard.IsVisible = on;
    }

    private async void RefreshFallbackOutputs()
    {
        int generation = ++_fallbackGeneration;
        var outputs = await Task.Run(() => AudioRoute.Devices(output: true));
        if (generation != _fallbackGeneration || !this.InWindow()) return;

        var settings = AppSettings.Current;
        var choices = AudioAutoSwitch.FallbackChoices(
            outputs,
            settings.AutoSwitchFallbackId,
            settings.AutoSwitchFallbackName,
            Strings.Get("Settings_AutoAudioPrevious"),
            name => Strings.Format("Settings_AutoAudioUnavailable", name));

        _painting = true;
        try
        {
            AutoAudioFallback.Items.Clear();
            ComboBoxItem? selected = null;
            foreach (var choice in choices)
            {
                var item = new ComboBoxItem { Content = choice.Label, Tag = choice };
                AutoAudioFallback.Items.Add(item);
                if (string.Equals(choice.Id, settings.AutoSwitchFallbackId ?? "", StringComparison.OrdinalIgnoreCase))
                    selected = item;
            }
            AutoAudioFallback.SelectedItem = selected ?? AutoAudioFallback.Items.OfType<ComboBoxItem>().FirstOrDefault();
        }
        finally
        {
            _painting = false;
        }
    }

    /// <summary>A box for each control the mini panel can show, ticked for those it does.</summary>
    private static StackPanel MiniTileChoices()
    {
        var chosen = Core.MiniTiles.Chosen(AppSettings.Current.MiniTiles, AppServices.Profiles.All.Count > 0).ToHashSet();
        var boxes = new StackPanel();
        foreach (var (tile, word) in new[]
        {
            (Core.MiniTile.Profile, "Mini_Profile"),
            (Core.MiniTile.Microphone, "Quick_Microphone.Text"),
            (Core.MiniTile.NoiseCancellation, "Mini_Noise"),
            (Core.MiniTile.SpatialSound, "Quick_Spatial.Text"),
            (Core.MiniTile.SuperhumanHearing, "Quick_Shh.Text"),
            (Core.MiniTile.EqualiserPreset, "Quick_Preset.Text"),
        })
        {
            var box = new CheckBox { Content = Strings.Get(word), IsChecked = chosen.Contains(tile) };
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) chosen.Add(tile);
                else chosen.Remove(tile);
                var saved = Core.MiniTiles.ToSave(chosen);
                AppSettings.Update(s => s.MiniTiles = [.. saved]);
                AppLog.Write($"mini panel: shows {(saved.Count == 0 ? "only the mix" : string.Join(", ", saved))}");
            };
            boxes.Children.Add(box);
        }
        return boxes;
    }

    public SettingsPage()
    {
        InitializeComponent();

        // Updating, like starting with the system, is left out where there is
        // nothing to do it with: no release for this system yet, or no sign-in entry.
        bool updating = UpdateService.Supported;
        UpdateActions.IsVisible = updating;
        CheckForUpdatesCard.IsVisible = updating;
        StartCard.IsVisible = Startup.Supported;
        if (!TrayAvailability.Exists) StartCard.Description = Strings.Get("Settings_StartMinimised");

        MiniCard.IsVisible = TrayAvailability.Exists;
        MiniTilesCard.Below = MiniTileChoices();
        MiniTilesCard.IsVisible = TrayAvailability.Exists && AppSettings.Current.MiniPanel;

        var trayStyle = TrayBattery.Parse(AppSettings.Current.TrayIcon);
        int trayThreshold = TrayBattery.ClampThreshold(AppSettings.Current.TrayBatteryThreshold);
        TrayIconCard.IsVisible = TrayAvailability.Exists;

        _painting = true;
        TrayIconCard.Content = BuildTrayIconChoices(trayStyle);
        TrayBatteryThresholdCard.Content = BuildTrayThresholdSlider(trayThreshold);
        TrayBatteryOnlyBelowSwitch.IsChecked = AppSettings.Current.TrayBatteryOnlyBelow;
        AutoAudioSwitch.IsChecked = AppSettings.Current.AutoSwitchAudio;
        AutoAudioCallsSwitch.IsChecked = AppSettings.Current.AutoSwitchCalls;
        AutoAudioMicSwitch.IsChecked = AppSettings.Current.AutoSwitchMicrophone;
        MiniPanelSwitch.IsChecked = AppSettings.Current.MiniPanel;
        FirmwareSwitch.IsChecked = AppSettings.Current.ShowFirmwareEdits;
        StartWhenSignedIn.IsChecked = Startup.Enabled;
        CheckForUpdates.IsChecked = AppServices.Updates.Automatic;
        _painting = false;
        UpdateTrayThresholdVisibility();
        UpdateAutoAudioVisibility();

        // The sign-in entry belongs to the real copy of the app.
        StartWhenSignedIn.IsEnabled = !Pretend.Active;
        if (Pretend.Active) StartCard.Description = Strings.Get("Settings_StartPractice");

        StartWhenSignedIn.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            if (Startup.Set(StartWhenSignedIn.IsChecked == true)) return;
            // The change failed: put the switch back rather than leave it claiming something untrue.
            _painting = true;
            StartWhenSignedIn.IsChecked = Startup.Enabled;
            _painting = false;
        };

        MiniPanelSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            bool on = MiniPanelSwitch.IsChecked == true;
            AppSettings.Update(s => s.MiniPanel = on);
            MiniTilesCard.IsVisible = on;
            AppLog.Write(on ? "mini panel: on, a click on the icon opens it" : "mini panel: off, a click on the icon opens the window");
            (TopLevel.GetTopLevel(this) as MainWindow)?.MiniPanelSettingChanged();
        };

        TrayBatteryOnlyBelowSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            bool on = TrayBatteryOnlyBelowSwitch.IsChecked == true;
            AppSettings.Update(s => s.TrayBatteryOnlyBelow = on);
            UpdateTrayThresholdVisibility();
            AppLog.Write(on
                ? $"notification area icon: only at or below {TrayBattery.ClampThreshold(AppSettings.Current.TrayBatteryThreshold)}%"
                : "notification area icon: shown at any charge");
            (TopLevel.GetTopLevel(this) as MainWindow)?.TrayIconSettingChanged();
        };

        AutoAudioSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            bool on = AutoAudioSwitch.IsChecked == true;
            AppSettings.Update(s => s.AutoSwitchAudio = on);
            UpdateAutoAudioVisibility();
            AppLog.Write(on ? "audio switch: automatic switching is on" : "audio switch: automatic switching is off");
            if (on) RefreshFallbackOutputs();
        };

        AutoAudioCallsSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            bool on = AutoAudioCallsSwitch.IsChecked == true;
            AppSettings.Update(s => s.AutoSwitchCalls = on);
            AppLog.Write(on ? "audio switch: calls output follows the headset" : "audio switch: calls output stays where it is");
        };

        AutoAudioMicSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            bool on = AutoAudioMicSwitch.IsChecked == true;
            AppSettings.Update(s => s.AutoSwitchMicrophone = on);
            AppLog.Write(on ? "audio switch: microphone follows the headset" : "audio switch: microphone stays where it is");
        };

        AutoAudioFallback.SelectionChanged += (_, _) =>
        {
            if (_painting || AutoAudioFallback.SelectedItem is not ComboBoxItem { Tag: FallbackChoice chosen }) return;
            AppSettings.Update(s =>
            {
                s.AutoSwitchFallbackId = chosen.Id.Length > 0 ? chosen.Id : null;
                s.AutoSwitchFallbackName = chosen.Id.Length > 0 ? chosen.Name : null;
            });
            AppLog.Write(chosen.Id.Length > 0
                ? $"audio switch: returns to {chosen.Name} when the headset switches off"
                : "audio switch: returns to the previous output when the headset switches off");
        };

        AutoAudioFallback.DropDownOpened += (_, _) => RefreshFallbackOutputs();

        FirmwareSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_painting) return;
            bool on = FirmwareSwitch.IsChecked == true;
            AppSettings.Update(s => s.ShowFirmwareEdits = on);
            AppLog.Write(on ? "firmware edits: the Firmware page is in the menu" : "firmware edits: the Firmware page is out of the menu");
            (TopLevel.GetTopLevel(this) as MainWindow)?.FirmwareSettingChanged();
            PaintAdvanced();
        };

        CheckForUpdates.IsCheckedChanged += (_, _) =>
        {
            if (!_painting) AppServices.Updates.Automatic = CheckForUpdates.IsChecked == true;
        };
        UpdateButton.Click += async (_, _) =>
        {
            var look = UpdateLook.Of(AppServices.Updates.Shown);
            if (look.Busy) return;
            if (look.Action == UpdateAction.Update) await AppServices.Updates.Update();
            else await AppServices.Updates.Check();
        };
        WhatsNew.Click += async (_, _) => await UpdateDialogs.ShowWhatsNew(this);
        DownloadPage.Click += async (_, _) =>
        {
            if (AppServices.Updates.Newer is { } release) await UpdateDialogs.OpenPage(release);
        };

        RecordButton.Click += async (_, _) =>
        {
            if (AppServices.Recorder.Since is null) AppServices.Recorder.Start();
            else await AppServices.Recorder.Stop();
        };
        ReportRecording.Click += async (_, _) => await RecordingDialogs.ConfirmReport(this);
        RecordHelp.Click += async (_, _) => await RecordingDialogs.ShowHowTo(this);
        _ticking.Tick += (_, _) => PaintRecording();

        MapStart.Click += async (_, _) => await RecordingDialogs.RunGuided(this);
        MapHeadset.Click += async (_, _) => await RecordingDialogs.OpenOrFallback(this, new Uri(MappingGuide));
        FeedbackButton.Click += async (_, _) => await RecordingDialogs.ShowFeedback(this);

        // MapCard and Record wrap multiple buttons in a StackPanel, so SettingsCard
        // cannot attach the row's description/context directly to a focusable control.
        AutomationProperties.SetHelpText(MapStart, MapCard.Description);
        AutomationProperties.SetHelpText(RecordButton, Record.Header);

        AppName.Text = AppInfo.Name;
        if (AppInfo.Version is { } version)
        {
            AppVersion.Text = Strings.Format("Settings_AboutVersion", Release.Display(version));
            AppVersion.IsVisible = true;
        }
        TestBuildNotice.IsOpen = HeadsetModels.IsTestBuild(AppInfo.Version);

        _stackedGap = NeapCard.RowSpacing;
        NeapCard.SizeChanged += (_, e) => OnCardSizeChanged(e.NewSize.Width);
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        // Followed while the page shows, not set once: the page is kept, and often first opened before the headset connects.
        AppServices.Headset.StatusChanged += OnHeadsetStatus;
        AppServices.AudioRoute.Changed += OnAudioRouteChanged;
        AppServices.Firmware.Changed += PaintAdvanced;
        PaintAdvanced();
        AppServices.Recorder.Changed += PaintRecording;
        PaintRecording();
        AppServices.Updates.Changed += PaintUpdates;
        PaintUpdates();
        RefreshFallbackOutputs();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        AppServices.Headset.StatusChanged -= OnHeadsetStatus;
        AppServices.AudioRoute.Changed -= OnAudioRouteChanged;
        AppServices.Firmware.Changed -= PaintAdvanced;
        AppServices.Recorder.Changed -= PaintRecording;
        AppServices.Updates.Changed -= PaintUpdates;
        _ticking.Stop();
    }

    private void OnAudioRouteChanged()
    {
        if (AppSettings.Current.AutoSwitchAudio) RefreshFallbackOutputs();
    }

    private void OnHeadsetStatus(Core.Connection.HeadsetStatus status) => PaintAdvanced();

    /// <summary>Shows the Firmware edits switch where edits are offered for the headset connected or last seen, and notes when installed edits stay active while hidden.</summary>
    private void PaintAdvanced()
    {
        Advanced.IsVisible = AppServices.Firmware.Offered || Pretend.Active;
        bool hiddenWithEdits = !AppSettings.Current.ShowFirmwareEdits && AppServices.Firmware.KnownInstalled.Count > 0;
        FirmwareCard.Description = Strings.Get(hiddenWithEdits ? "Settings_FirmwareEditsStillOn" : "Settings_FirmwareEdits.Description");
    }

    /// <summary>
    /// Puts the card's buttons beside its name when there is room, and under
    /// it when there isn't.
    /// </summary>
    /// <remarks>Decided from the card's own width, since a desktop window has no width trigger to do it in the markup.</remarks>
    private void OnCardSizeChanged(double width)
    {
        bool beside = width >= CardBesideWidth;
        if (beside == _beside) return;
        _beside = beside;
        Grid.SetRow(UpdateActions, beside ? 0 : 1);
        Grid.SetColumn(UpdateActions, beside ? 1 : 0);
        UpdateActions.VerticalAlignment = beside ? VerticalAlignment.Center : VerticalAlignment.Top;
        NeapCard.RowSpacing = beside ? 0 : _stackedGap;
    }

    /// <summary>
    /// Shows the recording's state under the card's header only while there
    /// is one to show.
    /// </summary>
    private void PaintRecording()
    {
        var recorder = AppServices.Recorder;
        bool recording = recorder.Since is not null;

        // Left enabled while saving, where a press does nothing: disabling it
        // would throw keyboard focus on to the next card.
        RecordButton.Content = Strings.Get(recording ? "Settings_RecordStop" : "Settings_RecordStart");
        MapStart.IsEnabled = !recording && !recorder.Saving;

        // Once a recording is saved, reporting it is the next step, so that
        // button leads instead of starting another.
        bool reportable = !recording && recorder.Issue is not null;
        ReportRecording.IsVisible = reportable;
        ReportRecording.Classes.Set("accent", reportable);
        RecordButton.Classes.Set("accent", false);

        Record.Description =
            recorder.Saving ? Strings.Get("Settings_RecordSaving")
            : recorder.Since is { } since ? Strings.Format("Settings_RecordRecording", Elapsed(DateTime.Now - since))
            : recorder.Trouble is { } trouble ? Strings.Format("Settings_RecordFailed", trouble)
            : recorder.Saved is { } saved ? Strings.Format("Settings_RecordSaved", Path.GetFileName(saved))
            : null;

        if (recording && !recorder.Saving) _ticking.Start();
        else _ticking.Stop();
    }

    private void PaintUpdates()
    {
        var updates = AppServices.Updates;

        // The buttons follow the offer, so a check that fails doesn't take
        // Update and restart away; the sentence says what the check did.
        var look = UpdateLook.Of(updates.Shown);

        UpdateButton.Content = Strings.Get(look.Action == UpdateAction.Update ? "Settings_UpdateInstall" : "Settings_UpdateCheck");
        UpdateButton.Classes.Set("accent", look.Leads);
        WhatsNew.IsVisible = UpdateDialogs.HasNotes;
        DownloadPage.IsVisible = look.Download;
        DownloadPage.Content = Strings.Get("Settings_UpdateDownload");

        string? state = UpdateService.Supported ? UpdateCopy.Of(updates) : null;
        UpdateStatus.Text = state ?? "";
        UpdateStatus.IsVisible = state is not null;

        // Said when it changes, not as a download's percentage ticks over.
        AutomationProperties.SetLiveSetting(UpdateStatus, AutomationLiveSetting.Polite);
    }

    private static string Elapsed(TimeSpan length) => $"{(int)length.TotalMinutes}:{length.Seconds:00}";
}
