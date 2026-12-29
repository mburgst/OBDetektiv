using System.Diagnostics;
using System.Text;
using OBDetektiv.Core;
namespace OBDetektiv.J2534;
public record WorkerResult(int ExitCode,string Output,string Error,string? RunId=null);
public sealed class WorkerTerminationException(string message,Exception inner):IOException(message,inner) { }
// A caller can keep the random journal name even if the operation throws.
public sealed class WorkerJournalRequest
{
    private int _used;
    public string RunId {get;}=Guid.NewGuid().ToString("N");
    public string FilePath=>Path.Combine(WorkerStageJournal.DirectoryPath,RunId+".jsonl");
    internal string Claim()=>Interlocked.Exchange(ref _used,1)==0?RunId:
        throw new InvalidOperationException("Journal bereits verwendet.");
}

public static class ProbeWorker
{
    private const int OutputLimit=2*1024*1024, ErrorLimit=64*1024;

    internal static Process RequireStarted(Process? child) =>
        child ?? throw new InvalidOperationException("Worker konnte nicht gestartet werden.");

    internal static void ConfirmExit(bool exited)
    {
        if(!exited)throw new IOException("Worker läuft weiterhin.");
    }

    internal static OperationCategory Category(string[] values) =>
        values.Any(x => x is "driver-check") ? OperationCategory.DriverInspection :
        values.Any(x => x is "probe" or "_probe-worker" or "_elm-worker") ? OperationCategory.AdapterProbe :
        values.Any(x => x is "engine-uds" or "_engine-uds-worker") ? OperationCategory.EngineUds :
        values.Any(x => x is "obd-route" or "obd-snapshot" or "obd-faults" or "_route-worker" or
            "_obd-worker" or "_fault-worker" or "elm-faults" or "_elm-faults-worker")
            ? OperationCategory.StandardObd : OperationCategory.OtherWorker;

    // Only the current dotnet host may re-use our entry assembly.
    internal static bool UsesEntryAssembly(string path, string? current) =>
        path == current && Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase);

    internal static string[] HostArguments(string path, string? current, params string[] args) =>
        UsesEntryAssembly(path, current)
            ? [System.Reflection.Assembly.GetEntryAssembly()!.Location, .. args]
            : args;

    // Continue draining over-limit output so the child cannot deadlock on a full pipe.
    private static async Task<(string Text,bool Excess)> DrainAsync(StreamReader reader,int limit,CancellationToken cancel)
    {
        char[] buffer=new char[4096];var text=new StringBuilder();bool excess=false;
        int n;
        while((n=await reader.ReadAsync(buffer.AsMemory(),cancel))!=0){
            int take=Math.Min(n,limit-text.Length);if(take>0)text.Append(buffer,0,take);if(take<n)excess=true;
        }
        return (text.ToString(),excess);
    }
    // Native driver code runs outside the UI. No automatic retry after timeout.
    public static async Task<WorkerResult> RunAsync(string executable,IEnumerable<string> args,TimeSpan timeout,CancellationToken cancel=default,
        WorkerJournalRequest? journalRequest=null)
    {
        if(timeout<=TimeSpan.Zero||timeout>TimeSpan.FromMinutes(2))throw new ArgumentOutOfRangeException(nameof(timeout));
        var values=args.ToArray();
        var category = Category(values);
        var watch=Stopwatch.StartNew();var outcome=OperationOutcome.Failed;
        string? runId=journalRequest?.Claim() ?? (OperationalLog.Enabled?Guid.NewGuid().ToString("N"):null);
        void Journal(StageState state){if(runId is null)return;try{WorkerStageJournal.Append(WorkerStageJournal.DirectoryPath,runId,WorkerStage.Process,state);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException){}}
        try{
            cancel.ThrowIfCancellationRequested();
            var start=new ProcessStartInfo(executable){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
            foreach(var a in values)start.ArgumentList.Add(a);
            start.Environment.Remove(WorkerStageJournal.RunVariable);
            if(journalRequest!=null)start.Environment["OBDETEKTIV_OPERATION_LOG"]="1";
            if(runId is not null)start.Environment[WorkerStageJournal.RunVariable]=runId;
            using var c=CancellationTokenSource.CreateLinkedTokenSource(cancel);c.CancelAfter(timeout);
            Journal(StageState.Enter);
            using var p=RequireStarted(Process.Start(start));
            var output=DrainAsync(p.StandardOutput,OutputLimit,c.Token);var error=DrainAsync(p.StandardError,ErrorLimit,c.Token);
            var drains=Task.WhenAll(output,error);
            try{
                await p.WaitForExitAsync(c.Token);
                var streams=await drains.WaitAsync(c.Token);
                c.Token.ThrowIfCancellationRequested();
                if(streams.Any(s=>s.Excess))throw new InvalidDataException("Worker-Ausgabe überschreitet das Limit.");
                var result=new WorkerResult(p.ExitCode,streams[0].Text,streams[1].Text,runId);
                outcome=p.ExitCode==0?OperationOutcome.Completed:OperationOutcome.NonZeroExit;
                return result;
            }catch(Exception ex){
                c.Cancel();
                if(ex is OperationCanceledException)outcome=cancel.IsCancellationRequested?OperationOutcome.Cancelled:OperationOutcome.TimedOut;
                // Confirm exit of the direct child; this does not prove that the vendor driver released the hardware.
                try{
                    if(!p.HasExited){try{p.Kill(entireProcessTree:true);}catch(InvalidOperationException) when(p.HasExited){}}
                    using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await p.WaitForExitAsync(cleanup.Token);
                    ConfirmExit(p.HasExited);
                }catch(Exception stop){outcome=OperationOutcome.Failed;throw new WorkerTerminationException("Worker-Ende nicht bestätigt. Keine weiteren Hardwarezugriffe; Adapter prüfen und Anwendung neu starten."+RunSuffix(),new AggregateException(ex,stop));}
                finally{_ = drains.ContinueWith(t=>{_ = t.Exception;},CancellationToken.None,TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);}
                if(ex is OperationCanceledException){
                    if(cancel.IsCancellationRequested)throw new OperationCanceledException("Worker abgebrochen. Adapter manuell prüfen und neu verbinden."+RunSuffix(),ex,cancel);
                    throw new TimeoutException("Adapter-Worker Timeout. Nicht automatisch erneut versuchen; Adapterzustand prüfen."+RunSuffix(),ex);
                }
                throw;
            }
        }finally{
            Journal(outcome switch{OperationOutcome.Completed=>StageState.Completed,OperationOutcome.Cancelled=>StageState.Cancelled,OperationOutcome.TimedOut=>StageState.TimedOut,_=>StageState.Failed});
            OperationalLog.Record(category,outcome,watch.ElapsedMilliseconds);
        }
        string RunSuffix()=>runId is null?"":" Journal-ID: "+runId;
    }
}
