using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public sealed record EventCondition([property:JsonRequired] string Metric,[property:JsonRequired] string Unit,
    [property:JsonRequired] string Operator,[property:JsonRequired] double Threshold);
public sealed record OfflineEventRule([property:JsonRequired] string Id,[property:JsonRequired] string Title,
    [property:JsonRequired] string Rationale,[property:JsonRequired] string NextCheck,
    [property:JsonRequired] double EarliestSeconds,[property:JsonRequired] double MinimumSpanSeconds,
    [property:JsonRequired] int MinimumFrames,[property:JsonRequired] double MaximumGapSeconds,
    [property:JsonRequired] IReadOnlyList<EventCondition> Conditions);
public sealed record OfflineDiagnosticPackage([property:JsonRequired] string Schema,[property:JsonRequired] string Id,
    [property:JsonRequired] string Version,[property:JsonRequired] string Title,[property:JsonRequired] string Author,
    [property:JsonRequired] string License,[property:JsonRequired] string Provenance,[property:JsonRequired] string Scope,
    [property:JsonRequired] IReadOnlyList<OfflineEventRule> Rules);
public sealed record DetectedMeasurementEvent(string RuleId,int FirstFrame,int LastFrame,DateTimeOffset Start,DateTimeOffset End,
    int MatchingFrames,double ObservedSpanSeconds);
public sealed record EventRuleReview(string RuleId,string Title,string Rationale,string NextCheck,int EligibleFrames,
    int UnknownFrames,int MatchingFrames,int NonmatchingFrames,int EventCount,int OmittedEvents,OfflineEventRule Definition);
public sealed record OfflineEventReview(string Schema,string Source,string PackageId,string PackageVersion,string PackageSha256,string RecordingSha256,
    int TotalFrames,IReadOnlyList<EventRuleReview> Rules,IReadOnlyList<DetectedMeasurementEvent> Events,string Limitation);

/// <summary>Declarative, offline-only rules. No executable expressions, file references, transport or hardware permission.</summary>
public static class OfflineDiagnosticPackages
{
    public const int MaxBytes=64*1024, MaxRules=16, MaxEvents=256;
    private static readonly JsonSerializerOptions Strict=new(ReportJson.Options){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,PropertyNameCaseInsensitive=false};
    public static OfflineDiagnosticPackage Load(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>MaxBytes)throw new InvalidDataException("Diagnosepaket zu groß.");
        var bytes=new byte[checked((int)stream.Length)];stream.ReadExactly(bytes);
        return Parse(new UTF8Encoding(false,true).GetString(bytes));
    }
    public static OfflineDiagnosticPackage Parse(string json)
    {
        if(Encoding.UTF8.GetByteCount(json)>MaxBytes)throw new InvalidDataException("Diagnosepaket zu groß.");
        try
        {
            using var doc=JsonDocument.Parse(json.TrimStart('\uFEFF'),new JsonDocumentOptions{MaxDepth=12});
            ExternalMeasurements.CheckJson(doc.RootElement);
            var p=doc.RootElement.Deserialize<OfflineDiagnosticPackage>(Strict)??throw new InvalidDataException("Diagnosepaket fehlt.");
            Validate(p);return p;
        }
        catch(JsonException ex){throw new InvalidDataException("Ungültiges Diagnosepaket: "+ex.Message,ex);}
    }
    private static bool Text(string? s,int max)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=max&&!s.Any(char.IsControl);
    private static bool Key(string? s)=>Text(s,64)&&s!.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.');
    private static bool Bounded(double x,double min,double max)=>double.IsFinite(x)&&x>=min&&x<=max;
    public static void Validate(OfflineDiagnosticPackage p)
    {
        if(p is null||p.Schema!="autodiag.offline-package.v1"||!Key(p.Id)||!Key(p.Version)||!Text(p.Title,120)||!Text(p.Author,120)||p.License!="MIT"||!Text(p.Provenance,600)||p.Scope!="offline-heuristic"||p.Rules is null||p.Rules.Count is <1 or >MaxRules)
            throw new InvalidDataException("Ungültige Paketmetadaten. Nur deklarative MIT-Pakete im Offline-Modus.");
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var r in p.Rules)
        {
            if(r is null||!Key(r.Id)||!ids.Add(r.Id)||!Text(r.Title,120)||!Text(r.Rationale,500)||!Text(r.NextCheck,500)||!Bounded(r.EarliestSeconds,0,86400)||!Bounded(r.MinimumSpanSeconds,0,86400)||r.MinimumFrames is <1 or >Telemetry.MaxFrames||!Bounded(r.MaximumGapSeconds,0.001,3600)||r.Conditions is null||r.Conditions.Count is <1 or >4)
                throw new InvalidDataException("Ungültige Ereignisregel.");
            foreach(var c in r.Conditions)
            {
                if(c is null||!ObdMode01.Pids.Any(pid=>pid.Key==c.Metric&&pid.Unit==c.Unit)||c.Operator is not ("lt" or "lte" or "gt" or "gte")||!Bounded(c.Threshold,-MeasurementWorkbench.MaxMagnitude,MeasurementWorkbench.MaxMagnitude))
                    throw new InvalidDataException("Unbekannte Messgröße, Einheit oder Vergleichsoperation.");
            }
        }
    }
    private static string Fingerprint<T>(T value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ReportJson.Serialize(value)))).ToLowerInvariant();
    private static Measurement Read(TelemetryFrame frame,string id)
    {
        // Recording validation guarantees one entry per supported metric; order may differ across frames.
        for(int i=0;i<frame.Values.Count;i++)if(frame.Values[i].Id==id)return frame.Values[i];
        throw new InvalidDataException("Messgröße fehlt im validierten Rahmen.");
    }
    internal static bool Matches(double n,EventCondition c)=>c.Operator switch {"lt"=>n<c.Threshold,"lte"=>n<=c.Threshold,"gt"=>n>c.Threshold,"gte"=>n>=c.Threshold,_=>false};
    public static OfflineEventReview Review(OfflineDiagnosticPackage package,TelemetryRecording recording)
    {
        Validate(package);MeasurementWorkbench.ValidateRecording(recording);
        // Hash normalized package content, not the input file bytes; does not authenticate authorship.
        var hash=Fingerprint(package);
        var recordingHash=Fingerprint(recording);
        var events=new List<DetectedMeasurementEvent>();var summaries=new List<EventRuleReview>();
        var frames=recording.Frames;var origin=frames[0].CapturedAt;
        foreach(var rule in package.Rules)
        {
            int first=-1,last=-1,eligible=0,unknown=0,matching=0,nonmatching=0,total=0,omitted=0;
            void Finish()
            {
                if(first<0)return;
                double span=(frames[last].CapturedAt-frames[first].CapturedAt).TotalSeconds;
                int count=last-first+1;
                if(count>=rule.MinimumFrames&&span>=rule.MinimumSpanSeconds)
                {
                    total++;
                    if(events.Count<MaxEvents)events.Add(new(rule.Id,first,last,frames[first].CapturedAt,frames[last].CapturedAt,count,span));else omitted++;
                }
                first=last=-1;
            }
            for(int i=0;i<frames.Count;i++)
            {
                var f=frames[i];
                if((f.CapturedAt-origin).TotalSeconds<rule.EarliestSeconds)continue;
                eligible++;
                bool missing=false,pass=true;
                foreach(var c in rule.Conditions)
                {
                    var v=Read(f,c.Metric);
                    if(v.Value is not double n){missing=true;break;}
                    if(!Matches(n,c))pass=false;
                }
                if(missing){unknown++;Finish();continue;}
                if(!pass){nonmatching++;Finish();continue;}
                matching++;
                if(last>=0&&(f.CapturedAt-frames[last].CapturedAt).TotalSeconds>rule.MaximumGapSeconds)Finish();
                if(first<0)first=i;
                last=i;
            }
            Finish();summaries.Add(new(rule.Id,rule.Title,rule.Rationale,rule.NextCheck,eligible,unknown,matching,nonmatching,total,omitted,rule));
        }
        return new("autodiag.offline-event-review.v1",recording.Source,package.Id,package.Version,hash,recordingHash,frames.Count,summaries.AsReadOnly(),events.AsReadOnly(),"Heuristische Offline-Beobachtungen, keine OEM-Grenzwerte oder Bauteildiagnose. Zeitspanne zwischen Stichproben, kein kontinuierlicher Zustand. Fehlende Werte und große Zeitlücken trennen Ereignisse. Gleiche Zeitstempel verlängern die Zeitspanne nicht. Quelle und Paketautor nicht unabhängig verifiziert. Keine Fahrzeugfreigabe.");
    }
}
