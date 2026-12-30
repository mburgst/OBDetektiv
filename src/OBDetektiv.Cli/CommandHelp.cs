using OBDetektiv.Core;

namespace OBDetektiv.Cli;

internal static class CommandHelp
{
    private static readonly (string Title, string[] Lines)[] Groups =
    [
        ("Diagnose und Berichte",
        [
            "acquisition-plan CASE [CATALOG]",
            "agent help",
            "assess FILE",
            "battery-history [FILE | --example]",
            "dossier help",
            "dtc-decode HEX",
            "dtc-guide CODE [CODE ...]",
            "dtc-info CODE",
            "electrical-plan CASE",
            "fault-case-html FILE NEW_HTML",
            "fault-case-review FILE",
            "freeze-coverage VEHICLE.json LATER.json",
            "freeze-offline PID_HEX FRAME_HEX HEX",
            "freeze-story VEHICLE_DATA_JSON",
            "gra-cycle list|suite|html A.json B.json NEW.html|demo SCENARIO|sample SCENARIO A/B|pack CAPTURE CATALOG PROFILE ID REPORT VOLTS NEW_FILE|compare A.json B.json|series A.json B.json [MORE.json ...]",
            "gra-direct review FILE",
            "gra-direct sample 03|16",
            "gra-direct simulate 03|16 identity|faults|mismatch|supply|silent|negative",
            "gra-module-faults demo|FILE",
            "gra-review CAPTURE.json [DEFINITIONS.json]",
            "guided-signals CASE",
            "history help",
            "hypotheses FILE",
            "inspect FILE",
            "investigation FILE",
            "long-sample 19|03|16",
            "module-history FILE FILE [FILE ...]",
            "modules",
            "motor-preview ID PART SOFTWARE VERSION [DEFINITIONS.json]",
            "next-check FILE | demo SCENARIO",
            "package-review PACKAGE",
            "plan [ID]",
            "readiness-guide FILE | --data-lab SCENARIO",
            "repair-compare PACKAGE BEFORE AFTER",
            "repeat-signals BEFORE AFTER",
            "report FILE",
            "review FILE",
            "sample 19|03|16",
            "session-review CASE",
            "simulate 19|03|16",
            "stand-session sample A/B|review A.json [B.json]|html A.json [B.json] NEW.html|create PROFILE ID UTC LEVER FUNCTION STOP NOTE SUPPLY GRA NEW.json",
            "stand-session series [--answers STEP=yes,STEP=no,...] A.json B.json [...] | series-html NEW.html [--answers STEP=unknown,...] A.json B.json [...]",
            "status",
            "thermostat-compare BEFORE AFTER",
            "vehicle-data-compare BEFORE AFTER",
            "vehicle-history (--store | FILE...) [--html NEW.html] [--vehicle TEXT]",
            "workflow-review PACKAGE CASE",
            "workflow-validate PACKAGE",
            "workshop-html FILE OUTPUT",
            ReferenceDriveCommand.Usage,
            ReportCommands.ThermostatUsage,
            ReportCommands.VisitUsage,
        ]),
        ("Messungen und Dateien",
        [
            "correlation-review FILE GAP_S METRIC METRIC [METRIC ...]",
            "csv-import CSV MAPPING NEW_JSON",
            "csv-preview CSV SEP",
            "csv-suggest CSV [--start ISO]",
            "event-review PACKAGE TELEMETRY",
            "live-review FILE [--engine diesel|benzin] [--motor TEXT]",
            "measurement-review FILE SELECTION_JSON",
            "quality boost|key-on FILE",
            "recorder-plan coolant|battery",
            "replay FILE [--csv FILE]",
            "series-review FILE GAP_S CONSTANT_S METRIC [METRIC ...]",
            "telemetry-compare FILE PRIMARY SECONDARY [--window SECONDS]",
            "telemetry-review FILE",
            "trigger-review FILE METRIC below|above THRESHOLD HYSTERESIS BEFORE_S AFTER_S GAP_S",
            "workspace-review FILE",
        ]),
        ("Offline-Beispiele und Tests",
        [
            "adapter-lab list",
            "adapter-lab run SCENARIO",
            "adapter-lab suite",
            "battery-lab list|run SCENARIO|suite",
            "bench [iterations]",
            "cruise --demo [--scenario NAME] [--step ID] [--out FILE]",
            "digital-demo",
            "elm-data-lab list|run SCENARIO|review SCENARIO|suite",
            "elm-fault-lab suite|run SCENARIO",
            "elm-lab capture SCENARIO",
            "elm-lab list|run SCENARIO|suite",
            "elm-live-lab list|run SCENARIO|suite",
            "fault-case-demo",
            "faults --demo [--scenario NAME]",
            "gra-lab list|run SCENARIO|capture SCENARIO|definitions|suite",
            "history-lab list|run SCENARIO|suite",
            "lab list",
            "lab run OP SCENARIO",
            "lab suite",
            "lifecycle-lab suite",
            "probe-lab list",
            "probe-lab run SCENARIO",
            "probe-lab suite",
            "scan --demo",
            "stand-lab list|run SCENARIO|suite",
            "telemetry --demo [--seconds N] [--cold] [--out FILE]",
            "telemetry-lab dossier SCENARIO",
            "telemetry-lab list",
            "telemetry-lab recording SCENARIO",
            "vehicle-lab dossier SCENARIO [CHECK ...]",
            "vehicle-lab list",
            "vehicle-lab run SCENARIO [CHECK ...]",
        ]),
        ("Protokolle und Referenzen",
        [
            "abi 19|03|16 [SCENARIO]",
            "definition-profiles FILE [MODULE PART VERSION PROTOCOL]",
            "definitions FILE",
            "digital-review FILE",
            "elm-review FILE.json [NEW.html]",
            "gateway-record FILE",
            "gateway-trace FILE",
            "gd101-id review FILE",
            "gd101-id sample 19|03|16",
            "gd101-id simulate 19|03|16 [SCENARIO]",
            "gd101-tp20 plan",
            "inventory-review FILE",
            "inventory-template",
            "journal-review FILE",
            "kwp-offline SERVICE ID_HEX HEX",
            "probe-review --journal JOURNAL",
            "probe-review RESULT [JOURNAL]",
            "reference-compare REFERENCE CANDIDATE",
            "reference-plan FILE TOPIC",
            "reference-review FILE",
            "reference-template TOOL",
            "route-decode HEX",
            "route-review FILE",
            "signal-assess FILE",
            "signal-decode FILE ID MODULE PART VERSION PROTOCOL HEX",
            "standard-obd-review READINESS MODE03 MODE07 MODE0A",
            "supply-review sample|FILE.json [NEW.html]",
            "support-info",
            "tp20-offline FILE",
            "uds-demo OP SCENARIO",
            "uds-dtc-decode HEX",
            "uds-identity-decode HEX",
            "uds-offline OP HEX",
            "uds-trace FILE",
        ]),
        ("Hardware und Treiber · nur mit Freigabe",
        [
            "driver-check DRIVER",
            "driver-file-check FILE [--sha256 HASH]",
            "drivers",
            "elm-battery COMn BINDING SECONDS --confirm-stationary --confirm-start-test",
            "elm-data COMn BINDING --confirm-stationary-stable --confirm-standard-read",
            "elm-faults COMn BINDING --confirm-stationary-stable --confirm-0100-03",
            "elm-live COMn BINDING SAMPLES SECONDS (--confirm-stationary-stable|--confirm-drive-passive) --confirm-mode01 [--extended] [--out NEW.json]",
            "elm-ports",
            "elm-probe COMn BINDING --confirm-stationary",
            "engine-uds DRIVER OP --confirm-stationary --confirm-engine-route --sha256 HASH --dll-path PATH",
            "obd-faults <driver-id> --confirm-stationary --sha256 HASH --dll-path PATH",
            "obd-route DRIVER --confirm-stationary --sha256 HASH --dll-path PATH",
            "obd-snapshot <driver-id> --confirm-stationary --sha256 HASH --dll-path PATH [--out FILE]",
            "probe DRIVER --confirm [--sha256 HASH [--dll-path PATH]]",
            "worker-check j2534|elm",
        ]),
    ];

    public static void Show(string[] args) =>
        Write(args, Console.IsOutputRedirected, Console.OpenStandardOutput, Console.Out);

    internal static void Write(string[] args, bool redirected, Func<Stream> openPipe, TextWriter console)
    {
        if (args.Length > 2) throw new ArgumentException("help [COMMAND]");
        var command = args.ElementAtOrDefault(1);
        var selected = Groups.Select(g => (g.Title, Lines: g.Lines.Where(line =>
            command == null || line.Split(' ')[0] == command).ToArray())).Where(g => g.Lines.Length > 0).ToArray();
        if (selected.Length == 0) throw new ArgumentException("Unbekannter Befehl für Hilfe.");
        // Pipes must not inherit the Windows console's legacy code page.
        using var pipe = redirected
            ? new StreamWriter(openPipe(), new System.Text.UTF8Encoding(false), leaveOpen: true)
            : null;
        var output = pipe ?? console;
        output.WriteLine($"OBDetektiv {AppVersion.Value} · JSON-Ausgabe, Fehler auf stderr · help [COMMAND]");
        foreach (var group in selected)
        {
            output.WriteLine("\n" + group.Title);
            foreach (var line in group.Lines) output.WriteLine("  " + line);
        }
        output.WriteLine("\nSzenarien · healthy, resumeFault, brakeStuck, noData. Keine Schreibzugriffe auf Steuergeräte.");
    }
}
