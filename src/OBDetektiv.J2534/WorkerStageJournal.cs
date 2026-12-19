using System.Text.Json;
using OBDetektiv.Core;
namespace OBDetektiv.J2534;

public enum WorkerStage { Process, Open, Voltage, Connect, Filter, Exchange, Disconnect, Close, Version }
public enum StageState { Enter, Completed, Failed, Cancelled, TimedOut }
public static class WorkerStageJournal
{
    internal const string RunVariable="OBDETEKTIV_WORKER_RUN_ID";
    private static readonly object Gate=new();
    public static string DirectoryPath=>Path.Combine(OperationalLog.DefaultDirectory,"workers");
    public static string? CurrentRun=>Guid.TryParseExact(Environment.GetEnvironmentVariable(RunVariable),"N",out var id)?id.ToString("N"):null;
    internal static void Record(WorkerStage stage,StageState state)
    {
        if(!OperationalLog.Enabled||CurrentRun is not {} id)return;
        try{Append(DirectoryPath,id,stage,state);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException){}
    }
    public static void Append(string directory,string id,WorkerStage stage,StageState state)
    {
        if(!Guid.TryParseExact(id,"N",out var guid)||!Enum.IsDefined(stage)||!Enum.IsDefined(state))throw new ArgumentException("Ungültiger Journal-Eintrag.");
        lock(Gate){
            Directory.CreateDirectory(directory);
            var path=Path.Combine(directory,guid.ToString("N")+".jsonl");
            using var f=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.Read);
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new{schema="autodiag.worker-stage.v1",utc=DateTimeOffset.UtcNow,stage=stage.ToString(),state=state.ToString()});
            if(f.Length+bytes.Length+1>32768)return;
            f.Write(bytes);f.WriteByte(10);f.Flush(flushToDisk:true);
        }
    }
    internal static T Run<T>(WorkerStage stage,Func<T> action)=>Run(stage,action,Record);

    internal static T Run<T>(WorkerStage stage,Func<T> action,Action<WorkerStage,StageState> record)
    {
        record(stage,StageState.Enter);
        try{var value=action();record(stage,StageState.Completed);return value;}
        catch{record(stage,StageState.Failed);throw;}
    }
    internal static void Run(WorkerStage stage,Action action)=>Run(stage,()=>{action();return true;});
}
