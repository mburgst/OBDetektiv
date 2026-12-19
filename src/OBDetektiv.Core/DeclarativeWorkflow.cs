using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public sealed record WorkflowCondition([property:JsonRequired] string EvidenceId,[property:JsonRequired] string State);
public sealed record WorkflowStage([property:JsonRequired] string Id,[property:JsonRequired] string Title,
    [property:JsonRequired] string Action,[property:JsonRequired] int Priority,[property:JsonRequired] IReadOnlyList<string> Requires,
    [property:JsonRequired] IReadOnlyList<WorkflowCondition> Conditions);
public sealed record WorkflowPackage([property:JsonRequired] string Schema,[property:JsonRequired] string Id,
    [property:JsonRequired] string Version,[property:JsonRequired] string License,[property:JsonRequired] string Topic,
    [property:JsonRequired] string Provenance,[property:JsonRequired] IReadOnlyList<WorkflowStage> Stages);
public sealed record WorkflowObservation(string EvidenceId,string Wanted,string Actual,string Status);
public sealed record WorkflowStageResult(string Id,string Title,string Action,int Priority,string Status,
    IReadOnlyList<string> Requires,IReadOnlyList<WorkflowObservation> Observations);
public sealed record WorkflowReview(string Schema,string PackageId,string PackageVersion,string PackageSha256,string EvidenceRevision,
    string Source,string PrimarySource,string Topic,IReadOnlyList<WorkflowStageResult> Stages,WorkflowStageResult? Next,IReadOnlyList<string> Limits);

// Data-only workflow. No arbitrary commands, scripts, native routes or automatic test execution.
public static class DeclarativeWorkflow
{
    public const int MaxBytes=128*1024;
    private static readonly JsonSerializerOptions Strict=new(ReportJson.Options){PropertyNameCaseInsensitive=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    private static void Need([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    private static bool Text(string? s,int max)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=max;
    private static bool Id(string? s)=>s is {Length:>0 and <=80}&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.');
    private static readonly HashSet<string> States=Enum.GetNames<EvidenceState>().ToHashSet(StringComparer.Ordinal);
    private static HashSet<string> Keys(string topic)=>topic switch
    {
        "cruise"=>new[]{"on","off","set","resume","cancel","plus","minus"}.SelectMany(s=>new[]{s+".16",s+".01"}).Concat(["brake-light.01","brake-pedal.01","clutch.01"]).ToHashSet(StringComparer.Ordinal),
        "coolant"=>new HashSet<string>(["coolant","iat","rpm","load","speed","context","coolant-delta"],StringComparer.Ordinal),
        "battery"=>new HashSet<string>(["voltage","rpm","context"],StringComparer.Ordinal),
        _=>throw new InvalidDataException("Unbekanntes Diagnosethema.")
    };
    public static void Validate(WorkflowPackage p)
    {
        Need(p is not null&&p.Schema=="autodiag.workflow.v1"&&Id(p.Id)&&Text(p.Version,40)&&p.License=="MIT"&&Text(p.Provenance,1000),"Ungültiges Workflow-Paket.");
        var keys=Keys(p.Topic);
        Need(p.Stages is {Count:>0 and <=64},"1–64 Prüfphasen erforderlich.");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var s in p.Stages)
        {
            Need(s is not null&&Id(s.Id)&&Text(s.Title,200)&&Text(s.Action,1000)&&s.Priority is >=0 and <=1000&& !seen.Contains(s.Id),"Ungültige oder doppelte Prüfphase.");
            // Topological declaration order is required. Self, forward, missing and cyclic references fail closed.
            Need(s.Requires is {Count:<=16}&&s.Requires.All(x=>x is not null&&seen.Contains(x))&&s.Requires.Distinct(StringComparer.Ordinal).Count()==s.Requires.Count,"Voraussetzungen müssen eindeutige frühere Phasen sein.");
            Need(s.Conditions is {Count:>0 and <=16},"1–16 Bedingungen erforderlich.");
            var conditions=new HashSet<string>(StringComparer.Ordinal);
            foreach(var c in s.Conditions)
                Need(c is not null&&c.EvidenceId is not null&&keys.Contains(c.EvidenceId)&&c.State is not null&&States.Contains(c.State)&&conditions.Add(c.EvidenceId),"Unbekannte oder doppelte Evidenzbedingung.");
            seen.Add(s.Id);
        }
    }
    public static WorkflowPackage Parse(string json)
    {
        Need(json is not null&&Encoding.UTF8.GetByteCount(json)<=MaxBytes,"Workflow zu groß oder fehlt.");
        try
        {
            using var doc=JsonDocument.Parse(json!,new JsonDocumentOptions{MaxDepth=20});
            CheckDuplicates(doc.RootElement);
            var package=doc.RootElement.Deserialize<WorkflowPackage>(Strict)??throw new InvalidDataException("Leerer Workflow.");
            Validate(package);return package;
        }
        catch(JsonException ex){throw new InvalidDataException("Ungültiges Workflow-JSON.",ex);}
    }
    private static void CheckDuplicates(JsonElement e)
    {
        if(e.ValueKind==JsonValueKind.Object)
        {
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in e.EnumerateObject()){Need(keys.Add(p.Name),"Doppeltes Workflow-JSON-Feld.");CheckDuplicates(p.Value);}
        }
        else if(e.ValueKind==JsonValueKind.Array)foreach(var x in e.EnumerateArray())CheckDuplicates(x);
    }
    public static WorkflowPackage Load(string path)
    {
        using var stream=File.OpenRead(path);
        var bytes=new byte[MaxBytes+1];int n=stream.ReadAtLeast(bytes,bytes.Length,false);
        Need(n<=MaxBytes,"Workflow-Datei zu groß.");
        try{return Parse(new UTF8Encoding(false,true).GetString(bytes,0,n).TrimStart('\uFEFF'));}
        catch(DecoderFallbackException ex){throw new InvalidDataException("Workflow-Datei ist kein gültiges UTF-8.",ex);}
    }
    public static WorkflowReview Review(WorkflowPackage package,DossierInput input)=>FromCase(package,DiagnosticDossier.Review(input));
    public static WorkflowReview FromCase(WorkflowPackage package,DossierReview review)=>FromCase(package,review.Topic,review.Source,review.Primary,review.EvidenceRevision);
    internal static WorkflowReview FromCase(WorkflowPackage package,string topic,string source,AgentReport primary,string revision)
    {
        Validate(package);Need(package.Topic==topic,"Workflow und Diagnoseakte haben unterschiedliche Themen.");
        var facts=primary.Evidence.ToDictionary(e=>e.Id,StringComparer.Ordinal);
        var results=new List<WorkflowStageResult>();var index=new Dictionary<string,WorkflowStageResult>(StringComparer.Ordinal);
        foreach(var s in package.Stages)
        {
            var obs=s.Conditions.Select(c=>{
                var actual=facts.TryGetValue(c.EvidenceId,out var e)?e.State:EvidenceState.Missing;
                string state=actual.ToString();
                // Explicit missing conditions may request data; unknown never satisfies a concrete observation.
                string matchStatus=state==c.State?"match":actual==EvidenceState.Missing?"unknown":"different";
                return new WorkflowObservation(c.EvidenceId,c.State,state,matchStatus);
            }).ToArray();
            var prerequisites=s.Requires.Select(x=>index[x]).ToArray();
            string status=obs.Any(o=>o.Status=="different")||prerequisites.Any(p=>p.Status=="not-matched")?"not-matched":
                prerequisites.Any(p=>p.Status!="applicable")?"blocked":obs.Any(o=>o.Status=="unknown")?"waiting-evidence":"applicable";
            var result=new WorkflowStageResult(s.Id,s.Title,s.Action,s.Priority,status,s.Requires,obs);
            results.Add(result);index.Add(s.Id,result);
        }
        var next=results.Where(x=>x.Status=="applicable").OrderBy(x=>x.Priority).ThenBy(x=>x.Id,StringComparer.Ordinal).FirstOrDefault();
        return new("autodiag.workflow-review.v1",package.Id,package.Version,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ReportJson.Serialize(package)))),revision,source,primary.Source,topic,results,next,
            ["Nur Offline-Regeln: anwendbar bedeutet passende dokumentierte Beobachtungen, nicht abgeschlossene Prüfung.","Voraussetzungen sind Evidenz-Gates, keine Ausführungsberechtigungen. Keine ECU-Abfrage.","Priorität stammt aus dem Paket; keine Fehlerwahrscheinlichkeit. Paketlizenz und Herkunft sind Selbstangaben, Prüfsumme ist keine Signatur.","Unbekannte Beobachtungen werden nicht als negative Befunde behandelt. Keine Reparaturdiagnose."]);
    }
    public static WorkflowPackage CruiseDefault()=>new("autodiag.workflow.v1","q5-cruise-evidence","1.0","MIT","cruise","OBDetektiv: eigenständig formulierte heuristische Prüfhinweise, keine bestätigten Audi-Messwertdefinitionen.",[
        new("collect-origin","RESUME am Signalursprung erfassen","Normalisierten Vorher-/Während-/Nachher-Wert für STG 16 ergänzen.",10,[],[new("resume.16","Missing")]),
        new("collect-engine","RESUME am Motorsteuergerät erfassen","Normalisierten Wert für STG 01 derselben Bedienhandlung ergänzen.",10,[],[new("resume.01","Missing")]),
        new("origin-expected","Lenksäulensignal plausibel","Definition und Zuordnung des beobachteten Signals kontrollieren.",60,[],[new("resume.16","Expected")]),
        new("transfer","Abweichender RESUME-Signalpfad","ECU-Identitäten, Messwertdefinitionen und Signalweiterleitung vergleichen.",15,["origin-expected"],[new("resume.01","Unchanged")]),
        new("pedal","Bremspedalsignal ergänzen","Bremspedal in einer geeigneten Standprüfung beobachten.",20,[],[new("brake-pedal.01","Missing")]),
        new("inhibit","Weitere Freigabebedingungen","Übrige Hebelsignale, Pedalschalter und dokumentierte Sperrbedingungen prüfen.",40,["origin-expected"],[new("resume.01","Expected")])]);
    public static string Summary(WorkflowReview review)=>$"{review.PackageId} · {review.PackageVersion} · {review.Source} · {review.EvidenceRevision[..12]}\n"+
        $"Paket-Fingerabdruck: {review.PackageSha256[..12]}\nNächster Paketvorschlag: {review.Next?.Title??"–"}\n"+
        string.Join("\n",review.Stages.Select(s=>$"{s.Status}: {s.Title} — {s.Action}\n  "+
            string.Join("; ",s.Observations.Select(o=>$"{o.EvidenceId}: {o.Actual} / verlangt {o.Wanted}"))+
            (s.Requires.Count>0?" · Voraussetzung: "+string.Join(", ",s.Requires):"")))+"\n"+string.Join("\n",review.Limits);
}
