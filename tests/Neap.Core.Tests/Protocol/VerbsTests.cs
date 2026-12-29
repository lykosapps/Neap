using Neap.Core.Protocol;

namespace Neap.Core.Tests.Protocol;

public class VerbsTests
{
    [Fact]
    public void ThreeCharacterCategoriesUseSAndTwoCharacterCategoriesUseR()
    {
        var three = Verbs.Readers.Where(pair => pair.Key.Length == 3);
        var two = Verbs.Readers.Where(pair => pair.Key.Length == 2);

        Assert.All(three, pair => Assert.Equal("S" + pair.Key, pair.Value));
        Assert.All(two, pair => Assert.Equal("R" + pair.Key, pair.Value));
    }

    [Theory]
    [InlineData("BT", "RBT")]
    [InlineData("TX", "RTX")]
    [InlineData("NG", "RNG")]
    public void TwoCharacterGroupsUseRPrefix(string category, string verb)
    {
        Assert.Equal(verb, Verbs.Readers[category]);
    }

    [Fact]
    public void SwmUsesSSwmReadVerb() => Assert.Equal("SSwm", Verbs.Readers["Swm"]);

    [Theory]
    [InlineData("CG1", 0x1700)]
    [InlineData("CG5", 0x1780)]
    [InlineData("CM1", 0x1800)]
    [InlineData("CM5", 0x1880)]
    public void PresetSlotsSitTwentyApart(string category, int key)
    {
        Assert.Equal(key, Verbs.PresetSlotKey(category));
    }

    [Theory]
    [InlineData("TX1", 0x400)]
    [InlineData("TX4", 0x460)]
    public void TransmitterSlotsSitTwentyApart(string category, int key)
    {
        Assert.Equal(key, Verbs.TransmitterKey(category));
    }
}
