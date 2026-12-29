using OBDetektiv.Core;
using System.Windows.Input;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private int _secondaryMetricIndex=3;
    private int _windowIndex=0;
    public string[] PlotWindows { get; }=["Gesamt", "Letzte 60 s", "Letzte 300 s", "Letzte 900 s"];
    public int PlotWindowIndex { get=>_windowIndex;set{if(value<0||value>=PlotWindows.Length)return;_windowIndex=value;Notify();RefreshComparison();} }
    public int SecondaryMetricIndex { get=>_secondaryMetricIndex;set{if(value<0||value>=Metrics.Count)return;_secondaryMetricIndex=value;Notify();RefreshComparison();} }
    public string SecondaryMetricKey=>Metrics[SecondaryMetricIndex].Key;
    private IReadOnlyList<TelemetryFrame> _plotFrames=[];
    public IReadOnlyList<TelemetryFrame> PlotFrames=>_plotFrames;
    public string PrimaryPlotSummary=>FormatSeries(TelemetryComparison.Describe(PlotFrames,MetricKey));
    public string SecondaryPlotSummary=>FormatSeries(TelemetryComparison.Describe(PlotFrames,SecondaryMetricKey));
    private static string Num(double? v)=>v is not {} x?"—":x.ToString(Math.Abs(x)>=100?"0":Math.Abs(x)>=10?"0.#":"0.##",System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
    internal static string FormatSeries(SeriesStatistics s)=>s.Available==0?$"Keine Werte · 0/{s.Frames}":$"Min {Num(s.Minimum)} · Max {Num(s.Maximum)} · Ø {Num(s.Mean)} · zuletzt {Num(s.Last)} {s.Unit} · {s.Available} von {s.Frames} Werten";
    public string PlotTimeSummary=>PlotFrames.Count==0?"Keine Zeitachse":$"Gemeinsame Zeitachse: {PlotFrames[0].CapturedAt:HH:mm:ss} – {PlotFrames[^1].CapturedAt:HH:mm:ss} ({(PlotFrames[^1].CapturedAt-PlotFrames[0].CapturedAt).TotalSeconds:F1} s)";
    private string _presetPath=DesktopFiles.DefaultPath("OBDetektiv-plot-preset.json");
    private string _presetStatus="Favoriten enthalten ausschließlich Diagrammeinstellungen, keine Fahrzeugdaten.";
    public string PresetPath{get=>_presetPath;set{_presetPath=value;Notify();}}
    public string PresetStatus{get=>_presetStatus;private set{_presetStatus=value;Notify();}}
    public ICommand SavePresetCommand{get;private set;}=null!;
    public ICommand RestorePresetCommand{get;private set;}=null!;
    public ICommand CoolingPresetCommand {get;private set;}=null!;
    public ICommand BatteryPresetCommand {get;private set;}=null!;
    public ICommand LoadPresetCommand {get;private set;}=null!;
    private void InitializeComparison(){
        CoolingPresetCommand=new ActionCommand(_=>SetPair("coolant","rpm"));
        BatteryPresetCommand=new ActionCommand(_=>SetPair("voltage","rpm"));
        LoadPresetCommand=new ActionCommand(_=>SetPair("load","maf"));
        SavePresetCommand=new ActionCommand(_=>PresetAction(()=>{PlotPresets.Save(new("autodiag.plot-preset.v1",MetricKey,SecondaryMetricKey,new[]{0,60,300,900}[PlotWindowIndex]),DesktopFiles.PrepareExport(PresetPath));return "Favorit gespeichert.";}));
        RestorePresetCommand=new ActionCommand(_=>PresetAction(()=>{var p=PlotPresets.Load(PresetPath);SetPair(p.Primary,p.Secondary);PlotWindowIndex=Array.IndexOf(new[]{0,60,300,900},p.WindowSeconds);return "Favorit geladen.";}));
    }
    private void PresetAction(Func<string> action){try{PresetStatus=action();}catch(Exception ex){PresetStatus="Fehler: "+ex.Message;}}
    private void SetPair(string a,string b){MetricIndex=Array.FindIndex(Metrics.ToArray(),p=>p.Key==a);SecondaryMetricIndex=Array.FindIndex(Metrics.ToArray(),p=>p.Key==b);}
    private void RefreshComparison(){_plotFrames=TelemetryComparison.Window(VisibleFrames,new[]{0,60,300,900}[PlotWindowIndex]);foreach(var n in new[]{nameof(SecondaryMetricKey),nameof(PlotFrames),nameof(PrimaryPlotSummary),nameof(SecondaryPlotSummary),nameof(PlotTimeSummary)})Notify(n);}
    private string _definitionPath="";
    private string _tracePath="";
    private string _offlineResult="Nur lokale Dateien; kein Fahrzeugzugriff.";
    public string DefinitionPath{get=>_definitionPath;set{_definitionPath=value;Notify();OfflineResult="Eingabe geändert; bitte neu prüfen.";}}
    public string TracePath{get=>_tracePath;set{_tracePath=value;Notify();OfflineResult="Eingabe geändert; bitte neu prüfen.";}}
    public string OfflineResult{get=>_offlineResult;private set{_offlineResult=value;Notify();}}
    public ICommand DefinitionProfilesCommand{get;private set;}=null!;
    public ICommand DefinitionInspectCommand{get;private set;}=null!;
    public ICommand TraceInspectCommand{get;private set;}=null!;
    private void InitializeOfflineTools(){
        DefinitionProfilesCommand=new ActionCommand(_=>OfflineAction(()=>MeasurementDefinitions.Profiles(MeasurementDefinitions.Load(DefinitionPath))));
        DefinitionInspectCommand=new ActionCommand(_=>OfflineAction(()=>MeasurementDefinitions.Load(DefinitionPath)));
        TraceInspectCommand=new ActionCommand(_=>OfflineAction(()=>OfflineUdsTrace.Load(TracePath)));
    }
    private void OfflineAction(Func<object> read){try{OfflineResult=ReportJson.Serialize(read());}catch(Exception ex){OfflineResult="Offline-Prüfung fehlgeschlagen: "+ex.Message;}}
}
