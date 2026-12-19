using OBDetektiv.Core;
using System.Globalization;
using System.Windows.Input;
namespace OBDetektiv.Desktop;

public record InstrumentTile(string Label,string Reading,string Quality,string Range);
public sealed partial class MainViewModel
{
    private int _instrumentProfile;
    private TimeSeriesReview? _seriesReview;
    private string _seriesStatus="Keine Zeitreihenanalyse erstellt.",_seriesGap="5",_seriesSpan="10";
    public string[] InstrumentProfiles {get;}=TimeSeriesDiagnostics.Profiles.Select(p=>p.Title).ToArray();
    public int InstrumentProfile{get=>_instrumentProfile;set{if(value<0||value>=InstrumentProfiles.Length||value==_instrumentProfile)return;_instrumentProfile=value;Notify();}}
    public IReadOnlyList<InstrumentTile> InstrumentTiles=>_measurementReview?.Tracks.Select(t=>new InstrumentTile(t.Label,
        t.B.Value is double v?Number(v)+" "+t.Unit:"—",
        $"Cursor B · #{t.B.Frame} · {t.B.CapturedAt:HH:mm:ss.fff} · {t.B.Quality}",
        $"Min {Number(t.Statistics.Minimum)} · Max {Number(t.Statistics.Maximum)} · {t.Statistics.Available}/{t.Statistics.Frames} Werte")).ToArray()??[];
    public string SeriesGap{get=>_seriesGap;set{if(_seriesGap==value)return;_seriesGap=value??"";Notify();InvalidateSeries();}}
    public string SeriesSpan{get=>_seriesSpan;set{if(_seriesSpan==value)return;_seriesSpan=value??"";Notify();InvalidateSeries();}}
    public string SeriesStatus=>_seriesStatus;
    public IReadOnlyList<string> SeriesRows=>_seriesReview?.Tracks.Select(t=>$"{t.Id} · {t.Available} gültig / {t.Missing} fehlen · {t.GapPairs} Zeitlücken · {t.DuplicateTimePairs} gleiche Zeitstempel · {t.ComparablePairs} vergleichbare Nachbarpaare\n{t.ConstantRunCount} konstante Abschnitte (erste {t.ConstantRuns.Count}): "+string.Join(", ",t.ConstantRuns.Take(10).Select(r=>$"#{r.FirstFrame}–{r.LastFrame}: {Number(r.Value)} {t.Unit}, {r.SpanSeconds:F2}s"))+(t.ConstantRuns.Count>10?" …":"")+(t.LargestAbsoluteJump is {} j?$"\nGrößte absolute Änderung: #{j.FromFrame}→{j.ToFrame}: {Number(j.Delta)} {t.Unit} in {j.Seconds:F3}s":"\nKeine vergleichbare Änderung.")).ToArray()??[];
    public ICommand ApplyInstrumentProfileCommand{get;private set;}=null!;
    public ICommand AnalyzeSeriesCommand{get;private set;}=null!;
    private void InitializeInstruments()
    {
        ApplyInstrumentProfileCommand=new ActionCommand(_=>{
            var p=TimeSeriesDiagnostics.Profiles[InstrumentProfile];Array.Clear(_measurementMetrics);
            for(int i=0;i<p.Metrics.Count;i++)_measurementMetrics[i]=Array.FindIndex(ObdMode01.Pids.ToArray(),m=>m.Key==p.Metrics[i])+1;
            _measurementReference="";Notify(nameof(MeasurementReference));
            for(int i=1;i<=4;i++)Notify("MeasurementMetric"+i);
            InvalidateSeries();RefreshMeasurement();
        });
        AnalyzeSeriesCommand=new ActionCommand(_=>{
            InvalidateSeries();
            try{
                var recording=_measurementSnapshot??throw new InvalidOperationException("Keine Aufzeichnung übernommen.");
                double Parse(string text)=>double.TryParse(text,NumberStyles.Float,CultureInfo.CurrentCulture,out var n)||double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out n)?n:throw new InvalidDataException("Zeitgrenze ist keine Zahl.");
                var keys=_measurementMetrics.Where(i=>i>0).Select(i=>Metrics[i-1].Key).ToArray();
                _seriesReview=TimeSeriesDiagnostics.Review(recording,keys,Parse(SeriesGap),Parse(SeriesSpan));
                _seriesStatus=$"{_seriesReview.Source} · gesamte Aufzeichnung ({_seriesReview.TotalFrames} Rahmen) · {_seriesReview.Limitation}";
            }catch(Exception ex){_seriesStatus=ex.Message;}
            Notify(nameof(SeriesRows));Notify(nameof(SeriesStatus));
        });
    }
    private void InvalidateSeries(){InvalidateCorrelation();InvalidateTriggers();_seriesReview=null;_seriesStatus="Zeitreihenanalyse offen; nach Änderung erneut ausführen.";Notify(nameof(SeriesRows));Notify(nameof(SeriesStatus));}
}
