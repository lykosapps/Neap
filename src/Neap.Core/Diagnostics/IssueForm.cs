namespace Neap.Core.Diagnostics;

/// <summary>
/// The form on the project's GitHub page that a recording goes with, filled
/// in as far as the app can.
/// </summary>
/// <remarks>
/// <para>
/// A person reporting a problem is spared every field the app already
/// knows: its version, the operating system, the hardware plugged in and,
/// for another headset, what Neap found on it. GitHub fills a form's fields
/// from the link that opens it, by each field's id in the form's definition
/// under .github/ISSUE_TEMPLATE.
/// </para>
/// <para>
/// Which form depends on what is plugged in, not on whether the headset
/// answered. A Stealth Pro II switched off still has its transmitter
/// plugged in, and that is a problem report. Only Turtle Beach hardware
/// Neap does not know means someone wants another headset supported. With
/// nothing plugged in there is no telling, and a problem report is the
/// likelier.
/// </para>
/// </remarks>
public static class IssueForm
{
    /// <summary>Where a new issue is opened.</summary>
    public const string NewIssue = "https://github.com/lykosapps/Neap/issues/new";

    /// <summary>The form for something not working.</summary>
    public const string Problem = "problem.yml";

    /// <summary>The form for supporting another headset.</summary>
    public const string Headset = "headset.yml";

    /// <summary>The form for suggesting a feature or improvement.</summary>
    public const string FeatureRequest = "feature_request.yml";

    /// <summary>Whether what is plugged in is Turtle Beach hardware, none of which Neap knows.</summary>
    /// <param name="plugged">The product ids of the Turtle Beach devices plugged in, as four hex digits.</param>
    public static bool SupportRequest(IReadOnlyCollection<string> plugged) =>
        plugged.Count > 0 && plugged.All(p => Transmitters.PieceOf(p) == Transmitters.Piece.Unknown);

    /// <summary>The link that opens the right form, filled in.</summary>
    /// <param name="plugged">The product ids of the Turtle Beach devices plugged in, as four hex digits.</param>
    /// <param name="app">The app's name and version.</param>
    /// <param name="system">The operating system and its version.</param>
    /// <param name="found">What Neap found on another headset, or null for none to fill in.</param>
    /// <param name="skipped">Steps skipped during a guided headset capture, or null for none.</param>
    /// <param name="productNames">USB product names by uppercase four-digit product id, when reported.</param>
    /// <param name="headsetName">The headset name to prefill on the new-headset form, when known.</param>
    public static Uri For(
        IReadOnlyCollection<string> plugged,
        string app,
        string system,
        string? found = null,
        string? skipped = null,
        IReadOnlyDictionary<string, string>? productNames = null,
        string? headsetName = null)
    {
        var products = plugged.Select(p => p.ToUpperInvariant()).Distinct().ToList();
        bool support = SupportRequest(products);

        var fields = new List<(string Id, string Value)>
        {
            ("template", support ? Headset : Problem),
            ("version", app),
            // The field keeps the id "windows" so that links from earlier versions still fill it.
            ("windows", system),
        };
        if (products.Count > 0) fields.Add(("hardware", string.Join(", ", products.Select(p => Named(p, productNames)))));
        if (found is not null) fields.Add(("found", found));
        if (support && !string.IsNullOrWhiteSpace(headsetName)) fields.Add(("headset", headsetName.Trim()));
        if (!string.IsNullOrWhiteSpace(skipped) && support) fields.Add(("skipped", skipped));

        return Build(fields);
    }

    /// <summary>The link that opens the problem or feature-request form without a recording.</summary>
    public static Uri Feedback(
        bool feature,
        IReadOnlyCollection<string> plugged,
        string app,
        string system,
        IReadOnlyDictionary<string, string>? productNames = null)
    {
        var products = plugged.Select(p => p.ToUpperInvariant()).Distinct().ToList();
        var fields = new List<(string Id, string Value)>
        {
            ("template", feature ? FeatureRequest : Problem),
            ("version", app),
            ("windows", system),
        };
        if (products.Count > 0)
            fields.Add(("hardware", string.Join(", ", products.Select(p => Named(p, productNames)))));
        return Build(fields);
    }

    private static Uri Build(IReadOnlyList<(string Id, string Value)> fields) =>
        new(NewIssue + "?" + string.Join("&",
            fields.Select(f => $"{f.Id}={Uri.EscapeDataString(f.Value)}")));

    private static string Named(string product, IReadOnlyDictionary<string, string>? productNames)
    {
        if (HeadsetModels.Of(product) is not null && Transmitters.Hardware.TryGetValue(product, out var known))
            return $"{known} ({product})";
        if (productNames is not null && productNames.TryGetValue(product, out var usb) && !string.IsNullOrWhiteSpace(usb))
            return $"{usb.Trim()} ({product})";
        return $"Unrecognised Turtle Beach device ({product})";
    }
}
