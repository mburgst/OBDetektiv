using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.J2534;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    // Reject stale responses even if a different registration reuses the same ID.
    internal void RequireCurrentSelection(Driver expected, string workerPath)
    {
        if (SelectedDriver != expected || WorkerPath != workerPath)
            throw new InvalidOperationException("Treiber oder Worker während der Abfrage geändert. Ergebnis nicht übernommen.");
    }

    private ObdFaultReport? _lastFaultReport;
    private DateTimeOffset _lastFaultCaptured;
    private ProbeDriverBinding? _probedBinding;
    private string? _snapshotDriverId;
    private string? _routeDriverId;
    private RouteEvidence? _lastRouteEvidence;
    public ICommand RouteCommand{get;private set;}=null!;
    public ICommand DriverCheckCommand{get;private set;}=null!;
    private string _preflightText="Noch keine statische Treiberprüfung.";
    public string PreflightText{get=>_preflightText;private set{_preflightText=value;Notify();}}
    private bool _confirmStationary;
    public bool ConfirmStationary
    {
        get=>_confirmStationary;
        set
        {
            _confirmStationary=value && CanConfirmStationary;
            if(_confirmStationary)ConfirmHardware=false;
            Notify();
            NotifyStand();
        }
    }
    private string _ecuStatus="Keine reale ECU-Abfrage durchgeführt.";
    public string EcuStatus{get=>_ecuStatus;private set{_ecuStatus=value;Notify();}}
    private string _realFaultText="Keine reale Mode-03-Abfrage durchgeführt.";
    public string RealFaultText{get=>_realFaultText;private set{_realFaultText=value;Notify();Notify(nameof(FilteredStandardFaults));Notify(nameof(StandardFaultSummary));}}
    public ICommand SnapshotCommand{get;private set;}=null!;
    public ICommand ReadDtcCommand{get;private set;}=null!;
    private void InitializeHardwareDiagnostics(){InitializeElmLive();InitializeAdapterLab();InitializeHardwareCancellation();InitializeElm();InitializeDriverFileInspection();InitializeProbeEvidence();RouteCommand=new ActionCommand(async _=>await QueryRoute());DriverCheckCommand=new ActionCommand(async _=>await CheckDriver());SnapshotCommand=new ActionCommand(async _=>await QueryEcu(false));ReadDtcCommand=new ActionCommand(async _=>await QueryEcu(true));}
    private void InvalidateHardware(){_lastFaultReport=null;RealFaultText="Kein aktueller gültiger Mode-03-Befund.";_probedBinding=null;_snapshotDriverId=null;_routeDriverId=null;ConfirmStationary=false;Notify(nameof(HardwareChecklist));}
    private async Task CheckDriver()
    {
        if(!HardwareIdle || ElmMode)return;
        SetProbeResponse(null);
        ProbeStatus="Keine aktuelle Adapterprobe.";
        EcuStatus="Keine aktuelle ECU-Abfrage.";
        ClearProbePreparation();
        InvalidateHardware();
        var driver=SelectedDriver;var path=WorkerPath;
        if(driver is null||!OperatingSystem.IsWindows()||!File.Exists(path)){PreflightText="Treiber wählen und passenden Windows-Worker aus dem lokalen Paket verwenden.";return;}
        BeginHardware();
        try{
            await _worker.CheckAsync(path,driver.Architecture,HardwareToken,requireEcuBinding:true);
            var r=await RunHardwareWorker(path,["driver-check",driver.Id],TimeSpan.FromSeconds(10));
            HardwareToken.ThrowIfCancellationRequested();if(r.ExitCode!=0)throw new IOException(r.Error);
            RequireCurrentSelection(driver, path);
            var info=JsonSerializer.Deserialize<DriverInspectionResult>(r.Output,ReportJson.Options)??throw new InvalidDataException("Leere Antwort.");
            if(info.DriverId!=driver.Id||info.Source!="offline-driver-inspection")throw new InvalidDataException("Falscher Prüftyp.");
            PreflightText=DriverInspection.Summary(info);
            if(info.ProbeCandidate)ApplyProbePreparation(driver,path,info);
        }catch(Exception ex){HandleHardwareFailure(ex);PreflightText="Treiberprüfung fehlgeschlagen: "+ex.Message;}finally{EndHardware();}
    }
    private async Task QueryRoute()
    {
        if(HardwareBusy||HardwareLocked)return;
        var driver=SelectedDriver;var path=WorkerPath;
        if(!CanQueryRoute || _probedBinding is not {} binding){ConfirmStationary=false;EcuStatus="Für PID 00 zuerst Adapterprobe prüfen und einzeln bestätigen.";return;}
        ConfirmStationary=false;_lastRouteEvidence=null;RouteTraceText="Neue Abfrage; bisheriger Trace verworfen.";RouteTraceStatus="Abfrage vorbereitet.";_routeDriverId=null;_snapshotDriverId=null;_lastFaultReport=null;RealFaultText="Kein aktueller gültiger Mode-03-Befund.";
        if(driver is null||!File.Exists(path)||!OperatingSystem.IsWindows()){InvalidateHardware();EcuStatus="Zuerst erfolgreichen Adaptertest durchführen.";return;}
        BeginHardware();EcuStatus="Einzelne PID-00-Abfrage läuft …";
        try{
            await _worker.CheckAsync(path,driver.Architecture,HardwareToken,requireEcuBinding:true);
            var r=await RunHardwareWorker(path,["_route-worker",driver.Id,"--internal-worker",..binding.Options()],TimeSpan.FromSeconds(35));
            HardwareToken.ThrowIfCancellationRequested();if(r.ExitCode!=0)throw new IOException(r.Error);
            RequireCurrentSelection(driver, path);
            var evidence=JsonSerializer.Deserialize<RouteEvidence>(r.Output,ReportJson.Options)??throw new InvalidDataException("Leere Antwort.");
            if(evidence.Source!="obd-route-experimental"||evidence.Timeline is null)throw new InvalidDataException("Worker-Trace fehlt oder falsche Quelle; passenden Worker neu erstellen.");
            var review=RouteTimelineReview.Analyze(new ScriptedRouteTransport(evidence));
            _lastRouteEvidence=evidence;RouteTraceText=ReportJson.Serialize(review);RouteTraceStatus="Letzter abgeschlossener Live-Test; Auswertung als nicht verifiziert gekennzeichnet.";
            EcuStatus=evidence.Detail+"\nStatus: "+evidence.Outcome+" · Rohdaten: "+(evidence.ResponseHex??"keine");
            if(RouteCheck.IsPositive(evidence))_routeDriverId=driver.Id;
            else { _standStop="Stopp bei PID 00 · "+evidence.Detail; InvalidateHardware(); }
        }catch(Exception ex){HandleHardwareFailure(ex);EcuStatus="Verbindungstest fehlgeschlagen: "+ex.Message;RouteTraceStatus="Keine vollständige Kommunikationsaufzeichnung verfügbar.";InvalidateHardware();}finally{EndHardware();}
    }
    // Consume the confirmation even on refusal. This check can never start a worker.
    internal bool CheckEcuPrerequisites(bool allowed, [NotNullWhen(true)] ProbeDriverBinding? binding,
        [NotNullWhen(true)] Driver? driver)
    {
        ConfirmStationary = false;
        if (!allowed || binding is null)
        {
            EcuStatus = "Voraussetzungen und Bestätigung für diese Abfrage fehlen.";
            return false;
        }
        if (driver is not null) return true;
        InvalidateHardware();
        EcuStatus = "Treiber fehlt.";
        return false;
    }

    private async Task QueryEcu(bool faults)
    {
        if(HardwareBusy||HardwareLocked)return;
        var driver=SelectedDriver;var path=WorkerPath;
        var binding = _probedBinding;
        if (!CheckEcuPrerequisites(faults ? CanQueryFaults : CanQuerySnapshot, binding, driver)) return;
        if(!OperatingSystem.IsWindows()||!File.Exists(path)){EcuStatus="Passender Windows-Worker fehlt.";InvalidateHardware();return;}
        BeginHardware();EcuStatus=faults?"Experimentelle Mode-03-Abfrage läuft …":"Experimentelle Mode-01-Abfrage läuft …";
        if(faults){_lastFaultReport=null;RealFaultText="Abfrage läuft; vorheriges Ergebnis nicht mehr aktuell.";}
        else _snapshotDriverId=null;
        try{
            await _worker.CheckAsync(path,driver.Architecture,HardwareToken,requireEcuBinding:true);
            var r=await RunHardwareWorker(path,[faults?"_fault-worker":"_obd-worker",driver.Id,"--internal-worker",..binding.Options()],TimeSpan.FromSeconds(35));
            HardwareToken.ThrowIfCancellationRequested();if(r.ExitCode!=0)throw new IOException(r.Error);
            RequireCurrentSelection(driver, path);
            if(faults){var f=JsonSerializer.Deserialize<ObdFaultReport>(r.Output,ReportJson.Options)??throw new InvalidDataException("Leere Worker-Antwort.");var decoded=ObdFaults.ParseHex(f.Raw);if(f.Source!="obd-mode03-experimental"||f.Responder!="7E8"||f.Status!="positive-response"||f.Codes is null||!f.Codes.SequenceEqual(decoded.Codes))throw new InvalidDataException("Inkonsistente DTC-Antwort.");_lastFaultReport=f;_lastFaultCaptured=DateTimeOffset.UtcNow;RealFaultText=$"EXPERIMENTELL · Antwortgeber {f.Responder}\n"+(f.Codes.Count==0?"Positive Antwort ohne bestätigte Standard-DTCs":string.Join("\n",f.Codes))+"\nRohdaten: "+f.Raw+"\n"+decoded.Limitation;EcuStatus="Mode 03 abgeschlossen; kein OEM-Komplettscan.";}
            else {var snapshot=JsonSerializer.Deserialize<TelemetryRecording>(r.Output,ReportJson.Options)??throw new InvalidDataException("Leere Worker-Antwort.");Telemetry.Validate(snapshot);if(snapshot.Source!="obd-mode01-experimental"||snapshot.Frames.Count!=1)throw new InvalidDataException("Falscher Snapshot-Typ.");PrepareVisit(VisitOrigin.Experimental);_timer.Stop();_recording=snapshot;_replaying=false;UpdateTelemetry();TelemetryStatus="Experimentelle ECU-Momentaufnahme · nicht verifizierte Fahrzeugidentität.";bool complete=snapshot.Frames[0].Values.Any(x=>x.Quality=="ok")&&snapshot.Frames[0].Values.All(x=>x.Quality is "ok" or "unsupported");if(complete)_snapshotDriverId=driver.Id;else {_standStop="Stopp · Momentaufnahme unvollständig. Kommunikation prüfen.";InvalidateHardware();}EcuStatus=complete?"Standard-OBD-Antwort erhalten. Messwerte im Live-Daten-Tab.":"Unvollständige oder fehlende Antwort. Keine weitere ECU-Abfrage; Adapter/Verbindung prüfen.";}
        }catch(Exception ex){HandleHardwareFailure(ex);EcuStatus="Abfrage fehlgeschlagen: "+ex.Message;InvalidateHardware();if(faults)RealFaultText="Keine gültige Antwort; keine Aussage über Fehlerfreiheit.";}finally{EndHardware();}
    }
}
