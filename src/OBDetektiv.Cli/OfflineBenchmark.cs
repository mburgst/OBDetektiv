using OBDetektiv.Core;
using System.Diagnostics;

namespace OBDetektiv.Cli;
internal static class OfflineBenchmark
{
    public static object Run(int iterations)
    {
        if(iterations is <1 or >50)throw new ArgumentOutOfRangeException(nameof(iterations),"1–50 Iterationen.");
        var telemetry=Telemetry.MakeDemo(Telemetry.MaxFrames,true);
        var selection=new MeasurementSelection(0,telemetry.Frames.Count-1,0,telemetry.Frames.Count-1,["coolant","rpm","load","voltage"]);
        var dossier=DiagnosticDossier.Demo();
        object Measure(string name,Func<object> operation)
        {
            GC.KeepAlive(operation()); // warmup; exclude fixture setup
            var times=new double[iterations];long allocated=0;
            for(int i=0;i<iterations;i++)
            {
                var before=GC.GetAllocatedBytesForCurrentThread();var t=Stopwatch.GetTimestamp();
                var result=operation();times[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                allocated+=GC.GetAllocatedBytesForCurrentThread()-before;GC.KeepAlive(result);
            }
            Array.Sort(times);
            return new {name,iterations,medianMilliseconds=times[times.Length/2],maximumMilliseconds=times[^1],meanAllocatedBytes=allocated/(double)iterations};
        }
        return new {schema="autodiag.benchmark.v1",version=AppVersion.Value,source="simulation",frames=telemetry.Frames.Count,
            measurements=new[]{Measure("recording-review",()=>RecordingReview.Analyze(telemetry)),Measure("four-track-workbench",()=>MeasurementWorkbench.Review(telemetry,selection)),Measure("dossier-review",()=>DiagnosticDossier.Review(dossier))},
            limitation="Local synchronous managed-thread allocations only; includes core validation, not UI, native hardware, peak memory or startup. No performance threshold or release assertion."};
    }
}
