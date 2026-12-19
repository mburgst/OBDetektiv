namespace OBDetektiv.Core;

public sealed record RepeatSignalFinding(string Id,string EarlierState,string LaterState,string EarlierDetail,string LaterDetail,string Classification);
public sealed record RepeatSignalReview(string Schema,string Source,string BeforeRevision,string AfterRevision,
    IReadOnlyList<RepeatSignalFinding> Signals,int ChangedKnown,int MissingOrUnavailable,int SameKnown,IReadOnlyList<string> Limits);

// Comparison of normalized observations, not proof of intermittent failure, temporal identity or causation.
public static class RepeatEvidence
{
    public static RepeatSignalReview Review(DossierInput earlier,DossierInput later)=>FromCases(DiagnosticDossier.Review(earlier),DiagnosticDossier.Review(later),earlier.Context,later.Context);
    internal static RepeatSignalReview FromCases(DossierReview a,DossierReview b,string earlierContext,string laterContext)
    {
        if(a.Topic!="cruise"||b.Topic!="cruise"||a.Source!=b.Source||a.Primary.Source!=b.Primary.Source||earlierContext!=laterContext)
            throw new InvalidDataException("Signalvergleich erfordert zwei Tempomatakten mit gleicher Quelle und gleichem Getriebekontext.");
        if(a.VehicleProfileId!=b.VehicleProfileId)throw new InvalidDataException("Signalvergleich erfordert dieselbe lokale Fahrzeugzuordnung.");
        var before=a.Primary.Evidence.ToDictionary(e=>e.Id,StringComparer.Ordinal);var after=b.Primary.Evidence.ToDictionary(e=>e.Id,StringComparer.Ordinal);
        var rows=new List<RepeatSignalFinding>();
        foreach(var id in before.Keys.Union(after.Keys,StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var x=before.GetValueOrDefault(id);var y=after.GetValueOrDefault(id);
            var xs=x?.State??EvidenceState.Missing;var ys=y?.State??EvidenceState.Missing;
            static bool Known(EvidenceState s)=>s is EvidenceState.Expected or EvidenceState.Unchanged or EvidenceState.Unexpected;
            string kind=xs==EvidenceState.NotApplicable&&ys==EvidenceState.NotApplicable?"not-applicable":
                !Known(xs)||!Known(ys)?"insufficient-evidence":xs!=ys||x!.Detail!=y!.Detail?"changed-observation":"same-observation";
            rows.Add(new(id,xs.ToString(),ys.ToString(),x?.Detail??"–",y?.Detail??"–",kind));
        }
        return new("autodiag.repeat-signals.v1",a.Source,a.EvidenceRevision,b.EvidenceRevision,rows,
            rows.Count(x=>x.Classification=="changed-observation"),rows.Count(x=>x.Classification=="insufficient-evidence"),rows.Count(x=>x.Classification=="same-observation"),
            ["Nur normalisierte Beobachtungen; keine unabhängige Bestätigung von Fahrzeug, Zeitpunkt, Messwertdefinition oder Betriebsbedingungen.","Veränderte Beobachtung kann auf sporadischen Fehler, geänderte Bedienung, Definition oder Datenerfassung zurückgehen. Kein Reparaturnachweis.","Fehlende bzw. nicht anwendbare Werte sind keine Gegenbefunde."]);
    }
    public static string Summary(RepeatSignalReview review)=>$"Wiederholungsprüfung: {review.ChangedKnown} verändert · {review.SameKnown} gleich · {review.MissingOrUnavailable} unvollständig\n"+
        string.Join("\n",review.Signals.Where(s=>s.Classification=="changed-observation").Select(s=>$"{s.Id}: {s.EarlierDetail} → {s.LaterDetail}"))+"\n"+string.Join("\n",review.Limits);
}
