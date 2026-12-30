using System.Text.Json;
using Neap.Core.Diagnostics;
using Neap.Core.Protocol;
using Neap.Core.Settings;

namespace Neap.Core.Tests;

public class HeadsetModelsTests
{
    [Theory]
    [InlineData("229B", "Stealth Pro II")]
    [InlineData("2289", "Stealth Pro II")]
    public void HardwareIsKnownAsItsHeadset(string product, string name) =>
        Assert.Equal(name, HeadsetModels.Of(product)?.Name);

    [Fact]
    public void HardwareNeapDoesNotKnowBelongsToNoHeadset() =>
        Assert.Null(HeadsetModels.Of(0x1234));

    [Fact]
    public void TheStealthProIIsSettingsAreChangedAndAnUnknownHeadsetsAreNot()
    {
        Assert.True(HeadsetModels.StealthProII.Writable);
        Assert.False(HeadsetModels.Of(0x1234) is { Writable: true });
    }

    [Fact]
    public void TheAtlasAirIsKnownByItsTransmitterHeadsetAndSound()
    {
        Assert.Same(HeadsetModels.AtlasAir, HeadsetModels.Of("225E"));
        Assert.Same(HeadsetModels.AtlasAir, HeadsetModels.Of("2260"));
        Assert.Equal(Transmitters.Piece.Transmitter, Transmitters.PieceOf("225E"));
        Assert.True(HeadsetModels.SoundMatches("Speakers (Atlas Air)"));
    }

    [Fact]
    public void NoProductIdBelongsToTwoHeadsets() =>
        Assert.Equal(
            HeadsetModels.All.Sum(model => model.Hardware.Count),
            HeadsetModels.All.SelectMany(model => model.Hardware.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    [Fact]
    public void TheAtlasAirShowsNothingItsSupportPagesSayItLacks()
    {
        Assert.DoesNotContain(Feature.ChatWheel, HeadsetModels.AtlasAir.Features);
        Assert.DoesNotContain(Feature.NoiseControl, HeadsetModels.AtlasAir.Features);
        Assert.DoesNotContain(Feature.ModeButton, HeadsetModels.AtlasAir.Features);
        Assert.DoesNotContain(Feature.LowerDial, HeadsetModels.AtlasAir.Features);
        Assert.DoesNotContain(Feature.AiNoiseReduction, HeadsetModels.AtlasAir.Features);
        Assert.False(HeadsetModels.AtlasAir.CrossPlay);
    }

    [Fact]
    public void WhatItHasButNeapCannotReadIsOfferedUnread()
    {
        Assert.True(HeadsetModels.Unread(HeadsetModels.AtlasAir, "noise_gate_threshold"));
        Assert.False(HeadsetModels.Unread(HeadsetModels.AtlasAir, "superhuman_hearing"));
        Assert.False(HeadsetModels.Unread(HeadsetModels.AtlasAir, "voice_prompt_volume"));
        Assert.False(HeadsetModels.Unread(HeadsetModels.AtlasAir, "eq_band_1"));
        Assert.False(HeadsetModels.Unread(HeadsetModels.StealthProII, "superhuman_hearing"));
        Assert.False(HeadsetModels.Unread(null, "superhuman_hearing"));
    }

    [Fact]
    public void EveryUnreadFunctionIsOneTheHeadsetHas() =>
        Assert.All(HeadsetModels.All, model => Assert.Subset(model.Features.ToHashSet(), model.Unread.ToHashSet()));

    [Fact]
    public void TheAtlasAirListsItsOwnButtons() =>
        Assert.Equal(
            [FixedControl.VolumeWheel, FixedControl.FlipToMute, FixedControl.QuickSwitch, FixedControl.BluetoothCallButton],
            HeadsetModels.AtlasAir.Controls);

    [Fact]
    public void BeforeAHeadsetIsKnownTheStealthProIIsButtonsAreListed() =>
        Assert.Equal(HeadsetModels.StealthProII.Controls, HeadsetModels.ControlsOf(null));

    [Theory]
    [InlineData("superhuman_hearing", true)]
    [InlineData("noise_gate_threshold", true)]
    [InlineData("mode_button_function", false)]
    [InlineData("dial_function", false)]
    [InlineData("wake_on_motion", false)]
    [InlineData("eq_band_1", true)]
    [InlineData("mic_monitoring", true)]
    [InlineData("ai_noise_reduction", false)]
    [InlineData("firmware_version", true)]
    public void AnAtlasAirShowsOnlyTheSettingsOfItsFunctions(string setting, bool shown) =>
        Assert.Equal(shown, HeadsetModels.Shows(HeadsetModels.AtlasAir, setting));

    [Theory]
    [InlineData("Stealth Pro II", 0x2A0)]
    [InlineData("Atlas Air", 0x260)]
    public void EachHeadsetKeepsItsCopyOfTheSystemVolumeUnderItsOwnKey(string name, int key) =>
        Assert.Equal(key, HeadsetModels.VolumeKeyOf(new[] { HeadsetModels.StealthProII, HeadsetModels.AtlasAir }.Single(model => model.Name == name)));

    [Fact]
    public void BeforeAHeadsetIsKnownItsVolumeIsTheStealthProIIs() =>
        Assert.Equal(0x2A0, HeadsetModels.VolumeKeyOf(null));

    [Fact]
    public void BeforeAHeadsetIsKnownEverythingIsShown() =>
        Assert.True(HeadsetModels.Shows(null, "superhuman_hearing"));

    [Theory]
    [InlineData("Speakers (Stealth Pro II Xbox Headset)", true)]
    [InlineData("Speakers (Realtek(R) Audio)", false)]
    [InlineData("Headset Chat (Turtle Beach) (Virtual Audio Device)", false)]
    public void EveryKnownHeadsetsSoundIsFoundByName(string name, bool headset) =>
        Assert.Equal(headset, HeadsetModels.SoundMatches(name));

    [Fact]
    public void TheSoundNamesLookedForCoverEveryKnownHeadset() =>
        Assert.All(HeadsetModels.All, model =>
            Assert.True(HeadsetModels.SoundMatches(model.SoundName)));

    [Fact]
    public void TheAtlasAirIsWrittenToItsOwnKeysAndTheStealthProIIToTheStandardOnes()
    {
        Assert.Equal(0x820, HeadsetModels.KeyOnHeadset(HeadsetModels.AtlasAir, 0x740));
        Assert.Equal(0xC00, HeadsetModels.KeyOnHeadset(HeadsetModels.AtlasAir, 0x2D0));
        Assert.Equal(0x630, HeadsetModels.KeyOnHeadset(HeadsetModels.AtlasAir, 0x620));
        Assert.Equal(0x430, HeadsetModels.KeyOnHeadset(HeadsetModels.AtlasAir, 0x401));
        Assert.Equal(0x740, HeadsetModels.KeyOnHeadset(HeadsetModels.StealthProII, 0x740));
        Assert.Equal(0x740, HeadsetModels.KeyOnHeadset(null, 0x740));
    }

    [Fact]
    public void TheAtlasAirsReadingsMoveToTheStandardKeysAndItsStandardOnesAreDropped()
    {
        var reported = new Dictionary<string, JsonElement>
        {
            ["800"] = JsonSerializer.SerializeToElement(1),
            ["820"] = JsonSerializer.SerializeToElement(60),
            ["730"] = JsonSerializer.SerializeToElement(2),
            ["240"] = JsonSerializer.SerializeToElement(34),
        };

        var standard = HeadsetModels.AtStandardKeys(HeadsetModels.AtlasAir, reported);

        Assert.Equal(1, standard["720"].GetInt32());
        Assert.Equal(60, standard["740"].GetInt32());
        Assert.False(standard.ContainsKey("730"));
        Assert.Equal(34, standard["240"].GetInt32());
    }

    [Fact]
    public void ReadingsFromOtherHeadsetsAreLeftAlone()
    {
        var reported = new Dictionary<string, JsonElement> { ["740"] = JsonSerializer.SerializeToElement(9) };

        Assert.Same(reported, HeadsetModels.AtStandardKeys(HeadsetModels.StealthProII, reported));
        Assert.Same(reported, HeadsetModels.AtStandardKeys(null, reported));
    }

    [Fact]
    public void EveryKeyTheAtlasAirKeepsElsewhereIsInTheRegistryAndItsGroupCanBeAsked()
    {
        Assert.All(HeadsetModels.AtlasAir.OwnKeys.Values, key => Assert.True(Registry.ByKey[key].Writable));
        Assert.All(HeadsetModels.AtlasAir.ExtraCategories, group => Assert.True(Verbs.Readers.ContainsKey(group)));
    }

    [Theory]
    [InlineData(0x620, 0x620)] // mic monitoring, kept at a switch's key, is checked as a level
    [InlineData(0x2D0, 0xC00)] // voice prompts, against its own 0 to 15
    [InlineData(0x401, 0x430)] // the transmitter light
    public void TheAtlasAirsWritesAreCheckedAgainstTheRangeItsControlsOffer(int key, int checkedAs) =>
        Assert.Equal(checkedAs, HeadsetModels.CheckedAs(HeadsetModels.AtlasAir, key));

    [Fact]
    public void TheStealthProIIsWritesAreCheckedAgainstTheirOwnKeys()
    {
        Assert.Equal(0x630, HeadsetModels.CheckedAs(HeadsetModels.StealthProII, 0x630));
        Assert.Equal(0x620, HeadsetModels.CheckedAs(null, 0x620));
    }

    [Fact]
    public void OnlyTheStealthProIIHasTheLoudnessBoost() =>
        Assert.Equal(["Stealth Pro II"], HeadsetModels.All.Where(m => m.HasLoudnessBoost).Select(m => m.Name));

    [Fact]
    public void OnlyTheAtlasAirTurnsHearingOffWithTheEqualiser()
    {
        Assert.Equal("SHH", HeadsetModels.AtlasAir.HearingOffAfterEqualiser);
        Assert.Null(HeadsetModels.StealthProII.HearingOffAfterEqualiser);
    }

    [Theory]
    [InlineData(0x1210, true)]
    [InlineData(0x12B0, true)]
    [InlineData(0x13C0, true)]
    [InlineData(0x14C0, true)]
    [InlineData(0x800, false)]
    [InlineData(0x1600, false)]
    public void TheEqualisersKeysAreTheirPresetsBandsAndSaving(int key, bool equaliser) =>
        Assert.Equal(equaliser, HeadsetModel.IsEqualiserKey(key));

    [Fact]
    public void TheAtlasAirIsNotAskedForGroupsItsFirmwareDoesNotServe()
    {
        var atlas = HeadsetModels.CategoriesOf(HeadsetModels.AtlasAir).ToList();
        Assert.DoesNotContain("SAF", atlas);
        Assert.DoesNotContain("3DT", atlas);
        Assert.Contains("NG", atlas);
        Assert.Contains("Mic", atlas);

        var stealth = HeadsetModels.CategoriesOf(HeadsetModels.StealthProII).ToList();
        Assert.Contains("SAF", stealth);
        Assert.Contains("3DT", stealth);
        Assert.Equal(Verbs.SettingCategories, HeadsetModels.CategoriesOf(null));
    }

    [Fact]
    public void OnlyTheAtlasAirsMonitoringIsReadBack()
    {
        Assert.True(HeadsetModels.AtlasAir.ReadsMonitoringBack);
        Assert.False(HeadsetModels.StealthProII.ReadsMonitoringBack);
    }

    [Fact]
    public void OnlyTheAtlasAirsLightIsReadFromItsTransmitter()
    {
        Assert.Equal(0x430, HeadsetModels.AtlasAir.LightReadFromTransmitter);
        Assert.Null(HeadsetModels.StealthProII.LightReadFromTransmitter);
    }

    public static IEnumerable<object[]> ModelNames =>
        HeadsetModels.All.Select(model => new object[] { model.Name });

    /// <summary>
    /// Every model is fully wired: the settings its functions read, its
    /// relocated keys and its volume key are all in the registry, and its extra
    /// groups can be asked. This holds a new headset to the same wiring as the
    /// two here, so a gap shows as a failing test rather than a blank control.
    /// </summary>
    [Theory]
    [MemberData(nameof(ModelNames))]
    public void EveryModelIsFullyWired(string name)
    {
        var model = HeadsetModels.All.Single(m => m.Name == name);

        foreach (var feature in model.Features)
            foreach (string setting in HeadsetCheck.Needs[feature])
                Assert.True(Registry.ByName.ContainsKey(setting),
                    $"{name}: {feature} reads '{setting}', which the registry does not have");

        foreach (int key in model.OwnKeys.Values)
            Assert.True(Registry.ByKey.ContainsKey(key), $"{name}: relocated key 0x{key:x} is not in the registry");

        Assert.True(Registry.ByKey.ContainsKey(model.VolumeKey),
            $"{name}: volume key 0x{model.VolumeKey:x} is not in the registry");

        foreach (string category in model.ExtraCategories)
            Assert.True(Verbs.Readers.ContainsKey(category), $"{name}: extra group '{category}' has no read verb");

        Assert.Subset(model.Features.ToHashSet(), model.Unread.ToHashSet());
    }

    [Fact]
    public void ASettingsRangeIsTheOneWhereTheHeadsetKeepsIt()
    {
        var prompts = Registry.ByName["voice_prompt_volume"];
        Assert.Equal(15, HeadsetModels.OnHeadset(HeadsetModels.AtlasAir, prompts).Maximum);
        Assert.Equal(100, HeadsetModels.OnHeadset(HeadsetModels.StealthProII, prompts).Maximum);
        Assert.Same(prompts, HeadsetModels.OnHeadset(null, prompts));
    }

    [Fact]
    public void TheAtlasAirsMicMonitoringIsStillALevelInPercent()
    {
        var monitoring = Registry.ByName["mic_monitoring"];

        Assert.True(HeadsetModels.OnHeadset(HeadsetModels.AtlasAir, monitoring).IsPercent);
    }

    [Theory]
    [InlineData(" Stealth Pro II Xbox ", "Stealth Pro II Xbox")]
    [InlineData("", "Stealth Pro II")]
    [InlineData("  ", "Stealth Pro II")]
    [InlineData(null, "Stealth Pro II")]
    public void AHeadsetIsCalledWhatItsFirmwareSaysOrElseItsModel(string? firmware, string shown) =>
        Assert.Equal(shown, HeadsetModels.Label(HeadsetModels.StealthProII, firmware));

    [Fact]
    public void AnUnknownHeadsetIsCalledWhatItsFirmwareSays() =>
        Assert.Equal("Some Headset", HeadsetModels.Label(null, "Some Headset"));

    [Fact]
    public void AnUnknownHeadsetWithNoNameHasNoLabel() =>
        Assert.Null(HeadsetModels.Label(null, ""));

    [Fact]
    public void AllExtraCategoriesIncludeKnownModelGroups()
    {
        var extra = HeadsetModels.AllExtraCategories;
        Assert.Contains("SHH", extra);
        Assert.Contains("Prm", extra);
        Assert.Contains("TX", extra);
        Assert.Contains("NG", extra);
        Assert.Contains("Swm", extra);
    }

    [Fact]
    public void FourNumberVersionsAreTestBuilds()
    {
        Assert.False(HeadsetModels.IsTestBuild(null));
        Assert.False(HeadsetModels.IsTestBuild(new Version(0, 6, 0)));
        Assert.False(HeadsetModels.IsTestBuild(new Version(0, 6, 0, 0)));
        Assert.True(HeadsetModels.IsTestBuild(new Version(0, 6, 0, 1)));
    }

    [Fact]
    public void TestBuildOnlyFlagGatesActiveModels()
    {
        try
        {
            HeadsetModels.IncludeTestBuilds = false;
            Assert.All(HeadsetModels.Active, model => Assert.False(model.TestBuildOnly));
            Assert.Equal(HeadsetModels.All.Count(model => !model.TestBuildOnly), HeadsetModels.Active.Count);
            Assert.Null(HeadsetModels.Of("2232"));
            Assert.Null(HeadsetModels.Of("2262"));
            Assert.Null(HeadsetModels.Of("2264"));
            Assert.Null(HeadsetModels.Of("2251"));
            Assert.Null(HeadsetModels.Of("2253"));
            Assert.Same(HeadsetModels.Stealth600Gen3, HeadsetModels.TestBuildMatch("2232"));
            Assert.Same(HeadsetModels.Stealth600Gen3, HeadsetModels.TestBuildMatch("224C"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.TestBuildMatch("2262"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.TestBuildMatch("2264"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.TestBuildMatch("2251"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.TestBuildMatch("2253"));

            HeadsetModels.IncludeTestBuilds = true;
            Assert.Equal(HeadsetModels.All.Count, HeadsetModels.Active.Count);
            Assert.Same(HeadsetModels.Stealth600Gen3, HeadsetModels.Of("2232"));
            Assert.Same(HeadsetModels.Stealth600Gen3, HeadsetModels.Of("2235"));
            Assert.Same(HeadsetModels.Stealth600Gen3, HeadsetModels.Of("224C"));
            Assert.Same(HeadsetModels.Stealth600Gen3, HeadsetModels.Of("224E"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.Of("2262"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.Of("2264"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.Of("2251"));
            Assert.Same(HeadsetModels.Stealth700Gen3, HeadsetModels.Of("2253"));
            Assert.Null(HeadsetModels.TestBuildMatch("229B"));
            Assert.Null(HeadsetModels.TestBuildMatch("2232"));
            Assert.Null(HeadsetModels.TestBuildMatch("2262"));
            Assert.Null(HeadsetModels.TestBuildMatch("2251"));
        }
        finally
        {
            HeadsetModels.IncludeTestBuilds = false;
        }
    }

    [Fact]
    public void Stealth600Gen3MatchesBothEditionsSoundNamesAndFeatures()
    {
        var model = HeadsetModels.Stealth600Gen3;

        Assert.True(HeadsetModels.SoundMatches("Stealth 600X Gen 3 Analog Stereo"));
        Assert.True(HeadsetModels.SoundMatches("Stealth 600PC Gen 3 Mono"));
        Assert.Contains(Feature.ModeButton, model.Features);
        Assert.Contains(Feature.LowerDial, model.Features);
        Assert.Contains(Feature.ChatWheel, model.Features);
        Assert.DoesNotContain(Feature.NoiseControl, model.Features);
        Assert.DoesNotContain(Feature.AiNoiseReduction, model.Features);
        Assert.True(model.SwarmActiveForChatWheel);
        Assert.True(model.HasParametricBands);
        Assert.Contains("Swm", model.ExtraCategories);
        Assert.Empty(model.Unread);
        Assert.Contains("Ver", model.MissingCategories);
        Assert.False(model.CrossPlay);
        Assert.Equal(0x260, HeadsetModels.VolumeKeyOf(model));
        Assert.True(model.LinkStateIsSource);
        Assert.Equal("SHH", model.HearingOffAfterEqualiser);
        Assert.Equal(0x630, HeadsetModels.KeyOnHeadset(model, 0x620));
        Assert.Equal(0x800, HeadsetModels.KeyOnHeadset(model, 0x720));
        Assert.Equal(0xC00, HeadsetModels.KeyOnHeadset(model, 0x2D0));
        Assert.Equal(0x430, HeadsetModels.KeyOnHeadset(model, 0x401));
    }

    [Fact]
    public void Stealth700Gen3MatchesPcAndXboxEditionsSoundNamesAndFeatures()
    {
        var model = HeadsetModels.Stealth700Gen3;

        Assert.True(HeadsetModels.SoundMatches("Speakers (Stealth 700PC Gen 3)"));
        Assert.True(HeadsetModels.SoundMatches("Haut-parleurs (Stealth 700PC Gen 3)"));
        Assert.True(HeadsetModels.SoundMatches("Speakers (Stealth 700X Gen 3)"));
        Assert.Contains(Feature.ModeButton, model.Features);
        Assert.Contains(Feature.LowerDial, model.Features);
        Assert.Contains(Feature.ChatWheel, model.Features);
        Assert.DoesNotContain(Feature.NoiseControl, model.Features);
        Assert.DoesNotContain(Feature.AiNoiseReduction, model.Features);
        Assert.True(model.SwarmActiveForChatWheel);
        Assert.True(model.HasParametricBands);
        Assert.Contains("Swm", model.ExtraCategories);
        Assert.Empty(model.Unread);
        Assert.True(model.CrossPlay);
        Assert.Equal(0x2A0, HeadsetModels.VolumeKeyOf(model));
        Assert.False(model.LinkStateIsSource);
        Assert.Equal("SHH", model.HearingOffAfterEqualiser);
        Assert.True(model.QuietsMonitoringWhileMuted);
        Assert.Equal(0x430, model.LightReadFromTransmitter);
        Assert.Equal(0x630, HeadsetModels.KeyOnHeadset(model, 0x620));
        Assert.Equal(0x800, HeadsetModels.KeyOnHeadset(model, 0x720));
        Assert.Equal(0xC00, HeadsetModels.KeyOnHeadset(model, 0x2D0));
        Assert.Equal(0x430, HeadsetModels.KeyOnHeadset(model, 0x401));
        Assert.Contains("Ver", model.MissingCategories);
    }
}
