using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Neap.Core;
using Neap.Core.Connection;
using Neap.Core.Diagnostics;
using Neap.Core.Settings;

namespace Neap.Desktop.Controls;

/// <summary>
/// The transmitters the headset knows and the ones plugged in, each on a
/// panel with what it is doing, the one in use with its lights and, for the
/// Charging Dock, its spare battery, and whether Bluetooth is connected.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TransmitterList"/> decides each one's state and whether it
/// shows a spare battery, and <see cref="TransmitterLights"/> which lights
/// can be set; this shows them.
/// The lights sit inside the panel of the transmitter they belong to, named
/// for it: under the Charging Dock's names, the USB Transmitter's one light
/// would be called the ring around a battery slot it does not have.
/// </para>
/// <para>
/// With the settings out of reach the whole list goes. With nothing
/// answering, the app knows only what is plugged in, not which transmitter
/// the headset is using, so every panel could only say "Plugged in". In this
/// list that means "plugged in and not in use", which is wrong over a
/// Charging Dock playing the headset's sound.
/// </para>
/// </remarks>
public partial class TransmittersPanel : UserControl
{
    private PluggedWatch? _plugged;
    private TextBlock? _bluetooth;
    private Ellipse? _bluetoothPairingDot;
    private StackPanel? _bluetoothControls;
    private ToggleSwitch? _bluetoothToggle;
    private Border? _bluetoothPairingBanner;
    private Button? _bluetoothPair;
    private TextBlock? _bluetoothError;
    private bool _syncingBluetooth;
    private bool _bluetoothPairingActive;
    private (IReadOnlyList<TransmitterRow>? Rows, LightSet Lights, bool Bluetooth)? _painted;

    public TransmittersPanel() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        AppServices.Headset.StatusChanged += OnStatus;
        AppServices.Headset.TransmittersChanged += Paint;
        AppServices.Headset.Changed += PaintBluetooth;
        AppServices.Headset.BluetoothChanged += PaintBluetooth;
        AppServices.AudioRoute.Changed += Paint;
        // A move can load the control again before unloading it.
        _plugged?.Stop();
        _plugged = new PluggedWatch(Paint);
        Paint();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        AppServices.Headset.StatusChanged -= OnStatus;
        AppServices.Headset.TransmittersChanged -= Paint;
        AppServices.Headset.Changed -= PaintBluetooth;
        AppServices.Headset.BluetoothChanged -= PaintBluetooth;
        AppServices.AudioRoute.Changed -= Paint;
        _plugged?.Stop();
        _plugged = null;
        _painted = null;
    }

    /// <summary>
    /// Repaints on every change of status: which transmitter is in use follows
    /// it in every state, so otherwise, with only sound reaching the headset,
    /// the list can go on showing the Charging Dock as in use while the
    /// headset is on the USB Transmitter.
    /// </summary>
    private void OnStatus(HeadsetStatus status) => Paint();

    private void Paint()
    {
        var status = AppServices.Headset.Status;

        // Nothing plugged in is said once, at the top of the page.
        IsVisible = !(status.SettingsUnreachable || status.Link == Link.Absent);
        CrossPlayNote.IsVisible = HeadsetModels.ShowsCrossPlay(AppServices.Headset.Model);

        // Nothing until the first look at what is plugged in: before it, the
        // transmitter in use would be listed as unplugged for a moment.
        var rows = _plugged is { Looked: true } plugged
            ? TransmitterList.Rows(status, AppServices.Headset.KnownTransmitters,
                plugged.Products, AppServices.AudioRoute.OverCable(status))
            : null;
        var lights = HeadsetModels.Shows(AppServices.Headset.Model, Feature.Lights) ? TransmitterLights.For(status) : LightSet.None;
        bool bluetooth = status.Link == Link.Connected;

        // The dock sends its slot back after each light is set, so rebuilding
        // on every change would take a light's slider away in the middle of a drag.
        if (_painted is { } was && was.Rows is not null && rows is not null
            && was.Rows.SequenceEqual(rows) && was.Lights == lights && was.Bluetooth == bluetooth)
        {
            PaintBluetooth();
            return;
        }
        _painted = (rows, lights, bluetooth);

        InUse.Content = null;
        Others.Children.Clear();
        Others.RowDefinitions.Clear();
        _bluetooth = null;
        _bluetoothPairingDot = null;
        _bluetoothControls = null;
        _bluetoothToggle = null;
        _bluetoothPairingBanner = null;
        _bluetoothPair = null;
        _bluetoothError = null;
        if (rows is null) return;

        var others = new List<Control>();
        foreach (var row in rows)
        {
            if (row.State == TransmitterState.InUse) InUse.Content = Panel(row, LightsPanel(lights));
            else others.Add(Panel(row, null));
        }
        if (rows.Count == 0) others.Add(Note(Strings.Get("Transmitters_None")));
        if (bluetooth) others.Add(BluetoothPanel());

        for (int i = 0; i < others.Count; i++)
        {
            if (i % 2 == 0) Others.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(others[i], i / 2);
            Grid.SetColumn(others[i], i % 2);
            // A last one on its own takes the whole row, so no row ends short.
            Grid.SetColumnSpan(others[i], i == others.Count - 1 && i % 2 == 0 ? 2 : 1);
            Others.Children.Add(others[i]);
        }
        PaintBluetooth();
    }

    /// <summary>One transmitter's panel: its name, what it is doing, and for the one in use, its lights.</summary>
    private static Border Panel(TransmitterRow row, Control? lights)
    {
        bool inUse = row.State == TransmitterState.InUse;
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Space.M };
        top.Children.Add(new TextBlock
        {
            Text = row.Name,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "bodystrong" },
        });
        var state = new TextBlock
        {
            Text = row.State switch
            {
                TransmitterState.InUse => Strings.Get("Transmitters_InUse"),
                TransmitterState.CanSwitchTo or TransmitterState.PluggedIn => Strings.Get("Transmitters_PluggedIn"),
                _ => Strings.Get("Transmitters_NotPluggedIn"),
            },
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { inUse ? "inuse" : "secondary" },
        };
        Grid.SetColumn(state, 1);
        top.Children.Add(state);

        var body = new StackPanel { Spacing = Space.S, Children = { top } };
        string detail = row.State switch
        {
            TransmitterState.SelectedButUnplugged => Strings.Get("Transmitters_SetToThis"),
            TransmitterState.CanSwitchTo => Strings.Get("Transmitters_SwitchToThis"),
            TransmitterState.PluggedIn => "",
            _ => row.Firmware.Length > 0 ? Strings.Format("Transmitters_Firmware", row.Firmware) : "",
        };
        if (detail.Length > 0) body.Children.Add(Note(detail));
        if (row.Spare is { } spare) body.Children.Add(SpareLine(spare));
        if (lights is not null) body.Children.Add(lights);

        return new Border { Classes = { "card", "compact" }, Child = body };
    }

    /// <summary>The Charging Dock's spare battery: its charge, or that the slot is empty.</summary>
    private static Grid SpareLine(SpareReading spare)
    {
        var line = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = Space.M,
            Margin = new Thickness(0, Space.S, 0, 0),
        };
        var label = new TextBlock { Text = Strings.Get("Transmitters_SpareBattery") };
        Control reading;
        if (spare.State == SpareState.Unreadable)
        {
            var none = new TextBlock { Text = Strings.Get("Reading_None"), Classes = { "tertiary" } };
            AutomationProperties.SetAutomationId(none, "SpareBattery");
            reading = none;
        }
        else
        {
            // The dock's figure is stale and runs high while it charges, so the
            // word stands in for the number until the battery is full.
            var meter = new BatteryMeter("numeral");
            if (spare.Charging) meter.Show(null, true, Strings.Get("Battery_Charging"));
            else meter.Show(spare.Percent, false, spare.State == SpareState.InSlot
                ? Strings.Format("Level_Percent", spare.Percent)
                : Strings.Get("Transmitters_SpareEmpty"));
            AutomationProperties.SetAutomationId(meter.Value, "SpareBattery");
            reading = meter;
        }
        Grid.SetColumn(reading, 1);
        line.Children.Add(label);
        line.Children.Add(reading);
        return line;
    }

    /// <summary>The light settings of the transmitter in use, or nothing when none can be set.</summary>
    private static Control? LightsPanel(LightSet lights)
    {
        if (lights == LightSet.None) return null;
        var panel = new StackPanel { Spacing = Space.XS, Margin = new Thickness(0, Space.S, 0, 0) };
        if (lights == LightSet.Dock)
        {
            // Two lights under one name; a single light's own row names it.
            panel.Children.Add(new TextBlock { Text = Strings.Get("Device_LightsLabel"), Classes = { "label" } });
            panel.Children.Add(Light("led_brightness_1", "Device_DockStatusName", "Device_DockStatusNote"));
            panel.Children.Add(Light("led_brightness_2", "Device_DockRingName", "Device_DockRingNote"));
        }
        else
        {
            panel.Children.Add(Light("led_brightness_1", "Device_TransmitterLightName", "Device_TransmitterLightNote"));
        }
        return panel;
    }

    /// <remarks>Set into the panel rather than raised as a row of its own, so the panel reads as one piece.</remarks>
    private static SettingRow Light(string setting, string name, string note) => new()
    {
        Setting = setting,
        Header = Strings.Get(name),
        Description = Strings.Get(note),
        Background = Avalonia.Media.Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Padding = new Thickness(0, Space.S),
    };

    private Border BluetoothPanel()
    {
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Space.M };
        top.Children.Add(new TextBlock
        {
            Text = Strings.Get("Transmitters_Bluetooth"),
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "bodystrong" },
        });
        _bluetoothPairingDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            Classes = { "accent" },
        };
        _bluetooth = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "secondary" },
        };
        AutomationProperties.SetAutomationId(_bluetooth, "BluetoothState");
        var statusRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.XS,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _bluetoothPairingDot, _bluetooth },
        };
        Grid.SetColumn(statusRow, 1);
        top.Children.Add(statusRow);

        var toggleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Space.M };
        var restartNote = new TextBlock
        {
            Text = Strings.Get("Transmitters_BluetoothRestartNote"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "caption", "secondary" },
        };
        toggleRow.Children.Add(restartNote);

        _bluetoothToggle = NeapControls.Switch();
        _bluetoothToggle.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(_bluetoothToggle, Strings.Get("Transmitters_BluetoothToggleName"));
        AutomationProperties.SetAutomationId(_bluetoothToggle, "BluetoothToggle");
        _bluetoothToggle.IsCheckedChanged += (_, _) =>
        {
            if (_syncingBluetooth || _bluetoothToggle.IsChecked is not bool enabled) return;
            AppServices.Headset.SetBluetoothEnabled(enabled);
        };
        Grid.SetColumn(_bluetoothToggle, 1);
        toggleRow.Children.Add(_bluetoothToggle);

        var bannerDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "accent" },
        };
        var bannerText = new TextBlock
        {
            Text = Strings.Get("Transmitters_BluetoothPairingBanner"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "inuse" },
        };
        var bannerRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = Space.S };
        bannerRow.Children.Add(bannerDot);
        Grid.SetColumn(bannerText, 1);
        bannerRow.Children.Add(bannerText);
        _bluetoothPairingBanner = new Border
        {
            Classes = { "update" },
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(Space.M, Space.S),
            IsVisible = false,
            Child = bannerRow,
        };
        AutomationProperties.SetAutomationId(_bluetoothPairingBanner, "BluetoothPairingBanner");

        _bluetoothPair = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = false,
        };
        AutomationProperties.SetAutomationId(_bluetoothPair, "BluetoothPairing");
        _bluetoothPair.Click += (_, _) => AppServices.Headset.SetBluetoothPairing(!_bluetoothPairingActive);

        _bluetoothError = new TextBlock
        {
            Text = Strings.Get("Transmitters_BluetoothError"),
            TextWrapping = TextWrapping.Wrap,
            Classes = { "caption", "secondary" },
            IsVisible = false,
        };

        _bluetoothControls = new StackPanel
        {
            Spacing = Space.S,
            Margin = new Thickness(0, Space.S, 0, 0),
            IsVisible = false,
            Children = { toggleRow, _bluetoothPairingBanner, _bluetoothPair, _bluetoothError },
        };

        var body = new StackPanel { Spacing = Space.S, Children = { top, _bluetoothControls } };
        return new Border { Classes = { "card", "compact" }, Child = body };
    }

    /// <summary>Shows live Bluetooth state and, on Stealth Pro II, volatile on/off and pairing controls.</summary>
    private void PaintBluetooth()
    {
        if (_bluetooth is null) return;

        var live = AppServices.Headset.Bluetooth;
        int? link = AppServices.Headset.TryGetNumberByKey(LinkState.Key, out int rawLink) ? rawLink : null;
        var state = BluetoothControl.Decide(
            AppServices.Headset.Model,
            live?.State,
            live?.PartnerReachable == true,
            live?.PairingRequested == true,
            link,
            AppServices.Headset.ReadOnly,
            live?.Busy == true,
            live?.Failed == true);

        _bluetooth.Text = Strings.Get(state.Status switch
        {
            BluetoothDisplayStatus.Off => "Transmitters_BluetoothStateOff",
            BluetoothDisplayStatus.On => "Transmitters_BluetoothStateOn",
            BluetoothDisplayStatus.Pairing => "Transmitters_BluetoothStatePairing",
            BluetoothDisplayStatus.Connected => "Transmitters_BluetoothOn",
            BluetoothDisplayStatus.ConnectedPairing => "Transmitters_BluetoothStateConnectedPairing",
            BluetoothDisplayStatus.NotConnected => "Transmitters_BluetoothOff",
            BluetoothDisplayStatus.InUse => "Transmitters_BluetoothInUse",
            BluetoothDisplayStatus.NotInUse => "Transmitters_BluetoothNotInUse",
            _ => "Reading_None",
        });
        _bluetooth.Classes.Set("inuse", state.HighlightStatus);
        _bluetooth.Classes.Set("secondary", !state.HighlightStatus);
        if (_bluetoothPairingDot is not null) _bluetoothPairingDot.IsVisible = state.IsPairingActive;

        if (_bluetoothControls is null || _bluetoothToggle is null
            || _bluetoothPairingBanner is null || _bluetoothPair is null || _bluetoothError is null)
            return;

        _bluetoothControls.IsVisible = state.ShowControls;
        _bluetoothToggle.IsEnabled = state.ControlsEnabled;
        _syncingBluetooth = true;
        try { _bluetoothToggle.IsChecked = state.IsBluetoothOn; }
        finally { _syncingBluetooth = false; }

        _bluetoothPairingActive = state.IsPairingActive;
        _bluetoothPairingBanner.IsVisible = state.ShowPairingButton && state.IsPairingActive;
        _bluetoothPair.IsVisible = state.ShowPairingButton;
        _bluetoothPair.IsEnabled = state.ControlsEnabled;
        string pairLabel = Strings.Get(state.IsPairingActive ? "Transmitters_BluetoothStopPairing" : "Transmitters_BluetoothStartPairing");
        _bluetoothPair.Content = pairLabel;
        AutomationProperties.SetName(_bluetoothPair, pairLabel);

        _bluetoothError.IsVisible = state.ShowError;
    }

    private static TextBlock Note(string text) => new() { Text = text, Classes = { "caption", "secondary" } };
}
