using OBDetektiv.Core;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.J2534;

// Process-local simulations only. A receipt carries observations, not an instruction
// to the parent. There is no driver path, external TP destination or caller-supplied payload.
public sealed record GatewayLabReceipt(string Schema,string Source,Guid Run,string Scenario,string Address,
    string Architecture,int MessageSize,int[] SupplyMv,string[] Calls,Tp20Frame[] Frames,string[] Errors,bool Closed);

public sealed record GatewayRehearsalReport(string Scenario,string Architecture,string State,string Detail,
    int[] SupplyMv,int FramesChecked,bool? DeviceClosed,string[] Errors,Tp20Observation? Identity,long ElapsedMs)
{
    public string Source=>"simulation";
    public string Address=>"19";
    public bool LiveAllowed=>false;
    public bool RouteConfirmed=>false;
    public bool Complete=>State=="simulated" && Identity?.Dialogue?.Complete==true;
}

public static class GatewayRehearsal
{
    public const string Schema="autodiag.gateway-lab.v1";
    public const int WorkerSeconds=15;
    private static readonly JsonSerializerOptions Strict=new(ReportJson.Options) {
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive=false,RespectRequiredConstructorParameters=true,
        NumberHandling=JsonNumberHandling.Strict,MaxDepth=6
    };

    private static void RequireCase(string scenario)
    {
        if (scenario is not ("ok" or "drop" or "timeout" or "wrong-id" or "cleanup"))
            throw new ArgumentException("Gateway-Simulation: ok | drop | timeout | wrong-id | cleanup");
    }

    // Child side: fixed target and one built-in, synthetic KWP identity request.
    public static GatewayLabReceipt Simulate(Guid run,string scenario)
    {
        RequireCase(scenario);
        if (run==Guid.Empty) throw new ArgumentException("Laufkennung fehlt.");
        var r=Tp20NativeLab.Run("19",scenario,out var frames);
        return new(Schema,r.Source,run,r.Scenario,r.Address,r.Architecture,r.MessageSize,r.SupplyMv,
            r.Calls,frames,r.Errors,r.Closed);
    }

    public static Task<GatewayRehearsalReport> RunAsync(string path,string architecture,string scenario,
        CancellationToken cancel=default) =>
        SuperviseAsync(path, architecture, scenario, cancel,
            () => WorkerCompatibility.InspectAsync(path, architecture, cancel, requireEcuBinding: true, requireGatewayLab: true),
            args => ProbeWorker.RunAsync(path, args, TimeSpan.FromSeconds(WorkerSeconds), cancel));

    // Only the simulation supervisor deals with receipts. The public entry point fixes both child
    // processes to the same executable and token. An offline test can supply both responses in memory.
    internal static async Task<GatewayRehearsalReport> SuperviseAsync(string path, string architecture, string scenario,
        CancellationToken cancel, Func<Task<WorkerStartup>> inspect, Func<IReadOnlyList<string>, Task<WorkerResult>> simulate)
    {
        RequireCase(scenario);
        var watch=Stopwatch.StartNew();
        GatewayRehearsalReport Stop(string state,string detail) =>
            new(scenario,architecture,state,detail,[],0,null,[],null,watch.ElapsedMilliseconds);
        try
        {
            var status=await inspect();
            if (!status.Compatible) return Stop("status-"+status.State,status.Detail);
            cancel.ThrowIfCancellationRequested();
            var run=Guid.NewGuid();
            var args=new List<string>();
            if (path==Environment.ProcessPath && Path.GetFileNameWithoutExtension(path).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
                args.Add(Assembly.GetEntryAssembly()!.Location);
            args.AddRange(["_gateway-lab",run.ToString("N"),scenario]);
            var worker=await simulate(args);
            cancel.ThrowIfCancellationRequested();
            if (worker.ExitCode!=0 || !string.IsNullOrWhiteSpace(worker.Error))
                return Stop("worker-error","Testprozess mit Fehler beendet. Kein Befund.");
            var report=Review(worker.Output,run,architecture,scenario);
            cancel.ThrowIfCancellationRequested();
            return report with {ElapsedMs=watch.ElapsedMilliseconds};
        }
        catch (WorkerTerminationException) { throw; }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        { return Stop("cancelled","Offline-Prüfung abgebrochen. Kein erneuter Versuch."); }
        catch (TimeoutException)
        { return Stop("worker-timeout","Zeitlimit des Testprozesses überschritten. Abschluss unbekannt."); }
        catch (InvalidDataException)
        { return Stop("invalid-receipt","Ergebnis passt nicht zum Testlauf. Kein Befund übernommen."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { return Stop("process-error","Lokaler Testprozess nicht verfügbar."); }
    }

    private static GatewayLabReceipt Parse(string json)
    {
        if (json is not {Length: >0 and <=32768}) throw new InvalidDataException("Ungültige Ergebnisgröße.");
        try
        {
            using var doc=JsonDocument.Parse(json,new(){MaxDepth=6});
            CheckNames(doc.RootElement);
            return doc.RootElement.Deserialize<GatewayLabReceipt>(Strict) ?? throw new InvalidDataException("Leeres Ergebnis.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültiges Ergebnis.",ex); }

        static void CheckNames(JsonElement e)
        {
            if (e.ValueKind==JsonValueKind.Array)
                foreach (var item in e.EnumerateArray()) CheckNames(item);
            if (e.ValueKind!=JsonValueKind.Object) return;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in e.EnumerateObject())
            {
                if (!names.Add(prop.Name)) throw new InvalidDataException("Doppelter Feldname.");
                CheckNames(prop.Value);
            }
        }
    }

    public static GatewayRehearsalReport Review(string json,Guid run,string architecture,string scenario)
    {
        RequireCase(scenario);
        var r=Parse(json);
        if (r.Schema!=Schema || r.Source!="simulation" || run==Guid.Empty || r.Run!=run || r.Scenario!=scenario ||
            r.Address!="19" || architecture is not ("x86" or "x64" or "arm64") ||
            !string.Equals(r.Architecture,architecture,StringComparison.OrdinalIgnoreCase) || r.MessageSize!=4152 ||
            r.SupplyMv==null || r.Calls==null || r.Frames==null || r.Errors==null)
            throw new InvalidDataException("Falscher Testlauf.");

        // Check every simulated call, including the second voltage sample and all releases.
        string[] pre=["open","voltage","connect","filter","write","read"];
        string[] next=["stop-filter","switch","write","read","voltage"];
        string[] end=["stop-filter","disconnect","close"];
        var sample=Gd101Tp20Lab.LongSample("19");
        int count=scenario switch { "ok"=>18, "drop"=>4, _=>1 };
        string[] calls=scenario switch {
            "ok"=>[..pre,..next,..sample.Frames.Skip(4).Select(f=>f.Direction=="tx"?"write":"read"),..end],
            "drop"=>[..pre,..next,..end],
            _=>[..pre,..end]
        };
        int[] volts=scenario switch { "ok"=>[12500,12500],"drop"=>[12500,11790],_=>[12500] };
        string[] errors=scenario switch {
            "ok"=>[], "drop"=>["voltage-out-of-range"], "timeout"=>["timeout"],"wrong-id"=>["invalid-envelope"],
            _=>["read-0x00000007","stop-filter-0x00000007","disconnect-0x00000007","close-0x00000007"]
        };
        if (r.Closed!=(scenario!="cleanup") || !r.Calls.SequenceEqual(calls) || !r.SupplyMv.SequenceEqual(volts) ||
            !r.Errors.Order(StringComparer.Ordinal).SequenceEqual(errors.Order(StringComparer.Ordinal)) || r.Frames.Length!=count)
            throw new InvalidDataException("Testablauf oder Abschluss unplausibel.");
        for (int i=0;i<count;i++)
        {
            var frame=sample.Frames[i];
            if (r.Frames[i]!=frame with {Hex=Convert.ToHexString(DiagnosticHex.Parse(frame.Hex,8))})
                throw new InvalidDataException("Unerwarteter Frame im Testlauf.");
        }

        Tp20Observation? observation=null;
        if (scenario=="ok")
        {
            observation=Tp20Observation.Inspect(sample with {Frames=r.Frames,Closed=r.Closed,Voltage=r.SupplyMv[1]/1000m});
            if (observation.Dialogue?.Complete!=true || observation.Service!="1A 9B" ||
                observation.PartCandidate==null || observation.VersionCandidate==null)
                throw new InvalidDataException("Identitätsdialog unvollständig.");
        }
        var (state,detail)=scenario switch {
            "ok"=>("simulated","Genau eine Identitätsanfrage 1A 9B. Kanal und Testgerät geschlossen."),
            "drop"=>("supply-stop","Abbruch vor der Identitätsanfrage wegen Spannungsabfall."),
            "timeout"=>("read-timeout","Keine Antwort auf den Kanalaufbau."),
            "wrong-id"=>("unexpected-id","Antwortkennung passt nicht zum Aufbau."),
            _=>("cleanup-unconfirmed","Lesefehler und Fehler beim Schließen. Abschluss ungeklärt.")
        };
        return new(scenario,architecture,state,detail,r.SupplyMv,count,r.Closed,r.Errors,observation,0);
    }
}
