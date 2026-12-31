using Neap.Core.Firmware;
using Neap.Core.Pretend;

namespace Neap.Core.Tests.Firmware;

public class FirmwareEditTests
{
    private static readonly FirmwareEdit Cycle = FirmwareEdit.NoiseCycle;
    private static readonly FirmwareEdit Light = FirmwareEdit.LightOffWhenDisconnected;
    private static readonly FirmwareEdit TransmitterLight = FirmwareEdit.TransmitterLightOffWhenDisconnected;
    private static readonly FirmwareEdit MuteLight = FirmwareEdit.TransmitterMuteLight;
    private static readonly IReadOnlyList<FirmwareEdit> Edits = FirmwareEdit.For(HeadsetModels.StealthProII);
    private const string Build = "4.107.703.0";

    private static HashSet<FirmwareEdit> Set(params FirmwareEdit[] edits) => [.. edits];

    private static EditReadiness Ready(
        bool connected = true, string? build = Build, int? battery = 80, bool swarm = false, bool transmitter = false) =>
        new(connected, build, battery, swarm, transmitter);

    // -- which edits, and whether they are on ----------------------------------

    [Fact]
    public void TheStealthProIIHasTheNoiseCycleAndBothLights() => Assert.Equal([Cycle, Light, TransmitterLight, MuteLight], Edits);

    // SHA-256 of the code as SP2Tools assembled and checked it, so a mistyped byte is caught here and not on a headset.
    [Fact]
    public void TheNoiseCyclesCodeIsByteForByteWhatSp2ToolsBuilt()
    {
        var code = Cycle.Changes[0];
        Assert.Equal(158, code.Active.Count);
        Assert.Equal(code.Active.Count, code.Factory.Count);
        Assert.Equal("005202A9DB97FF819E15CBCDE7C5C40BAB82D1E3789E7CEF9A7BD3554B1E0553",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData([.. code.Active])));
    }

    [Fact]
    public void AHeadsetWithTheNoiseCyclesOlderCodeReadsAsChangedAndIsWrittenOver()
    {
        // The noise cycle's code that sends no level: 108 bytes, with empty flash after it.
        byte[] older = Convert.FromHexString(
            "70B582B000240094019475206946E8F63DF840B3762001A9E8F638F818B3009B53B1019B322B03D264240125092606E0FF240025FF26" +
            "02E000240125FF26FF2C04D00194762001A9E8F6D0FD009575206946E4F69DFFFF2E02D03046DBF67CFA012002B070BD002002B070BD");
        var code = Cycle.Changes[0];
        byte[] held = [.. older, .. Enumerable.Repeat((byte)0xFF, code.Active.Count - older.Length)];
        var flash = new Dictionary<int, byte[]> { [code.Address] = held, [Cycle.Changes[1].Address] = [.. Cycle.Changes[1].Active] };
        Assert.Equal(EditStatus.Altered, Cycle.StatusIn(Build, flash));

        byte[] section = [.. held, .. Enumerable.Repeat((byte)0xFF, FirmwareEdit.SectorSize - held.Length)];
        byte[]? written = FirmwareEdit.Compose(code.Address, section, Set(Cycle), FirmwareEdit.FactorySections);
        Assert.NotNull(written);
        Assert.Equal(code.Active, written[..code.Active.Count]);
    }

    [Fact]
    public void AChangeAccountsForTheFactorysBytesAndTheEditsAndNothingElse()
    {
        var call = Cycle.Changes[1];
        Assert.True(call.Accounts([.. call.Factory]));
        Assert.True(call.Accounts([.. call.Active]));
        Assert.False(call.Accounts([0x00, 0x00, 0x00, 0x00]));
        Assert.False(call.Accounts([.. call.Active.Take(3)]));
    }

    // A whole section with each of the noise cycle's changes in it as the factory has it or as the edit does.
    private static byte[] Holding(int sector, bool on)
    {
        byte[] bytes = new byte[FirmwareEdit.SectorSize];
        foreach (var change in Cycle.Changes.Where(change => (change.Address & ~(FirmwareEdit.SectorSize - 1)) == sector))
            (on ? change.Active : change.Factory).ToArray().CopyTo(bytes, change.Address - sector);
        return bytes;
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    public void PuttingBackASectionIsRefusedOnlyWhenItLeavesACallToCodeThatIsNotThere(bool code, bool call, bool halfOn)
    {
        int codeSector = Cycle.Sectors[0], callSector = Cycle.Sectors[1];
        var after = new Dictionary<int, byte[]> { [codeSector] = Holding(codeSector, code), [callSector] = Holding(callSector, call) };
        Assert.Equal(halfOn ? Cycle : null, FirmwareEdit.LeftHalfOn(after));
    }

    [Fact]
    public void ASectionSaysWhetherItHoldsTheEditOrTheFactorysBytes()
    {
        int callSector = Cycle.Sectors[1];
        Assert.True(Cycle.HeldIn(callSector, Holding(callSector, true)));
        Assert.False(Cycle.HeldIn(callSector, Holding(callSector, false)));
        Assert.Null(Cycle.HeldIn(callSector, new byte[FirmwareEdit.SectorSize]));
        Assert.Null(Light.HeldIn(callSector, Holding(callSector, true)));
        Assert.Null(Cycle.HeldIn(callSector, []));
    }

    [Fact]
    public void AnEditWhoseSectionsAreNotAllKnownIsNotJudged() =>
        Assert.Null(FirmwareEdit.LeftHalfOn(new Dictionary<int, byte[]> { [Cycle.Sectors[1]] = Holding(Cycle.Sectors[1], true) }));

    [Fact]
    public void TheAtlasAirHasNoEdits() => Assert.Empty(FirmwareEdit.For(HeadsetModels.AtlasAir));

    [Fact]
    public void AnUnknownHeadsetHasNoEdits() => Assert.Empty(FirmwareEdit.For(null));

    [Fact]
    public void EditsAreOfferedForTheStealthProIIAlone()
    {
        Assert.Equal(OperatingSystem.IsWindows(), FirmwareEdit.Offered(HeadsetModels.StealthProII));
        Assert.False(FirmwareEdit.Offered(HeadsetModels.AtlasAir));
        Assert.False(FirmwareEdit.Offered(null));
    }

    [Fact]
    public void EverySectionStartsOnASectionBoundary() =>
        Assert.All(FirmwareEdit.All.SelectMany(edit => edit.Sectors), sector => Assert.Equal(0, sector % FirmwareEdit.SectorSize));

    // -- read live from the flash ---------------------------------------------

    private static Dictionary<int, byte[]> Flash(params (FlashChange Change, bool Active)[] read) =>
        read.ToDictionary(r => r.Change.Address, r => (r.Active ? r.Change.Active : r.Change.Factory).ToArray());

    private static FlashChange CycleCode => Cycle.Changes[0];
    private static FlashChange CycleCall => Cycle.Changes[1];

    [Fact]
    public void EveryChangeLiesInASectionItsEditListsAndKeepsItsLength() =>
        Assert.All(FirmwareEdit.All.SelectMany(edit => edit.Changes.Select(change => (edit, change))), pair =>
        {
            Assert.Contains(pair.change.Address & ~(FirmwareEdit.SectorSize - 1), pair.edit.Sectors);
            Assert.Equal(pair.change.Factory.Count, pair.change.Active.Count);
        });

    [Fact]
    public void FactoryBytesEverywhereIsOff() =>
        Assert.Equal(EditStatus.NotInstalled, Cycle.StatusIn(Build, Flash((CycleCode, false), (CycleCall, false))));

    [Fact]
    public void TheEditsBytesEverywhereIsOn() =>
        Assert.Equal(EditStatus.Installed, Cycle.StatusIn(Build, Flash((CycleCode, true), (CycleCall, true))));

    [Fact]
    public void NewCodeThatNothingCallsIsOff() =>
        Assert.Equal(EditStatus.NotInstalled, Cycle.StatusIn(Build, Flash((CycleCode, true), (CycleCall, false))));

    [Fact]
    public void ACallToCodeThatIsNotThereIsAltered() =>
        Assert.Equal(EditStatus.Altered, Cycle.StatusIn(Build, Flash((CycleCode, false), (CycleCall, true))));

    [Fact]
    public void BytesThatAreNeitherAreAltered()
    {
        var flash = Flash((CycleCode, true), (CycleCall, true));
        flash[CycleCall.Address] = [1, 2, 3, 4];
        Assert.Equal(EditStatus.Altered, Cycle.StatusIn(Build, flash));
    }

    [Fact]
    public void APlaceNotReadLeavesTheStatusUnknown() =>
        Assert.Equal(EditStatus.Unknown, Cycle.StatusIn(Build, Flash((CycleCode, true))));

    [Fact]
    public void FlashThatCouldNotBeReadLeavesTheStatusUnknown() =>
        Assert.Equal(EditStatus.Unknown, Cycle.StatusIn(Build, null));

    [Fact]
    public void AnotherBuildDoesNotFitWhateverTheFlashHolds() =>
        Assert.Equal(EditStatus.DoesNotFit, Cycle.StatusIn("4.108.0.0", Flash((CycleCode, true), (CycleCall, true))));

    [Fact]
    public void TheFlashListsTheEditsOn() =>
        Assert.Equal(Set(Light), FirmwareEdit.InstalledIn(Edits, Build,
            Flash((CycleCode, false), (CycleCall, false), (Light.Changes[0], true),
                (TransmitterLight.Changes[0], false), (TransmitterLight.Changes[1], false),
                (MuteLight.Changes[0], false))));

    [Fact]
    public void AnAlteredEditLeavesWhatIsOnUnknown() =>
        Assert.Null(FirmwareEdit.InstalledIn(Edits, Build,
            Flash((CycleCode, false), (CycleCall, true), (Light.Changes[0], true),
                (TransmitterLight.Changes[0], false), (TransmitterLight.Changes[1], false),
                (MuteLight.Changes[0], false))));

    [Fact]
    public void MultiChoiceMuteLightTracksEachOptionAndComposesIt()
    {
        var flash = new PretendFlash();
        int sector = MuteLight.Sectors[0];
        var choices = new Dictionary<FirmwareEdit, string> { [MuteLight] = "steady_orange" };
        byte[]? orange = FirmwareEdit.Compose(sector, flash.Read(sector), Set(MuteLight), flash.FactorySections, choices);
        Assert.NotNull(orange);
        Assert.Equal(Convert.FromHexString("010600000000"), orange[0x26..0x2C]);

        var read = FirmwareEdit.FlashFrom([MuteLight], new Dictionary<int, byte[]> { [sector] = orange }, null);
        Assert.Equal(EditStatus.Installed, MuteLight.StatusIn(Build, read));
        Assert.Equal("steady_orange", MuteLight.ChoiceIn(Build, read)?.Id);

        // Changing from steady_orange to off produces a plan with 1 transmitter session.
        var switchPlan = FirmwareEdit.Plan([MuteLight], Set(MuteLight), Set(MuteLight),
            new Dictionary<FirmwareEdit, string> { [MuteLight] = "off" },
            new Dictionary<FirmwareEdit, string> { [MuteLight] = "steady_orange" });
        Assert.Equal([MuteLight], switchPlan.Changing);
        Assert.Equal(1, switchPlan.Sessions);

        // Same choice produces no changes.
        var samePlan = FirmwareEdit.Plan([MuteLight], Set(MuteLight), Set(MuteLight), choices, choices);
        Assert.True(samePlan.Nothing);
    }

    [Fact]
    public void KnownInstalledKeepsConfirmedEditsEvenWhenAnotherIsUnknown()
    {
        var flash = Flash((Light.Changes[0], true));
        Assert.Null(FirmwareEdit.InstalledIn(Edits, Build, flash));
        Assert.Equal(Set(Light), FirmwareEdit.KnownInstalledIn(Edits, Build, flash));
    }

    [Fact]
    public void SwarmProcessesAreRecognisedByPrefix()
    {
        Assert.True(FirmwareEdit.IsSwarm("Turtle Beach Swarm II"));
        Assert.True(FirmwareEdit.IsSwarm("turtle beach device service"));
        Assert.False(FirmwareEdit.IsSwarm("Discord"));
    }

    // -- what a section is written as -------------------------------------------

    private const int CodeSector = 0x08349000;

    private static byte[] Empty() => Enumerable.Repeat((byte)0xFF, FirmwareEdit.SectorSize).ToArray();

    private static byte[] WithCode()
    {
        byte[] section = Empty();
        CycleCode.Active.ToArray().CopyTo(section, 0);
        return section;
    }

    [Fact]
    public void TickingAnEditPutsItsBytesInAndLeavesTheRestAsHeld() =>
        Assert.Equal(WithCode(), FirmwareEdit.Compose(CodeSector, Empty(), Set(Cycle), FirmwareEdit.FactorySections));

    [Fact]
    public void UntickingAnEditPutsTheFactoryBytesBack() =>
        Assert.Equal(Empty(), FirmwareEdit.Compose(CodeSector, WithCode(), Set(), FirmwareEdit.FactorySections));

    [Fact]
    public void ASectionHoldingSomethingUnknownIsNotWritten()
    {
        byte[] held = Empty();
        held[0x800] = 0;
        Assert.Null(FirmwareEdit.Compose(CodeSector, held, Set(Cycle), FirmwareEdit.FactorySections));
    }

    [Fact]
    public void ASectionHoldingUnknownBytesInAnEditSlotIsNotAKnownBackup()
    {
        byte[] held = Empty();
        held[0] = 0xDE;
        held[1] = 0xAD;
        held[2] = 0xBE;
        held[3] = 0xEF;
        Assert.False(FirmwareEdit.IsKnownSection(CodeSector, held, FirmwareEdit.FactorySections));
        Assert.True(FirmwareEdit.IsKnownSection(CodeSector, Empty(), FirmwareEdit.FactorySections));
        Assert.True(FirmwareEdit.IsKnownSection(CodeSector, WithCode(), FirmwareEdit.FactorySections));
    }

    [Fact]
    public void APartSectionIsNotWritten() => Assert.Null(FirmwareEdit.Compose(CodeSector, Empty().AsSpan(0, 16), Set(Cycle), FirmwareEdit.FactorySections));

    [Fact]
    public void ASectionNoEditTouchesIsNotWritten() => Assert.Null(FirmwareEdit.Compose(0x08100000, Empty(), Set(Cycle), FirmwareEdit.FactorySections));

    // -- the plan ---------------------------------------------------------------

    [Fact]
    public void WantingWhatIsOnWritesNothing() =>
        Assert.True(FirmwareEdit.Plan(Edits, Set(Cycle), Set(Cycle)).Nothing);

    [Fact]
    public void TickingAnEditWritesOnlyItsSections()
    {
        var plan = FirmwareEdit.Plan(Edits, Set(Cycle, Light), Set(Cycle));
        Assert.Equal([Light], plan.Changing);
        Assert.Equal([0x082F9000], plan.Sectors);
        Assert.Equal(1, plan.Sessions);
    }

    [Fact]
    public void TwoSectionsGoInOneSession()
    {
        var plan = FirmwareEdit.Plan(Edits, Set(Cycle), Set());
        Assert.Equal(2, plan.Sectors.Count);
        Assert.Equal(1, plan.Sessions);
    }

    [Fact]
    public void PuttingTheCycleOnWritesItsCodeBeforeTheCallThatReachesIt() =>
        Assert.Equal([0x08349000, 0x08232000], FirmwareEdit.Plan(Edits, Set(Cycle), Set()).Sectors);

    [Fact]
    public void TakingTheCycleOffPutsTheCallBackBeforeItsCode() =>
        Assert.Equal([0x08232000, 0x08349000], FirmwareEdit.Plan(Edits, Set(), Set(Cycle)).Sectors);

    [Fact]
    public void EditsComingOffAreWrittenBeforeEditsGoingOn() =>
        Assert.Equal([0x082F9000, 0x08349000, 0x08232000], FirmwareEdit.Plan(Edits, Set(Cycle), Set(Light)).Sectors);

    [Fact]
    public void ThreeSectionsTakeTwoSessions()
    {
        var plan = FirmwareEdit.Plan(Edits, Set(Cycle, Light), Set());
        Assert.Equal(3, plan.Sectors.Count);
        Assert.Equal(2, plan.Sessions);
        var sessions = FirmwareEdit.Sessions(plan);
        Assert.Equal(2, sessions.Count);
        Assert.Equal(EditTarget.Headset, sessions[0].Target);
        Assert.Equal([0x08349000, 0x08232000], sessions[0].Sectors);
        Assert.Equal(EditTarget.Headset, sessions[1].Target);
        Assert.Equal([0x082F9000], sessions[1].Sectors);
    }

    [Fact]
    public void HeadsetAndTransmitterSectionsNeverShareASession()
    {
        var plan = FirmwareEdit.Plan(Edits, Set(Light, TransmitterLight), Set());
        Assert.Equal(2, plan.Sectors.Count);
        Assert.Equal(2, plan.Sessions);
        var sessions = FirmwareEdit.Sessions(plan);
        Assert.Equal(2, sessions.Count);
        Assert.Equal(EditTarget.Headset, sessions[0].Target);
        Assert.Equal([0x082F9000], sessions[0].Sectors);
        Assert.Equal(EditTarget.Transmitter, sessions[1].Target);
        Assert.Equal([0x08203000], sessions[1].Sectors);
    }

    [Fact]
    public void TransmitterOnlyEditNeedsNoBatteryAndAllowsHeadsetOff()
    {
        Assert.Empty(FirmwareEdit.Blockers([TransmitterLight], Ready(connected: false, battery: null, transmitter: true)));
        Assert.Empty(FirmwareEdit.Blockers([TransmitterLight], Ready(connected: true, battery: 10)));
        Assert.Equal([EditBlocker.NotConnected],
            FirmwareEdit.Blockers([TransmitterLight], Ready(connected: false, build: null, battery: null, transmitter: false)));
        Assert.Contains(EditBlocker.SwarmRunning,
            FirmwareEdit.Blockers([TransmitterLight], Ready(connected: false, battery: null, swarm: true, transmitter: true)));
    }

    [Fact]
    public void UntickingEverythingRestoresStock()
    {
        var plan = FirmwareEdit.Plan(Edits, Set(), Set(Cycle, Light, TransmitterLight, MuteLight));
        Assert.Equal([Cycle, Light, TransmitterLight, MuteLight], plan.Changing);
        Assert.Equal(5, plan.Sectors.Count);
        Assert.Equal(3, plan.Sessions);
    }

    [Fact]
    public void WithWhatIsOnUnknownEverySectionIsReadAndOnlyWhatDiffersWritten()
    {
        var plan = FirmwareEdit.Plan(Edits, Set(Light), installed: null);
        Assert.True(plan.UpToSectors);
        Assert.Equal(5, plan.Sectors.Count);
        Assert.Equal(3, plan.Sessions);
    }

    // -- before writing ---------------------------------------------------------

    [Fact]
    public void AReadyHeadsetHasNothingInTheWay() => Assert.Empty(FirmwareEdit.Blockers([Cycle], Ready()));

    [Fact]
    public void AHeadsetOutOfReachIsTheOnlyThingSaid() =>
        Assert.Equal([EditBlocker.NotConnected], FirmwareEdit.Blockers([Cycle], Ready(connected: false, build: null, battery: null, swarm: true)));

    [Fact]
    public void EverythingInTheWayIsSaidAtOnce() =>
        Assert.Equal(
            [EditBlocker.DoesNotFit, EditBlocker.LowBattery, EditBlocker.SwarmRunning],
            FirmwareEdit.Blockers([Cycle], Ready(build: "4.108.0.0", battery: 20, swarm: true)));

    [Theory]
    [InlineData(49, true)]
    [InlineData(50, false)]
    public void TheBatteryMustBeAtLeastHalfFull(int battery, bool blocked) =>
        Assert.Equal(blocked, FirmwareEdit.Blockers([Cycle], Ready(battery: battery)).Contains(EditBlocker.LowBattery));

    [Fact]
    public void ABatteryNotYetReportedStopsTheWriteAndIsSaidApartFromALowOne()
    {
        var blockers = FirmwareEdit.Blockers([Cycle], Ready(battery: null));
        Assert.Contains(EditBlocker.BatteryUnknown, blockers);
        Assert.DoesNotContain(EditBlocker.LowBattery, blockers);
    }

    [Fact]
    public void TheStepsRunAsTheSpecSetsThemOut() =>
        Assert.Equal(
            [EditStep.Check, EditStep.Plug, EditStep.Connect, EditStep.Backup, EditStep.Write],
            FirmwareEdit.Steps);

    [Theory]
    [InlineData("Turtle Beach Swarm II", true)]
    [InlineData("Turtle Beach Device Service", true)]
    [InlineData("turtle beach swarm ii updater", true)]
    [InlineData("Neap.Desktop", false)]
    [InlineData("Discord", false)]
    public void AnyOfSwarmIIsProgramsCountsAsSwarmRunning(string program, bool swarm) =>
        Assert.Equal(swarm, FirmwareEdit.SwarmIn(["explorer", program]));

    [Theory]
    [InlineData(true, new[] { EditStatus.Installed, EditStatus.Unknown }, true)]
    [InlineData(true, new[] { EditStatus.Installed, EditStatus.NotInstalled }, false)]
    [InlineData(true, new[] { EditStatus.DoesNotFit, EditStatus.Altered }, false)]
    [InlineData(false, new[] { EditStatus.Unknown, EditStatus.Unknown }, false)]
    public void CheckAgainIsOfferedOnlyForAnUnknownStateOnAConnectedHeadset(bool connected, EditStatus[] statuses, bool offered) =>
        Assert.Equal(offered, FirmwareEdit.OffersCheckAgain(statuses, connected));

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(30, 45)]
    [InlineData(60, 90)]
    [InlineData(150, 90)]
    public void TheWriteBarKeepsTimeWithTheUsualMinuteAndStopsShortOfFull(int seconds, int shown) =>
        Assert.Equal(shown, FirmwareEdit.WriteShown(TimeSpan.FromSeconds(seconds)));

    // -- each edit's state from the sections read back ------------------------

    private static byte[] Section(int sector, params FlashChange[] active)
    {
        var bytes = new byte[FirmwareEdit.SectorSize];
        foreach (var change in Edits.SelectMany(edit => edit.Changes).Where(change => (change.Address & ~(FirmwareEdit.SectorSize - 1)) == sector))
            (active.Contains(change) ? change.Active : change.Factory).ToArray().CopyTo(bytes, change.Address - sector);
        return bytes;
    }

    private static int SectorOf(FlashChange change) => change.Address & ~(FirmwareEdit.SectorSize - 1);

    [Fact]
    public void ASectionReadBackGivesTheStateOfTheEditInIt()
    {
        var light = Light.Changes[0];
        var flash = FirmwareEdit.FlashFrom(Edits, new Dictionary<int, byte[]> { [SectorOf(light)] = Section(SectorOf(light), light) }, null);
        Assert.Equal(EditStatus.Installed, Light.StatusIn(Build, flash));
        Assert.Equal(EditStatus.Unknown, Cycle.StatusIn(Build, flash));
    }

    [Fact]
    public void ASectionReadBackReplacesWhatWasKnownOfItAndKeepsTheRest()
    {
        var light = Light.Changes[0];
        var before = Flash((CycleCode, true), (CycleCall, true), (light, true));
        var flash = FirmwareEdit.FlashFrom(Edits, new Dictionary<int, byte[]> { [SectorOf(light)] = Section(SectorOf(light)) }, before);
        Assert.Equal(EditStatus.NotInstalled, Light.StatusIn(Build, flash));
        Assert.Equal(EditStatus.Installed, Cycle.StatusIn(Build, flash));
    }

    [Fact]
    public void EverySectionReadBackGivesEveryEditsState()
    {
        var sections = Edits.SelectMany(edit => edit.Sectors).Distinct()
            .ToDictionary(sector => sector, sector => Section(sector, CycleCode, CycleCall));
        var flash = FirmwareEdit.FlashFrom(Edits, sections, null);
        Assert.Equal(Set(Cycle), FirmwareEdit.InstalledIn(Edits, Build, flash));
    }

    // -- a read back is believed only after a differing word is read again -----

    private static readonly byte[] Written = [.. Enumerable.Range(0, 64).Select(i => (byte)(i + 1))];

    private static byte[] WithWord(byte[] bytes, int word, params byte[] value)
    {
        var copy = bytes.ToArray();
        value.CopyTo(copy, word * FlashRead.WordSize);
        return copy;
    }

    [Fact]
    public void AReadBackThatMatchesIsNotReadAgain()
    {
        int reads = 0;
        Assert.Null(FlashRead.FirstDifference(0x1000, Written, Written, _ => { reads++; return null; }));
        Assert.Equal(0, reads);
    }

    [Fact]
    public void AWordWithItsLastBytesZeroedThatReadsRightAgainIsNoDifference()
    {
        // As seen over the cable on 3 November 2026: 5F494E20 read once as 5F490000.
        var read = WithWord(Written, 3, Written[12], Written[13], 0, 0);
        Assert.Null(FlashRead.FirstDifference(0x1000, Written, read, at => Written[(at - 0x1000)..(at - 0x1000 + 4)]));
    }

    [Fact]
    public void AWordThatNeverReadsAsWrittenIsTheDifference()
    {
        var read = WithWord(Written, 5, 9, 9, 9, 9);
        Assert.Equal(0x1000 + 5 * FlashRead.WordSize,
            FlashRead.FirstDifference(0x1000, Written, read, _ => [9, 9, 9, 9]));
    }

    [Fact]
    public void AWordThatGivesNoReplyWhenReadAgainIsTheDifference() =>
        Assert.Equal(0x1000, FlashRead.FirstDifference(0x1000, Written, WithWord(Written, 0, 0, 0, 0, 0), _ => null));

    [Fact]
    public void NoSectionReadAndNothingKnownBeforeIsNothingKnown() =>
        Assert.Null(FirmwareEdit.FlashFrom(Edits, new Dictionary<int, byte[]>(), null));
}
