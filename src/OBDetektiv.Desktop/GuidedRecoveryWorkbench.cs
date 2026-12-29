using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.J2534;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private sealed record GuidedRun(DossierInput Case,string Revision,string Step);
    private GuidedSignalReview? _guidedPlan;
    private GuidedRun? _guidedRun;
    private GuidedSignalStep? _guidedSelection;
    private readonly DossierRecovery _recovery=new(DossierRecovery.DefaultRoot);
    private bool _recoveryEnabled;
    private string _recoveryStatus="Aus · keine automatische lokale Wiederherstellung.",_journalText="Kein lokales Worker-Journal geöffnet.";
    public string GuidedPlanText=>_guidedPlan is {} plan?GuidedSignalPlan.Summary(plan):"Tempomatakte beginnen oder öffnen.";
    public IReadOnlyList<GuidedSignalStep> GuidedChoices {get;private set;}=[];
    public GuidedSignalStep? GuidedSelection
    {
        get=>_guidedSelection;
        set{if(_guidedSelection==value)return;_guidedSelection=value;Notify();Notify(nameof(GuidedCanStart));}
    }
    public bool GuidedCanStart=>_dossier?.Source=="manual-unverified"&&GuidedSelection is {} selected&&GuidedChoices.Contains(selected)&&DigitalIdle;
    internal static bool MatchesCase(DossierInput original,string revision,DossierInput? current,DossierReview? review) =>
        ReferenceEquals(original,current) && revision==review?.EvidenceRevision;

    public bool GuidedCanMerge=>_guidedRun is {} run&&MatchesCase(run.Case,run.Revision,_dossier,_dossierReview)&&
        run.Step==_digitalCapture.Step&&DigitalIdle&&_digitalReview.PhaseSamples.Count==3;
    public bool RecoveryEnabled{get=>_recoveryEnabled;set{if(_recoveryEnabled==value)return;_recoveryEnabled=value;Notify();if(value)Checkpoint();else RecoveryStatus="Aus · vorhandene private Sicherungen bleiben erhalten.";}}
    public string RecoveryStatus{get=>_recoveryStatus;private set{_recoveryStatus=value;Notify();}}
    public string RecoveryRoot=>DossierRecovery.DefaultRoot;
    public string JournalText{get=>_journalText;private set{_journalText=value;Notify();}}
    public ICommand GuidedStartCommand{get;private set;}=null!;
    public ICommand GuidedMergeCommand{get;private set;}=null!;
    private void InitializeGuidedRecovery()
    {
        GuidedStartCommand=new ActionCommand(_=>{
            if(!GuidedCanStart)return;
            var step=GuidedSelection!.Step;
            DigitalStepIndex=Array.IndexOf(DigitalStepOptions.ToArray(),step);
            DigitalStartCommand.Execute(null);
            _guidedRun=new(_dossier!,_dossierReview!.EvidenceRevision,step);
            Page=13;Notify(nameof(GuidedCanMerge));
            DigitalStatus="Geführte manuelle Standprüfung · "+step+". Keine ECU-Abfrage. Nur tatsächlich abgelesene Zustände erfassen.";
        });
        GuidedMergeCommand=new ActionCommand(_=>{
            if(!GuidedCanMerge)return;
            try{
                var capture=_digitalCapture;
                // No simulation can be merged into a manual case, or vice versa.
                ImportDossier(DiagnosticDossier.MergeDigital(ExportDossier(),capture));
                _guidedRun=null;Notify(nameof(GuidedCanMerge));Page=17;
            }catch(Exception ex){DigitalStatus="Übernahme nicht möglich: "+ex.Message;}
        });
    }
    internal void RefreshGuidedRecovery()
    {
        // Manual acquisition is only offered for manual cases; imported/simulated data never authorize live reads.
        _guidedPlan=_dossier?.Topic=="cruise"?GuidedSignalPlan.Review(_dossier):null;
        GuidedChoices=_guidedPlan?.Source=="manual-unverified"
            ? _guidedPlan.Steps.Where(s=>s.State is "missing" or "partial" or "reported-unsupported").ToArray() : [];
        Notify(nameof(GuidedChoices));
        var next = _guidedPlan?.Next;
        GuidedSelection=GuidedChoices.FirstOrDefault(s=>s.Step==next);
        Notify(nameof(GuidedPlanText));Notify(nameof(GuidedCanStart));Notify(nameof(GuidedCanMerge));
        if(RecoveryEnabled)Checkpoint();
    }
    private void Checkpoint()
    {
        if(_dossier is null){RecoveryStatus="Aktiv · wartet auf erste übernommene Akte.";return;}
        try{RecoveryStatus="Privater Wiederherstellungspunkt: "+_recovery.Save(_dossier);}
        catch(Exception ex){RecoveryStatus="Wiederherstellungspunkt nicht gespeichert; regulär sichern. "+ex.Message;}
    }
    public void OpenJournalReview(string path){try{JournalText=WorkerJournalReview.Summary(WorkerJournalReview.Load(path));}catch(Exception ex){JournalText="Journal nicht ausgewertet: "+ex.Message;}}
    public void JournalFileStatus(string message)=>JournalText=message;
}
