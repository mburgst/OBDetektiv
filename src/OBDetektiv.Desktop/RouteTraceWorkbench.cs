using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.J2534;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    private string _routeTracePath = AppPaths.Combine("OBDetektiv-route-"+Guid.NewGuid().ToString("N")+".json");
    public string RouteTracePath { get=>_routeTracePath; set { _routeTracePath=value; Notify(); RouteTraceStatus="Pfad geändert."; } }
    private string _routeTraceText="Keine Kommunikationsaufzeichnung.";
    public string RouteTraceText { get=>_routeTraceText; private set { _routeTraceText=value; Notify(); } }
    private string _routeTraceStatus="Nur lokal; keine automatische Speicherung.";
    public string RouteTraceStatus { get=>_routeTraceStatus; private set { _routeTraceStatus=value; Notify(); } }
    public ICommand SaveRouteTraceCommand {get;private set;}=null!;
    public ICommand LoadRouteTraceCommand {get;private set;}=null!;
    private void InitializeRouteTrace()
    {
        SaveRouteTraceCommand=new ActionCommand(_=>{
            if(HardwareBusy)return;
            try {
                var evidence=_lastRouteEvidence??throw new InvalidOperationException("Keine abgeschlossene Live-PID-00-Abfrage vorhanden.");
                // Default folder is private to the local user. A user-specified folder must already exist.
                Directory.CreateDirectory(AppPaths.Root);
                RouteTimelineReview.SaveNew(evidence,RouteTracePath);
                RouteTraceStatus="Letzten Live-Trace gespeichert. Vor Weitergabe prüfen.";
            } catch(Exception ex){RouteTraceStatus="Speichern fehlgeschlagen: "+ex.Message;}
        });
        LoadRouteTraceCommand=new ActionCommand(_=>{
            if(HardwareBusy)return;
            RouteTraceText="Keine gültige Auswertung.";
            try {
                var evidence=RouteTimelineReview.Load(RouteTracePath);
                RouteTraceText=ReportJson.Serialize(RouteTimelineReview.Analyze(new ScriptedRouteTransport(evidence)));
                RouteTraceStatus="Offline-Import; letzter Live-Trace und Freigaben unverändert.";
            } catch(Exception ex){RouteTraceStatus="Import fehlgeschlagen: "+ex.Message;}
        });
    }
}
