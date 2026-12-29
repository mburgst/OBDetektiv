using OBDetektiv.Core;
using OBDetektiv.History;
using OBDetektiv.J2534;
const string statusFailureVariable="OBDETEKTIV_TEST_STATUS_FAILURE";
// Child process fixtures only: no driver calls or vehicle access.
if(args is ["status"])
{
    Console.Write(ReportJson.Serialize(new{version=AppVersion.Value,architecture="X86",nativeMessageSize=4152,
        mode="read-only-development",pinnedEcu=true,hardwareProbe=true}));
    if(Environment.GetEnvironmentVariable(statusFailureVariable)=="1") Environment.ExitCode=17;
    return;
}
if(args.Length==1&&args[0]=="--worker-fixture-echo"){Console.Write("fixture-ok");return;}
if(args.Length==1&&args[0]=="--worker-fixture-journal")
{
    if(!OperationalLog.Enabled || WorkerStageJournal.CurrentRun is null)throw new Exception("Missing fixture journal");
    WorkerStageJournal.Record(WorkerStage.Open,StageState.Enter);
    WorkerStageJournal.Record(WorkerStage.Open,StageState.Failed);
    Environment.ExitCode=1;
    return;
}
if(args.Length==1&&args[0]=="--worker-fixture-hang"){Thread.Sleep(10000);return;}
if(args.Length==1&&args[0]=="--worker-fixture-large"){Console.Write(new string('x',2*1024*1024+1));return;}

// Status, journal and timeout fixtures must not JIT the entire suite in every child process.
RunOfflineChecks(args);

static void RunOfflineChecks(string[] args)
{
void Assert(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("PASS: "+message);}
// Set the root before the first access. Test children inherit it from this process.
using var checkProfile = new CheckProfile();
SnapshotContractChecks.Run(Assert);
if (args is ["--snapshot-contracts"]) return; // Isolated subset, no child processes.
AdapterAccessChecks.Run(Assert);
SyntheticChannelChecks.Run(Assert);
OfflineDataBoundaryChecks.Run(Assert);
GatewayContractChecks.Run(Assert);
OfflineStorageChecks.Run(Assert);
SnapshotReplyChecks.Run(Assert);
VisitIntegrityChecks.Run(Assert);
AssessmentTextChecks.Run(Assert);
TripAndProfileChecks.Run(Assert);
OfflineReportBoundaryChecks.Run(Assert);
OfflineImportContractChecks.Run(Assert);
VisitEvidenceChecks.Run(Assert);
BindingEvidenceChecks.Run(Assert);
ObservationBoundaryChecks.Run(Assert);
OfflineMeasurementContractChecks.Run(Assert);
OfflineSeriesLimits.Run(Assert);
ElmLinkChecks.Run(Assert);
ArchiveEdgeChecks.Run(Assert);
ContractEdgeChecks.Run(Assert);
OfflineProtocolChecks.Run(Assert);
OfflineIdentityContractChecks.Run(Assert);
AnalysisBoundaryChecks.Run(Assert);
OfflineReviewLimits.Run(Assert);
OfflineBoundaryContracts.Run(Assert);
GraEvidenceLimits.Run(Assert);
EngineSessionChecks.Run(Assert);
OfflineFrameChecks.Run(Assert);
OfflineConditionChecks.Run(Assert);
StoredEvidenceChecks.Run(Assert);
ReportIntegrityChecks.Run(Assert);
SnapshotAssessmentChecks.Run(Assert);
VisitComparisonChecks.Run(Assert);
VisitTimeAlignmentChecks.Run(Assert);
ManeuverComparisonChecks.Run(Assert);
ManeuverRecurrenceChecks.Run(Assert);
EvidenceBoundaryChecks.Run(Assert);
OfflineStandMatrix.Run(Assert);
CsvBoundaryChecks.Run(Assert);
OfflineReplayMatrix.Run(Assert);
BoundaryMatrixChecks.Run(Assert);
AdaptiveChecks.Run(Assert);
ElmChecks.Run(Assert);
ElmFaultChecks.Run(Assert);
AppPathChecks.Run(Assert);
ElmLiveChecks.Run(Assert);
LiveAnalysisChecks.Run(Assert);
ThermostatChecks.Run(Assert);
VisitReportChecks.Run(Assert);
VisitPersistenceChecks.Run(Assert);
VehicleDataChecks.Run(Assert);
BatteryChecks.Run(Assert);
VehicleCompareChecks.Run(Assert);
UsedCarChecks.Run(Assert);
VehicleHistoryChecks.Run(Assert);
ReadinessBatteryChecks.Run(Assert);
ExtendedLiveChecks.Run(Assert);
AirflowBoostChecks.Run(Assert);
CsvAutoMappingChecks.Run(Assert);
OverallPictureChecks.Run(Assert);
ThermostatComparisonChecks.Run(Assert);
DtcGuideChecks.Run(Assert);
FreezeFrameStoryChecks.Run(Assert);
FaultHistoryChecks.Run(Assert);
UrgencyConsumptionChecks.Run(Assert);
GarageChecks.Run(Assert);
DossierChecks.Run(Assert);
VinMaskChecks.Run(Assert);
Round18Checks.Run(Assert);
TripChecks.Run(Assert);
LiveTileChecks.Run(Assert);
DtcSearchChecks.Run(Assert);
CoolingCodeChecks.Run(Assert);
VisitSummaryChecks.Run(Assert);
DriveChartChecks.Run(Assert);
KeyOnChecks.Run(Assert);
LocalDataChecks.Run(Assert);
ProfileChecks.Run(Assert);
GraModuleFaultChecks.Run(Assert);
GraDirectChecks.Run(Assert);
Gd101IdentityChecks.Run(Assert);
Gd101Tp20Checks.Run(Assert);
Tp20AbiChecks.Run(Assert);
GatewayTraceChecks.Run(Assert);
GatewayRehearsalChecks.Run(Assert);
GraChecks.Run(Assert);
StandChecks.Run(Assert);
GraCycleChecks.Run(Assert);
TestSheetChecks.Run(Assert);
StandSessionChecks.Run(Assert);
CruiseSession Full(Scenario s){var x=new CruiseSession(s);foreach(var step in CruiseSession.Steps)x.Capture(step.Id);return x;}
Assert(new CruiseSession(Scenario.Healthy).Results.All(x=>x.Observation==Observation.NotTested),"Initial state not tested");
Assert(Full(Scenario.Healthy).Results.All(x=>x.Observation==Observation.Changed),"Healthy demo changes");
Assert(Full(Scenario.ResumeFault).Results.Single(x=>x.Id=="resume").Observation==Observation.NoChange,"Resume no change");
Assert(Full(Scenario.BrakeStuck).Results.Single(x=>x.Id=="brake") is {Before:true,During:true},"Brake stuck active");
Assert(Full(Scenario.NoData).Results.All(x=>x.Observation==Observation.Missing),"Missing never reported as pass");
Assert(new CruiseSession(Scenario.Healthy).Report().Findings.Any(x=>x.Contains("unvollständig")),"Incomplete explicitly flagged");
var path=Path.GetTempFileName();try{ReportJson.Save(Full(Scenario.ResumeFault).Report(),path);var read=ReportJson.Load(path);Assert(read.Source=="simulation"&&read.Results.Count==8,"JSON round trip and source");File.WriteAllText(path,"{}");try{ReportJson.Load(path);throw new Exception("Invalid report accepted");}catch(InvalidDataException){Console.WriteLine("PASS: Invalid report rejected");}
File.WriteAllBytes(path,new byte[2]);Assert(Drivers.PeArchitecture(path)=="unbekannt","Malformed PE rejected");}finally{File.Delete(path);}
Assert(Full(Scenario.Healthy).Results.Single(x=>x.Id=="off") is {Before:true,During:false},"OFF signal direction");
Assert(CruiseAnalysis.Evaluate(Full(Scenario.ResumeFault).Report()).Hypotheses.Any(x=>x.Category=="Schalter / Signalpfad"),"Structured hypothesis");
Assert(CruiseAnalysis.Evaluate(Full(Scenario.NoData).Report()).Hypotheses.Any(x=>x.Category=="Datenlücke"),"Missing evidence is explicit");
var temp=ObdMode01.Pids.Single(x=>x.Key=="coolant");var rpm=ObdMode01.Pids.Single(x=>x.Key=="rpm");var volts=ObdMode01.Pids.Single(x=>x.Key=="voltage");
Assert(ObdMode01.Decode(temp,new byte[]{0x41,0x05,130}).Value==90,"Coolant scaling");
Assert(ObdMode01.Decode(rpm,new byte[]{0x41,0x0C,0x1F,0x40}).Value==2000,"RPM scaling");
Assert(ObdMode01.Decode(volts,new byte[]{0x41,0x42,0x30,0xD4}).Value==12.5,"Voltage scaling");
Assert(ObdMode01.Decode(rpm,new byte[]{0x41,0x0C,0xFF}).Value is null,"Truncated frame rejected");
Assert(ObdMode01.Decode(temp,new byte[]{0x41,0x0D,130}).Quality=="invalid-response","Wrong PID rejected");
Assert(ObdMode01.Supports(0,new byte[]{0x41,0,8,0,0,1},5)&&ObdMode01.Supports(0,new byte[]{0x41,0,8,0,0,1},32)&&!ObdMode01.Supports(0,new byte[]{0x41,0,8,0,0,1},6),"PID bitmap bit ordering");
Assert(StandardObd.NativeMessageSize==4152,"Native message layout 04.04");
var demo=Telemetry.MakeDemo(120,true);Telemetry.Validate(demo);Assert(demo.Frames.Count==120&&demo.Frames[^1].Values.Single(x=>x.Id=="coolant").Value<70,"Synthetic cold scenario");
var tmp=Path.GetTempFileName();try{Telemetry.Save(demo,tmp);Assert(Telemetry.Load(tmp).Frames.Count==120,"Telemetry roundtrip");Telemetry.Csv(demo,tmp);Assert(File.ReadLines(tmp).Count()==1+120*ObdMode01.Pids.Count,"CSV row count");try{Telemetry.Validate(demo with{Source="obd-mode01-experimental"});throw new Exception("Source relabel accepted");}catch(InvalidDataException){Console.WriteLine("PASS: Synthetic data cannot be trivially relabelled");}}finally{File.Delete(tmp);}
Assert(Workshop.Plans.Count==6&&Workshop.Get("cruise").Checks.Any(x=>x.Module=="16 / 01"),"Vehicle-specific plan catalog");
var matrix=SignalMatrix.Analyze(SignalMatrix.Template);
Assert(matrix.Source=="manual-unverified"&&matrix.Findings.All(f=>f.Result.Contains("unvollständig")||f.Result.Contains("Keine vollständigen")),"Empty matrix never yields good signal");
var testMatrix=SignalMatrix.Analyze("step;channel;before;during;after\nresume;16;0;1;0\nresume;01;0;0;0\noff;16;1;0;0\noff;01;1;0;0");
Assert(testMatrix.Findings.Single(f=>f.Step=="resume").Result.Contains("Motorwert unverändert"),"Compare steering and engine signal");
Assert(testMatrix.Findings.Single(f=>f.Step=="off").Result.Contains("wie erwartet"),"Latching OFF semantics");
var stuck=SignalMatrix.Analyze("step;channel;before;during;after\nbrake-pedal;01;1;1;1");
Assert(stuck.Findings.Single(x=>x.Step=="brake-pedal").Result.Contains("auffällig"),"Stuck brake is not a pass");
void RejectWith<TException>(Action a,string label) where TException : Exception
{
    try { a(); }
    catch(TException) { Console.WriteLine("PASS: "+label); return; }
    throw new Exception("Accepted: "+label);
}
void Reject(Action a,string label)=>RejectWith<InvalidDataException>(a,label);
Reject(()=>SignalMatrix.Analyze("step;channel;before;during;after\nset;01;0;1;0\nset;01;0;1;0"),"Duplicate signal rejected");
Reject(()=>SignalMatrix.Analyze("step;channel;before;during;after\nset;01;0;2;0"),"Invalid bit rejected");
var dtcs=ObdFaults.ParseHex("43 02 04 20 01 33");Assert(dtcs.Codes.SequenceEqual(new[]{"P0420","P0133"})&&dtcs.Source=="offline-unverified","Mode03 CAN decoding");
Assert(ObdFaults.Decode(0xC1,0x23)=="U0123"&&ObdFaults.Decode(0x80,0x12)=="B0012"&&ObdFaults.Decode(0x40,0x12)=="C0012","DTC categories");
Assert(ObdFaults.ParseHex("43 00").Codes.Count==0,"Positive zero DTC response");
Reject(()=>ObdFaults.ParseHex("43 02 04 20"),"Truncated DTC reply rejected");
Reject(()=>ObdFaults.ParseHex("7F 03 21"),"Negative reply never zero faults");
Reject(()=>ObdFaults.ParseHex("43 01 00 00"),"Null DTC rejected");
var review=RecordingReview.Analyze(Telemetry.MakeDemo(601,true));Assert(review.Source=="simulation"&&review.DurationSeconds==600&&review.Observations.Any(x=>x.Contains("unter 75")),"Cold demo descriptive analysis");
var shortReview=RecordingReview.Analyze(Telemetry.MakeDemo(1));Assert(shortReview.Observations.Any(x=>x.Contains("zu kurz")),"Snapshot not sufficient for warm-up");
Assert(WorkshopHtml.Render("<x>","manual-unverified","<script>alert(1)</script>").Contains("&lt;script&gt;")&&!WorkshopHtml.Render("x","x","<script>").Contains("<script>"),"HTML injection escaped");
var ud=UdsEvidence.Dtcs("59 02 0F 12 34 56 89");Assert(ud.Records.Single().RawCode=="123456"&&ud.Records[0].SupportedSetFlags.SequenceEqual(new[]{"testFailed","confirmedDtc"})&&ud.Records[0].UnsupportedSetBits=="80","UDS status mask respects unsupported bits");
Reject(()=>UdsEvidence.Dtcs("59 02 FF 12 34"),"Truncated UDS DTC rejected");
Reject(()=>UdsEvidence.Dtcs("7F 19 78"),"UDS negative response rejected");
Assert(UdsEvidence.Identity("62 F1 89 30 30 31 32").PrintableAscii=="0012","Offline ECU identity ASCII preview");
Reject(()=>UdsEvidence.Identity("62 F1 90 30"),"VIN identifier excluded");
Assert(VehicleCatalog.Q5.Count==10&&VehicleCatalog.Q5.All(m=>m.CanRoute is null&&m.Status=="Nicht geprüft"),"Catalog does not imply installed modules or physical CAN routing");
Assert(UdsRead.Request(UdsReadOperation.PartNumber).SequenceEqual(new byte[]{0x22,0xF1,0x87}),"Named UDS part request");
Assert(UdsRead.Request(UdsReadOperation.FaultStatus).SequenceEqual(new byte[]{0x19,0x02,0xFF}),"Named UDS fault mask request");
foreach(var op in Enum.GetValues<UdsReadOperation>()) {
    Assert(UdsRead.Demo(op,"positive").Reply.Kind==UdsReplyKind.Positive,"UDS positive "+op);
    var denied=UdsRead.Demo(op,"unsupported");Assert(denied.Reply.Kind==UdsReplyKind.Negative&&denied.Faults is null&&denied.Identity is null&&denied.Source=="simulation","UDS denial stays distinct "+op);
    Assert(UdsRead.Demo(op,"pending").Reply.Kind==UdsReplyKind.Pending,"UDS pending "+op);
    Assert(UdsRead.Demo(op,"truncated").Reply.Kind==UdsReplyKind.Invalid,"UDS truncated "+op);
}
Assert(UdsRead.Offline(UdsReadOperation.PartNumber,"62 F1 88 30").Reply.Kind==UdsReplyKind.Unrelated,"Wrong DID not accepted");
Assert(UdsRead.Offline(UdsReadOperation.FaultStatus,"59 02 0F").Faults?.Records.Count==0,"Positive empty mask response distinguished from missing");
Assert(UdsRead.Offline(UdsReadOperation.FaultStatus,"7F 22 78").Reply.Kind==UdsReplyKind.Unrelated,"Wrong service pending ignored");
Assert(UdsRead.Offline(UdsReadOperation.FaultStatus,"59 02 FF 12").Reply.Kind==UdsReplyKind.Invalid,"Partial DTC record rejected");
Assert(EngineEnvelope.Extract(6,0,8,8,new byte[]{0,0,7,0xE8,0x62,0xF1,0x87,0x41})!.SequenceEqual(new byte[]{0x62,0xF1,0x87,0x41}),"ISO15765 normal receive envelope");
Assert(EngineEnvelope.Extract(6,2,8,8,new byte[]{0,0,7,0xE8,0x62,0xF1,0x87,0x41}) is null,"Start indication ignored");
Assert(EngineEnvelope.Extract(6,0,8,8,new byte[]{0,0,7,0xE9,0x62,0xF1,0x87,0x41}) is null,"Other responder ignored");
Reject(()=>EngineEnvelope.Extract(6,0,8,0,new byte[]{0,0,7,0xE8,0x62,0xF1,0x87,0x41}),"Ambiguous ExtraDataIndex rejected");
var fp=new EcuFingerprint("DEMO","DEMO-A","0001","synthetic");
var bitDef=new SignalDefinition("switch","Demo switch","bool",fp,"AA01",3,2,1,"big",false,1,0,2,"Original fixture","synthetic");
var signedDef=new SignalDefinition("temp","Demo temp","°C",fp,"AA02",4,2,2,"little",true,0.5,0,null,"Original fixture","synthetic");
var defs=new DefinitionCatalog("autodiag.definitions.v1",[bitDef,signedDef]);
Assert(MeasurementDefinitions.Decode(defs,"switch",fp,"AA0104") is {Value:1,Source:"simulation"},"Bit definition active");
Assert(MeasurementDefinitions.Decode(defs,"switch",fp,"AA0100").Value==0,"Bit definition inactive");
Assert(MeasurementDefinitions.Decode(defs,"temp",fp,"AA02FCFF").Value==-2,"Signed little endian scaling");
Assert(MeasurementDefinitions.Decode(defs,"temp",fp with{SoftwareVersion="0002"},"AA02FCFF") is {Value:null,Quality:"identity-mismatch"},"Wrong ECU version rejected");
Assert(MeasurementDefinitions.Decode(defs,"switch",fp,"AA0204").Value is null,"Wrong prefix rejected");
Assert(MeasurementDefinitions.Decode(defs,"switch",fp,"AA01").Value is null,"Wrong payload length rejected");
Reject(()=>MeasurementDefinitions.Validate(defs with{Signals=[bitDef,bitDef]}),"Duplicate definition rejected");
Reject(()=>MeasurementDefinitions.Validate(defs with{Signals=[bitDef with{Offset=3}]}),"Out of bounds definition rejected");
Reject(()=>MeasurementDefinitions.Validate(defs with{Signals=[bitDef with{Validation="unverified"}]}),"Synthetic fingerprint cannot be relabelled");
var manualDef=bitDef with{Ecu=new("16","NOT-A-REAL-ECU","0001","uds"),ResponsePrefixHex="62AAAA",PayloadBytes=4,Offset=3,Validation="unverified"};
Assert(MeasurementDefinitions.Decode(defs with{Signals=[manualDef]},"switch",manualDef.Ecu,"62AAAA04") is {Source:"manual-unverified",Quality:"unverified-definition",Value:1},"Manual definition never becomes live evidence");
TraceResult Trace(params TimedReply[] replies)=>OfflineUdsTrace.Evaluate(UdsReadOperation.PartNumber,new ScriptedReadTransport(replies));
Assert(Trace(new(0,"62F18841"),new(100,"7F2278"),new(200,"62F18741")) is {Outcome:"positive",Events.Count:3},"Trace ignores unrelated and handles pending");
Assert(Trace(new TimedReply(10,"7F2278")) is {Outcome:"no-final-response",Final:null},"Pending only is not positive");
Assert(Trace(new TimedReply(4001,"62F18741")) is {Outcome:"deadline-exceeded",Final:null},"Trace deadline");
Assert(Trace(Enumerable.Range(0,9).Select(i=>new TimedReply(i,"7F2278")).ToArray()).Outcome=="pending-limit","Trace pending budget");
Assert(Trace(new TimedReply(20,"7F2231")) is {Outcome:"negative",Final.Identity:null},"Negative trace has no identity");
Reject(()=>Trace(new(20,"7F2278"),new(10,"62F18741")),"Out of order trace rejected");
var comparison=TelemetryComparison.Compare(demo,"coolant","iat",60);
Assert(comparison is {DurationSeconds:60,PairedFrames:61,Source:"simulation"}&&comparison.MeanDifference.HasValue,"Same-unit comparison and time window");
Assert(TelemetryComparison.Compare(demo,"coolant","rpm").MeanDifference is null,"Unlike units never subtracted");
Assert(TelemetryComparison.Describe([],"coolant") is {Available:0,Last:null,LastAgeSeconds:null},"Empty series is missing");
var missingFrames=demo.Frames.Take(2).Select((f,i)=>f with{Values=f.Values.Select(v=>v.Id=="coolant"&&i==1?v with{Value=null}:v).ToArray()}).ToArray();
Assert(TelemetryComparison.Describe(missingFrames,"coolant") is {Available:1,LastAgeSeconds:1},"Stale sample age explicit");
var preset=new PlotPreset("autodiag.plot-preset.v1","coolant","rpm",60);
var presetFile=Path.GetTempFileName();try{PlotPresets.Save(preset,presetFile);Assert(PlotPresets.Load(presetFile)==preset,"Plot preset roundtrip");}finally{File.Delete(presetFile);}
Reject(()=>PlotPresets.Validate(preset with{Primary="unknown"}),"Unknown preset metric rejected");
var historyDir=Path.Combine(Path.GetTempPath(),"autodiag-checks-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(historyDir);
try{
    OfflineImportBoundaryChecks.Verify(historyDir, Assert);
    HistoryBoundaryChecks.Run(historyDir, Full(Scenario.Healthy).Report(), Full(Scenario.ResumeFault).Report(), Assert);
    var db=Path.Combine(historyDir,"history.db");var hs=new HistoryStore(db);
    var q=hs.AddVehicle("PRIVATE-OWNER", "Audi Q5 8R", "2.0 TDI",2010,"Unknown");
    var other=hs.AddVehicle("Other", "Vehicle", "Unknown",2005,"Unknown");
    Assert(new HistoryStore(db).Vehicles().Count==2,"SQLite persistent profiles");
    var t1=Telemetry.MakeDemo(120,true);var t2=Telemetry.MakeDemo(120,false);
    t2=t2 with{Frames=t2.Frames.Select((f,i)=>f with{CapturedAt=t1.Frames[0].CapturedAt.AddDays(1).AddSeconds(i)}).ToArray()};
    var a=hs.Add(q.Id,"telemetry",ReportJson.Serialize(t1),"PRIVATE-NOTE",218000);
    var b=hs.Add(q.Id,"telemetry",ReportJson.Serialize(t2),"After",218100);
    var x=hs.Add(other.Id,"telemetry",ReportJson.Serialize(t2),"Other");
    Assert(new HistoryStore(db).Entries(q.Id).Select(i=>i.Id).SequenceEqual(new[]{b.Id,a.Id}),"History chronology and profile separation");
    Assert(hs.Get(a.Id).Item==a,"History entry persistence");
    Assert(hs.Compare(a.Id,b.Id).Kind=="telemetry","Before/after telemetry comparison");
    Reject(()=>hs.Compare(b.Id,a.Id),"Reversed chronology rejected");
    Reject(()=>hs.Compare(a.Id,x.Id),"Cross-profile comparison rejected");
    var realish=t2 with{Source="obd-mode01-experimental",Frames=t2.Frames.Select(f=>f with{Values=f.Values.Select(v=>v with{Quality="ok"}).ToArray()}).ToArray()};
    var c=hs.Add(q.Id,"telemetry",ReportJson.Serialize(realish),"Synthetic test of import boundary");
    Assert(c.Source=="unverified-obd-mode01","Imported OBD source remains unverified");
    Reject(()=>hs.Compare(a.Id,c.Id),"Simulation never compared to OBD import");
    var note=hs.Maintenance(q.Id,"PRIVATE-NOTE","Thermostat",218050);
    RejectWith<InvalidOperationException>(()=>hs.ShareSummary(note.Id),"Private maintenance excluded from support summary");
    var summary=ReportJson.Serialize(hs.ShareSummary(a.Id));
    Assert(!summary.Contains("PRIVATE")&&!summary.Contains(q.Id)&&!summary.Contains(a.Id)&&!summary.Contains("218000")&&!summary.Contains("capturedAt"),"Support summary excludes identifiers, notes, mileage, timestamps");
    var f1=ObdFaults.Parse(new byte[]{0x43,1,1,0x33},"obd-mode03-experimental","7E8");
    var f2=ObdFaults.Parse(new byte[]{0x43,0},"obd-mode03-experimental","7E8");
    var when=DateTimeOffset.UtcNow.AddDays(-1);
    Reject(()=>hs.Add(q.Id,"faults",ReportJson.Serialize(f1),"Missing time"),"Fault import requires capture timestamp");
    var d1=hs.Add(q.Id,"faults",ReportJson.Serialize(f1),"Before",captured:when);
    var d2=hs.Add(q.Id,"faults",ReportJson.Serialize(f2),"After",captured:when.AddHours(1));
    var viaElm=hs.Add(q.Id,"faults",ReportJson.Serialize(f2 with {Source="elm-mode03-experimental"}),"ELM",captured:when.AddHours(2));
    Reject(()=>HistoryFaultCases.Create(hs,d1.Id,viaElm.Id),"No cross-transport fault case");
    Reject(()=>hs.Compare(d1.Id,viaElm.Id),"No cross-transport history comparison");
    Assert(ReportJson.Serialize(hs.Compare(d1.Id,d2.Id)).Contains("notReportedInLaterResponse"),"Positive DTC responses compare without repair assertion");
    var fcHistory=HistoryFaultCases.Create(hs,d1.Id,d2.Id);
    Assert(fcHistory.Source=="manual-unverified"&&FaultCases.Review(fcHistory).Comparison!.NotReportedLater.SequenceEqual(new[]{"P0133"}),"History fault-case preserves source and code difference");
    Reject(()=>HistoryFaultCases.Create(hs,d2.Id,d1.Id),"Reversed fault history rejected");
    Reject(()=>HistoryFaultCases.Create(hs,a.Id,d2.Id),"Non-DTC history rejected");
    var otherDtc=hs.Add(other.Id,"faults",ReportJson.Serialize(f2),"Other",captured:when.AddHours(1));
    Reject(()=>HistoryFaultCases.Create(hs,d1.Id,otherDtc.Id),"Cross-profile fault-case rejected");
    Reject(()=>hs.Add(q.Id,"faults",ReportJson.Serialize(f2 with{Status="timeout"}),"Failed",captured:when),"Failed DTC request never stored as empty list");
    Reject(()=>hs.Add(q.Id,"faults",ReportJson.Serialize(f1 with{Codes=[]}),"Inconsistent",captured:when),"DTC payload mismatch rejected");
    Assert(HistoryStore.ParseCapture("2026-12-12T10:00:00+01:00").Offset==TimeSpan.FromHours(1),"Offset parsed");
    Reject(()=>HistoryStore.ParseCapture("2026-12-12T10:00:00"),"Timestamp without timezone rejected");
    var export=Path.Combine(historyDir,"export.json");HistoryStore.WriteNew(export,hs.Get(a.Id).Payload);
    Assert(hs.Import(other.Id,"telemetry",export,"Imported").Source=="simulation","Private payload export/import retains source");
    try{HistoryStore.WriteNew(export,"replacement");throw new Exception("Overwrite accepted");}catch(IOException){Console.WriteLine("PASS: Export never overwrites");}
    try{hs.DeleteVehicle(q.Id);throw new Exception("Profile with entries deleted");}catch(Microsoft.Data.Sqlite.SqliteException){Console.WriteLine("PASS: Profile deletion restricted");}
    Assert(hs.DeleteEntry(note.Id)&&!hs.Entries(q.Id).Any(i=>i.Id==note.Id),"Explicit entry deletion");
}finally{Directory.Delete(historyDir,true);}
Console.WriteLine("All v0.6 checks passed.");

// v0.7 deterministic agent; no adapter calls.
const string header="step;channel;before;during;after\n";
var transferAgent=AdaptiveDiagnosis.Cruise(header+"resume;16;0;1;0\nresume;01;0;0;0","automatic");
Assert(transferAgent.NextStep?.Id=="transfer-resume"&&transferAgent.Source=="manual-unverified","Agent prioritizes observed transfer mismatch over missing signals");
Assert(transferAgent.Evidence.Single(x=>x.Id=="clutch.01").State==EvidenceState.NotApplicable&&!transferAgent.Suggestions.Any(x=>x.Id=="collect-clutch"),"Automatic excludes clutch pedal");
var bothAgent=AdaptiveDiagnosis.Cruise(header+"resume;16;0;0;0\nresume;01;0;0;0","manual");
Assert(bothAgent.NextStep?.Id=="lever-resume","Two unchanged channels select signal-origin verification");
var brakeAgent=AdaptiveDiagnosis.Cruise(header+"resume;16;0;1;0\nresume;01;0;0;0\nbrake-pedal;01;1;1;1","manual");
Assert(brakeAgent.NextStep?.Id=="verify-brake-pedal","Pedal verification precedes lever investigation");
var unknownAgent=AdaptiveDiagnosis.Cruise(SignalMatrix.Template);
Assert(unknownAgent.NextStep?.Id=="gearbox"&&unknownAgent.Evidence.All(x=>x.State==EvidenceState.Missing),"Missing evidence remains missing, gearbox requested");
var partialAgent=AdaptiveDiagnosis.Cruise(header+"set;16;0;1;0","automatic");
Assert(!partialAgent.Suggestions.Any(x=>x.Id=="transfer-set")&&partialAgent.Suggestions.Any(x=>x.Id=="collect-set"),"Missing receiving signal is not a transfer failure");
Assert(AdaptiveDiagnosis.Cruise(header+"on;16;0;1;1\noff;16;1;0;0","automatic").Evidence.Where(x=>x.Id is "on.16" or "off.16").All(x=>x.State==EvidenceState.Expected),"Latched switches use distinct expected transitions");
Reject(()=>AdaptiveDiagnosis.Cruise(SignalMatrix.Template,"wrong"),"Unknown gearbox value rejected");
Assert(AdaptiveDiagnosis.CruiseDemo(Full(Scenario.ResumeFault).Report()).NextStep?.Id=="demo-verify-resume","Demo fault prioritized and never promoted to manual");
var demoAgent=AdaptiveDiagnosis.TelemetryReview("coolant",Telemetry.MakeDemo(120));
Assert(demoAgent.Source=="simulation"&&demoAgent.Suggestions.All(x=>x.Action.StartsWith("Nur als Demo-Prüfplan")),"Demo telemetry suggestions explicitly synthetic");
var snapshotAgent=AdaptiveDiagnosis.TelemetryReview("battery",Telemetry.MakeDemo(1));
Assert(snapshotAgent.NextStep?.Id=="time-series","One sample cannot become a trend");
Reject(()=>AdaptiveDiagnosis.TelemetryReview("battery",Telemetry.MakeDemo(1),"cold-start"),"Incompatible operating context rejected");
var descending=Telemetry.MakeDemo(2);var agentFrameFirst=descending.Frames[0];var agentFrameLast=descending.Frames[1];
agentFrameFirst=agentFrameFirst with{Values=agentFrameFirst.Values.Select(v=>v.Id=="coolant"?v with{Value=90}:v).ToArray()};
agentFrameLast=agentFrameLast with{Values=agentFrameLast.Values.Select(v=>v.Id=="coolant"?v with{Value=80}:v).ToArray()};
descending=descending with{Frames=[agentFrameFirst,agentFrameLast]};
Assert(AdaptiveDiagnosis.TelemetryReview("coolant",descending,"warm-engine").NextStep?.Id=="warm-drop","Reported warm context plus falling endpoints chooses trend verification");
Assert(AdaptiveDiagnosis.TelemetryReview("coolant",descending,"unknown").NextStep?.Id=="cold-context","Same data without context asks for context");
var emptyFault=ObdFaults.ParseHex("43 00") with{Source="obd-mode03-experimental",Responder="7E8"};
Assert(AdaptiveDiagnosis.Faults(emptyFault).NextStep?.Id=="oem-scan","Positive empty standard DTC list never ends diagnosis");
Reject(()=>AdaptiveDiagnosis.Faults(emptyFault with{Status="timeout"}),"Failed DTC capture cannot become positive evidence");
var agentDir=Path.Combine(Path.GetTempPath(),"autodiag-agent-"+Guid.NewGuid().ToString("N"));
try{
    var store=new HistoryStore(Path.Combine(agentDir,"history.db"));var profile=store.AddVehicle("Demo","Q5","unknown",2010,"unknown");
    var entry=store.Add(profile.Id,"telemetry",ReportJson.Serialize(descending),"Demo");
    var historical=HistoryAdvice.Review(store,entry.Id,"coolant");
    Assert(historical.Historical&&historical.EntryId==entry.Id&&historical.Report.Source=="simulation","Historical agent preserves capture context and source");
    Reject(()=>HistoryAdvice.Review(store,entry.Id,"cruise"),"Historical topic mismatch rejected");
}finally{if(Directory.Exists(agentDir))Directory.Delete(agentDir,true);}
var routeDemo=RouteCheck.Interpret(Convert.FromHexString("410008000001"),"offline-unverified");
Assert(routeDemo.Outcome=="positive"&&routeDemo.SupportedPids.SequenceEqual(new[]{"05","20"})&&!RouteCheck.IsPositive(routeDemo),"Offline PID bitmap never unlocks live GUI");
Assert(RouteCheck.IsPositive(routeDemo with{Source="obd-route-experimental"}),"Positive candidate route validated");
Assert(!RouteCheck.IsPositive(routeDemo with{Source="obd-route-experimental",ResponseHex="4100FFFF"}),"Truncated candidate cannot unlock");
Assert(RouteCheck.Interpret(null,"offline-unverified").Outcome=="no-final-response","No reply not a negative result");
Assert(RouteCheck.Interpret(Convert.FromHexString("7F0131"),"offline-unverified").Outcome=="negative","Negative reply separated");
Assert(RouteCheck.Interpret(Convert.FromHexString("7F0178"),"offline-unverified").Outcome=="pending","Pending separated");
Assert(RouteCheck.Interpret(Convert.FromHexString("4100FF"),"offline-unverified").Outcome=="invalid","Invalid bitmap separated");
var invalidDriverFile=Path.GetTempFileName();try{
    File.WriteAllBytes(invalidDriverFile,[0x4D,0x5A]);
    var badDriver=new Driver("fixture","fixture","fixture","Registry32","04.04",invalidDriverFile,true,"x86");
    Assert(!DriverInspection.Inspect(badDriver).Candidate,"Malformed DLL cannot pass static inspection");
    Assert(!DriverInspection.Inspect(badDriver with{LibraryPath="relative.dll"}).Candidate,"Relative DLL path rejected");
}finally{File.Delete(invalidDriverFile);}
{
    string arch=System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
    string inspectionPath=Path.GetTempFileName();
    try
    {
        var registered=new Driver("registry-fixture","Test","fixture","Registry32","04.04",inspectionPath,true,arch);
        var image=ProbePeFixture.Create(arch,ProbePeFixture.Names);
        File.WriteAllBytes(inspectionPath,image);
        var file=DriverInspection.InspectFile(inspectionPath);
        Assert(file.Source=="offline-driver-file"&&file.IsDll&&file.Api=="unregistered"&&file.PeArchitecture==arch&&
            file.ProbeExports is {RequiredPresent:true}&&!file.Candidate&&!file.ProbeCandidate,"Standalone DLL check finds the architecture and exports without assigning registry compatibility");
        Assert(file.Sha256==Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image)),"DLL SHA-256 describes the inspected fixture bytes");
        var inspection=DriverInspection.Inspect(registered);
        Assert(inspection.Candidate&&inspection.ProbeCandidate&&inspection.ProbeExports?.Entries.All(x=>x.State=="named")==true,"All probe entry points present on a matching registered fixture");
        Assert(!DriverInspection.Inspect(registered with{Api="05.00"}).ProbeCandidate,"API 05.00 stays ineligible for a 04.04 probe");
        Assert(!DriverInspection.Inspect(registered with{Architecture=arch=="x86"?"x64":"x86"}).ProbeCandidate,"Architecture mismatch stays ineligible for a probe");
        var binding=ProbeDriverBinding.FromInspection(registered,inspection);
        var boundEcu=ProbeDriverBinding.ForEcu(binding.DriverId,binding.Options());
        boundEcu.RequireInspection(registered,inspection);
        Assert(boundEcu==binding,"ECU worker retains exact driver ID, path and hash from probe preparation");
        RejectWith<InvalidOperationException>(()=>boundEcu.RequireRegistration(registered with {Id="other"}),"ECU binding rejects different registration");
        RejectWith<ArgumentException>(()=>ProbeDriverBinding.ForEcu(binding.DriverId,[]),"ECU binding required");
        RejectWith<ArgumentException>(()=>ProbeDriverBinding.ForEcu(binding.DriverId,["--sha256",binding.Sha256]),"ECU binding requires path");
        RejectWith<ArgumentException>(()=>ProbeDriverBinding.ForEcu(binding.DriverId,[..binding.Options(),"--dll-path",inspectionPath]),"ECU binding rejects extra flags");
        RejectWith<ArgumentException>(()=>ProbeDriverBinding.ForEcu(binding.DriverId,["--sha256","bad","--dll-path",inspectionPath]),"ECU binding rejects invalid digest");
        binding.RequireExpected(file.Sha256!.ToLowerInvariant(),inspectionPath);
        Assert(binding.DriverId==registered.Id&&binding.LibraryPath==inspectionPath&&binding.Sha256==file.Sha256,
            "Probe preparation binds the selected registration and the exact inspected DLL bytes");
        Reject(()=>ProbeDriverBinding.FromInspection(registered,file),"Loose file inspection cannot prepare a registered adapter probe");
        Reject(()=>ProbeDriverBinding.FromInspection(registered,inspection with{DriverId="different-fixture"}),"An older registration response cannot prepare the selected driver");
        Reject(()=>ProbeDriverBinding.FromInspection(registered,inspection with{RegisteredLibraryPath=null}),"Older worker report without registry path cannot prepare the bound probe");
        Reject(()=>ProbeDriverBinding.FromInspection(registered,inspection with{RegisteredLibraryPath=inspectionPath+".different"}),
            "Changing the registered path invalidates the static inspection");
        var otherInspectionPath=Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(otherInspectionPath,image);
            var movedDriver=registered with{LibraryPath=otherInspectionPath};
            var moved=ProbeDriverBinding.FromInspection(movedDriver,DriverInspection.Inspect(movedDriver));
            RejectWith<InvalidOperationException>(()=>boundEcu.RequireInspection(movedDriver,DriverInspection.Inspect(movedDriver)),"ECU file move rejected even for identical content");
            Assert(moved.Sha256==binding.Sha256,"Moving the same fixture bytes does not change the digest");
            RejectWith<InvalidOperationException>(()=>moved.RequireExpected(binding.Sha256,binding.LibraryPath),"A changed registered path is rejected even with identical bytes");
        }
        finally{File.Delete(otherInspectionPath);}
        if(OperatingSystem.IsWindows())
        {
            using var readLease=File.OpenRead(inspectionPath);
            RejectWith<IOException>(()=>{using var writer=File.Open(inspectionPath,FileMode.Open,FileAccess.Write,FileShare.ReadWrite);},
                "The Windows read handle denies concurrent modification of the inspected file");
        }
        image[^1]=0x55;
        File.WriteAllBytes(inspectionPath,image);
        var changed=ProbeDriverBinding.FromInspection(registered,DriverInspection.Inspect(registered));
        RejectWith<InvalidOperationException>(()=>boundEcu.RequireInspection(registered,DriverInspection.Inspect(registered)),"ECU file replacement rejected before loading");
        Assert(changed.LibraryPath==binding.LibraryPath&&!ProbeDriverBinding.MatchesHash(changed.Sha256,binding.Sha256),
            "Replaced bytes are visible even when the registered path and PE shape match");
        RejectWith<InvalidOperationException>(()=>changed.RequireExpected(binding.Sha256,binding.LibraryPath),"A changed digest fails prepared probe validation");
        RejectWith<ArgumentException>(()=>ProbeDriverBinding.ValidateExpectation("not a SHA-256",null),"Malformed expected fingerprint rejected before any hardware selection");
        RejectWith<ArgumentException>(()=>ProbeDriverBinding.ValidateExpectation(binding.Sha256,"relative.dll"),"Relative expected DLL path rejected");
        foreach(string other in new[]{"x86","x64","arm64"})
        {
            File.WriteAllBytes(inspectionPath,ProbePeFixture.Create(other,ProbePeFixture.Names));
            Assert(DriverInspection.InspectFile(inspectionPath).PeArchitecture==other,"Offline PE reader detects "+other+" without an architecture-matched process");
        }
        File.WriteAllBytes(inspectionPath,ProbePeFixture.Create(arch,"PassThruClose","PassThruOpen"));
        Assert(DriverInspection.Inspect(registered) is {Candidate:true,ProbeCandidate:false,ProbeExports.RequiredPresent:false},"Missing ReadVersion blocks probe before the loader");
        File.WriteAllBytes(inspectionPath,ProbePeFixture.Create(arch,"PassThruClose","PassThruOpen","PassThruReadVersion"));
        var versionOnly=DriverInspection.Inspect(registered);
        RejectWith<InvalidOperationException>(()=>ProbeDriverBinding.FromInspection(registered,versionOnly).RequireInspection(registered,versionOnly),
            "Version-only adapter cannot proceed to an ECU operation");
        Assert(DriverInspection.Inspect(registered) is {ProbeCandidate:true,ProbeExports.Entries:[_,_,_,{Name:"PassThruIoctl",State:"missing",Required:false}]},
            "Missing optional voltage export still permits a version-only probe");
        void ChangeTarget(byte[] fixture,int index,int rva)=>System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(fixture.AsSpan(ProbePeFixture.FirstTarget+index*4),rva);
        string[] channelNames=["PassThruConnect","PassThruDisconnect","PassThruReadMsgs",
            "PassThruStartMsgFilter","PassThruStopMsgFilter","PassThruWriteMsgs"];
        foreach (string machine in new[]{"x86","x64"})
        {
            var channelImage=ProbePeFixture.Create(machine,channelNames);
            File.WriteAllBytes(inspectionPath,channelImage);
            var channelFile=DriverInspection.InspectFile(inspectionPath);
            Assert(channelFile is {ProbeCandidate:false,CanExports:{State:"read",LiveAllowed:false,AbiVerified:false}} &&
                channelFile.CanExports.Entries.OrderBy(e=>e.Name,StringComparer.Ordinal).Select(e=>e.Name).SequenceEqual(channelNames) &&
                channelFile.CanExports.Entries.All(e=>e.State=="named" && e.Rva>=0x2000),"CAN metadata only "+machine);
            var channelSummary=DriverInspection.Summary(channelFile);
            Assert(channelNames.All(name=>channelSummary.Contains(name)) && channelSummary.Contains("keine Live-Freigabe"),
                "CAN summary separates all channel names from adapter authorization "+machine);
            ChangeTarget(channelImage,0,0x1140);
            System.Text.Encoding.ASCII.GetBytes("Other.PassThruConnect",channelImage.AsSpan(ProbePeFixture.ForwarderText));
            ChangeTarget(channelImage,1,0x1800);
            ChangeTarget(channelImage,2,0);
            File.WriteAllBytes(inspectionPath,channelImage);
            Assert(DriverInspection.InspectFile(inspectionPath).CanExports?.Entries is
                [{State:"forwarded",Rva:0x1140},{State:"invalid-target"},_,_,_,{State:"missing",Rva:null}],
                "CAN forwarder, invalid and missing targets "+machine);
            File.WriteAllBytes(inspectionPath,ProbePeFixture.Create(machine,0x300,0,channelNames));
            Assert(DriverInspection.InspectFile(inspectionPath).CanExports?.Entries.All(e=>
                e.State=="virtual-executable-target")==true,"CAN virtual targets "+machine);
        }
        File.WriteAllBytes(inspectionPath,ProbePeFixture.Create(arch,"PassThruConnect","PassThruConnect"));
        Assert(DriverInspection.InspectFile(inspectionPath).CanExports is {State:"invalid"} invalidCan &&
            invalidCan.Entries.All(e=>e.State=="unavailable" && e.Rva==null),"Duplicate CAN export invalidates partial metadata");
        ChangeTarget(image,0,0x1140);
        System.Text.Encoding.ASCII.GetBytes("FixtureTarget.PassThruClose",image.AsSpan(ProbePeFixture.ForwarderText));
        File.WriteAllBytes(inspectionPath,image);
        Assert(DriverInspection.Inspect(registered) is {ProbeCandidate:true,ProbeExports.Entries:[_,{Name:"PassThruClose",State:"forwarded"},_,_]},
            "A declared forwarder is visible and no target DLL is loaded");
        ChangeTarget(image,1,0x1180);
        File.WriteAllBytes(inspectionPath,image);
        Assert(DriverInspection.Inspect(registered) is {ProbeCandidate:false,ProbeExports.Entries:[_,_,_,{Name:"PassThruIoctl",State:"invalid-target"}]},
            "Non-executable voltage target blocks probe rather than masquerading as a missing optional export");
        var virtualOnly=ProbePeFixture.Create(arch,0x200,0,ProbePeFixture.Names);
        File.WriteAllBytes(inspectionPath,virtualOnly);
        var runtimeDependent=DriverInspection.Inspect(registered);
        Assert(runtimeDependent is {Candidate:true,ProbeCandidate:false,ProbeExports.State:"read"}&&
            runtimeDependent.ProbeExports.Entries.All(x=>x.State=="virtual-executable-target"),
            "All export addresses in a zero-raw executable section have a distinct blocked status");
        Assert(DriverInspection.Summary(runtimeDependent).Contains("virtuellen Bereich ohne Dateidaten")&&
            DriverInspection.Summary(runtimeDependent).Contains("Adapterprobe gesperrt"),"Static summary explains why virtual export targets do not qualify");
        if (OperatingSystem.IsWindows())
        {
            // Model the x86 worker's report in the desktop process without loading a driver.
            string gd101Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "GODIAG", "GODIAG J2534 Driver", "GODIAG_PT32.dll");
            var reviewed = runtimeDependent with
            {
                DriverId = "Registry32:04.04:GODIAG - J2534", RegisteredLibraryPath = gd101Path,
                PeArchitecture = "x86", DiscoveredArchitecture = "x86",
                Sha256 = "962412642248AF65BF8AE8182C6D9A1C26D7173474FB114807D5C8D2D703E2CF",
                LoaderEvidence = "gd101-v2.3-x86-sandbox"
            };
            var gd101 = registered with { Id = reviewed.DriverId, Architecture = "x86", LibraryPath = gd101Path };
            Gd101SandboxChecks.Run(reviewed,Assert);
            var restored = System.Text.Json.JsonSerializer.Deserialize<DriverInspectionResult>(
                ReportJson.Serialize(reviewed), ReportJson.Options)!;
            Assert(restored.ProbeCandidate && restored.ProbeExports is {RequiredPresent:false} &&
                ProbeDriverBinding.FromInspection(gd101,restored).Sha256 == reviewed.Sha256,
                "GD101 V2.3 worker report prepares the bound probe while preserving static uncertainty");
            Assert(DriverInspection.Summary(restored).Contains("GD101 V2.3 erkannt") &&
                !DriverInspection.Summary(restored).Contains("Adapterprobe gesperrt"),
                "GD101 summary distinguishes the reviewed image from blocked virtual exports");
            Assert(!(reviewed with {LoaderEvidence=null}).ProbeCandidate &&
                !(reviewed with {LoaderEvidence="unknown"}).ProbeCandidate,
                "A legacy worker or unknown observation cannot authorize a virtual target");
            Assert(!(reviewed with {Sha256="823853E4C5080B1FC69DBCF228CEEFA68752CE782E9F373927EDEB9E15722F12"}).ProbeCandidate &&
                !(reviewed with {Sha256=runtimeDependent.Sha256}).ProbeCandidate,
                "GD101 V2.1 and unrelated hashes stay blocked");
            Assert(!(reviewed with {RegisteredLibraryPath=inspectionPath}).ProbeCandidate &&
                !(reviewed with {DriverId="Registry64:04.04:GODIAG - J2534"}).ProbeCandidate &&
                !(reviewed with {Source="offline-driver-file"}).ProbeCandidate,
                "GD101 requires its registered location, driver ID and registered inspection");
            Assert(!(reviewed with {Api="05.00"}).ProbeCandidate && !(reviewed with {PeArchitecture="x64"}).ProbeCandidate &&
                !(reviewed with {MatchesProcess=false}).ProbeCandidate && !(reviewed with {Candidate=false}).ProbeCandidate,
                "GD101 loader evidence cannot override API or worker checks");
            var virtualEntries = reviewed.ProbeExports!.Entries.ToArray();
            virtualEntries[3] = virtualEntries[3] with { State="missing" };
            Assert(!(reviewed with {ProbeExports=new("read",virtualEntries)}).ProbeCandidate,
                "GD101 requires all four reviewed virtual targets including voltage");
            virtualEntries[3] = virtualEntries[0];
            Assert(!(reviewed with {ProbeExports=new("read",virtualEntries)}).ProbeCandidate,
                "Duplicate exports cannot replace a reviewed GD101 entry");
        }
        var partlyVirtual=ProbePeFixture.Create(arch,0x300,0x200,ProbePeFixture.Names);
        ChangeTarget(partlyVirtual,1,0x2240);
        File.WriteAllBytes(inspectionPath,partlyVirtual);
        Assert(DriverInspection.Inspect(registered) is
            {ProbeCandidate:false,ProbeExports.RequiredPresent:true,ProbeExports.Entries:[_,_,_,{Name:"PassThruIoctl",State:"virtual-executable-target"}]},
            "A declared voltage export in the virtual tail blocks the probe even when required targets are readable");
        ChangeTarget(partlyVirtual,1,0x2900);
        File.WriteAllBytes(inspectionPath,partlyVirtual);
        Assert(DriverInspection.Inspect(registered) is {ProbeCandidate:false,ProbeExports.Entries:[_,_,_,{Name:"PassThruIoctl",State:"invalid-target"}]},
            "An unmapped address still produces an invalid target");
        image[ProbePeFixture.FirstOrdinal]=0xff;
        File.WriteAllBytes(inspectionPath,image);
        Assert(DriverInspection.Inspect(registered) is {Candidate:true,ProbeCandidate:false,ProbeExports.State:"invalid"},
            "Corrupt export ordinal fails probe without confusing the PE and registry result");
    }
    finally{File.Delete(inspectionPath);}
    var sample=new ProbeResult("hardware-probe","fixture","test-fw","test-dll","04.04","fixture",12.5,"ok");
    Assert(sample.Assessment.State=="within-development-limits"&&
        (sample with{SupplyVoltage=11.8}).Assessment.State=="within-development-limits"&&
        (sample with{SupplyVoltage=15.5}).Assessment.State=="within-development-limits","Synthetic probe status retains the existing inclusive development bounds");
    Assert((sample with{SupplyVoltage=11.799}).Assessment.State=="voltage-out-of-range"&&
        (sample with{SupplyVoltage=15.501}).Assessment.State=="voltage-out-of-range"&&
        (sample with{SupplyVoltage=double.NaN}).Assessment.State=="voltage-out-of-range","Voltage outside the range or non-finite keeps the next step blocked");
    Assert((sample with{VoltageStatus="unsupported",SupplyVoltage=null}).Assessment.State=="voltage-unavailable","Unavailable voltage stays distinct from a measured value");
    Assert((sample with{ApiVersion="05.00"}).Assessment.State=="api-mismatch"&&
        (sample with{Source="simulation"}).Assessment.State=="invalid-source","API and evidence source require separate accepted values");
}
{
    var laboratory=VirtualProbeLab.Suite();
    Assert(laboratory.Count==14&&laboratory.All(x=>x.Source=="simulation"&&x.MatchesExpectation),"All adapter probe scenarios exercise the shared sequence with synthetic bindings");
    Assert(laboratory.SelectMany(x=>x.Phases).All(x=>x.Stage is "Open" or "Version" or "Voltage" or "Close"),
        "Adapter probe simulation records no channel operations");
    var nominal=laboratory.Single(x=>x.Scenario=="nominal");
    Assert(nominal is {ApiVersion:"04.04",SupplyVoltage:12.6,VoltageStatus:"ok",SimulatedAssessment.State:"within-development-limits"}&&
        nominal.Phases[^1] is {Stage:"Close",State:"Completed"},"Nominal response is available after the close phase");
    Assert(laboratory.Single(x=>x.Scenario=="api-mismatch") is {Outcome:"api-mismatch",SupplyVoltage:12.6},
        "Nominal voltage leaves the mismatched API visible");
    var noFunction=laboratory.Single(x=>x.Scenario=="no-voltage-export");
    var voltageError=laboratory.Single(x=>x.Scenario=="voltage-status-error");
    Assert(noFunction.SupplyVoltage is null&&noFunction.Phases.All(x=>x.Stage!="Voltage")&&
        voltageError is {SupplyVoltage:null,VoltageStatus:"J2534-Status 0x00000001"}&&voltageError.Phases.Any(x=>x is {Stage:"Voltage",State:"Completed"}),
        "Missing voltage export and driver return status stay distinct");
    Assert(laboratory.Single(x=>x.Scenario=="voltage-zero") is {SupplyVoltage:0,Outcome:"voltage-out-of-range"}&&
        laboratory.Single(x=>x.Scenario=="voltage-implausible") is {SupplyVoltage:null,VoltageStatus:"unplausibler Messwert"},
        "Zero volts and discarded voltage are different observations");
    Assert(laboratory.Single(x=>x.Scenario=="open-fails") is {Phases:[{Stage:"Open",State:"Enter"},{Stage:"Open",State:"Failed"}],SupplyVoltage:null},
        "Failed device acquisition does not attempt cleanup");
    Assert(laboratory.Single(x=>x.Scenario=="voltage-throws").Phases[^1] is {Stage:"Close",State:"Completed"},
        "An exception in voltage acquisition still closes the acquired device");
    Assert(laboratory.Single(x=>x.Scenario=="close-fails") is {Outcome:"probe-failed",SupplyVoltage:null,ApiVersion:null},
        "Failed close prevents publishing a normal probe response");
    var dual=laboratory.Single(x=>x.Scenario=="version-and-close-fail");
    Assert(dual.Errors is [var first,var last]&&first.StartsWith("PassThruReadVersion",StringComparison.Ordinal)&&last.StartsWith("PassThruClose",StringComparison.Ordinal),
        "The original version failure and later close failure remain in order");
    RejectWith<ArgumentException>(()=>VirtualProbeLab.Run("unknown-fixture"),"Unknown probe scenario cannot fall through to a real operation");
}
Console.WriteLine("All v0.8 checks passed.");

// v0.9: offline backup/restore and minimal operational metadata.
var backupDir=Path.Combine(Path.GetTempPath(),"autodiag-backup-check-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(backupDir);
try{
    var db=Path.Combine(backupDir,"history.db");var hs9=new HistoryStore(db);
    var v9=hs9.AddVehicle("private-name","Q5","TDI",2010,"unknown");
    var n9=hs9.Maintenance(v9.Id,"private-note","note",218000);
    var bk=Path.Combine(backupDir,"snapshot.db");var receipt=HistoryBackup.Copy(db,bk);
    Assert(receipt.Bytes>0&&receipt.Sha256.Length==64&&HistoryBackup.Verify(bk).Integrity=="ok","Verified backup with hash");
    Assert(hs9.DeleteEntry(n9.Id)&&Directory.GetFiles(Path.Combine(backupDir,"backups"),"*.db").Length==1,"Automatic pre-delete backup");
    var restored=Path.Combine(backupDir,"restored.db");HistoryBackup.Copy(bk,restored);
    Assert(new HistoryStore(restored).Get(n9.Id).Payload.Contains("private-note"),"Restore into new DB preserves old entry");
    try{HistoryBackup.Copy(bk,db);throw new Exception("Existing DB overwritten");}catch(IOException){Console.WriteLine("PASS: Existing DB cannot be overwritten");}
    var bad=Path.Combine(backupDir,"bad.db");File.WriteAllText(bad,"not sqlite");
    try{HistoryBackup.Copy(bad,Path.Combine(backupDir,"bad-copy.db"));throw new Exception("Corrupt DB accepted");}catch(Microsoft.Data.Sqlite.SqliteException){Console.WriteLine("PASS: Corrupt backup rejected");}
    Assert(!File.Exists(Path.Combine(backupDir,"bad-copy.db")),"Corrupt backup never published");
    var logs=Path.Combine(backupDir,"logs");Assert(OperationalLog.Append(logs,OperationCategory.AdapterProbe,OperationOutcome.TimedOut,42),"Operational metadata written");
    foreach (var (category, outcome, duration) in new[]
    {
        ((OperationCategory)99, OperationOutcome.Completed, 0),
        (OperationCategory.OtherWorker, (OperationOutcome)99, 0),
        (OperationCategory.OtherWorker, OperationOutcome.Completed, -1)
    })
    {
        try
        {
            OperationalLog.Append(logs, category, outcome, duration);
            throw new Exception("Invalid log metadata accepted");
        }
        catch (ArgumentOutOfRangeException) { Assert(true, "Invalid operation metadata cannot add a log entry"); }
    }
    var fullLogs = Path.Combine(backupDir, "full-logs");
    Directory.CreateDirectory(fullLogs);
    var day = DateTime.UtcNow.Date;
    foreach (var date in new[] { day, day.AddDays(1) })
    {
        using var limitFile = File.Create(Path.Combine(fullLogs, $"operations-{date:yyyyMMdd}.jsonl"));
        limitFile.SetLength(1024 * 1024);
    }
    Assert(!OperationalLog.Append(fullLogs, OperationCategory.OtherWorker, OperationOutcome.Completed, 1) &&
        Directory.GetFiles(fullLogs).All(f => new FileInfo(f).Length == 1024 * 1024), "A full daily log remains unchanged");
    var log=File.ReadAllText(Directory.GetFiles(logs).Single());using var doc9=System.Text.Json.JsonDocument.Parse(log);
    Assert(doc9.RootElement.EnumerateObject().Count()==5&&!log.Contains("private-name")&&!log.Contains("private-note"),"Strict operational metadata fields");
}finally{Directory.Delete(backupDir,true);}
Console.WriteLine("All v0.9 offline checks passed.");

// v0.9.1: original synthetic offline protocol fixtures, not OEM definitions.
Assert(KwpOffline.Decode("local",6,"61 06 AA BB").RecordHex=="AABB","KWP local payload retained without invented scaling");
Assert(KwpOffline.Decode("identity",0x91,"5A 44").Outcome=="positive-option-unverified","KWP identity option cannot be inferred");
Assert(KwpOffline.Decode("local",6,"61 07 AA").Outcome=="unrelated","KWP wrong identifier");
Assert(KwpOffline.Decode("local",6,"7F 21 78").Outcome=="pending","KWP pending distinct");
Assert(KwpOffline.Decode("local",6,"7F 21 31").NegativeCode==0x31,"KWP negative response");
Assert(KwpOffline.Decode("local",6,"61 06").Outcome=="invalid","KWP truncated");
Assert(Tp20Offline.Decode("1A 00 04 61 06 AA BB") is {Outcome:"assembled",PayloadHex:"6106AABB",NextSequence:11},"TP2 single segment");
Assert(Tp20Offline.Decode("2F 00 07 61 06 AA BB CC\n10 DD EE") is {Outcome:"assembled",PayloadHex:"6106AABBCCDDEE",NextSequence:1},"TP2 sequence rollover");
Assert(Tp20Offline.Decode("2F 00 07 61 06 AA BB CC\n11 DD EE").Outcome=="sequence-error","TP2 sequence mismatch");
Assert(Tp20Offline.Decode("2F 00 07 61 06 AA BB CC").Outcome=="incomplete","TP2 incomplete");
Assert(Tp20Offline.Decode("10 00 05 61 06 AA BB").Outcome=="length-error","TP2 premature final");
Assert(Tp20Offline.Decode("10 00 03 61 06 AA BB").Outcome=="length-error","TP2 oversized final");
Assert(Tp20Offline.Decode("B1").Outcome=="unsupported-control-frame","TP2 ACK not misread as data");
Assert(Tp20Offline.Decode("10 00 03 61 06 AA\n11 00 01 44").Outcome=="length-error","TP2 two messages rejected");
Assert(FreezeFrameOffline.Decode(2,0,"42 02 00 01 28").TriggerCode=="P0128","Freeze frame trigger code");
Assert(FreezeFrameOffline.Decode(2,0,"42 02 00 00 00").Outcome=="no-stored-frame-indicated","Freeze frame no frame distinct");
Assert(FreezeFrameOffline.Decode(5,0,"42 05 00 82") is {Source:"offline-unverified",Measurement.Value:90,Measurement.Quality:"offline-unverified"},"Freeze frame coolant value");
Assert(FreezeFrameOffline.Decode(0x0C,0,"42 0C 00 1F 40").Measurement?.Value==2000,"Freeze frame rpm");
Assert(FreezeFrameOffline.Decode(5,0,"42 05 01 82").Outcome=="unrelated","Freeze frame wrong index");
Assert(FreezeFrameOffline.Decode(5,0,"42 05 00").Outcome=="invalid","Freeze frame truncated");
Assert(FreezeFrameOffline.Decode(5,0,"7F 02 31").Outcome=="negative","Freeze frame rejected not missing");
Reject(()=>DiagnosticHex.Parse("GG",8),"Invalid hex rejected");
// v0.9.2: bounded host-side route timeline; no native calls.
var routeFixture=RouteCheck.Interpret(Convert.FromHexString("410008000001"),"obd-route-experimental") with {
    Timeline=new("autodiag.route-timeline.v1",[new(2,RouteEventKind.WriteAccepted),new(10,RouteEventKind.EmptyRead,9),new(20,RouteEventKind.FinalReply)],0,21)
};
var routeReplay=RouteTimelineReview.Replay(routeFixture);
Assert(routeReplay.Source=="offline-unverified"&&!RouteCheck.IsPositive(routeReplay),"Imported route cannot authorize hardware");
var routeReview=RouteTimelineReview.Analyze(new ScriptedRouteTransport(routeFixture));
Assert(routeReview is {Outcome:"positive",ElapsedMs:21,RecordedEvents:3,OmittedEvents:0}&&routeReview.RecordedCounts["EmptyRead"]==1,"Route timeline review");
Reject(()=>RouteTimelineReview.Replay(routeFixture with{Outcome="negative"}),"Contradictory outcome rejected");
Reject(()=>RouteTimelineReview.Replay(routeFixture with{SupportedPids=[]}),"Contradictory PID bitmap rejected");
Reject(()=>RouteTimelineReview.Replay(routeFixture with{Route="16"}),"Invented route mapping rejected");
Reject(()=>RouteTimelineReview.Replay(routeFixture with{Timeline=routeFixture.Timeline! with{Events=[new(2,RouteEventKind.WriteAccepted),new(1,RouteEventKind.FinalReply)]}}),"Nonmonotonic trace rejected");
Reject(()=>RouteTimelineReview.Replay(routeFixture with{Timeline=routeFixture.Timeline! with{Events=[new(2,RouteEventKind.WriteAccepted),new(20,RouteEventKind.Deadline)]}}),"Contradictory terminal event rejected");
Reject(()=>RouteTimelineReview.Replay(routeFixture with{Timeline=routeFixture.Timeline! with{OmittedEvents=1}}),"False overflow marker rejected");
Reject(()=>RouteTimelineReview.Replay(routeFixture with{Timeline=routeFixture.Timeline! with{Events=[new(2,RouteEventKind.WriteAccepted),new(5,RouteEventKind.EmptyRead,17),new(20,RouteEventKind.FinalReply)]}}),"Unexpected read status rejected");
var routeNoReply=RouteCheck.Interpret(null,"offline-unverified") with{Timeline=new("autodiag.route-timeline.v1",[new(1,RouteEventKind.WriteAccepted),new(802,RouteEventKind.Deadline)],0,802)};
Assert(RouteTimelineReview.Replay(routeNoReply).Outcome=="no-final-response","Deadline distinct from DTC-free or positive response");
Assert(RouteTimelineReview.Analyze(new ScriptedRouteTransport(routeFixture with{Timeline=null})).ElapsedMs is null,"Legacy result has no timing, not zero");
var routeOverflow=routeFixture with{Timeline=new("autodiag.route-timeline.v1",new[]{new RouteEvent(1,RouteEventKind.WriteAccepted)}.Concat(Enumerable.Range(2,127).Select(i=>new RouteEvent(i,RouteEventKind.EmptyRead,9))).ToArray(),4,150)};
Assert(RouteTimelineReview.Analyze(new ScriptedRouteTransport(routeOverflow)).OmittedEvents==4,"Bounded trace reports omitted events");
var routeFile=Path.Combine(Path.GetTempPath(),"autodiag-route-"+Guid.NewGuid().ToString("N")+".json");
try {
    RouteTimelineReview.SaveNew(routeFixture,routeFile);
    var loadedRoute=RouteTimelineReview.Load(routeFile);
    Assert(loadedRoute.Outcome=="positive"&&loadedRoute.Source=="offline-unverified"&&!RouteCheck.IsPositive(loadedRoute),"Route export roundtrip stays offline");
    try{RouteTimelineReview.SaveNew(routeFixture,routeFile);throw new Exception("Route overwritten");}catch(IOException){Console.WriteLine("PASS: Route export never overwrites");}
} finally {File.Delete(routeFile);}
// v0.9.3: manual inventory evidence must not infer routes or installed equipment.
var inv=ModuleInventory.DemoCapture();
var invReview=ModuleInventory.Review(inv);
Assert(invReview.Source=="simulation"&&invReview.ReportedPresent==2&&invReview.ReportedAbsent==1&&invReview.IdentityCandidates==1&&invReview.NotObserved==7,"Inventory demo counts and source");
Assert(invReview.Modules.Single(x=>x.Address=="01").PartNumber=="DEMO","Inventory decodes matching identity DID");
Assert(invReview.Modules.Single(x=>x.Address=="16") is {GatewayStatus:"reported-present",IdentityStatus:"no-response"},"No response does not imply not installed");
Assert(invReview.Modules.Single(x=>x.Address=="19").GatewayStatus=="unknown","Missing gateway is unknown");
Assert(ModuleInventory.Review(ModuleInventory.Parse(ReportJson.Serialize(inv with{Source="manual-unverified"}))).Source=="offline-unverified","Imported evidence stays offline");
Reject(()=>ModuleInventory.Review(inv with{Source="live"}),"Invented live source rejected");
Reject(()=>ModuleInventory.Review(inv with{Modules=[inv.Modules[0],inv.Modules[0]]}),"Duplicate address rejected");
Reject(()=>ModuleInventory.Review(inv with{Modules=[inv.Modules[0] with{Address="7E0"}]}),"CAN ID is not a logical module address");
Reject(()=>ModuleInventory.Review(inv with{Modules=[inv.Modules[0] with{PartReply="62F18930303031"}]}),"Wrong identity DID rejected");
Reject(()=>ModuleInventory.Review(inv with{Modules=[inv.Modules[0] with{IdentityStatus="no-response"}]}),"Contradictory status and raw fields rejected");
Reject(()=>ModuleInventory.Review(inv with{Modules=[inv.Modules[0] with{Protocol="kwp2000"}]}),"UDS identity not attributed to KWP");
var contradiction=ModuleInventory.Review(inv with{Modules=[inv.Modules[0] with{GatewayStatus="reported-absent"}]});
Assert(contradiction.IdentityCandidates==0&&contradiction.Modules.Single(x=>x.Address=="01").NextCheck.Contains("Widerspruch"),"Contradictory evidence explicitly flagged");
Assert(ModuleInventory.Review(ModuleInventory.Empty()).NotObserved==VehicleCatalog.Q5.Count,"Empty inventory never claims installation");
var statsEmpty=TelemetryComparison.Describe([],"coolant");
Assert(statsEmpty.Available==0&&statsEmpty.Mean is null&&statsEmpty.LastAgeSeconds is null,"Empty stats preserve missing values");
var statsInput=Telemetry.MakeDemo(20,false).Frames;
var statsExpected=statsInput.Select(x=>x.Values.Single(v=>v.Id=="coolant").Value!.Value).Average();
Assert(Math.Abs(TelemetryComparison.Describe(statsInput,"coolant").Mean!.Value-statsExpected)<1e-9,"Single pass statistics match average");
Console.WriteLine("All v0.9.3 offline checks passed.");
// v0.9.5: digital observations never imply a continuously sampled state.
var dig=DigitalSignals.Demo();var digReview=DigitalSignals.Review(dig);
Assert(digReview.Source=="simulation"&&digReview.PhaseFinding!.Result.Contains("Motorwert unverändert"),"Digital demo phase assessment");
Assert(digReview.Tracks[0] is {Available:6,Missing:1,ObservedChanges:2,UncertainIntervals:2},"Digital missing intervals preserved");
Assert(digReview.Tracks[1] is {Available:7,Missing:0,ObservedChanges:0},"Digital motor sample count");
Assert(DigitalSignals.Review(DigitalSignals.Demo(false)).PhaseFinding!.Result.Contains("wie erwartet"),"Digital healthy fixture");
Assert(DigitalSignals.Review(DigitalSignals.Empty("resume")).PhaseFinding is null,"Empty capture no finding");
var incomplete=dig with{Samples=dig.Samples.Take(3).ToArray()};
Assert(DigitalSignals.Review(incomplete).PhaseFinding is null,"Partial markers do not infer a result");
var longGap=DigitalSignals.Empty("set") with{Samples=[new(0,false,false),new(1001,true,true)]};
Assert(DigitalSignals.Review(longGap).Tracks.All(t=>t.ObservedChanges==0&&t.UncertainIntervals==1),"Long gap is not a measured transition");
Assert(DigitalSignals.Window(dig,100,2) is {Start:1750,End:3500},"Digital zoom right edge");
Assert(DigitalSignals.Window(dig,0,10) is {Start:0,End:350},"Digital zoom left edge");
Assert(DigitalSignals.Window(DigitalSignals.Empty("set"),100,10) is {Start:0,End:1},"Empty digital window nonzero span");
Reject(()=>DigitalSignals.Validate(dig with{Source="live"}),"No invented digital live source");
Reject(()=>DigitalSignals.Validate(dig with{Samples=[new(0,false,false),new(0,true,false)]}),"Duplicate time rejected");
Reject(()=>DigitalSignals.Validate(dig with{Samples=[new(1,false,false),new(0,true,false)]}),"Reversed time rejected");
Reject(()=>DigitalSignals.Validate(dig with{Samples=[new(1,false,false,"during")]}),"Out of order phase rejected");
Reject(()=>DigitalSignals.Validate(dig with{Samples=[new(1,false,false,"before"),new(2,false,false,"before")]}),"Duplicate phase rejected");
Reject(()=>DigitalSignals.Validate(dig with{Samples=[new(1,false,false,"custom")]}),"Unknown marker rejected");
Reject(()=>DigitalSignals.Validate(dig with{Samples=[new(DigitalSignals.MaxMilliseconds+1,false,false)]}),"Duration cap");
Reject(()=>DigitalSignals.Validate(dig with{Step="clutch"}),"Pedal has no column track");
Assert(DigitalSignals.Review(DigitalSignals.Empty("brake-pedal")).Tracks.Single().Channel=="01","Pedal engine-only");
Assert(DigitalSignals.Parse(ReportJson.Serialize(dig with{Source="manual-unverified"})).Source=="offline-unverified","Digital import provenance normalized");
var digPath=Path.Combine(Path.GetTempPath(),"autodiag-digital-"+Guid.NewGuid().ToString("N")+".json");
try{DigitalSignals.SaveNew(dig,digPath);Assert(DigitalSignals.Load(digPath).Samples.SequenceEqual(dig.Samples),"Digital JSON roundtrip");try{DigitalSignals.SaveNew(dig,digPath);throw new Exception("Digital capture overwritten");}catch(IOException){Console.WriteLine("PASS: Digital SaveNew protects existing file");}}finally{File.Delete(digPath);}
var preferenceDir=Path.Combine(Path.GetTempPath(),"autodiag-ui-"+Guid.NewGuid().ToString("N"));
var preferenceFile=Path.Combine(preferenceDir,"ui.user.json");
try {
    Assert(UiPreferenceStore.Load(preferenceFile) is {Status:"default"},"Missing settings fall back");
    var custom=UiPreferences.Default with{Theme="system",Language="en",Width=1400,Height=900,ShowCruise=false};
    UiPreferenceStore.Save(preferenceFile,custom);
    Assert(UiPreferenceStore.Load(preferenceFile).Value==custom,"Preferences roundtrip");
    Reject(()=>UiPreferenceStore.Save(preferenceFile,custom with{Width=100}),"Invalid size rejected before write");
    Assert(UiPreferenceStore.Load(preferenceFile).Value==custom,"Rejected save preserves previous preferences");
    var json=File.ReadAllText(preferenceFile);
    var extra=json.Insert(json.LastIndexOf('}'),",\"confirmHardware\":true");
    Reject(()=>UiPreferenceStore.Parse(System.Text.Encoding.UTF8.GetBytes(extra)),"Diagnostic permission not in preferences schema");
    Reject(()=>UiPreferenceStore.Parse("{}"u8),"Missing required fields rejected");
    Reject(()=>UiPreferenceStore.Parse(new byte[UiPreferenceStore.MaxBytes+1]),"Oversize settings rejected");
    File.WriteAllText(preferenceFile,"invalid");
    Assert(UiPreferenceStore.Load(preferenceFile) is {Status:"invalid-or-unreadable"},"Corrupt settings fall back");
    Assert(File.ReadAllText(preferenceFile)=="invalid","Corrupt settings not overwritten on load");
    UiPreferenceStore.Save(preferenceFile,UiPreferences.Default);
    Assert(UiPreferenceStore.Load(preferenceFile).Value==UiPreferences.Default,"Explicit reset replaces preferences");
    Assert(Directory.GetFiles(preferenceDir).Length==1,"No leftover temporary files");
} finally {if(Directory.Exists(preferenceDir))Directory.Delete(preferenceDir,true);}
var demoFaults=Demo.Faults(Scenario.ResumeFault);
Assert(FaultSearch.Filter(demoFaults," resume ").Count==1,"Case-insensitive fault filter");
Assert(FaultSearch.Filter(demoFaults,"16").Count==1,"Address filter");
Assert(FaultSearch.Filter(demoFaults,"P0128").Count==0,"Unmatched filter");
Assert(FaultSearch.Filter(demoFaults,null).Count==1,"Empty filter shows all");
Assert(FaultSearch.FilterCodes(["P0128","P0300"]," p01 ").SequenceEqual(new[]{"P0128"}),"Standard code filter");
Assert(FaultSearch.FilterCodes(["P0128"],"16").Count==0,"Standard codes do not invent module addresses");
// v0.9.6: synchronized offline measurement selection and cursor evidence.
var mwRecording=Telemetry.MakeDemo(601,true);
var mwSelection=new MeasurementSelection(0,600,0,600,["coolant","rpm","voltage","maf"],90,[new(300,"Testmarker")]);
var mw=MeasurementWorkbench.Review(mwRecording,mwSelection);
Assert(mw.Tracks.Count==4&&mw.CursorDeltaSeconds==600&&mw.Source=="simulation","Four synchronized tracks and source");
Assert(mw.Tracks[0].Delta==mw.Tracks[0].B.Value-mw.Tracks[0].A.Value,"Cursor delta B minus A");
Assert(mw.Tracks[0].ManualReference==90&&mw.Tracks[1].ManualReference is null,"Reference belongs to primary only");
Assert(mw.Tracks[0].ReferenceDeviationA==mw.Tracks[0].A.Value-90,"Reference deviation");
Assert(mw.Markers.Single().Frame==300,"Marker preserved");
Assert(MeasurementWorkbench.Window(601,10,100)==(540,600),"Right pan with zoom");
Assert(MeasurementWorkbench.Window(1,10,100)==(0,0),"Single frame zoom");
Assert(MeasurementWorkbench.CursorIndex(20,40,50)==30,"Cursor frame selection");
Assert(MeasurementWorkbench.Review(mwRecording,mwSelection with{CursorA=600,CursorB=0}).CursorDeltaSeconds==-600,"Reversed cursors retain signed duration");
Reject(()=>MeasurementWorkbench.Review(mwRecording,mwSelection with{Metrics=["rpm","rpm"]}),"Duplicate tracks rejected");
Reject(()=>MeasurementWorkbench.Review(mwRecording,mwSelection with{Metrics=["load","coolant","map","rpm","speed"]}),"Track count bounded");
Reject(()=>MeasurementWorkbench.Review(mwRecording,mwSelection with{First=20}),"Cursor outside selection rejected");
Reject(()=>MeasurementWorkbench.Review(mwRecording,mwSelection with{ManualReference=double.NaN}),"Nonfinite reference rejected");
Reject(()=>MeasurementWorkbench.Review(mwRecording,mwSelection with{Markers=[new(601,"outside")]}),"Marker outside recording rejected");
Reject(()=>MeasurementWorkbench.Review(mwRecording,mwSelection with{Markers=[new(1," ")]}),"Blank marker rejected");
var mwFirst=mwRecording.Frames[0];
var mwObd=mwRecording with{Source="obd-mode01-experimental",Frames=mwRecording.Frames.Take(2).Select((f,i)=>f with{CapturedAt=mwFirst.CapturedAt,Values=f.Values.Select(v=>v with{Quality=i==1&&v.Id=="coolant"?"no-response":"ok",Value=i==1&&v.Id=="coolant"?null:v.Value}).ToArray()}).ToArray()};
var mwMissing=MeasurementWorkbench.Review(mwObd,new(0,1,0,1,["coolant"],90));
Assert(mwMissing.CursorDeltaSeconds==0&&mwMissing.Tracks[0].B.Frame==1,"Duplicate timestamps retain frame identity");
Assert(mwMissing.Tracks[0].Delta is null&&mwMissing.Tracks[0].ReferenceDeviationB is null&&mwMissing.Tracks[0].B.Quality=="no-response","Missing cursor does not interpolate");
Assert(mwMissing.Tracks[0].Statistics.Available==1,"Missing sample excluded from statistics");
var mwFile=Path.Combine(Path.GetTempPath(),"autodiag-selection-"+Guid.NewGuid().ToString("N")+".json");
try {
    File.WriteAllText(mwFile,ReportJson.Serialize(mwSelection));
    Assert(MeasurementWorkbench.LoadSelection(mwFile).Metrics.SequenceEqual(mwSelection.Metrics),"Selection file roundtrip");
    File.WriteAllText(mwFile,"{}");Reject(()=>MeasurementWorkbench.LoadSelection(mwFile),"Missing selection fields rejected");
    File.WriteAllText(mwFile,"{\"first\":0,\"first\":1}");Reject(()=>MeasurementWorkbench.LoadSelection(mwFile),"Duplicate selection field rejected");
} finally {File.Delete(mwFile);}
Console.WriteLine("All v0.9.6 offline checks passed.");
// v0.9.7: offline fault-case evidence and report output.
var fcDemo=FaultCases.Demo();var fcReport=FaultCases.Review(fcDemo);
Assert(fcReport.Source=="simulation"&&fcReport.Codes!.SequenceEqual(new[]{"P0562","P0571"}),"Fault-case source and code decoding");
Assert(fcReport.Comparison!.NewlyReported.SequenceEqual(new[]{"P0562"})&&fcReport.Comparison.NotReportedLater.SequenceEqual(new[]{"P2181"})&&fcReport.Comparison.ReportedBoth.SequenceEqual(new[]{"P0571"}),"Chronological DTC comparison");
Assert(fcReport.FreezeFrames.Single().Status=="code-match-unverified"&&fcReport.FreezeFrames.Single().TriggerCode=="P0571","Frame trigger code match only");
Assert(fcReport.FreezeFrames.Single().Samples.Single(s=>s.Pid==5).Measurement!.Value==67,"Freeze coolant decode");
Assert(fcReport.FreezeFrames.Single().Samples.Single(s=>s.Pid==66).Measurement!.Value==12.5,"Freeze voltage decode");
var fcMissing=FaultCases.Review(fcDemo with{Current=fcDemo.Current with{Outcome="unavailable",Raw=null}});
Assert(fcMissing.Codes is null&&fcMissing.Comparison is null&&fcMissing.FreezeFrames.Single().Status=="current-faults-unavailable","Unavailable DTC response is not empty");
var fcEmpty=FaultCases.Review(fcDemo with{Current=fcDemo.Current with{Raw="4300"}});
Assert(fcEmpty.Codes!.Count==0&&fcEmpty.Comparison!.NotReportedLater.Count==2,"Positive empty response is distinct");
Assert(FaultCases.Review(fcDemo with{Freeze=[new(2,0,"4202000000"),new(5,0,"4205006B")]}).FreezeFrames.Single().Status=="no-stored-frame-indicated","Zero trigger is not a DTC");
Assert(FaultCases.Review(fcDemo with{Freeze=[new(5,0,"4205006B")]}).FreezeFrames.Single().Status=="trigger-unavailable","No trigger inference from a value");
Assert(FaultCases.Review(fcDemo with{Freeze=[new(2,0,"4202002181"),new(5,1,"4205016B")]}).FreezeFrames.Select(x=>x.Status).SequenceEqual(new[]{"trigger-not-in-current-response","trigger-unavailable"}),"Frame separation and unmatched trigger");
Reject(()=>FaultCases.Review(fcDemo with{Current=fcDemo.Current with{Raw="7F0321"}}),"Negative reply rejected as positive case");
Reject(()=>FaultCases.Review(fcDemo with{Previous=fcDemo.Previous! with{Responder="7E9"}}),"Different responder rejected");
Reject(()=>FaultCases.Review(fcDemo with{Previous=fcDemo.Current}),"Same timestamp rejected");
Reject(()=>FaultCases.Review(fcDemo with{Freeze=[new(5,0,"4205006B"),new(5,0,"4205006C")]}),"Duplicate frame PID rejected");
Reject(()=>FaultCases.Review(fcDemo with{Source="live-verified"}),"Unverified case cannot become live-verified");
Assert(FaultCases.Parse(ReportJson.Serialize(fcDemo)).Current.Raw==fcDemo.Current.Raw,"Fault-case JSON roundtrip");
Reject(()=>FaultCases.Parse(ReportJson.Serialize(fcDemo).Replace("+00:00", "")),"Missing explicit timezone rejected");
Reject(()=>FaultCases.Parse("{\"source\":\"simulation\",\"source\":\"manual-unverified\"}"),"Duplicate case property rejected");
Assert(FaultCases.Html(fcReport).Contains("Werkstattbericht")&&FaultCases.Html(fcReport).Contains("simulation")&&FaultCases.Html(fcReport).Contains("Nicht erneut gemeldet"),"HTML keeps source and comparison limits");
Assert(!FaultCases.Html(fcReport with{Responder="<script>test</script>"}).Contains("<script>"),"HTML escapes content");
Console.WriteLine("All v0.9.7 offline checks passed.");
// v0.9.8 — dossier integration and revision safety; all synthetic or explicitly manual.
var dossierDemo=DiagnosticDossier.Demo();var dossierReview=DiagnosticDossier.Review(dossierDemo);
Assert(dossierReview.Source=="simulation"&&dossierReview.Primary.Source=="simulation"&&dossierReview.RelatedFaults?.Source=="simulation","Dossier keeps simulation source");
Assert(dossierReview.Recommended?.Id=="primary/transfer-resume","Dossier prioritizes discrepant GRA signal");
Assert(dossierReview.Steps.Any(s=>s.Id=="faults/P0571"),"Related fault gets separate recommendation");
var noted=DiagnosticDossier.Annotate(dossierDemo,dossierReview.EvidenceRevision,"primary/transfer-resume","blocked","Synthetic: definition unavailable");
var notedReview=DiagnosticDossier.Review(noted);
Assert(notedReview.EvidenceRevision==dossierReview.EvidenceRevision&&notedReview.Recommended?.Id==dossierReview.Recommended?.Id&&notedReview.NextUnreviewed?.Id!="primary/transfer-resume","Note does not change recommendation or evidence revision");
var changedDossier=DiagnosticDossier.Review(noted with{Context="automatic"});
Assert(changedDossier.EvidenceRevision!=notedReview.EvidenceRevision&&changedDossier.StaleNotes==1&&changedDossier.OlderNotes.Count==1&&changedDossier.Recommended?.ReviewState=="unreviewed","Changed evidence invalidates note association");
Reject(()=>DiagnosticDossier.Annotate(noted with{Context="automatic"},dossierReview.EvidenceRevision,"primary/transfer-resume","reviewed","old"),"Stale revision cannot annotate");
Reject(()=>DiagnosticDossier.Annotate(dossierDemo,dossierReview.EvidenceRevision,"primary/transfer-resume","fixed","Not allowed"),"No repair disposition");
Reject(()=>DiagnosticDossier.Annotate(dossierDemo,dossierReview.EvidenceRevision,"missing-step","reviewed","No"),"Unknown recommendation rejected");
Reject(()=>DiagnosticDossier.Review(dossierDemo with{Source="manual-unverified"}),"Mixed fault source rejected");
Reject(()=>DiagnosticDossier.Review(DiagnosticDossier.NewTelemetry("coolant",Telemetry.MakeDemo(2),"cold-start") with{Source="manual-unverified"}),"Mixed telemetry source rejected");
var merged=DiagnosticDossier.MergeDigital(noted,DigitalSignals.Demo(false));var mergedReview=DiagnosticDossier.Review(merged);
Assert(mergedReview.DigitalEvidence.Single().Step=="resume"&&mergedReview.Steps.All(s=>s.Id!="primary/transfer-resume")&&mergedReview.StaleNotes==1,"New digital phase data recomputes findings, preserves old note");
Assert(DiagnosticDossier.Parse(ReportJson.Serialize(merged)).DigitalCaptures?.Count==1,"Dossier roundtrip including original digital evidence");
Reject(()=>DiagnosticDossier.Review(merged with{Signals=dossierDemo.Signals}),"Inconsistent digital phase matrix rejected");
Reject(()=>DiagnosticDossier.MergeDigital(DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic"),DigitalSignals.Demo()),"Demo capture cannot enter manual case");
Reject(()=>DiagnosticDossier.MergeDigital(dossierDemo,DigitalSignals.Empty("resume") with{Source="simulation"}),"Incomplete phases not imported");
Reject(()=>DiagnosticDossier.Parse("{\"schema\":\"a\",\"schema\":\"b\"}"),"Dossier rejects duplicate JSON property");
var tempCase=DiagnosticDossier.NewTelemetry("coolant",Telemetry.MakeDemo(601,true),"cold-start");
Assert(DiagnosticDossier.Review(tempCase).Primary.Topic=="coolant"&&DiagnosticDossier.Review(tempCase).Source=="simulation","Telemetry case retains topic and source");
Assert(DiagnosticDossier.Parse(ReportJson.Serialize(tempCase)).Telemetry?.Frames.Count==601,"Telemetry dossier roundtrip");
var dossierHtml=WorkshopHtml.Render("OBDetektiv · Diagnoseakte",notedReview.Source,DiagnosticDossier.Summary(notedReview));
Assert(dossierHtml.Contains("simulation")&&dossierHtml.Contains("Synthetic: definition unavailable"),"Dossier HTML keeps provenance and note");
var oldStats=Telemetry.MakeDemo(50,true);var newStats=RecordingReview.Analyze(oldStats);
foreach(var stat in newStats.Metrics){var all=oldStats.Frames.Select(f=>f.Values.Single(v=>v.Id==stat.Key).Value).ToArray();Assert(stat.Available==all.Count(x=>x.HasValue)&&stat.Min==all.Min()&&stat.Max==all.Max()&&stat.First==all[0]&&stat.Last==all[^1],"Single-pass stats equivalence: "+stat.Key);}
Assert(Version.TryParse(AppVersion.Value,out _),"Assembly version is parseable");
Console.WriteLine("All v0.9.8 offline checks passed.");
var dossierDiff=DossierComparison.Compare(noted,merged);
var reverseDiff = DossierComparison.Compare(merged, noted);
Assert(reverseDiff.StepChanges.Any(s => s.Id == "primary/transfer-resume" && s.Kind == "added" && s.Before is null),
    "Reversing the dossier comparison distinguishes a new suggestion from a withdrawn one");
foreach (var difference in new[] { dossierDiff, reverseDiff })
{
    var summary = DossierComparison.Summary(difference);
    Assert(summary.Contains("resume.01") && summary.Contains("primary/transfer-resume") &&
        summary.Contains(difference.BeforeRevision[..12]) && summary.Contains(difference.AfterRevision[..12]),
        "Summary retains evidence, step and both revisions");
}
var unchangedDiff = DossierComparison.Compare(tempCase, tempCase, includeCruiseRecheck: true);
Assert(unchangedDiff.RepeatSignals is null && unchangedDiff.CruiseRecheck is null &&
    DossierComparison.Summary(unchangedDiff).Contains("kein Nachweis unveränderter Rohdaten"),
    "Telemetry comparison preserves limits and omits cruise-specific checks");
Reject(() => DossierComparison.Compare(tempCase, dossierDemo), "Comparisons reject two simulated topics");
Assert(dossierDiff.EvidenceChanges.Any(e=>e.Id=="resume.01"&&e.Before?.State==EvidenceState.Unchanged&&e.After?.State==EvidenceState.Expected),"Dossier diff isolates changed engine evidence");
Assert(dossierDiff.StepChanges.Any(s=>s.Id=="primary/transfer-resume"&&s.Kind=="not-suggested-later"),"Removed recommendation not labelled repaired");
Assert(DossierComparison.Compare(dossierDemo,dossierDemo).EvidenceChanges.Count==0&&DossierComparison.Compare(dossierDemo,dossierDemo).StepChanges.Count==0,"Identical dossier diff empty");
Reject(()=>DossierComparison.Compare(dossierDemo,DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic")),"Dossier comparison separates simulation and manual");
Console.WriteLine("Dossier revision comparison checks passed.");
var labSuite=VirtualEcuLab.Suite();
Assert(labSuite.Count==49&&labSuite.All(x=>x.MatchesExpectation),"All 49 virtual operation/scenario combinations match expected results");
Assert(labSuite.All(x=>x.Source=="simulation"&&(x.Final is null||x.Final.Source=="simulation"&&x.Final.Route=="synthetic")),"Virtual lab provenance retained");
Assert(labSuite.Where(x=>x.Final?.Identity is not null).All(x=>x.Final!.Identity!.Source=="simulation"),"Virtual identity provenance retained");
Assert(labSuite.Where(x=>x.Final?.Faults is not null).All(x=>x.Final!.Faults!.Source=="simulation"),"Virtual DTC provenance retained");
Assert(VirtualEcuLab.Run("faults","empty-faults").Final?.Faults?.Records.Count==0,"Positive virtual empty DTC list");
Assert(VirtualEcuLab.Run("faults","silent").Final is null,"Silent ECU never empty DTC list");
Assert(VirtualEcuLab.Run("part","busy").Events.Count==1,"Busy does not trigger retry");
Assert(VirtualEcuLab.Run("part","delayed").Events.Count==3,"Pending and final replay");
Assert(ReportJson.Serialize(VirtualEcuLab.Run("part","healthy"))==ReportJson.Serialize(VirtualEcuLab.Run("part","healthy")),"Deterministic virtual run JSON");
var hypotheses=HypothesisWorkbench.Review(dossierDemo);
Assert(hypotheses.Source=="simulation"&&hypotheses.Hypotheses.Single(h=>h.Id=="transfer-resume").Status=="supported-for-review","Paired demo evidence supports transfer check");
Assert(hypotheses.Hypotheses.Single(h=>h.Id=="origin-resume").Status=="counterevidence","Plausible origin is counterevidence, not exclusion");
Assert(HypothesisWorkbench.Review(merged).Hypotheses.Single(h=>h.Id=="transfer-resume").Status=="counterevidence","New observation updates hypothesis");
var blankHypotheses=HypothesisWorkbench.Review(DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic"));
Assert(blankHypotheses.Hypotheses.All(h=>h.Status=="open")&&blankHypotheses.Hypotheses.All(h=>h.Id!="pedal-clutch"),"Missing observations never support cause; automatic clutch not applicable");
Assert(HypothesisWorkbench.Review(DiagnosticDossier.NewCruise("step;channel;before;during;after\nresume;16;0;1;0","automatic")).Hypotheses.Single(h=>h.Id=="transfer-resume").Status=="open","Missing counterpart cannot localize transfer");
Assert(HypothesisWorkbench.Review(tempCase).Hypotheses.All(h=>h.Status=="open"),"Temperature alone does not localize fault");
Console.WriteLine("Virtual ECU and qualitative hypothesis checks passed.");
Assert(VirtualEcuLab.Run("part","malformed-hex") is {Outcome:"invalid",Final:null,Events.Count:1},"Invalid offline hex classified without throwing");
Assert(HypothesisWorkbench.EvaluateCase(dossierDemo).Dossier.EvidenceRevision==hypotheses.EvidenceRevision,"Hypothesis revision matches case revision");
var csvMap=new CsvMapping("autodiag.csv-mapping.v1",";",",","Zeit","elapsed-seconds",new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero),[new("Temp F","coolant","°F"),new("V","voltage","mV")]);
var external=ExternalMeasurements.Parse("Zeit;\"Temp F\";V\n0;68;12000\n1,5;86;\n",csvMap);
Assert(external.Source==ExternalMeasurements.Source&&external.Frames[0].Values.Single(v=>v.Id=="coolant").Value==20,"External source and Fahrenheit conversion");
Assert(external.Frames[1].CapturedAt-external.Frames[0].CapturedAt==TimeSpan.FromSeconds(1.5),"Explicit relative time and decimal comma");
Assert(external.Frames[1].Values.Single(v=>v.Id=="voltage") is {Value:null,Quality:"external-missing"},"Missing external cell remains unknown");
Assert(external.Frames[0].Values.Single(v=>v.Id=="voltage").Value==12,"Millivolt conversion");
Reject(()=>ExternalMeasurements.Parse("Zeit;Temp F;V\n2;68;12000\n1;68;12000",csvMap),"Reject backward time");
Reject(()=>ExternalMeasurements.Parse("Zeit;Temp F;V\n0;bad;12000",csvMap),"Reject malformed numeric data");
Reject(()=>ExternalMeasurements.Parse("Zeit;Temp F;V\n0;68;12000",csvMap with{Columns=[new("Temp F","map","bar")]}),"Reject ambiguous pressure reference");
Reject(()=>Telemetry.Validate(external with{Source="obd-mode01-experimental"}),"External values cannot be trivially relabelled as OBD");
var savedWorkspace=new SavedMeasurementWorkspace("autodiag.measurement-workspace.v1",external,["coolant","voltage"],1,0,0,100,90,[new(1,"Test")]);
var workspaceReview=MeasurementWorkspaces.Review(savedWorkspace);
Assert(workspaceReview.Source==ExternalMeasurements.Source&&workspaceReview.Tracks[0].Delta==10&&workspaceReview.Tracks[1].Delta is null,"Workspace exact cursor values and missing delta");
var workspacePath=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
try{MeasurementWorkspaces.SaveNew(savedWorkspace,workspacePath);Assert(MeasurementWorkspaces.Review(MeasurementWorkspaces.Load(workspacePath)).Markers.Single().Label=="Test","Workspace round trip");}finally{File.Delete(workspacePath);}
Assert(HypothesisWorkbench.Review(dossierDemo).Hypotheses.Single(h=>h.Id=="fault-topic-P0571").Evidence.Any(e=>e.Relation=="supports"),"DTC supports separate investigation");
Assert(HypothesisWorkbench.Review(dossierDemo with{Faults=null}).Hypotheses.All(h=>!h.Id.StartsWith("fault-topic-")),"No DTC inference without related snapshot");
Console.WriteLine("External CSV, workspace and fault topic checks passed.");
var isoMap=csvMap with{TimeFormat="iso-offset",Start=null};
Assert(ExternalMeasurements.Parse("Zeit;Temp F;V\n2026-01-01T10:00:00+01:00;68;12000",isoMap).Frames[0].CapturedAt.ToUniversalTime().Hour==9,"Explicit timestamp offset retained");
Reject(()=>ExternalMeasurements.Parse("Zeit;Temp F;V\n2026-01-01T10:00:00;68;12000",isoMap),"Timestamp without offset rejected");
Reject(()=>MeasurementWorkspaces.Review(savedWorkspace with{CursorA=101}),"Invalid workspace cursor rejected");
Assert(AdaptiveDiagnosis.TelemetryReview("coolant",external).Source==ExternalMeasurements.Source,"Adaptive review retains external provenance");
var absentRelated=FaultCases.Demo() with{Current=FaultCases.Demo().Current with{Outcome="unavailable",Raw=null}};
Assert(HypothesisWorkbench.Review(dossierDemo with{Faults=absentRelated}).Hypotheses.Single(h=>h.Id=="fault-topic-P0571").Status=="open","Unavailable fault response cannot support or refute hypothesis");

// Offline package rules: timestamp gaps, missing values, multi-condition AND, source and validation.
var eventRule=new OfflineEventRule("low","Low test","Synthetic threshold","Inspect data",0,2,2,2,[new("coolant","°C","lt",75),new("speed","km/h","gte",20)]);
var eventPackage=new OfflineDiagnosticPackage("autodiag.offline-package.v1","test.package","1.0","Synthetic","OBDetektiv","MIT","Original test fixture","offline-heuristic",[eventRule]);
var epoch=new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero);
TelemetryFrame EventFrame(int seconds,double? temp,double speed=30)=>new(epoch.AddSeconds(seconds),ObdMode01.Pids.Select(p=>{
    double? v=p.Key=="coolant"?temp:p.Key=="speed"?speed:null;
    return new Measurement(p.Key,p.Label,p.Unit,v,v is null?"external-missing":"external-unverified");}).ToArray());
TelemetryRecording EventRecording(params TelemetryFrame[] frames)=>new("autodiag.telemetry.v1",ExternalMeasurements.Source,"test",frames);
var eventInput=EventRecording(EventFrame(0,70),EventFrame(1,70),EventFrame(2,70),EventFrame(3,null),EventFrame(4,70),EventFrame(5,70),EventFrame(8,70),EventFrame(9,70),EventFrame(10,70),EventFrame(11,70,0));
var eventResult=OfflineDiagnosticPackages.Review(eventPackage,eventInput);
Assert(eventResult.Events.Count==2&&eventResult.Events[0].FirstFrame==0&&eventResult.Events[0].LastFrame==2&&eventResult.Events[1].FirstFrame==6&&eventResult.Events[1].LastFrame==8,"Missing samples and large gaps split event runs");
Assert(eventResult.Rules[0] is {EligibleFrames:10,UnknownFrames:1,MatchingFrames:8,NonmatchingFrames:1,EventCount:2},"Event accounting and AND condition");
Assert(eventResult.Source==ExternalMeasurements.Source&&eventResult.PackageSha256.Length==64,"Event review provenance and package fingerprint");
Assert(OfflineDiagnosticPackages.Review(eventPackage,EventRecording(EventFrame(0,70),EventFrame(0,70))).Events.Count==0,"Duplicate timestamps cannot extend span");
Assert(OfflineDiagnosticPackages.Review(eventPackage with{Rules=[eventRule with{EarliestSeconds=2}]},eventInput).Events.Single().FirstFrame==6,"Earliest timestamp gate");
Assert(OfflineDiagnosticPackages.Review(eventPackage,EventRecording(EventFrame(0,75),EventFrame(1,75),EventFrame(2,75))).Events.Count==0,"Strict threshold boundary");
Assert(OfflineDiagnosticPackages.Review(eventPackage,EventRecording(EventFrame(0,70),EventFrame(1,70),EventFrame(2,70))).Events.Single().ObservedSpanSeconds==2,"Final run closed at end of recording");
var eventJson=ReportJson.Serialize(eventPackage);
Assert(OfflineDiagnosticPackages.Review(OfflineDiagnosticPackages.Parse(eventJson),eventInput).PackageSha256==eventResult.PackageSha256,"Normalized fingerprint stable after roundtrip");
Reject(()=>OfflineDiagnosticPackages.Parse(eventJson.Replace("\"scope\":", "\"scope\":\"offline-heuristic\",\"scope\":")),"Duplicate package key rejected");
Reject(()=>OfflineDiagnosticPackages.Parse(eventJson.Replace("\"scope\":", "\"nativeRequest\":\"test\",\"scope\":")),"Unknown action field rejected");
Reject(()=>OfflineDiagnosticPackages.Parse(eventJson.Replace("\"minimumFrames\": 2,", "")),"Missing rule field rejected");
Reject(()=>OfflineDiagnosticPackages.Validate(eventPackage with{Rules=[eventRule,eventRule]}),"Duplicate rule ID rejected");
Reject(()=>OfflineDiagnosticPackages.Validate(eventPackage with{Rules=[eventRule with{Conditions=[new("map","bar","lt",1)]}]}),"Package rejects wrong normalized unit");
Reject(()=>OfflineDiagnosticPackages.Validate(eventPackage with{Rules=[eventRule with{MaximumGapSeconds=0}]}),"Zero gap rejected");
Reject(()=>OfflineDiagnosticPackages.Validate(eventPackage with{Rules=[eventRule with{Conditions=[new("coolant","°C","lt",double.NaN)]}]}),"Nonfinite threshold rejected");
var manyEventInput=EventRecording(Enumerable.Range(0,600).Select(i=>EventFrame(i,i%2==0?70:80)).ToArray());
var singleEventRule=eventRule with{MinimumFrames=1,MinimumSpanSeconds=0};
var limitedEvents=OfflineDiagnosticPackages.Review(eventPackage with{Rules=[singleEventRule]},manyEventInput);
Assert(limitedEvents.Events.Count==256&&limitedEvents.Rules[0].EventCount==300&&limitedEvents.Rules[0].OmittedEvents==44,"Bounded event list with complete aggregate count");
Console.WriteLine("Offline diagnostic package checks added.");

// CSV wizard: same parser for preview and import; preview is intentionally not full validation.
var wizardText="Zeit;\"Temp F\";V\n0;68;12000\n1,5;86;\n";
var wizardPreview=ExternalMeasurements.Preview(wizardText,";",1);
Assert(wizardPreview.Headers.SequenceEqual(new[]{"Zeit","Temp F","V"})&&wizardPreview.Rows.Count==1&&wizardPreview.Rows[0][1]=="68","Wizard preview shares CSV quote handling and row limit");
Assert(ExternalMeasurements.Preview("\"A;B\";\"C\"\n\"one\"\"two\";3",";").Rows[0][0]=="one\"two","Quoted delimiters and escaped quote preview");
Reject(()=>ExternalMeasurements.Preview("Zeit;Zeit\n0;1",";"),"Duplicate header rejected in wizard");
Reject(()=>ExternalMeasurements.Preview("Zeit;V\n0",";"),"Unequal preview columns rejected");
Reject(()=>ExternalMeasurements.Preview("Zeit;V\n0;1",";",11),"Preview row limit");
Reject(()=>ExternalMeasurements.Preview(string.Join(';',Enumerable.Range(0,129).Select(i=>"C"+i)),";"),"129 columns rejected");
Assert(ExternalMeasurements.Preview(string.Join(';',Enumerable.Range(0,128).Select(i=>"C"+i)),";").Headers.Count==128,"128 columns accepted");
Assert(ExternalMeasurements.Preview("Zeit;Temp F;V\n0;68;12000\n1;bad;12000",";",1).Rows.Count==1,"Preview does not claim whole-file validation");
Reject(()=>ExternalMeasurements.Parse("Zeit;Temp F;V\n0;68;12000\n1;bad;12000",csvMap),"Invalid row after preview rejected");
Assert(ExternalMeasurements.ExplicitStart("2026-01-01T10:00:00+01:00").UtcDateTime.Hour==9,"Explicit wizard start offset");
Reject(()=>ExternalMeasurements.ExplicitStart("2026-01-01T10:00:00"),"Wizard start without offset rejected");
Assert(ExternalMeasurements.Units("map").Contains("bar-absolute")&&!ExternalMeasurements.Units("map").Contains("bar"),"Pressure units explicitly absolute");
var wizardTemp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".csv");
try{File.WriteAllText(wizardTemp,wizardText);var snapshot=ExternalMeasurements.ReadSnapshot(wizardTemp);File.WriteAllText(wizardTemp,"invalid");Assert(ExternalMeasurements.Parse(snapshot,csvMap).Frames.Count==2,"Preview snapshot independent of later file edit");}finally{File.Delete(wizardTemp);}
var investigation=InvestigationPlan.Review(dossierDemo);
Assert(investigation.Source=="simulation"&&investigation.EvidenceRevision==dossierReview.EvidenceRevision,"Investigation source and revision preserved");
Assert(investigation.Next?.Step.Id==dossierReview.NextUnreviewed?.Id,"Existing priority retained");
Assert(investigation.Pending.Single(i=>i.Step.Id=="primary/transfer-resume").Links.Any(l=>l.HypothesisId=="transfer-resume"&&l.SharedEvidenceIds.Contains("primary/resume.01")),"Shared evidence connects RESUME test and hypothesis");
Assert(investigation.Pending.Single(i=>i.Step.Id=="primary/collect-set").MissingEvidenceIds.Count==2,"Both missing SET observations visible");
Assert(InvestigationPlan.Review(noted).Documented.Single(i=>i.Step.Id=="primary/transfer-resume").Step.ReviewState=="blocked","Blocked test stays documented not repaired");
Assert(InvestigationPlan.Review(merged).Pending.All(i=>i.Step.Id!="primary/transfer-resume"),"New evidence removes obsolete recommendation");
Assert(InvestigationPlan.Review(DiagnosticDossier.NewTelemetry("coolant",external,"unknown")).PrimarySource==ExternalMeasurements.Source,"Investigation retains external primary source");
Reject(()=>InvestigationPlan.FromCase(dossierReview,HypothesisWorkbench.Review(merged)),"Cross-revision links rejected");
{
    var currentCase = HypothesisWorkbench.EvaluateWithAcquisition(dossierDemo);
    var updatedCase = HypothesisWorkbench.EvaluateWithAcquisition(merged);
    Reject(() => NextInvestigation.FromCase(dossierReview, updatedCase.Hypotheses, investigation, currentCase.Acquisition),
        "The next investigation cannot reuse hypotheses from another revision");
    Reject(() => NextInvestigation.FromCase(dossierReview, currentCase.Hypotheses, InvestigationPlan.Review(merged), currentCase.Acquisition),
        "The next investigation cannot reuse a plan from another revision");
    Reject(() => NextInvestigation.FromCase(dossierReview, currentCase.Hypotheses, investigation, updatedCase.Acquisition),
        "The next investigation cannot reuse acquisition advice from another revision");
}
Console.WriteLine("CSV wizard and investigation graph checks added.");

// Closed virtual vehicle: exercise the actual dossier and qualitative hypothesis engine.
var initialVehicleLab=VirtualVehicleLab.Run("healthy",[]);
var reviewedLabCase = initialVehicleLab.Dossier;
foreach (var step in initialVehicleLab.Review.Steps)
    reviewedLabCase = DiagnosticDossier.Annotate(reviewedLabCase, initialVehicleLab.Review.EvidenceRevision,
        step.Id, "deferred", "Synthetic review");
var reviewedLab = initialVehicleLab with { Dossier = reviewedLabCase, Review = DiagnosticDossier.Review(reviewedLabCase) };
Assert(initialVehicleLab.Review.NextUnreviewed != null && reviewedLab.Review.NextUnreviewed == null &&
    VirtualVehicleLab.Summary(reviewedLab).Contains("Kein offener Vorschlag"), "No invented action after reviewing every lab step");

Assert(!ElmBatteryLab.Matches(0,"ok","ok",["ATI"]) && !ElmBatteryLab.Matches(2,"ok","ok",["ATI"]),
    "Battery simulation requires exactly one close");
Assert(!ElmBatteryLab.Matches(1,"timeout","ok",["ATRV"]) && !ElmBatteryLab.Matches(1,"ok","ok",["ATI","unexpected"]),
    "Battery simulation rejects a different outcome or command");
foreach (var scenario in VirtualEcuLab.Scenarios)
    RejectWith<ArgumentException>(() => VirtualEcuLab.Run("faults",scenario.Id.ToUpperInvariant()),
        "Virtual ECU rejects wrong scenario casing: " + scenario.Id);
// Several switch arms can share one exception target in an instrumented build.
// Check missing names and near misses directly, independently of the hit count.
foreach (string? unknown in new string?[] { null, "", "quiet", "no-replies", "pending-limit ", "wrong-then-late" })
    RejectWith<ArgumentException>(() => VirtualEcuLab.Run("faults",unknown!),
        "Virtual ECU rejects absent or unlisted scenario: " + (unknown ?? "<null>"));
var labSample = new VirtualTelemetryLab.Sample(24,1600,40,80,14);
Assert(labSample.Value("iat") == 21 && labSample.Value("maf") == 38 && labSample.Value("map") == 140,
    "Synthetic values retain the five-second period and load scaling");
foreach (var pid in ObdMode01.Pids)
    RejectWith<InvalidOperationException>(() => labSample.Value(pid.Key.ToUpperInvariant()),
        "Unknown metric never gets a synthetic value: " + pid.Key);
foreach (string? unknown in new string?[] { null, "", "ect", "vss", "lambda", "volts" })
    RejectWith<InvalidOperationException>(() => labSample.Value(unknown!),
        "Unlisted metric cannot substitute for a known signal: " + (unknown ?? "<null>"));
Assert(initialVehicleLab.CompatibleModels.Count==7&&initialVehicleLab.Observations.Count==0&&initialVehicleLab.Review.Primary.Evidence.Where(e=>e.Id!="clutch.01").All(e=>e.State==EvidenceState.Missing),"Vehicle lab initial state contains no hidden observations");
var labTransfer=VirtualVehicleLab.Run("resume-transfer",["resume"]);
Assert(labTransfer.CompatibleModels.Order().SequenceEqual(new[]{"combined","resume-transfer"})&&labTransfer.Hypotheses.Hypotheses.Any(h=>h.Id=="transfer-resume"&&h.Status=="supported-for-review"),"Lab RESUME transfer leaves combined model open");
Assert(labTransfer.Choices[0].SeparatedPairs==1&&labTransfer.Choices[0].TotalPairs==1,"Follow-up can discriminate remaining synthetic pair");
var labCombined=VirtualVehicleLab.Run("combined",["resume","brake-pedal","faults","modules"]);
Assert(labCombined.CompatibleModels.SequenceEqual(new[]{"combined"})&&labCombined.Review.Primary.Evidence.Single(e=>e.Id=="brake-pedal.01").State==EvidenceState.Unchanged&&labCombined.Review.RelatedFaults?.Codes?.Contains("P0571")==true,"Combined case retains both abnormalities");
Assert(labCombined.Hypotheses.Hypotheses.Any(h=>h.Id=="transfer-resume"&&h.Status=="supported-for-review")&&labCombined.Hypotheses.Hypotheses.Any(h=>h.Id=="pedal-brake-pedal"&&h.Status=="supported-for-review"),"Both qualitative hypotheses retained");
var labMissing=VirtualVehicleLab.Run("engine-unavailable",["resume","faults","modules"]);
Assert(labMissing.Review.Primary.Evidence.Single(e=>e.Id=="resume.01").State==EvidenceState.Missing&&labMissing.Review.RelatedFaults?.Codes is null&&labMissing.Hypotheses.Hypotheses.Single(h=>h.Id=="transfer-resume").Status=="open","No engine response is not a transfer diagnosis or empty fault list");
Assert(labMissing.Observations.Single(o=>o.CheckId=="modules").Modules!["01"]=="no-response","Module observations remain separate");
Assert(labCombined.Dossier.Source=="simulation"&&labCombined.Dossier.DigitalCaptures!.All(c=>c.Source=="simulation")&&labCombined.Hypotheses.Source=="simulation"&&labCombined.Investigation.Source=="simulation","Synthetic provenance across all layers");
Assert(DiagnosticDossier.Parse(ReportJson.Serialize(labCombined.Dossier)).Source=="simulation","Synthetic dossier roundtrip");
Assert(VirtualVehicleLab.Run("healthy",["on","off"]).Review.Primary.Evidence.Where(e=>e.Id.StartsWith("on.")||e.Id.StartsWith("off.")).All(e=>e.State==EvidenceState.Expected),"Latching switches preserve expected semantics");
foreach(var model in VirtualVehicleLab.Scenarios)
{
    var result=VirtualVehicleLab.Run(model.Id,VirtualVehicleLab.Checks.Select(c=>c.Id).ToArray());
    Assert(result.CompatibleModels.SequenceEqual(new[]{model.Id})&&result.Choices.Count==0,"Full synthetic discrimination: "+model.Id);
    var first=VirtualVehicleLab.Run(model.Id,["resume"]);
    Assert(first.CompatibleModels.Contains(model.Id)&&first.Choices.All(c=>c.SeparatedPairs>=0&&c.SeparatedPairs<=c.TotalPairs),"Pair counts bounded: "+model.Id);
    Assert(ReportJson.Serialize(first)==ReportJson.Serialize(VirtualVehicleLab.Run(model.Id,["resume"])),"Deterministic lab: "+model.Id);
}
Reject(()=>VirtualVehicleLab.Run("unknown",[]),"Unknown vehicle lab scenario rejected");
Reject(()=>VirtualVehicleLab.Run("healthy",["resume","resume"]),"Duplicate lab check rejected");
Reject(()=>VirtualVehicleLab.Run("healthy",["unknown"]),"Unknown lab check rejected");
Console.WriteLine("Virtual vehicle lab checks added.");

// Repair comparison uses the same rules, observes missingness and never declares a repair.
var repairBefore=EventRecording(EventFrame(0,70),EventFrame(1,70),EventFrame(2,70));
var repairAfter=EventRecording(EventFrame(10,85),EventFrame(11,85),EventFrame(12,85));
OfflineInputChecks.Run(Assert, eventPackage, repairBefore, repairAfter);
var repairReport=RepairComparison.Compare(eventPackage,repairBefore,repairAfter);
TelemetryRecording UnderLoad(TelemetryRecording input, double load) => input with
{
    Frames = input.Frames.Select(f => f with
    {
        Values = f.Values.Select(v => v.Id == "load" ? v with { Value = load, Quality = "external-unverified" } : v).ToArray()
    }).ToArray()
};
var loadBefore = UnderLoad(repairBefore, 85);
var stoppedAfter = EventRecording(EventFrame(10,85,0), EventFrame(11,85,0), EventFrame(12,85,0));
Assert(RepairComparison.Compare(eventPackage, loadBefore, UnderLoad(stoppedAfter, 85)).Rules.Single().Finding == "insufficient-conditions",
    "Stationary follow-up does not cover an event that required movement");
Assert(RepairComparison.Compare(eventPackage, loadBefore, UnderLoad(repairAfter, 25)).Rules.Single().Finding == "insufficient-conditions", "No comparable load is not repair verification");
Assert(RepairComparison.Compare(eventPackage, loadBefore, repairAfter).Rules.Single().Finding == "insufficient-conditions", "Unknown load keeps recheck open");
Assert(RepairComparison.Compare(eventPackage, loadBefore, UnderLoad(repairAfter, 82)).Rules.Single().Interpretation.Contains("Unter diesen Bedingungen"), "Comparable load supports limited nonrecurrence only");
Assert(repairReport.Rules.Single().Interpretation.Contains("Lastvergleich offen") &&
    RepairComparison.Compare(eventPackage, loadBefore, repairAfter).Rules.Single().Interpretation.Contains("Nachprüfung offen"),
    "Both insufficient conditions and a later absence leave the repair check open");
Assert(repairReport.Rules.Single().Finding=="not-observed-later"&&repairReport.Rules.Single().Before.MatchingSamplePercent==100&&repairReport.Rules.Single().After.MatchingSamplePercent==0,"Observed change, not repair verdict");
Assert(RepairComparison.Compare(eventPackage,repairBefore,EventRecording(EventFrame(10,85))).Rules.Single().Finding=="insufficient-observation","Short capture cannot establish nonrecurrence");
Assert(RepairComparison.Compare(eventPackage,repairBefore,EventRecording(EventFrame(10,85),EventFrame(11,null),EventFrame(12,85))).Rules.Single().Finding=="insufficient-observation","Unknown breaks opportunity");
Assert(RepairComparison.Compare(eventPackage,repairBefore,EventRecording(EventFrame(10,85),EventFrame(11,85),EventFrame(12,85),EventFrame(13,null))).Rules.Single().Finding=="incomplete-data","Unknown not treated as normal");
Assert(RepairComparison.Compare(eventPackage,repairBefore,EventRecording(EventFrame(10,85),EventFrame(20,85),EventFrame(30,85))).Rules.Single().Finding=="insufficient-observation","Gaps cannot create opportunity");
Reject(()=>RepairComparison.Compare(eventPackage,repairAfter,repairBefore),"Reversed captures rejected");
Reject(()=>RepairComparison.Compare(eventPackage,repairBefore,repairBefore),"Overlapping captures rejected");
Reject(()=>RepairComparison.Compare(eventPackage,repairBefore,repairAfter with{Vehicle="different"}),"Different labels rejected");
var eventDossier=DiagnosticDossier.NewTelemetry("coolant",repairBefore,"unknown");
var eventDossierWithRules=eventDossier with{EventPackage=eventPackage};
var eventDossierReview=DiagnosticDossier.Review(eventDossierWithRules);
var eventSummary=DiagnosticDossier.Summary(eventDossierReview);
Assert(eventSummary.Contains(eventDossierReview.EventEvidence!.PackageSha256) &&
    eventSummary.Contains(eventDossierReview.EventEvidence.RecordingSha256) &&
    eventSummary.Contains("low: 1 Ereignisse") && eventSummary.Contains(eventDossierReview.EventEvidence.Limitation),
    "Dossier summary retains offline package and recording identity, event count and limitation");
Assert(eventDossierReview.EventEvidence?.Events.Count==1&&eventDossierReview.Steps.Any(s=>s.Id=="event/low"),"Event evidence supplies follow-up");
Assert(eventDossierReview.EvidenceRevision!=DiagnosticDossier.Review(eventDossier).EvidenceRevision,"Package changes revision");
Assert(DiagnosticDossier.Review(DiagnosticDossier.Parse(ReportJson.Serialize(eventDossierWithRules))).EvidenceRevision==eventDossierReview.EvidenceRevision,"Package roundtrip preserves revision");
Assert(InvestigationPlan.Review(eventDossierWithRules).Pending.Single(p=>p.Step.Id=="event/low").Links.Any(l=>l.HypothesisId=="event-low"),"Event evidence links to hypotheses");
Assert(HypothesisWorkbench.Review(eventDossierWithRules with{Telemetry=repairAfter}).Hypotheses.Single(h=>h.Id=="event-low").Status=="open","Absent events do not refute hypothesis");
Reject(()=>DiagnosticDossier.Review(DiagnosticDossier.Demo() with{EventPackage=eventPackage}),"Package on cruise case rejected");
Console.WriteLine("Repair comparison and event dossier checks added.");
Assert(RepairComparison.Compare(eventPackage,repairBefore,EventRecording(EventFrame(10,85),EventFrame(11,85),EventFrame(12,85),EventFrame(30,85))).Rules.Single().Finding=="incomplete-data","Large gap remains explicit even after sufficient observed run");

// Time series quality: no bridging missing, duplicate or far-apart observations.
var seriesRecording=EventRecording(EventFrame(0,70),EventFrame(1,70),EventFrame(2,70),EventFrame(3,null),EventFrame(4,70),EventFrame(5,70),EventFrame(5,70),EventFrame(6,80),EventFrame(20,80),EventFrame(21,80),EventFrame(22,80));
var seriesAnalysis=TimeSeriesDiagnostics.Review(seriesRecording,["coolant"],2,2);
var seriesTrack=seriesAnalysis.Tracks.Single();
Assert(seriesTrack.Available==10&&seriesTrack.Missing==1,"Series keeps missing values explicit");
Assert(seriesTrack.DuplicateTimePairs==1&&seriesTrack.GapPairs==1,"Series identifies duplicate times and gaps");
Assert(seriesTrack.ComparablePairs==6,"Series compares only adjacent valid distinct-time samples within gap");
Assert(seriesTrack.ConstantRunCount==2&&seriesTrack.ConstantRuns.Select(x=>x.FirstFrame).SequenceEqual(new[]{0,8}),"Series plateau splits at duplicate, missing and gap");
Assert(seriesTrack.LargestAbsoluteJump is {FromFrame:6,ToFrame:7,Delta:10,Seconds:1,RatePerSecond:10},"Series finds observed largest delta");
Assert(seriesAnalysis.Source==ExternalMeasurements.Source,"Series preserves source");
Assert(TimeSeriesDiagnostics.Review(EventRecording(EventFrame(0,null)),["coolant"]).Tracks.Single().LargestAbsoluteJump is null,"No delta from missing singleton");
Assert(TimeSeriesDiagnostics.Review(EventRecording(EventFrame(0,70),EventFrame(30,90)),["coolant"],5,1).Tracks.Single().LargestAbsoluteJump is null,"No delta across time gap");
Assert(TimeSeriesDiagnostics.Review(EventRecording(EventFrame(0,70),EventFrame(0,90)),["coolant"],5,1).Tracks.Single().LargestAbsoluteJump is null,"No rate from duplicate timestamp");
Assert(TimeSeriesDiagnostics.Review(EventRecording(EventFrame(0,70),EventFrame(1,70)),["coolant"],1,1).Tracks.Single().ConstantRunCount==1,"Inclusive gap and duration boundaries");
var seriesMany=EventRecording(Enumerable.Range(0,402).Select(i=>EventFrame(i,(i/2)%2==0?70:80)).ToArray());
var seriesManyTrack=TimeSeriesDiagnostics.Review(seriesMany,["coolant"],1,1).Tracks.Single();
Assert(seriesManyTrack.ConstantRunCount==201&&seriesManyTrack.ConstantRuns.Count==100,"Plateau output bounded, total retained");
Reject(()=>TimeSeriesDiagnostics.Review(seriesRecording,["coolant","coolant"]),"Duplicate series metrics rejected");
Reject(()=>TimeSeriesDiagnostics.Review(seriesRecording,["unregistered"]),"Unknown series metric rejected");
Reject(()=>TimeSeriesDiagnostics.Review(seriesRecording,["coolant"],0,1),"Nonpositive gap rejected");
Reject(()=>TimeSeriesDiagnostics.Review(seriesRecording,["coolant"],5,double.NaN),"Nonfinite span rejected");
Assert(TimeSeriesDiagnostics.Profiles.All(p=>p.Metrics.Count<=4&&p.Metrics.Distinct().Count()==p.Metrics.Count&&p.Metrics.All(k=>ObdMode01.Pids.Any(x=>x.Key==k))),"Instrument profile keys valid and unique");

// v0.9.16: data-only workflow gates and repeat observations; no native operations.
var flowPkg=DeclarativeWorkflow.CruiseDefault();
var flowDemo=DeclarativeWorkflow.Review(flowPkg,DiagnosticDossier.Demo());
Assert(flowDemo.Source=="simulation"&&flowDemo.Next?.Id=="transfer","Workflow paired observation recommends transfer check");
Assert(flowDemo.Stages.Single(x=>x.Id=="inhibit").Status=="not-matched","Different observation disables branch");
var flowBlank=DeclarativeWorkflow.Review(flowPkg,DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic"));
Assert(flowBlank.Stages.Single(x=>x.Id=="collect-origin").Status=="applicable","Explicit missing condition requests data");
Assert(flowBlank.Stages.Single(x=>x.Id=="origin-expected").Status=="waiting-evidence","Unknown does not satisfy expected state");
Assert(flowBlank.Stages.Single(x=>x.Id=="transfer").Status=="blocked","Missing prerequisite blocks dependent branch");
var flowJson=ReportJson.Serialize(flowPkg);
Assert(DeclarativeWorkflow.Review(DeclarativeWorkflow.Parse(flowJson),DiagnosticDossier.Demo()).PackageSha256==flowDemo.PackageSha256,"Workflow normalized fingerprint stable");
Reject(()=>DeclarativeWorkflow.Validate(flowPkg with{Stages=[flowPkg.Stages[3],..flowPkg.Stages.Take(3)]}),"Forward dependency rejected");
Reject(()=>DeclarativeWorkflow.Validate(flowPkg with{Stages=[flowPkg.Stages[0] with{Requires=[flowPkg.Stages[0].Id]}]}),"Self cycle rejected");
Reject(()=>DeclarativeWorkflow.Validate(flowPkg with{Stages=[flowPkg.Stages[0],flowPkg.Stages[0]]}),"Duplicate workflow stage rejected");
Reject(()=>DeclarativeWorkflow.Validate(flowPkg with{Stages=[flowPkg.Stages[0] with{Conditions=[new("unregistered","Expected")]}]}),"Unknown evidence key rejected");
Reject(()=>DeclarativeWorkflow.Validate(flowPkg with{Stages=[flowPkg.Stages[0] with{Conditions=[new("resume.16","expected")]}]}),"Invalid state rejected");
Reject(()=>DeclarativeWorkflow.Validate(flowPkg with{Stages=[flowPkg.Stages[0] with{Conditions=[new("resume.16","Expected"),new("resume.16","Missing")]}]}),"Duplicate condition rejected");
Reject(()=>DeclarativeWorkflow.Parse(flowJson.Insert(flowJson.IndexOf('{')+1,"\"schema\":\"duplicate\",")),"Duplicate JSON key rejected");
Reject(()=>DeclarativeWorkflow.Parse(flowJson.Insert(flowJson.IndexOf('{')+1,"\"command\":\"ignored\",")),"Unknown field rejected");
Reject(()=>DeclarativeWorkflow.Parse(new string(' ',DeclarativeWorkflow.MaxBytes+1)),"Oversize workflow rejected");
Reject(()=>DeclarativeWorkflow.Review(flowPkg,DiagnosticDossier.NewTelemetry("coolant",Telemetry.MakeDemo(10),"unknown")),"Wrong topic rejected");
var invalidWorkflowInputs=new[]{"null","[]","{}","{\"schema\":null}","{\"schema\":\"autodiag.workflow.v1\"}","{",flowJson+"{}"};
foreach(var bad in invalidWorkflowInputs)Reject(()=>DeclarativeWorkflow.Parse(bad),"Invalid workflow JSON rejected");
var flowRepeatBefore=DiagnosticDossier.NewCruise("step;channel;before;during;after\nresume;16;0;1;0\nresume;01;0;0;0","automatic");
var flowRepeatAfter=DiagnosticDossier.NewCruise("step;channel;before;during;after\nresume;16;0;1;0\nresume;01;0;1;0","automatic");
var flowRepeat=RepeatEvidence.Review(flowRepeatBefore,flowRepeatAfter);
Assert(flowRepeat.ChangedKnown==1&&flowRepeat.SameKnown==1&&flowRepeat.Signals.Single(x=>x.Id=="clutch.01").Classification=="not-applicable","Repeat review separates changed, stable and N/A signals");
Assert(RepeatEvidence.Review(flowRepeatBefore,DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic")).ChangedKnown==0,"Missing repeat evidence is not a changed signal");
Reject(()=>RepeatEvidence.Review(flowRepeatBefore,flowRepeatAfter with{Context="unknown"}),"Repeat context mismatch rejected");
Reject(()=>RepeatEvidence.Review(flowRepeatBefore,flowRepeatAfter with{Source="simulation"}),"Repeat source mismatch rejected");
Assert(DossierComparison.Compare(flowRepeatBefore,flowRepeatAfter).RepeatSignals?.ChangedKnown==1,"Case diff includes normalized repeat review");
{
    const string fixtureProfile="0123456789abcdef0123456789abcdef";
    const string conditions="Künstliche Standprobe <Test> · Zündung an · Motor aus · gleicher Katalog";
    var started=new DateTimeOffset(2026,1,1,8,0,0,TimeSpan.Zero);
    DigitalCapture Capture(bool response,DateTimeOffset time,string source="manual-unverified")=>
        new("autodiag.digital.v2",source,"resume",
            [new(0,false,false,"before",time),new(900,true,response,"during",time.AddSeconds(1)),new(2000,false,false,"after",time.AddSeconds(2))]);
    var basis=DiagnosticDossier.NewCruise("step;channel;before;during;after\nbrake-pedal;01;0;1;0","automatic") with{VehicleProfileId=fixtureProfile};
    var before=DiagnosticDossier.MergeDigital(basis,Capture(false,started));
    var after=DiagnosticDossier.MergeDigital(basis,Capture(true,started.AddMinutes(10)));
    var plan=CruiseRecheckPlan.Review(before,after,conditions," "+conditions+" ");
    var resume=plan.Steps.Single(x=>x.Step=="resume");
    Assert(plan.Schema=="autodiag.cruise-recheck.v1"&&plan.Source=="manual-unverified"&&plan.Setup.VehicleProfileId==fixtureProfile&&
        plan.Setup.ConditionsState=="reported-same"&&plan.Setup.BeforeConditions==conditions,"Recheck preserves both explicit stand conditions and manual vehicle association");
    Assert(resume.State=="later-expected-pattern"&&plan.Next.Id=="resume"&&plan.Preparation.Count==0,"A later plausible RESUME pattern leads to an independent recheck before general gaps");
    Assert(plan.BeforeRevision==DiagnosticDossier.Review(before).EvidenceRevision&&plan.AfterRevision==DiagnosticDossier.Review(after).EvidenceRevision&&
        plan.InhibitCheck.Id=="gra-inhibit"&&plan.Setup.ReferenceState=="undocumented","Comparison is tied to both revisions and keeps the separate inhibition check");
    Assert(resume.Before.Source=="manual-unverified/digital"&&resume.Before.Channels.Single(x=>x.Address=="01").Phases[1] is
        {State:"inactive",RelativeMilliseconds:900,EnteredAt:var t}&&t==started.AddSeconds(1)&&
        resume.After.Channels.Single(x=>x.Address=="01").Phases[1].State=="active","Recheck carries the original per-phase value, relative time and UTC entry time");
    Assert(plan.Steps.Single(x=>x.Step=="clutch") is {State:"not-applicable",After.Channels:[{Phases.Count:0}]},"Automatic transmission excludes clutch even when a step exists in the comparison");
    Assert(CruiseRecheckPlan.Review(before,after).Next.Id=="capture-conditions"&&
        CruiseRecheckPlan.Review(before,after,conditions,"Künstlich abweichend").Setup.ConditionsState=="reported-different","Unknown and changed stand conditions stay distinct");
    Assert(CruiseRecheckPlan.Review(before,after with{Context="manual"}).Next.Id=="gearbox-context"&&
        CruiseRecheckPlan.Review(before with{Context="unknown"},after with{Context="unknown"},conditions,conditions).Steps.Single(x=>x.Step=="clutch").State=="gearbox-required",
        "Different gearboxes block the comparison and unknown applicability remains open");
    Assert(CruiseRecheckPlan.Review(before,before,conditions,conditions).Next.Id=="same-revision","Opening identical evidence does not establish a follow-up");
    var unchangedDigital=before with{Signals=before.Signals+"\nset;01;0;0;0"};
    Assert(CruiseRecheckPlan.Review(before,unchangedDigital,conditions,conditions).Steps.Single(x=>x.Step=="resume").State=="same-documented-phases",
        "A revision change can carry the exact same marked digital observation");
    var earlierUnbound=before with{VehicleProfileId=null};
    Assert(CruiseRecheckPlan.Review(earlierUnbound,after with{VehicleProfileId=null},conditions,conditions).Next.Id=="vehicle-profile","Unbound manual cases require independent vehicle assignment before interpretation");
    Reject(()=>CruiseRecheckPlan.Review(before,after with{VehicleProfileId="11111111111111111111111111111111"}),"Recheck rejects different profile IDs");
    Reject(()=>CruiseRecheckPlan.Review(before,DiagnosticDossier.Demo()),"Recheck refuses mixed simulations and manual inputs");
    Reject(()=>CruiseRecheckPlan.Review(before,after,new string('X',CruiseRecheckPlan.MaxConditionsLength+1),conditions),"Recheck bounds operator-provided conditions");
    Reject(()=>CruiseRecheckPlan.Review(before,after,"Test\nfalse line",conditions),"Recheck conditions cannot inject a report line");
    var imported=DiagnosticDossier.MergeDigital(basis,Capture(true,started.AddMinutes(10),"offline-unverified"));
    Assert(CruiseRecheckPlan.Review(before,imported,conditions,conditions).Steps.Single(x=>x.Step=="resume").State=="source-differs","A digital import and local manual entry retain different provenance");
    var complete=Capture(true,started.AddMinutes(20));
    var unavailable=complete with{Samples=[complete.Samples[0],complete.Samples[1] with{Engine=null,EngineReportedUnsupported=true},complete.Samples[2]]};
    var unavailableCase=DiagnosticDossier.MergeDigital(basis,unavailable);
    var support=CruiseRecheckPlan.Review(before,unavailableCase,conditions,conditions).Steps.Single(x=>x.Step=="resume");
    Assert(support.State=="reported-unsupported"&&support.After.Channels.Single(x=>x.Address=="01").Phases[1].State=="reported-unsupported"&&
        CruiseRecheckPlan.Review(before,basis,conditions,conditions).Steps.Single(x=>x.Step=="resume").State=="incomplete-evidence",
        "Reported unsupported and unknown phases produce distinct follow-up steps");
    Assert(plan.Steps.Single(x=>x.Step=="brake-pedal").After.Channels.Single().Phases.All(x=>x.EnteredAt is null&&x.RelativeMilliseconds is null),
        "Matrix-only observations preserve unknown timing");
    Assert(!ReportJson.Serialize(DossierComparison.Compare(before,after)).Contains("cruiseRecheck")&&
        DossierComparison.Compare(before,after,includeCruiseRecheck:true).CruiseRecheck?.AfterRevision==plan.AfterRevision,
        "Ordinary diff stays compatible and desktop opt-in shares the comparison");
    var html=MeasurementAcquisitionPlan.CaseHtml(DiagnosticDossier.Review(after),MeasurementAcquisitionPlan.Review(after),plan);
    Assert(html.Contains("GRA-Nachpr")&&html.Contains("&lt;Test&gt;")&&!html.Contains("<Test>"),"Private HTML includes the report and escapes manual conditions");
    Reject(()=>MeasurementAcquisitionPlan.CaseHtml(DiagnosticDossier.Review(before),MeasurementAcquisitionPlan.Review(before),plan),"HTML rejects a recheck from another active revision");
}

// v0.9.17 correlation, deterministic telemetry lab and grouped navigation.
var corrInput=EventRecording(Enumerable.Range(0,6).Select(i=>EventFrame(i,i*i,3*i*i+7)).ToArray());
var corrReport=SignalCorrelation.Review(corrInput,["coolant","speed"],1);
var corrPair=corrReport.Pairs.Single();
Assert(corrReport.Source==ExternalMeasurements.Source&&corrPair.Levels.Pairs==6&&Math.Abs(corrPair.Levels.Pearson!.Value-1)<1e-12,"Positive level correlation with preserved source");
Assert(corrPair.Rates.Pairs==5&&Math.Abs(corrPair.Rates.Pearson!.Value-1)<1e-12,"Positive rate correlation");
var corrNeg=SignalCorrelation.Review(EventRecording(Enumerable.Range(0,6).Select(i=>EventFrame(i,i*i,100-3*i*i)).ToArray()),["coolant","speed"],1).Pairs.Single();
Assert(Math.Abs(corrNeg.Levels.Pearson!.Value+1)<1e-12&&Math.Abs(corrNeg.Rates.Pearson!.Value+1)<1e-12,"Negative correlations");
var corrConst=SignalCorrelation.Review(EventRecording(Enumerable.Range(0,6).Select(i=>EventFrame(i,i,20)).ToArray()),["coolant","speed"],1).Pairs.Single();
Assert(corrConst.Levels.Pearson is null&&corrConst.Rates.Pearson is null,"Constant signal yields no coefficient");
var corrGap=SignalCorrelation.Review(EventRecording(EventFrame(0,1),EventFrame(1,2),EventFrame(1,3),EventFrame(2,4),EventFrame(3,null),EventFrame(10,5),EventFrame(11,6)),["coolant","speed"],2).Pairs.Single();
Assert(corrGap.Levels.Pairs==4&&corrGap.ExcludedLevelFrames==3&&corrGap.Rates.Pairs==1&&corrGap.SkippedRateIntervals==5,"No correlation bridge over duplicates, missing values or gaps");
Assert(corrGap.Rates.Pearson is null&&corrGap.Rates.Status=="insufficient-pairs","Small rate sample not reported");
Assert(SignalCorrelation.Review(corrInput,["coolant","speed","rpm"]).Pairs.Count==3,"All unordered metric pairs generated");
Reject(()=>SignalCorrelation.Review(corrInput,["coolant","coolant"]),"Duplicate correlation metric rejected");
Reject(()=>SignalCorrelation.Review(corrInput,["coolant","unregistered"]),"Unknown correlation metric rejected");
Reject(()=>SignalCorrelation.Review(corrInput,["coolant"]),"Single correlation metric rejected");
Reject(()=>SignalCorrelation.Review(corrInput,["coolant","speed"],double.NaN),"Nonfinite correlation gap rejected");
foreach(var labCase in VirtualTelemetryLab.Scenarios){
    var labRecording=VirtualTelemetryLab.Create(labCase.Id);Telemetry.Validate(labRecording);
    Assert(labRecording.Source=="simulation"&&ReportJson.Serialize(labRecording)==ReportJson.Serialize(VirtualTelemetryLab.Create(labCase.Id)),"Deterministic lab recording: "+labCase.Id);
    Assert(DiagnosticDossier.Review(VirtualTelemetryLab.Dossier(labCase.Id)).Source=="simulation","Lab dossier remains simulation: "+labCase.Id);
}
Assert(VirtualTelemetryLab.Create("voltage-gap").Frames.Count==140,"Synthetic gap leaves frames absent");
Assert(TimeSeriesDiagnostics.Review(VirtualTelemetryLab.Create("voltage-gap"),["voltage"],5,10).Tracks.Single().GapPairs==1,"Lab gap detected by real analysis");
Assert(TimeSeriesDiagnostics.Review(VirtualTelemetryLab.Create("coolant-flat"),["coolant"],5,10).Tracks.Single().ConstantRunCount==1,"Lab plateau detected by real analysis");
Assert(VirtualTelemetryLab.Create("voltage-dips").Frames.SelectMany(f=>f.Values).Any(v=>v.Id=="voltage"&&v.Value<12),"Synthetic voltage dips present");
Reject(()=>VirtualTelemetryLab.Create("unknown"),"Unknown lab scenario rejected");
Assert(NavigationCatalog.Pages.Select(p=>p.Index).Order().SequenceEqual(Enumerable.Range(0,19)),"Navigation catalog covers every page exactly once");
Assert(NavigationCatalog.Search("gd101").Single().Index==4&&NavigationCatalog.Search("CSV").Single().Index==15,"Navigation keyword search");
foreach(var query in new[]{"OBD Dongle","OBD-Adapter verbinden","GODIAG USB","Adapter anschließen","connect adapter"})
    Assert(NavigationCatalog.Search(query).Single().Index==4,"Find hardware by "+query);
Assert(NavigationCatalog.Search("diagnose workflow").Single().Index==17&&NavigationCatalog.Search("Control units").Single().Index==1,"Navigation multiword bilingual search");
Assert(NavigationCatalog.Search("no-such-function").Count==0,"Navigation handles no matches");
var strictTelemetry=ReportJson.Serialize(corrInput);
Assert(Telemetry.Parse(strictTelemetry).Frames.Count==6,"Strict telemetry roundtrip");
Reject(()=>Telemetry.Parse(strictTelemetry.Insert(strictTelemetry.IndexOf('{')+1,"\"source\":\"simulation\",")),"Duplicate telemetry property rejected");
Reject(()=>Telemetry.Parse(strictTelemetry.Replace("+00:00","")),"Timezone-free telemetry timestamp rejected");
Reject(()=>Telemetry.Parse(strictTelemetry.Insert(strictTelemetry.IndexOf('{')+1,"\"unknown\":true,")),"Unknown telemetry property rejected");
Reject(()=>Telemetry.Parse("{}"),"Empty telemetry rejected");

// v0.9.18: persisted workflows, repeat observation archive, safe case publication.
var persistBase=flowRepeatBefore;
var persistRevision=DiagnosticDossier.Review(persistBase).EvidenceRevision;
var persistCase=persistBase with{Workflow=flowPkg};
var persistReport=DiagnosticDossier.Review(persistCase);
Assert(persistReport.Workflow is not null&&persistReport.Workflow.EvidenceRevision==persistReport.EvidenceRevision&&persistReport.EvidenceRevision!=persistRevision,"Workflow participates in case revision");
Assert(persistReport.Steps.Any(s=>s.Id=="workflow/transfer"),"Applicable workflow stage becomes journal step");
var persistNote=DiagnosticDossier.Annotate(persistCase,persistReport.EvidenceRevision,"workflow/transfer","reviewed","test");
Assert(DiagnosticDossier.Review(persistNote).Steps.Single(s=>s.Id=="workflow/transfer").ReviewState=="reviewed","Workflow step annotated");
var persistRoundtrip=DiagnosticDossier.Parse(ReportJson.Serialize(persistNote));
Assert(DiagnosticDossier.Review(persistRoundtrip).EvidenceRevision==persistReport.EvidenceRevision,"Workflow and journal round trip");
var persistRemoved=DiagnosticDossier.Review(persistRoundtrip with{Workflow=null});
Assert(persistRemoved.Workflow is null&&persistRemoved.StaleNotes==1&&!persistRemoved.Steps.Any(s=>s.Group=="workflow"),"Removing package preserves older note, removes its steps");
Assert(DiagnosticDossier.Review(persistBase).Workflow is null,"No implicit workflow attached to a legacy case");
Reject(()=>DiagnosticDossier.Review(VirtualTelemetryLab.Dossier("coolant-flat") with{Workflow=flowPkg}),"Case rejects wrong workflow topic");
var persistArchive=SignalObservationArchive.Attach(flowRepeatAfter,flowRepeatBefore,"A");
var persistArchivedReview=DiagnosticDossier.Review(persistArchive);
Assert(persistArchivedReview.SignalArchive!.Signals.Single(s=>s.Id=="resume.01").Classification=="different-observations","Archive identifies changed known observations");
Assert(persistArchivedReview.SignalArchive.Signals.Single(s=>s.Id=="resume.16").Classification=="same-known","Archive identifies stable observations");
Assert(persistArchivedReview.SignalArchive.Signals.Single(s=>s.Id=="clutch.01").Classification=="not-applicable","Archive respects gearbox context");
Assert(persistArchivedReview.Primary.Evidence.SequenceEqual(DiagnosticDossier.Review(flowRepeatAfter).Primary.Evidence),"Archive does not change current primary evidence");
Assert(persistArchivedReview.Steps.Any(s=>s.Id=="archive/resume.01"),"Archive discrepancy supplies follow-up step");
var persistMissing=SignalObservationArchive.Attach(persistArchive,DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic"),"B");
Assert(DiagnosticDossier.Review(persistMissing).SignalArchive!.Signals.Single(s=>s.Id=="resume.16").Classification=="same-known-incomplete","Missing observation does not become contradiction");
Assert(DiagnosticDossier.Review(persistMissing).SignalArchive!.Signals.Single(s=>s.Id=="resume.01").Classification=="different-observations","Missing does not erase existing discrepancy");
Assert(DiagnosticDossier.Review(DiagnosticDossier.Parse(ReportJson.Serialize(persistMissing))).SignalArchive!.ArchivedCount==2,"Archive round trip");
Reject(()=>SignalObservationArchive.Attach(persistArchive,flowRepeatBefore,"a"),"Duplicate archive label rejected case-insensitively");
Reject(()=>SignalObservationArchive.Attach(persistArchive,flowRepeatBefore,"Aktuell"),"Reserved archive label rejected");
Reject(()=>SignalObservationArchive.Attach(persistArchive,flowRepeatBefore with{Context="unknown"},"C"),"Archive context mismatch rejected");
Reject(()=>SignalObservationArchive.Attach(persistArchive,flowRepeatBefore with{Source="simulation"},"C"),"Archive source mismatch rejected");
Reject(()=>DiagnosticDossier.Review(persistArchive with{SignalArchive=Enumerable.Range(0,33).Select(i=>new ArchivedSignalMatrix("run"+i,persistBase.Source,persistBase.Context,persistBase.Signals!)).ToArray()}),"Archive limit enforced");
var persistDir=Directory.CreateTempSubdirectory("autodiag-case-");
try
{
    var persistFile=Path.Combine(persistDir.FullName,"case.json");
    DiagnosticDossier.SaveNew(persistFile,persistMissing);
    var persistOriginal=File.ReadAllText(persistFile);
    try{DiagnosticDossier.SaveNew(persistFile,persistBase);throw new Exception("Existing case overwritten");}catch(IOException){}
    Assert(File.ReadAllText(persistFile)==persistOriginal&&persistDir.GetFiles().Length==1,"Safe case publication refuses overwrite and removes staging file");
    Assert(DiagnosticDossier.Load(persistFile).SignalArchive!.Count==2,"Published case reloads");
}
finally{persistDir.Delete(true);}

Assert(InvestigationPlan.Review(persistArchive).Pending.Single(x=>x.Step.Id=="archive/resume.01").Links.Any(l=>l.HypothesisId=="repeat-resume.01"&&l.SharedEvidenceIds.Contains("archive/resume.01")),"Archive discrepancy links to its own hypothesis, not a substituted current observation");

// v0.9.19: production receive loop exercised without a native driver.
var adapterCases = VirtualAdapterLab.Suite();
Assert(adapterCases.Count == 16 && adapterCases.All(x => x.MatchesExpectation), "All virtual adapter scenarios match expectations");
foreach (var adapterCase in adapterCases)
{
    Assert(adapterCase.Source == "simulation" && adapterCase.Writes == 1, "No retry or live source: " + adapterCase.Scenario);
    Assert(adapterCase.Evidence is null || !RouteCheck.IsPositive(adapterCase.Evidence), "No virtual route authorizes live use: " + adapterCase.Scenario);
}
Assert(VirtualAdapterLab.Run("write-error").Reads == 0, "Failed write never reads");
Assert(VirtualAdapterLab.Run("pending-limit").Reads == 9, "Pending limit terminates");
Assert(VirtualAdapterLab.Run("late").Evidence is {Outcome:"no-final-response",ResponseHex:null}, "Late response rejected");
Assert(VirtualAdapterLab.Run("event-cap").Timeline is {OmittedEvents:>0,Events.Count:128}, "Timeline cap and omissions");
Assert(VirtualAdapterLab.Run("foreign-positive").Reads == 3, "Wrong envelope and unrelated PID ignored");
Assert(VirtualAdapterLab.Run("positive").Evidence!.SupportedPids.SequenceEqual(new[]{"05","20"}), "Bitmap decoded through shared loop");
var workerStatusFixture = ReportJson.Serialize(new {version=AppVersion.Value,architecture="X86",nativeMessageSize=4152,mode="read-only-development"});
WorkerCompatibility.Validate(workerStatusFixture,"x86");
WorkerCompatibility.Validate(workerStatusFixture.Insert(1,"\"pinnedEcu\":true,\"hardwareProbe\":true,"),"x86",requireEcuBinding:true);
Reject(()=>WorkerCompatibility.Validate(workerStatusFixture.Insert(1,"\"pinnedEcu\":true,\"hardwareProbe\":false,"),"x86",requireEcuBinding:true),
    "Worker without J2534 probe capability rejected even with ECU binding");
Reject(()=>WorkerCompatibility.Validate(workerStatusFixture,"x86",requireEcuBinding:true),"Pre-binding worker rejected for ECU handoff");
Reject(()=>WorkerCompatibility.Validate(workerStatusFixture.Insert(1,"\"pinnedEcu\":false,"),"x86",requireEcuBinding:true),"Disabled ECU binding rejected");
WorkerCompatibility.Validate(workerStatusFixture.Insert(1,"\"elm327\":true,"),"x86",requireElm:true);
Reject(()=>WorkerCompatibility.Validate(workerStatusFixture,"x86",requireElm:true),"Legacy worker cannot handle ELM327");
Assert(NavigationCatalog.Search("ELM327").Single().Index==4 && NavigationCatalog.Search("ATRV").Single().Index==4,"ELM327 and ATRV lead to hardware");
Reject(()=>WorkerCompatibility.Validate(workerStatusFixture,"x64"),"Mismatched worker architecture");
Reject(()=>WorkerCompatibility.Validate(workerStatusFixture.Replace(AppVersion.Value,"0.0.0"),"x86"),"Mismatched worker version");
Reject(()=>WorkerCompatibility.Validate(workerStatusFixture.Replace("4152","4151"),"x86"),"Mismatched worker layout");
Reject(()=>WorkerCompatibility.Validate("{}","x86"),"Missing worker handshake fields");
Reject(()=>WorkerCompatibility.Validate("{\"version\":\"a\",\"version\":\"b\"}","x86"),"Duplicate worker handshake fields");

// v0.9.20: the same open/close nesting as native code, no real device.
var lifecycleCases=VirtualLifecycleLab.Suite();
Assert(lifecycleCases.Count==11&&lifecycleCases.All(x=>x.MatchesExpectation&&x.Source=="simulation"),"Shared driver lifecycle fault injection");
Assert(VirtualLifecycleLab.Run("exchange+disconnect+close").Errors==3,"Original exchange failure and both cleanup failures preserved");
Assert(VirtualLifecycleLab.Run("connect").Stages.SequenceEqual(new[]{"open","voltage","connect","close"}),"Failed connect never disconnects an unacquired channel");
var schedule20=new SamplingSchedule(250);
Assert(!schedule20.TrySample(249)&&schedule20.TrySample(250)&&!schedule20.TrySample(250),"No early or duplicate sample");
Assert(schedule20.TrySample(1100)&&schedule20.SkippedSlots==2&&schedule20.NextDueMs==1250&&!schedule20.TrySample(1100),"Delayed tick records once and counts skipped slots");
foreach(var ms20 in SamplingSchedule.IntervalsMs){var sc20=new SamplingSchedule(ms20);Assert(sc20.TrySample(ms20)&&sc20.TrySample(4L*ms20)&&sc20.SkippedSlots==2,"Bounded schedule "+ms20);}
var journalDir20=Directory.CreateTempSubdirectory("autodiag-journal-");
try{
    var id20=Guid.NewGuid().ToString("N");
    WorkerStageJournal.Append(journalDir20.FullName,id20,WorkerStage.Open,StageState.Enter);
    WorkerStageJournal.Append(journalDir20.FullName,id20,WorkerStage.Open,StageState.Completed);
    var journalLines20=File.ReadAllLines(Path.Combine(journalDir20.FullName,id20+".jsonl"));
    Assert(journalLines20.Length==2&&journalLines20.All(x=>{using var doc20=System.Text.Json.JsonDocument.Parse(x);return doc20.RootElement.EnumerateObject().Select(p=>p.Name).Order().SequenceEqual(new[]{"schema","stage","state","utc"});}),"Stage journal uses allowlisted metadata only");
    try{WorkerStageJournal.Append(journalDir20.FullName,"../invalid",WorkerStage.Open,StageState.Enter);throw new Exception("Invalid journal ID accepted");}catch(ArgumentException){}
    for(int i=0;i<500;i++)WorkerStageJournal.Append(journalDir20.FullName,id20,WorkerStage.Exchange,StageState.Enter);
    Assert(new FileInfo(Path.Combine(journalDir20.FullName,id20+".jsonl")).Length<=32768,"Journal bounded per run");
}finally{journalDir20.Delete(true);}
using(var cancelled20=new CancellationTokenSource()){
    cancelled20.Cancel();
    try{ProbeWorker.RunAsync("this-executable-must-not-start",[],TimeSpan.FromSeconds(1),cancelled20.Token).GetAwaiter().GetResult();throw new Exception("Cancelled worker launched");}catch(OperationCanceledException){Console.WriteLine("PASS: Pre-cancelled worker never starts");}
}

// Actual child-process tests when the .NET suite runs; no shell or adapter.
var testExe20=Environment.ProcessPath??throw new InvalidOperationException("Test process path unavailable");
var statusTest=WorkerCompatibility.InspectAsync(testExe20,"x86",CancellationToken.None,requireEcuBinding:true).GetAwaiter().GetResult();
Assert(statusTest is {Compatible:true,Mode:"J2534",Source:"offline-worker-status",ElapsedMs:>=0,TimeoutSeconds:10},
    $"Fresh status-only test child is compatible without adapter access ({statusTest.State}, {statusTest.ElapsedMs} ms)");
WorkerCompatibility.CheckAsync(testExe20,"x86",requireEcuBinding:true).GetAwaiter().GetResult();
Assert(true,"Successful status-only child passes the compatibility gate");
var elmMismatch=WorkerCompatibility.InspectAsync(testExe20,"x86",CancellationToken.None,requireElm:true).GetAwaiter().GetResult();
Assert(elmMismatch is {Compatible:false,State:"incompatible",Mode:"ELM327"},"ELM handshake rejected by J2534-only fixture");
var originalStatusFailure=Environment.GetEnvironmentVariable(statusFailureVariable);
try
{
    Environment.SetEnvironmentVariable(statusFailureVariable,"1");
    var failedStatus=WorkerCompatibility.InspectAsync(testExe20,"x86",CancellationToken.None,requireEcuBinding:true).GetAwaiter().GetResult();
    Assert(failedStatus is {Compatible:false,State:"exit-error"} && failedStatus.Detail.Contains("17",StringComparison.Ordinal),
        "A failed status process cannot establish compatibility even with a valid payload");
}
finally{Environment.SetEnvironmentVariable(statusFailureVariable,originalStatusFailure);}
var absent=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"),"OBDetektiv.Cli.exe");
try{WorkerCompatibility.CheckAsync(absent,"x86",requireEcuBinding:true).GetAwaiter().GetResult();throw new Exception("Missing worker accepted");}
catch(WorkerStatusException ex){Assert(ex.Result.State=="missing"&&!ex.Result.Compatible,"Missing worker is a startup problem before the adapter stage");}
try{WorkerCompatibility.InspectAsync(absent,"x86",new CancellationToken(true)).GetAwaiter().GetResult();throw new Exception("Ignored cancellation");}
catch(OperationCanceledException){Assert(true,"Pre-cancelled worker status remains cancelled");}
string[] ChildArgs20(string flag)=>Path.GetFileNameWithoutExtension(testExe20).Equals("dotnet",StringComparison.OrdinalIgnoreCase)?[System.Reflection.Assembly.GetExecutingAssembly().Location,flag]:[flag];
var echo20=ProbeWorker.RunAsync(testExe20,ChildArgs20("--worker-fixture-echo"),TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
const string operationLogVariable="OBDETEKTIV_OPERATION_LOG";
var originalLogSetting=Environment.GetEnvironmentVariable(operationLogVariable);
try
{
    Environment.SetEnvironmentVariable(operationLogVariable,"1");
    var logged=ProbeWorker.RunAsync(testExe20,ChildArgs20("--worker-fixture-echo"),TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
    Assert(logged is {ExitCode:0,Output:"fixture-ok"} && Guid.TryParseExact(logged.RunId,"N",out var id) &&
        WorkerJournalReview.Load(Path.Combine(WorkerStageJournal.DirectoryPath,id.ToString("N")+".jsonl"))
            is {ProcessStatus:"Completed",Events.Count:2,Warnings.Count:0},
        "Opt-in logging assigns an independent journal to a process without a ticket");
}
finally{Environment.SetEnvironmentVariable(operationLogVariable,originalLogSetting);}
var journalTicket=new WorkerJournalRequest();
var globalBefore=OperationalLog.Enabled;
try
{
    var child=ProbeWorker.RunAsync(testExe20,ChildArgs20("--worker-fixture-journal"),TimeSpan.FromSeconds(15),
        journalRequest:journalTicket).GetAwaiter().GetResult();
    Assert(child.ExitCode==1 && child.RunId==journalTicket.RunId && OperationalLog.Enabled==globalBefore &&
        ProbeEvidenceReview.Load(null,journalTicket.FilePath).Journal is {Timeline.Finding:"open-failed",Review.ProcessStatus:"Failed"},
        "Single worker journal links a failed synthetic process without changing global logging");
    try
    {
        ProbeWorker.RunAsync(testExe20,ChildArgs20("--worker-fixture-echo"),TimeSpan.FromSeconds(15),
            journalRequest:journalTicket).GetAwaiter().GetResult();
        throw new Exception("Journal reused");
    }
    catch(InvalidOperationException){Assert(WorkerJournalReview.Load(journalTicket.FilePath).Events.Count==4,"Journal request cannot be reused");}
}
finally{File.Delete(journalTicket.FilePath);}
Assert(echo20.ExitCode==0&&echo20.Output=="fixture-ok","Worker captures output and confirms direct exit");
try{ProbeWorker.RunAsync(testExe20,ChildArgs20("--worker-fixture-large"),TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();throw new Exception("Oversize stdout accepted");}catch(InvalidDataException){Console.WriteLine("PASS: Oversize stdout rejected");}
var timeoutTicket=new WorkerJournalRequest();
try
{
    ProbeWorker.RunAsync(testExe20,ChildArgs20("--worker-fixture-hang"),TimeSpan.FromMilliseconds(500),
        journalRequest:timeoutTicket).GetAwaiter().GetResult();
    throw new Exception("Hanging worker accepted");
}
catch(TimeoutException ex)
{
    Assert(ex.Message.EndsWith("Journal-ID: "+timeoutTicket.RunId,StringComparison.Ordinal) &&
        WorkerJournalReview.Load(timeoutTicket.FilePath) is {ProcessStatus:"TimedOut",PartialTail:false,
            Events:[{Stage:"Process",State:"Enter"},{Stage:"Process",State:"TimedOut"}]},
        "Hanging worker terminated and timeout linked to its own complete journal");
}
finally{File.Delete(timeoutTicket.FilePath);}
using(var stop20=new CancellationTokenSource(TimeSpan.FromMilliseconds(500))){try{ProbeWorker.RunAsync(testExe20,ChildArgs20("--worker-fixture-hang"),TimeSpan.FromSeconds(15),stop20.Token).GetAwaiter().GetResult();throw new Exception("Cancelled worker accepted");}catch(OperationCanceledException){Console.WriteLine("PASS: Running worker cancellation");}}

// v0.9.21: offline guidance, safe evidence replacement, recovery and worker-journal analysis.
var empty21=DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic");
var plan21=GuidedSignalPlan.Review(empty21);
Assert(plan21.Next=="on"&&plan21.Steps.Single(s=>s.Step=="clutch").State=="not-applicable","Guided plan skips automatic clutch");
Assert(GuidedSignalPlan.Review(empty21 with{Context="unknown"}).Steps.Single(s=>s.Step=="clutch").State=="context-required","Unknown gearbox never assumes clutch applicability");
var fullCapture21=DigitalSignals.Demo() with{Source="manual-unverified"};
var captured21=DiagnosticDossier.MergeDigital(empty21,fullCapture21);
Assert(GuidedSignalPlan.Review(captured21).Steps.Single(s=>s.Step=="resume").State=="complete","Completeness does not imply a healthy signal");
var partialCapture21=fullCapture21 with{Samples=fullCapture21.Samples.Select(s=>s.Marker=="during"?s with{Engine=null}:s).ToArray()};
Reject(()=>DiagnosticDossier.MergeDigital(captured21,partialCapture21),"Partial replacement cannot erase a known phase");
Assert(GuidedSignalPlan.Review(DiagnosticDossier.MergeDigital(empty21,partialCapture21)).Steps.Single(s=>s.Step=="resume").State=="partial","New partial capture remains partial");
Reject(()=>DigitalSignals.Parse(ReportJson.Serialize(fullCapture21).Replace("\"milliseconds\": 0,","\"milliseconds\": 0, \"milliseconds\": 0,")),"Duplicate digital sample field rejected");
Reject(()=>DigitalSignals.Parse(ReportJson.Serialize(fullCapture21).Replace("\"milliseconds\": 0,","")),"Missing digital time rejected");
var recoveryDir21=Directory.CreateTempSubdirectory("autodiag-recovery-");
try{
    var store21=new DossierRecovery(recoveryDir21.FullName);var pathA21=store21.Save(empty21);var pathB21=store21.Save(captured21);
    Assert(pathA21!=pathB21&&DiagnosticDossier.Load(pathA21).Signals==empty21.Signals&&DiagnosticDossier.Load(pathB21).Signals==captured21.Signals,"Alternating recovery retains previous case");
    Reject(()=>store21.Save(empty21 with{Schema="invalid"}),"Invalid recovery case rejected");
    Assert(DiagnosticDossier.Load(pathA21).Signals==empty21.Signals&&DiagnosticDossier.Load(pathB21).Signals==captured21.Signals,"Invalid commit leaves both checkpoints intact");
    Assert(store21.Save(captured21)==pathA21&&Directory.GetFiles(store21.DirectoryPath).Length==2,"Recovery bounded to two committed files per session");
    Assert(new DossierRecovery(recoveryDir21.FullName).DirectoryPath!=store21.DirectoryPath,"Independent recovery session directory");
    var interrupted = new DossierRecovery(recoveryDir21.FullName);
    // A directory in the first slot makes the final rename fail after writing.
    var blocked = Directory.CreateDirectory(Path.Combine(interrupted.DirectoryPath, "checkpoint-0.autodiag-case.json"));
    try
    {
        interrupted.Save(empty21);
        throw new Exception("Directory overwritten by recovery");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Assert(!Directory.EnumerateFiles(interrupted.DirectoryPath).Any(), "Failed commit removes temporary recovery data");
    }
    blocked.Delete();
    Assert(interrupted.Save(captured21) == blocked.FullName, "Failed commit retains the next recovery slot");
}finally{recoveryDir21.Delete(true);}
var journalDir21=Directory.CreateTempSubdirectory("autodiag-review-");
try{
    var run21=Guid.NewGuid().ToString("N");var journalPath21=Path.Combine(journalDir21.FullName,run21+".jsonl");
    WorkerStageJournal.Append(journalDir21.FullName,run21,WorkerStage.Process,StageState.Enter);
    WorkerStageJournal.Append(journalDir21.FullName,run21,WorkerStage.Open,StageState.Enter);
    WorkerStageJournal.Append(journalDir21.FullName,run21,WorkerStage.Open,StageState.Completed);
    WorkerStageJournal.Append(journalDir21.FullName,run21,WorkerStage.Exchange,StageState.Enter);
    WorkerStageJournal.Append(journalDir21.FullName,run21,WorkerStage.Process,StageState.TimedOut);
    var review21=WorkerJournalReview.Load(journalPath21);
    Assert(review21.Source=="offline-unverified"&&review21.ProcessStatus=="TimedOut"&&review21.UnclosedStages.SequenceEqual(new[]{"Exchange"}),"Journal identifies unmatched phase without ECU diagnosis");
    File.AppendAllText(journalPath21,"{\"schema\":");
    Assert(WorkerJournalReview.Load(journalPath21).PartialTail,"Interrupted tail isolated");
    Reject(()=>WorkerJournalReview.Parse("{\"schema\":\"autodiag.worker-stage.v1\",\"schema\":\"autodiag.worker-stage.v1\",\"stage\":\"Process\",\"state\":\"Enter\",\"utc\":\"2026-01-01T00:00:00Z\"}"),"Duplicate journal field rejected");
    File.WriteAllText(journalPath21,"");Assert(WorkerJournalReview.Load(journalPath21).ProcessStatus=="unknown","Empty journal not successful");
}finally{journalDir21.Delete(true);}
var probeEvidenceDir=Directory.CreateTempSubdirectory("autodiag-offline-probe-");
try
{
    const string fixtureId="6ff7c8294bb74144a094360fe776cf92";
    var before=new DateTimeOffset(2026,1,1,9,30,0,TimeSpan.Zero);
    string responseFile=Path.Combine(probeEvidenceDir.FullName,"probe.json");
    string journalFile=Path.Combine(probeEvidenceDir.FullName,fixtureId+".jsonl");
    string mismatchedFile=Path.Combine(probeEvidenceDir.FullName,"a2f5acbc82144ca58aebe437db7e9835.jsonl");
    string renamedFile=Path.Combine(probeEvidenceDir.FullName,"renamed.jsonl");
    var response=new ProbeResult("hardware-probe","test-only-private-driver-id","fixture-fw","fixture-dll","04.04","synthetic fixture",12.5,"ok")
        {JournalRunId=fixtureId,DriverSha256=new string('A',64)};
    var complete=new[]{("Process","Enter"),("Open","Enter"),("Open","Completed"),("Version","Enter"),("Version","Completed"),
        ("Voltage","Enter"),("Voltage","Completed"),("Close","Enter"),("Close","Completed"),("Process","Completed")};
    void WriteJournal(string destination,IEnumerable<(string stage,string state)> phases)=>File.WriteAllLines(destination,
        phases.Select((phase,index)=>System.Text.Json.JsonSerializer.Serialize(new{schema="autodiag.worker-stage.v1",utc=before.AddMilliseconds(index),phase.stage,phase.state})));
    WriteJournal(journalFile,complete);
    File.Copy(journalFile,mismatchedFile);
    File.Copy(journalFile,renamedFile);
    File.WriteAllText(responseFile,ReportJson.Serialize(response));
    var matched=ProbeEvidenceReview.Load(responseFile,journalFile);
    Assert(matched.Journal?.Timeline is {Finding:"returned",Phases.Length:4} timing &&
        timing.Phases.All(x=>x.ElapsedMs==1m) && ProbeEvidenceReview.Summary(matched).Contains("UTC-Abstände"),
        "Ordered fixture phases show only observed UTC deltas");
    Assert(matched.Source=="offline-unverified"&&matched.Result is {Assessment.State:"within-development-limits",SupplyVoltage:12.5}&&
        matched.Journal is {Association:"matching-recorded-id",State:"probe-phases-returned"},"Saved probe and its named journal are reviewed only as offline evidence");
    Assert(matched.Journal?.Review.Events[0].Utc==before&&ProbeEvidenceReview.Summary(matched).Contains("Originalzeit 2026-01-01T09:30:00"),
        "Journal events retain their original UTC date and offsets");
    Assert(matched.Result?.DriverSha256==response.DriverSha256&&ProbeEvidenceReview.Summary(matched).Contains(response.DriverSha256!),
        "Saved probe projects the DLL fingerprint read from the bound result");
    Assert(!ReportJson.Serialize(matched).Contains(response.DriverId)&&!ReportJson.Serialize(matched).Contains(fixtureId),
        "Offline report omits the private registry driver ID and run ID");
    var mismatch=ProbeEvidenceReview.Load(responseFile,mismatchedFile);
    Assert(mismatch.Journal?.Association=="id-mismatch"&&mismatch.NextCheck.Contains("getrennt"),"A different run ID is not associated with the saved answer");
    Assert(ProbeEvidenceReview.Load(responseFile,renamedFile).Journal?.Association=="unlinked"&&
        ProbeEvidenceReview.Load(responseFile,null).Journal is null,"A renamed or absent journal does not imply a verified link");
    Assert(ProbeEvidenceReview.Load(null,journalFile) is {Result:null,Journal.Association:"journal-only"},"A journal alone does not provide API or voltage");
    File.WriteAllText(responseFile,ReportJson.Serialize(response with{JournalRunId=null,DriverSha256=null,SupplyVoltage=null,VoltageStatus="unsupported"}));
    var noVoltage=ProbeEvidenceReview.Load(responseFile,journalFile);
    Assert(noVoltage.Journal?.Association=="unlinked"&&noVoltage.Result is {SupplyVoltage:null,DriverSha256:null,Assessment.State:"voltage-unavailable"},
        "Legacy probe without a run ID loads and a completed Voltage phase does not invent a value");
    string tampered=ReportJson.Serialize(response).Replace("\"supplyVoltage\": 12.5","\"supplyVoltage\": 8");
    File.WriteAllText(responseFile,tampered);
    Assert(ProbeEvidenceReview.Load(responseFile,journalFile).Result?.Assessment.State=="voltage-out-of-range",
        "Imported assessment is recomputed rather than trusted");
    WriteJournal(journalFile,[..complete.Take(8),("Close","Failed"),("Process","Failed")]);
    var closeFailed=ProbeEvidenceReview.Load(responseFile,journalFile);
    Assert(closeFailed.Journal?.State=="close-failed"&&closeFailed.NextCheck.Contains("Schließen"),"Explicit close failure has its own follow-up");
    WriteJournal(journalFile,[..complete.Take(8),("Process","TimedOut")]);
    File.AppendAllText(journalFile,"{\"stage\":");
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal is {State:"incomplete-probe",Review.PartialTail:true,Review.UnclosedStages:["Close"]},
        "Interrupted Close is distinguished from a reported error or a recorded return");
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.Timeline is {Finding:"worker-timeout",Phases:[..,{Stage:"Close",ElapsedMs:null}]},
        "Worker timeout never supplies a native completion timestamp");
    WriteJournal(journalFile,[..complete.Take(2),("Open","Failed"),("Process","Failed")]);
    var failedOpen=ProbeEvidenceReview.Load(null,journalFile);
    Assert(failedOpen.Journal?.Timeline is {Finding:"open-failed",Phases:[{Stage:"Open",State:"Failed",ElapsedMs:1m}]} &&
        failedOpen.Result==null && !failedOpen.NextCheck.Contains("0x"),"Failed Open is not a specific J2534 error code");
    WriteJournal(journalFile,[..complete.Take(2),("Process","Cancelled")]);
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.Timeline is {Finding:"worker-cancelled",Phases:[{ElapsedMs:null}]},
        "Cancelled Open is distinct from a timeout");
    WriteJournal(journalFile,complete.Take(2));
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.Timeline?.Finding=="missing-return","Truncated journal cannot identify timeout");
    WriteJournal(journalFile,[..complete.Take(4),("Version","Failed"),("Close","Enter"),("Close","Completed"),("Process","Failed")]);
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.Timeline is {Finding:"phase-failed",Phases:[_,{State:"Failed"},{Stage:"Close"}]},
        "Cleanup after version failure preserves the first failed phase");
    WriteJournal(journalFile,[..complete.Take(2),..complete.Skip(1)]);
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.Timeline is {Finding:"ambiguous",Phases.Length:0},
        "Duplicated phase start suppresses derived intervals");
    WriteJournal(journalFile,complete);
    var lines=File.ReadAllLines(journalFile);
    lines[2]=lines[2].Replace("09:30:00.002","09:30:00.000");
    File.WriteAllLines(journalFile,lines);
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.Timeline is {Finding:"ambiguous",Phases.Length:0},
        "Backwards UTC suppresses all phase durations");
    WriteJournal(journalFile,[("Process","Enter"),("Process","Completed")]);
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.State=="no-probe-phases","A status-only process is not an adapter probe");
    WriteJournal(journalFile,[..complete.Take(3),("Connect","Enter"),("Connect","Completed"),("Process","Completed")]);
    Assert(ProbeEvidenceReview.Load(null,journalFile).Journal?.State=="different-operation","An ECU-channel journal is recognized as a different operation");
    File.WriteAllText(responseFile,ReportJson.Serialize(response with{Source="simulation"}));
    Reject(()=>ProbeEvidenceReview.Load(responseFile,null),"A simulation cannot masquerade as an imported adapter answer");
    File.WriteAllText(responseFile,ReportJson.Serialize(response with{DriverSha256="not a hash"}));
    Reject(()=>ProbeEvidenceReview.Load(responseFile,null),"Invalid DLL fingerprint in saved response rejected");
    File.WriteAllText(responseFile,ReportJson.Serialize(response).Replace("\"firmware\":","\"firmware\": \"fixture\", \"firmware\":"));
    Reject(()=>ProbeEvidenceReview.Load(responseFile,null),"Duplicate saved probe keys rejected");
    File.WriteAllText(responseFile,new string('X',ProbeEvidenceReview.MaxResultBytes+1));
    Reject(()=>ProbeEvidenceReview.Load(responseFile,null),"Oversized adapter response rejected before JSON parsing");
}
finally{probeEvidenceDir.Delete(true);}

// v0.9.22 — reference scans are offline observations, never vehicle permissions.
var ref22=ReferenceScans.Demo(false);var cand22=ReferenceScans.Demo(true);
var cmp22=ReferenceScans.Compare(ref22,cand22);
Assert(cmp22.Source=="simulation"&&cmp22.Modules.Count==10,"Reference comparison stays simulation and covers catalog");
Assert(cmp22.Modules.Single(x=>x.Address=="16").ReachabilityState=="candidate-no-response","Reference reply vs candidate silence remains distinct");
Assert(cmp22.Modules.Single(x=>x.Address=="03").ReachabilityState=="candidate-negative","Reference reply vs candidate negative distinct");
Assert(cmp22.Modules.Single(x=>x.Address=="19").ReachabilityState=="incomplete","Omitted module not claimed absent");
Assert(cmp22.Modules.Single(x=>x.Address=="01").Fields.Single(x=>x.Field=="installation").State=="incomplete","Unknown installation not a mismatch");
Assert(cmp22.Modules.Single(x=>x.Address=="01").Fields.Single(x=>x.Field=="partNumber").State=="match","Nominal part number comparison");
Assert(ReferenceScans.Compare(ref22 with{Source="manual-unverified"},cand22 with{Source="manual-unverified"}).Source=="offline-unverified","Manual reference never becomes live");
Reject(()=>ReferenceScans.Compare(ref22,cand22 with{Source="manual-unverified"}),"Mixed reference sources rejected");
Reject(()=>ReferenceScans.Compare(ref22,cand22 with{VehicleAlias="other"}),"Different nominal vehicle rejected");
Reject(()=>ReferenceScans.Compare(ref22,cand22 with{Tool="carport"}),"Same tool not independent reference");
Reject(()=>ReferenceScans.Compare(ref22,cand22 with{CapturedAt=ref22.CapturedAt}),"Identical nominal acquisition timestamps rejected");
Reject(()=>ReferenceScans.Validate(cand22 with{Modules=[cand22.Modules[0],cand22.Modules[0]]}),"Duplicate reference module rejected");
Reject(()=>ReferenceScans.Validate(cand22 with{Modules=[new("7E0","responded","unknown")]}),"CAN ID not allowed as logical address");
Reject(()=>ReferenceScans.Validate(cand22 with{Modules=[new("16","no-response","unknown","part")]}),"Identity on missing response rejected");
Reject(()=>ReferenceScans.Parse(ReportJson.Serialize(ref22).Replace("\"tool\": \"carport\"","\"tool\": \"carport\", \"tool\": \"autodiag\"")),"Duplicate reference field rejected");
Reject(()=>ReferenceScans.Parse(ReportJson.Serialize(ref22).Replace("+00:00","")),"Reference timestamp requires offset");
Reject(()=>ReferenceScans.Parse(ReportJson.Serialize(ref22).Replace("\"source\": \"simulation\"","\"source\": \"simulation\", \"canRoute\": \"7E0\"")),"Unknown route field rejected");
Reject(()=>ModuleInventory.Parse(ReportJson.Serialize(inv).Replace("\"source\": \"simulation\"","\"source\": \"simulation\", \"source\": \"manual-unverified\"")),"Duplicate inventory field rejected");
Reject(()=>ModuleInventory.Parse(ReportJson.Serialize(inv).Replace("+00:00","")),"Inventory requires offset");

// v0.9.23 — standard OBD evidence and symptom-specific documentation plans, offline only.
var obd23=StandardObdReview.Analyze("4101810FC848","43010571","47010571","4A00");
Assert(obd23.Source=="offline-unverified"&&obd23.Readiness is {IgnitionType:"compression",MilRequested:true,ReportedDtcCount:1},"Readiness header diesel/MIL/count");
Assert(obd23.Readiness!.Monitors.Single(x=>x.Id=="boost").State=="incomplete"&&obd23.Readiness.Monitors.Single(x=>x.Id=="pm").State=="incomplete"&&obd23.Readiness.Monitors.Single(x=>x.Id=="egr-vvt").State=="complete","Diesel monitor layout");
Assert(obd23.Membership.Single() is {Code:"P0571",Confirmed:true,Pending:true,Permanent:false},"Separate DTC groups, explicit empty permanent list");
Assert(StandardObdReview.Analyze(null,"43010571",null,"7F0A31").Membership.Single() is {Confirmed:true,Pending:null,Permanent:null},"Missing and rejected group memberships unknown");
Assert(StandardObdReview.Analyze(null,"4300","47010571",null).Membership.Single() is {Confirmed:false,Pending:true,Permanent:null},"Positive empty vs missing groups");
Assert(StandardObdReview.DecodeGroup("07","7F0778").State=="pending-response","NRC pending not a pending DTC list");
Assert(StandardObdReview.DecodeGroup("07","4300").State=="invalid-response","Wrong service rejected");
Assert(StandardObdReview.DecodeGroup("0A","4A010000").State=="invalid-response","Zero DTC rejected");
Assert(StandardObdReview.DecodeGroup("03","43020571").State=="invalid-response","Truncated DTC rejected");
Assert(StandardObdReview.DecodeGroup("03","430205710571").State=="invalid-response","Duplicate DTC rejected");
Assert(StandardObdReview.DecodeGroup("03","43zz").State=="invalid-response","Invalid hex handled");
Assert(StandardObdReview.Analyze("7F0131",null,null,null).ReadinessState=="negative-response","Negative readiness distinct");
Assert(StandardObdReview.Analyze("7F0178",null,null,null).ReadinessState=="pending-response","Pending readiness distinct");
Reject(()=>StandardObdReview.DecodeReadiness("4101000F00"),"Truncated readiness rejected");
Assert(StandardObdReview.DecodeReadiness("410100010100").Monitors.Single(x=>x.Id=="catalyst").State=="complete","Spark monitor layout");
Assert(StandardObdReview.DecodeReadiness("410100000001").Monitors.Single(x=>x.Id=="catalyst").State=="inconsistent-bits","Unsupported plus incomplete flag surfaced");
Assert(StandardObdReview.DecodeReadiness("410100080400").Notes.Any(n=>n.Contains("Reservierte")),"Reserved diesel bit kept opaque");
Assert(StandardObdReview.Analyze("4101810FC848","4300",null,null).Notes.Any(n=>n.Contains("weichen ab")),"DTC count discrepancy warned");
var plan23=ReferenceScanPlan.Build(ref22,"cruise");
Assert(plan23.Source=="simulation"&&plan23.Items.Take(4).Select(x=>x.Address).SequenceEqual(new[]{"19","16","01","03"}),"Cruise documentation focus");
Assert(plan23.Items.Count==10&&plan23.Items.Single(x=>x.Address=="44").State=="unknown","Missing candidates not absent");
Assert(ReferenceScanPlan.Build(cand22,"cruise").Items.Single(x=>x.Address=="16").State=="reference-no-response","No response distinguished");
Assert(ReferenceScanPlan.Build(cand22,"cruise").Items.Single(x=>x.Address=="03").State=="reference-negative","Negative response distinguished");
Assert(ReferenceScanPlan.Build(ref22 with{Modules=[new("16","responded","reported-absent")]},"cruise").Items.Single(x=>x.Address=="16").State=="contradiction","Contradictory gateway evidence retained");
Reject(()=>ReferenceScanPlan.Build(ref22,"other"),"Unknown focus rejected");

Assert(obd23.Checks.Single() is {Code:"P0571",Evidence:"confirmed-reported"},"Confirmed code retains provenance in check");
Assert(StandardObdReview.Analyze(null,"4300","47010562",null).Checks.Single() is {Evidence:"pending-reported",Area:"Bordnetz"},"Pending code adds qualified domain check");
Assert(StandardObdReview.Analyze(null,"4300","4700","4A010571").Checks.Single().NextCheck.Contains("historische"),"Permanent-only check acknowledges historical possibility");
Assert(StandardObdReview.Analyze(null,null,null,null).Checks.Count==0,"Missing groups do not create checks");

// v0.9.24 — acquisition plan and exact offline ECU profiles.
var acquire24=MeasurementAcquisitionPlan.Review(DiagnosticDossier.Demo());
Assert(acquire24.Source=="simulation"&&acquire24.Items.Count==18,"Acquisition plan preserves synthetic origin and all logical signal channels");
Assert(acquire24.Items.Single(x=>x.Id=="resume.01") is {State:"verify-observation",Known:3,LastKnownAt:null},"Unchanged signal is observed but needs verification; absolute time unknown");
Assert(acquire24.Items.Single(x=>x.Id=="resume.16") is {State:"observed",Known:3},"Observed signal is not a missing value");
Assert(acquire24.Items.Single(x=>x.Id=="set.01") is {State:"missing",Known:0},"Missing signal explicitly classified");
Assert(acquire24.Items.Single(x=>x.Id=="clutch.01").State=="context-required","Unknown gearbox requires context");
Assert(acquire24.Items.Single(x=>x.Id=="gra-inhibit").State=="definition-required","Inhibit definition remains unavailable");
Assert(MeasurementAcquisitionPlan.Review(DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic")).Items.Single(x=>x.Id=="clutch.01").State=="not-applicable","Automatic gearbox not given a clutch test");
var partial24=MeasurementAcquisitionPlan.Review(DiagnosticDossier.NewCruise("step;channel;before;during;after\nresume;01;0;;0","manual"));
Assert(partial24.Items.Single(x=>x.Id=="resume.01") is {State:"partial",Known:2},"Partial phases stay partial");
var recording24=Telemetry.MakeDemo(3);
var numeric24=MeasurementAcquisitionPlan.Review(DiagnosticDossier.NewTelemetry("coolant",recording24,"cold-start"));
Assert(numeric24.Items.Count==5&&numeric24.Items.All(x=>x.Module=="standard-obd"&&x.Known==3&&x.LastKnownAt==recording24.Frames[^1].CapturedAt),"Numeric profile preserves sample coverage and timestamp, without guessing physical ECU");
var incomplete24=recording24 with{Source="obd-mode01-experimental",Frames=recording24.Frames.Select((f,i)=>f with{Values=f.Values.Select(v=>v.Id=="coolant"?v with{Value=null,Quality="unsupported"}:v.Id=="rpm"&&i==2?v with{Value=null,Quality="no-response"}:v with{Quality="ok"}).ToArray()}).ToArray()};
var coverage24=MeasurementAcquisitionPlan.Review(DiagnosticDossier.NewTelemetry("coolant",incomplete24,"unknown"));
Assert(coverage24.Items.Single(x=>x.Id=="coolant") is {State:"reported-unsupported",Known:0,ReportedUnsupported:3,LastKnownAt:null},"Explicit unsupported is not a timeout or zero value");
Assert(coverage24.Items.Single(x=>x.Id=="rpm") is {State:"partial",Known:2,ReportedUnsupported:0} rpm24&&rpm24.LastKnownAt==recording24.Frames[1].CapturedAt,"Last known frame is not fabricated from last missing frame");
Assert(coverage24.RecordingStart==recording24.Frames[0].CapturedAt&&coverage24.RecordingEnd==recording24.Frames[^1].CapturedAt,"Recording window retained");
var one24=MeasurementAcquisitionPlan.Review(DiagnosticDossier.NewTelemetry("battery",Telemetry.MakeDemo(1),"unknown"));
Assert(one24.Items.Any(x=>x.Id=="time-series"&&x.State=="context-required"),"Single frame not a time series");
Assert(MeasurementAcquisitionPlan.CaseHtml(DiagnosticDossier.Demo()).Contains("Messwertplan"),"HTML includes acquisition plan");
var profiles24=MeasurementDefinitions.Profiles(defs);
Assert(profiles24.Profiles.Single() is {Source:"simulation",SignalIds.Count:2},"Definitions grouped by complete fingerprint");
Assert(MeasurementDefinitions.Profiles(defs,fp with{SoftwareVersion="0002"}).Profiles.Count==0,"No version fallback");
Assert(MeasurementDefinitions.Profiles(defs,fp with{PartNumber="demo-a"}).Profiles.Count==0,"No case-insensitive fuzzy match");
Assert(MeasurementDefinitions.Profiles(defs,fp with{Module="01"}).Profiles.Count==0,"No logical module fallback");
Assert(MeasurementDefinitions.Profiles(defs with{Signals=[manualDef]}).Profiles.Single().Source=="manual-unverified","Local profile is not live verified");
var defJson24=ReportJson.Serialize(defs);
Assert(MeasurementDefinitions.Parse(defJson24).Signals.Count==2,"Strict definition roundtrip");
Reject(()=>MeasurementDefinitions.Parse(defJson24.Replace("\"signed\": false,","")),"Missing signed field rejected");
Reject(()=>MeasurementDefinitions.Parse(defJson24.Replace("\"signed\": false,","\"signed\": false, \"signed\": true,")),"Duplicate signed field rejected");
Reject(()=>MeasurementDefinitions.Parse(defJson24.Replace("\"signed\": false,","\"signed\": false, \"canRoute\": \"7E0\",")),"Unknown definition field rejected");

// v0.9.25: bounded dispatch planning, trigger windows, and electrical evidence guidance.
var planner25=new RecorderPlanner([new("rpm",250,0),new("voltage",1000,1)],1);
Assert(planner25.Tick(0).Selected.SequenceEqual(new[]{"rpm"}),"Recorder initial priority breaks due-time tie");
Assert(planner25.Tick(250).Selected.SequenceEqual(new[]{"voltage"}),"Recorder older deferred slot gets service");
var delayed25=planner25.Tick(1250);
Assert(delayed25.Selected.Count==1&&delayed25.SkippedSlots==4,"Recorder delayed tick skips old slots rather than bursts");
Reject(()=>planner25.Tick(1250),"Recorder duplicate timestamp rejected");
Reject(()=>new RecorderPlanner([new("rpm",250,0),new("rpm",500,1)],1),"Recorder duplicate metric rejected");
Reject(()=>new RecorderPlanner([new("rpm",100,0)],1),"Recorder invalid interval rejected");
Assert(RecorderPlanner.Demo("battery").Ticks.All(t=>t.Selected.Count<=2&&t.Selected.Distinct().Count()==t.Selected.Count),"Recorder virtual budget and unique selection");
var start25=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
TelemetryRecording Voltage25(double?[] values,int[]? times=null){
    var f=values.Select((v,i)=>new TelemetryFrame(start25.AddSeconds(times?[i]??i),ObdMode01.Pids.Select(p=>new Measurement(p.Key,p.Label,p.Unit,p.Key=="voltage"?v:null,p.Key=="voltage"&&v.HasValue?"external-unverified":"external-missing")).ToArray())).ToArray();
    return new("autodiag.telemetry.v1",ExternalMeasurements.Source,Demo.Vehicle,f);
}
var trigger25=new TriggerSettings("voltage","below",12.5,0.2,2,2,2);
var trace25=Voltage25([14,14,12,12.4,12.6,12.3,13,12,13,14]);
var crossings25=TriggerCapture.Review(trace25,trigger25);
Assert(crossings25.TriggerCount==2&&crossings25.Windows.Select(x=>x.TriggerFrame).SequenceEqual(new[]{2,7}),"Trigger hysteresis prevents repeated crossings");
Assert(crossings25.Windows[0] is {FirstFrame:0,LastFrame:4,FullBefore:true,FullAfter:true},"Trigger full pre/post observation");
Assert(TriggerCapture.Review(Voltage25([14,12]),trigger25).Windows.Single() is {FullBefore:false,FullAfter:false},"Trigger truncated window remains explicit");
Assert(TriggerCapture.Review(Voltage25([12,12,14]),trigger25).TriggerCount==0,"Initial below-threshold sample is not crossing");
Assert(TriggerCapture.Review(Voltage25([14,null,12]),trigger25).TriggerCount==0,"Trigger not inferred across missing value");
Assert(TriggerCapture.Review(Voltage25([14,12],[0,10]),trigger25).TriggerCount==0,"Trigger not inferred across large time gap");
Assert(TriggerCapture.Review(Voltage25([14,14,12,12],[0,1,1,2]),trigger25).TriggerCount==0,"Trigger rejects duplicate-time ambiguity");
Assert(TriggerCapture.Review(Voltage25([12,13]),trigger25 with{Direction="above"}).TriggerCount==1,"Rising trigger supported");
Assert(TriggerCapture.Review(Voltage25(Enumerable.Range(0,250).Select(i=>(double?)(i%2==0?14:12)).ToArray()),trigger25) is {TriggerCount:125,OmittedWindows:25},"Trigger result bounded without hiding count");
Reject(()=>TriggerCapture.Review(trace25,trigger25 with{Threshold=double.NaN}),"Trigger nonfinite threshold rejected");
Reject(()=>TriggerCapture.Review(trace25,trigger25 with{MaximumGapSeconds=0}),"Trigger invalid gap rejected");
var electrical25=ElectricalReview.Review(DiagnosticDossier.Demo());
Assert(electrical25.Checks.Any(x=>x.Module=="16")&&electrical25.Checks.Any(x=>x.Module=="01")&&electrical25.Source=="simulation","Electrical plan retains case source and module context");
Assert(ElectricalReview.Review(VirtualTelemetryLab.Dossier("voltage-dips")).Checks.Any(x=>x.Id=="voltage"&&x.Action.Contains("Klemmenspannung")),"Electrical plan distinguishes ECU and terminal voltage");
Assert(System.Net.WebUtility.HtmlDecode(MeasurementAcquisitionPlan.CaseHtml(DiagnosticDossier.Demo())).Contains("Elektrische Prüfhilfe"),"Case report includes electrical guidance");

// v0.9.26: unified diagnostic session and chronological module observations.
var case26=DiagnosticDossier.Demo();
var session26=DiagnosticSession.Review(case26);
var review26=DiagnosticDossier.Review(case26);
Assert(session26.Source=="simulation"&&session26.EvidenceRevision==review26.EvidenceRevision&&session26.NextJournalStep?.Id==review26.NextUnreviewed?.Id,"Session uses established revision and next journal step");
Assert(session26.Phases.Single(p=>p.Id=="repair-verification").State=="not-established","Session never asserts repair");
Assert(session26.Quality.RecordingStart is null&&session26.Quality.TemporalRelation=="unknown","Manual signal capture has no invented time");
Assert(session26.Quality.DefinitionRequired>0&&session26.Quality.MissingOrPartial>0,"Session exposes missing OEM definition and incomplete evidence");
var first26=review26.NextUnreviewed!;
var blocked26=DiagnosticDossier.Annotate(case26,review26.EvidenceRevision,first26.Id,"blocked","Synthetic test note");
var blockedSession26=DiagnosticSession.Review(blocked26);
Assert(blockedSession26.BlockedSteps==1&&blockedSession26.ReviewedSteps==0&&blockedSession26.OpenSteps==session26.OpenSteps-1,"Blocked task is not counted as reviewed");
Assert(blockedSession26.NextJournalStep?.Id!=first26.Id&&blockedSession26.EvidenceRevision==session26.EvidenceRevision,"Journal annotation keeps evidence revision and advances open selection");
var telemetryCase26=VirtualTelemetryLab.Dossier("voltage-dips");
var telemetrySession26=DiagnosticSession.Review(telemetryCase26);
Assert(telemetrySession26.Quality.RecordingStart==telemetryCase26.Telemetry!.Frames[0].CapturedAt&&telemetrySession26.Quality.FaultTime is null,"Session preserves actual recording bounds and missing fault time");
var acquisition26=MeasurementAcquisitionPlan.Review(case26);
Reject(()=>DiagnosticSession.FromCase(review26,acquisition26 with{EvidenceRevision=new string('0',64)}),"Session rejects mixed revisions");
Reject(()=>DiagnosticSession.FromCase(review26,acquisition26 with{Source="manual-unverified"}),"Session rejects mixed source");
Assert(MeasurementAcquisitionPlan.CaseHtml(case26).Contains("repair-verification"),"Case HTML includes session limits");
var scan26=ReferenceScans.Demo(false);
var changed26=scan26 with{CapturedAt=scan26.CapturedAt.AddMinutes(1),ToolVersion="DEMO2",Modules=scan26.Modules.Select(m=>m.Address=="01"?m with{SoftwareVersion="0009"}:m).ToArray()};
var history26=ModuleHistory.Review([scan26,changed26]);
Assert(history26.Source=="simulation"&&history26.CaptureCount==2,"Module history preserves source and capture count");
Assert(history26.Modules.Single(m=>m.Address=="01").Changes.Single() is {Field:"softwareVersion",OldValue:"0001",NewValue:"0009",ToolVersionChanged:true},"Module history detects identity difference and tool-version confounder");
var missing26=changed26 with{CapturedAt=scan26.CapturedAt.AddSeconds(30),Modules=[]};
var gapHistory26=ModuleHistory.Review([scan26,missing26,changed26]);
Assert(gapHistory26.Modules.Single(m=>m.Address=="01") is {UntestedCaptures:1,Changes.Count:0},"History does not bridge an untested capture");
var noResponse26=changed26 with{Modules=[new("01","no-response","unknown")]};
var noResponseRow26=ModuleHistory.Review([scan26,noResponse26]).Modules.Single(m=>m.Address=="01");
Assert(noResponseRow26.Changes.Single().Field=="reachability","Timeout does not erase identity or imply replacement");
var contradiction26=changed26 with{Modules=[new("01","responded","reported-absent")]};
Assert(ModuleHistory.Review([scan26,contradiction26]).Modules.Single(m=>m.Address=="01").ContradictoryCaptures==1,"History marks contradictory installation and response");
Reject(()=>ModuleHistory.Review([changed26,scan26]),"History rejects reversed timestamps");
Reject(()=>ModuleHistory.Review([scan26,scan26]),"History rejects duplicate timestamps");
Reject(()=>ModuleHistory.Review([scan26,ReferenceScans.Demo(true)]),"History rejects different tools");
Reject(()=>ModuleHistory.Review([scan26,changed26 with{VehicleAlias="anderer-q5"}]),"History rejects different local vehicle alias");
Reject(()=>ModuleHistory.Review([scan26,changed26 with{Source="manual-unverified"}]),"History rejects mixed sources");
Reject(()=>ModuleHistory.Review([scan26]),"History rejects one capture");
// A nested recording must have the same explicit null semantics as a standalone import.
var externalCase26=DiagnosticDossier.NewTelemetry("battery",Voltage25([14,null,12]),"unknown");
var caseNode26=System.Text.Json.Nodes.JsonNode.Parse(ReportJson.Serialize(externalCase26))!;
var valuesNode26=caseNode26["telemetry"]!["frames"]![1]!["values"]!.AsArray();
Assert(DiagnosticDossier.Parse(caseNode26.ToJsonString()).Telemetry!.Frames[1].Values.All(v=>v.Value is null),"Explicit null values survive nested recording import");
valuesNode26[0]!.AsObject().Remove("value");
Reject(()=>DiagnosticDossier.Parse(caseNode26.ToJsonString()),"Nested recording rejects absent value instead of silently treating as null");
Console.WriteLine("All v0.9.26 checks passed.");

// Manual GRA phase provenance, support and backward compatibility.
var enteredAt=new DateTimeOffset(2026,1,1,10,0,0,TimeSpan.Zero);
var enteredCapture=DigitalSignals.BeginManualEntry("resume") with{Samples=[
    new(0,false,null,"before",enteredAt,EngineReportedUnsupported:true),
    new(500,true,null,"during",enteredAt.AddSeconds(1),EngineReportedUnsupported:true),
    new(1000,false,null,"after",enteredAt.AddSeconds(2),EngineReportedUnsupported:true),
    new(1100,false,null,EnteredAt:enteredAt.AddSeconds(3))
]};
var digitalJson=ReportJson.Serialize(enteredCapture);
var importedDigital=DigitalSignals.Parse(digitalJson);
Assert(importedDigital.Source=="offline-unverified"&&importedDigital.Samples.SequenceEqual(enteredCapture.Samples),"Digital v2 import preserves UTC entry times and flags with offline provenance");
var entryReview=DigitalSignals.Review(enteredCapture);
Assert(entryReview.PhaseSamples.Count==3&&entryReview.Tracks.Single(x=>x.Channel=="01") is {Available:0,Missing:1,ReportedUnsupported:3},"Digital v2 distinguishes unknown, unsupported and phase entries");
Assert(DigitalSignals.Review(DigitalSignals.Demo()).PhaseSamples.All(s=>s.EnteredAt is null)&&!ReportJson.Serialize(fullCapture21).Contains("enteredAt"),"Legacy digital document keeps untimed v1 shape");
Reject(()=>DigitalSignals.Parse(digitalJson.Replace("2026-01-01T10:00:00+00:00","2026-01-01T10:00:00")),"Digital entry JSON requires explicit UTC");
Reject(()=>DigitalSignals.Parse(digitalJson.Replace("autodiag.digital.v2","autodiag.digital.v1")),"Legacy schema cannot claim v2 phase metadata");
Reject(()=>DigitalSignals.Validate(enteredCapture with{Samples=[enteredCapture.Samples[0] with{Engine=false}]}),"Reported unsupported cannot also have a signal value");
Reject(()=>DigitalSignals.Validate(enteredCapture with{Step="brake-pedal",Samples=[enteredCapture.Samples[0] with{Column=null,ColumnReportedUnsupported=true}]}),"Non-applicable column cannot be reported unsupported");
Reject(()=>DigitalSignals.Validate(enteredCapture with{Samples=[enteredCapture.Samples[0] with{EnteredAt=null}]}),"New entries require a recorded entry time");
Assert(DigitalSignals.Review(enteredCapture with{Samples=[enteredCapture.Samples[0],enteredCapture.Samples[1] with{EnteredAt=enteredAt.AddMinutes(-1)}]}).PhaseSamples.Count==2,"Clock adjustment does not replace monotonic phase order");
var documented=DiagnosticDossier.MergeDigital(empty21,importedDigital);
var reopened=DiagnosticDossier.Parse(ReportJson.Serialize(documented));
Assert(reopened.DigitalCaptures?.Single().Samples.SequenceEqual(enteredCapture.Samples)==true&&SignalMatrix.Analyze(reopened.Signals!).Evidence.Single(e=>e.Step=="resume"&&e.Channel=="01").Before is null,"Nested v2 retains flags and times without manufacturing normalized values");
var guidedEntry=GuidedSignalPlan.Review(reopened);
Assert(guidedEntry.Steps.Single(s=>s.Step=="resume") is {State:"reported-unsupported",Known:3,ReportedUnsupported:3}&&guidedEntry.Next!="resume","Guidance leaves the reported unsupported step out of default collection");
var acquisitionEntry=MeasurementAcquisitionPlan.Review(reopened);
Assert(acquisitionEntry.Items.Single(x=>x.Id=="resume.01") is {State:"reported-unsupported",Known:0,ReportedUnsupported:3,LastKnownAt:null,Source:"offline-unverified"} itemEntry&&itemEntry.LastPhaseEnteredAt==enteredAt.AddSeconds(2),"Acquisition plan preserves source and entry time without asserting an ECU timestamp");
Assert(DiagnosticSession.Review(reopened).Quality is {ReportedUnsupported:1,RecordingStart:null,TemporalRelation:"unknown"},"Session counts reported unsupported separately without inventing capture time");
Assert(System.Net.WebUtility.HtmlDecode(MeasurementAcquisitionPlan.CaseHtml(reopened)).Contains("STG 01 nicht unterstützt (gemeldet)"),"Case HTML preserves phase provenance and support status");
var missingEntry=enteredCapture with{Samples=enteredCapture.Samples.Select(s=>s with{EngineReportedUnsupported=false}).ToArray()};
Reject(()=>DiagnosticDossier.MergeDigital(reopened,missingEntry),"Incomplete replacement cannot erase reported unsupported evidence");
var nowObserved=enteredCapture with{Samples=enteredCapture.Samples.Take(3).Select(s=>s with{Engine=s.Column,EngineReportedUnsupported=false}).ToArray()};
Assert(GuidedSignalPlan.Review(DiagnosticDossier.MergeDigital(reopened,nowObserved)).Steps.Single(x=>x.Step=="resume").State=="complete","New complete observations can replace reported unsupported as one capture");
Console.WriteLine("Manual GRA phase provenance checks passed.");

// Match dossiers by an explicitly selected SQLite profile ID, including profiles with the same label.
var profilesDir=Directory.CreateTempSubdirectory("autodiag-dossier-profiles-");
try
{
    var profileStore=new HistoryStore(Path.Combine(profilesDir.FullName,"history.db"));
    var firstProfile=profileStore.AddVehicle("Q5","Audi Q5 8R","unknown",2010,"unknown");
    var secondProfile=profileStore.AddVehicle("Q5","Audi Q5 8R","unknown",2010,"unknown");
    var unbound=SignalObservationArchive.Attach(captured21,empty21,"Earlier normalized observations");
    var reviewUnbound=DiagnosticDossier.Review(unbound);
    var oldNote=DiagnosticDossier.Annotate(unbound,reviewUnbound.EvidenceRevision,reviewUnbound.NextUnreviewed!.Id,"blocked","Synthetic note");
    var firstBound=profileStore.BindDossierVehicle(oldNote,firstProfile.Id);
    var secondBound=profileStore.BindDossierVehicle(oldNote,secondProfile.Id);
    var savedBound=DiagnosticDossier.Parse(ReportJson.Serialize(firstBound));
    var boundReview=DiagnosticDossier.Review(savedBound);

    Assert(firstProfile.Display==secondProfile.Display&&firstProfile.Id!=secondProfile.Id,"Identically displayed local profiles have distinct IDs");
    Assert(boundReview.VehicleProfileId==firstProfile.Id&&savedBound.SignalArchive!.Single().VehicleProfileId==firstProfile.Id,"Selected local ID survives saving the dossier and its existing archive");
    Assert(boundReview.EvidenceRevision!=reviewUnbound.EvidenceRevision&&boundReview.StaleNotes==1,"Binding changes the case revision and preserves the earlier journal note");
    Assert(DiagnosticSession.Review(savedBound).VehicleProfileId==firstProfile.Id&&MeasurementAcquisitionPlan.CaseHtml(savedBound).Contains(firstProfile.Id),"Session and workshop report show the local assignment");
    Assert(ReferenceEquals(profileStore.BindDossierVehicle(firstBound,firstProfile.Id),firstBound),"Selecting the same existing profile is idempotent");
    Assert(DossierComparison.Compare(firstBound,savedBound).RepeatSignals is not null,"Same-profile dossiers can be compared");
    Assert(SignalObservationArchive.Attach(firstBound,savedBound,"Repeat within profile").SignalArchive?.Last().VehicleProfileId==firstProfile.Id,"New archive row retains the matching profile ID");
    Reject(()=>DossierComparison.Compare(firstBound,secondBound),"Dossier diff refuses different profiles even with identical labels");
    Reject(()=>DossierComparison.Compare(firstBound,unbound),"Dossier diff refuses mixed bound and unbound dossiers");
    Reject(()=>RepeatEvidence.Review(firstBound,secondBound),"Repeat comparison refuses cross-profile signals");
    Reject(()=>SignalObservationArchive.Attach(firstBound,secondBound,"Wrong vehicle"),"Archive refuses cross-profile signals");
    Reject(()=>DiagnosticDossier.Review(firstBound with{SignalArchive=secondBound.SignalArchive}),"Imported archive cannot contradict dossier profile");
    Reject(()=>profileStore.BindDossierVehicle(firstBound,secondProfile.Id),"Explicit binding cannot reassign a dossier to another vehicle");
    Reject(()=>profileStore.BindDossierVehicle(unbound,Guid.NewGuid().ToString("N")),"Binding requires an existing SQLite profile");
    Reject(()=>profileStore.BindDossierVehicle(DiagnosticDossier.Demo(),firstProfile.Id),"Synthetic dossier cannot be attached to a local vehicle");
    Reject(()=>DiagnosticDossier.Review(unbound with{VehicleProfileId="Q5"}),"A nominal profile label is not a stable ID");
    Assert(!ReportJson.Serialize(unbound).Contains("vehicleProfileId")&&DiagnosticDossier.Parse(ReportJson.Serialize(unbound)).VehicleProfileId is null,"Legacy dossiers retain their unbound file representation");
}
finally { profilesDir.Delete(true); }
Console.WriteLine("Local dossier vehicle binding checks passed.");

// Archive independent module evidence in the existing vehicle history, including v1 databases.
var referencesDir=Directory.CreateTempSubdirectory("autodiag-reference-history-");
try
{
    string PathInArchiveTest(string file)=>Path.Combine(referencesDir.FullName,file);
    var referenceStore=new HistoryStore(PathInArchiveTest("history.db"));
    var archivedVehicle=referenceStore.AddVehicle("Q5","Audi Q5 8R","unknown",2010,"unknown");
    var separateVehicle=referenceStore.AddVehicle("Q5","Audi Q5 8R","unknown",2010,"unknown");
    var preexisting=referenceStore.Maintenance(archivedVehicle.Id,"Synthetic old row","Existing",null);
    Assert(HistoryBackup.Copy(referenceStore.DatabasePath,PathInArchiveTest("v1-backup.db")).SchemaVersion==1,"Ordinary v1 history and backup work before any reference import");

    const string context="Stationary fixture, ignition on";
    var earlier=ReferenceScans.Demo(false);
    var later=earlier with{VehicleAlias="different-synthetic-alias",ToolVersion="DEMO2",
        CapturedAt=earlier.CapturedAt.AddMinutes(2).ToOffset(TimeSpan.FromHours(1)),
        Modules=earlier.Modules.Select(m=>m.Address=="01"?m with{SoftwareVersion="0009"}:m).ToArray()};
    var fixture=PathInArchiveTest("reference.json");
    DiagnosticDossier.SaveNewText(fixture,ReportJson.Serialize(later));
    Reject(()=>referenceStore.ArchiveReference(Guid.NewGuid().ToString("N"),earlier,context,"Missing profile"),"Unknown vehicle does not authorize or migrate the archive");
    Reject(()=>referenceStore.ArchiveReference(archivedVehicle.Id,ReferenceScans.Template("carport"),context,"Unfilled template"),"Reference template cannot supply an invented capture time");
    Reject(()=>referenceStore.ArchiveReference(archivedVehicle.Id,earlier with{Modules=[]},context,"Empty"),"Empty reference observation is not archived as a scan");
    Reject(()=>referenceStore.ArchiveReference(archivedVehicle.Id,earlier with{CaptureContext=context},"different","Conflict"),"Import cannot overwrite a documented file context");
    Assert(HistoryBackup.Verify(referenceStore.DatabasePath).SchemaVersion==1,"Rejected reference imports leave the v1 database unchanged");

    var concurrent=Task.WhenAll(Enumerable.Range(0,4).Select(_=>Task.Run(()=>referenceStore.ArchiveReference(archivedVehicle.Id,earlier,context,"Earlier")))).GetAwaiter().GetResult();
    var before=concurrent[0];
    Assert(concurrent.All(item=>item.Id==before.Id)&&referenceStore.Entries(archivedVehicle.Id).Count==2,"Concurrent identical first import upgrades once and reuses the same row");
    var after=referenceStore.ImportReference(archivedVehicle.Id,fixture,context,"Later");
    Assert(referenceStore.Get(preexisting.Id).Item==preexisting,"Migration preserves existing history rows and profile IDs");
    var loaded=ReferenceScans.Parse(referenceStore.Get(after.Id).Payload);
    Assert(loaded.CapturedAt.EqualsExact(later.CapturedAt)&&after.CapturedAt.Offset==TimeSpan.Zero&&loaded.CaptureContext==context&&
        loaded.VehicleAlias==later.VehicleAlias&&loaded.Source=="simulation","Archive retains original timestamp offset, context, alias and source");
    var archivedModules=referenceStore.ReviewReferenceHistory([before.Id,after.Id]);
    Assert(archivedModules.VehicleProfileId==archivedVehicle.Id&&archivedModules.CaptureContext==context&&archivedModules.Source=="simulation"&&
        archivedModules.Modules.Single(m=>m.Address=="01").Changes.Single() is {OldValue:"0001",NewValue:"0009",ToolVersionChanged:true},"Module history uses stable profile ID while preserving tool version differences");
    Assert(referenceStore.Compare(before.Id,after.Id).Result is ModuleHistoryResult {CaptureCount:2},"Generic vehicle history comparison routes references to module history");
    var planFromArchive=referenceStore.ReviewReferencePlan(after.Id,"cruise");
    Assert(planFromArchive.VehicleProfileId==archivedVehicle.Id&&planFromArchive.Plan.Items[0].Address=="19"&&planFromArchive.Plan.ReferenceTime.EqualsExact(later.CapturedAt),"Cruise plan uses a selected archived source and its original time");

    var unknownContext=referenceStore.ArchiveReference(archivedVehicle.Id,later,context:null,"Unknown context");
    Assert(referenceStore.ReviewReferencePlan(unknownContext.Id,"cruise").CaptureContext is null,"Unknown context stays null and supports single-capture planning");
    Reject(()=>referenceStore.ReviewReferenceHistory([before.Id,unknownContext.Id]),"Known and unknown capture contexts cannot be compared");
    var differentContext=referenceStore.ArchiveReference(archivedVehicle.Id,later,"different context","Different context");
    Reject(()=>referenceStore.ReviewReferenceHistory([before.Id,differentContext.Id]),"Different known capture contexts cannot be compared");
    var differentProfile=referenceStore.ArchiveReference(separateVehicle.Id,later,context,"Other profile");
    Reject(()=>referenceStore.ReviewReferenceHistory([before.Id,differentProfile.Id]),"Reference comparison rejects different profile IDs even with identical labels");
    var differentSource=referenceStore.ArchiveReference(archivedVehicle.Id,later with{Source="manual-unverified"},context,"Unverified input fixture");
    Reject(()=>referenceStore.ReviewReferenceHistory([before.Id,differentSource.Id]),"Reference comparison rejects mixed source classes");
    Reject(()=>referenceStore.ReviewReferenceHistory([after.Id,before.Id]),"Reference comparison requires strictly chronological selection");
    Reject(()=>referenceStore.ReviewReferenceHistory([before.Id,before.Id]),"Reference comparison rejects duplicate capture time");
    Reject(()=>referenceStore.ReviewReferenceHistory([before.Id,preexisting.Id]),"Reference history cannot absorb maintenance entries");

    var share=ReportJson.Serialize(referenceStore.ShareSummary(after.Id));
    Assert(share.Contains("documentedModules")&&!share.Contains(context)&&!share.Contains(later.VehicleAlias)&&!share.Contains(archivedVehicle.Id)&&
        !share.Contains("capturedAt")&&!share.Contains("DEMO-A"),"Reference support summary excludes identities, context and capture time");
    var backup=HistoryBackup.Copy(referenceStore.DatabasePath,PathInArchiveTest("v2-backup.db"));
    var restored=HistoryBackup.Copy(backup.Path,PathInArchiveTest("restored.db"));
    Assert(backup.SchemaVersion==2&&restored.SchemaVersion==2&&HistoryBackup.Verify(restored.Path).SchemaVersion==2&&
        new HistoryStore(restored.Path).Get(after.Id).Payload==referenceStore.Get(after.Id).Payload,"v2 backup and new-file restore preserve references");
    Assert(new HistoryStore(PathInArchiveTest("v1-backup.db")).Entries(archivedVehicle.Id).Single().Id==preexisting.Id,"Original v1 backup stays legible and independently restorable");

    var modifiedDb=PathInArchiveTest("modified-v1.db");
    HistoryBackup.Copy(PathInArchiveTest("v1-backup.db"),modifiedDb);
    using(var connection=new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={modifiedDb};Pooling=False"))
    {
        connection.Open();
        using var command=connection.CreateCommand();
        command.CommandText="CREATE TABLE unexpected_data(value TEXT); PRAGMA user_version=1;";
        command.ExecuteNonQuery();
    }
    var modified=new HistoryStore(modifiedDb);
    Reject(()=>modified.ArchiveReference(archivedVehicle.Id,earlier,context,"Do not migrate"),"Reference migration refuses an unexpected v1 schema");
    Assert(modified.Entries(archivedVehicle.Id).Single().Id==preexisting.Id,"Rejected migration preserves original rows");
}
finally { referencesDir.Delete(true); }
Console.WriteLine("Archived reference scan checks passed.");

// Test-only manually transcribed input shape with invented module identifiers and no live evidence.
var dossierReferenceDir=Directory.CreateTempSubdirectory("autodiag-dossier-reference-");
try
{
    var referencePath=Path.Combine(dossierReferenceDir.FullName,"history.db");
    var store=new HistoryStore(referencePath);
    var left=store.AddVehicle("Q5","Audi Q5 8R","unknown",2010,"manual");
    var right=store.AddVehicle("Q5","Audi Q5 8R","unknown",2010,"manual");
    var caseInput=store.BindDossierVehicle(DiagnosticDossier.NewCruise(SignalMatrix.Template,"manual"),left.Id);
    var before=DiagnosticDossier.Review(caseInput);
    var notedCase=DiagnosticDossier.Annotate(caseInput,before.EvidenceRevision,before.NextUnreviewed!.Id,"blocked","Synthetic journal input");
    var fixtureTime=new DateTimeOffset(2026,1,1,13,13,0,TimeSpan.FromHours(2));
    var fixtureCapture=new ReferenceScanCapture("autodiag.reference-scan.v1","manual-unverified","other","<test>","test-only-alias",fixtureTime,
        [new("19","responded","unknown"),new("01","responded","reported-present","TEST-ENGINE","0001","uds"),
         new("16","responded","reported-absent","TEST-COLUMN",null,"unknown"),new("03","no-response","unknown")]);
    var selected=store.ArchiveReference(left.Id,fixtureCapture,"Stationary test data","Manual input fixture");
    var foreign=store.ArchiveReference(right.Id,fixtureCapture,"Stationary test data","Other vehicle fixture");
    var simulation=store.ArchiveReference(left.Id,ReferenceScans.Demo(false),"Test only","Simulation");
    var note=store.Maintenance(left.Id,"Artificial note","Non-reference",null);

    Assert(store.DossierReferenceEntries(left.Id).Select(x=>x.Id).SequenceEqual(new[]{selected.Id}),"Dossier reference selector is limited to manual captures of the bound profile");
    Reject(()=>store.AttachDossierReference(notedCase,foreign.Id),"Identical profile labels cannot cause a cross-vehicle case association");
    Reject(()=>store.AttachDossierReference(notedCase,simulation.Id),"Simulation stays outside the manual dossier reference");
    Reject(()=>store.AttachDossierReference(notedCase,note.Id),"A maintenance entry cannot act as a module reference");
    Reject(()=>store.AttachDossierReference(notedCase with{VehicleProfileId=null},selected.Id),"Manual dossier needs an explicit profile before attaching a scan");

    var associated=store.AttachDossierReference(notedCase,selected.Id);
    var associatedReview=DiagnosticDossier.Review(associated);
    Assert(associatedReview.ReferenceEvidence?.Snapshot.EntryId==selected.Id&&associatedReview.ReferenceEvidence.Plan.ReferenceTime.EqualsExact(fixtureTime)&&
        associatedReview.ReferenceEvidence.Snapshot.Capture.CaptureContext=="Stationary test data","Dossier pins archive ID, original offset and context");
    Assert(associatedReview.StaleNotes==1&&before.EvidenceRevision!=associatedReview.EvidenceRevision&&before.Primary.Evidence.SequenceEqual(associatedReview.Primary.Evidence),"Reference changes evidence revision but preserves primary signals and earlier notes");
    Assert(associatedReview.ReferenceEvidence!.Plan.Items.Single(x=>x.Address=="01").Identity is {State:"reported-complete"}&&
        associatedReview.ReferenceEvidence.Plan.Items.Single(x=>x.Address=="19").Identity is {State:"reported-incomplete"}&&
        associatedReview.ReferenceEvidence.Plan.Items.Single(x=>x.Address=="03").Identity is null,"Complete identity fields, partial response and no response stay distinct");
    Assert(associatedReview.ReferenceEvidence.Next?.Address=="16"&&associatedReview.Steps.Single(s=>s.Id=="reference/16").Group=="module-reference"&&
        !associatedReview.ReferenceEvidence.Plan.Items.Single(x=>x.Address=="02").InFocus,"Contradiction suggests a journal investigation and the manual gearbox excludes 02 from focus");
    var planWithReference=MeasurementAcquisitionPlan.Review(associated);
    Assert(planWithReference.Items.Single(x=>x.Id=="gra-inhibit") is {State:"definition-required",LastKnownAt:null} inhibit&&
        inhibit.Reason.Contains("reference-response"),"Archived engine response qualifies the plan without supplying a measurement or definition");
    Assert(DiagnosticSession.Review(associated).Phases.Single(x=>x.Id=="reference-context").State=="historical-unverified", "Cockpit identifies the reference as historical evidence");
    var reportWithReference=MeasurementAcquisitionPlan.CaseHtml(associated);
    Assert(reportWithReference.Contains("&lt;test&gt;")&&!reportWithReference.Contains("<test>")&&reportWithReference.Contains("TEST-ENGINE"),"HTML escapes imported text and shows reported ECU fields");

    var caseJson=ReportJson.Serialize(associated);
    Reject(()=>DiagnosticDossier.Parse(caseJson.Replace("2026-01-01T13:13:00+02:00","2026-01-01T13:13:00")),"Nested reference import requires a recorded time offset");
    Reject(()=>DiagnosticDossier.Review(associated with{ReferenceSnapshot=associated.ReferenceSnapshot! with{VehicleProfileId=right.Id}}),"A dossier file cannot include a mismatched reference profile");
    Reject(()=>DiagnosticDossier.Review(associated with{ReferenceSnapshot=associated.ReferenceSnapshot! with{EntryId="invalid"}}),"Embedded reference requires a stable archive ID");
    Assert(DiagnosticDossier.Review(store.AttachDossierReference(associated,selected.Id)).EvidenceRevision==associatedReview.EvidenceRevision,"Reattaching the same stored evidence is revision-stable");
    Assert(DiagnosticDossier.Review(associated with{ReferenceSnapshot=null}).EvidenceRevision==before.EvidenceRevision,"Removing the reference restores the original evidence revision");
    var newEntry=store.ArchiveReference(left.Id,fixtureCapture with{CapturedAt=fixtureTime.AddMinutes(2)},"Stationary test data","Later fixture");
    var switched=store.AttachDossierReference(associated,newEntry.Id);
    var caseDiff=DossierComparison.Compare(associated,switched);
    var withoutReference = associated with { ReferenceSnapshot = null };
    var addedReference = DossierComparison.Compare(withoutReference, associated);
    var removedReference = DossierComparison.Compare(associated, withoutReference);
    Assert(addedReference.ReferenceChange is { Kind: "added", BeforeEntryId: null, BeforeCapturedAt: null } added &&
        added.AfterEntryId == selected.Id && added.AfterCapturedAt == fixtureTime, "A new reference has no invented earlier capture");
    Assert(removedReference.ReferenceChange is { Kind: "removed", AfterEntryId: null, AfterCapturedAt: null } removed &&
        removed.BeforeEntryId == selected.Id && removed.BeforeCapturedAt == fixtureTime, "Removed reference retains only its old capture");
    foreach (var referenceDiff in new[] { addedReference, removedReference, caseDiff })
    {
        var summary = DossierComparison.Summary(referenceDiff);
        Assert(summary.Contains($"Modulreferenz [{referenceDiff.ReferenceChange!.Kind}]") && summary.Contains(fixtureTime.ToString("O")),
            "Dossier summary exposes reference direction and known date");
    }
    var changedReference=CruiseRecheckPlan.Review(associated,switched,"Künstliche Standprobe","Künstliche Standprobe");
    Assert(changedReference.Setup.ReferenceChange?.AfterEntryId==newEntry.Id&&changedReference.Next.Id=="reference-changed",
        "Changed historical reference prompts identity and definition review before signal interpretation");
    Assert(caseDiff.EvidenceChanges.Count==0&&caseDiff.ReferenceChange is {Kind:"replaced"} change&&
        change.BeforeEntryId==selected.Id&&change.AfterEntryId==newEntry.Id,"Dossier comparison exposes a replaced reference even if signals and next check match");
    File.Move(referencePath,Path.Combine(dossierReferenceDir.FullName,"isolated.db"));
    var offline=DiagnosticDossier.Parse(caseJson);
    Assert(DiagnosticDossier.Review(offline).ReferenceEvidence!.Plan.ReferenceTime.EqualsExact(fixtureTime)&&!File.Exists(referencePath),"Embedded reference remains reviewable with no SQLite archive available");
    Assert(DossierComparison.Compare(associated,offline).ReferenceChange is null,"Round tripped reference is not reported as changed");
}
finally { dossierReferenceDir.Delete(true); }
Console.WriteLine("Dossier reference checks passed.");

// Review edits to the current normalized matrix while keeping unrelated logged phases bound to their original captures.
{
    var beforeEdit=DiagnosticDossier.NewCruise(SignalMatrix.Template,"unknown");
    var resumeEntry=DigitalSignals.BeginManualEntry("resume") with{Samples=[
        new(0,false,null,"before",enteredAt,EngineReportedUnsupported:true),
        new(120,true,null,"during",enteredAt.AddSeconds(1),EngineReportedUnsupported:true),
        new(240,false,null,"after",enteredAt.AddSeconds(2),EngineReportedUnsupported:true)]};
    var offEntry=DigitalSignals.Demo() with{Source="manual-unverified",Step="off",Samples=[
        new(0,true,true,"before"),new(120,false,false,"during"),new(240,false,false,"after")]};
    var initialEdit=DiagnosticDossier.MergeDigital(DiagnosticDossier.MergeDigital(beforeEdit,resumeEntry),offEntry);
    var reviewBeforeEdit=DiagnosticDossier.Review(initialEdit);
    var withOldEditNote=DiagnosticDossier.Annotate(initialEdit,reviewBeforeEdit.EvidenceRevision,reviewBeforeEdit.NextUnreviewed!.Id,"blocked","Synthetic note");

    var reformatted=withOldEditNote.Signals!.Replace("\n","\r\n").Replace("resume;01;?;?;?\r\n","");
    Reject(()=>DossierSignalEdits.Preview(withOldEditNote,reformatted,"other"),"Unknown gearbox cannot reclassify a manual draft");
    var unchangedDraft=DossierSignalEdits.Preview(withOldEditNote,reformatted);
    Assert(!unchangedDraft.Review.HasChanges&&ReferenceEquals(unchangedDraft.Updated,withOldEditNote)&&
        unchangedDraft.Review.RetainedDigitalSteps.Count==2,"Formatting and omission of a wholly unknown row preserve the case revision and digital captures");
    var additionalBrake=reformatted.Replace("brake-pedal;01;?;?;?","brake-pedal;01;0;1;0");
    var brakeEdit=DossierSignalEdits.Preview(withOldEditNote,additionalBrake);
    Assert(brakeEdit.Review.HasChanges&&brakeEdit.Review.Changes.Single() is {Step:"brake-pedal",Channel:"01"}&&
        brakeEdit.Review.ReplacedDigitalSteps.Count==0&&ReferenceEquals(brakeEdit.Updated.DigitalCaptures,withOldEditNote.DigitalCaptures),"An unrelated manual correction keeps both captured steps and previews the changed channel only");
    var reviewedBrakeEdit=DiagnosticDossier.Review(brakeEdit.Updated);
    Assert(reviewedBrakeEdit.StaleNotes==1&&reviewedBrakeEdit.DigitalEvidence.Single(x=>x.Step=="resume").PhaseSamples[0] is {EngineReportedUnsupported:true,EnteredAt:not null},
        "Manual correction preserves journal history, digital time and explicit unsupported state");
    Assert(DiagnosticDossier.Parse(ReportJson.Serialize(brakeEdit.Updated)).DigitalCaptures?.Count==2,"Restoring an omitted unknown row preserves strict digital link on reload");
    Reject(()=>DossierSignalEdits.Preview(withOldEditNote,withOldEditNote.Signals!.Replace("off;16;1;0;0","off;16;?;0;0")),"Editing cannot turn a known phase into unknown");
    Reject(()=>DossierSignalEdits.Preview(withOldEditNote,withOldEditNote.Signals!.Replace("off;16;1;0;0\n","")),"Omitting a known signal row cannot erase it");
    Reject(()=>DossierSignalEdits.Preview(withOldEditNote,withOldEditNote.Signals!.Replace("resume;01;?;?;?","resume;01;0;?;0")),"Partial manual replacement cannot detach digital support and timestamps");
    var fullResumeDraft=withOldEditNote.Signals!.Replace("resume;01;?;?;?","resume;01;0;1;0");
    var fullResumeEdit=DossierSignalEdits.Preview(withOldEditNote,fullResumeDraft);
    Assert(fullResumeEdit.Review.ReplacedDigitalSteps.SequenceEqual(new[]{"resume"})&&fullResumeEdit.Review.RetainedDigitalSteps.SequenceEqual(new[]{"off"})&&
        fullResumeEdit.Updated.DigitalCaptures?.Single().Step=="off","Complete replacement of one step only detaches that step's original digital capture");
    var updatedResumeItem=MeasurementAcquisitionPlan.Review(fullResumeEdit.Updated).Items.Single(x=>x.Id=="resume.01");
    Assert(updatedResumeItem.LastPhaseEnteredAt is null&&updatedResumeItem.ReportedUnsupported==0&&updatedResumeItem.Known==3,"Manual replacement has its own known values and does not inherit digital timestamps or support flags");
    Assert(withOldEditNote.DigitalCaptures?.Count==2&&SignalMatrix.Analyze(withOldEditNote.Signals!).Evidence.Single(x=>x.Step=="resume"&&x.Channel=="01").During is null,"Preview does not commit the proposed replacement to the original case");
    var contextOnly=DossierSignalEdits.Preview(withOldEditNote,withOldEditNote.Signals!,"automatic");
    Assert(contextOnly.Review is {HasChanges:true,BeforeGearbox:"unknown",AfterGearbox:"automatic"}&&contextOnly.Review.Changes.Count==0&&
        contextOnly.Updated.Signals==withOldEditNote.Signals&&contextOnly.Updated.DigitalCaptures?.Count==2,"Explicit gearbox clarification changes the context without rewriting raw observations");
    var recordedClutch=DiagnosticDossier.NewCruise("step;channel;before;during;after\nclutch;01;0;1;0","unknown");
    Reject(()=>DossierSignalEdits.Preview(recordedClutch,recordedClutch.Signals!,"automatic"),"Gearbox clarification cannot silently reclassify recorded clutch phases as non-applicable");
    var knownAuto=beforeEdit with{Context="automatic"};
    Reject(()=>DossierSignalEdits.Preview(knownAuto,recordedClutch.Signals!),"Manual matrix correction rejects new clutch evidence in an automatic dossier");
    var clutchCapture=offEntry with{Step="clutch",Samples=offEntry.Samples.Select(s=>s with{Column=null}).ToArray()};
    Reject(()=>DiagnosticDossier.MergeDigital(knownAuto,clutchCapture),"Digital transfer also enforces clutch applicability for new capture");
    var legacyAuto=recordedClutch with{Context="automatic"};
    Assert(!DossierSignalEdits.Preview(legacyAuto,legacyAuto.Signals!).Review.HasChanges,"Historical automatic dossier with clutch rows remains compatible");
    var priorArchive=SignalObservationArchive.Attach(withOldEditNote,beforeEdit,"Synthetic earlier observation");
    Reject(()=>DossierSignalEdits.Preview(priorArchive,priorArchive.Signals!,"manual"),"Existing signal archive cannot be silently assigned a new context");
    Assert(DossierSignalEdits.Preview(priorArchive,additionalBrake).Updated.SignalArchive?.Count==1,"Same-context manual edit keeps archived observations distinct");
    Reject(()=>DossierSignalEdits.Preview(DiagnosticDossier.Demo(),SignalMatrix.Template),"Demo matrix is kept separate from manual edit operation");
}
Console.WriteLine("Dossier signal editing checks passed.");

// Test-only identifiers and immutable catalogue records. No observed vehicle addresses or payloads.
{
    const string testProfile="1234567890abcdef1234567890abcdef";
    const string referenceId="234567890abcdef1234567890abcdef1";
    var referenceTime=new DateTimeOffset(2026,1,1,11,0,0,TimeSpan.FromHours(1));
    var moduleReference=new ReferenceScanCapture("autodiag.reference-scan.v1","manual-unverified","other","TEST-ONLY","offline-match-fixture",referenceTime,[
        new("01","responded","reported-present","TEST-ENGINE","0001","uds"),
        new("16","responded","reported-present","TEST-COLUMN","0002","uds"),
        new("19","responded","reported-absent","TEST-GATE","0003","uds"),
        new("03","no-response","unknown"),
        new("02","responded","unknown","TEST-GEARBOX",null,"kwp2000")],"Invented test context");
    var matchedDossier=DiagnosticDossier.NewCruise(SignalMatrix.Template,"unknown") with
    {
        VehicleProfileId=testProfile,ReferenceSnapshot=new(referenceId,testProfile,moduleReference)
    };
    var engine=new SignalDefinition("test-engine","<engine>","bool",new("01","TEST-ENGINE","0001","uds"),"62FFFF",4,3,1,"big",false,1,0,0,"Original fixture <provenance>","unverified");
    var nearColumn=engine with{Id="test-column",Ecu=new("16","TEST-COLUMN","0003","uds")};
    var contradicted=engine with{Id="test-gateway",Ecu=new("19","TEST-GATE","0003","uds")};
    var synthetic=engine with{Id="test-synthetic",Ecu=new("01","TEST-ENGINE","0001","synthetic"),ResponsePrefixHex="AA",Validation="synthetic"};
    var matchCatalog=new DefinitionCatalog("autodiag.definitions.v1",[engine,nearColumn,contradicted,synthetic]);

    var definitionResult=DossierDefinitionMatching.Review(matchedDossier,matchCatalog);
    Assert(definitionResult.ReferenceTime.EqualsExact(referenceTime)&&definitionResult.ReferenceEntryId==referenceId&&
        definitionResult.ReferenceContext=="Invented test context"&&definitionResult.EvidenceRevision==DiagnosticDossier.Review(matchedDossier).EvidenceRevision,
        "Offline catalogue result retains revision, reference ID, original offset and context");
    Assert(definitionResult.Source=="offline-unverified"&&definitionResult.Modules.Single(x=>x.Address=="01") is
        {State:"exact-unverified-match",Candidates:[{Id:"test-engine",Validation:"unverified"}]},"Exact reported fingerprint exposes only unverified candidates");
    Assert(definitionResult.Modules.Single(x=>x.Address=="16") is {State:"fingerprint-mismatch",CatalogProfilesForModule:1,Candidates.Count:0},"A different software version does not match");
    Assert(definitionResult.Modules.Single(x=>x.Address=="19") is {State:"reference-contradiction",CatalogProfilesForModule:1,Candidates.Count:0},"Contradictory historical identity blocks even an exact catalogue entry");
    Assert(definitionResult.Modules.Single(x=>x.Address=="03") is {State:"identity-not-observed",ReferenceState:"reference-no-response"}&&
        definitionResult.Modules.Single(x=>x.Address=="02") is {State:"identity-incomplete",ReferenceState:"reference-response"},"Silence and incomplete identity are separate match outcomes");
    Assert(definitionResult.SyntheticProfilesExcluded==1&&definitionResult.Modules.SelectMany(x=>x.Candidates).All(d=>d.Id!="test-synthetic"),"Synthetic profile with matching identity text stays outside the manual comparison");
    foreach (var unusable in new[]
    {
        ReferenceScans.Demo(true),
        moduleReference with { Modules = [new("01", "not-tested", "unknown")] }
    })
        Reject(() => DiagnosticDossier.Review(matchedDossier with
            { ReferenceSnapshot = new(referenceId, testProfile, unusable) }),
            "A manual case cannot treat a simulated or untested module as an independent observation");
    var syntheticOnly=DossierDefinitionMatching.Review(matchedDossier,matchCatalog with{Signals=[synthetic]});
    Assert(DossierDefinitionMatching.Summary(syntheticOnly).Contains("Kein Profil für dieses Modul"),
        "Summary never promotes a synthetic profile to a manual match");
    Assert(syntheticOnly.Modules.Single(x=>x.Address=="01") is {State:"module-profile-missing",CatalogProfilesForModule:0},"Missing manual module profile remains explicit even when a synthetic profile exists");
    foreach(var wrongIdentity in new[]{engine.Ecu with{PartNumber="test-engine"},engine.Ecu with{Module="1"},engine.Ecu with{Protocol="kwp2000"}})
    {
        var wrongDefinition=engine with{Ecu=wrongIdentity};
        var wrongResult=DossierDefinitionMatching.Review(matchedDossier,matchCatalog with{Signals=[wrongDefinition]});
        Assert(wrongResult.Modules.Single(x=>x.Address=="01").Candidates.Count==0,"Module, protocol and part number use exact identity comparison: "+wrongIdentity);
    }
    var negativeCapture=moduleReference with{Modules=moduleReference.Modules.Select(m=>m.Address=="03"?m with{Reachability="negative"}:m).ToArray()};
    var negativeReference=matchedDossier with{ReferenceSnapshot=new(referenceId,testProfile,negativeCapture)};
    Assert(DossierDefinitionMatching.Review(negativeReference,matchCatalog).Modules.Single(x=>x.Address=="03").ReferenceState=="reference-negative","Rejected response stays distinct from timeout/silence");
    Assert(DossierDefinitionMatching.Review(matchedDossier with{Context="manual"},matchCatalog).Modules.All(x=>x.Address!="02"),"Catalogue matching uses the applicable module focus of its dossier");
    var copiedCatalog=MeasurementDefinitions.Parse(ReportJson.Serialize(matchCatalog));
    Assert(DossierDefinitionMatching.Review(matchedDossier,copiedCatalog).CatalogSha256==definitionResult.CatalogSha256&&
        DossierDefinitionMatching.Review(matchedDossier,matchCatalog with{Signals=[engine with{Provenance="Different origin"},nearColumn,contradicted,synthetic]}).CatalogSha256!=definitionResult.CatalogSha256,
        "Catalogue content fingerprint survives normalization and tracks changes to provenance");
    Assert(!ReportJson.Serialize(definitionResult).Contains("62FFFF")&&!ReportJson.Serialize(definitionResult).Contains("responsePrefixHex"),"Comparison output carries descriptive provenance without exposing payload definitions");
    var ordinaryPlan=MeasurementAcquisitionPlan.Review(matchedDossier);
    var enrichedPlan=MeasurementAcquisitionPlan.Review(matchedDossier,matchCatalog);
    Assert(ordinaryPlan.Items.SequenceEqual(enrichedPlan.Items)&&ordinaryPlan.EvidenceRevision==enrichedPlan.EvidenceRevision&&
        enrichedPlan.Items.Single(x=>x.Id=="gra-inhibit").State=="definition-required","Local matches do not advance evidence, manufacture values or satisfy the real GRA definition requirement");
    Assert(ordinaryPlan.DefinitionCheck is null&&!ReportJson.Serialize(ordinaryPlan).Contains("definitionCheck"),"Without a catalogue the existing plan JSON stays compatible");
    var matchHtml=MeasurementAcquisitionPlan.CaseHtml(matchedDossier,matchCatalog);
    Assert(matchHtml.Contains("&lt;engine&gt;")&&matchHtml.Contains("&lt;provenance&gt;")&&!matchHtml.Contains("62FFFF"),"HTML includes and escapes analysis provenance without raw response prefixes");
    Reject(()=>MeasurementAcquisitionPlan.CaseHtml(DiagnosticDossier.Review(matchedDossier),enrichedPlan with
        {DefinitionCheck=enrichedPlan.DefinitionCheck! with{ReferenceEntryId=testProfile}}),"HTML refuses a catalogue result from a different reference");
    Reject(()=>DossierDefinitionMatching.Review(matchedDossier with{ReferenceSnapshot=null},matchCatalog),"Exact matching requires historical identity evidence in the dossier");
    Reject(()=>DossierDefinitionMatching.Review(matchedDossier,matchCatalog with{Signals=[engine,engine]}),"Catalogue matches use the existing strict definition validation");
}
Console.WriteLine("Dossier definition matching checks passed.");

OfflineBoundaryChecks.Run(Assert, Reject);
Console.WriteLine("OBDetektiv.Checks completed.");
}

file sealed class CheckProfile : IDisposable
{
    private readonly string? previous=Environment.GetEnvironmentVariable(AppPaths.DataRootVariable);
    private readonly DirectoryInfo folder=Directory.CreateTempSubdirectory("OBDetektiv-checks-");

    public CheckProfile() => Environment.SetEnvironmentVariable(AppPaths.DataRootVariable,folder.FullName);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(AppPaths.DataRootVariable,previous);
        folder.Delete(recursive:true);
    }
}
