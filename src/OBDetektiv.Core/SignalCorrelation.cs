namespace OBDetektiv.Core;

public sealed record CorrelationMeasure(int Pairs,double? Pearson,string Status);
public sealed record CorrelationPair(string X,string Y,CorrelationMeasure Levels,CorrelationMeasure Rates,int ExcludedLevelFrames,int SkippedRateIntervals);
public sealed record CorrelationReport(string Schema,string Source,int Frames,double MaxGapSeconds,IReadOnlyList<CorrelationPair> Pairs,string Limitation);

/// <summary>Pairwise complete observations only. Never interpolates or infers causal relationships.</summary>
public static class SignalCorrelation
{
    public static CorrelationReport Review(TelemetryRecording recording,IReadOnlyList<string> metrics,double maxGapSeconds=5)
    {
        MeasurementWorkbench.ValidateRecording(recording);
        if(metrics is null||metrics.Count is <2 or >8||metrics.Distinct(StringComparer.Ordinal).Count()!=metrics.Count||metrics.Any(id=>!ObdMode01.Pids.Any(p=>p.Key==id)))
            throw new InvalidDataException("Zwei bis acht verschiedene bekannte Messgrößen erforderlich.");
        if(!double.IsFinite(maxGapSeconds)||maxGapSeconds<=0||maxGapSeconds>3600)throw new InvalidDataException("Ungültige Zeitlückengrenze.");
        int n=recording.Frames.Count,m=metrics.Count;
        var values=new double?[m,n];
        var intervals=new double[n];
        var unique=new bool[n];
        for(int i=0;i<n;i++)
        {
            var frame=recording.Frames[i];
            unique[i]=(i==0||recording.Frames[i-1].CapturedAt!=frame.CapturedAt)&&(i==n-1||recording.Frames[i+1].CapturedAt!=frame.CapturedAt);
            if(i>0)intervals[i]=(frame.CapturedAt-recording.Frames[i-1].CapturedAt).TotalSeconds;
            for(int j=0;j<m;j++)values[j,i]=ObservationCoverage.RequireColumn(frame,metrics[j]).Value;
        }
        var result=new List<CorrelationPair>();
        for(int x=0;x<m;x++)for(int y=x+1;y<m;y++)
        {
            var levels=new Moments();var rates=new Moments();
            for(int i=0;i<n;i++)
            {
                if(!unique[i]||values[x,i] is not double a||values[y,i] is not double b)continue;
                levels.Add(a,b);
                if(i==0||!unique[i-1]||!TimeSeriesDiagnostics.ComparableInterval(intervals[i],maxGapSeconds)||values[x,i-1] is not double pa||values[y,i-1] is not double pb)continue;
                rates.Add((a-pa)/intervals[i],(b-pb)/intervals[i]);
            }
            result.Add(new(metrics[x],metrics[y],levels.Result(),rates.Result(),n-levels.Count,n-1-rates.Count));
        }
        return new("autodiag.correlation.v1",recording.Source,n,maxGapSeconds,result,
            "Deskriptive Pearson-Korrelation von Messrahmen und Änderungsraten. Doppelte Zeitstempel vollständig ausgeschlossen; Raten nur aus benachbarten vollständigen Rahmen innerhalb der Zeitgrenze. Mindestens drei Paare; konstante Reihen liefern keinen Koeffizienten. Keine Interpolation, keine garantierte simultane Abtastung, keine Kausalität oder statistische Signifikanz. Gemeinsame Trends und Betriebsbedingungen können Korrelation erzeugen.");
    }
    internal sealed class Moments
    {
        public int Count{get;private set;}
        private double mx,my,xx,yy,xy;
        public void Add(double x,double y)
        {
            Count++;
            double dx=x-mx,dy=y-my;
            mx+=dx/Count;my+=dy/Count;
            xx+=dx*(x-mx);yy+=dy*(y-my);xy+=dx*(y-my);
        }
        public CorrelationMeasure Result()
        {
            if(Count<3)return new(Count,null,"insufficient-pairs");
            if(xx<=0||yy<=0)return new(Count,null,"constant-or-unresolved");
            double r=(xy/Math.Sqrt(xx))/Math.Sqrt(yy);
            return double.IsFinite(r)?new(Count,Math.Clamp(r,-1,1),"ok"):new(Count,null,"numeric-limit");
        }
    }
}
