using OBDetektiv.Core;
using OBDetektiv.History;
using System.Windows.Input;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    private string _faultCaseJson="";
    private FaultCaseReport? _faultCaseReport;
    private string _faultCaseStatus="Lokale Befunddatei öffnen oder Demo laden.";
    public string FaultCaseJson{get=>_faultCaseJson;set{if(_faultCaseJson==value)return;_faultCaseJson=value;_faultCaseReport=null;Notify();Notify(nameof(FaultCaseSummary));Notify(nameof(FaultCaseReady));FaultCaseStatus="Eingabe geändert; bitte auswerten.";}}
    public string FaultCaseStatus{get=>_faultCaseStatus;private set{_faultCaseStatus=value;Notify();}}
    public string FaultCaseSummary=>_faultCaseReport is {} r?FaultCases.Summary(r):"Keine gültige Auswertung.";
    public bool FaultCaseReady=>_faultCaseReport is not null;
    public ICommand FaultCaseDemoCommand{get;private set;}=null!;
    public ICommand FaultCaseReviewCommand{get;private set;}=null!;
    public ICommand FaultCaseCurrentCommand{get;private set;}=null!;
    public ICommand FaultCaseHistoryCommand{get;private set;}=null!;
    private void InitializeFaultCase()
    {
        FaultCaseHistoryCommand=new ActionCommand(_=>{
            try{ImportFaultCase(HistoryFaultCases.Create(_history,EntryId(),HistoryAfter?.Id??throw new InvalidOperationException("Spätere Fehlersitzung auswählen.")));}
            catch(Exception ex){ClearFaultCase("Historienübernahme fehlgeschlagen: "+ex.Message);}
        });
        FaultCaseDemoCommand=new ActionCommand(_=>ImportFaultCase(FaultCases.Demo()));
        FaultCaseReviewCommand=new ActionCommand(_=>ReviewFaultCase());
        FaultCaseCurrentCommand=new ActionCommand(_=>{
            try{
                if(HardwareBusy||_lastFaultReport is not {} f)throw new InvalidOperationException("Keine aktuelle gültige Mode-03-Antwort verfügbar.");
                ImportFaultCase(new("autodiag.fault-case.v1","manual-unverified",new(_lastFaultCaptured,f.Responder,f.Status,f.Raw)));
            }catch(Exception ex){ClearFaultCase("Übernahme fehlgeschlagen: "+ex.Message);}
        });
    }
    private void ClearFaultCase(string status){_faultCaseReport=null;Notify(nameof(FaultCaseSummary));Notify(nameof(FaultCaseReady));FaultCaseStatus=status;}
    private void ReviewFaultCase(){try{_faultCaseReport=FaultCases.Review(FaultCases.Parse(FaultCaseJson));Notify(nameof(FaultCaseSummary));Notify(nameof(FaultCaseReady));FaultCaseStatus="Offline-Auswertung erstellt. Keine neue Fahrzeugabfrage.";}catch(Exception ex){ClearFaultCase("Auswertung fehlgeschlagen: "+ex.Message);}}
    public void ImportFaultCase(FaultCaseInput value){FaultCaseJson=ReportJson.Serialize(value);ReviewFaultCase();}
    public FaultCaseReport ExportFaultCase()=>_faultCaseReport??throw new InvalidOperationException("Zuerst gültige Auswertung erstellen.");
    public void FaultCaseFileStatus(string value)=>FaultCaseStatus=value;
}
