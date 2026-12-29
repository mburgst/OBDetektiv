using OBDetektiv.Core;
using OBDetektiv.History;
using System.Windows.Input;

namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private DossierInput? _dossier;
    private AcquisitionReview? _acquisition;
    public string ElectricalSummary=>_acquisition is {} e?ElectricalReview.Summary(ElectricalReview.FromPlan(e)):"Keine Akte ausgewertet.";
    public string AcquisitionSummary=>_acquisition is {} a?MeasurementAcquisitionPlan.Summary(a):"Keine Akte ausgewertet.";
    private DiagnosticSessionReview? _sessionReview;
    public string SessionSummary=>_sessionReview is {} session?DiagnosticSession.Summary(session):"Keine Akte ausgewertet.";
    private DossierReview? _dossierReview;
    private HypothesisReview? _hypotheses;
    private InvestigationReview? _investigation;
    private WorkflowReview? _workflowReview;
    public string WorkflowSummary=>_workflowReview is {} w?DeclarativeWorkflow.Summary(w):"Kein Workflow in dieser Akte gespeichert.";
    public string SignalArchiveSummary=>_dossierReview?.SignalArchive is {} a?SignalObservationArchive.Summary(a):"Noch keine früheren Signalmatrix-Aufnahmen zugeordnet.";
    public bool CanArchiveSignals=>_dossier?.Topic=="cruise";
    private string _archiveLabel="";
    public string ArchiveLabel{get=>_archiveLabel;set{_archiveLabel=value;Notify();}}
    public ICommand ArchiveCurrentCommand{get;private set;}=null!;
    public void ArchiveSignals(DossierInput earlier)
    {
        ImportDossier(SignalObservationArchive.Attach(ExportDossier(),earlier,ArchiveLabel));ArchiveLabel="";
    }
    public void ImportWorkflow(WorkflowPackage package)=>ImportDossier(ExportDossier() with{Workflow=package});
    public void ResetWorkflow()
    {
        try{var current=ExportDossier();ImportDossier(current with{Workflow=current.Topic=="cruise"?DeclarativeWorkflow.CruiseDefault():null});}
        catch(Exception ex){DossierStatus="Workflow nicht geändert: "+ex.Message;}
    }
    public void RemoveWorkflow()
    {
        try{ImportDossier(ExportDossier() with{Workflow=null});}
        catch(Exception ex){DossierStatus="Workflow nicht geändert: "+ex.Message;}
    }
    public IReadOnlyList<InvestigationItem> InvestigationPending=>_investigation?.Pending??[];
    public string InvestigationSummary=>_investigation is {} plan?$"{plan.Pending.Count} offen · {plan.Documented.Count} dokumentiert / blockiert / zurückgestellt · Quelle: {plan.PrimarySource} · Revision {plan.EvidenceRevision[..12]}":"Keine Akte ausgewertet.";
    public ICommand InvestigationSelectCommand{get;private set;}=null!;
    public ICommand DossierWorkspaceCommand{get;private set;}=null!;
    private bool _showOpenHypotheses;
    public bool ShowOpenHypotheses{get=>_showOpenHypotheses;set{if(_showOpenHypotheses==value)return;_showOpenHypotheses=value;Notify();Notify(nameof(DossierHypotheses));}}
    public string DossierHypotheses=>_hypotheses is {} h?HypothesisWorkbench.Summary(h,ShowOpenHypotheses):"Keine Akte ausgewertet.";
    private string _dossierStatus="Neue Akte beginnen oder gespeicherte Akte öffnen.";
    public string DossierStatus{get=>_dossierStatus;private set{_dossierStatus=value;Notify();}}
    public string DossierSummary=>_dossierReview is {} r?DiagnosticDossier.Summary(r):"Keine Akte ausgewertet.";
    public string DossierNext=>_dossierReview?.NextUnreviewed is {} s?s.Reason+"\n→ "+s.Action:"–";
    public string DossierProgress=>_dossierReview is {} r?$"{r.Steps.Count(s=>s.ReviewState=="reviewed")} / {r.Steps.Count} dokumentiert · {r.Steps.Count(s=>s.ReviewState=="blocked")} blockiert · {r.Steps.Count(s=>s.ReviewState=="deferred")} zurückgestellt · {r.StaleNotes} ältere Notizen":"–";
    private string _dossierDiff="Kein Vergleich ausgewählt.";
    public string DossierDiff{get=>_dossierDiff;private set{_dossierDiff=value;Notify();}}
    public void CompareDossier(DossierInput before)
    {
        ClearDossierComparison();
        var comparison=DossierComparison.Compare(before,ExportDossier(),includeCruiseRecheck:true);
        DossierDiff=DossierComparison.Summary(comparison);
        _cruiseRecheck=comparison.CruiseRecheck;
        _recheckBaseline=_cruiseRecheck is null?null:before;
        Notify(nameof(DossierRecheckAvailable));Notify(nameof(DossierRecheckSummary));
    }
    public bool DossierReady=>_dossier is not null;
    public bool DossierVehicleAssociationOpen=>_dossier is {Source:"manual-unverified",VehicleProfileId:null};
    public string DossierVehicleProfileText=>_dossier?.VehicleProfileId is {} id
        ? $"Manuell zugeordnet · {HistoryVehicles.FirstOrDefault(p=>p.Id==id)?.Display??"Lokales Fahrzeugprofil"} · {id}"
        : "Keine lokale Profilzuordnung erfasst.";
    private VehicleProfile? _dossierVehicleSelection;
    public VehicleProfile? DossierVehicleSelection
    {
        get=>_dossierVehicleSelection;
        set{if(_dossierVehicleSelection==value)return;_dossierVehicleSelection=value;Notify();Notify(nameof(DossierCanBindVehicle));}
    }
    public bool DossierCanBindVehicle=>DossierVehicleAssociationOpen&&DossierVehicleSelection is not null;
    public ICommand DossierLoadVehicleProfilesCommand{get;private set;}=null!;
    public ICommand DossierBindVehicleCommand{get;private set;}=null!;
    public bool DossierReferenceAvailable=>_dossier is {Source:"manual-unverified",VehicleProfileId:not null};
    public bool DossierHasReference=>_dossierReview?.ReferenceEvidence is not null;
    public string DossierReferenceCaption=>_dossierReview?.ReferenceEvidence is {} review
        ? $"Zugeordnet · {review.Snapshot.Capture.Tool} {review.Snapshot.Capture.ToolVersion} · {review.Plan.ReferenceTime:yyyy-MM-dd HH:mm zzz}"
        : "Keine Modulreferenz zugeordnet.";
    public string DossierReferenceText=>_dossierReview?.ReferenceEvidence is {} reference
        ? DossierReferences.Summary(reference):"Keine historische Modulreferenz zugeordnet.";
    public IReadOnlyList<HistoryItem> DossierReferenceChoices{get;private set;}=[];
    private HistoryItem? _dossierReferenceSelection;
    public HistoryItem? DossierReferenceSelection
    {
        get=>_dossierReferenceSelection;
        set{if(_dossierReferenceSelection==value)return;_dossierReferenceSelection=value;Notify();Notify(nameof(DossierCanAttachReference));}
    }
    public bool DossierCanAttachReference=>DossierReferenceAvailable&&DossierReferenceSelection is not null;
    public string DossierReferenceStatus{get;private set;}="";
    public ICommand DossierLoadReferencesCommand{get;private set;}=null!;
    public ICommand DossierAttachReferenceCommand{get;private set;}=null!;
    public ICommand DossierRemoveReferenceCommand{get;private set;}=null!;
    public IReadOnlyList<DossierStep> DossierSteps=>_dossierReview?.Steps??[];
    private DossierStep? _dossierSelected;
    public DossierStep? DossierSelected{get=>_dossierSelected;set{_dossierSelected=value;DossierNoteText=value?.Note?.Text??"";DossierDisposition=value?.Note?.Disposition??"reviewed";Notify();Notify(nameof(DossierSelectedAction));}}
    public string DossierSelectedAction=>DossierSelected?.Action??"";
    private string _dossierNoteText="";
    public string DossierNoteText{get=>_dossierNoteText;set{_dossierNoteText=value;Notify();}}
    public string[] DossierDispositions{get;}=["reviewed","blocked","deferred"];
    private string _dossierDisposition="reviewed";
    public string DossierDisposition{get=>_dossierDisposition;set{_dossierDisposition=value;Notify();}}
    public ICommand DossierDemoCommand{get;private set;}=null!;
    public ICommand DossierCruiseCommand{get;private set;}=null!;
    public ICommand DossierTelemetryCommand{get;private set;}=null!;
    public ICommand DossierFaultCommand{get;private set;}=null!;
    public ICommand DossierAnnotateCommand{get;private set;}=null!;
    public ICommand DossierDigitalCommand{get;private set;}=null!;
    private void InitializeDossier()
    {
        void Try(Func<DossierInput> action){try{ImportDossier(action());}catch(Exception ex){DossierStatus="Keine Änderung an der Akte: "+ex.Message;}}
        InitializeGuidedRecovery();
        InitializeDossierSignalEditor();
        InitializeDossierDefinitionWorkbench();
        InitializeDossierRecheck();
        DossierLoadVehicleProfilesCommand=new ActionCommand(_=>
        {
            try
            {
                HistoryVehicles=_history.Vehicles();
                DossierVehicleSelection=null;
                if(HistoryVehicles.Count==0)DossierStatus="In der Fahrzeughistorie ist noch kein Profil angelegt.";
            }
            catch(Exception ex){DossierStatus="Fahrzeugprofile nicht geladen: "+ex.Message;}
        });
        DossierBindVehicleCommand=new ActionCommand(_=>
        {
            if(!DossierCanBindVehicle)return;
            Try(()=>_history.BindDossierVehicle(ExportDossier(),DossierVehicleSelection!.Id));
        });
        DossierLoadReferencesCommand=new ActionCommand(_=>
        {
            if(!DossierReferenceAvailable)return;
            DossierReferenceChoices=[];
            DossierReferenceSelection=null;
            try
            {
                DossierReferenceChoices=_history.DossierReferenceEntries(ExportDossier().VehicleProfileId!);
                DossierReferenceStatus=DossierReferenceChoices.Count==0?"Keine manuelle Referenz für dieses Profil archiviert."
                    :$"{DossierReferenceChoices.Count} manuelle Referenzaufnahmen zur Auswahl.";
            }
            catch(Exception ex){DossierReferenceStatus="Referenzen konnten nicht geladen werden: "+ex.Message;}
            Notify(nameof(DossierReferenceChoices));Notify(nameof(DossierReferenceStatus));
        });
        DossierAttachReferenceCommand=new ActionCommand(_=>
        {
            if(!DossierCanAttachReference)return;
            Try(()=>_history.AttachDossierReference(ExportDossier(),DossierReferenceSelection!.Id));
        });
        DossierRemoveReferenceCommand=new ActionCommand(_=>
        {
            if(DossierHasReference)Try(()=>ExportDossier() with{ReferenceSnapshot=null});
        });
        ArchiveCurrentCommand=new ActionCommand(_=>{try{ArchiveSignals(ExportDossier());}catch(Exception ex){DossierStatus="Archiv nicht geändert: "+ex.Message;}});
        InvestigationSelectCommand=new ActionCommand(_=>{if(_investigation?.Next is {} item)DossierSelected=item.Step;});
        DossierWorkspaceCommand=new ActionCommand(_=>Try(()=>DiagnosticDossier.NewTelemetry(AgentTopic,_measurementSnapshot??throw new InvalidOperationException("Keine Messwert-Workbench geladen."),AgentContext)));
        DossierDemoCommand=new ActionCommand(_=>Try(DiagnosticDossier.Demo));
        DossierCruiseCommand=new ActionCommand(_=>Try(()=>DiagnosticDossier.NewCruise(SignalText,AgentGearbox)));
        DossierTelemetryCommand=new ActionCommand(_=>Try(()=>DiagnosticDossier.NewTelemetry(AgentTopic,_recording??throw new InvalidOperationException("Keine Messwerte geladen."),AgentContext)));
        DossierFaultCommand=new ActionCommand(_=>Try(()=>ExportDossier() with{Faults=FaultCases.Parse(FaultCaseJson)}));
        DossierDigitalCommand=new ActionCommand(_=>Try(()=>{if(_digitalEditable)throw new InvalidOperationException("Laufende Prüfung zuerst beenden.");return DiagnosticDossier.MergeDigital(ExportDossier(),_digitalCapture);}));
        DossierAnnotateCommand=new ActionCommand(_=>Try(()=>{
            var selected=DossierSelected??throw new InvalidOperationException("Prüfschritt auswählen.");
            return DiagnosticDossier.Annotate(ExportDossier(),_dossierReview!.EvidenceRevision,selected.Id,DossierDisposition,DossierNoteText); }));
    }
    public void ImportDossier(DossierInput input)
    {
        var (review,hypotheses,acquisition)=HypothesisWorkbench.EvaluateWithAcquisition(input); // commit only after successful validation
        var investigation=InvestigationPlan.FromCase(review,hypotheses);
        var session=DiagnosticSession.FromCase(review,acquisition);
        _workflowReview=review.Workflow;_sessionReview=session;
        _acquisition=acquisition;_dossier=input;_dossierReview=review;_hypotheses=hypotheses;_investigation=investigation;
        SetNextInvestigation(input.VehicleProfileId != null && input.VehicleProfileId != HistoryVehicle?.Id
            ? null : NextInvestigation.FromCase(review, hypotheses, investigation, acquisition));
        ClearDossierComparison();
        ResetDossierSignalEditor(input);
        ResetDossierDefinitionWorkbench();
        DossierVehicleSelection=null;
        DossierReferenceSelection=null;
        DossierReferenceChoices=[];
        DossierReferenceStatus="";
        foreach(var name in new[]{nameof(DossierReferenceAvailable),nameof(DossierHasReference),nameof(DossierReferenceCaption),nameof(DossierReferenceText),nameof(DossierReferenceChoices),nameof(DossierCanAttachReference),nameof(DossierReferenceStatus)})Notify(name);
        Notify(nameof(DossierVehicleAssociationOpen));Notify(nameof(DossierVehicleProfileText));Notify(nameof(DossierCanBindVehicle));
        foreach(var name in new[]{nameof(SessionSummary),nameof(ElectricalSummary),nameof(AcquisitionSummary),nameof(DossierSummary),nameof(DossierNext),nameof(DossierProgress),nameof(DossierReady),nameof(DossierSteps),nameof(DossierHypotheses),nameof(InvestigationPending),nameof(InvestigationSummary),nameof(WorkflowSummary),nameof(SignalArchiveSummary),nameof(CanArchiveSignals)})Notify(name);
        DossierSelected=review.NextUnreviewed??review.Recommended;
        DossierStatus="Private Offline-Akte · "+review.Source+" · reguläre Datei nicht automatisch gespeichert.";
        RefreshGuidedRecovery();
    }
    public DossierInput ExportDossier()=>_dossier??throw new InvalidOperationException("Zuerst Akte beginnen.");
    public string DossierHtml()=>RenderDossier(_dossierReview,_acquisition,_cruiseRecheck);

    internal static string RenderDossier(DossierReview? dossier, AcquisitionReview? plan, CruiseRecheckReview? recheck) =>
        dossier != null && plan != null
            ? MeasurementAcquisitionPlan.CaseHtml(dossier,plan,recheck)
            : throw new InvalidOperationException("Zuerst Akte beginnen.");
    public void DossierFileStatus(string value)=>DossierStatus=value;
}
