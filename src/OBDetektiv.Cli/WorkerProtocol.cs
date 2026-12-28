using OBDetektiv.Core;
using OBDetektiv.J2534;

namespace OBDetektiv.Cli;

// Parse and validate the supervisor/child contract before any platform or device access.
// These methods never resolve a driver, open a port or start a process.
internal static class WorkerProtocol
{
    private const string InternalOnly = "Interner Worker. Öffentliche Befehle verwenden.";

    public static ElmPort Probe(string[] args)
    {
        if (args is not ["_elm-worker", _, "--internal-worker", _] || !new ElmPort(args[1], args[3]).Valid())
            throw new ArgumentException(InternalOnly);
        return new(args[1], args[3]);
    }

    public static ElmPort Faults(string[] args)
    {
        if (args is not ["_elm-faults-worker", _, "--internal-worker", _, "--confirm-stationary-stable", "--confirm-0100-03"] ||
            !new ElmPort(args[1], args[3]).Valid())
            throw new ArgumentException(InternalOnly);
        return new(args[1], args[3]);
    }

    public static ElmPort Data(string[] args)
    {
        if (args is not ["_elm-data-worker", _, "--internal-worker", _, "--confirm-stationary-stable", "--confirm-standard-read"] ||
            !new ElmPort(args[1], args[3]).Valid())
            throw new ArgumentException(InternalOnly);
        return new(args[1], args[3]);
    }

    public static (ElmPort Port, int Seconds) Battery(string[] args)
    {
        if (args is not ["_elm-battery-worker", _, "--internal-worker", _, _, "--confirm-stationary", "--confirm-start-test"] ||
            !new ElmPort(args[1], args[3]).Valid() || !int.TryParse(args[4], out int seconds) || !ElmBatteryTest.ValidSeconds(seconds))
            throw new ArgumentException(InternalOnly);
        return (new(args[1], args[3]), seconds);
    }

    public static (ElmPort Port, ElmLivePlan Plan) Live(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        bool extended = args.Length == 9 && args[8] == "--extended-values";
        if (args.Length is not (8 or 9) || args.Length == 9 && !extended ||
            args[..8] is not ["_elm-live-worker", _, "--internal-worker", _, _, _,
                "--confirm-stationary-stable" or ElmLive.DriveConsent, "--confirm-mode01"] ||
            !new ElmPort(args[1], args[3]).Valid() ||
            !int.TryParse(args[4], out int count) || !int.TryParse(args[5], out int interval) ||
            !new ElmLivePlan(count, interval, extended).Valid)
            throw new ArgumentException(InternalOnly);
        return (new(args[1], args[3]), new(count, interval, extended));
    }

    public static (string? Hash, string? Path) ProbeOptions(string[] args, string confirmation)
    {
        if(args.Length<3||args[2]!=confirmation)
            throw new ArgumentException(confirmation=="--confirm"?"probe <driver-id> --confirm erforderlich.":"Interner Worker; öffentliche Befehle verwenden.");
        if(args.Length==3)return (null,null);
        if(args.Length is not (5 or 7)||args[3]!="--sha256"||args.Length==7&&args[5]!="--dll-path")
            throw new ArgumentException("probe DRIVER --confirm [--sha256 HASH [--dll-path PATH]]");
        string? path=args.ElementAtOrDefault(6);
        ProbeDriverBinding.ValidateExpectation(args[4],path);
        return (args[4],path);
    }

    public static ProbeDriverBinding EcuWorkerBinding(string[] args, int start)
    {
        if(args.Length < start || args[2] != "--internal-worker")
            throw new ArgumentException("Interner Worker. Öffentliche Befehle verwenden.");
        return ProbeDriverBinding.ForEcu(args[1],args[start..]);
    }

    public static List<string> Arguments([System.Diagnostics.CodeAnalysis.NotNull] string? executable,
        string assembly, string operation, string id,
        string? udsOperation = null, string[]? options = null)
    {
        if (executable is null) throw new InvalidOperationException("Prozesspfad fehlt.");
        var result = new List<string>();
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            result.Add(assembly);
        result.AddRange([operation, id, "--internal-worker"]);
        if (udsOperation is not null) result.Add(udsOperation);
        if (options is not null) result.AddRange(options);
        return result;
    }

    public static string RequireSuccess(WorkerResult result)
    {
        if (result.ExitCode != 0)
            throw new InvalidOperationException(result.Error.Trim() + (result.RunId is null ? "" : " Journal-ID: " + result.RunId));
        return result.Output;
    }

    internal static TimeSpan Timeout(string operation) =>
        TimeSpan.FromSeconds(operation == "_elm-faults-worker" ? ElmFaults.WorkerSeconds : 25);

    internal static string Output(WorkerResult result, string operation, string id, string[]? options, string? output)
    {
        string json = RequireSuccess(result);
        if (operation != "_elm-faults-worker") return SnapshotOutput(json, output);
        if (options is not [var binding, ..]) throw new InvalidDataException("ELM-Bindung fehlt.");
        return ReportJson.Serialize(ElmFaults.ParseWorker(json, new(id, binding)));
    }

    public static string SnapshotOutput(string json, string? output)
    {
        if (output is not null)
        {
            var recording = System.Text.Json.JsonSerializer.Deserialize<TelemetryRecording>(json, ReportJson.Options)
                ?? throw new InvalidDataException("Leere Worker-Ausgabe.");
            Telemetry.SaveNew(recording, output);
        }
        return json.Trim();
    }

    public static void SaveLive(string? output, TelemetryRecording? recording)
    {
        if (output != null && recording != null)
            DiagnosticDossier.SaveNewText(output, ReportJson.Serialize(recording));
    }
}
