namespace OBDetektiv.Core;

public record InstrumentProfile(string Id,string Title,IReadOnlyList<string> Metrics);
public record SampleRun(int FirstFrame,int LastFrame,int Samples,double SpanSeconds,double Value);
public record SeriesJump(int FromFrame,int ToFrame,double Delta,double Seconds,double RatePerSecond);
public record TimeSeriesTrack(string Id,string Unit,int Available,int Missing,int DuplicateTimePairs,int GapPairs,
    int ComparablePairs,int ConstantRunCount,IReadOnlyList<SampleRun> ConstantRuns,SeriesJump? LargestAbsoluteJump);
public record TimeSeriesReview(string Schema,string Source,int TotalFrames,double MaxGapSeconds,double MinimumConstantSeconds,
    IReadOnlyList<TimeSeriesTrack> Tracks,string Limitation);

/// <summary>Descriptive offline analysis of actual observations only; no interpolation or fault verdicts.</summary>
public static class TimeSeriesDiagnostics
{
    public const int MaxReportedRuns=100;
    public static IReadOnlyList<InstrumentProfile> Profiles {get;}=Array.AsReadOnly(new InstrumentProfile[]{
        new("cooling","Kühlsystem",Array.AsReadOnly(new[]{"coolant","rpm","speed","load"})),
        new("electrical","Bordnetz",Array.AsReadOnly(new[]{"voltage","rpm","load"})),
        new("air","Luft / Ladedruck",Array.AsReadOnly(new[]{"map","maf","rpm","load"})),
        new("consumption","Verbrauch / Betrieb",Array.AsReadOnly(new[]{"coolant","maf","speed","load"}))});
    public static TimeSeriesReview Review(TelemetryRecording recording,IReadOnlyList<string> metrics,double maxGapSeconds=5,double minimumConstantSeconds=10)
    {
        MeasurementWorkbench.ValidateRecording(recording);
        if(metrics is null||metrics.Count is <1 or >8||metrics.Distinct(StringComparer.Ordinal).Count()!=metrics.Count||metrics.Any(id=>!ObdMode01.Pids.Any(p=>p.Key==id)))
            throw new InvalidDataException("Ein bis acht unterschiedliche bekannte Messgrößen erforderlich.");
        if(!double.IsFinite(maxGapSeconds)||maxGapSeconds<=0||maxGapSeconds>3600||!double.IsFinite(minimumConstantSeconds)||minimumConstantSeconds<=0||minimumConstantSeconds>86400)
            throw new InvalidDataException("Ungültige Zeitgrenzen.");
        var tracks=metrics.Select(id=>Analyze(recording.Frames,id,maxGapSeconds,minimumConstantSeconds)).ToArray();
        return new("autodiag.time-series.v1",recording.Source,recording.Frames.Count,maxGapSeconds,minimumConstantSeconds,tracks,
            "Deskriptive Offline-Auswertung. Konstante Stichproben sind kein Nachweis eines eingefrorenen Sensors; Quantisierung und normale Betriebszustände sind möglich. Sprünge und Raten gelten nur zwischen benachbarten gültigen Rahmen mit positivem Zeitabstand innerhalb der Gap-Grenze. Keine Interpolation, keine Kausalität, keine OEM-Grenzwerte. Zeitabstände können sequenzielle Abfragen enthalten.");
    }
    internal static bool ComparableInterval(double seconds, double maxGap) => seconds > 0 && seconds <= maxGap;

    internal static SeriesJump? LargestJump(SeriesJump? largest, int index, double delta, double seconds)
    {
        double rate = delta / seconds;
        if (!double.IsFinite(rate) || largest != null && Math.Abs(delta) <= Math.Abs(largest.Delta)) return largest;
        return new(index - 1, index, delta, seconds, rate);
    }

    private static TimeSeriesTrack Analyze(IReadOnlyList<TelemetryFrame> frames,string id,double maxGap,double minSpan)
    {
        int available=0,duplicates=0,gaps=0,pairs=0,runCount=0,first=-1,last=-1;
        double runValue=0;
        double? previous=null;
        SeriesJump? largest=null;
        var runs=new List<SampleRun>();
        void CloseRun()
        {
            if(first>=0&&last>first){double span=(frames[last].CapturedAt-frames[first].CapturedAt).TotalSeconds;
                if(span>=minSpan){runCount++;if(runs.Count<MaxReportedRuns)runs.Add(new(first,last,last-first+1,span,runValue));}}
            first=last=-1;
        }
        for(int i=0;i<frames.Count;i++)
        {
            double? current=ObservationCoverage.RequireColumn(frames[i],id).Value;
            if(current.HasValue)available++;
            double dt=i==0?0:(frames[i].CapturedAt-frames[i-1].CapturedAt).TotalSeconds;
            if(i>0){if(dt==0)duplicates++;else if(dt>maxGap)gaps++;}
            bool comparable=i>0&&ComparableInterval(dt,maxGap)&&previous.HasValue&&current.HasValue;
            if(comparable)
            {
                pairs++;
                largest=LargestJump(largest,i,current!.Value-previous!.Value,dt);
            }
            // Duplicate timestamps, missing samples and long gaps terminate continuity.
            if(current is not double v){CloseRun();}
            else if(comparable&&first>=0&&v==runValue){last=i;}
            else {CloseRun();first=last=i;runValue=v;}
            previous=current;
        }
        CloseRun();
        return new(id,ObdMode01.Pids.Single(p=>p.Key==id).Unit,available,frames.Count-available,duplicates,gaps,pairs,runCount,runs.ToArray(),largest);
    }
}
