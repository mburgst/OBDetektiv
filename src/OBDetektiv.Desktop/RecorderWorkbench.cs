using OBDetektiv.Core;
using System.Globalization;
using System.Windows.Input;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private TriggerReview? _triggerReview;
    private string _triggerStatus="Keine Triggeranalyse erstellt.";
    private int _triggerMetric=7,_triggerDirection;
    private string _triggerThreshold="12.5",_triggerHysteresis="0.2",_triggerBefore="10",_triggerAfter="10",_triggerGap="5";
    public string[] TriggerMetrics {get;}=ObdMode01.Pids.Select(p=>p.Label+" ("+p.Unit+")").ToArray();
    public string[] TriggerDirections {get;}=["Unter Grenzwert","Über Grenzwert"];
    public int TriggerMetric{get=>_triggerMetric;set{if(value<0||value>=TriggerMetrics.Length||_triggerMetric==value)return;_triggerMetric=value;Notify();InvalidateTriggers();}}
    public int TriggerDirection{get=>_triggerDirection;set{if(value is <0 or >1||_triggerDirection==value)return;_triggerDirection=value;Notify();InvalidateTriggers();}}
    public string TriggerThreshold{get=>_triggerThreshold;set=>SetTriggerText(ref _triggerThreshold,value,nameof(TriggerThreshold));}
    public string TriggerHysteresis{get=>_triggerHysteresis;set=>SetTriggerText(ref _triggerHysteresis,value,nameof(TriggerHysteresis));}
    public string TriggerBefore{get=>_triggerBefore;set=>SetTriggerText(ref _triggerBefore,value,nameof(TriggerBefore));}
    public string TriggerAfter{get=>_triggerAfter;set=>SetTriggerText(ref _triggerAfter,value,nameof(TriggerAfter));}
    public string TriggerGap{get=>_triggerGap;set=>SetTriggerText(ref _triggerGap,value,nameof(TriggerGap));}
    public string TriggerStatus=>_triggerStatus;
    public IReadOnlyList<string> TriggerRows=>_triggerReview?.Windows.Select(w=>$"#{w.TriggerFrame} · {w.TriggerAt:O} · {Number(w.Previous)} → {Number(w.Value)}\nRahmen {w.FirstFrame}–{w.LastFrame}; davor {w.BeforeObservedSeconds:F2}s / danach {w.AfterObservedSeconds:F2}s beobachtet · {(w.FullBefore&&w.FullAfter?"angeforderte Spannen erreicht":"Zeitfenster nicht vollständig abgedeckt")}").ToArray()??[];
    public ICommand AnalyzeTriggersCommand{get;private set;}=null!;
    public ICommand MarkTriggersCommand{get;private set;}=null!;
    public ICommand RecorderDemoCommand{get;private set;}=null!;
    private int _recorderProfile=1;
    public string[] RecorderProfiles{get;}=["Kühlsystem","Bordnetz"];
    public int RecorderProfile{get=>_recorderProfile;set{if(value is <0 or >1||value==_recorderProfile)return;_recorderProfile=value;_recorderSummary="Virtuelle Planung erneut ausführen.";Notify();Notify(nameof(RecorderSummary));}}
    private string _recorderSummary="Noch keine virtuelle Recorderplanung.";
    public string RecorderSummary=>_recorderSummary;
    private void SetTriggerText(ref string field,string value,string name){if(field==value)return;field=value??"";Notify(name);InvalidateTriggers();}
    private void InvalidateTriggers(){_triggerReview=null;_triggerStatus="Triggeranalyse offen; nach Änderung erneut ausführen.";Notify(nameof(TriggerRows));Notify(nameof(TriggerStatus));}
    private static double TriggerNumber(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.CurrentCulture,out var n)||double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)?n:throw new InvalidDataException("Triggerparameter ist keine Zahl.");
    private void InitializeRecorder()
    {
        AnalyzeTriggersCommand=new ActionCommand(_=>{
            InvalidateTriggers();
            try{
                var recording=_measurementSnapshot??throw new InvalidOperationException("Keine Aufzeichnung übernommen.");
                var settings=new TriggerSettings(ObdMode01.Pids[TriggerMetric].Key,TriggerDirection==0?"below":"above",TriggerNumber(TriggerThreshold),TriggerNumber(TriggerHysteresis),TriggerNumber(TriggerBefore),TriggerNumber(TriggerAfter),TriggerNumber(TriggerGap));
                _triggerReview=TriggerCapture.Review(recording,settings);
                _triggerStatus=$"{_triggerReview.Source} · {_triggerReview.TriggerCount} Übertritte · {_triggerReview.OmittedWindows} Fenster ausgelassen · {_triggerReview.MissingFrames} fehlende Werte · {_triggerReview.AmbiguousIntervals} mehrdeutige Intervalle. {_triggerReview.Limitation}";
            }catch(Exception ex){_triggerStatus=ex.Message;}
            Notify(nameof(TriggerRows));Notify(nameof(TriggerStatus));
        });
        MarkTriggersCommand=new ActionCommand(_=>{
            if(_triggerReview is not {} review){_triggerStatus="Zuerst gültige Triggeranalyse erstellen.";Notify(nameof(TriggerStatus));return;}
            int added=0,skipped=0;
            foreach(var w in review.Windows){var label=$"Trigger {review.Settings.Metric} {review.Settings.Direction} {review.Settings.Threshold.ToString("G",CultureInfo.InvariantCulture)}";if(_measurementMarkers.Any(x=>x.Frame==w.TriggerFrame&&x.Label==label))continue;if(_measurementMarkers.Count>=MeasurementWorkbench.MaxMarkers){skipped++;continue;}_measurementMarkers.Add(new(w.TriggerFrame,label));added++;}
            RefreshMeasurement();_triggerStatus+=$" · {added} neue Marker, {skipped} wegen Limit ausgelassen.";Notify(nameof(TriggerStatus));
        });
        RecorderDemoCommand=new ActionCommand(_=>{
            var r=RecorderPlanner.Demo(RecorderProfile==0?"coolant":"battery");
            _recorderSummary=string.Join("\n",r.Metrics.Select(m=>$"{m.Metric}: {m.Selected} virtuelle Auswahlen, {m.SkippedSlots} ausgelassene Slots"))+"\n"+r.Limitation;Notify(nameof(RecorderSummary));
        });
    }
}
