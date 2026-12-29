using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// The adapter-only probe has no access to this additional command set.
public enum ElmFaultStep
{
    Defaults, NoMemory, Can11, Protocol, Formatting, FlowMode, Flow, Headers, Target, Filter,
    Route, Supply, Stored, Pending, Permanent
}
public interface IElmFaultLink : IElmLink
{
    void Send(ElmFaultStep step);
}

public sealed record ElmExchange(string Command,string Outcome,string Hex,DateTimeOffset? ReceivedUtc)
{
    internal bool HasValidTime(bool simulation, DateTimeOffset? previous)
    {
        if (simulation || Outcome != "received") return ReceivedUtc is null;
        return ReceivedUtc is { } time && time.Offset == TimeSpan.Zero &&
            (previous is not { } prior || time >= prior);
    }
}
public sealed record ElmFaultTrace(ElmReading Adapter,ElmExchange[] Exchanges);
// Stage, State, Message, CapturedUtc and Report describe Mode 03 (or the step that stopped before it).
// Pending (07) and permanent (0A) codes are read afterwards and reported separately in Additional.
public sealed record ElmFaultResult(ElmFaultTrace Trace,string Stage,string State,string Message,
    decimal? SecondVoltage,DateTimeOffset? CapturedUtc,ObdFaultReport? Report,ElmFaultMode[]? Additional=null);
public sealed record ElmFaultMode(string Command,string Kind,string State,string Message,DateTimeOffset? CapturedUtc,ObdFaultReport? Report);

public static class ElmFaults
{
    public const int WorkerSeconds=40;
    private const int FrameLimit=4096;
    private static readonly ElmFaultStep[] Sequence=[
        ElmFaultStep.Defaults,ElmFaultStep.NoMemory,ElmFaultStep.Can11,ElmFaultStep.Protocol,
        ElmFaultStep.Formatting,ElmFaultStep.FlowMode,ElmFaultStep.Flow,ElmFaultStep.Headers,
        ElmFaultStep.Target,ElmFaultStep.Filter,ElmFaultStep.Route,ElmFaultStep.Supply,ElmFaultStep.Stored,
        ElmFaultStep.Pending,ElmFaultStep.Permanent];

    public static string Command(ElmFaultStep step)=>step switch
    {
        ElmFaultStep.Defaults=>"ATD", ElmFaultStep.NoMemory=>"ATM0", ElmFaultStep.Can11=>"ATTP6",
        ElmFaultStep.Protocol=>"ATDPN", ElmFaultStep.Formatting=>"ATCAF1", ElmFaultStep.FlowMode=>"ATFCSM0",
        ElmFaultStep.Flow=>"ATCFC1", ElmFaultStep.Headers=>"ATH1", ElmFaultStep.Target=>"ATSH7E0",
        ElmFaultStep.Filter=>"ATCRA7E8", ElmFaultStep.Route=>"0100", ElmFaultStep.Supply=>"ATRV",
        ElmFaultStep.Stored=>"03", ElmFaultStep.Pending=>"07", ElmFaultStep.Permanent=>"0A",
        _=>throw new ArgumentOutOfRangeException(nameof(step))
    };

    public static ElmFaultTrace Read(IElmFaultLink link,ElmPort selected)
    {
        if(!selected.Valid())throw new ArgumentException("Ungültiger GD101-Anschluss.");
        return Run(link,selected.Port,false);
    }

    internal static ElmFaultTrace Run(IElmFaultLink link,string port,bool simulation)
    {
        var exchanges=new List<ElmExchange>();
        var start=link.Milliseconds;
        var adapter=Elm327.Run(link,port,simulation,()=>
        {
            foreach(var step in Sequence)
            {
                string command=Command(step);
                var bytes=new List<byte>();
                string outcome;
                try
                {
                    if(link.Milliseconds-start>=25000)outcome="deadline";
                    else
                    {
                        link.Send(step);
                        outcome=Elm327.Receive(link,bytes,limit:Limit(step))?"received":"incomplete";
                    }
                }
                catch(Exception ex) when(ex is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
                {
                    outcome="interrupted";
                }
                var item=new ElmExchange(command,outcome,Convert.ToHexString(bytes.ToArray()),
                    simulation || outcome!="received"?null:DateTimeOffset.UtcNow);
                exchanges.Add(item);
                if(!Proceed(step,Decode(step,item,simulation).State))break;
            }
        });
        return new(adapter,exchanges.ToArray());
    }

    private static bool IsFaultRead(ElmFaultStep step)=>step is ElmFaultStep.Stored or ElmFaultStep.Pending or ElmFaultStep.Permanent;
    private static int Limit(ElmFaultStep step)=>IsFaultRead(step)?FrameLimit:Elm327.MaxBytes;
    internal static byte Service(ElmFaultStep step)=>step switch
    {
        ElmFaultStep.Route=>0x01, ElmFaultStep.Stored=>0x03, ElmFaultStep.Pending=>0x07, ElmFaultStep.Permanent=>0x0A,
        _=>throw new ArgumentOutOfRangeException(nameof(step))
    };
    internal static string Kind(ElmFaultStep step)=>step switch
    {
        ElmFaultStep.Stored=>"confirmed", ElmFaultStep.Pending=>"pending", ElmFaultStep.Permanent=>"permanent",
        _=>throw new ArgumentOutOfRangeException(nameof(step))
    };

    // Mode 03 must succeed before 07 is sent. Mode 0A is optional in J1979: an ECU that
    // rejects or ignores 07 as unsupported still allows the single 0A read. Any communication
    // problem (timeout, interruption, invalid bytes, NRC 78) stops the sequence. No retries.
    private static bool Proceed(ElmFaultStep step,string state)=>
        state=="ok" || step==ElmFaultStep.Pending && state is "unsupported" or "no-data";

    private sealed record Decoded(string State,string Message,decimal? Voltage=null,ObdFaultReport? Report=null);

    private static Decoded Decode(ElmFaultStep step,ElmExchange item,bool simulation)
    {
        if(item.Command!=Command(step) || item.Hex.Length>2*Limit(step) || item.Hex.Length%2!=0 || !item.Hex.All(Uri.IsHexDigit))
            throw new InvalidDataException("Schritt oder Antwortlänge passt nicht zum ELM-Ablauf.");
        if(item.Outcome=="interrupted")return new("interrupted","Kommunikation unterbrochen.");
        if(item.Outcome=="deadline")return new("deadline","Zeitbudget vor dem Schritt erschöpft.");
        if(item.Outcome=="incomplete")return item.Hex.Length==0?new("timeout","Zeitlimit ohne Antwort."):
            new("incomplete","Antwort unvollständig oder zu lang.");
        if(item.Outcome!="received" || item.Hex.Length>=2*Limit(step))
            throw new InvalidDataException("Ungültiger Empfangsstatus.");
        byte[] raw=Convert.FromHexString(item.Hex);
        if(raw.Any(b=>b is not (10 or 13 or >=32 and <=126)))return new("invalid","Nicht lesbare Antwortbytes.");
        string body=Encoding.ASCII.GetString(raw).Trim();
        if(body.Length==0 || body.IndexOf('>')!=body.Length-1)return new("invalid","Abschlusszeichen fehlt oder ist mehrdeutig.");
        var lines=body[..^1].Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(lines.Length>0 && lines[0].Equals(item.Command,StringComparison.OrdinalIgnoreCase))lines=lines[1..];
        if(lines is ["?"])return new("unsupported","Befehl vom Adapter nicht unterstützt.");
        if(lines is ["NO DATA"])return new("no-data","Keine Steuergeräteantwort.");
        if(lines.Length==0)return new("missing","Leere Antwort.");
        if(step==ElmFaultStep.Supply)
        {
            var (state,volts)=Elm327.ReadVoltage([..raw]);
            return state=="within-development-limits"?new("ok","",volts):
                new(state,"Versorgung vor Mode 03 unklar oder außerhalb des Prüfbereichs.",volts);
        }
        if(step!=ElmFaultStep.Route && !IsFaultRead(step))
            return lines.Length==1 && lines[0]==(step==ElmFaultStep.Protocol?"6":"OK")
                ? new("ok","") : new("setup","Adaptereinstellung nicht eindeutig bestätigt.");

        try
        {
            byte[] data=DecodeCanPayload(lines,"7E8");
            if(data is [0x7F,var service,var reason] && service==Service(step))
                return new(reason switch {0x11 or 0x12=>"unsupported",0x78=>"pending",_=>"rejected"},
                    $"Negative Antwort 7E8 · NRC {reason:X2}. Kein weiterer Versuch.");
            if(step==ElmFaultStep.Route)
            {
                if(data.Length!=6 || data[0]!=0x41 || data[1]!=0 || data.AsSpan(2).IndexOfAnyExcept((byte)0)<0)
                    return new("route-invalid","Keine verwertbare PID-00-Antwort von 7E8.");
                return new("ok","");
            }
            byte mode=Service(step);
            var report=ObdFaults.ParseMode(data,mode,simulation?"simulation":$"elm-mode{mode:x2}-experimental","7E8");
            string label=step switch {ElmFaultStep.Pending=>"anstehende",ElmFaultStep.Permanent=>"permanente",_=>"bestätigte"};
            return new("ok",report.Codes.Count==0?$"7E8 meldet 0 {label} Standard-OBD-Codes.":
                $"{report.Codes.Count} {label} Standard-OBD-Codes von 7E8.",Report:report);
        }
        catch(InvalidDataException ex){return new("invalid",ex.Message);}
    }

    // One line per additional mode for GUI and reports. A missing answer is never shown as zero codes.
    public static string Describe(ElmFaultMode mode)
    {
        string label=mode.Kind switch {"pending"=>"Anstehend (07)","permanent"=>"Permanent (0A)",_=>mode.Command};
        if(mode.Report is {} r)
            return r.Codes.Count==0?$"{label}: 0 Codes.":$"{label}: {string.Join("; ",r.Codes.Select(DtcCatalog.Text))}";
        string reason=mode.State switch
        {
            "unsupported"=>"vom Steuergerät nicht unterstützt",
            "no-data"=>"keine Antwort (NO DATA)",
            _=>mode.Message.TrimEnd('.')
        };
        return $"{label}: {reason}. Keine Aussage über Fehlerfreiheit.";
    }

    // ATH1 keeps the PCI bytes. The live Mode 03 caller always requires 7E8.
    // Offline CAN recordings can use a separate expected ID. This method only parses.
    internal static byte[] DecodeCanPayload(string[] lines,string expectedId)
    {
        if(lines.Length==0 || expectedId.Length!=3 || !expectedId.All(Uri.IsHexDigit))
            throw new InvalidDataException("CAN-Antwort oder erwartete ID fehlt.");
        var result=new List<byte>();
        int length=0;
        for(int i=0;i<lines.Length;i++)
        {
            string[] parts=lines[i].Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length>1 && (parts[0].Length!=3 || parts.Skip(1).Any(part=>part.Length!=2)))
                throw new InvalidDataException("Ungültige CAN-Bytegrenzen.");
            string row=string.Concat(parts);
            if(row.Length is <7 or >19 || row.Length%2==0 || !row.StartsWith(expectedId,StringComparison.OrdinalIgnoreCase)
                || !row.All(Uri.IsHexDigit))throw new InvalidDataException($"Antwort-ID {expectedId} oder CAN-Rahmen ungültig.");
            byte[] frame=Convert.FromHexString(row[3..]);
            int offset=1;
            if(i==0)
            {
                if(frame[0] is >=1 and <=7)length=frame[0];
                else if((frame[0]&0xF0)==0x10)
                {
                    length=((frame[0]&15)<<8)|frame[1];
                    if(length is <8 or >512)throw new InvalidDataException("Ungültige ISO-TP-Länge.");
                    offset=2;
                }
                else throw new InvalidDataException("Ungültiger ISO-TP-Start.");
            }
            else if(result.Count>=length || frame[0]!=(0x20|(i&15)))
                throw new InvalidDataException("Zusätzliche Antwort oder falsche ISO-TP-Reihenfolge.");
            int take=Math.Min(8-offset,length-result.Count);
            if(frame.Length!=offset+take && frame.Length!=8)
                throw new InvalidDataException("Unvollständiger CAN-Rahmen.");
            result.AddRange(frame.AsSpan(offset,take));
        }
        if(result.Count!=length)throw new InvalidDataException("ISO-TP-Antwort unvollständig.");
        return result.ToArray();
    }

    public static void SaveNew(ElmFaultResult result,string path)
    {
        var reviewed=Review(result.Trace,result.Trace.Adapter.Source=="simulation");
        DiagnosticDossier.SaveNewText(OfflineEvidenceFiles.JsonPath(path),
            ReportJson.Serialize(new{schema="autodiag.elm-faults.v1",result=reviewed}));
    }

    private sealed record Envelope(JsonElement Adapter,ElmExchange[] Exchanges);
    private static readonly JsonSerializerOptions Options=new(){
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,AllowDuplicateProperties=false,MaxDepth=6,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    // Re-decode the wire evidence in the supervisor. Never accept a worker-supplied list of codes.
    public static ElmFaultResult ParseWorker(string json,ElmPort selected)
    {
        if(json.Length>65536)throw new InvalidDataException("ELM-Befund zu groß.");
        try
        {
            var envelope=JsonSerializer.Deserialize<Envelope>(json,Options)??throw new InvalidDataException("ELM-Befund fehlt.");
            var adapter=ElmEvidence.ParseWorker(envelope.Adapter.GetRawText(),selected);
            return Review(new(adapter,envelope.Exchanges),false);
        }
        catch(JsonException ex){throw new InvalidDataException("Ungültiger ELM-Fehlerbefund.",ex);}
    }

    internal static ElmFaultResult Review(ElmFaultTrace trace,bool simulation)
    {
        var a=trace.Adapter;
        decimal? volts=null;
        string stage="Adapter";
        Decoded current=new(a.State,a.Advice);
        Decoded? primary=null;
        DateTimeOffset? primaryUtc=null;
        var additional=new List<ElmFaultMode>();
        bool proceed=a.State=="within-development-limits" && a.Opened;
        DateTimeOffset? previous=a.VoltageUtc;
        if(trace.Exchanges.Length>Sequence.Length)throw new InvalidDataException("Zu viele ELM-Antworten.");
        for(int i=0;i<trace.Exchanges.Length;i++)
        {
            var item=trace.Exchanges[i];
            if(!proceed || item==null || !item.HasValidTime(simulation, previous))
                throw new InvalidDataException("ELM-Reihenfolge, Stopp oder Zeit widersprüchlich.");
            var step=Sequence[i];
            current=Decode(step,item,simulation);
            if(step==ElmFaultStep.Supply)volts=current.Voltage;
            previous=item.ReceivedUtc;
            proceed=Proceed(step,current.State);
            if(step is ElmFaultStep.Pending or ElmFaultStep.Permanent)
                additional.Add(new(item.Command,Kind(step),current.State,current.Message,
                    current.Report==null?null:item.ReceivedUtc,current.Report));
            else
            {
                stage=item.Command;
                if(step==ElmFaultStep.Stored){primary=current;primaryUtc=item.ReceivedUtc;}
            }
        }
        if(proceed && trace.Exchanges.Length!=Sequence.Length)throw new InvalidDataException("ELM-Ablauf abgebrochen.");
        if(a.Opened && !a.Closed)
            return new(trace,stage,"close-failed","Anschlussfreigabe ungeklärt. Adapter manuell prüfen.",volts,null,null);
        var main=primary??current;
        return new(trace,stage,main.State,main.Message,volts,main.Report==null?null:primaryUtc,main.Report,
            additional.Count==0?null:additional.ToArray());
    }
}
