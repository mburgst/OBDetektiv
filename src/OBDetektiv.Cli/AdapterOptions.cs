using OBDetektiv.Core;
using OBDetektiv.J2534;

namespace OBDetektiv.Cli;

// Public confirmations and output names belong to the supervisor. They must be
// checked before constructing a process or inspecting any local registration.
internal static class AdapterOptions
{
    public static (string Command, ProbeDriverBinding Binding, string? Output) Standard(string[] args)
    {
        if (args.Length == 0) throw new ArgumentException("OBD-Befehl fehlt.");
        if (args.Length < 3 || args[2] != "--confirm-stationary")
            throw new ArgumentException(args[0] + " DRIVER --confirm-stationary --sha256 HASH --dll-path PATH. Erst nach geprüfter Adapterprobe im Stand.");
        bool save = args[0] == "obd-snapshot" && args.Length == 9 && args[7] == "--out" &&
            !string.IsNullOrWhiteSpace(args[8]) && !args[8].StartsWith("--");
        var binding = ProbeDriverBinding.ForEcu(args[1], save ? args[3..7] : args[3..]);
        string command = args[0] switch
        {
            "obd-route" => "_route-worker",
            "obd-faults" => "_fault-worker",
            "obd-snapshot" => "_obd-worker",
            _ => throw new ArgumentException("Unbekannter OBD-Befehl.")
        };
        return (command, binding, save ? args[8] : null);
    }

    public static ProbeDriverBinding Engine(string[] args)
    {
        if (args.Length < 5 || args[3] != "--confirm-stationary" || args[4] != "--confirm-engine-route")
            throw new ArgumentException("engine-uds DRIVER OP --confirm-stationary --confirm-engine-route --sha256 HASH --dll-path PATH. Nur nach geprüfter Adapterprobe und bestätigter Motorroute.");
        _ = UdsRead.ParseOperation(args[2]);
        return ProbeDriverBinding.ForEcu(args[1], args[5..]);
    }

    public static (ElmPort Port, int Seconds, string[] Options) Battery(ReadOnlySpan<string> args)
    {
        if (args is not ["elm-battery", _, _, var seconds, "--confirm-stationary", "--confirm-start-test"] ||
            !new ElmPort(args[1], args[2]).Valid() ||
            !int.TryParse(seconds, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int duration) ||
            !ElmBatteryTest.ValidSeconds(duration))
            throw new ArgumentException("elm-battery COMn BINDING SEKUNDEN(15-60) --confirm-stationary --confirm-start-test erforderlich.");
        return (new(args[1], args[2]), duration, [args[2], seconds, args[4], args[5]]);
    }

    public static (ElmPort Port, ElmLivePlan Plan, string? Output, string[] Options) Live(string[] args)
    {
        bool extended = args.Contains("--extended");
        if (extended) args = args.Where(a => a != "--extended").ToArray();
        string? output = args.Length == 9 && args[7] == "--out" ? args[8] : null;
        if (args.Length is not (7 or 9) || args.Length == 9 && output == null ||
            args.AsSpan(0, 7) is not ["elm-live", _, _, var countText, var intervalText,
                "--confirm-stationary-stable" or ElmLive.DriveConsent, "--confirm-mode01"] ||
            !new ElmPort(args[1], args[2]).Valid() ||
            !int.TryParse(countText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int count) ||
            !int.TryParse(intervalText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int interval) ||
            !new ElmLivePlan(count, interval, extended).Valid)
            throw new ArgumentException("elm-live COMn BINDING MESSUNGEN(1-300) ABSTAND_S(1-10, erweitert ab 2) --confirm-stationary-stable|" + ElmLive.DriveConsent + " --confirm-mode01 [--extended] [--out NEU.json] erforderlich.");

        // The destination is exclusively for the supervisor. Never pass it to the child.
        string[] options = [args[2], countText, intervalText, args[5], args[6]];
        if (extended) options = [.. options, "--extended-values"];
        return (new(args[1], args[2]), new(count, interval, extended), output, options);
    }

    public static ElmPort Select(ReadOnlySpan<string> args)
    {
        if (args.IsEmpty) throw new ArgumentException("ELM-Befehl fehlt.");
        bool confirmed = args[0] switch
        {
            "elm-probe" => args is [_, _, _, "--confirm-stationary"],
            "elm-faults" => args is [_, _, _, "--confirm-stationary-stable", "--confirm-0100-03"],
            "elm-data" => args is [_, _, _, "--confirm-stationary-stable", "--confirm-standard-read"],
            _ => throw new ArgumentException("Unbekannter ELM-Befehl.")
        };
        if (!confirmed || !new ElmPort(args[1], args[2]).Valid())
            throw new ArgumentException(args[0] switch
            {
                "elm-probe" => "elm-probe COMn BINDING --confirm-stationary erforderlich (einmal ATI und bei gültiger Kennung ATRV).",
                "elm-faults" => "elm-faults COMn BINDING --confirm-stationary-stable --confirm-0100-03 erforderlich.",
                _ => "elm-data COMn BINDING --confirm-stationary-stable --confirm-standard-read erforderlich."
            });
        return new(args[1], args[2]);
    }
}
