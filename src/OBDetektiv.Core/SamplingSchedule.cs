namespace OBDetektiv.Core;

// Offline scheduler: a delayed tick never fabricates missing samples or triggers catch-up bursts.
public sealed class SamplingSchedule
{
    public static IReadOnlyList<int> IntervalsMs {get;}=Array.AsReadOnly(new[]{250,500,1000,2000});
    public int IntervalMs {get;}
    public long NextDueMs {get;private set;}
    public long SkippedSlots {get;private set;}
    public SamplingSchedule(int intervalMs){if(!IntervalsMs.Contains(intervalMs))throw new ArgumentOutOfRangeException(nameof(intervalMs));IntervalMs=intervalMs;NextDueMs=intervalMs;}
    public bool TrySample(long elapsedMs){
        if(elapsedMs<0||elapsedMs>24*60*60*1000L)throw new ArgumentOutOfRangeException(nameof(elapsedMs));
        if(elapsedMs<NextDueMs)return false;
        long slots=(elapsedMs-NextDueMs)/IntervalMs+1;
        SkippedSlots+=slots-1;
        NextDueMs+=slots*IntervalMs;
        return true;
    }
}
