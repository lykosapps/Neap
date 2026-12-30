using Avalonia.Controls;
using Neap.Core.Presets;

namespace Neap.Desktop.Controls;

public partial class EqualiserPanel : UserControl
{
    /// <summary>The headset left Parametric for the ten bands, after another app or its own Mode button changed them, so the page shows the ten bands too.</summary>
    /// <remarks>Parametric chosen on this page is no longer what is heard, so the choice is let go with it; otherwise the page would go on showing a shape the headset no longer plays.</remarks>
    private void OnTakenOver()
    {
        _parametricWanted = false;
        ClearHistory();
        Paint();
    }

    private void EnterParametric()
    {
        AppServices.Parametric.Enter();
        Paint();
    }

    /// <summary>Asks before clearing the headset's gain correction, then does it and says how it went.</summary>
    /// <remarks>
    /// Declined straight after choosing Parametric, the choice goes back to
    /// the ten bands, as nothing changed. Anything that goes wrong is said in
    /// the panel, beside the button that tries again.
    /// </remarks>
    /// <param name="askedFromMode">Whether Parametric was just chosen, rather than the panel's button pressed.</param>
    private async Task TurnParametricOn(bool askedFromMode)
    {
        if (!await Ask("Parametric_TurnOnTitle", "Parametric_TurnOnBody", "Parametric_TurnOn"))
        {
            if (askedFromMode)
            {
                _parametricWanted = false;
                Paint();
            }

            return;
        }

        ParametricTurnOn.IsEnabled = false;
        try
        {
            var result = await AppServices.ParametricOn.TurnOn();
            if (result.Outcome is SwitchOutcome.Done or SwitchOutcome.AlreadyDone)
            {
                ParametricSaid.Text = string.Empty;
                if (_parametricWanted) EnterParametric();
                return;
            }

            ParametricSaid.Text = Strings.Get(Saying(SwitchLook.Say(result, turningOn: true)));
        }
        finally
        {
            ParametricTurnOn.IsEnabled = true;
            Paint();
        }
    }

    /// <summary>Asks before putting the stock bands and gain correction back, then does it and goes back to the ten bands.</summary>
    private async Task TurnParametricOff()
    {
        if (!await Ask("Parametric_TurnOffTitle", "Parametric_TurnOffBody", "Parametric_TurnOff")) return;

        var result = await AppServices.ParametricOn.Restore();
        if (result.Outcome is SwitchOutcome.Done or SwitchOutcome.AlreadyDone)
        {
            AppServices.Parametric.Leave(AppServices.Presets.LiveBands(Bank) ?? new int[BandWrites.Bands]);
            _parametricWanted = false;
            ClearHistory();
            Paint();
            return;
        }

        await Complain(Strings.Get("Parametric_TurnOffTitle"), Strings.Get(Saying(SwitchLook.Say(result, turningOn: false))));
    }

    private async Task<bool> Ask(string heading, string body, string act) => await new NeapDialog
    {
        Heading = Strings.Get(heading),
        Body = new TextBlock { MaxWidth = 440, Text = Strings.Get(body), TextWrapping = Avalonia.Media.TextWrapping.Wrap },
        PrimaryButtonText = Strings.Get(act),
        CloseButtonText = Strings.Get("Dialog_Cancel"),
    }.ShowAsync(this);

    /// <summary>The words for what turning Parametric on or off came to.</summary>
    private static string Saying(SwitchSaying saying) => saying switch
    {
        SwitchSaying.TurnedOn => "Parametric_SaidTurnedOn",
        SwitchSaying.RestoredStock => "Parametric_SaidRestoredStock",
        SwitchSaying.WasAlreadyOn => "Parametric_SaidWasAlreadyOn",
        SwitchSaying.WasAlreadyStock => "Parametric_SaidWasAlreadyStock",
        SwitchSaying.CouldNotRead => "Parametric_SaidCouldNotRead",
        SwitchSaying.NoHeadset => "Parametric_SaidNoHeadset",
        SwitchSaying.LowBattery => "Parametric_SaidLowBattery",
        SwitchSaying.ReadOnly => "Parametric_SaidReadOnly",
        SwitchSaying.NoLiveBands => "Parametric_SaidNoLiveBands",
        SwitchSaying.NotChangedAndPutBack => "Parametric_SaidNotChangedAndPutBack",
        _ => "Parametric_SaidNotChangedAndNotPutBack",
    };

    /// <summary>Whether Parametric was chosen, as a choice to be made good once it is turned on.</summary>
    private bool _parametricWanted;

    /// <summary>Whether this panel offers the true parametric equaliser: the Stealth Pro II's game bank, while Neap offers it.</summary>
    private bool ParametricOffered =>
        Bank == Bank.Game && AppServices.Headset.Model is { HasParametricBands: true }
        && ParametricService.Offered;
}
