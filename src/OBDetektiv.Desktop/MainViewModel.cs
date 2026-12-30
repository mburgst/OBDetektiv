using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using OBDetektiv.Core;
using OBDetektiv.J2534;
namespace OBDetektiv.Desktop;
public sealed class ActionCommand(Action<object?> action):ICommand
{
    public event EventHandler? CanExecuteChanged {add{} remove{}}
    public bool CanExecute(object? parameter)=>true;
    public void Execute(object? parameter)=>action(parameter);
}
public record ResultRow(string Label,string Values,string Status,IBrush Color);
public sealed partial class MainViewModel:INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new(name));
    // Pages for experts and development; hidden in the simple view. Navigating to one switches the expert view on.
    public static readonly IReadOnlySet<int> ExpertPages=new HashSet<int>{1,7,8,9,11,12,13,15,16,17,18};
    private int _page;
    public int Page
    {
        get => _page;
        set
        {
            if (value < 0 || value >= PageCount || _page == value) return;
            if (!ExpertMode && ExpertPages.Contains(value)) ExpertMode = true;
            _page = value;
            ElmConsent = false;
            ConfirmHardware = false;
            ConfirmStationary = false;
            LogConfirmed = false;
            Notify();
            if (value == 2) StandHistory.Enter();
        }
    }
    private int _scenarioIndex=1;public int ScenarioIndex{get=>_scenarioIndex;set{if(value<0||value>3||value==_scenarioIndex)return;_scenarioIndex=value;Notify();Reset();}}
    private CruiseSession _session=new(Scenario.ResumeFault);
    public string[] Scenarios {get;}=["Alle Signale OK (Demo)","RESUME ohne Reaktion (Demo)","Bremssignal dauerhaft aktiv (Demo)","Keine Daten (Demo)"];
    public IReadOnlyList<ModuleCandidate> Modules=>VehicleCatalog.Q5;
    public IReadOnlyList<Fault> Faults=>Demo.Faults(_session.Scenario);
    public string FaultSummary=>Faults.Count==0?"Keine künstlichen Fehlercodes in diesem Szenario.":$"{Faults.Count} synthetische Hinweise";
    public int Progress=>_session.Results.Count(x=>x.Observation!=Observation.NotTested);
    public string ProgressText=>$"{Progress} / {CruiseSession.Steps.Count}";
    public string CurrentInstruction=>Progress>=CruiseSession.Steps.Count?"Demo-Prüfung abgeschlossen":CruiseSession.Steps[Progress].Instruction;
    public IReadOnlyList<ResultRow> Rows=>_session.Results.Select(x=>new ResultRow(x.Label,$"{Format(x.Before)} → {Format(x.During)}",x.Observation switch{Observation.Changed=>"Signalwechsel",Observation.NoChange=>"Keine Änderung",Observation.Missing=>"Keine Daten",_=>"Nicht geprüft"},Brush.Parse(x.Observation switch{Observation.Changed=>"#22865A",Observation.NoChange=>"#E05252",Observation.Missing=>"#CF9231",_=>"#8391A2"}))).ToArray();
    private static string Format(bool? v)=>v is null?"–":v.Value?"1":"0";
    public string Findings=>string.Join("\n",_session.Report().Findings);
    private IReadOnlyList<Driver> _driverList=[];public IReadOnlyList<Driver> DriverList{get=>_driverList;private set{_driverList=value;Notify();}}
    private string _driverStatus="Noch nicht gesucht.";public string DriverStatus{get=>_driverStatus;private set{_driverStatus=value;Notify();}}
    private string _reportPath=DesktopFiles.DefaultPath("OBDetektiv-demo.json");public string ReportPath{get=>_reportPath;set{_reportPath=value;Notify();}}
    private string? _reportText;
    public string ReportText
    {
        get => _reportText ??= ReportJson.Serialize(_session.Report());
        private set { _reportText = value; Notify(); }
    }
    private string _reportStatus="Aktuelle Simulation";public string ReportStatus{get=>_reportStatus;private set{_reportStatus=value;Notify();}}
    public string Footer=>"Tempomat: Simulation · Hardware und Aufzeichnungen getrennt";
    public ICommand NavigateCommand{get;} public ICommand ThemeCommand{get;} public ICommand ResetCommand{get;} public ICommand NextCommand{get;} public ICommand AllCommand{get;} public ICommand DriversCommand{get;} public ICommand SaveCommand{get;} public ICommand LoadCommand{get;} public ICommand RefreshReportCommand{get;}
    private readonly IDesktopWorker _worker;
    public MainViewModel() : this(new DesktopWorker()) { }

    internal MainViewModel(IDesktopWorker worker)
    {
        _worker = worker ?? throw new ArgumentNullException(nameof(worker));
        StandHistory = new(_history);
        InitializeVisitCommands();
        NavigateCommand=new ActionCommand(p=>{if(int.TryParse(p?.ToString(),out var i))Page=i;});
        ThemeCommand=new ActionCommand(_=>ThemeIndex=Application.Current?.ActualThemeVariant==ThemeVariant.Dark?1:0);
        ResetCommand=new ActionCommand(_=>Reset());NextCommand=new ActionCommand(_=>{if(Progress<CruiseSession.Steps.Count)_session.Capture(CruiseSession.Steps[Progress].Id);Update();});
        AllCommand=new ActionCommand(_=>{foreach(var step in CruiseSession.Steps)_session.Capture(step.Id);Update();});
        DriversCommand = new ActionCommand(_ =>
        {
            if (HardwareBusy) return;
            try
            {
                var scan = _worker.DiscoverDrivers();
                DriverList = scan.Entries;
                DriverStatus = scan.Supported
                    ? $"{DriverList.Count} registrierte J2534-Einträge (nicht zwingend angeschlossen)."
                    : "Treibererkennung nur unter Windows.";
            }
            catch (Exception ex) { DriverList = []; DriverStatus = ex.Message; }
            SelectedDriver = null;
            ConfirmHardware = false;
        });
        SaveCommand=new ActionCommand(_=>{try{DiagnosticDossier.SaveNewText(DesktopFiles.PrepareExport(ReportPath), ReportJson.Serialize(_session.Report()));RefreshReport();ReportStatus="Demo-Bericht gespeichert: "+ReportPath;}catch(Exception ex){ReportStatus="Fehler: "+ex.Message;}});
        LoadCommand=new ActionCommand(_=>{try{ReportText=ReportJson.Serialize(ReportJson.Load(ReportPath));ReportStatus="Replay: importierter Demo-Bericht, aktuelle Sitzung unverändert.";}catch(Exception ex){ReportStatus="Fehler: "+ex.Message;}});
        RefreshReportCommand = new ActionCommand(_ => RefreshReport());
        InitializeWorkbench();
        InitializeDiagnostics();
        InitializeHardwareDiagnostics();
        InitializeUds();
        InitializeComparison();
        InitializeOfflineTools();
        InitializeHistory();
        InitializeAdaptive();
        InitializeLegacy();
        InitializeRouteTrace();
        InitializeInventory();
        InitializeDigital();
        InitializePreferences();
        InitializeMeasurementWorkspace();
        InitializeInstruments();
        InitializeFaultCase();
        InitializeDossier();
        InitializeVirtualLab();
        InitializeNavigation();
        InitializeCorrelation();
        InitializeTelemetryLab();
        InitializeRecorder();
        LoadInitialHistory();
    }
    private void Reset(){_session=new((Scenario)ScenarioIndex);Update();}
    private void Update(){foreach(var n in new[]{nameof(Progress),nameof(ProgressText),nameof(CurrentInstruction),nameof(Rows),nameof(Findings),nameof(Faults),nameof(FaultSummary),nameof(FilteredFaults),nameof(FaultFilterStatus),nameof(AssessmentText)})Notify(n);RefreshReport();}
    private void RefreshReport(){ReportText=ReportJson.Serialize(_session.Report());ReportStatus="Aktuelle Simulation";}
}
