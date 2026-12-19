namespace OBDetektiv.Core;

public sealed record TriggerSettings(string Metric,string Direction,double Threshold,double Hysteresis,double BeforeSeconds,double AfterSeconds,double MaximumGapSeconds);
public sealed record TriggerWindow(int TriggerFrame,int FirstFrame,int LastFrame,DateTimeOffset TriggerAt,double Previous,double Value,double BeforeObservedSeconds,double AfterObservedSeconds,bool FullBefore,bool FullAfter);
public sealed record TriggerReview(string Schema,string Source,TriggerSettings Settings,int Frames,int MissingFrames,int AmbiguousIntervals,int TriggerCount,int OmittedWindows,IReadOnlyList<TriggerWindow> Windows,string Limitation);

// Offline crossing detection. A new valid baseline is required after every gap; no interpolation.
public static class TriggerCapture
{
    public const int MaxWindows=100;
    public static TriggerReview Review(TelemetryRecording recording,TriggerSettings settings)
    {
        MeasurementWorkbench.ValidateRecording(recording);
        if(settings is null||!ObdMode01.Pids.Any(p=>p.Key==settings.Metric)||settings.Direction is not ("below" or "above")||
            !double.IsFinite(settings.Threshold)||Math.Abs(settings.Threshold)>MeasurementWorkbench.MaxMagnitude||!double.IsFinite(settings.Hysteresis)||settings.Hysteresis<0||settings.Hysteresis>MeasurementWorkbench.MaxMagnitude||
            !double.IsFinite(settings.BeforeSeconds)||settings.BeforeSeconds<0||settings.BeforeSeconds>3600||!double.IsFinite(settings.AfterSeconds)||settings.AfterSeconds<0||settings.AfterSeconds>3600||
            !double.IsFinite(settings.MaximumGapSeconds)||settings.MaximumGapSeconds<=0||settings.MaximumGapSeconds>3600)
            throw new InvalidDataException("Ungültige Triggerparameter.");
        var frames=recording.Frames;int n=frames.Count;
        var values=new double?[n];var usable=new bool[n];int missing=0,ambiguous=0;
        for(int i=0;i<n;i++)
        {
            values[i]=frames[i].Values.Single(v=>v.Id==settings.Metric).Value;
            if(!values[i].HasValue)missing++;
            bool duplicate=(i>0&&frames[i].CapturedAt==frames[i-1].CapturedAt)||(i+1<n&&frames[i].CapturedAt==frames[i+1].CapturedAt);
            usable[i]=values[i].HasValue&&!duplicate;
            if(i>0){double gap=(frames[i].CapturedAt-frames[i-1].CapturedAt).TotalSeconds;if(gap<=0||gap>settings.MaximumGapSeconds)ambiguous++;}
        }
        bool Connected(int i)=>i>0&&usable[i]&&usable[i-1]&&(frames[i].CapturedAt-frames[i-1].CapturedAt).TotalSeconds<=settings.MaximumGapSeconds;
        var windows=new List<TriggerWindow>();int total=0;bool armed=false;
        bool Rearm(double v)=>settings.Direction=="below"?v>=settings.Threshold+settings.Hysteresis:v<=settings.Threshold-settings.Hysteresis;
        bool Cross(double v)=>settings.Direction=="below"?v<settings.Threshold:v>settings.Threshold;
        for(int i=0;i<n;i++)
        {
            if(!usable[i]){armed=false;continue;}
            double v=values[i]!.Value;
            if(!Connected(i)){armed=Rearm(v);continue;}
            if(armed&&Cross(v))
            {
                total++;armed=false;
                if(windows.Count>=MaxWindows)continue;
                var t=frames[i].CapturedAt;int first=i,last=i;
                while(first>0&&Connected(first)&&(t-frames[first-1].CapturedAt).TotalSeconds<=settings.BeforeSeconds)first--;
                while(last+1<n&&Connected(last+1)&&(frames[last+1].CapturedAt-t).TotalSeconds<=settings.AfterSeconds)last++;
                double before=(t-frames[first].CapturedAt).TotalSeconds,after=(frames[last].CapturedAt-t).TotalSeconds;
                // Full means observed span reaches the requested duration, not inferred continuity.
                windows.Add(new(i,first,last,t,values[i-1]!.Value,v,before,after,before>=settings.BeforeSeconds,after>=settings.AfterSeconds));
            }
            else if(Rearm(v))armed=true;
        }
        return new("autodiag.trigger-review.v1",recording.Source,settings,n,missing,ambiguous,total,total-windows.Count,windows.AsReadOnly(),"Offline: Überschreitung erstmals an einer Stichprobe beobachtet, kein exakter Schaltzeitpunkt. Lücken und doppelte Zeitstempel unterbrechen die Erkennung. Fenster enthalten nur vorhandene Rahmen im angeforderten Zeitraum; keine Live-Aufzeichnung, keine Audi-Grenzwerte.");
    }
}
