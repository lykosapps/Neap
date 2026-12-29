using System.Text.Json;
using Neap.Core.Audio;
using Neap.Core.Diagnostics;
using Neap.Core.Hid;
using Neap.Core.Protocol;

namespace Neap.Core.Tests.Diagnostics;

public class RecordingTests
{
    private static readonly DateTime Start = new(2026, 10, 5, 14, 32, 0, DateTimeKind.Local);

    private static JsonElement Json(string raw) => JsonDocument.Parse(raw).RootElement;

    private static Dictionary<string, JsonElement> Values(params (string Key, string Raw)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => Json(p.Raw));

    private static readonly Transmitter Dock = Transmitters.Describe(2, Json(
        """{"info":["2","17","1","100","1","10F5","229B","4.107.703.0","AA:BB:CC:DD:EE:FF"],"control":["0","80","30"]}"""));

    private static readonly SoundSurvey Sound = new(
        [new(true, "Multimedia", "Headset (Charging Dock)", "229B")],
        [new(true, "Headset (Charging Dock)", "229B", 45, false, 0.12f,
            [new("Discord", 100, false, true), new("witcher3", 60, false, false)])],
        "24-bit, 48 kHz (Studio quality)", "16-bit, 16 kHz (Telephone quality)");

    private static Snapshot At(DateTime at, Dictionary<string, JsonElement> values, SoundSurvey? sound = null,
        IReadOnlyList<string>? unread = null) =>
        new(at, "Connected via Charging Dock", [new HidDeviceInfo("", 0x10F5, 0x229B, 0xFF13, 64, 0, 64)],
            [Dock, Transmitters.Describe(1, default)], values, sound ?? Sound, unread ?? []);

    private static string Written(Recording recording) =>
        recording.Write(["2026-10-05 14:31:58.2  headset: Connected via Charging Dock"], new Redaction(recording.Secrets));

    [Fact]
    public void TheSerialAndRadioAddressesAreNotInTheText()
    {
        var recording = new Recording("Neap 0.1.0", "10.0.26200");
        recording.Began(At(Start, Values(("120", "\"TB2286X0042\""))));
        recording.Ended(At(Start.AddSeconds(5), Values(("120", "\"TB2286X0042\""))));

        string text = Written(recording);

        Assert.DoesNotContain("TB2286X0042", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", text, StringComparison.Ordinal);
        Assert.Contains("serial_number", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AValueNobodyHasNamedIsKeptAndMarked()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values(("610", "3"), ("6ff", "17"))));

        string text = Written(recording);

        Assert.Contains("Headset values: 2, 1 not yet identified", text, StringComparison.Ordinal);
        Assert.Matches(@"0x6ff\s+not yet identified\s+17", text);
    }

    [Fact]
    public void WhatTheHeadsetSaysIsKeptInTimeOrderWithTheLevels()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        recording.Heard(Start.AddSeconds(1), new DeviceEvent("UP", "Mic", Values(("610", "4"))));
        recording.Sampled(Start.AddSeconds(2), Sound);

        string[] during = Section(Written(recording), "During");

        Assert.StartsWith("14:32:01.0  headset  UP/Mic  0x610", during[0], StringComparison.Ordinal);
        Assert.Equal("14:32:02.0  sound    output Headset (Charging Dock) [Charging Dock 229B]  45%  peak 0.120"
            + "  apps: Discord 100% playing, witcher3 60%", during[1]);
    }

    [Fact]
    public void NeapsOwnWritesAreKeptWithWhetherTheyWereSent()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        recording.Wrote(Start.AddSeconds(1), new WriteAttempt(0x2d0, "50", null));
        recording.Heard(Start.AddSeconds(1.1), new DeviceEvent("UP", "GSI", Values(("2d0", "\"50\""))));
        recording.Wrote(Start.AddSeconds(2), new WriteAttempt(0x2d0, "60", "Neap only reads the Atlas Air's settings for now"));

        string[] during = Section(Written(recording), "During");

        Assert.Matches(@"^14:32:01\.0  write    0x2d0\s+\w+\s+50$", during[0]);
        Assert.StartsWith("14:32:01.1  headset  UP/GSI  0x2d0", during[1], StringComparison.Ordinal);
        Assert.EndsWith(" 60  not sent: Neap only reads the Atlas Air's settings for now", during[2], StringComparison.Ordinal);
    }

    [Fact]
    public void AWriteToAKeyTheHeadsetKeepsASettingAtIsNamedByThatSetting()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        recording.Wrote(Start.AddSeconds(1), new WriteAttempt(0x630, "65", null, Setting: 0x620));

        Assert.Matches(@"^14:32:01\.0  write    0x630\s+mic_monitoring\s+65$", Section(Written(recording), "During")[0]);
    }

    [Fact]
    public void ALoudnessWriteIsKeptByName()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        recording.Wrote(Start.AddSeconds(1), new WriteAttempt(0, "-6 dB", null, Name: "loudness_level"));

        Assert.Matches(@"^14:32:01\.0  write\s+loudness_level\s+-6 dB$", Section(Written(recording), "During")[0]);
    }

    [Fact]
    public void ASlotThatGaveNoAnswerIsNotCalledEmpty()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));

        string text = Written(recording);

        Assert.Contains("  1  no answer", text, StringComparison.Ordinal);
        Assert.DoesNotContain("  1  empty", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ASlotThatDidNotParseIsNotCalledEmpty()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()) with { Transmitters = [Transmitters.Describe(3, Json("\"garbled\""))] });

        string text = Written(recording);

        Assert.Contains("  3  did not parse", text, StringComparison.Ordinal);
        Assert.DoesNotContain("  3  empty", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALevelIsNotedOnlyWhenItChanges()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        var device = Sound.Devices[0];
        SoundSurvey With(SoundDevice now) => Sound with { Devices = [now] };

        recording.Sampled(Start.AddSeconds(1), Sound);
        recording.Sampled(Start.AddSeconds(2), With(device with { Peak = 0.31f }));
        recording.Sampled(Start.AddSeconds(3), With(device with { Percent = 46 }));
        recording.Sampled(Start.AddSeconds(4), With(device with { Percent = 46, Peak = 0 }));
        recording.Sampled(Start.AddSeconds(5), With(device with { Percent = 46, Peak = 0 }));
        recording.Sampled(Start.AddSeconds(6), Sound with { Devices = [] });

        string[] during = Section(Written(recording), "During");

        Assert.Equal(4, during.Length);
        Assert.Contains("45%  peak 0.120", during[0], StringComparison.Ordinal);
        Assert.Contains("46%  peak 0.120", during[1], StringComparison.Ordinal);
        Assert.Contains("46%  peak 0.000", during[2], StringComparison.Ordinal);
        Assert.Equal("14:32:06.0  sound    output Headset (Charging Dock) [Charging Dock 229B]  no longer active", during[3]);
    }

    [Fact]
    public void TwoDevicesWithOneNameAreEachNotedOnlyWhenTheirOwnLevelChanges()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        var first = Sound.Devices[0];
        var second = first with { Percent = 70 };
        SoundSurvey With(SoundDevice one, SoundDevice two) => Sound with { Devices = [one, two] };

        recording.Sampled(Start.AddSeconds(1), With(first, second));
        recording.Sampled(Start.AddSeconds(2), With(first, second));
        recording.Sampled(Start.AddSeconds(3), With(first, second with { Percent = 71 }));
        recording.Sampled(Start.AddSeconds(4), With(first, second with { Percent = 71 }));

        string[] during = Section(Written(recording), "During");

        Assert.Equal(3, during.Length);
        Assert.Contains("45%", during[0], StringComparison.Ordinal);
        Assert.Contains("70%", during[1], StringComparison.Ordinal);
        Assert.Contains("71%", during[2], StringComparison.Ordinal);
    }

    [Fact]
    public void AnHourOfSteadyLevelsFitsWithRoomToSpare()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        var device = Sound.Devices[0];

        for (int second = 0; second < 3600; second++)
            recording.Sampled(Start.AddSeconds(second), Sound with { Devices = [device with { Peak = 0.1f + second % 7 / 100f }] });

        Assert.Single(Section(Written(recording), "During"));
    }

    [Fact]
    public void AMoveOfWindowsDefaultIsNoted()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        recording.Sampled(Start.AddSeconds(1), Sound with
        {
            Defaults = [new(true, "Multimedia", "Speakers (Realtek)", "")],
        });

        Assert.Contains(Section(Written(recording), "During"),
            l => l.Contains("default  output Multimedia     another device", StringComparison.Ordinal));
    }

    [Fact]
    public void ADefaultThatIsNotTheHeadsetIsNotNamed()
    {
        var other = Sound with { Defaults = [new(true, "Multimedia", "Sam's AirPods", "")] };
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values(), other));
        recording.Sampled(Start.AddSeconds(1), Sound);
        recording.Sampled(Start.AddSeconds(2), other);
        recording.Ended(At(Start.AddSeconds(3), Values(), other));

        string text = Written(recording);

        Assert.DoesNotContain("Sam", text, StringComparison.Ordinal);
        Assert.Contains("output Multimedia     another device", text, StringComparison.Ordinal);
        Assert.Contains("output Multimedia     Headset (Charging Dock)  [", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheEndSaysOnlyWhatChanged()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values(("610", "3"), ("620", "1"), ("630", "0"))));
        recording.Ended(At(Start.AddSeconds(70), Values(("610", "4"), ("620", "1"), ("640", "2"))));

        string text = Written(recording);
        string[] end = Section(text, "At the end");

        Assert.Contains("Ended: 2026-10-05 14:33:10, 1 min 10 s", text, StringComparison.Ordinal);
        Assert.Contains(end, l => l.Contains("0x610") && l.EndsWith("4  (was 3)", StringComparison.Ordinal));
        Assert.Contains(end, l => l.Contains("0x640") && l.EndsWith("(new)", StringComparison.Ordinal));
        Assert.Contains(end, l => l.Contains("0x630") && l.EndsWith("no longer reported", StringComparison.Ordinal));
        Assert.DoesNotContain(end, l => l.Contains("0x620", StringComparison.Ordinal));
    }

    [Fact]
    public void WhatCouldNotBeReadIsSaid()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values(), unread: ["headset values: the headset is not answering"]));
        recording.Failed(Start.AddSeconds(1), "Sound: no audio device available");

        string text = Written(recording);

        Assert.Contains("Could not read:\n  headset values: the headset is not answering",
            text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("failed   Sound: no audio device available", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailureThatRepeatsIsNotedOnceUntilItClears()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values()));
        recording.Failed(Start.AddSeconds(1), "Sound: this system cannot yet say where its sound is going");
        recording.Failed(Start.AddSeconds(2), "Sound: this system cannot yet say where its sound is going");
        recording.Sampled(Start.AddSeconds(3), Sound);
        recording.Failed(Start.AddSeconds(4), "Sound: this system cannot yet say where its sound is going");

        string[] during = Section(Written(recording), "During");

        Assert.Equal(["14:32:01.0", "14:32:03.0", "14:32:04.0"], during.Select(l => l[..10]));
    }

    [Fact]
    public void TheHeaderNamesTheSystem()
    {
        string text = Written(new Recording("Neap 0.2.1", "Linux 7.2.9-2-cachyos"));

        Assert.Contains("System: Linux 7.2.9-2-cachyos", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Windows:", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTimelineStopsGrowingAndSaysSo()
    {
        var recording = new Recording("Neap", "10");
        for (int i = 0; i < Recording.MostLines + 10; i++)
            recording.Failed(Start, $"nothing {i}");

        string[] during = Section(Written(recording), "During");

        Assert.Equal(Recording.MostLines + 1, during.Length);
        Assert.EndsWith($"the recording reached {Recording.MostLines} lines", during[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void TheLogIsIncluded()
    {
        var recording = new Recording("Neap", "10");

        Assert.Equal(["2026-10-05 14:31:58.2  headset: Connected via Charging Dock"], Section(Written(recording), "App log"));
    }

    [Fact]
    public void FindingsCountWhatTheHeadsetSaidAndWhatChangedByTheEnd()
    {
        var recording = new Recording("Neap", "10");
        recording.Began(At(Start, Values(("240", "76"), ("2a0", "45"))));
        recording.Heard(Start.AddSeconds(1), new DeviceEvent("UP", "3DT", Values(("510", "7"))));
        recording.Ended(At(Start.AddSeconds(2), Values(("240", "76"), ("2a0", "50"))));

        var findings = recording.Findings();

        Assert.Contains(Feature.ChatWheel, findings.Found);
        Assert.Equal([Feature.MasterVolume, Feature.ChatWheel], findings.Moved);
    }

    [Fact]
    public void OnlyARequestToSupportAnotherHeadsetCarriesTheFindings()
    {
        static Snapshot With(ushort product) => new(Start, "Quiet", [new HidDeviceInfo("", 0x10F5, product, 0xFF13, 64, 0, 64)],
            [], Values(("240", "76")), null, []);

        var known = new Recording("Neap", "10");
        known.Began(With(0x229B));
        var other = new Recording("Neap", "10");
        other.Began(With(0x2201));

        Assert.False(known.ForAnotherHeadset);
        Assert.DoesNotContain("found=", known.Issue().AbsoluteUri, StringComparison.Ordinal);
        Assert.True(other.ForAnotherHeadset);
        Assert.Contains("found=Found%3A%20Battery", other.Issue().AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public void PluggedInDevicesIncludeTheirUsbProductName()
    {
        var recording = new Recording("Neap", "Linux");
        recording.Began(new Snapshot(Start, "Connected",
            [new HidDeviceInfo("", 0x10F5, 0x224C, 0xFF13, 64, 0, 64, "Stealth 600 Gen 3")],
            [], Values(), null, []));

        string[] start = Section(Written(recording), "At the start");

        Assert.Contains(start, line => line.Contains("224C \"Stealth 600 Gen 3\", usage page ff13", StringComparison.Ordinal));
    }

    [Fact]
    public void GuidedStepsSkipsAndDiffsAreRecordedAndSentToTheIssueForm()
    {
        var recording = new Recording("Neap", "Windows 11");
        recording.Began(new Snapshot(Start, "Connected",
            [new HidDeviceInfo("", 0x10F5, 0x224C, 0xFF13, 64, 0, 64, "Stealth 600 Gen 3")],
            [], Values(("240", "80")), null, []));
        recording.MarkStep(Start.AddSeconds(1), "Volume wheel");
        recording.SkipStep(Start.AddSeconds(2), "Second wheel or dial");
        recording.SkipStep(Start.AddSeconds(2.5), "Mode button");
        recording.UnskipStep("Mode button");
        recording.NoteDiff(Start.AddSeconds(3), "SHH on", [new ValueDiff("800", "0", "1")]);
        recording.NoteDiff(Start.AddSeconds(4), "Nothing", []);

        string[] during = Section(Written(recording), "During");
        Assert.Contains(during, line => line.Contains("step     Volume wheel", StringComparison.Ordinal));
        Assert.Contains(during, line => line.Contains("skipped  Second wheel or dial", StringComparison.Ordinal));
        Assert.Contains(during, line => line.Contains("diff     SHH on: 0x800", StringComparison.Ordinal) && line.Contains("(was 0)", StringComparison.Ordinal));
        Assert.Contains(during, line => line.Contains("diff     Nothing: no headset values changed", StringComparison.Ordinal));
        string issue = recording.Issue().AbsoluteUri;
        Assert.Contains("skipped=Second%20wheel%20or%20dial", issue, StringComparison.Ordinal);
        Assert.DoesNotContain("Mode%20button", issue, StringComparison.Ordinal);
        Assert.Contains("headset=Stealth%20600%20Gen%203", issue, StringComparison.Ordinal);
        Assert.Contains("hardware=Stealth%20600%20Gen%203%20%28224C%29", issue, StringComparison.Ordinal);
    }

    [Fact]
    public void StatusChangesAreRecordedInOrderWithoutRepeating()
    {
        var recording = new Recording("Neap", "Linux");
        recording.Began(At(Start, Values()));
        recording.StatusChanged(Start.AddSeconds(1), "Connected via Charging Dock");
        recording.StatusChanged(Start.AddSeconds(2), "Quiet via Charging Dock");
        recording.StatusChanged(Start.AddSeconds(3), "Quiet via Charging Dock");
        recording.StatusChanged(Start.AddSeconds(4), "Connected via Charging Dock");

        string[] during = Section(Written(recording), "During");

        Assert.Equal(
            [
                "14:32:02.0  status   Quiet via Charging Dock",
                "14:32:04.0  status   Connected via Charging Dock",
            ],
            during);
    }

    /// <summary>The lines under one heading, up to the blank line before the next.</summary>
    private static string[] Section(string text, string heading) =>
        text.ReplaceLineEndings("\n").Split("\n")
            .SkipWhile(l => l != $"== {heading} ==").Skip(1)
            .TakeWhile(l => l.Length > 0).ToArray();
}
