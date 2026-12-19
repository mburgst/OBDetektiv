using System.Text.Json;

namespace OBDetektiv.Core;

public enum OperationOutcome { Completed, NonZeroExit, TimedOut, Cancelled, Failed }
public enum OperationCategory { DriverInspection, AdapterProbe, StandardObd, EngineUds, OtherWorker }
public static class OperationalLog
{
    public static bool Enabled=>(Environment.GetEnvironmentVariable("OBDETEKTIV_OPERATION_LOG")??Environment.GetEnvironmentVariable("AUTODIAG_OPERATION_LOG"))=="1";
    public static string DefaultDirectory=>AppPaths.Combine("logs");
    // Best effort, opt-in. No arguments, device identifiers, paths, output, or exception messages.
    public static bool Record(OperationCategory category,OperationOutcome outcome,long milliseconds)
    {
        if(!Enabled)return false;
        try{return Append(DefaultDirectory,category,outcome,milliseconds);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException){return false;}
    }
    public static bool Append(string directory,OperationCategory category,OperationOutcome outcome,long milliseconds)
    {
        if(!Enum.IsDefined(category)||!Enum.IsDefined(outcome)||milliseconds<0)throw new ArgumentOutOfRangeException();
        Directory.CreateDirectory(directory);
        var now=DateTimeOffset.UtcNow;var path=Path.Combine(directory,$"operations-{now:yyyyMMdd}.jsonl");
        // Exclusive writer; concurrent logging can be skipped. Never block diagnosis for logging.
        using var f=new FileStream(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read);
        var line=JsonSerializer.SerializeToUtf8Bytes(new{schema="autodiag.operation.v1",utc=now,category=category.ToString(),outcome=outcome.ToString(),elapsedMs=milliseconds});
        if(f.Length+line.Length+1>1024*1024)return false;
        f.Seek(0,SeekOrigin.End);f.Write(line);f.WriteByte(10);return true;
    }
}
