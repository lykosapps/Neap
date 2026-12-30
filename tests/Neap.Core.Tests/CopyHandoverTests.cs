namespace Neap.Core.Tests;

public sealed class CopyHandoverTests
{
    [Theory]
    [InlineData("0.6.1.4", "0.6.1.5", true)]
    [InlineData("0.6.1", "0.6.1.5", true)]
    [InlineData("0.6.1.5", "0.6.2", true)]
    [InlineData("0.6.1.5", "0.6.1.5", false)]
    [InlineData("0.6.1", "0.6.1.0", false)]
    [InlineData("0.6.1.5", "0.6.1.4", false)]
    [InlineData("0.6.2", "0.6.1.5", false)]
    public void ShouldTakeOverOnlyWhenIncomingIsStrictlyNewer(string running, string incoming, bool expected)
    {
        Assert.Equal(expected, CopyHandover.ShouldTakeOver(new Version(running), new Version(incoming)));
    }

    [Fact]
    public void ShouldTakeOverReturnsFalseWhenEitherVersionIsMissing()
    {
        Assert.False(CopyHandover.ShouldTakeOver(null, new Version("0.6.1.5")));
        Assert.False(CopyHandover.ShouldTakeOver(new Version("0.6.1.4"), null));
        Assert.False(CopyHandover.ShouldTakeOver(null, null));
    }

    [Fact]
    public void DecideYieldsOnlyForValidNewerReplaceMessage()
    {
        var running = new Version("0.6.1.4");
        Assert.Equal(CopyAction.Yield, CopyHandover.Decide(running, CopyHandover.FormatReplace(new Version("0.6.1.5"))));
        Assert.Equal(CopyAction.Yield, CopyHandover.Decide(running, "replace 0.6.2\n"));
        Assert.Equal(CopyAction.Show, CopyHandover.Decide(running, "replace 0.6.1.4"));
        Assert.Equal(CopyAction.Show, CopyHandover.Decide(running, "replace 0.6.1.3"));
        Assert.Equal(CopyAction.Show, CopyHandover.Decide(running, "show"));
        Assert.Equal(CopyAction.Show, CopyHandover.Decide(running, ""));
        Assert.Equal(CopyAction.Show, CopyHandover.Decide(running, null));
        Assert.Equal(CopyAction.Show, CopyHandover.Decide(running, "replace not-a-version"));
        Assert.Equal(CopyAction.Show, CopyHandover.Decide(null, "replace 0.6.1.5"));
    }

    [Fact]
    public void ParseVersionTrimsAndRejectsInvalidText()
    {
        Assert.Equal(new Version(0, 6, 1, 5), CopyHandover.ParseVersion(" 0.6.1.5 \r\n"));
        Assert.Null(CopyHandover.ParseVersion(""));
        Assert.Null(CopyHandover.ParseVersion("   "));
        Assert.Null(CopyHandover.ParseVersion("nope"));
    }
}
