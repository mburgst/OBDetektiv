using OBDetektiv.Core;
using System.Globalization;
using System.Windows.Input;
namespace OBDetektiv.Desktop;

public sealed partial class MainViewModel
{
    private CorrelationReport? _correlation;
    private string _correlationStatus="Keine Korrelationsanalyse erstellt.";
    public string CorrelationStatus=>_correlationStatus;
    public IReadOnlyList<string> CorrelationRows=>_correlation?.Pairs.Select(p=>$"{p.X} ↔ {p.Y}: Niveau {Number(p.Levels.Pearson)} (n={p.Levels.Pairs}, {p.Levels.Status}); Änderungsrate {Number(p.Rates.Pearson)} (n={p.Rates.Pairs}, {p.Rates.Status})\nAusgeschlossene Rahmen: {p.ExcludedLevelFrames} · ausgeschlossene Intervalle: {p.SkippedRateIntervals}").ToArray()??[];
    public ICommand AnalyzeCorrelationCommand{get;private set;}=null!;
    private void InitializeCorrelation()
    {
        AnalyzeCorrelationCommand=new ActionCommand(_=>{
            InvalidateCorrelation();
            try{
                var recording=_measurementSnapshot??throw new InvalidOperationException("Keine Aufzeichnung übernommen.");
                if(!double.TryParse(SeriesGap,NumberStyles.Float,CultureInfo.CurrentCulture,out var gap)&&!double.TryParse(SeriesGap,NumberStyles.Float,CultureInfo.InvariantCulture,out gap))throw new InvalidDataException("Zeitgrenze ist keine Zahl.");
                _correlation=SignalCorrelation.Review(recording,_measurementMetrics.Where(i=>i>0).Select(i=>Metrics[i-1].Key).ToArray(),gap);
                _correlationStatus=$"{_correlation.Source} · gesamte Aufzeichnung ({_correlation.Frames} Rahmen) · {_correlation.Limitation}";
            }catch(Exception ex){_correlationStatus=ex.Message;}
            Notify(nameof(CorrelationRows));Notify(nameof(CorrelationStatus));
        });
    }
    private void InvalidateCorrelation(){_correlation=null;_correlationStatus="Korrelationsanalyse offen; nach Änderung erneut ausführen.";Notify(nameof(CorrelationRows));Notify(nameof(CorrelationStatus));}
}
