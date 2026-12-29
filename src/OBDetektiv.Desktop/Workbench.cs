using System.Globalization;
using System.Windows.Input;
using System.Text.Json;
using Avalonia.Threading;
using OBDetektiv.Core;
using OBDetektiv.J2534;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    private readonly DispatcherTimer _timer=new(){Interval=TimeSpan.FromSeconds(1)};
    private TelemetryRecording? _recording
    {
        get => ActiveVisit.Recording;
        set
        {
            ActiveVisit.Recording = value;
            ActiveVisit.ScenarioCodes = null;
            ReferenceStatus = ReferenceConditionsText = ReferenceReasonText = "";
            EditVisit();
        }
    }
    private int _replayIndex;
    private bool _replaying;
    private readonly System.Diagnostics.Stopwatch _replayClock=new();
    private string _telemetryStatus="Keine Aufzeichnung geladen.";
    public string TelemetryStatus{get=>_telemetryStatus;private set{_telemetryStatus=value;Notify();}}
    public string TelemetrySource=>_recording?.Source switch{"simulation"=>"SIMULATION · synthetische Messwerte","obd-mode01-experimental"=>"EXPERIMENTELL · OBD-Standardwerte · Herkunft nicht unabhängig geprüft",ElmLive.Source=>"FAHRZEUG · ELM327-Live-Messung (OBD-Standardwerte) · Fahrzeugidentität nicht geprüft",ElmLive.SimulationSource=>"SIMULATION · erfundene ELM327-Antworten",ExternalMeasurements.Source=>"EXTERN · CSV · Herkunft nicht unabhängig geprüft",_=>"Keine Daten"};
    private IReadOnlyList<TelemetryFrame> _visibleFrames=[];
    public IReadOnlyList<TelemetryFrame> VisibleFrames=>_visibleFrames;
    public IReadOnlyList<Measurement> LatestValues=>VisibleFrames.LastOrDefault()?.Values??[];
    public IReadOnlyList<LiveTileRow> LiveTileRows=>LiveTiles.From(VisibleFrames.LastOrDefault()).Select(t=>new LiveTileRow(t.Label,t.Value,t.Unit,t.State,FaultLevelBrush(t.Level))).ToArray();
    public bool HasLiveTiles=>VisibleFrames.Count>0;
    public IReadOnlyList<ObdMode01.Pid> Metrics=>ObdMode01.Pids;
    private int _metricIndex=1;public int MetricIndex{get=>_metricIndex;set{if(value<0||value>=Metrics.Count)return;_metricIndex=value;Notify();Notify(nameof(MetricKey));Notify(nameof(MetricSummary));RefreshComparison();}}
    public string MetricKey=>Metrics[MetricIndex].Key;
    public string MetricSummary{get{var s=TelemetryComparison.Describe(VisibleFrames,MetricKey);return s.Available==0?"Keine Messwerte":$"Min {s.Minimum:F1} · Max {s.Maximum:F1} · Letzt {s.Last:F1} {s.Unit}";}}
    public string FrameCount=>$"{VisibleFrames.Count} / {_recording?.Frames.Count??0} Messrahmen";
    private bool _activeCold;
    private readonly System.Diagnostics.Stopwatch _captureClock=new();
    private DateTimeOffset _captureStart;
    private SamplingSchedule? _captureSchedule;
    public IReadOnlyList<int> DemoIntervals=>SamplingSchedule.IntervalsMs;
    private int _demoInterval=1000;
    public int DemoInterval{get=>_demoInterval;set{if(!DemoIntervals.Contains(value)||_demoInterval==value)return;_demoInterval=value;Notify();}}
    public string SamplingInfo=>_recording?.Source=="simulation"&&_recording.Frames[0].CapturedAt==_captureStart&&_captureSchedule is {} s ? $"Demo-Zielintervall {s.IntervalMs} ms · {s.SkippedSlots} ausgelassene Zeitfenster (kein Nachholen)" : "Abtastrate gilt nur für die nächste Demo-Aufnahme.";

    private bool _cold;public bool ColdDemo{get=>_cold;set{_cold=value;Notify();}}
    private string _telemetryPath=DesktopFiles.DefaultPath("OBDetektiv-telemetry.json");public string TelemetryPath{get=>_telemetryPath;set{_telemetryPath=value;Notify();}}
    public ICommand LiveStartCommand{get;private set;}=null!;public ICommand LiveStopCommand{get;private set;}=null!;public ICommand LiveSaveCommand{get;private set;}=null!;public ICommand LiveLoadCommand{get;private set;}=null!;public ICommand LiveReplayCommand{get;private set;}=null!;public ICommand LiveCsvCommand{get;private set;}=null!;
    public string AssessmentText=>string.Join("\n\n",CruiseAnalysis.Evaluate(_session.Report()).Hypotheses.Select(x=>$"{x.Category}\nBeobachtung: {x.Evidence}\nNächster Schritt: {x.NextCheck}"));
    private Driver? _selectedDriver;public Driver? SelectedDriver{get=>_selectedDriver;set{if(HardwareBusy||_selectedDriver==value)return;_selectedDriver=value;ResetStartup();ResetSupply();ClearProbePreparation();SetProbeResponse(null);InvalidateHardware();PreflightText="Treiber oder Worker geändert; erneut prüfen.";ProbeStatus="Keine aktuelle Hardwareprobe.";EcuStatus="Keine aktuelle ECU-Abfrage.";Notify();Notify(nameof(WorkerPath));Notify(nameof(HardwareChecklist));}}
    private string? _workerRoot;
    public string WorkerRoot
    {
        get => _workerRoot ??= FindWorkerRoot(AppContext.BaseDirectory);
        set
        {
            if (HardwareBusy || WorkerRoot == value) return;
            _workerRoot = value;
            ResetStartup();
            ResetSupply();
            ResetElmSelection();
            ClearProbePreparation();
            SetProbeResponse(null);
            InvalidateHardware();
            PreflightText = "Treiber oder Worker geändert; erneut prüfen.";
            ProbeStatus = "Keine aktuelle Hardwareprobe.";
            EcuStatus = "Keine aktuelle ECU-Abfrage.";
            Notify();
            Notify(nameof(WorkerPath));
            Notify(nameof(HardwareChecklist));
        }
    }
    public string WorkerPath=>Path.Combine(WorkerRoot,"probe-"+(SelectedDriver?.Architecture??"x86"),"OBDetektiv.Cli.exe");
    private static string FindWorkerRoot(string appDirectory)
    {
        var bundled=Path.Combine(appDirectory,"artifacts");
        if(new[]{"x86","x64","arm64"}.Any(arch=>File.Exists(Path.Combine(bundled,"probe-"+arch,"OBDetektiv.Cli.exe"))))return bundled;
        for(DirectoryInfo? directory=new(appDirectory);directory is not null;directory=directory.Parent)
            if(File.Exists(Path.Combine(directory.FullName,"OBDetektiv.slnx")))return Path.Combine(directory.FullName,"artifacts");
        return bundled;
    }
    private bool _confirmHardware;public bool ConfirmHardware{get=>_confirmHardware;set{_confirmHardware=value&&CanConfirmProbe;if(_confirmHardware)ConfirmStationary=false;Notify();Notify(nameof(CanStartProbe));}}
    private bool _hardwareBusy;
    public bool HardwareBusy
    {
        get => _hardwareBusy;
        private set
        {
            if (_hardwareBusy == value) return;
            _hardwareBusy = value;
            if (!value) ScheduleUnsavedVisits();
            Notify();
            Notify(nameof(CanCopySeries));
            Notify(nameof(HardwareIdle));
            Notify(nameof(HardwareChecklist));
            Notify(nameof(CanCancelHardware));
            NotifyProbePreparation();
            NotifyElmControls();
        }
    }
    public bool HardwareIdle=>!HardwareBusy&&!HardwareLocked;
    private string _probeStatus="Noch keine Hardwareprobe ausgeführt.";public string ProbeStatus{get=>_probeStatus;private set{_probeStatus=value;Notify();}}
    public ICommand ProbeCommand{get;private set;}=null!;
    private void InitializeWorkbench(){
        _timer.Tick+=(_,_)=>TickTelemetry();
        LiveStartCommand=new ActionCommand(_=>{if(HardwareBusy)return;PrepareVisit(VisitOrigin.Example);_timer.Stop();_replaying=false;_activeCold=ColdDemo;_captureStart=DateTimeOffset.UtcNow;_captureSchedule=new SamplingSchedule(DemoInterval);_recording=Telemetry.MakeDemo(1,_activeCold) with {Frames=[Telemetry.DemoFrame(0,_activeCold) with {CapturedAt=_captureStart}]};_timer.Interval=TimeSpan.FromMilliseconds(DemoInterval);_captureClock.Restart();TelemetryStatus="Demo-Aufzeichnung läuft; keine ECU-Abfragen.";Notify(nameof(SamplingInfo));UpdateTelemetry();_timer.Start();});
        LiveStopCommand=new ActionCommand(_=>{_timer.Stop();_captureClock.Stop();TelemetryStatus="Aufzeichnung / Replay angehalten.";});
        LiveSaveCommand=new ActionCommand(_=>FileAction(()=>{if(_recording is null)throw new InvalidOperationException("Keine Daten.");Telemetry.SaveNew(_recording,DesktopFiles.PrepareExport(TelemetryPath));return "JSON gespeichert: "+TelemetryPath;}));
        LiveLoadCommand=new ActionCommand(_=>FileAction(()=>{_timer.Stop();if(HardwareBusy)return "Abfrage läuft.";var loaded=Telemetry.Load(TelemetryPath);PrepareVisit(VisitOrigin.Import);_recording=loaded;_replaying=false;UpdateTelemetry();return "Import geladen; Quelle siehe Kennzeichnung.";}));
        LiveCsvCommand=new ActionCommand(_=>FileAction(()=>{if(_recording is null)throw new InvalidOperationException("Keine Daten.");var csv=Path.ChangeExtension(TelemetryPath,".csv");Telemetry.ExportCsv(_recording,DesktopFiles.PrepareExport(csv));return "CSV gespeichert: "+csv;}));
        LiveReplayCommand=new ActionCommand(_=>{if(_recording is null)return;_timer.Stop();_captureClock.Stop();_timer.Interval=TimeSpan.FromSeconds(1);_replaying=true;_replayIndex=1;UpdateTelemetry();TelemetryStatus="Replay · Originalzeit (Anzeige aktualisiert mit 1 Hz).";_replayClock.Restart();_timer.Start();});
        ProbeCommand=new ActionCommand(async _=>await RunProbe());
    }
    private void TickTelemetry() => AdvanceTelemetry(_captureClock.ElapsedMilliseconds, _replayClock.Elapsed);

    internal void AdvanceTelemetry(long captureElapsedMs, TimeSpan replayElapsed)
    {
        if (_recording is null) { _timer.Stop(); return; }
        if (_replaying)
        {
            var first = _recording.Frames[0].CapturedAt;
            while (_replayIndex < _recording.Frames.Count &&
                _recording.Frames[_replayIndex].CapturedAt - first <= replayElapsed)
                _replayIndex++;
            if (_replayIndex >= _recording.Frames.Count)
            {
                _timer.Stop();
                _replayClock.Stop();
                TelemetryStatus = "Replay abgeschlossen.";
            }
        }
        else
        {
            if (_recording.Source != "simulation" || _recording.Frames.Count >= Telemetry.MaxFrames)
            {
                _timer.Stop();
                _captureClock.Stop();
                TelemetryStatus = "Aufzeichnung beendet (Limit erreicht).";
                return;
            }
            if (captureElapsedMs > TimeSpan.MillisecondsPerDay)
            {
                _timer.Stop();
                _captureClock.Stop();
                TelemetryStatus = "Demo-Aufzeichnung nach langer Unterbrechung beendet.";
                return;
            }
            if (_captureSchedule is null || !_captureSchedule.TrySample(captureElapsedMs)) return;
            var next = Telemetry.DemoFrame(captureElapsedMs / 1000.0, _activeCold) with
            { CapturedAt = _captureStart.AddMilliseconds(captureElapsedMs) };
            _recording = _recording with { Frames = _recording.Frames.Append(next).ToArray() };
            Notify(nameof(SamplingInfo));
        }
        UpdateTelemetry();
    }
    private void FileAction(Func<string> action){try{TelemetryStatus=action();}catch(Exception ex){TelemetryStatus="Fehler: "+ex.Message;}}
    private void UpdateTelemetry(){NotifyThermostat();_visibleFrames=_recording is null?[]:_replaying?_recording.Frames.Take(_replayIndex).ToArray():_recording.Frames;ReviewText="Aufzeichnung geändert; bitte neu auswerten.";foreach(var n in new[]{nameof(TelemetrySource),nameof(VisibleFrames),nameof(LatestValues),nameof(LiveTileRows),nameof(HasLiveTiles),nameof(MetricSummary),nameof(FrameCount),nameof(SamplingInfo)})Notify(n);RefreshComparison();}
    private async Task RunProbe(){
        if(!HardwareIdle)return;
        if(!CanStartProbe||SelectedDriver is not {} driver||_probePreparation is not {} prepared)
        {ProbeStatus="Treiber statisch prüfen und Adapterprobe ausdrücklich bestätigen.";return;}
        var binding=prepared.Binding;var path=prepared.WorkerPath;
        var journal=TakeProbeJournal();
        ConfirmHardware=false;SetProbeResponse(null);
        InvalidateHardware();
        EcuStatus="Keine aktuelle ECU-Abfrage.";
        if(!OperatingSystem.IsWindows()||!File.Exists(path))
        {ClearProbePreparation();ProbeStatus="Windows-Worker fehlt. Vollständiges lokales Paket verwenden.";return;}
        BeginHardware();ProbeStatus="Hardwareprobe läuft …";
        try{
            await _worker.CheckAsync(path,driver.Architecture,HardwareToken,requireEcuBinding:true);
            var result=await RunHardwareWorker(path,["_probe-worker",binding.DriverId,"--internal-worker","--sha256",binding.Sha256,"--dll-path",binding.LibraryPath],TimeSpan.FromSeconds(35),journal);
            HardwareToken.ThrowIfCancellationRequested();if(result.ExitCode!=0)throw new InvalidOperationException(result.Error);
            var p=JsonSerializer.Deserialize<ProbeResult>(result.Output,ReportJson.Options)??throw new InvalidDataException("Leere Probe-Antwort.");
            if(p.Source!="hardware-probe"||p.DriverId!=binding.DriverId||SelectedDriver!=driver||WorkerPath!=path||_probePreparation!=prepared||
                !ProbeDriverBinding.MatchesHash(p.DriverSha256,binding.Sha256))
                throw new InvalidDataException("Worker-Antwort passt nicht zur geprüften DLL.");
            ShowSupply(_supply.Append(binding,p));
            SetProbeResponse(p with{JournalRunId=result.RunId});
            var assessment=p.Assessment;
            if(assessment.State=="within-development-limits")_probedBinding=binding;
            else _standStop="Stopp · "+assessment.Detail;
            ProbeStatus=$"Adapterantwort · keine ECU-Diagnose\n{assessment.Detail}\nFirmware: {p.Firmware}\nDLL: {p.DllVersion} · API: {p.ApiVersion}\nOBD-Versorgung: {(p.SupplyVoltage is double v?v.ToString("0.00#",CultureInfo.CurrentCulture)+" V": "nicht verfügbar")} ({p.VoltageStatus})";
        }catch(Exception ex){HandleHardwareFailure(ex);ProbeStatus="Hardwareprobe fehlgeschlagen: "+ex.Message;}finally{EndHardware();}
    }
}

public sealed record LiveTileRow(string Label, string Value, string Unit, string State, Avalonia.Media.IBrush Accent)
{
    public bool HasState => State.Length > 0;
}
