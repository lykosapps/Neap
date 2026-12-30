using System.Runtime.Versioning;

namespace Neap.Core.Audio.Pulse;

/// <summary>
/// Where Linux's sound server sends sound and takes the microphone from, and
/// which transmitter owns each device: <see cref="Routing"/>'s counterpart.
/// </summary>
/// <remarks>
/// <para>
/// A device is the headset's when the USB ids behind it say so, the same
/// rule Windows' filter path is read for. The sound server has one default
/// output and one default microphone, with no second pair for calls, so the
/// calls answer is the same device.
/// </para>
/// <para>
/// Every call asks the server afresh. Each one that cannot reach it says so
/// with null or empty, as <see cref="Routing"/> does, rather than throwing;
/// a missing sound server is an ordinary state to report, not a crash.
/// </para>
/// </remarks>
[SupportedOSPlatform("linux")]
public static class PulseRouting
{
    /// <summary>The default output or microphone, and the product id behind it.</summary>
    /// <returns>The route, or null if there is no default or the server cannot be asked.</returns>
    public static Routed? Default(bool output)
    {
        try
        {
            using var client = new PulseClient();
            string name = output ? client.DefaultSink() : client.DefaultSource();
            var device = (output ? client.Sinks() : client.Sources()).FirstOrDefault(d => d.Name == name);
            return device is null ? null : new Routed(device.Description, ProductOf(device), device.Name);
        }
        catch (PulseException) { return null; }
    }

    /// <summary>The active devices belonging to one transmitter, by product id.</summary>
    public static List<string> Belonging(string product, bool output)
    {
        try
        {
            using var client = new PulseClient();
            return (output ? client.Sinks() : client.Sources())
                .Where(d => string.Equals(ProductOf(d), product, StringComparison.OrdinalIgnoreCase))
                .Select(d => d.Description).ToList();
        }
        catch (PulseException) { return []; }
    }

    /// <summary>Lists all active outputs or microphones reported by the sound server.</summary>
    public static List<AudioDevice> Devices(bool output, Action<string>? trouble = null)
    {
        try
        {
            using var client = new PulseClient();
            return (output ? client.Sinks() : client.Sources())
                .Select(d => new AudioDevice(d.Name, d.Description, ProductOf(d)))
                .ToList();
        }
        catch (PulseException ex)
        {
            trouble?.Invoke($"could not list {(output ? "output" : "recording")} devices: {ex.Message}");
            return [];
        }
    }

    /// <summary>Sets the sound server's default output or microphone by its server name.</summary>
    public static bool SetDefault(string id, bool output, Action<string>? trouble = null)
    {
        if (string.IsNullOrEmpty(id)) return false;
        try
        {
            using var client = new PulseClient();
            if (output) client.SetDefaultSink(id);
            else client.SetDefaultSource(id);
            return true;
        }
        catch (PulseException ex)
        {
            trouble?.Invoke($"could not switch the default {(output ? "output" : "microphone")} to {id}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// The product id of the headset's own audio device when it is plugged in
    /// with the USB-C cable, or empty when it is not.
    /// </summary>
    public static string Cable()
    {
        try
        {
            using var client = new PulseClient();
            foreach (var sink in client.Sinks())
            {
                string product = ProductOf(sink);
                if (product.Length > 0 && Transmitters.PieceOf(product) == Transmitters.Piece.Headset) return product;
            }
        }
        catch (PulseException) { }
        return "";
    }

    /// <summary>Where Linux sends sound and takes the microphone from, and every active Turtle Beach device.</summary>
    public static SoundSurvey Survey()
    {
        using var client = new PulseClient();
        var sinks = client.Sinks();
        var sources = client.Sources();
        var streams = client.Streams();

        string defaultSinkName = client.DefaultSink();
        string defaultSourceName = client.DefaultSource();
        var defaultSink = sinks.FirstOrDefault(s => s.Name == defaultSinkName);
        var defaultSource = sources.FirstOrDefault(s => s.Name == defaultSourceName);

        var defaults = new List<SoundDefault>
        {
            new(Output: true, "Default", defaultSink?.Description ?? "", defaultSink is not null ? ProductOf(defaultSink) : ""),
            new(Output: false, "Default", defaultSource?.Description ?? "", defaultSource is not null ? ProductOf(defaultSource) : ""),
        };

        var devices = new List<SoundDevice>();
        foreach (var sink in sinks.Where(s => ProductOf(s).Length > 0))
        {
            var apps = streams.Where(st => st.Sink == sink.Index)
                .Select(st => new SoundApp(
                    string.IsNullOrWhiteSpace(st.Program) ? st.Name : st.Program,
                    (int)Math.Round(st.Volume * 100),
                    Muted: false,
                    st.Playing))
                .ToList();
            devices.Add(new SoundDevice(Output: true, sink.Description, ProductOf(sink),
                (int)Math.Round(sink.Volume * 100), sink.Muted, Peak: 0, apps));
        }

        foreach (var source in sources.Where(s => ProductOf(s).Length > 0))
            devices.Add(new SoundDevice(Output: false, source.Description, ProductOf(source),
                (int)Math.Round(source.Volume * 100), source.Muted, Peak: 0, []));

        return new SoundSurvey(defaults, devices, "not read on Linux", "not read on Linux");
    }

    /// <summary>The product id behind a device if it is a Turtle Beach one, and empty for anything else.</summary>
    private static string ProductOf(PulseSink device) => device.Vendor == "10F5" ? device.Product : "";
}
