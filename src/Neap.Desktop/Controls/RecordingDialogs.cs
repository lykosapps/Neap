using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Neap.Core.Connection;
using Neap.Core.Diagnostics;
using Neap.Core.Hid;
using Neap.Core.Protocol;
using Neap.Core.Settings;
using Neap.Core.Updates;

namespace Neap.Desktop.Controls;

/// <summary>The dialogs around recording headset activity, guided captures, feedback, and reporting on GitHub.</summary>
public static class RecordingDialogs
{
    private enum PreflightChoice { Cancel, Full, HardwareOnly }

    /// <summary>Walks through each headset control, with pre-flight checks and optional Swarm II diffs on Windows.</summary>
    public static async Task RunGuided(Control over)
    {
        var choice = await RunPreflight(over);
        if (choice == PreflightChoice.Cancel) return;

        if (choice == PreflightChoice.HardwareOnly)
        {
            await CaptureHardwareOnly(over);
            return;
        }

        var steps = CaptureGuide.Steps(includeSwarmDiff: OperatingSystem.IsWindows());
        int index = 0;
        int heard = 0;
        string? lastSetting = null;
        var powerPhase = CaptureGuide.StartPowerCycle(AppServices.Headset.Status.Link);
        bool finished = false;
        bool preparing = true;
        IReadOnlyDictionary<string, string>? before = null;
        var compared = new List<string>();

        var progress = new TextBlock { Classes = { "caption", "secondary" } };
        AutomationProperties.SetLiveSetting(progress, AutomationLiveSetting.Polite);
        var heading = new TextBlock { Classes = { "bodystrong" }, TextWrapping = TextWrapping.Wrap };
        var instruction = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var feedback = new TextBlock { Classes = { "caption", "secondary" }, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
        var comparedList = new TextBlock { Classes = { "caption", "secondary" }, TextWrapping = TextWrapping.Wrap, IsVisible = false };

        var swarmLabel = new TextBox
        {
            PlaceholderText = Strings.Get("Guided_SwarmLabel"),
            IsVisible = false,
        };
        AutomationProperties.SetName(swarmLabel, Strings.Get("Guided_SwarmLabel"));

        var swarmNotice = new Notice { Severity = Severity.Warning };
        var swarmPause = new Button { Content = Strings.Get("Guided_SwarmPause"), IsVisible = false };
        var swarmRead = new Button { Content = Strings.Get("Guided_SwarmRead"), IsVisible = false };

        var back = new Button { Content = Strings.Get("Guided_Back") };
        var skip = new Button { Content = Strings.Get("Guided_Skip") };
        var next = new Button { Classes = { "accent" } };
        var actions = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8 };
        actions.Children.Add(back);
        actions.Children.Add(skip);
        actions.Children.Add(swarmPause);
        actions.Children.Add(swarmRead);
        actions.Children.Add(next);

        var body = new StackPanel
        {
            Classes = { "dialogflow" },
            MinWidth = 400,
            Children = { progress, heading, instruction, feedback, comparedList, swarmLabel, swarmNotice, actions },
        };

        var dialog = new NeapDialog
        {
            Heading = Strings.Get("Guided_Title"),
            Body = Scrolling(body),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        };

        void PaintFeedback()
        {
            if (preparing)
            {
                feedback.Text = Strings.Get("Guided_Preparing");
                return;
            }
            if (steps[index].Kind == CaptureStepKind.PowerCycle)
            {
                feedback.Text = Strings.Get(powerPhase switch
                {
                    PowerCyclePhase.WaitingForOff => "Guided_PowerWaitingOff",
                    PowerCyclePhase.Disconnected => "Guided_PowerDisconnected",
                    _ => "Guided_PowerReconnected",
                });
                return;
            }
            if (steps[index].Kind == CaptureStepKind.Physical)
            {
                feedback.Text = heard == 0
                    ? Strings.Get("Guided_Waiting")
                    : lastSetting is not null
                        ? heard == 1
                            ? Strings.Format("Guided_HeardOneNamed", lastSetting)
                            : Strings.Format("Guided_HeardManyNamed", heard, lastSetting)
                        : heard == 1
                            ? Strings.Get("Guided_HeardOne")
                            : Strings.Format("Guided_HeardMany", heard);
            }
        }

        void PaintCompared()
        {
            comparedList.IsVisible = compared.Count > 0;
            if (compared.Count > 0)
                comparedList.Text = Strings.Format("Guided_SwarmCompared", string.Join(", ", compared));
        }

        void ShowStep(bool moveFocus = false)
        {
            var step = steps[index];
            bool last = index == steps.Count - 1;
            bool isSwarm = step.Kind == CaptureStepKind.SwarmDiff;

            progress.Text = Strings.Format("Guided_StepOf", index + 1, steps.Count);
            heading.Text = StepTitle(step.Id);
            instruction.Text = StepBody(step.Id);
            heard = 0;
            lastSetting = null;
            if (step.Kind == CaptureStepKind.PowerCycle)
                powerPhase = CaptureGuide.StartPowerCycle(AppServices.Headset.Status.Link);
            swarmNotice.IsOpen = false;
            swarmNotice.ActionText = null;

            back.IsVisible = true;
            back.IsEnabled = !preparing && index > 0 && before is null;
            skip.IsVisible = !isSwarm;
            skip.IsEnabled = !preparing;
            next.Content = Strings.Get(last ? "Guided_Finish" : "Guided_Next");
            next.IsEnabled = !preparing;
            swarmPause.Content = Strings.Get(compared.Count > 0 ? "Guided_SwarmAnother" : "Guided_SwarmPause");
            swarmPause.IsVisible = isSwarm && before is null;
            swarmRead.IsVisible = isSwarm && before is not null;
            swarmLabel.IsVisible = isSwarm && before is not null;
            PaintCompared();

            if (isSwarm)
            {
                feedback.Text = before is null ? "" : Strings.Get("Guided_SwarmPaused");
            }
            else
            {
                if (!preparing)
                {
                    AppServices.Recorder.UnskipStep(heading.Text);
                    AppServices.Recorder.MarkStep(heading.Text);
                }
                PaintFeedback();
            }

            if (moveFocus)
            {
                if (isSwarm && swarmPause.IsVisible) swarmPause.Focus();
                else if (isSwarm && swarmRead.IsVisible) swarmRead.Focus();
                else next.Focus();
            }
        }

        void OnEvent(DeviceEvent evt)
        {
            if (preparing || index >= steps.Count || steps[index].Kind != CaptureStepKind.Physical) return;
            var useful = evt.Values.Keys.Where(k => !CaptureGuide.IsNoise(k)).ToList();
            if (useful.Count == 0) return;
            heard++;
            foreach (string key in useful)
                if (int.TryParse(key, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int number)
                    && Registry.ByKey.TryGetValue(number, out var setting))
                    lastSetting = setting.Name.Replace('_', ' ');
            PaintFeedback();
        }

        void OnStatus(HeadsetStatus status)
        {
            if (preparing || index >= steps.Count || steps[index].Kind != CaptureStepKind.PowerCycle) return;
            var updated = CaptureGuide.AdvancePowerCycle(powerPhase, status.Link);
            if (updated == powerPhase) return;
            powerPhase = updated;
            PaintFeedback();
        }

        string noticeAction = "";
        swarmNotice.ActionInvoked += async (_, _) =>
        {
            if (noticeAction == "close_swarm")
            {
                swarmNotice.ActionText = Strings.Get("Swarm_Closing");
                await AppServices.Swarm.Close();
                await AppServices.Swarm.Check();
                if (!AppServices.Swarm.Running)
                {
                    swarmNotice.IsOpen = false;
                    swarmNotice.ActionText = null;
                }
                else
                {
                    swarmNotice.Message = Strings.Get("Swarm_CloseFailed");
                    swarmNotice.ActionText = Strings.Get("Swarm_Close");
                }
            }
            else if (noticeAction == "pause_again")
            {
                swarmNotice.IsOpen = false;
                swarmNotice.ActionText = null;
                await AppServices.Headset.Suspend();
                ShowStep(moveFocus: true);
            }
        };

        back.Click += (_, _) =>
        {
            if (index == 0 || before is not null) return;
            index--;
            ShowStep(moveFocus: true);
        };

        next.Click += (_, _) =>
        {
            if (index < steps.Count - 1)
            {
                index++;
                ShowStep(moveFocus: true);
                return;
            }
            finished = true;
            dialog.Close(DialogAnswer.Primary);
        };

        skip.Click += (_, _) =>
        {
            AppServices.Recorder.SkipStep(StepTitle(steps[index].Id));
            if (index < steps.Count - 1)
            {
                index++;
                ShowStep(moveFocus: true);
                return;
            }
            finished = true;
            dialog.Close(DialogAnswer.Primary);
        };

        swarmPause.Click += async (_, _) =>
        {
            swarmPause.IsEnabled = false;
            swarmNotice.IsOpen = false;
            swarmNotice.ActionText = null;
            try
            {
                var snapshot = await AppServices.Recorder.SnapshotValues();
                if (snapshot.Count == 0)
                {
                    noticeAction = "";
                    swarmNotice.Message = Strings.Get("Guided_SwarmNoValues");
                    swarmNotice.IsOpen = true;
                    return;
                }
                before = snapshot;
                await AppServices.Headset.Suspend();
                ShowStep(moveFocus: true);
            }
            finally
            {
                swarmPause.IsEnabled = true;
            }
        };

        swarmRead.Click += async (_, _) =>
        {
            if (before is null) return;
            swarmRead.IsEnabled = false;
            swarmNotice.IsOpen = false;
            swarmNotice.ActionText = null;
            try
            {
                await AppServices.Swarm.Check();
                if (AppServices.Swarm.Running)
                {
                    noticeAction = "close_swarm";
                    swarmNotice.Message = Strings.Get("Guided_SwarmStillOpen");
                    swarmNotice.ActionText = Strings.Get("Swarm_Close");
                    swarmNotice.IsOpen = true;
                    return;
                }

                feedback.Text = Strings.Get("Guided_SwarmReading");
                AppServices.Headset.Resume();
                bool connected = await WaitForConnection(TimeSpan.FromSeconds(10));
                if (!connected)
                {
                    noticeAction = "pause_again";
                    swarmNotice.Message = Strings.Get("Guided_SwarmNoConnection");
                    swarmNotice.ActionText = Strings.Get("Guided_SwarmPauseAgain");
                    swarmNotice.IsOpen = true;
                    feedback.Text = "";
                    return;
                }

                var after = await AppServices.Recorder.SnapshotValues();
                string label = string.IsNullOrWhiteSpace(swarmLabel.Text) ? StepTitle("swarm_diff") : swarmLabel.Text.Trim();
                var diffs = AppServices.Recorder.RecordDiff(label, before, after);
                compared.Add(diffs.Count == 1
                    ? Strings.Format("Guided_SwarmSummaryOne", label)
                    : Strings.Format("Guided_SwarmSummaryMany", label, diffs.Count));
                before = null;
                swarmLabel.Text = "";
                feedback.Text = diffs.Count == 0
                    ? Strings.Get("Guided_SwarmDiffNone")
                    : diffs.Count == 1
                        ? Strings.Get("Guided_SwarmDiffOne")
                        : Strings.Format("Guided_SwarmDiffMany", diffs.Count);
                swarmPause.Content = Strings.Get("Guided_SwarmAnother");
                swarmPause.IsVisible = true;
                swarmRead.IsVisible = false;
                swarmLabel.IsVisible = false;
                back.IsEnabled = index > 0;
                PaintCompared();
                swarmPause.Focus();
            }
            finally
            {
                swarmRead.IsEnabled = true;
            }
        };

        if (AppServices.Recorder.Since is null) AppServices.Recorder.Start();
        AppServices.Recorder.StepEvent += OnEvent;
        AppServices.Headset.StatusChanged += OnStatus;
        ShowStep();

        dialog.Opened += async (_, _) =>
        {
            await AppServices.Recorder.Ready;
            if (!dialog.IsVisible) return;
            preparing = false;
            ShowStep(moveFocus: true);
        };

        try
        {
            await dialog.Ask(over);
        }
        finally
        {
            AppServices.Recorder.StepEvent -= OnEvent;
            AppServices.Headset.StatusChanged -= OnStatus;
            AppServices.Headset.Resume();
        }

        if (!finished)
        {
            bool discard = compared.Count == 0 || await ConfirmDiscard(over);
            if (!discard)
            {
                await AppServices.Recorder.Stop();
                await ConfirmReport(over);
                return;
            }
            AppServices.Recorder.Discard();
            return;
        }

        if (AppServices.Recorder.Since is not null) await AppServices.Recorder.Stop();
        await ConfirmReport(over);
    }

    private static async Task<PreflightChoice> RunPreflight(Control over)
    {
        await AppServices.Swarm.Check();
        bool accessDenied = AppServices.Headset.AccessDenied;
        bool swarmRunning = AppServices.Swarm.Running;
        bool connected = AppServices.Headset.Status.Link == Link.Connected;

        if (!accessDenied && !swarmRunning && connected) return PreflightChoice.Full;

        var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var action = new Notice { Severity = Severity.Warning };
        var body = new StackPanel { Classes = { "dialogflow" }, MinWidth = 380, Children = { message, action } };
        var dialog = new NeapDialog
        {
            Heading = Strings.Get("Guided_Title"),
            Body = Scrolling(body),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        };

        string mode = "";
        void Paint()
        {
            accessDenied = AppServices.Headset.AccessDenied;
            swarmRunning = AppServices.Swarm.Running;
            connected = AppServices.Headset.Status.Link == Link.Connected;

            if (accessDenied)
            {
                mode = "access";
                message.Text = Strings.Get("Guided_PreflightAccess");
                action.Severity = Severity.Warning;
                action.Title = Strings.Get("Access_Title");
                action.Message = Strings.Get(HeadsetAccess.CanAsk ? "Access_Message" : "Access_Manual");
                action.ActionText = Strings.Get(HeadsetAccess.CanAsk ? "Access_Allow" : "Access_Copy");
                action.IsOpen = true;
                dialog.PrimaryButtonText = Strings.Get("Guided_PreflightAnyway");
                dialog.SecondaryButtonText = Strings.Get("Guided_PreflightCheckAgain");
            }
            else if (swarmRunning)
            {
                mode = "swarm";
                message.Text = Strings.Get("Guided_PreflightSwarm");
                action.Severity = Severity.Warning;
                action.Title = Strings.Get("Swarm_Title");
                action.Message = Strings.Get(AppServices.Swarm.CloseFailed ? "Swarm_CloseFailed" : "Swarm_Message");
                action.ActionText = Strings.Get(AppServices.Swarm.Closing ? "Swarm_Closing" : "Swarm_Close");
                action.IsOpen = true;
                dialog.PrimaryButtonText = Strings.Get("Guided_PreflightCheckAgain");
                dialog.SecondaryButtonText = Strings.Get("Guided_PreflightAnyway");
            }
            else if (!connected)
            {
                mode = "offline";
                message.Text = Strings.Get("Guided_PreflightNoConnection");
                action.IsOpen = false;
                dialog.PrimaryButtonText = Strings.Get("Guided_PreflightAnyway");
                dialog.SecondaryButtonText = Strings.Get("Guided_PreflightCheckAgain");
            }
            else
            {
                mode = "ready";
                action.IsOpen = false;
                message.Text = Strings.Get("Guided_VolumeBody");
                dialog.PrimaryButtonText = Strings.Get("Guided_PreflightStart");
                dialog.SecondaryButtonText = null;
            }
        }

        action.ActionInvoked += async (_, _) =>
        {
            if (mode == "access")
            {
                if (HeadsetAccess.CanAsk) await HeadsetAccess.Grant();
                else if (TopLevel.GetTopLevel(dialog)?.Clipboard is { } clipboard)
                    await clipboard.SetTextAsync(UdevRule.ManualCommand);
            }
            else if (mode == "swarm")
            {
                await AppServices.Swarm.Close();
                await AppServices.Swarm.Check();
            }
            Paint();
        };

        while (true)
        {
            Paint();
            var answer = await dialog.Ask(over);
            if (answer == DialogAnswer.None) return PreflightChoice.Cancel;
            if (mode == "ready" && answer == DialogAnswer.Primary) return PreflightChoice.Full;
            if (mode == "swarm" && answer == DialogAnswer.Secondary) return PreflightChoice.HardwareOnly;
            if ((mode is "access" or "offline") && answer == DialogAnswer.Primary) return PreflightChoice.HardwareOnly;
            await AppServices.Swarm.Check();
            if (!AppServices.Headset.AccessDenied && !AppServices.Swarm.Running && AppServices.Headset.Status.Link == Link.Connected)
                return PreflightChoice.Full;
        }
    }

    private static async Task CaptureHardwareOnly(Control over)
    {
        if (AppServices.Recorder.Since is null) AppServices.Recorder.Start();
        await AppServices.Recorder.Ready;
        await AppServices.Recorder.Stop();
        await ConfirmReport(over);
    }

    private static Task<bool> ConfirmDiscard(Control over) =>
        new NeapDialog
        {
            Heading = Strings.Get("Guided_DiscardTitle"),
            Body = new TextBlock { Text = Strings.Get("Guided_DiscardMessage"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = Strings.Get("Guided_DiscardConfirm"),
            CloseButtonText = Strings.Get("Guided_DiscardKeep"),
        }.ShowAsync(over);

    private static async Task<bool> WaitForConnection(TimeSpan timeout)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            if (AppServices.Headset.Status.Link == Link.Connected) return true;
            await Task.Delay(250);
        }
        return AppServices.Headset.Status.Link == Link.Connected;
    }

    private static string StepTitle(string id) => Strings.Get(id switch
    {
        "volume_wheel" => "Guided_VolumeTitle",
        "second_wheel" => "Guided_SecondWheelTitle",
        "mic_mute" => "Guided_MicMuteTitle",
        "mode_button" => "Guided_ModeButtonTitle",
        "other_buttons" => "Guided_OtherButtonsTitle",
        "power_cycle" => "Guided_PowerTitle",
        _ => "Guided_SwarmTitle",
    });

    private static string StepBody(string id) => Strings.Get(id switch
    {
        "volume_wheel" => "Guided_VolumeBody",
        "second_wheel" => "Guided_SecondWheelBody",
        "mic_mute" => "Guided_MicMuteBody",
        "mode_button" => "Guided_ModeButtonBody",
        "other_buttons" => "Guided_OtherButtonsBody",
        "power_cycle" => "Guided_PowerBody",
        _ => "Guided_SwarmBody",
    });

    /// <summary>Shows concise instructions for problem recordings and guided headset captures.</summary>
    public static async Task ShowHowTo(Control over)
    {
        var body = new StackPanel { Classes = { "dialogflow" } };
        Heading(body, "Record_ProblemHeading");
        Line(body, Strings.Get("Record_ProblemSteps"));
        Heading(body, "Record_HeadsetHeading");
        Line(body, Strings.Get("Record_HeadsetSteps"));
        Line(body, Strings.Get("Record_Private"), secondary: true);

        await new NeapDialog
        {
            Heading = Strings.Get("Record_HowTitle"),
            Body = Scrolling(body),
            CloseButtonText = Strings.Get("Dialog_OK"),
        }.ShowAsync(over);
    }

    /// <summary>Shows the saved recording summary (and findings for another headset), privacy note, and drag-to-GitHub cue.</summary>
    public static async Task ConfirmReport(Control over)
    {
        if (AppServices.Recorder.Saved is not { } saved || AppServices.Recorder.Issue is not { } issue) return;
        string fileName = Path.GetFileName(saved);
        var findings = AppServices.Recorder.Findings;

        var body = new StackPanel { Classes = { "dialogflow" }, MinWidth = 380 };
        if (findings is not null)
        {
            if (!findings.Answered)
            {
                Line(body, Strings.Get("Found_NoAnswer"));
            }
            else
            {
                Line(body, Strings.Get("Found_Note"), secondary: true);
                Group(body, "Found_FoundHeading", findings.Found);
                Group(body, "Found_MissingHeading", findings.Missing);
                if (findings.Unanswered.Count > 0) Group(body, "Found_UnansweredHeading", findings.Unanswered);
                if (findings.Moved.Count > 0) Group(body, "Found_MovedHeading", findings.Moved);
            }
        }

        Line(body, Strings.Format("Report_DragCue", fileName));
        Line(body, Strings.Get("Report_Privacy"), secondary: true);

        var copyFile = new Button { Content = Strings.Get("Report_CopyFileName"), IsVisible = OperatingSystem.IsLinux() };
        copyFile.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(copyFile)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(fileName);
                copyFile.Content = Strings.Get("Report_Copied");
            }
        };
        if (copyFile.IsVisible) body.Children.Add(copyFile);

        var send = await new NeapDialog
        {
            Heading = Strings.Get(findings is not null ? "Found_Title" : "Report_Title"),
            Body = Scrolling(body),
            PrimaryButtonText = Strings.Get("Found_Send"),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        }.ShowAsync(over);
        if (!send) return;

        var outcome = await AppServices.Recorder.Report();
        if (!outcome.BrowserOpened) await ShowOpenFallback(over, issue, saved);
    }

    /// <summary>Opens a two-choice dialog for reporting a problem or suggesting a feature without recording first.</summary>
    public static async Task ShowFeedback(Control over)
    {
        var body = new StackPanel { Classes = { "dialogflow" }, MinWidth = 360 };
        Line(body, Strings.Get("Feedback_Note"), secondary: true);

        var answer = await new NeapDialog
        {
            Heading = Strings.Get("Feedback_Title"),
            Body = body,
            PrimaryButtonText = Strings.Get("Feedback_Feature"),
            SecondaryButtonText = Strings.Get("Feedback_Problem"),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        }.Ask(over);
        if (answer == DialogAnswer.None) return;

        var plugged = new List<string>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var devices = Pretend.Active ? AppServices.Devices.Candidates() : SystemDevices.List(usagePage: null);
            foreach (var device in devices)
            {
                string id = device.ProductId.ToString("X4", CultureInfo.InvariantCulture);
                plugged.Add(id);
                if (!string.IsNullOrWhiteSpace(device.ProductName)) names.TryAdd(id, device.ProductName.Trim());
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"feedback: could not list plugged-in devices: {ex.Message}");
        }

        string app = $"{AppInfo.Name} {(AppInfo.Version is { } version ? Release.Display(version) : "")}";
        var link = IssueForm.Feedback(answer == DialogAnswer.Primary, plugged, app, RuntimeInformation.OSDescription, names);
        await OpenOrFallback(over, link);
    }

    /// <summary>Opens a link in the default browser, or offers a copyable fallback dialog when it fails.</summary>
    public static async Task OpenOrFallback(Control over, Uri link)
    {
        var (opened, _) = await SessionRecorder.OpenLink(link);
        if (!opened) await ShowOpenFallback(over, link, savedPath: null);
    }

    private static async Task ShowOpenFallback(Control over, Uri link, string? savedPath)
    {
        var box = new TextBox { Text = link.AbsoluteUri, IsReadOnly = true };
        var body = new StackPanel { Classes = { "dialogflow" }, MinWidth = 380 };
        Line(body, Strings.Get("Report_OpenFailedMessage"));
        body.Children.Add(box);

        var answer = await new NeapDialog
        {
            Heading = Strings.Get("Report_OpenFailedTitle"),
            Body = body,
            PrimaryButtonText = Strings.Get("Report_CopyLink"),
            SecondaryButtonText = savedPath is not null ? Strings.Get("Report_OpenFolder") : null,
            CloseButtonText = Strings.Get("Dialog_OK"),
        }.Ask(over);

        if (answer == DialogAnswer.Primary && TopLevel.GetTopLevel(over)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(link.AbsoluteUri);
        else if (answer == DialogAnswer.Secondary && savedPath is not null)
            Platform.Current.Reveal(savedPath);
    }

    private static void Group(StackPanel body, string heading, IReadOnlyList<Feature> features)
    {
        Heading(body, heading);
        Line(body, features.Count == 0 ? Strings.Get("Found_None") : Strings.List(features.Select(Name).ToList()));
    }

    private static string Name(Feature feature) => Strings.Get(feature switch
    {
        Feature.Battery => "Feature_Battery",
        Feature.MasterVolume => "Feature_MasterVolume",
        Feature.VoicePrompts => "Feature_VoicePrompts",
        Feature.NoiseControl => "Feature_NoiseControl",
        Feature.SuperhumanHearing => "Feature_SuperhumanHearing",
        Feature.GameEqualiser => "Feature_GameEqualiser",
        Feature.Microphone => "Feature_Microphone",
        Feature.MicMonitoring => "Feature_MicMonitoring",
        Feature.AiNoiseReduction => "Feature_AiNoiseReduction",
        Feature.NoiseGate => "Feature_NoiseGate",
        Feature.MicrophoneEqualiser => "Feature_MicrophoneEqualiser",
        Feature.ModeButton => "Feature_ModeButton",
        Feature.LowerDial => "Feature_LowerDial",
        Feature.ChatWheel => "Feature_ChatWheel",
        Feature.Lights => "Feature_Lights",
        Feature.AutoShutOff => "Feature_AutoShutOff",
        Feature.WakeOnMotion => "Feature_WakeOnMotion",
        _ => throw new ArgumentOutOfRangeException(nameof(feature), feature, null),
    });

    private static void Heading(StackPanel body, string key) => body.Children.Add(new TextBlock
    {
        Text = Strings.Get(key),
        Classes = { "bodystrong", "dialogsection" },
    });

    private static void Line(StackPanel body, string text, bool indent = false, bool secondary = false)
    {
        var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (indent) line.Classes.Add("dialogindent");
        if (secondary) line.Classes.Add("secondary");
        body.Children.Add(line);
    }

    /// <summary>Lets the steps scroll when text is enlarged past what the dialog can hold.</summary>
    private static ScrollViewer Scrolling(Control body) => new()
    {
        Content = body,
        Classes = { "dialogscroll" },
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
    };
}
