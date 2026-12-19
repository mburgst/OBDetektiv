using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// Deliberately stores normalized matrices, not assertions about physical vehicle identity or capture time.
public sealed record ArchivedSignalMatrix([property:JsonRequired] string Label,[property:JsonRequired] string Source,
    [property:JsonRequired] string Context,[property:JsonRequired] string Signals,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? VehicleProfileId=null);
public sealed record SignalObservation(string Label,string State,string Detail);
public sealed record ArchivedSignalFinding(string Id,string Classification,int Known,int Missing,int NotApplicable,
    IReadOnlyList<SignalObservation> Observations);
public sealed record SignalArchiveReview(string Schema,string Source,int ArchivedCount,IReadOnlyList<ArchivedSignalFinding> Signals,
    IReadOnlyList<string> Limits);

public static class SignalObservationArchive
{
    public const int MaxArchived=32;
    private static void Need([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    public static DossierInput Attach(DossierInput current,DossierInput previous,string label)
    {
        _=DiagnosticDossier.Review(current);_=DiagnosticDossier.Review(previous);
        Need(current.Topic=="cruise"&&previous.Topic=="cruise"&&current.Source==previous.Source&&current.Context==previous.Context,
            "Archiv erfordert Tempomatakten mit gleicher Quelle und gleichem Getriebekontext.");
        Need(current.VehicleProfileId==previous.VehicleProfileId,"Archiv erfordert dieselbe lokale Profilzuordnung in beiden Akten.");
        var result=current with {SignalArchive=[..(current.SignalArchive??[]),new(label,current.Source,current.Context,previous.Signals!,previous.VehicleProfileId)]};
        _=DiagnosticDossier.Review(result);return result;
    }
    internal static SignalArchiveReview? FromCase(DossierInput input,AgentReport current)
    {
        if(input.SignalArchive is null)return null;
        Need(input.Topic=="cruise"&&input.SignalArchive.Count is >0 and <=MaxArchived,"Signalarchiv nur für Tempomat, 1–32 Matrizen.");
        var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"Aktuell"};
        var observations=new List<(string Label,AgentReport Report)>();
        foreach(var entry in input.SignalArchive)
        {
            Need(entry is not null&&entry.Label is {Length:>0 and <=100}&&entry.Label==entry.Label.Trim()&&!string.IsNullOrWhiteSpace(entry.Label)&&!entry.Label.Any(char.IsControl)&&labels.Add(entry.Label),"Ungültige oder doppelte Archivbezeichnung.");
            Need(entry.Source==input.Source&&entry.Context==input.Context&&entry.VehicleProfileId==input.VehicleProfileId&&entry.Signals is {Length:>0 and <=16000},
                "Archivquelle, Kontext, Profilzuordnung oder Signalmatrix ungültig.");
            observations.Add((entry.Label,AdaptiveDiagnosis.Cruise(entry.Signals,entry.Context)));
        }
        observations.Add(("Aktuell",current));
        var indices=observations.Select(o=>(o.Label,Facts:o.Report.Evidence.ToDictionary(e=>e.Id,StringComparer.Ordinal))).ToArray();
        var rows=new List<ArchivedSignalFinding>();
        foreach(var id in current.Evidence.Select(e=>e.Id).Order(StringComparer.Ordinal))
        {
            var values=indices.Select(i=>{var e=i.Facts.GetValueOrDefault(id);return new SignalObservation(i.Label,(e?.State??EvidenceState.Missing).ToString(),e?.Detail??"–");}).ToArray();
            var known=values.Where(x=>x.State is "Expected" or "Unchanged" or "Unexpected").ToArray();
            int missing=values.Count(x=>x.State=="Missing"),na=values.Count(x=>x.State=="NotApplicable");
            string kind=na==values.Length?"not-applicable":known.Select(x=>(x.State,x.Detail)).Distinct().Skip(1).Any()?"different-observations":known.Length<2?"insufficient-evidence":missing>0||na>0?"same-known-incomplete":"same-known";
            rows.Add(new(id,kind,known.Length,missing,na,values));
        }
        return new("autodiag.signal-archive.v1",input.Source,input.SignalArchive.Count,rows,
            ["Archivmatrizen sind ausdrücklich manuell zugeordnet; Fahrzeugidentität, Reihenfolge, Messzeit und Unabhängigkeit nicht bestätigt.","Unterschiede sind Prüfhinweise, kein Nachweis eines sporadischen Defekts. Fehlende Werte sind keine Gegenbefunde.","Aktuelle Primärbefunde und Workflow-Bedingungen bleiben unverändert; Archivwerte werden nicht als aktuelle Messung eingesetzt."]);
    }
    public static string Summary(SignalArchiveReview review)=>$"{review.ArchivedCount} archivierte Matrizen + aktuelle Matrix · {review.Source}\n"+
        string.Join("\n",review.Signals.Select(s=>$"{s.Id} · {s.Classification} · {s.Known} bekannt / {s.Missing} fehlend / {s.NotApplicable} nicht anwendbar\n  "+string.Join("; ",s.Observations.Select(o=>$"{o.Label}: {o.State} ({o.Detail})"))))+"\n"+string.Join("\n",review.Limits);
}
