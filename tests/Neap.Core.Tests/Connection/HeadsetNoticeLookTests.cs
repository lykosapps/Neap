using Neap.Core.Connection;

namespace Neap.Core.Tests.Connection;

public class HeadsetNoticeLookTests
{
    [Fact]
    public void AccessDeniedComesFirst() =>
        Assert.Equal(
            HeadsetNoticeKind.AccessDenied,
            HeadsetNoticeLook.Of(accessDenied: true, swarmRunning: true, Link.Absent, readOnly: true, HeadsetModels.AtlasAir, hasUnsupportedUsb: true));

    [Fact]
    public void SwarmRunningComesBeforeHeadsetStates() =>
        Assert.Equal(
            HeadsetNoticeKind.SwarmRunning,
            HeadsetNoticeLook.Of(accessDenied: false, swarmRunning: true, Link.Connected, readOnly: true, HeadsetModels.AtlasAir, hasUnsupportedUsb: false));

    [Fact]
    public void TestBuildModelTakesPrecedenceOverGenericReadOnly() =>
        Assert.Equal(
            HeadsetNoticeKind.TestBuildOnly,
            HeadsetNoticeLook.Of(accessDenied: false, swarmRunning: false, Link.Connected, readOnly: true, HeadsetModels.AtlasAir, hasUnsupportedUsb: false));

    [Fact]
    public void ConnectedReadOnlyWithoutTestBuildShowsReadOnly() =>
        Assert.Equal(
            HeadsetNoticeKind.ReadOnly,
            HeadsetNoticeLook.Of(accessDenied: false, swarmRunning: false, Link.Connected, readOnly: true, testBuildModel: null, hasUnsupportedUsb: false));

    [Fact]
    public void AbsentWithUnsupportedUsbShowsUnsupportedUsb() =>
        Assert.Equal(
            HeadsetNoticeKind.UnsupportedUsb,
            HeadsetNoticeLook.Of(accessDenied: false, swarmRunning: false, Link.Absent, readOnly: false, testBuildModel: null, hasUnsupportedUsb: true));

    [Fact]
    public void AbsentWithoutUnsupportedUsbShowsNoHeadset() =>
        Assert.Equal(
            HeadsetNoticeKind.NoHeadset,
            HeadsetNoticeLook.Of(accessDenied: false, swarmRunning: false, Link.Absent, readOnly: false, testBuildModel: null, hasUnsupportedUsb: false));

    [Theory]
    [InlineData(Link.Connected)]
    [InlineData(Link.Connecting)]
    [InlineData(Link.Quiet)]
    [InlineData(Link.Silent)]
    public void NormalStatesShowNoTopBanner(Link link) =>
        Assert.Equal(
            HeadsetNoticeKind.None,
            HeadsetNoticeLook.Of(accessDenied: false, swarmRunning: false, link, readOnly: false, testBuildModel: null, hasUnsupportedUsb: true));
}
