namespace OBDetektiv.Core;

public sealed record InvestigationLink(string HypothesisId,string Title,string Status,IReadOnlyList<string> SharedEvidenceIds);
public sealed record InvestigationItem(DossierStep Step,IReadOnlyList<InvestigationLink> Links,IReadOnlyList<string> MissingEvidenceIds);
public sealed record InvestigationReview(string Schema,string Source,string PrimarySource,string EvidenceRevision,string Topic,
    IReadOnlyList<InvestigationItem> Pending,IReadOnlyList<InvestigationItem> Documented,InvestigationItem? Next,IReadOnlyList<string> Limits);

// A transparent cross-reference index, not a probability estimator or autonomous diagnostic controller.
public static class InvestigationPlan
{
    public static InvestigationReview Review(DossierInput input)
    {
        var (dossier,hypotheses)=HypothesisWorkbench.EvaluateCase(input);
        return FromCase(dossier,hypotheses);
    }
    public static InvestigationReview FromCase(DossierReview dossier,HypothesisReview hypotheses)
    {
        if(dossier.EvidenceRevision!=hypotheses.EvidenceRevision||dossier.Source!=hypotheses.Source||dossier.Topic!=hypotheses.Topic)throw new InvalidDataException("Unterschiedliche Evidenzrevisionen.");
        var missing=dossier.Primary.Evidence.Where(e=>e.State==EvidenceState.Missing).Select(e=>"primary/"+e.Id).ToHashSet(StringComparer.Ordinal);
        string? Key(HypothesisEvidence e)
        {
            if(e.Id.StartsWith("fault/",StringComparison.Ordinal))return "faults/"+e.Id[6..];
            if(e.Id.StartsWith("event/",StringComparison.Ordinal)||e.Id.StartsWith("archive/",StringComparison.Ordinal))return e.Id;
            if(e.Id.StartsWith("freeze/",StringComparison.Ordinal))return null;
            return "primary/"+e.Id;
        }
        var rows=dossier.Steps.Select(step=>{
            var keys=step.EvidenceIds.ToHashSet(StringComparer.Ordinal);
            var links=hypotheses.Hypotheses.Select(h=>{
                var shared=h.Evidence.Select(Key).Where(k=>k is not null&&keys.Contains(k)).Select(k=>k!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                return new InvestigationLink(h.Id,h.Title,h.Status,shared);
            }).Where(l=>l.SharedEvidenceIds.Count>0).ToArray();
            return new InvestigationItem(step,links,keys.Where(missing.Contains).Order(StringComparer.Ordinal).ToArray());
        }).ToArray();
        // Preserve the established priority and next-step ordering. Related hypotheses are informational only.
        var pending=rows.Where(r=>r.Step.ReviewState=="unreviewed").ToArray();
        return new("autodiag.investigation.v1",dossier.Source,dossier.Primary.Source,dossier.EvidenceRevision,dossier.Topic,pending,
            rows.Where(r=>r.Step.ReviewState!="unreviewed").ToArray(),pending.FirstOrDefault(),
            ["Verknüpfungen beruhen ausschließlich auf gemeinsamen Evidenz-IDs, nicht auf statistischer oder kausaler Evidenz.","Prüfreihenfolge bleibt regelbasiert. Anzahl der Verknüpfungen ist kein Informationsgewinn und keine Fehlerwahrscheinlichkeit.","Dokumentiert, blockiert oder zurückgestellt bedeutet nicht behoben. Neue Evidenzrevision erfordert erneute Bewertung.","Keine automatische Fahrzeugabfrage. Quelle und zeitliche Zuordnung sind nicht unabhängig verifiziert."]);
    }
}
