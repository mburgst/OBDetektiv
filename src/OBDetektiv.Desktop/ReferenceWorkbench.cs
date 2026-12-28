using System.Windows.Input;
using OBDetektiv.Core;
namespace OBDetektiv.Desktop;

public record ReferenceRowView(string Heading,string Details,string NextCheck);
public sealed partial class MainViewModel
{
    private string? _referenceScanInput;
    private string? _candidateScanInput;
    private string _referenceScanStatus="Noch kein Vergleich. Nur lokale, manuell zugeordnete Beobachtungen.";
    private IReadOnlyList<ReferenceRowView> _referenceRows=[];
    private ReferenceComparison? _referenceResult;
    private string _moduleHistoryText="Zwei zeitlich geordnete Aufnahmen desselben Werkzeugs auswählen.";
    public string ModuleHistoryText{get=>_moduleHistoryText;private set{_moduleHistoryText=value;Notify();}}
    public ICommand ModuleHistoryCommand{get;private set;}=null!;
    public ICommand ModuleHistoryDemoCommand{get;private set;}=null!;
    public IReadOnlyList<string> ReferencePlanTopics => ReferenceScanPlan.Topics;
    private string _referencePlanTopic="cruise";
    private string _referencePlanText="Noch kein Dokumentationsplan.";
    public string ReferencePlanTopic {get=>_referencePlanTopic;set{_referencePlanTopic=value;Notify();ReferencePlanText="Diagnosefokus geändert; neu auswerten.";}}
    public string ReferencePlanText {get=>_referencePlanText;private set{_referencePlanText=value;Notify();}}
    public ICommand ReferencePlanCommand {get;private set;}=null!;
    public ReferenceComparison? CurrentReferenceResult => _referenceResult;
    public string ReferenceScanInput
    {
        get => _referenceScanInput ??= ReportJson.Serialize(ReferenceScans.Template("carport"));
        set => SetScanInput(ref _referenceScanInput, value, nameof(ReferenceScanInput));
    }

    public string CandidateScanInput
    {
        get => _candidateScanInput ??= ReportJson.Serialize(ReferenceScans.Template("autodiag"));
        set => SetScanInput(ref _candidateScanInput, value, nameof(CandidateScanInput));
    }

    private void SetScanInput(ref string? input, string value, string name)
    {
        value ??= "";
        if (input == value) return;
        input = value;
        Notify(name);
        InvalidateReference();
    }
    public string ReferenceScanStatus {get=>_referenceScanStatus;private set{_referenceScanStatus=value;Notify();}}
    public IReadOnlyList<ReferenceRowView> ReferenceRows {get=>_referenceRows;private set{_referenceRows=value;Notify();}}
    public ICommand ReferenceCompareCommand {get;private set;}=null!;
    public ICommand ReferenceDemoCommand {get;private set;}=null!;
    public ICommand ReferenceResetCommand {get;private set;}=null!;
    private void InitializeReferenceScans(){
        ReferencePlanCommand=new ActionCommand(_=>{
            try{ReferencePlanText=ReferenceScanPlan.Summary(ReferenceScanPlan.Build(ReferenceScans.Parse(ReferenceScanInput),ReferencePlanTopic));}
            catch(Exception ex){ReferencePlanText="Kein gültiger Plan: "+ex.Message;}
        });
        ModuleHistoryCommand=new ActionCommand(_=>{
            ModuleHistoryText="Keine gültige Auswertung.";
            try{ModuleHistoryText=ModuleHistory.Summary(ModuleHistory.Review([ReferenceScans.Parse(ReferenceScanInput),ReferenceScans.Parse(CandidateScanInput)]));}
            catch(Exception ex){ModuleHistoryText="Historie nicht auswertbar: "+ex.Message;}
        });
        ModuleHistoryDemoCommand=new ActionCommand(_=>{
            var baseline=ReferenceScans.Demo(false);
            ReferenceScanInput=ReportJson.Serialize(baseline);
            CandidateScanInput=ReportJson.Serialize(baseline with{CapturedAt=baseline.CapturedAt.AddMinutes(5),Modules=baseline.Modules.Select(m=>m.Address=="01"?m with{SoftwareVersion="0002"}:m).ToArray()});
            ModuleHistoryCommand.Execute(null);
        });
        ReferenceCompareCommand=new ActionCommand(_=>CompareReferenceScans());
        ReferenceDemoCommand=new ActionCommand(_=>{ReferenceScanInput=ReportJson.Serialize(ReferenceScans.Demo(false));CandidateScanInput=ReportJson.Serialize(ReferenceScans.Demo(true));CompareReferenceScans();});
        ReferenceResetCommand=new ActionCommand(_=>{ReferenceScanInput=ReportJson.Serialize(ReferenceScans.Template("carport"));CandidateScanInput=ReportJson.Serialize(ReferenceScans.Template("autodiag"));InvalidateReference();});
    }
    private void InvalidateReference(){ModuleHistoryText="Eingabe geändert; Historie erneut auswerten.";ReferencePlanText="Eingabe geändert; bitte Plan neu auswerten.";_referenceResult=null;ReferenceRows=[];ReferenceScanStatus="Eingabe geändert; bitte erneut vergleichen.";}
    private void CompareReferenceScans(){
        InvalidateReference();
        try{
            var result=ReferenceScans.Compare(ReferenceScans.Parse(ReferenceScanInput),ReferenceScans.Parse(CandidateScanInput));
            ReferenceRows=result.Modules.Select(m=>new ReferenceRowView($"{m.Address} · {m.Name}",
                string.Join("\n",m.Fields.Select(f=>$"{FieldLabel(f.Field)}: {ValueLabel(f.Reference)} / {ValueLabel(f.Candidate)} · {StateLabel(f.State)}")),m.NextCheck)).ToArray();
            _referenceResult=result;
            ReferenceScanStatus=$"{result.Source.ToUpperInvariant()} · {result.ReferenceTool} {result.ReferenceToolVersion} ({result.ReferenceTime:O}) / {result.CandidateTool} {result.CandidateToolVersion} ({result.CandidateTime:O})\n{result.Limitation}";
        }catch(Exception ex){ReferenceScanStatus="Vergleich nicht möglich: "+ex.Message;}
    }
    public void ReferenceFileStatus(string message){ReferenceScanStatus=message+"\n"+(_referenceResult?.Limitation??"Kein gültiger Vergleich.");}
    private static string FieldLabel(string s)=>s switch{"reachability"=>"Antwort","installation"=>"Verbau","partNumber"=>"Teilenummer","softwareVersion"=>"Softwareversion","protocol"=>"Protokoll",_=>s};
    private static string StateLabel(string s)=>s switch{"match"=>"gleich","different"=>"abweichend",_=>"unvollständig"};
    private static string ValueLabel(string? s)=>s switch{null=>"nicht erfasst","responded"=>"Antwort","negative"=>"abgelehnt","no-response"=>"keine Antwort","reported-present"=>"als verbaut gemeldet","reported-absent"=>"als nicht verbaut gemeldet","unknown"=>"unbekannt",_=>s};
}
