using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Neap.Core.Connection;
using Neap.Core.Diagnostics;
using Neap.Core.Protocol;

namespace Neap.Desktop.Controls;

/// <summary>The dialogs around recording headset activity: how to do it, a guided capture, and what it found.</summary>
public static class RecordingDialogs
{
    /// <summary>Walks through each headset control, writing step markers and optional Swarm II diffs into a recording.</summary>
    public static async Task RunGuided(Control over)
    {
        var steps = CaptureGuide.Steps(includeSwarmDiff: OperatingSystem.IsWindows());
        int index = 0;
        int heard = 0;
        bool finished = false;
        IReadOnlyDictionary<string, string>? before = null;

        var progress = new TextBlock { Classes = { "caption", "secondary" } };
        AutomationProperties.SetLiveSetting(progress, AutomationLiveSetting.Polite);
        var heading = new TextBlock { Classes = { "bodystrong" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var instruction = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var feedback = new TextBlock { Classes = { "caption", "secondary" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);

        var swarmLabel = new TextBox
        {
            PlaceholderText = Strings.Get("Guided_SwarmLabel"),
            IsVisible = false,
        };
        AutomationProperties.SetName(swarmLabel, Strings.Get("Guided_SwarmLabel"));

        var swarmNotice = new Notice { Severity = Severity.Warning };
        var swarmPause = new Button { Content = Strings.Get("Guided_SwarmPause"), IsVisible = false };
        var swarmRead = new Button { Content = Strings.Get("Guided_SwarmRead"), IsVisible = false };

        var next = new Button { Classes = { "accent" } };
        var skip = new Button { Content = Strings.Get("Guided_Skip") };
        var actions = new StackPanel { Classes = { "gaprow" }, Children = { next, skip, swarmPause, swarmRead } };

        var body = new StackPanel
        {
            Classes = { "dialogflow" },
            MinWidth = 380,
            Children = { progress, heading, instruction, feedback, swarmLabel, swarmNotice, actions },
        };

        var dialog = new NeapDialog
        {
            Heading = Strings.Get("Guided_Title"),
            Body = Scrolling(body),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        };

        void PaintFeedback()
        {
            if (steps[index].Kind == CaptureStepKind.Physical)
            {
                feedback.Text = heard == 0
                    ? Strings.Get("Guided_Waiting")
                    : heard == 1
                        ? Strings.Get("Guided_HeardOne")
                        : Strings.Format("Guided_HeardMany", heard);
            }
        }

        void ShowStep()
        {
            var step = steps[index];
            bool last = index == steps.Count - 1;
            bool isSwarm = step.Kind == CaptureStepKind.SwarmDiff;

            progress.Text = Strings.Format("Guided_StepOf", index + 1, steps.Count);
            heading.Text = StepTitle(step.Id);
            instruction.Text = StepBody(step.Id);
            heard = 0;
            swarmNotice.IsOpen = false;
            next.Content = Strings.Get(last ? "Guided_Finish" : "Guided_Next");
            skip.IsVisible = !isSwarm;
            swarmPause.IsVisible = isSwarm && before is null;
            swarmRead.IsVisible = isSwarm && before is not null;
            swarmLabel.IsVisible = isSwarm && before is not null;

            if (isSwarm)
            {
                feedback.Text = before is null ? "" : Strings.Get("Guided_SwarmPaused");
            }
            else
            {
                AppServices.Recorder.MarkStep(heading.Text);
                PaintFeedback();
            }
        }

        void OnEvent(DeviceEvent _)
        {
            if (index >= steps.Count || steps[index].Kind != CaptureStepKind.Physical) return;
            heard++;
            PaintFeedback();
        }

        next.Click += (_, _) =>
        {
            if (index < steps.Count - 1)
            {
                index++;
                ShowStep();
                return;
            }
            finished = true;
            dialog.Hide();
        };

        skip.Click += (_, _) =>
        {
            AppServices.Recorder.SkipStep(StepTitle(steps[index].Id));
            if (index < steps.Count - 1)
            {
                index++;
                ShowStep();
                return;
            }
            finished = true;
            dialog.Hide();
        };

        swarmPause.Click += async (_, _) =>
        {
            swarmPause.IsEnabled = false;
            swarmNotice.IsOpen = false;
            try
            {
                before = await AppServices.Recorder.SnapshotValues();
                await AppServices.Headset.Suspend();
                ShowStep();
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
            try
            {
                await AppServices.Swarm.Check();
                if (AppServices.Swarm.Running)
                {
                    swarmNotice.Message = Strings.Get("Guided_SwarmStillOpen");
                    swarmNotice.IsOpen = true;
                    return;
                }

                feedback.Text = Strings.Get("Guided_SwarmReading");
                AppServices.Headset.Resume();
                bool connected = await WaitForConnection(TimeSpan.FromSeconds(10));
                if (!connected)
                {
                    swarmNotice.Message = Strings.Get("Guided_SwarmNoConnection");
                    swarmNotice.IsOpen = true;
                    feedback.Text = "";
                    return;
                }

                var after = await AppServices.Recorder.SnapshotValues();
                string label = string.IsNullOrWhiteSpace(swarmLabel.Text) ? StepTitle("swarm_diff") : swarmLabel.Text.Trim();
                var diffs = AppServices.Recorder.RecordDiff(label, before, after);
                before = null;
                swarmLabel.Text = "";
                feedback.Text = diffs.Count == 0
                    ? Strings.Get("Guided_SwarmDiffNone")
                    : diffs.Count == 1
                        ? Strings.Get("Guided_SwarmDiffOne")
                        : Strings.Format("Guided_SwarmDiffMany", diffs.Count);
                swarmPause.IsVisible = true;
                swarmRead.IsVisible = false;
                swarmLabel.IsVisible = false;
            }
            finally
            {
                swarmRead.IsEnabled = true;
            }
        };

        if (AppServices.Recorder.Since is null) AppServices.Recorder.Start();
        AppServices.Recorder.StepEvent += OnEvent;
        ShowStep();
        try
        {
            await dialog.ShowAsync(over);
        }
        finally
        {
            AppServices.Recorder.StepEvent -= OnEvent;
            AppServices.Headset.Resume();
        }

        if (AppServices.Recorder.Since is not null) await AppServices.Recorder.Stop();
        if (!finished) return;
        if (AppServices.Recorder.Findings is { } findings && !await ConfirmFindings(over, findings)) return;
        await AppServices.Recorder.Report();
    }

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
        _ => "Guided_SwarmTitle",
    });

    private static string StepBody(string id) => Strings.Get(id switch
    {
        "volume_wheel" => "Guided_VolumeBody",
        "second_wheel" => "Guided_SecondWheelBody",
        "mic_mute" => "Guided_MicMuteBody",
        "mode_button" => "Guided_ModeButtonBody",
        "other_buttons" => "Guided_OtherButtonsBody",
        _ => "Guided_SwarmBody",
    });

    /// <summary>Shows how to record, for a problem and for another headset.</summary>
    /// <remarks>
    /// The people who need this most are the least likely to read a guide on
    /// a website, so the steps are where the Start button is. The list for
    /// another headset matches docs/MAPPING.md.
    /// </remarks>
    public static async Task ShowHowTo(Control over)
    {
        var body = new StackPanel { Classes = { "dialogflow" } };
        Heading(body, "Record_ProblemHeading");
        Line(body, Strings.Get("Record_ProblemSteps"));
        Heading(body, "Record_HeadsetHeading");
        Line(body, Strings.Get("Record_HeadsetStart"));
        string[] steps = ["Record_StepVolume", "Record_StepBalance", "Record_StepMute", "Record_StepMode", "Record_StepButton", "Record_StepPower"];
        for (int i = 0; i < steps.Length; i++)
            Line(body, string.Create(CultureInfo.CurrentCulture, $"{i + 1}. {Strings.Get(steps[i])}"), indent: true);
        Line(body, Strings.Get("Record_HeadsetEnd"));
        Line(body, Strings.Get("Record_Private"), secondary: true);

        await new NeapDialog
        {
            Heading = Strings.Get("Record_HowTitle"),
            Body = Scrolling(body),
            CloseButtonText = Strings.Get("Dialog_OK"),
        }.ShowAsync(over);
    }

    /// <summary>Shows what a recording found on another headset, and asks whether to report it.</summary>
    /// <returns>Whether the person chose to report it.</returns>
    public static async Task<bool> ConfirmFindings(Control over, HeadsetFindings findings)
    {
        var body = new StackPanel { Classes = { "dialogflow" } };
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

        return await new NeapDialog
        {
            Heading = Strings.Get("Found_Title"),
            Body = Scrolling(body),
            PrimaryButtonText = Strings.Get("Found_Send"),
            CloseButtonText = Strings.Get("Dialog_Cancel"),
        }.ShowAsync(over);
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
        var line = new TextBlock { Text = text };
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
