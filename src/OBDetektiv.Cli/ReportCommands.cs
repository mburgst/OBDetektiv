using System.Globalization;
using System.Text.RegularExpressions;
using OBDetektiv.Core;

namespace OBDetektiv.Cli;

internal static class ReportCommands
{
    private const string Common = " [--ambient GRAD] [--codes P0128,...|--no-codes]";
    internal const string ThermostatUsage = "thermostat-review FILE" + Common;
    internal const string VisitUsage = "visit-report NEW.html [--live FILE] [--vehicle TEXT] [--notes FILE] [--fault-lab ID] [--data-lab ID] [--history-lab ID|--history-store]" + Common;

    private static IReadOnlyList<string> ParseCodes(string value)
    {
        var codes = value.Split(',', StringSplitOptions.TrimEntries);
        if (codes.Length > 256 || codes.Any(c => !Regex.IsMatch(c, "^[PCBU][0-9A-F]{4}$")))
            throw new ArgumentException("Eine Liste gültiger Fehlercodes oder --no-codes angeben.");
        return codes;
    }

    private static string ReadNotes(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > VisitReport.MaxNotes * 4) throw new InvalidDataException("Notizdatei zu groß.");
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        if (text.Length > VisitReport.MaxNotes) throw new InvalidDataException("Notizdatei zu lang.");
        return text;
    }

    public static object Run(string[] args)
    {
        bool visit = args[0] == "visit-report";
        string usage = visit ? VisitUsage : ThermostatUsage;
        if (args.Length < 2) throw new ArgumentException(usage);
        var seen = new HashSet<string>();
        double? ambient = null;
        IReadOnlyList<string>? codes = null;
        string vehicle = "", notes = "";
        TelemetryRecording? recording = null;
        ElmFaultResult? faultExample = null;
        VehicleDataSnapshot? data = null;
        VehicleHistoryResult? history = null;

        for (int i = 2; i < args.Length; i++)
        {
            string option = args[i];
            if (!seen.Add(option)) throw new ArgumentException("Doppelte Option " + option);
            string Value()
            {
                if (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("Wert fehlt für " + option);
                return args[i];
            }
            switch (option)
            {
                case "--codes" when codes == null && faultExample == null: codes = ParseCodes(Value()); break;
                case "--no-codes" when codes == null && faultExample == null: codes = []; break;
                case "--ambient":
                    double temperature = double.Parse(Value(), NumberStyles.Float, CultureInfo.InvariantCulture);
                    if (temperature is not (>= -40 and <= 50)) throw new ArgumentException("Außentemperatur außerhalb des Bereichs.");
                    ambient = temperature;
                    break;
                case "--live" when visit: recording = Telemetry.Load(Value()); break;
                case "--vehicle" when visit: vehicle = Value(); break;
                case "--notes" when visit: notes = ReadNotes(Value()); break;
                case "--fault-lab" when visit && codes == null: faultExample = ElmFaultLab.Run(Value()).Result; break;
                case "--data-lab" when visit: data = ElmDataLab.Run(Value()).Result.Data; break;
                case "--history-lab" when visit && history == null: history = VehicleHistory.Analyze(VehicleHistoryLab.Series(Value())); break;
                case "--history-store" when visit && history == null: history = VehicleHistory.Analyze(VehicleHistoryStore.Default.LoadAll().Readings); break;
                default: throw new ArgumentException(usage);
            }
        }
        if (!visit) return ThermostatAnalysis.Analyze(Telemetry.Load(args[1]), new(ambient, codes));
        var faults = faultExample != null ? VisitReport.FromElm(faultExample) : codes != null ? VisitReport.FromCodes(codes) : null;
        var input = new VisitReportInput(DateTimeOffset.Now, vehicle, notes, faults, faultExample != null, recording,
            ambient, data, History: history, RecordingImported: recording != null);
        VisitReport.Save(args[1], input);
        bool simulated = faultExample != null || recording?.Source is "simulation" or ElmLive.SimulationSource ||
            data?.Source == ElmVehicleData.SimulationSource || history?.Rows.Any(row => row.Simulated) == true;
        return new { path = args[1], faults = faults != null, live = recording != null, simulated };
    }
}
