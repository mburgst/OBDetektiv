using OBDetektiv.Core;
using System.Globalization;
using System.Windows.Input;
namespace OBDetektiv.Desktop;

public record MeasurementPlotRow(string Title,string Summary,string CursorSummary,MeasurementPlotData Chart);
public sealed partial class MainViewModel
{
    private TelemetryRecording? _measurementSnapshot;
    private readonly List<MeasurementMarker> _measurementMarkers=[];
    private MeasurementReview? _measurementReview;
    private IReadOnlyList<MeasurementPlotRow> _measurementRows=[];
    private string _measurementStatus="Keine Aufzeichnung übernommen.";
    private int _measurementZoom;
    private double _measurementPan,_measurementA,_measurementB=100;
    private readonly int[] _measurementMetrics=[2,4,8,0];
    private string _measurementReference="",_measurementNote="";
    public string[] MeasurementMetricOptions {get;}=["— Aus —",..ObdMode01.Pids.Select(p=>p.Label+" ("+p.Unit+")")];
    public string[] MeasurementZoomOptions {get;}=["1×","2×","5×","10×"];
    public int MeasurementMetric1{get=>_measurementMetrics[0];set=>SetMeasurementMetric(0,value);}
    public int MeasurementMetric2{get=>_measurementMetrics[1];set=>SetMeasurementMetric(1,value);}
    public int MeasurementMetric3{get=>_measurementMetrics[2];set=>SetMeasurementMetric(2,value);}
    public int MeasurementMetric4{get=>_measurementMetrics[3];set=>SetMeasurementMetric(3,value);}
    public int MeasurementZoom{get=>_measurementZoom;set{if(value<0||value>3||value==_measurementZoom)return;_measurementZoom=value;Notify();RefreshMeasurement();}}
    public double MeasurementPan{get=>_measurementPan;set=>SetMeasurementPosition(ref _measurementPan,value,nameof(MeasurementPan));}
    public double MeasurementA{get=>_measurementA;set=>SetMeasurementPosition(ref _measurementA,value,nameof(MeasurementA));}
    public double MeasurementB{get=>_measurementB;set=>SetMeasurementPosition(ref _measurementB,value,nameof(MeasurementB));}
    public string MeasurementReference{get=>_measurementReference;set{if(_measurementReference==value)return;_measurementReference=value??"";Notify();RefreshMeasurement();}}
    public string MeasurementNote{get=>_measurementNote;set{_measurementNote=value??"";Notify();}}
    public string MeasurementStatus=>_measurementStatus;
    public string MeasurementSource=>_measurementSnapshot is null?"Keine Daten":$"Offline · {_measurementSnapshot.Source} · {_measurementSnapshot.Frames.Count} Messrahmen · Herkunft nicht unabhängig geprüft";
    public string MeasurementWindowText=>_measurementReview is not {} r?"Keine gültige Auswahl":$"Rahmen {r.First}–{r.Last} (0-basiert) · {r.Start:O} bis {r.End:O} · A {r.Tracks[0].A.CapturedAt:HH:mm:ss.fff} / B {r.Tracks[0].B.CapturedAt:HH:mm:ss.fff} · Δt B−A {r.CursorDeltaSeconds:F3} s"+(r.Start==r.End?" · Gleiche Zeitstempel: Darstellung nach Rahmenindex.":"");
    public IReadOnlyList<MeasurementPlotRow> MeasurementRows=>_measurementRows;
    public IReadOnlyList<string> MeasurementMarkerRows=>_measurementMarkers.OrderBy(m=>m.Frame).Select(m=>$"#{m.Frame}: {m.Label}").ToArray();
    public ICommand MeasurementUseRecordingCommand{get;private set;}=null!;
    public ICommand MeasurementDemoCommand{get;private set;}=null!;
    public ICommand MeasurementAddMarkerCommand{get;private set;}=null!;
    public ICommand MeasurementClearMarkersCommand{get;private set;}=null!;
    private void InitializeMeasurementWorkspace()
    {
        MeasurementUseRecordingCommand=new ActionCommand(_=>{
            if(_recording is null||VisibleFrames.Count==0){MeasurementFileStatus("Zuerst eine Aufzeichnung im Live-Datenbereich laden oder erstellen.");return;}
            try{ImportMeasurement(_recording with{Frames=VisibleFrames.ToArray()});}catch(Exception ex){MeasurementFileStatus(ex.Message);}
        });
        MeasurementDemoCommand=new ActionCommand(_=>ImportMeasurement(Telemetry.MakeDemo(601,true)));
        MeasurementAddMarkerCommand=new ActionCommand(_=>{
            if(_measurementReview is not {} r){MeasurementFileStatus("Keine gültige Cursorposition.");return;}
            var label=MeasurementNote.Trim();
            if(label.Length is <1 or >100||label.Any(char.IsControl)||_measurementMarkers.Count>=MeasurementWorkbench.MaxMarkers){MeasurementFileStatus("Markierung: 1–100 Zeichen, maximal 100 Ereignisse.");return;}
            _measurementMarkers.Add(new(r.Tracks[0].A.Frame,label));MeasurementNote="";RefreshMeasurement();
        });
        MeasurementClearMarkersCommand=new ActionCommand(_=>{_measurementMarkers.Clear();RefreshMeasurement();});
    }
    public void ImportMeasurement(TelemetryRecording recording)
    {
        MeasurementWorkbench.ValidateRecording(recording);
        // Independent, stable snapshot of the currently exposed recording, not live replay updates.
        _measurementSnapshot=recording with{Frames=recording.Frames.ToArray()};
        InvalidateEventReview();InvalidateSeries();
        _measurementMarkers.Clear();_measurementZoom=0;_measurementPan=0;_measurementA=0;_measurementB=100;_measurementReference="";_measurementNote="";
        foreach(var n in new[]{nameof(MeasurementSource),nameof(MeasurementZoom),nameof(MeasurementPan),nameof(MeasurementA),nameof(MeasurementB),nameof(MeasurementReference),nameof(MeasurementNote)})Notify(n);
        RefreshMeasurement();
    }
    public SavedMeasurementWorkspace ExportWorkspace()
    {
        var recording=_measurementSnapshot??throw new InvalidOperationException("Keine Aufzeichnung.");
        var review=ExportMeasurement();
        return new("autodiag.measurement-workspace.v1",recording,review.Tracks.Select(t=>t.Id).ToArray(),new[]{1,2,5,10}[_measurementZoom],_measurementPan,_measurementA,_measurementB,review.Tracks[0].ManualReference,_measurementMarkers.ToArray());
    }
    public void ImportWorkspace(SavedMeasurementWorkspace w)
    {
        _=MeasurementWorkspaces.Review(w);
        _measurementSnapshot=w.Recording with{Frames=w.Recording.Frames.ToArray()};
        InvalidateEventReview();InvalidateSeries();
        _measurementMarkers.Clear();_measurementMarkers.AddRange(w.Markers??[]);
        Array.Clear(_measurementMetrics);
        for(int i=0;i<w.Metrics.Count;i++)_measurementMetrics[i]=Array.FindIndex(ObdMode01.Pids.ToArray(),p=>p.Key==w.Metrics[i])+1;
        _measurementZoom=Array.IndexOf(new[]{1,2,5,10},w.Zoom);_measurementPan=w.Pan;_measurementA=w.CursorA;_measurementB=w.CursorB;
        _measurementReference=w.ManualReference?.ToString("R",CultureInfo.CurrentCulture)??"";_measurementNote="";
        foreach(var n in new[]{nameof(MeasurementSource),nameof(MeasurementMetric1),nameof(MeasurementMetric2),nameof(MeasurementMetric3),nameof(MeasurementMetric4),nameof(MeasurementZoom),nameof(MeasurementPan),nameof(MeasurementA),nameof(MeasurementB),nameof(MeasurementReference),nameof(MeasurementNote)})Notify(n);
        RefreshMeasurement();
    }
    public MeasurementReview ExportMeasurement()=>_measurementReview??throw new InvalidOperationException("Keine gültige Messwertauswertung.");
    public void MeasurementFileStatus(string value){_measurementStatus=value;Notify(nameof(MeasurementStatus));}
    private void SetMeasurementMetric(int slot,int value)
    {
        if(value<0||value>=MeasurementMetricOptions.Length||value==_measurementMetrics[slot])return;
        int oldPrimary=_measurementMetrics.FirstOrDefault(i=>i>0);
        _measurementMetrics[slot]=value;
        if(oldPrimary!=_measurementMetrics.FirstOrDefault(i=>i>0)){_measurementReference="";Notify(nameof(MeasurementReference));}
        Notify("MeasurementMetric"+(slot+1));InvalidateSeries();RefreshMeasurement();
    }
    private void SetMeasurementPosition(ref double field,double value,string name){if(!double.IsFinite(value)||value<0||value>100||field==value)return;field=value;Notify(name);RefreshMeasurement();}
    private static string Number(double? value)=>value is double n?n.ToString("0.###",CultureInfo.CurrentCulture):"—";
    private void RefreshMeasurement()
    {
        _measurementReview=null;_measurementRows=[];
        try
        {
            if(_measurementSnapshot is not {} rec)throw new InvalidOperationException("Keine Aufzeichnung übernommen.");
            var (first,last)=MeasurementWorkbench.Window(rec.Frames.Count,new[]{1,2,5,10}[_measurementZoom],_measurementPan);
            var a=MeasurementWorkbench.CursorIndex(first,last,_measurementA);var b=MeasurementWorkbench.CursorIndex(first,last,_measurementB);
            double? reference=null;
            if(!string.IsNullOrWhiteSpace(MeasurementReference)){
                if(!double.TryParse(MeasurementReference,NumberStyles.Float,CultureInfo.CurrentCulture,out var number)&&!double.TryParse(MeasurementReference,NumberStyles.Float,CultureInfo.InvariantCulture,out number))throw new InvalidDataException("Referenzwert ist keine Zahl.");
                reference=number;
            }
            var keys=_measurementMetrics.Where(i=>i>0).Select(i=>Metrics[i-1].Key).ToArray();
            var review=MeasurementWorkbench.Review(rec,new(first,last,a,b,keys,reference,_measurementMarkers));
            _measurementReview=review;
            _measurementRows=review.Tracks.Select(t=>new MeasurementPlotRow(t.Label+" · "+t.Unit,
                $"Min {Number(t.Statistics.Minimum)} · Max {Number(t.Statistics.Maximum)} · Ø {Number(t.Statistics.Mean)} · {t.Statistics.Available}/{t.Statistics.Frames} Werte",
                $"A #{t.A.Frame}: {Number(t.A.Value)} ({t.A.Quality}) · B #{t.B.Frame}: {Number(t.B.Value)} ({t.B.Quality}) · Δ B−A {Number(t.Delta)} {t.Unit}"+(t.ManualReference is null?"":$" · Manuelle Referenz {Number(t.ManualReference)} · A−Ref {Number(t.ReferenceDeviationA)} · B−Ref {Number(t.ReferenceDeviationB)}"),new(rec.Frames,review,t))).ToArray();
            MeasurementFileStatus(review.Limitation);
        }
        catch(Exception ex){MeasurementFileStatus(ex.Message);}
        foreach(var name in new[]{nameof(MeasurementRows),nameof(InstrumentTiles),nameof(MeasurementWindowText),nameof(MeasurementMarkerRows)})Notify(name);
    }
}
