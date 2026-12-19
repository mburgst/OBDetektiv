using System.Windows.Input;
using OBDetektiv.Core;
namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    public IReadOnlyList<DiagnosticPlan> Plans=>Workshop.Plans;
    private int _planIndex;public int PlanIndex{get=>_planIndex;set{if(value<0||value>=Plans.Count)return;_planIndex=value;Notify();Notify(nameof(PlanDescription));}}
    public string PlanDescription=>Workshop.Describe(Plans[PlanIndex]);
    private string _signalText=SignalMatrix.Template;public string SignalText{get=>_signalText;set{_signalText=value;Notify();SignalResult="Eingabe geändert; bitte neu auswerten.";}}
    private string _signalResult="Noch keine manuelle Auswertung.";public string SignalResult{get=>_signalResult;private set{_signalResult=value;Notify();}}
    private string _htmlPath=DesktopFiles.DefaultPath("OBDetektiv-workshop.html");public string HtmlPath{get=>_htmlPath;set{_htmlPath=value;Notify();}}
    private string _dtcHex="";public string DtcHex{get=>_dtcHex;set{_dtcHex=value;Notify();DtcResult="Eingabe geändert.";}}
    private string _dtcResult="Keine Nutzdaten eingegeben.";public string DtcResult{get=>_dtcResult;private set{_dtcResult=value;Notify();}}
    private string _review="Noch keine Auswertung.";public string ReviewText{get=>_review;private set{_review=value;Notify();}}
    public ICommand SignalAnalyzeCommand{get;private set;}=null!;public ICommand SignalResetCommand{get;private set;}=null!;public ICommand SignalHtmlCommand{get;private set;}=null!;public ICommand DecodeDtcCommand{get;private set;}=null!;public ICommand ReviewCommand{get;private set;}=null!;
    private void InitializeDiagnostics(){
        SignalAnalyzeCommand=new ActionCommand(_=>SignalAction(false));SignalResetCommand=new ActionCommand(_=>{SignalText=SignalMatrix.Template;SignalResult="Vorlage ohne Messwerte.";});SignalHtmlCommand=new ActionCommand(_=>SignalAction(true));
        DecodeDtcCommand=new ActionCommand(_=>{try{var r=ObdFaults.ParseHex(DtcHex);DtcResult=$"{r.Source}\n"+(r.Codes.Count==0?"Positive Antwort ohne DTCs":string.Join(", ",r.Codes))+"\n"+r.Limitation;}catch(Exception ex){DtcResult="Keine gültige Auswertung: "+ex.Message;}});
        ReviewCommand=new ActionCommand(_=>{try{if(_recording is null)throw new InvalidOperationException("Keine Aufzeichnung geladen.");var r=RecordingReview.Analyze(_recording);ReviewText=r.Source+"\n"+string.Join("\n",r.Observations.Concat(r.Limits));}catch(Exception ex){ReviewText=ex.Message;}});
    }
    private void SignalAction(bool html){try{var r=SignalMatrix.Analyze(SignalText);var body=string.Join("\n\n",r.Findings.Select(f=>$"{f.Step}: {f.Result}\n→ {f.NextCheck}"))+"\n\n"+r.Limitation;SignalResult=body;if(html){WorkshopHtml.Save(DesktopFiles.PrepareExport(HtmlPath),"OBDetektiv · Tempomat",r.Source,body+"\n\nRohdaten:\n"+SignalText);SignalResult+="\n\nHTML gespeichert: "+HtmlPath;}}catch(Exception ex){SignalResult="Fehler: "+ex.Message;}}
}
