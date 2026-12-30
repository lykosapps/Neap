using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Neap.Core.Diagnostics;
using Neap.Core.Hid;
using Neap.Core.Updates;

namespace Neap.Desktop.Controls;

/// <summary>The dialogs around recording headset activity, guided captures, feedback, and reporting on GitHub.</summary>
public static partial class RecordingDialogs
{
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
