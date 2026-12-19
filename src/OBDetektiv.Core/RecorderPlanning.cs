namespace OBDetektiv.Core;

public sealed record RecorderMetric(string Metric,int IntervalMs,int Priority);
public sealed record RecorderTick(long ElapsedMs,IReadOnlyList<string> Selected,int SkippedSlots,int DeferredMetrics);
public sealed record RecorderMetricStats(string Metric,int Selected,long SkippedSlots);
public sealed record RecorderPlanReport(string Schema,string Source,int BudgetPerTick,IReadOnlyList<RecorderTick> Ticks,IReadOnlyList<RecorderMetricStats> Metrics,string Limitation);

// A virtual dispatch planner only: no timers, threads, ECU requests or synthetic measurements.
public sealed class RecorderPlanner
{
    private sealed class Slot(RecorderMetric metric)
    {
        public RecorderMetric Metric {get;}=metric;
        public long Due {get;set;}=0;
        public long Skipped {get;set;}
        public int Selected {get;set;}
    }
    private readonly Slot[] _slots;
    private readonly int _budget;
    private long _last=-1;
    public RecorderPlanner(IReadOnlyList<RecorderMetric> metrics,int budgetPerTick)
    {
        if(metrics is null||metrics.Count is <1 or >8||budgetPerTick<1||budgetPerTick>metrics.Count||
            metrics.Any(m=>m is null||!ObdMode01.Pids.Any(p=>p.Key==m.Metric)||!SamplingSchedule.IntervalsMs.Contains(m.IntervalMs)||m.Priority is <0 or >100)||
            metrics.Select(m=>m.Metric).Distinct(StringComparer.Ordinal).Count()!=metrics.Count)
            throw new InvalidDataException("Ungültiger virtueller Recorderplan.");
        _slots=metrics.Select(m=>new Slot(m)).ToArray();_budget=budgetPerTick;
    }
    public RecorderTick Tick(long elapsedMs)
    {
        if(elapsedMs<0||elapsedMs>86_400_000||elapsedMs<=_last)throw new InvalidDataException("Virtuelle Zeit muss streng ansteigen (0–24 h).");
        _last=elapsedMs;
        // Oldest due slot first prevents a fast high-priority metric monopolizing a small budget.
        var due=_slots.Where(s=>s.Due<=elapsedMs).OrderBy(s=>s.Due).ThenBy(s=>s.Metric.Priority).ThenBy(s=>s.Metric.Metric,StringComparer.Ordinal).ToArray();
        var selected=new List<string>(_budget);int skipped=0;
        foreach(var s in due.Take(_budget))
        {
            long slots=(elapsedMs-s.Due)/s.Metric.IntervalMs+1;
            s.Due+=slots*s.Metric.IntervalMs;s.Skipped+=slots-1;skipped+=checked((int)(slots-1));s.Selected++;
            selected.Add(s.Metric.Metric);
        }
        // Deferred metrics remain due, not measured. No catch-up burst.
        return new(elapsedMs,selected.AsReadOnly(),skipped,Math.Max(0,due.Length-_budget));
    }
    public IReadOnlyList<RecorderMetricStats> Stats()=>_slots.Select(s=>new RecorderMetricStats(s.Metric.Metric,s.Selected,s.Skipped)).ToArray();
    public static RecorderPlanReport Demo(string topic)
    {
        var metrics=topic switch{
            "coolant"=>new RecorderMetric[]{new("coolant",1000,0),new("rpm",250,1),new("load",500,2),new("speed",1000,3)},
            "battery"=>new RecorderMetric[]{new("voltage",250,0),new("rpm",500,1),new("load",1000,2)},
            _=>throw new InvalidDataException("Recorderprofil: coolant oder battery.")};
        var p=new RecorderPlanner(metrics,2);var ticks=new List<RecorderTick>();
        for(int t=0;t<=10000;t+=250){if(t is >=3000 and <4250)continue;ticks.Add(p.Tick(t));}
        return new("autodiag.recorder-plan.v1","simulation",2,ticks.AsReadOnly(),p.Stats(),"Nur virtuelle Auswahl fälliger Messgrößen. Ausgewählt bedeutet nicht gemessen. Ausgelassene Slots werden erst bei erneuter Auswahl gezählt; am Ende noch fällige Slots sind nicht enthalten. Keine bestätigte GD101-Abtastrate oder Live-Freigabe.");
    }
}
