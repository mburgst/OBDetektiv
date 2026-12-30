using System.Windows.Input;
using OBDetektiv.Core;
using OBDetektiv.History;

namespace OBDetektiv.Desktop;
public sealed partial class MainViewModel
{
    private readonly HistoryStore _history=new(HistoryStore.DefaultPath);
    private IReadOnlyList<VehicleProfile> _vehicles=[];
    public IReadOnlyList<VehicleProfile> HistoryVehicles {get=>_vehicles;private set{_vehicles=value;Notify();Notify(nameof(DossierVehicleProfileText));}}
    private VehicleProfile? _vehicle;
    private bool _refreshingProfiles;
    public VehicleProfile? HistoryVehicle
    {
        get=>_vehicle;
        set
        {
            if (HardwareBusy || _refreshingProfiles) return;
            bool changed = _vehicle?.Id != value?.Id;
            bool removeCopy=HasLogSnapshot && changed;
            _vehicle=value;
            if (changed) StandHistory.SelectProfile(value?.Id, Page == 2);
            ConfirmCycle=false;
            if(removeCopy)SetLogSnapshot(null);
            ResetLogResult(removeCopy?"Profil gewechselt. Momentaufnahme entfernt.":"");
            Notify(nameof(CycleTarget));
            Notify();
            RefreshEntries();
            if (changed) OpenVisit();
            RefreshSavedVisits();
            RefreshGarage();
        }
    }
    private IReadOnlyList<HistoryItem> _entries=[];
    public IReadOnlyList<HistoryItem> HistoryEntries {get=>_entries;private set{_entries=value;Notify();}}
    private HistoryItem? _entry,_after;
    public HistoryItem? HistoryEntry {get=>_entry;set{if(_entry==value)return;ConfirmHistoryDelete=false;_entry=value;Notify();Notify(nameof(HistoryReferenceSelected));Notify(nameof(HistoryTelemetrySelected));HistoryResult="Auswahl geändert. Sitzung erneut auswerten.";}}
    public HistoryItem? HistoryAfter {get=>_after;set{if(_after==value)return;_after=value;Notify();HistoryResult="Auswahl geändert. Sitzungen erneut vergleichen.";}}
    private string _vehicleLabel="Mein Q5";
    public string VehicleLabel {get=>_vehicleLabel;set{_vehicleLabel=value??"";Notify();Notify(nameof(ProfileVinHint));}}
    public string ProfileVinHint=>VinMask.Contains(_vehicleLabel)?VinHintText:"";
    public string VehicleModel {get;set;}="Audi Q5 8R";
    public string VehicleEngine {get;set;}="2.0 TDI 170 PS";
    public string VehicleYear {get;set;}="2010";
    public string VehicleTransmission {get;set;}="Unbekannt";
    public string HistoryTitle {get;set;}="Diagnose";
    public string HistoryMileage {get;set;}="";
    public string MaintenanceText {get;set;}="";
    public string HistoryCaptured {get;set;}="";
    private string _historyInputPath="",_historyKind="telemetry",_historyReferenceContext="",_historyReferenceTopic="cruise";
    public string HistoryInputPath {get=>_historyInputPath;set{if(_historyInputPath==value)return;_historyInputPath=value;ConfirmHistoryReference=false;Notify();}}
    public string HistoryOutputPath {get;set;}=DesktopFiles.DefaultPath("OBDetektiv-history-export.json");
    public string[] HistoryKinds {get;}=["telemetry","cruise","faults",HistoryStore.ReferenceKind];
    public string HistoryKind {get=>_historyKind;set{if(_historyKind==value)return;_historyKind=value;ConfirmHistoryReference=false;Notify();Notify(nameof(HistoryReferenceImport));Notify(nameof(HistoryFaultImport));}}
    public bool HistoryReferenceImport=>HistoryKind==HistoryStore.ReferenceKind;
    public bool HistoryFaultImport=>HistoryKind=="faults";
    public bool HistoryReferenceSelected=>HistoryEntry?.Kind==HistoryStore.ReferenceKind;
    public bool HistoryTelemetrySelected=>HistoryEntry?.Kind=="telemetry";
    public string HistoryReferenceContext {get=>_historyReferenceContext;set{if(_historyReferenceContext==value)return;_historyReferenceContext=value;ConfirmHistoryReference=false;Notify();}}
    public string HistoryReferenceTopic {get=>_historyReferenceTopic;set{if(_historyReferenceTopic==value)return;_historyReferenceTopic=value;Notify();HistoryResult="Diagnosefokus geändert. Dokumentationsplan erneut auswerten.";}}
    public string HistoryReferenceTarget=>HistoryVehicle is {} profile?$"{profile.Display} · {profile.Id}":"Zuerst ein Fahrzeugprofil auswählen.";
    private bool _confirmHistoryReference;
    public bool ConfirmHistoryReference {get=>_confirmHistoryReference;set{if(_confirmHistoryReference==value)return;_confirmHistoryReference=value;Notify();}}
    public IReadOnlyList<string> HistoryReferenceTopics=>ReferenceScanPlan.Topics;
    public string[] HistoryMetrics {get;}=ObdMode01.Pids.Select(p=>p.Key).ToArray();
    public string HistoryMetric {get;set;}="coolant";
    private bool _confirmHistoryDelete;
    public bool ConfirmHistoryDelete {get=>_confirmHistoryDelete;set{_confirmHistoryDelete=value;Notify();}}
    private string _historyResult="Historie noch nicht geladen. Daten bleiben lokal.";
    public string HistoryResult {get=>_historyResult;private set{_historyResult=value;Notify();}}
    public string HistoryDatabasePath=>_history.DatabasePath;
    public string BackupPath {get;set;}=DesktopFiles.DefaultPath("OBDetektiv-backup.db");
    public string RestorePath {get;set;}=DesktopFiles.DefaultPath("OBDetektiv-restored.db");
    public ICommand HistoryBackupCommand{get;private set;}=null!;
    public ICommand HistoryVerifyBackupCommand{get;private set;}=null!;
    public ICommand HistoryRestoreCommand{get;private set;}=null!;
    public ICommand HistoryRefreshCommand{get;private set;}=null!;
    public ICommand HistoryAddVehicleCommand{get;private set;}=null!;
    public ICommand HistorySaveTelemetryCommand{get;private set;}=null!;
    public ICommand HistorySaveCruiseCommand{get;private set;}=null!;
    public ICommand HistorySaveFaultCommand{get;private set;}=null!;
    public ICommand HistoryImportCommand{get;private set;}=null!;
    public ICommand HistoryMaintenanceCommand{get;private set;}=null!;
    public ICommand HistoryShowCommand{get;private set;}=null!;
    public ICommand HistoryCompareCommand{get;private set;}=null!;
    public ICommand HistoryReferencePlanCommand{get;private set;}=null!;
    public ICommand HistoryExportCommand{get;private set;}=null!;
    public ICommand HistoryShareCommand{get;private set;}=null!;
    public ICommand HistoryDeleteCommand{get;private set;}=null!;
    private string VehicleId()=>HistoryVehicle?.Id??throw new InvalidOperationException("Fahrzeugprofil auswählen.");
    private string EntryId()=>HistoryEntry?.Id??throw new InvalidOperationException("Sitzung auswählen.");
    private int? Mileage()=>string.IsNullOrWhiteSpace(HistoryMileage)?null:int.Parse(HistoryMileage,System.Globalization.CultureInfo.InvariantCulture);
    private void HistoryAction(Func<object> f)
    {
        try
        {
            HistoryResult=f() switch
            {
                HistoryComparison {Result:ModuleHistoryResult modules}=>ModuleHistory.Summary(modules),
                ArchivedReferencePlan plan=>$"{plan.Tool} {plan.ToolVersion} · Profil {plan.VehicleProfileId}\n"+
                    $"Erfassungskontext: {plan.CaptureContext??"unbekannt"}\n"+ReferenceScanPlan.Summary(plan.Plan),
                var result=>ReportJson.Serialize(result)
            };
        }
        catch(Exception ex){HistoryResult="Fehler: "+ex.Message;}
    }
    private void RefreshEntries(){try{HistoryEntry=null;HistoryAfter=null;ConfirmHistoryDelete=false;ConfirmHistoryReference=false;Notify(nameof(HistoryReferenceTarget));HistoryEntries=HistoryVehicle is null?[]:_history.Entries(HistoryVehicle.Id);}catch(Exception ex){HistoryEntries=[];HistoryResult="Fehler: "+ex.Message;}}
    private void LoadInitialHistory()
    {
        if (!File.Exists(_history.DatabasePath)) return;
        // No profile is selected at launch. Reassigning null here would reload
        // the entire garage a second time and reset the active visit's UI.
        HistoryAction(() =>
        {
            LoadProfiles();
            RefreshSavedVisits();
            return HistoryCounts();
        });
    }

    private object HistoryCounts() => new { profiles = HistoryVehicles.Count, entries = HistoryEntries.Count };

    private void ReloadHistory(string? selected = null)
    {
        if (HardwareBusy) return;
        var id = selected ?? HistoryVehicle?.Id;
        LoadProfiles();
        HistoryVehicle = HistoryVehicles.FirstOrDefault(x => x.Id == id);
    }

    private void LoadProfiles()
    {
        _refreshingProfiles = true;
        try { HistoryVehicles = _history.Vehicles(); }
        catch (Exception ex)
        {
            VisitStorageMessage = "Fahrzeugprofile nicht verfügbar · " + ex.Message;
            throw;
        }
        finally { _refreshingProfiles = false; }
    }
    private HistoryItem Added(HistoryItem item){RefreshEntries();HistoryEntry=HistoryEntries.FirstOrDefault(x=>x.Id==item.Id);return item;}
    private void InitializeHistory(){
        HistoryBackupCommand=new ActionCommand(_=>HistoryAction(()=>HistoryBackup.Copy(_history.DatabasePath,BackupPath)));
        HistoryVerifyBackupCommand=new ActionCommand(_=>HistoryAction(()=>HistoryBackup.Verify(BackupPath)));
        HistoryRestoreCommand=new ActionCommand(_=>HistoryAction(()=>HistoryBackup.Copy(BackupPath,RestorePath)));
        HistoryRefreshCommand = new ActionCommand(_ => HistoryAction(() => { ReloadHistory(); return HistoryCounts(); }));
        HistoryAddVehicleCommand=new ActionCommand(_=>HistoryAction(()=>{var p=_history.AddVehicle(VehicleLabel,VehicleModel,VehicleEngine,int.Parse(VehicleYear),VehicleTransmission);ReloadHistory(p.Id);return p;}));
        HistorySaveTelemetryCommand=new ActionCommand(_=>HistoryAction(()=>Added(_history.Add(VehicleId(),"telemetry",ReportJson.Serialize(_recording??throw new InvalidOperationException("Keine Messwerte.")),HistoryTitle,Mileage()))));
        HistorySaveCruiseCommand=new ActionCommand(_=>HistoryAction(()=>Added(_history.Add(VehicleId(),"cruise",ReportJson.Serialize(_session.Report()),HistoryTitle,Mileage()))));
        HistoryImportCommand=new ActionCommand(_=>HistoryAction(()=>
        {
            if(!HistoryReferenceImport)
                return Added(_history.Import(VehicleId(),HistoryKind,HistoryInputPath,HistoryTitle,Mileage(),string.IsNullOrWhiteSpace(HistoryCaptured)?null:HistoryStore.ParseCapture(HistoryCaptured)));
            if(!ConfirmHistoryReference)throw new InvalidOperationException("Erfassungszeit und Fahrzeugzuordnung ausdrücklich bestätigen.");
            ConfirmHistoryReference=false;
            return Added(_history.ImportReference(VehicleId(),HistoryInputPath,HistoryReferenceContext,HistoryTitle,Mileage()));
        }));
        HistorySaveFaultCommand=new ActionCommand(_=>HistoryAction(()=>Added(_history.Add(VehicleId(),"faults",ReportJson.Serialize(_lastFaultReport??throw new InvalidOperationException("Keine aktuelle gültige Mode-03-Antwort.")),HistoryTitle,Mileage(),_lastFaultCaptured))));
        HistoryMaintenanceCommand=new ActionCommand(_=>HistoryAction(()=>Added(_history.Maintenance(VehicleId(),MaintenanceText,HistoryTitle,Mileage()))));
        HistoryShowCommand=new ActionCommand(_=>HistoryAction(()=>
        {
            var entry=_history.Get(EntryId());
            return entry.Item.Kind==HistoryStore.ReferenceKind?new {entry.Item,Capture=ReferenceScans.Parse(entry.Payload)}:entry;
        }));
        HistoryCompareCommand=new ActionCommand(_=>HistoryAction(()=>_history.Compare(EntryId(),HistoryAfter?.Id??throw new InvalidOperationException("Spätere Sitzung auswählen."),HistoryMetric)));
        HistoryReferencePlanCommand=new ActionCommand(_=>HistoryAction(()=>_history.ReviewReferencePlan(EntryId(),HistoryReferenceTopic)));
        HistoryExportCommand=new ActionCommand(_=>HistoryAction(()=>{var entry=_history.Get(EntryId());HistoryStore.WriteNew(DesktopFiles.PrepareExport(HistoryOutputPath),entry.Payload);return new{path=HistoryOutputPath,privacy="private-raw-data"};}));
        HistoryShareCommand=new ActionCommand(_=>HistoryAction(()=>{var summary=_history.ShareSummary(EntryId());HistoryStore.WriteNew(DesktopFiles.PrepareExport(HistoryOutputPath),ReportJson.Serialize(summary));return new{path=HistoryOutputPath,privacy="allowlisted-summary-review-before-sharing"};}));
        HistoryDeleteCommand=new ActionCommand(_=>HistoryAction(()=>{if(!ConfirmHistoryDelete)throw new InvalidOperationException("Löschung ausdrücklich bestätigen.");ConfirmHistoryDelete=false;var deleted=_history.DeleteEntry(EntryId());RefreshEntries();return new{deleted};}));
    }
}
