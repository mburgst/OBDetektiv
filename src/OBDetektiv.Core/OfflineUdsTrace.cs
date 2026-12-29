namespace OBDetektiv.Core;

// Offline transport contract: only the closed UDS operation enum, no raw command interface.
public record TimedReply(int ElapsedMs,string Hex);
public interface IOfflineReadTransport
{
    IReadOnlyList<TimedReply> Receive(UdsReadOperation operation);
}
public sealed class ScriptedReadTransport(IReadOnlyList<TimedReply> replies) : IOfflineReadTransport
{
    public IReadOnlyList<TimedReply> Receive(UdsReadOperation operation) { _=UdsRead.Request(operation);return replies; }
}
public record TraceDocument(string Schema,string Operation,IReadOnlyList<TimedReply> Replies);
public record TraceEvent(int ElapsedMs,UdsReply Reply);
public record TraceResult(string Source,string Operation,string Outcome,IReadOnlyList<TraceEvent> Events,UdsReadResult? Final);
public static class OfflineUdsTrace
{
    internal static UdsReply? Negative(TraceResult trace) =>
        trace.Final?.Reply is { Kind: UdsReplyKind.Negative } rejected ? rejected : null;

    internal static string? IdentityText(TraceResult trace) =>
        UdsEvidence.ExactIdentity(trace.Final?.Identity?.PrintableAscii);

    internal static UdsDtcEvidence? ConfirmedFaults(TraceResult trace) =>
        trace.Outcome == "positive" ? trace.Final?.Faults : null;

    public static TraceResult Evaluate(UdsReadOperation operation,IOfflineReadTransport transport)
    {
        var input=transport.Receive(operation);if(input is null||input.Count>64)throw new InvalidDataException("Trace zu groß.");
        int last=-1;foreach(var e in input){if(e is null||e.ElapsedMs<0||e.ElapsedMs<last||e.Hex is null||e.Hex.Length>8192)throw new InvalidDataException("Ungültige Trace-Zeit oder Nutzdaten.");last=e.ElapsedMs;}
        var events=new List<TraceEvent>();int pending=0;
        TraceResult Finish(string outcome,UdsReadResult? final=null)=>new("offline-unverified",operation.ToString(),outcome,events.ToArray(),final);
        foreach(var e in input)
        {
            if(e.ElapsedMs>4000)return Finish("deadline-exceeded");
            UdsReadResult result;
            try { result=UdsRead.Offline(operation,e.Hex); }
            catch(FormatException) { events.Add(new(e.ElapsedMs,new(UdsReplyKind.Invalid,"","Ungültige Hex-Kodierung")));return Finish("invalid"); }
            events.Add(new(e.ElapsedMs,result.Reply));
            switch(result.Reply.Kind){
                case UdsReplyKind.Unrelated:continue;
                case UdsReplyKind.Pending: if(++pending>8)return Finish("pending-limit");continue;
                case UdsReplyKind.Positive:return Finish("positive",result);
                case UdsReplyKind.Negative:return Finish("negative",result);
                default:return Finish("invalid",result);
            }
        }
        return Finish("no-final-response");
    }
    public static TraceResult Load(string path)
    {
        if(new FileInfo(path).Length>600_000)throw new InvalidDataException("Trace zu groß.");
        var doc=System.Text.Json.JsonSerializer.Deserialize<TraceDocument>(File.ReadAllText(path),ReportJson.Options)??throw new InvalidDataException("Leerer Trace.");
        if(doc.Schema!="autodiag.uds-trace.v1")throw new InvalidDataException("Unbekanntes Trace-Format.");
        return Evaluate(UdsRead.ParseOperation(doc.Operation),new ScriptedReadTransport(doc.Replies));
    }
}
