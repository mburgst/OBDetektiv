using OBDetektiv.Cli;
using OBDetektiv.Core;
using OBDetektiv.J2534;
using System.Runtime.InteropServices;
using System.Reflection;

// Keep the supervised status process independent of the large command dispatcher
// and reflection-based report serialization. The ABI size remains a runtime check.
static void WriteStatus()
{
    var buffer=new System.Buffers.ArrayBufferWriter<byte>(512);
    using(var json=new System.Text.Json.Utf8JsonWriter(buffer,new(){Indented=true}))
    {
        json.WriteStartObject();
        json.WriteString("version",AppVersion.Value);
        json.WriteNumber("nativeMessageSize",StandardObd.NativeMessageSize);
        json.WriteString("os",RuntimeInformation.OSDescription);
        json.WriteString("architecture",RuntimeInformation.ProcessArchitecture.ToString());
        json.WriteString("liveEcu","experimental-mode01-mode03-and-engine-uds");
        json.WriteBoolean("hardwareProbe",true);
        json.WriteBoolean("pinnedEcu",true);
        json.WriteBoolean("elm327",true);
        json.WriteBoolean("elmMode03",true);
        json.WriteBoolean("elmLive",true);
        json.WriteBoolean("elmData",true);
        json.WriteBoolean("elmLiveExtended",true);
        json.WriteString("gatewayLab",GatewayRehearsal.Schema);
        json.WriteString("mode","read-only-development");
        json.WriteEndObject();
    }
    Console.WriteLine(System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan));
}

int Run(string[] args)
{
    if(args.Length==0 || args[0] is "help" or "--help") {Console.WriteLine("OBDetektiv "+AppVersion.Value+" | elm-review FILE.json [NEW.html] | elm-lab capture SCENARIO | worker-check j2534|elm | session-review CASE | module-history FILE FILE [FILE ...] | trigger-review FILE METRIC below|above THRESHOLD HYSTERESIS BEFORE_S AFTER_S GAP_S | recorder-plan coolant|battery | electrical-plan CASE | acquisition-plan CASE [CATALOG] | guided-signals CASE | journal-review FILE | probe-review RESULT [JOURNAL] | probe-review --journal JOURNAL | stand-session sample A/B|review A.json [B.json]|html A.json [B.json] NEW.html|create PROFILE ID UTC LEVER FUNCTION STOP NOTE SUPPLY GRA NEW.json | supply-review sample|FILE.json [NEW.html] | gra-cycle list|suite|html A.json B.json NEW.html|demo SCENARIO|sample SCENARIO A/B|pack CAPTURE CATALOG PROFILE ID REPORT VOLTS NEW_FILE|compare A.json B.json | motor-preview ID PART SOFTWARE VERSION [DEFINITIONS.json] | stand-lab list|run SCENARIO|suite | gra-review CAPTURE.json [DEFINITIONS.json] | gra-lab list|run SCENARIO|capture SCENARIO|definitions|suite | elm-lab list|run SCENARIO|suite | elm-fault-lab suite|run SCENARIO | elm-faults COMn BINDING --confirm-stationary-stable --confirm-0100-03 | elm-ports | elm-probe COMn BINDING --confirm-stationary | probe-lab list | probe-lab run SCENARIO | probe-lab suite | lifecycle-lab suite | adapter-lab list | adapter-lab run SCENARIO | adapter-lab suite | telemetry-lab list | telemetry-lab recording SCENARIO | telemetry-lab dossier SCENARIO | correlation-review FILE GAP_S METRIC METRIC [METRIC ...] | vehicle-lab list | vehicle-lab run SCENARIO [CHECK ...] | vehicle-lab dossier SCENARIO [CHECK ...] | lab list | lab run OP SCENARIO | lab suite | hypotheses FILE | investigation FILE | workflow-review PACKAGE CASE | workflow-validate PACKAGE | repeat-signals BEFORE AFTER | csv-preview CSV SEP | csv-suggest CSV [--start ISO] | thermostat-compare BEFORE AFTER | dtc-guide CODE [CODE ...] | freeze-story VEHICLE_DATA_JSON | bench [iterations] | dossier help | fault-case-demo | fault-case-review FILE | fault-case-html FILE NEW_HTML | csv-import CSV MAPPING NEW_JSON | package-review PACKAGE | repair-compare PACKAGE BEFORE AFTER | event-review PACKAGE TELEMETRY | workspace-review FILE | series-review FILE GAP_S CONSTANT_S METRIC [METRIC ...] | measurement-review FILE SELECTION_JSON | digital-review FILE | digital-demo | standard-obd-review READINESS MODE03 MODE07 MODE0A | gd101-tp20 plan | gateway-trace FILE | gateway-record FILE | inspect FILE | abi 19|03|16 [SCENARIO] | long-sample 19|03|16 | sample 19|03|16 | simulate 19|03|16 | review FILE | gd101-id simulate 19|03|16 [SCENARIO] | gd101-id sample 19|03|16 | gd101-id review FILE | gra-direct sample 03|16 | gra-direct review FILE | gra-direct simulate 03|16 identity|faults|mismatch|supply|silent|negative | gra-module-faults demo|FILE | reference-plan FILE TOPIC | reference-template TOOL | reference-review FILE | reference-compare REFERENCE CANDIDATE | inventory-review FILE | inventory-template | route-review FILE | kwp-offline SERVICE ID_HEX HEX | tp20-offline FILE | freeze-offline PID_HEX FRAME_HEX HEX | support-info | driver-check DRIVER | driver-file-check FILE [--sha256 HASH] | obd-route DRIVER --confirm-stationary --sha256 HASH --dll-path PATH | route-decode HEX | agent help | history help | definition-profiles FILE [MODULE PART VERSION PROTOCOL] | definitions FILE | signal-decode FILE ID MODULE PART VERSION PROTOCOL HEX | uds-trace FILE | telemetry-compare FILE PRIMARY SECONDARY [--window SECONDS] | modules | uds-demo OP SCENARIO | uds-offline OP HEX | engine-uds DRIVER OP --confirm-stationary --confirm-engine-route --sha256 HASH --dll-path PATH | plan [ID] | signal-assess FILE | telemetry-review FILE | dtc-decode HEX | uds-dtc-decode HEX | uds-identity-decode HEX | workshop-html FILE OUTPUT | status | drivers | probe DRIVER --confirm [--sha256 HASH [--dll-path PATH]] | scan --demo | faults --demo [--scenario NAME] | cruise --demo [--scenario NAME] [--step ID] [--out FILE] | report FILE | assess FILE | telemetry --demo [--seconds N] [--cold] [--out FILE] | replay FILE [--csv FILE] | obd-faults <driver-id> --confirm-stationary --sha256 HASH --dll-path PATH | obd-snapshot <driver-id> --confirm-stationary --sha256 HASH --dll-path PATH [--out FILE]\nScenarios: healthy, resumeFault, brakeStuck, noData. JSON output; errors on stderr. No ECU configuration writes. Experimental standard OBD snapshot only.");return 0;}
    void Print(object value)=>Console.WriteLine(ReportJson.Serialize(value));
    string? Option(string name) {var i=Array.IndexOf(args,name);return i<0?null:i+1<args.Length&&!args[i+1].StartsWith("--")?args[i+1]:throw new ArgumentException("Wert fehlt: "+name);}
    void RequireDemo(){if(!args.Contains("--demo")) throw new ArgumentException("Dieser Befehl unterstützt nur Simulation. --demo explizit angeben.");}
    Scenario GetScenario(){var raw=Option("--scenario")??"healthy";return Enum.TryParse<Scenario>(raw,true,out var s)&&Enum.IsDefined(s)&&!char.IsDigit(raw[0])?s:throw new ArgumentException("Unbekanntes Szenario.");}
    void Worker(string operation,string id,string? output=null,string? udsOperation=null,string[]? probeOptions=null){
        var exe=Environment.ProcessPath??throw new InvalidOperationException("Prozesspfad fehlt.");var workerArgs=new List<string>();
        if(Path.GetFileNameWithoutExtension(exe).Equals("dotnet",StringComparison.OrdinalIgnoreCase))workerArgs.Add(Assembly.GetEntryAssembly()!.Location);
        workerArgs.AddRange([operation,id,"--internal-worker"]);
        if(udsOperation is not null)workerArgs.Add(udsOperation);
        if(probeOptions is not null)workerArgs.AddRange(probeOptions);
        using var cancellation=new CancellationTokenSource();
        ConsoleCancelEventHandler handler=(_,e)=>{e.Cancel=true;cancellation.Cancel();};
        Console.CancelKeyPress+=handler;
        WorkerResult result;
        bool elmFaults=operation=="_elm-faults-worker";
        try{result=ProbeWorker.RunAsync(exe,workerArgs,TimeSpan.FromSeconds(elmFaults?ElmFaults.WorkerSeconds:25),cancellation.Token).GetAwaiter().GetResult();}
        finally{Console.CancelKeyPress-=handler;}
        if(result.ExitCode!=0)throw new InvalidOperationException(result.Error.Trim()+(result.RunId is null?"":" Journal-ID: "+result.RunId));
        if(elmFaults)
        {
            Print(ElmFaults.ParseWorker(result.Output,new(id,probeOptions![0])));
            return;
        }
        if(output is not null){var r=System.Text.Json.JsonSerializer.Deserialize<TelemetryRecording>(result.Output,ReportJson.Options)??throw new InvalidDataException("Leere Worker-Ausgabe.");Telemetry.Save(r,output);}
        Console.WriteLine(result.Output.Trim());
    }
    (string? Hash,string? Path) ProbeOptions(string confirmation)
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
    ProbeDriverBinding EcuWorkerBinding(int start)
    {
        if(args.Length < start || args[2] != "--internal-worker")
            throw new ArgumentException("Interner Worker. Öffentliche Befehle verwenden.");
        return ProbeDriverBinding.ForEcu(args[1],args[start..]);
    }
    switch(args[0]) {
        case "session-review": if(args.Length!=2)throw new ArgumentException("session-review CASE");Print(DiagnosticSession.Review(DiagnosticDossier.Load(args[1])));break;
        case "module-history": if(args.Length is <3 or >33)throw new ArgumentException("module-history FILE FILE [FILE ...]");Print(ModuleHistory.Review(args.Skip(1).Select(ReferenceScans.Load).ToArray()));break;
        case "recorder-plan": if(args.Length!=2)throw new ArgumentException("recorder-plan coolant|battery");Print(RecorderPlanner.Demo(args[1]));break;
        case "electrical-plan": if(args.Length!=2)throw new ArgumentException("electrical-plan CASE");Print(ElectricalReview.Review(DiagnosticDossier.Load(args[1])));break;
        case "trigger-review":
            if(args.Length!=9)throw new ArgumentException("trigger-review FILE METRIC below|above THRESHOLD HYSTERESIS BEFORE_S AFTER_S GAP_S");
            double TriggerArg(int i)=>double.TryParse(args[i],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var n)?n:throw new ArgumentException("Ungültiger Triggerparameter: "+args[i]);
            Print(TriggerCapture.Review(Telemetry.Load(args[1]),new(args[2],args[3],TriggerArg(4),TriggerArg(5),TriggerArg(6),TriggerArg(7),TriggerArg(8))));break;
        case "acquisition-plan":
            if(args.Length is not (2 or 3))throw new ArgumentException("acquisition-plan CASE [CATALOG]");
            Print(MeasurementAcquisitionPlan.Review(DiagnosticDossier.Load(args[1]),args.Length==3?MeasurementDefinitions.Load(args[2]):null));break;
        case "guided-signals": if(args.Length!=2)throw new ArgumentException("guided-signals CASE");Print(GuidedSignalPlan.Review(DiagnosticDossier.Load(args[1])));break;
        case "journal-review": if(args.Length!=2)throw new ArgumentException("journal-review FILE");Print(WorkerJournalReview.Load(args[1]));break;
        case "worker-check":
        {
            if(args.Length!=2 || args[1] is not ("j2534" or "elm"))
                throw new ArgumentException("worker-check j2534|elm");
            string architecture=RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
            var startup=WorkerCompatibility.InspectAsync(Environment.ProcessPath??throw new InvalidOperationException("Prozesspfad fehlt."),
                architecture,CancellationToken.None,requireElm:args[1]=="elm",requireEcuBinding:args[1]=="j2534").GetAwaiter().GetResult();
            Print(startup);
            return startup.Compatible?0:1;
        }
        case "probe-review":
            if(args.Length is not (2 or 3)||args[1]=="--journal"&&args.Length!=3)throw new ArgumentException("probe-review RESULT [JOURNAL] | probe-review --journal JOURNAL");
            Print(ProbeEvidenceReview.Load(args[1]=="--journal"?null:args[1],args.ElementAtOrDefault(2)));break;
        case "stand-session":
            if(args is [_,"sample",var standSlot])Print(StandSessions.Example(standSlot));
            else if(args is [_,"create",var vehicleKey,var ignitionId,var startUtc,var lever,var function,
                var manualStop,var logNote,var supplyFile,var graFile,var newLog])
            {
                var entry=StandSessions.Create(vehicleKey,ignitionId,startUtc=="-"?null:startUtc,lever,function,
                    manualStop,logNote=="-"?"":logNote,supplyFile=="-"?null:SupplyReplay.Load(supplyFile),
                    graFile=="-"?null:GraCycles.Load(graFile));
                StandSessions.SaveNew(entry,newLog);
                Print(new {entry.Source,entry.CycleId,saved=true});
            }
            else if(args is [_, "review", _] or [_, "review", _, _] or [_, "html", _, _] or [_, "html", _, _, _])
            {
                bool printSheet=args[1]=="html";
                var result=StandSessions.Review(StandSessions.Load(args[2]),
                    args.Length==(printSheet?5:4)?StandSessions.Load(args[3]):null);
                if(printSheet)
                {
                    OfflineEvidenceFiles.SaveHtml(args[^1],result.Html());
                    Print(new {result.Source,saved=true});
                }
                else Print(result);
            }
            else throw new ArgumentException("stand-session sample A|B | review A.json [B.json] | html A.json [B.json] NEW.html | create PROFILE ID UTC LEVER FUNCTION STOP NOTE SUPPLY GRA NEW.json");
            break;
        case "supply-review":
            if(args is [_,"sample"])Print(SupplyReplay.Example());
            else if(args is [_,var series])Print(SupplyReplay.Load(series));
            else if(args is [_,var seriesFile,var seriesHtml])
            {
                var archivedSeries=SupplyReplay.Load(seriesFile);
                OfflineEvidenceFiles.SaveHtml(seriesHtml,archivedSeries.Html());
                Print(new {archivedSeries.Source,archivedSeries.FirstStop,saved=true});
            }
            else throw new ArgumentException("supply-review sample | FILE.json [NEW.html]");
            break;
        case "reference-drive":
            Print(ReferenceDriveCommand.Run(args));
            break;
        case "freeze-coverage":
            if (args is not [_, var freezePath, var drivePath]) throw new ArgumentException("freeze-coverage VEHICLE.json LATER.json");
            Print(OperatingConditions.FreezeFrame(VehicleDataFile.Load(freezePath), Telemetry.Load(drivePath)));
            break;
        case "quality":
            if (args is not [_, "boost" or "key-on", var qualityPath]) throw new ArgumentException("quality boost|key-on FILE");
            Print(ObservationCoverage.Pressure(Telemetry.Load(qualityPath), args[1] == "boost"));
            break;
        case "next-check":
            if (args is [_, var dossierFile]) Print(NextInvestigation.FromDossier(DiagnosticDossier.Load(dossierFile)));
            else if (args is [_, "demo", var caseName]) Print(GraCycleLab.Run(caseName).Investigation);
            else throw new ArgumentException("next-check FILE | demo SCENARIO");
            break;
        case "gra-cycle":
            if (args is [_, "series", .. var files]) { Print(GraCycleSeries.Load(files)); break; }
            if(args is [_,"list"])Print(GraCycleLab.Cases.Select(c=>new {c.Id,c.Label}));
            else if(args is [_,"sample",var cycleExample,var slot])Print(GraCycleLab.Example(cycleExample,slot));
            else if(args is [_,"demo",var cycleScenario])Print(GraCycleLab.Run(cycleScenario));
            else if(args is [_,"compare",var firstCycle,var secondCycle])
                Print(GraCycles.Compare(GraCycles.Load(firstCycle),GraCycles.Load(secondCycle)));
            else if(args is [_,"html",var fileA,var fileB,var sheetFile])
            {
                var comparison=GraCycles.Compare(GraCycles.Load(fileA),GraCycles.Load(fileB));
                OfflineEvidenceFiles.SaveHtml(sheetFile,OfflineTestSheet.Cruise(comparison));
                Print(new {comparison.Source,comparison.Plan.Complete,saved=true});
            }
            else if(args is [_,"pack",var capturePath,var catalogPath,var profileId,var cycleId,var reportState,var volts,var targetFile])
            {
                decimal? supply=volts=="-" ? null : decimal.Parse(volts,System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture);
                var cycle=GraCycles.Create(GraRecording.ReadCapture(capturePath),GraRecording.LoadCatalog(catalogPath)
                    ?? throw new ArgumentException("Definitionskatalog fehlt."),profileId=="-"?null:profileId,cycleId,reportState,supply);
                GraCycles.SaveNew(cycle,targetFile);
                Print(new {cycle.Schema,cycle.Capture.Source,cycle.Context.CycleId,saved=true});
            }
            else if(args is [_,"suite"])
            {
                var runs=GraCycleLab.Cases.Select(c=>new {c.Id,passed=GraCycleLab.Passed(c.Id,GraCycleLab.Run(c.Id))}).ToArray();
                Print(new {source="simulation",passed=runs.Count(r=>r.passed),total=runs.Length,runs});
                if(runs.Any(r=>!r.passed))return 1;
            }
            else throw new ArgumentException("gra-cycle list | suite | sample SCENARIO A|B | demo SCENARIO | compare A.json B.json | html A.json B.json NEW.html | pack CAPTURE CATALOG PROFILE ID working|failed|unknown VOLTS NEW_FILE");
            break;
        case "motor-preview":
            if(args.Length is not (5 or 6))throw new ArgumentException("motor-preview ID PART SOFTWARE VERSION [DEFINITIONS.json] · fehlende Antwort als -");
            string? Field(int index)=>args[index]=="-" ? null : args[index];
            Print(GraRecording.MotorPreview(args[1], Field(2), Field(3), Field(4), args.ElementAtOrDefault(5)));break;
        case "stand-lab":
            if (args is [_, "list"]) Print(StandTestLab.Cases.Select(s=>new {s.Id,s.Label}));
            else if (args is [_, "run", var standId]) Print(StandTestLab.Run(standId));
            else if (args is [_, "suite"])
            {
                var runs=StandTestLab.Cases.Select(s=>StandTestLab.Run(s.Id)).ToArray();
                Print(new {source="simulation",passed=runs.Count(s=>s.Passed),total=runs.Length,runs});
                if(runs.Any(s=>!s.Passed))return 1;
            }
            else throw new ArgumentException("stand-lab list | run SCENARIO | suite");
            break;
        case "gra-review":
            if (args.Length is not (2 or 3)) throw new ArgumentException("gra-review CAPTURE.json [DEFINITIONS.json]");
            Print(GraRecording.Load(args[1],args.ElementAtOrDefault(2)));
            break;
        case "gra-lab":
            if (args is [_, "list"]) Print(GraLab.Scenarios.Select(s => new { s.Id, s.Label }));
            else if (args is [_, "run", var graId]) Print(GraLab.Run(graId));
            else if (args is [_, "capture", var exampleId]) Print(GraLab.Example(exampleId).Capture);
            else if (args is [_, "definitions"]) Print(GraLab.Example("expected").Catalog);
            else if (args is [_, "suite"])
            {
                var runs = GraLab.Scenarios.Select(s => new { s.Id, passed = GraLab.Passed(s.Id, GraLab.Run(s.Id)) }).ToArray();
                Print(new { source = "simulation", passed = runs.Count(r => r.passed), total = runs.Length, runs });
                if (runs.Any(x => !x.passed)) return 1;
            }
            else throw new ArgumentException("gra-lab list | run SCENARIO | capture SCENARIO | definitions | suite");
            break;
        case "elm-review":
        {
            if(args.Length is not (2 or 3))throw new ArgumentException("elm-review FILE.json [NEW.html]");
            var elmReport=ElmEvidence.Load(args[1]);
            if(args.Length==3)OfflineEvidenceFiles.SaveHtml(args[2],elmReport.Html());
            Print(elmReport);
            break;
        }
        case "elm-lab":
            if (args is [_, "list"]) Print(ElmLab.Scenarios.Select(x => new { x.Id, x.Label }));
            else if (args is [_, "capture", var elmScenario]) Print(ElmLab.Run(elmScenario).Result);
            else if (args is [_, "run", var scenarioId]) Print(ElmLab.Run(scenarioId));
            else if (args is [_, "suite"])
            {
                var runs = ElmLab.Scenarios.Select(x => ElmLab.Run(x.Id)).ToArray();
                Print(new { source = "simulation", passed = runs.Count(r => r.Passed), total = runs.Length, runs });
                if (runs.Any(x => !x.Passed)) return 1;
            }
            else throw new ArgumentException("elm-lab list | run SCENARIO | capture SCENARIO | suite");
            break;
        case "elm-fault-lab":
            if(args is [_,"run",var faultExample])Print(ElmFaultLab.Run(faultExample));
            else if(args is [_,"suite"])
            {
                var trials=ElmFaultLab.Names.Select(ElmFaultLab.Run).ToArray();
                Print(new {source="simulation",total=trials.Length,passed=trials.Count(t=>t.Passed),
                    cases=trials.Select(t=>new{t.Scenario,t.Passed,t.Result.Stage,t.Result.State})});
                if(trials.Any(t=>!t.Passed))return 1;
            }
            else throw new ArgumentException("elm-fault-lab suite | run SCENARIO");
            break;
        case "elm-battery":
        {
            if(args is not [_,_,_,var secText,"--confirm-stationary","--confirm-start-test"] || !new ElmPort(args[1],args[2]).Valid() ||
               !int.TryParse(secText,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int batSeconds) || !ElmBatteryTest.ValidSeconds(batSeconds))
                throw new ArgumentException("elm-battery COMn BINDING SEKUNDEN(15-60) --confirm-stationary --confirm-start-test erforderlich.");
            var batExe=Environment.ProcessPath??throw new InvalidOperationException("Prozesspfad fehlt.");
            var batArgs=new List<string>();
            if(Path.GetFileNameWithoutExtension(batExe).Equals("dotnet",StringComparison.OrdinalIgnoreCase))batArgs.Add(Assembly.GetEntryAssembly()!.Location);
            batArgs.AddRange(["_elm-battery-worker",args[1],"--internal-worker",args[2],secText,"--confirm-stationary","--confirm-start-test"]);
            var batResult=ProbeWorker.RunAsync(batExe,batArgs,TimeSpan.FromSeconds(ElmBatteryTest.WorkerSeconds(batSeconds)),CancellationToken.None).GetAwaiter().GetResult();
            if(batResult.ExitCode!=0)throw new InvalidOperationException(batResult.Error.Trim());
            Print(ElmBatteryTest.ParseWorker(batResult.Output,new(args[1],args[2]),batSeconds));
            break;
        }
        case "_elm-battery-worker":
            if(args is not [_,_,"--internal-worker",_,_,"--confirm-stationary","--confirm-start-test"] || !new ElmPort(args[1],args[3]).Valid() ||
               !int.TryParse(args[4],out int workerSeconds) || !ElmBatteryTest.ValidSeconds(workerSeconds))
                throw new ArgumentException("Interner Worker. Öffentliche Befehle verwenden.");
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("GD101 benötigt Windows.");
            Print(ElmWindows.Battery(new(args[1],args[3]),workerSeconds));
            break;
        case "battery-lab":
            if(args is [_,"list"])Print(ElmBatteryLab.Scenarios.Select(s=>new{id=s.Id,description=s.Description}));
            else if(args is [_,"run",var batScenario]){var bt=ElmBatteryLab.Run(batScenario);Print(new{bt.Scenario,bt.Passed,bt.Result.State,bt.Result.Message,bt.Result.Findings,points=bt.Result.Points.Count});}
            else if(args is [_,"suite"]){var bts=ElmBatteryLab.Scenarios.Select(s=>ElmBatteryLab.Run(s.Id)).ToArray();Print(new{source="simulation",total=bts.Length,passed=bts.Count(t=>t.Passed),trials=bts.Select(t=>new{t.Scenario,t.Passed,t.Result.State})});if(bts.Any(t=>!t.Passed))return 1;}
            else throw new ArgumentException("battery-lab list | run SCENARIO | suite");
            break;
        case "elm-data-lab":
            if(args is [_,"list"])Print(ElmDataLab.Scenarios.Select(s=>new{id=s.Id,description=s.Description}));
            else if(args is [_,"run",var dataScenario])Print(ElmDataLab.Run(dataScenario));
            else if(args is [_,"suite"]){var trials=ElmDataLab.Scenarios.Select(s=>ElmDataLab.Run(s.Id)).ToArray();Print(new{source="simulation",total=trials.Length,passed=trials.Count(t=>t.Passed),trials=trials.Select(t=>new{t.Scenario,t.Passed,t.Result.State})});if(trials.Any(t=>!t.Passed))return 1;}
            else if(args is [_,"review",var dataLab])Print(VehicleDataAnalysis.Analyze(ElmDataLab.Run(dataLab).Result.Data??throw new InvalidDataException("Keine Daten.")));
            else throw new ArgumentException("elm-data-lab list | run SCENARIO | review SCENARIO | suite");
            break;
        case "vehicle-history":
        {
            const string histUsage="vehicle-history (--store | DATEI.json DATEI.json ...) [--html AUSGABE.html] [--vehicle TEXT]";
            var histFiles=new List<string>();bool useStore=false;string? histHtml=null;string histVehicle="";
            for(int i=1;i<args.Length;i++)
            {
                if(args[i]=="--store")useStore=true;
                else if(args[i]=="--html"&&i+1<args.Length&&histHtml==null)histHtml=args[++i];
                else if(args[i]=="--vehicle"&&i+1<args.Length)histVehicle=args[++i];
                else if(!args[i].StartsWith("--",StringComparison.Ordinal))histFiles.Add(args[i]);
                else throw new ArgumentException(histUsage);
            }
            if(useStore==(histFiles.Count>0))throw new ArgumentException(histUsage);
            int skipped=0;IReadOnlyList<VehicleDataSnapshot> readings;
            if(useStore){var loaded=VehicleHistoryStore.Default.LoadAll();readings=loaded.Readings;skipped=loaded.Skipped;}
            else readings=histFiles.Select(VehicleDataFile.Load).ToArray();
            var history=VehicleHistory.Analyze(readings);
            if(histHtml!=null){if(!Path.GetExtension(histHtml).Equals(".html",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("HTML-Dateiendung erforderlich.");File.WriteAllText(histHtml,VehicleHistory.RenderHtml(history,histVehicle,DateTimeOffset.Now),new System.Text.UTF8Encoding(false));}
            Print(new{summary=VehicleHistory.Summary(history),skipped,history,html=histHtml});
            break;
        }
        case "history-lab":
            if(args is [_,"list"])Print(VehicleHistoryLab.Scenarios.Select(s=>new{id=s.Id,description=s.Description}));
            else if(args is [_,"run",var histScenario]){var ht=VehicleHistoryLab.Run(histScenario);Print(new{ht.Id,ht.Passed,summary=VehicleHistory.Summary(ht.Result),ht.Result.Findings,ht.Result.Trends});}
            else if(args is [_,"suite"]){var hts=VehicleHistoryLab.Scenarios.Select(s=>VehicleHistoryLab.Run(s.Id)).ToArray();Print(new{source="simulation",total=hts.Length,passed=hts.Count(t=>t.Passed),trials=hts.Select(t=>new{t.Id,t.Passed,summary=VehicleHistory.Summary(t.Result).Text})});if(hts.Any(t=>!t.Passed))return 1;}
            else throw new ArgumentException("history-lab list | run SZENARIO | suite");
            break;
        case "readiness-guide":
            if(args is [_,"--data-lab",var guideLab])Print(ReadinessGuide.Build(ElmDataLab.Run(guideLab).Result.Data??throw new InvalidDataException("Keine Daten.")));
            else if(args.Length==2)Print(ReadinessGuide.Build(VehicleDataFile.Load(args[1])));
            else throw new ArgumentException("readiness-guide (FAHRZEUGDATEN.json | --data-lab SZENARIO)");
            break;
        case "battery-history":
            if(args is [_,"--example"]){Print(BatteryHistory.Analyze(BatteryHistory.Example()));}
            else if(args is [_]||args is [_,_]){var bpath=args.Length==2?args[1]:BatteryHistory.DefaultPath;var recs=BatteryHistory.Load(bpath);Print(new{path=bpath,records=recs,findings=BatteryHistory.Analyze(recs)});}
            else throw new ArgumentException("battery-history [DATEI.json | --example]");
            break;
        case "vehicle-data-compare":
            if(args.Length!=3)throw new ArgumentException("vehicle-data-compare VORHER.json NACHHER.json");
            Print(VehicleDataFile.Compare(VehicleDataFile.Load(args[1]),VehicleDataFile.Load(args[2])));break;
        case "elm-data":
        {
            if(args is not [_,_,_,"--confirm-stationary-stable","--confirm-standard-read"] || !new ElmPort(args[1],args[2]).Valid())
                throw new ArgumentException("elm-data COMn BINDING --confirm-stationary-stable --confirm-standard-read erforderlich.");
            var dataExe=Environment.ProcessPath??throw new InvalidOperationException("Prozesspfad fehlt.");
            var dataArgs=new List<string>();
            if(Path.GetFileNameWithoutExtension(dataExe).Equals("dotnet",StringComparison.OrdinalIgnoreCase))dataArgs.Add(Assembly.GetEntryAssembly()!.Location);
            dataArgs.AddRange(["_elm-data-worker",args[1],"--internal-worker",args[2],"--confirm-stationary-stable","--confirm-standard-read"]);
            var dataResult=ProbeWorker.RunAsync(dataExe,dataArgs,TimeSpan.FromSeconds(ElmVehicleData.WorkerSeconds),CancellationToken.None).GetAwaiter().GetResult();
            if(dataResult.ExitCode!=0)throw new InvalidOperationException(dataResult.Error.Trim());
            var vehicleData=ElmVehicleData.ParseWorker(dataResult.Output,new(args[1],args[2]));
            Print(new{result=vehicleData,findings=vehicleData.Data is {} vd?VehicleDataAnalysis.Analyze(vd):null});
            break;
        }
        case "_elm-data-worker":
            if(args is not [_,_,"--internal-worker",_,"--confirm-stationary-stable","--confirm-standard-read"] || !new ElmPort(args[1],args[3]).Valid())
                throw new ArgumentException("Interner Worker. Öffentliche Befehle verwenden.");
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("GD101 benötigt Windows.");
            Print(ElmWindows.Data(new(args[1],args[3])));
            break;
        case "elm-live-lab":
            if(args is [_,"list"])Print(new{source="simulation",scenarios=ElmLiveLab.Scenarios.Select(x=>new{id=x.Id,description=x.Description})});
            else if(args is [_,"run",var liveExample])Print(ElmLiveLab.Run(liveExample));
            else if(args is [_,"suite"])
            {
                var trials=ElmLiveLab.Names.Select(ElmLiveLab.Run).ToArray();
                Print(new{source="simulation",total=trials.Length,passed=trials.Count(t=>t.Passed),
                    cases=trials.Select(t=>new{t.Scenario,t.Passed,t.Result.State,t.Result.CompleteSamples})});
                if(trials.Any(t=>!t.Passed))return 1;
            }
            else throw new ArgumentException("elm-live-lab list | run SCENARIO | suite");
            break;
        case "elm-faults":
            if(args is not [_,_,_,"--confirm-stationary-stable","--confirm-0100-03"] || !new ElmPort(args[1],args[2]).Valid())
                throw new ArgumentException("elm-faults COMn BINDING --confirm-stationary-stable --confirm-0100-03 erforderlich.");
            Worker("_elm-faults-worker",args[1],probeOptions:[args[2],"--confirm-stationary-stable","--confirm-0100-03"]);
            break;
        case "_elm-faults-worker":
            if(args is not [_,_,"--internal-worker",_,"--confirm-stationary-stable","--confirm-0100-03"] ||
                !new ElmPort(args[1],args[3]).Valid())throw new ArgumentException("Interner Worker. Öffentliche Befehle verwenden.");
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("GD101 benötigt Windows.");
            Print(ElmWindows.Faults(new(args[1],args[3])));
            break;
        case "elm-live":
        {
            bool liveExtended=args.Contains("--extended");
            if(liveExtended)args=args.Where(a=>a!="--extended").ToArray();
            string? liveOut=args.Length==9 && args[7]=="--out"?args[8]:null;
            if(args.Length is not (7 or 9) || args.Length==9 && liveOut==null ||
                args[..7] is not [_,_,_,var countText,var intervalText,"--confirm-stationary-stable" or ElmLive.DriveConsent,"--confirm-mode01"] || !new ElmPort(args[1],args[2]).Valid() ||
                !int.TryParse(countText,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int count) ||
                !int.TryParse(intervalText,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int interval) ||
                !new ElmLivePlan(count,interval,liveExtended).Valid)
                throw new ArgumentException("elm-live COMn BINDING MESSUNGEN(1-300) ABSTAND_S(1-10, erweitert ab 2) --confirm-stationary-stable|"+ElmLive.DriveConsent+" --confirm-mode01 [--extended] [--out NEU.json] erforderlich.");
            var plan=new ElmLivePlan(count,interval,liveExtended);
            var exe=Environment.ProcessPath??throw new InvalidOperationException("Prozesspfad fehlt.");
            var workerArgs=new List<string>();
            if(Path.GetFileNameWithoutExtension(exe).Equals("dotnet",StringComparison.OrdinalIgnoreCase))workerArgs.Add(Assembly.GetEntryAssembly()!.Location);
            workerArgs.AddRange(["_elm-live-worker",args[1],"--internal-worker",args[2],countText,intervalText,args[5],"--confirm-mode01"]);
            if(liveExtended)workerArgs.Add("--extended-values");
            using var cancellation=new CancellationTokenSource();
            ConsoleCancelEventHandler handler=(_,e)=>{e.Cancel=true;cancellation.Cancel();};
            Console.CancelKeyPress+=handler;
            WorkerResult result;
            try{result=ProbeWorker.RunAsync(exe,workerArgs,TimeSpan.FromSeconds(ElmLive.WorkerSeconds(plan)),cancellation.Token).GetAwaiter().GetResult();}
            finally{Console.CancelKeyPress-=handler;}
            if(result.ExitCode!=0)throw new InvalidOperationException(result.Error.Trim());
            var live=ElmLive.ParseWorker(result.Output,new(args[1],args[2]),plan);
            if(liveOut!=null && live.Recording!=null)DiagnosticDossier.SaveNewText(liveOut,ReportJson.Serialize(live.Recording));
            Print(live);
            break;
        }
        case "_elm-live-worker":
        {
            bool workerExtended=args.Length==9&&args[8]=="--extended-values";
            if(args[..Math.Min(args.Length,8)] is not [_,_,"--internal-worker",_,_,_,"--confirm-stationary-stable" or ElmLive.DriveConsent,"--confirm-mode01"] || args.Length is not (8 or 9) || args.Length==9&&!workerExtended ||
                !new ElmPort(args[1],args[3]).Valid() || !int.TryParse(args[4],out int liveCount) || !int.TryParse(args[5],out int liveInterval) ||
                !new ElmLivePlan(liveCount,liveInterval,workerExtended).Valid)throw new ArgumentException("Interner Worker. Öffentliche Befehle verwenden.");
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("GD101 benötigt Windows.");
            Print(ElmWindows.Live(new(args[1],args[3]),new(liveCount,liveInterval,workerExtended)));
        }
            break;
        case "elm-ports":
            if (args.Length != 1) throw new ArgumentException("elm-ports");
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("GD101-Erkennung benötigt Windows.");
            Print(ElmWindows.Discover());
            break;
        case "elm-probe":
            if (args is not [_, _, _, "--confirm-stationary"] || !new ElmPort(args[1], args[2]).Valid())
                throw new ArgumentException("elm-probe COMn BINDING --confirm-stationary erforderlich (einmal ATI und bei gültiger Kennung ATRV).");
            Worker("_elm-worker", args[1], probeOptions: [args[2]]);
            break;
        case "_elm-worker":
            if (args is not [_, _, "--internal-worker", _] || !new ElmPort(args[1], args[3]).Valid())
                throw new ArgumentException("Interner Worker. Öffentliche Befehle verwenden.");
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("GD101 benötigt Windows.");
            Print(ElmWindows.Probe(new(args[1], args[3])));
            break;
        case "probe-lab":
            if(args.Length==2&&args[1]=="list")Print(new{source="simulation",scenarios=VirtualProbeLab.Scenarios});
            else if(args.Length==3&&args[1]=="run"){var run=VirtualProbeLab.Run(args[2]);Print(run);if(!run.MatchesExpectation)return 1;}
            else if(args.Length==2&&args[1]=="suite"){var suite=VirtualProbeLab.Suite();Print(new{source="simulation",passed=suite.Count(x=>x.MatchesExpectation),total=suite.Count,runs=suite});if(suite.Any(x=>!x.MatchesExpectation))return 1;}
            else throw new ArgumentException("probe-lab list | probe-lab run SCENARIO | probe-lab suite");break;
        case "lifecycle-lab":
            if(args.Length==2&&args[1]=="suite"){var lifecycle=VirtualLifecycleLab.Suite();Print(new{source="simulation",passed=lifecycle.Count(x=>x.MatchesExpectation),total=lifecycle.Count,runs=lifecycle});if(lifecycle.Any(x=>!x.MatchesExpectation))return 1;}
            else if(args.Length==3&&args[1]=="run"){var lifecycle=VirtualLifecycleLab.Run(args[2]);Print(lifecycle);if(!lifecycle.MatchesExpectation)return 1;}
            else throw new ArgumentException("lifecycle-lab suite | lifecycle-lab run SCENARIO");break;
        case "adapter-lab":
            if(args.Length==2&&args[1]=="list")Print(new{source="simulation",scenarios=VirtualAdapterLab.Scenarios});
            else if(args.Length==3&&args[1]=="run"){var adapterRun=VirtualAdapterLab.Run(args[2]);Print(adapterRun);if(!adapterRun.MatchesExpectation)return 1;}
            else if(args.Length==2&&args[1]=="suite"){var adapterSuite=VirtualAdapterLab.Suite();Print(new{source="simulation",passed=adapterSuite.Count(r=>r.MatchesExpectation),total=adapterSuite.Count,runs=adapterSuite});if(adapterSuite.Any(r=>!r.MatchesExpectation))return 1;}
            else throw new ArgumentException("adapter-lab list | adapter-lab run SCENARIO | adapter-lab suite");break;
        case "telemetry-lab":
            if(args.Length==2&&args[1]=="list")Print(new{source="simulation",scenarios=VirtualTelemetryLab.Scenarios});
            else if(args.Length==3&&args[1]=="recording")Print(VirtualTelemetryLab.Create(args[2]));
            else if(args.Length==3&&args[1]=="dossier")Print(VirtualTelemetryLab.Dossier(args[2]));
            else throw new ArgumentException("telemetry-lab list | telemetry-lab recording SCENARIO | telemetry-lab dossier SCENARIO");break;
        case "correlation-review":
            if(args.Length<5||!double.TryParse(args[2],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var correlationGap))throw new ArgumentException("correlation-review FILE GAP_S METRIC METRIC [METRIC ...]");
            Print(SignalCorrelation.Review(Telemetry.Load(args[1]),args[3..],correlationGap));break;
        case "vehicle-lab":
            if(args.Length==2&&args[1]=="list")Print(new{source="simulation",scenarios=VirtualVehicleLab.Scenarios,checks=VirtualVehicleLab.Checks});
            else if(args.Length>=3&&(args[1] is "run" or "dossier")){
                var vehicleRun=VirtualVehicleLab.Run(args[2],args.Skip(3).ToArray());
                if(args[1]=="dossier")Print(vehicleRun.Dossier);else Print(vehicleRun);
            }else throw new ArgumentException("vehicle-lab list | vehicle-lab run SCENARIO [CHECK ...] | vehicle-lab dossier SCENARIO [CHECK ...]");break;
        case "lab":
            if(args.Length==2&&args[1]=="list")Print(new{source="simulation",operations=VirtualEcuLab.Operations,scenarios=VirtualEcuLab.Scenarios});
            else if(args.Length==4&&args[1]=="run"){var run=VirtualEcuLab.Run(args[2],args[3]);Print(run);if(!run.MatchesExpectation)return 1;}
            else if(args.Length==2&&args[1]=="suite"){var suite=VirtualEcuLab.Suite();Print(new{source="simulation",passed=suite.Count(r=>r.MatchesExpectation),total=suite.Count,runs=suite});if(suite.Any(r=>!r.MatchesExpectation))return 1;}
            else throw new ArgumentException("lab list | lab run OP SCENARIO | lab suite");break;
        case "workflow-review": if(args.Length!=3)throw new ArgumentException("workflow-review PACKAGE CASE");Print(DeclarativeWorkflow.Review(DeclarativeWorkflow.Load(args[1]),DiagnosticDossier.Load(args[2])));break;
        case "workflow-validate": if(args.Length!=2)throw new ArgumentException("workflow-validate PACKAGE");Print(DeclarativeWorkflow.Load(args[1]));break;
        case "repeat-signals": if(args.Length!=3)throw new ArgumentException("repeat-signals BEFORE AFTER");Print(RepeatEvidence.Review(DiagnosticDossier.Load(args[1]),DiagnosticDossier.Load(args[2])));break;
        case "investigation": if(args.Length!=2)throw new ArgumentException("investigation FILE");Print(InvestigationPlan.Review(DiagnosticDossier.Load(args[1])));break;
        case "csv-preview": if(args.Length!=3)throw new ArgumentException("csv-preview CSV SEP (semicolon, comma, tab)");Print(ExternalMeasurements.Preview(ExternalMeasurements.ReadSnapshot(args[1]),args[2] switch{"semicolon"=>";","comma"=>",","tab"=>"\t",_=>throw new ArgumentException("Unbekanntes Trennzeichen.")}));break;
        case "hypotheses": if(args.Length!=2)throw new ArgumentException("hypotheses FILE");Print(HypothesisWorkbench.Review(DiagnosticDossier.Load(args[1])));break;
        case "bench": if(args.Length>2)throw new ArgumentException("bench [iterations]");Print(OfflineBenchmark.Run(args.Length==2?int.Parse(args[1]):5));break;
        case "dossier": Print(DossierCommands.Run(args));break;
        case "fault-case-demo": if(args.Length!=1)throw new ArgumentException("fault-case-demo");Print(FaultCases.Demo());break;
        case "fault-case-review": if(args.Length!=2)throw new ArgumentException("fault-case-review FILE");Print(FaultCases.Review(FaultCases.Load(args[1])));break;
        case "fault-case-html": if(args.Length!=3)throw new ArgumentException("fault-case-html FILE NEW_HTML");var caseReport=FaultCases.Review(FaultCases.Load(args[1]));FaultCases.SaveHtml(args[2],caseReport);Print(new{source=caseReport.Source,path=args[2],privacy="private-review-before-sharing"});break;
        case "csv-suggest":
        {
            if(args.Length is not (2 or 4)||args.Length==4&&args[2]!="--start")throw new ArgumentException("csv-suggest CSV [--start ISO_WITH_OFFSET]");
            var suggestion=CsvAutoMapping.Suggest(ExternalMeasurements.ReadSnapshot(args[1]));
            if(args.Length==2){Print(suggestion);break;}
            Print(suggestion.ToMapping(ExternalMeasurements.ExplicitStart(args[3])));break;
        }
        case "csv-import":
            if(args.Length!=4)throw new ArgumentException("csv-import CSV MAPPING NEW_JSON");
            var imported=ExternalMeasurements.Load(args[1],ExternalMeasurements.LoadMapping(args[2]));
            using(var output=new FileStream(args[3],FileMode.CreateNew,FileAccess.Write)){System.Text.Json.JsonSerializer.Serialize(output,imported,ReportJson.Options);}
            Print(new{source=imported.Source,frames=imported.Frames.Count,path=args[3]});break;
        case "package-review": if(args.Length!=2)throw new ArgumentException("package-review PACKAGE");Print(OfflineDiagnosticPackages.Load(args[1]));break;
        case "repair-compare": if(args.Length!=4)throw new ArgumentException("repair-compare PACKAGE BEFORE AFTER");Print(RepairComparison.Compare(OfflineDiagnosticPackages.Load(args[1]),Telemetry.Load(args[2]),Telemetry.Load(args[3])));break;
        case "event-review": if(args.Length!=3)throw new ArgumentException("event-review PACKAGE TELEMETRY");Print(OfflineDiagnosticPackages.Review(OfflineDiagnosticPackages.Load(args[1]),Telemetry.Load(args[2])));break;
        case "workspace-review": if(args.Length!=2)throw new ArgumentException("workspace-review FILE");Print(MeasurementWorkspaces.Review(MeasurementWorkspaces.Load(args[1])));break;
        case "series-review":
            if(args.Length<5||!double.TryParse(args[2],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var seriesGap)||!double.TryParse(args[3],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var seriesSpan))throw new ArgumentException("series-review FILE GAP_S CONSTANT_S METRIC [METRIC ...]");
            Print(TimeSeriesDiagnostics.Review(Telemetry.Load(args[1]),args[4..],seriesGap,seriesSpan));break;
        case "measurement-review": if(args.Length!=3)throw new ArgumentException("measurement-review FILE SELECTION_JSON");Print(MeasurementWorkbench.Review(Telemetry.Load(args[1]),MeasurementWorkbench.LoadSelection(args[2])));break;
        case "digital-review": if(args.Length!=2)throw new ArgumentException("digital-review FILE");Print(DigitalSignals.Review(DigitalSignals.Load(args[1])));break;
        case "digital-demo": if(args.Length!=1)throw new ArgumentException("digital-demo");Print(DigitalSignals.Demo());break;
        case "inventory-template": if(args.Length!=1)throw new ArgumentException("inventory-template");Print(ModuleInventory.Empty());break;
        case "standard-obd-review": if(args.Length!=5)throw new ArgumentException("standard-obd-review READINESS MODE03 MODE07 MODE0A (use - for missing)");Print(StandardObdReview.Analyze(args[1]=="-"?null:args[1],args[2]=="-"?null:args[2],args[3]=="-"?null:args[3],args[4]=="-"?null:args[4]));break;
        case "gd101-tp20" when args is [_, "supervise"] or [_, "supervise", _]:
        {
            using var cancelGateway=new CancellationTokenSource();
            ConsoleCancelEventHandler handler=(_,e)=>{e.Cancel=true;cancelGateway.Cancel();};
            Console.CancelKeyPress+=handler;
            try
            {
                var test=GatewayRehearsal.RunAsync(Environment.ProcessPath??throw new InvalidOperationException("Prozesspfad fehlt."),
                    RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(),
                    args.Length==3 ? args[2] : "ok",cancelGateway.Token).GetAwaiter().GetResult();
                Print(test);
                return test.State is "simulated" or "supply-stop" or "read-timeout" or "unexpected-id" or "cleanup-unconfirmed" ? 0 : 1;
            }
            finally { Console.CancelKeyPress-=handler; }
        }
        case "gd101-tp20":
            if(args is [_, "plan"]) Print(Gd101Tp20.Plan());
            else if(args is [_, "inspect", var traceFile]) Print(Tp20Observation.Load(traceFile));
            else if(args is [_, "gateway-record", var gatewayFile]) Print(Tp20GatewayObservation.Load(gatewayFile));
            else if(args is [_, "gateway-trace", var gatewayTraceFile]) Print(Tp20GatewayTrace.Load(gatewayTraceFile));
            else if(args is [_, "abi", var abiTarget]) Print(Tp20NativeLab.Run(abiTarget));
            else if(args is [_, "abi", var abiId, var abiCase]) Print(Tp20NativeLab.Run(abiId,abiCase));
            else if(args is [_, "long-sample", var longTarget]) Print(Gd101Tp20Lab.LongSample(longTarget));
            else if(args is [_, "sample", var tpTarget]) Print(Gd101Tp20Lab.Sample(tpTarget));
            else if(args is [_, "simulate", var tpDemo]) Print(Gd101Tp20.Review(Gd101Tp20Lab.Sample(tpDemo)));
            else if(args is [_, "review", var tpFile]) Print(Gd101Tp20.Load(tpFile));
            else throw new ArgumentException("gd101-tp20 plan | gateway-trace FILE | gateway-record FILE | inspect FILE | abi 19|03|16 [SCENARIO] | long-sample 19|03|16 | sample 19|03|16 | simulate 19|03|16 | review FILE");
            break;
        case "gd101-id":
            if(args is [_, "simulate", var firstId]) Print(Gd101IdentityLab.Run(firstId));
            else if(args is [_, "simulate", var testId, var idScenario]) Print(Gd101IdentityLab.Run(testId,idScenario));
            else if(args is [_, "sample", var idSample]) Print(Gd101IdentityLab.Sample(idSample));
            else if(args is [_, "review", var idFile]) Print(Gd101Identity.Load(idFile));
            else throw new ArgumentException("gd101-id simulate 19|03|16 [ok|no-route|kwp|wrong-id|silent|supply|negative|close] | sample 19|03|16 | review FILE");
            break;
        case "gra-direct":
            if(args is [_, "sample", var moduleId]) Print(GraDirectLab.Sample(moduleId));
            else if(args is [_, "review", var directPath]) Print(GraDirectRead.Load(directPath));
            else if(args is [_, "simulate", var targetId, var directScenario]) Print(GraDirectLab.Run(targetId,directScenario));
            else throw new ArgumentException("gra-direct sample 03|16 | review FILE | simulate 03|16 identity|faults|mismatch|supply|silent|negative");
            break;
        case "gra-module-faults":
            if(args.Length!=2) throw new ArgumentException("gra-module-faults demo|FILE");
            if(args[1]=="demo") Print(GraModuleFaults.Demo());
            else Print(GraModuleFaults.Load(args[1]));
            break;
        case "reference-plan": if(args.Length!=3)throw new ArgumentException("reference-plan FILE cruise|coolant|battery|general");Print(ReferenceScanPlan.Build(ReferenceScans.Load(args[1]),args[2]));break;
        case "reference-template": if(args.Length!=2)throw new ArgumentException("reference-template carport|autodiag|other");var referenceTemplate=ReferenceScans.Template(args[1]);ReferenceScans.Validate(referenceTemplate);Print(referenceTemplate);break;
        case "reference-review": if(args.Length!=2)throw new ArgumentException("reference-review FILE");Print(ReferenceScans.Load(args[1]));break;
        case "reference-compare": if(args.Length!=3)throw new ArgumentException("reference-compare REFERENCE CANDIDATE");Print(ReferenceScans.Compare(ReferenceScans.Load(args[1]),ReferenceScans.Load(args[2])));break;
        case "inventory-review": if(args.Length!=2)throw new ArgumentException("inventory-review FILE");Print(ModuleInventory.Review(ModuleInventory.Load(args[1])));break;
        case "route-review": if(args.Length!=2)throw new ArgumentException("route-review FILE");Print(RouteTimelineReview.Analyze(new ScriptedRouteTransport(RouteTimelineReview.Load(args[1]))));break;
        case "kwp-offline": if(args.Length!=4)throw new ArgumentException("kwp-offline local|identity ID_HEX HEX");Print(KwpOffline.Decode(args[1],Convert.ToByte(args[2],16),args[3]));break;
        case "tp20-offline": if(args.Length!=2)throw new ArgumentException("tp20-offline FILE");Print(Tp20Offline.Load(args[1]));break;
        case "freeze-offline": if(args.Length!=4)throw new ArgumentException("freeze-offline PID_HEX FRAME_HEX HEX");Print(FreezeFrameOffline.Decode(Convert.ToByte(args[1],16),Convert.ToByte(args[2],16),args[3]));break;
        case "agent": Print(AgentCommands.Run(args));break;
        case "history": Print(HistoryCommands.Run(args));break;
        case "definition-profiles": if(args.Length is not (2 or 6))throw new ArgumentException("definition-profiles FILE [MODULE PART VERSION PROTOCOL]");Print(MeasurementDefinitions.Profiles(MeasurementDefinitions.Load(args[1]),args.Length==6?new EcuFingerprint(args[2],args[3],args[4],args[5]):null));break;
        case "definitions": if(args.Length!=2)throw new ArgumentException("definitions FILE");Print(MeasurementDefinitions.Load(args[1]));break;
        case "signal-decode": if(args.Length!=8)throw new ArgumentException("signal-decode FILE ID MODULE PART VERSION PROTOCOL HEX");Print(MeasurementDefinitions.Decode(MeasurementDefinitions.Load(args[1]),args[2],new EcuFingerprint(args[3],args[4],args[5],args[6]),args[7]));break;
        case "uds-trace": if(args.Length!=2)throw new ArgumentException("uds-trace FILE");Print(OfflineUdsTrace.Load(args[1]));break;
        case "telemetry-compare": if(args.Length<4)throw new ArgumentException("telemetry-compare FILE PRIMARY SECONDARY [--window SECONDS]");Print(TelemetryComparison.Compare(Telemetry.Load(args[1]),args[2],args[3],int.Parse(Option("--window")??"0")));break;
        case "uds-demo": if(args.Length!=3)throw new ArgumentException("uds-demo OP SCENARIO");Print(UdsRead.Demo(UdsRead.ParseOperation(args[1]),args[2]));break;
        case "uds-offline": if(args.Length!=3)throw new ArgumentException("uds-offline OP HEX");Print(UdsRead.Offline(UdsRead.ParseOperation(args[1]),args[2]));break;
        case "engine-uds":
            if(args.Length<5||args[3]!="--confirm-stationary"||args[4]!="--confirm-engine-route")throw new ArgumentException("engine-uds DRIVER OP --confirm-stationary --confirm-engine-route --sha256 HASH --dll-path PATH. Nur nach geprüfter Adapterprobe und bestätigter Motorroute.");
            _=UdsRead.ParseOperation(args[2]);
            var engineBinding=ProbeDriverBinding.ForEcu(args[1],args[5..]);
            Worker("_engine-uds-worker",args[1],udsOperation:args[2],probeOptions:engineBinding.Options());break;
        case "_engine-uds-worker":
            Print(StandardObd.ReadEngineUds(EcuWorkerBinding(4),UdsRead.ParseOperation(args[3])));break;
        case "modules": if(args.Length!=1)throw new ArgumentException("modules");Print(VehicleCatalog.Describe());break;
        case "plan": if(args.Length>2)throw new ArgumentException("plan [ID]");if(args.Length==2)Print(Workshop.Get(args[1]));else Print(Workshop.Plans);break;
        case "signal-assess": if(args.Length!=2)throw new ArgumentException("signal-assess FILE");if(new FileInfo(args[1]).Length>64000)throw new InvalidDataException("Signalmatrix zu groß.");Print(SignalMatrix.Analyze(File.ReadAllText(args[1])));break;
        case "live-review":
        {
            const string liveUsage="live-review FILE [--engine diesel|benzin] [--motor TEXT]";
            if(args.Length<2)throw new ArgumentException(liveUsage);
            EngineKind liveKind=EngineKind.Unknown;string? motor=null;
            for(int i=2;i<args.Length;i+=2)
            {
                if(i+1>=args.Length)throw new ArgumentException(liveUsage);
                switch(args[i])
                {
                    case "--engine": liveKind=args[i+1] switch{"diesel"=>EngineKind.Diesel,"benzin"=>EngineKind.Petrol,_=>throw new ArgumentException(liveUsage)};break;
                    case "--motor": motor=args[i+1];break;
                    default: throw new ArgumentException(liveUsage);
                }
            }
            if(liveKind==EngineKind.Unknown)liveKind=VehicleProfileHints.FromText(motor);
            Print(LiveAnalysis.Analyze(Telemetry.Load(args[1]),liveKind,VehicleProfileHints.DisplacementLiters(motor),VehicleProfileHints.TurboExpected(motor,liveKind)));break;
        }
        case "visit-report":
        {
            const string usage="visit-report OUTPUT.html [--live MESSUNG.json] [--codes P0128,...|--no-codes|--fault-lab SZENARIO] [--data-lab SZENARIO] [--history-lab SZENARIO|--history-store] [--ambient GRAD] [--vehicle TEXT] [--notes DATEI.txt]";
            if(args.Length<2)throw new ArgumentException(usage);
            TelemetryRecording? visitRec=null;IReadOnlyList<VisitFaultSection>? visitFaults=null;bool faultSim=false;double? visitAmbient=null;string visitVehicle="",visitNotes="";VehicleDataSnapshot? visitData=null;VehicleHistoryResult? visitHistory=null;
            for(int i=2;i<args.Length;i++)
            {
                string opt=args[i];if(i+1>=args.Length&&opt is not ("--no-codes" or "--history-store"))throw new ArgumentException(usage);
                switch(opt)
                {
                    case "--live" when visitRec==null: visitRec=Telemetry.Load(args[++i]);break;
                    case "--codes" when visitFaults==null: visitFaults=VisitReport.FromCodes(args[++i].Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(c=>System.Text.RegularExpressions.Regex.IsMatch(c,"^[PCBU][0-9A-F]{4}$")?c:throw new ArgumentException("Ungültiger Fehlercode: "+c)).ToArray());break;
                    case "--no-codes" when visitFaults==null: visitFaults=VisitReport.FromCodes([]);break;
                    case "--fault-lab" when visitFaults==null: visitFaults=VisitReport.FromElm(ElmFaultLab.Run(args[++i]).Result);faultSim=true;break;
                    case "--ambient" when visitAmbient==null: visitAmbient=double.Parse(args[++i],System.Globalization.CultureInfo.InvariantCulture);break;
                    case "--data-lab" when visitData==null: visitData=ElmDataLab.Run(args[++i]).Result.Data;break;
                    case "--history-lab" when visitHistory==null: visitHistory=VehicleHistory.Analyze(VehicleHistoryLab.Series(args[++i]));break;
                    case "--history-store" when visitHistory==null: visitHistory=VehicleHistory.Analyze(VehicleHistoryStore.Default.LoadAll().Readings);break;
                    case "--vehicle": visitVehicle=args[++i];break;
                    case "--notes": var notesFile=new FileInfo(args[++i]);if(notesFile.Length>VisitReport.MaxNotes*4)throw new InvalidDataException("Notizdatei zu groß.");visitNotes=File.ReadAllText(notesFile.FullName);break;
                    default: throw new ArgumentException(usage);
                }
            }
            VisitReport.Save(args[1],new(DateTimeOffset.Now,visitVehicle,visitNotes,visitFaults,faultSim,visitRec,visitAmbient,visitData,null,visitHistory));
            Print(new{path=args[1],faults=visitFaults!=null,live=visitRec!=null,simulated=faultSim||visitRec?.Source is "simulation" or ElmLive.SimulationSource});
            break;
        }
        case "freeze-story":
            if(args.Length!=2)throw new ArgumentException("freeze-story VEHICLE_DATA_JSON");
            Print(FreezeFrameStory.Read(VehicleDataFile.Load(args[1]))?? throw new InvalidOperationException("Kein Freeze Frame in der Datei."));break;
        case "dtc-guide":
            if(args.Length<2)throw new ArgumentException("dtc-guide CODE [CODE ...]");
            Print(args.Skip(1).Select(DtcGuide.For).ToArray());break;
        case "thermostat-compare":
            if(args.Length!=3)throw new ArgumentException("thermostat-compare BEFORE.json AFTER.json");
            Print(ThermostatComparison.Compare(Telemetry.Load(args[1]),Telemetry.Load(args[2])));break;
        case "thermostat-review":
            if(args.Length<2)throw new ArgumentException("thermostat-review FILE [--ambient GRAD] [--codes P0128,...|--no-codes]");
            double? ambient=null;IReadOnlyList<string>? thermoCodes=null;
            for(int i=2;i<args.Length;i++)
            {
                if(args[i]=="--ambient"&&i+1<args.Length&&ambient==null)ambient=double.Parse(args[++i],System.Globalization.CultureInfo.InvariantCulture);
                else if(args[i]=="--codes"&&i+1<args.Length&&thermoCodes==null)thermoCodes=args[++i].Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(c=>System.Text.RegularExpressions.Regex.IsMatch(c,"^[PCBU][0-9A-F]{4}$")?c:throw new ArgumentException("Ungültiger Fehlercode: "+c)).ToArray();
                else if(args[i]=="--no-codes"&&thermoCodes==null)thermoCodes=[];
                else throw new ArgumentException("thermostat-review FILE [--ambient GRAD] [--codes P0128,...|--no-codes]");
            }
            Print(ThermostatAnalysis.Analyze(Telemetry.Load(args[1]),new(ambient,thermoCodes)));break;
        case "telemetry-review": if(args.Length!=2)throw new ArgumentException("telemetry-review FILE");Print(RecordingReview.Analyze(Telemetry.Load(args[1])));break;
        case "uds-dtc-decode": if(args.Length!=2)throw new ArgumentException("uds-dtc-decode HEX");Print(UdsEvidence.Dtcs(args[1]));break;
        case "uds-identity-decode": if(args.Length!=2)throw new ArgumentException("uds-identity-decode HEX");Print(UdsEvidence.Identity(args[1]));break;
        case "dtc-info": if(args.Length!=2)throw new ArgumentException("dtc-info CODE");Print(DtcCatalog.Describe(args[1].Trim().ToUpperInvariant()));break;
        case "dtc-decode": if(args.Length!=2)throw new ArgumentException("dtc-decode HEX (ISO-TP Nutzdaten)");Print(ObdFaults.ParseHex(args[1]));break;
        case "workshop-html": if(args.Length!=3)throw new ArgumentException("workshop-html SIGNAL-CSV OUTPUT.html");if(new FileInfo(args[1]).Length>64000)throw new InvalidDataException("Signalmatrix zu groß.");var evidence=SignalMatrix.Analyze(File.ReadAllText(args[1]));WorkshopHtml.Save(args[2],"Tempomat · manuelle Auswertung",evidence.Source,ReportJson.Serialize(evidence));Print(new{source=evidence.Source,path=args[2]});break;
        case "support-info": if(args.Length!=1)throw new ArgumentException("support-info");Print(new{schema="autodiag.support-info.v1",version=AppVersion.Value,platform=OperatingSystem.IsWindows()?"Windows":OperatingSystem.IsLinux()?"Linux":OperatingSystem.IsMacOS()?"macOS":"Other",architecture=RuntimeInformation.ProcessArchitecture.ToString(),nativeMessageSize=StandardObd.NativeMessageSize,operationalLogging=OperationalLog.Enabled,liveScope="experimental",privacy="review-before-sharing; no raw data or device identifiers"});break;
        case "driver-check": if(args.Length!=2)throw new ArgumentException("driver-check DRIVER");Print(DriverInspection.Inspect(Drivers.Discover().SingleOrDefault(x=>x.Id==args[1])??throw new ArgumentException("Treiber nicht gefunden.")));break;
        case "driver-file-check":
            if(args.Length is not (2 or 4)||args.Length==4&&args[2]!="--sha256")throw new ArgumentException("driver-file-check FILE [--sha256 HASH]");
            var expected=args.ElementAtOrDefault(3);
            ProbeDriverBinding.ValidateExpectation(expected,null);
            var fileCheck=DriverInspection.InspectFile(args[1]);
            if(expected is not null)fileCheck=fileCheck with{MatchesExpectedSha256=ProbeDriverBinding.MatchesHash(fileCheck.Sha256,expected)};
            Print(fileCheck);
            if(fileCheck.MatchesExpectedSha256==false)return 1;
            break;
        case "route-decode": if(args.Length!=2||args[1].Length>64)throw new ArgumentException("route-decode HEX");Print(RouteCheck.Interpret(Convert.FromHexString(args[1]),"offline-unverified"));break;
        case "obd-route": case "obd-faults": case "obd-snapshot":
            if(args.Length<3||args[2]!="--confirm-stationary")
                throw new ArgumentException(args[0]+" DRIVER --confirm-stationary --sha256 HASH --dll-path PATH. Erst nach geprüfter Adapterprobe im Stand.");
            bool saveSnapshot=args[0]=="obd-snapshot" && args.Length==9 && args[7]=="--out" &&
                !string.IsNullOrWhiteSpace(args[8]) && !args[8].StartsWith("--");
            var ecuBinding=ProbeDriverBinding.ForEcu(args[1],saveSnapshot?args[3..7]:args[3..]);
            string operation=args[0] switch {"obd-route"=>"_route-worker","obd-faults"=>"_fault-worker",_=>"_obd-worker"};
            Worker(operation,args[1],saveSnapshot?args[8]:null,probeOptions:ecuBinding.Options());break;
        case "_route-worker": Print(StandardObd.ReadRoute(EcuWorkerBinding(3)));break;
        case "drivers": Print(new {source="windows-registry",supported=OperatingSystem.IsWindows(),drivers=Drivers.Discover()});break;
        case "probe":
            _=ProbeOptions("--confirm");
            Worker("_probe-worker",args[1],probeOptions:args[3..]);
            break;
        case "_probe-worker":
            var (probeHash,probePath)=ProbeOptions("--internal-worker");
            Print(Drivers.Probe(args[1],probeHash,probePath) with{JournalRunId=WorkerStageJournal.CurrentRun});
            break;
        case "_fault-worker": Print(StandardObd.ReadFaults(EcuWorkerBinding(3)));break;
        case "_obd-worker": Print(StandardObd.ReadSnapshot(EcuWorkerBinding(3)));break;
        case "scan": RequireDemo();Print(new {source=Demo.Source,vehicle=Demo.Vehicle,modules=Demo.Modules});break;
        case "faults": RequireDemo();Print(new {source=Demo.Source,scenario=GetScenario(),faults=Demo.Faults(GetScenario())});break;
        case "cruise": RequireDemo();var session=new CruiseSession(GetScenario());var step=Option("--step");if(step is not null) session.Capture(step);else foreach(var s in CruiseSession.Steps) session.Capture(s.Id);var report=session.Report();var path=Option("--out");if(path is not null) ReportJson.Save(report,path);Print(report);break;
        case "telemetry": RequireDemo();var recording=Telemetry.MakeDemo(int.Parse(Option("--seconds")??"120"),args.Contains("--cold"));var outPath=Option("--out");if(outPath is not null)Telemetry.Save(recording,outPath);Print(recording);break;
        case "replay": if(args.Length<2)throw new ArgumentException("replay FILE [--csv FILE]");var replay=Telemetry.Load(args[1]);var csv=Option("--csv");if(csv is not null)Telemetry.Csv(replay,csv);Print(replay);break;
        case "assess": if(args.Length!=2)throw new ArgumentException("assess FILE");Print(CruiseAnalysis.Evaluate(ReportJson.Load(args[1])));break;
        case "report": if(args.Length!=2) throw new ArgumentException("report FILE");Print(ReportJson.Load(args[1]));break;
        default: throw new ArgumentException("Unbekannter Befehl: "+args[0]);
    }
    return 0;
}
try
{
    if(args is ["_gateway-lab",var labId,var labCase] && Guid.TryParseExact(labId,"N",out var token))
    {
        Console.WriteLine(ReportJson.Serialize(GatewayRehearsal.Simulate(token,labCase)));
        return 0;
    }
    // The portable launcher checks the actual app host before opening the UI.
    // No driver discovery, user profile, database or hardware operations here.
    if(args is ["runtime-check", "x64" or "x86"])
    {
        var arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var version = Environment.Version;
        var compatible = arch == args[1] && version.Major == 10 && version.Minor == 0;
        Console.WriteLine(ReportJson.Serialize(new { architecture = arch, runtime = version.ToString(), compatible }));
        return compatible ? 0 : 2;
    }
    if(args.Length>0 && args[0]=="status")
    {
        WriteStatus();
        return 0;
    }
    return Run(args);
}
catch(Exception ex){Console.Error.WriteLine(ReportJson.Serialize(new {error=ex.Message,type=ex.GetType().Name,details=ex is AggregateException aggregate?aggregate.Flatten().InnerExceptions.Select(e=>e.Message).Take(8).ToArray():Array.Empty<string>()}));return 1;}
