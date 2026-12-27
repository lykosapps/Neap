using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Neap.Core.Connection;
using Neap.Core.Hid;

namespace Neap.Desktop.Controls;

/// <summary>
/// Says once per page, in words, that no headset is plugged in.
/// </summary>
/// <remarks>
/// <para>
/// A greyed-out control cannot explain itself: dimmed text is exempt from
/// contrast rules, screen readers commonly skip it, and a disabled control
/// raises no tooltip. The reason has to be somewhere fully legible.
/// </para>
/// <para>
/// The reason is the same for every row, so it is said once per page, not
/// per row or per section. Nothing here names a transmitter, a link or a
/// hub; the header carries that detail.
/// </para>
/// </remarks>
public sealed class HeadsetNotice : Notice
{
    protected override Type StyleKeyOverride => typeof(Notice);

    private const string ReleasesPage = "https://github.com/lykosapps/Neap/releases";

    /// <summary>What the last try at allowing access said when it did not work, until the notice is next painted fresh.</summary>
    private string? _failed;

    /// <summary>The notice kind currently shown, so its button runs the right action.</summary>
    private HeadsetNoticeKind _kind;

    public HeadsetNotice() => ActionInvoked += async (_, _) => await OnAction();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        AppServices.Headset.StatusChanged += OnStatus;
        AppServices.Headset.AccessChanged += Paint;
        AppServices.Swarm.Changed += Paint;
        Paint();
        _ = AppServices.Swarm.Check();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        AppServices.Headset.StatusChanged -= OnStatus;
        AppServices.Headset.AccessChanged -= Paint;
        AppServices.Swarm.Changed -= Paint;
    }

    private void OnStatus(HeadsetStatus status) => Paint();

    /// <summary>Runs the action offered by the notice currently shown.</summary>
    private async Task OnAction()
    {
        switch (_kind)
        {
            case HeadsetNoticeKind.AccessDenied:
                if (_failed is null && HeadsetAccess.CanAsk)
                {
                    var (result, why) = await HeadsetAccess.Grant();
                    if (result == AccessResult.Failed)
                    {
                        _failed = why ?? "";
                        Paint();
                    }
                    return;
                }
                if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                    await clipboard.SetTextAsync(UdevRule.ManualCommand);
                return;

            case HeadsetNoticeKind.SwarmRunning:
                if (!AppServices.Swarm.Closing) await AppServices.Swarm.Close();
                return;

            case HeadsetNoticeKind.TestBuildOnly:
                await SessionRecorder.OpenLink(new Uri(ReleasesPage));
                return;

            case HeadsetNoticeKind.ReadOnly:
            case HeadsetNoticeKind.UnsupportedUsb:
                await RecordingDialogs.RunGuided(this);
                return;
        }
    }

    private void Paint()
    {
        var headset = AppServices.Headset;
        _kind = HeadsetNoticeLook.Of(
            headset.AccessDenied,
            AppServices.Swarm.Running,
            headset.Status.Link,
            headset.ReadOnly,
            headset.TestBuildModel,
            headset.HasUnsupportedUsb);

        if (_kind != HeadsetNoticeKind.AccessDenied) _failed = null;

        switch (_kind)
        {
            case HeadsetNoticeKind.AccessDenied:
                bool asks = _failed is null && HeadsetAccess.CanAsk;
                bool update = headset.AccessOutOfDate;
                Severity = Severity.Warning;
                Title = Strings.Get(update ? "Access_UpdateTitle" : "Access_Title");
                Message = _failed is not null ? Strings.Format("Access_Failed", _failed)
                    : asks ? Strings.Get(update ? "Access_UpdateMessage" : "Access_Message")
                    : Strings.Get(update ? "Access_UpdateManual" : "Access_Manual");
                ActionText = Strings.Get(asks ? (update ? "Access_Update" : "Access_Allow") : "Access_Copy");
                IsOpen = true;
                return;

            case HeadsetNoticeKind.SwarmRunning:
                Severity = Severity.Warning;
                Title = Strings.Get("Swarm_Title");
                Message = Strings.Get(AppServices.Swarm.CloseFailed ? "Swarm_CloseFailed" : "Swarm_Message");
                ActionText = Strings.Get(AppServices.Swarm.Closing ? "Swarm_Closing" : "Swarm_Close");
                IsOpen = true;
                return;

            case HeadsetNoticeKind.TestBuildOnly:
                Severity = Severity.Informational;
                Title = Strings.Format("Notice_TestBuildTitle", headset.TestBuildModel!.Name);
                Message = Strings.Get("Notice_TestBuildMessage");
                ActionText = Strings.Get("Notice_TestBuildAction");
                IsOpen = true;
                return;

            case HeadsetNoticeKind.ReadOnly:
                Severity = Severity.Informational;
                Title = Strings.Get("Notice_ReadOnlyTitle");
                Message = Strings.Get("Notice_ReadOnlyMessage");
                ActionText = Strings.Get("Notice_HelpSupport");
                IsOpen = true;
                return;

            case HeadsetNoticeKind.UnsupportedUsb:
                Severity = Severity.Informational;
                Title = Strings.Get("Notice_UnsupportedUsbTitle");
                Message = headset.UnsupportedUsbName is { Length: > 0 } name
                    ? Strings.Format("Notice_UnsupportedUsbMessage", name)
                    : Strings.Get("Notice_UnsupportedUsbUnnamed");
                ActionText = Strings.Get("Notice_HelpSupport");
                IsOpen = true;
                return;

            case HeadsetNoticeKind.NoHeadset:
                Severity = Severity.Informational;
                Title = Strings.Get("Notice_NoHeadsetTitle");
                Message = Strings.Get("Notice_NoHeadset");
                ActionText = null;
                IsOpen = true;
                return;

            default:
                ActionText = null;
                IsOpen = false;
                return;
        }
    }
}
