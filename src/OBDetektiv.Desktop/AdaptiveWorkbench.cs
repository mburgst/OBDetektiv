using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.History;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    public string[] AgentGearboxes {get;}=["unknown","manual","automatic"];
    public string AgentGearbox {get;set;}="unknown";
    public string[] AgentTopics {get;}=["cruise","coolant","battery","faults"];
    public string AgentTopic {get;set;}="cruise";
    public string[] AgentContexts {get;}=["unknown","cold-start","warm-engine","rested-engine-off","engine-running"];
    public string AgentContext {get;set;}="unknown";
    private string _agentResult="Noch keine Auswertung. Datenquelle explizit auswählen.";
    public string AgentResult {get=>_agentResult;private set{_agentResult=value;Notify();}}
    private string _agentNext="–";
    public string AgentNext {get=>_agentNext;private set{_agentNext=value;Notify();}}
    private string _agentSource="Keine Daten ausgewertet";
    public string AgentSource {get=>_agentSource;private set{_agentSource=value;Notify();}}
    public ICommand AgentSignalsCommand {get;private set;}=null!;
    public ICommand AgentDemoCommand {get;private set;}=null!;
    public ICommand AgentTelemetryCommand {get;private set;}=null!;
    public ICommand AgentHistoryCommand {get;private set;}=null!;
    internal static string Recommendation(AgentAdvice? next, bool historical) => next == null
        ? "Keine weitere Empfehlung."
        : (historical ? "Historisch: " : "") + next.Reason + "\n→ " + next.Action;

    private void AgentAction(Func<AgentReport> compute)
    {
        AgentNext="–";AgentSource="Keine gültige Auswertung";
        try{var r=compute();AgentSource=r.Source;AgentNext=Recommendation(r.NextStep, false);AgentResult=ReportJson.Serialize(r);}
        catch(Exception ex){AgentResult="Fehler: "+ex.Message;}
    }
    private void InitializeAdaptive()
    {
        AgentSignalsCommand=new ActionCommand(_=>AgentAction(()=>AdaptiveDiagnosis.Cruise(SignalText,AgentGearbox)));
        AgentDemoCommand=new ActionCommand(_=>AgentAction(()=>AdaptiveDiagnosis.CruiseDemo(_session.Report())));
        AgentTelemetryCommand=new ActionCommand(_=>AgentAction(()=>AdaptiveDiagnosis.TelemetryReview(AgentTopic,_recording??throw new InvalidOperationException("Keine Aufzeichnung geladen."),AgentContext)));
        AgentHistoryCommand=new ActionCommand(_=>{
            AgentNext="–";AgentSource="Keine gültige Auswertung";
            try{var r=HistoryAdvice.Review(_history,EntryId(),AgentTopic);AgentSource=$"Historisch · {r.Report.Source} · {r.CapturedAt:O}";AgentNext=Recommendation(r.Report.NextStep, true);AgentResult=ReportJson.Serialize(r);}
            catch(Exception ex){AgentResult="Fehler: "+ex.Message;}
        });
    }
}
