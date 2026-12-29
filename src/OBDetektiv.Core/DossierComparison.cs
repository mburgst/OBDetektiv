namespace OBDetektiv.Core;

public sealed record DossierEvidenceChange(string Id,AgentEvidence? Before,AgentEvidence? After);
public sealed record DossierStepChange(string Id,string Kind,DossierStep? Before,DossierStep? After);
public sealed record DossierReferenceChange(string Kind,string? BeforeEntryId,string? AfterEntryId,
    DateTimeOffset? BeforeCapturedAt,DateTimeOffset? AfterCapturedAt);
public sealed record DossierDiff(string Schema,string Source,string Topic,string BeforeRevision,string AfterRevision,
    IReadOnlyList<DossierEvidenceChange> EvidenceChanges,IReadOnlyList<DossierStepChange> StepChanges,
    string? BeforeRecommendation,string? AfterRecommendation,IReadOnlyList<string> Limits,RepeatSignalReview? RepeatSignals=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DossierReferenceChange? ReferenceChange=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CruiseRecheckReview? CruiseRecheck{get;init;}
}

// Comparison of saved analysis revisions, not a time series or verified repair comparison.
public static class DossierComparison
{
    public static DossierDiff Compare(DossierInput before,DossierInput after)=>Compare(before,after,false);

    public static DossierDiff Compare(DossierInput before,DossierInput after,bool includeCruiseRecheck)
    {
        var a=DiagnosticDossier.Review(before);var b=DiagnosticDossier.Review(after);
        var diff=CompareReviews(a,b,before.Context,after.Context);
        return includeCruiseRecheck && a.Topic=="cruise"
            ? diff with { CruiseRecheck=CruiseRecheckPlan.FromPair(before,after,a,b,diff.RepeatSignals,diff.ReferenceChange) }
            : diff;
    }

    internal static DossierDiff CompareReviews(DossierReview a, DossierReview b, string beforeContext, string afterContext)
    {
        RequireCompatible(a,b);
        var ae=a.Primary.Evidence.ToDictionary(e=>e.Id,StringComparer.Ordinal);var be=b.Primary.Evidence.ToDictionary(e=>e.Id,StringComparer.Ordinal);
        var evidence=new List<DossierEvidenceChange>();
        foreach(var id in ae.Keys.Union(be.Keys,StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            ae.TryGetValue(id,out var x);be.TryGetValue(id,out var y);if(x!=y)evidence.Add(new(id,x,y));
        }
        var ast=a.Steps.ToDictionary(s=>s.Id,StringComparer.Ordinal);var bst=b.Steps.ToDictionary(s=>s.Id,StringComparer.Ordinal);
        var steps=new List<DossierStepChange>();
        foreach(var id in ast.Keys.Union(bst.Keys,StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            ast.TryGetValue(id,out var x);bst.TryGetValue(id,out var y);
            string? kind=x is null?"added":y is null?"not-suggested-later":
                x.Reason!=y.Reason||x.Action!=y.Action||x.Priority!=y.Priority||!x.EvidenceIds.SequenceEqual(y.EvidenceIds)?"recommendation-changed":
                x.ReviewState!=y.ReviewState||x.Note!=y.Note?"journal-changed":null;
            if(kind is not null)steps.Add(new(id,kind,x,y));
        }
        var repeat=a.Topic=="cruise"&&beforeContext==afterContext?RepeatEvidence.FromCases(a,b,beforeContext,afterContext):null;
        var reference=CompareReference(a.ReferenceEvidence?.Snapshot,b.ReferenceEvidence?.Snapshot);
        return new("autodiag.dossier-diff.v1",a.Source,a.Topic,a.EvidenceRevision,b.EvidenceRevision,evidence,steps,a.Recommended?.Id,b.Recommended?.Id,
            [a.VehicleProfileId is {} profile?$"Beide Akten sind dem lokalen Profil {profile} manuell zugeordnet.":"Beide Akten wurden ohne lokale Profilzuordnung geöffnet.",
             "Reihenfolge durch Bediener gewählt, keine Zeit- oder Fahrzeugidentität bestätigt.","Nicht erneut vorgeschlagen bedeutet nicht behoben. Unterschiede können aus geänderter Eingabe, Kontext, Regeln oder Prüfumfang entstehen.","Vergleich der Primärevidenz und Prüfschritte, keine vollständige Differenz aller Rohdaten oder Freeze Frames."],
            repeat,reference);
    }

    internal static void RequireCompatible(DossierReview a,DossierReview b)
    {
        if(a.Source!=b.Source||a.Topic!=b.Topic||a.Primary.Source!=b.Primary.Source)
            throw new InvalidDataException("Vergleich nur bei gleicher Quelle und gleichem Thema.");
        if(a.VehicleProfileId!=b.VehicleProfileId)
            throw new InvalidDataException("Akten haben unterschiedliche lokale Fahrzeugzuordnungen.");
    }

    internal static DossierReferenceChange? CompareReference(DossierReferenceSnapshot? before,DossierReferenceSnapshot? after)
    {
        if(before is null&&after is null)return null;
        if(before is not null&&after is not null&&ReportJson.Serialize(before)==ReportJson.Serialize(after))return null;
        string kind=before is null?"added":after is null?"removed":before.EntryId==after.EntryId?"snapshot-differs":"replaced";
        return new(kind,before?.EntryId,after?.EntryId,before?.Capture.CapturedAt,after?.Capture.CapturedAt);
    }
    public static string Summary(DossierDiff diff)
    {
        var lines=new List<string>{$"{diff.Source} · {diff.Topic}",$"{diff.BeforeRevision[..12]} → {diff.AfterRevision[..12]}","Empfehlung: "+(diff.BeforeRecommendation??"–")+" → "+(diff.AfterRecommendation??"–")};
        foreach(var e in diff.EvidenceChanges)lines.Add($"{e.Id}: {e.Before?.State.ToString()??"–"} → {e.After?.State.ToString()??"–"}\n  {e.Before?.Detail??"–"} → {e.After?.Detail??"–"}");
        foreach(var s in diff.StepChanges)lines.Add($"{s.Id} · {s.Kind}\n  {s.Before?.ReviewState??"–"} → {s.After?.ReviewState??"–"}");
        if(diff.ReferenceChange is {} reference)
            lines.Add($"Modulreferenz [{reference.Kind}] · {reference.BeforeCapturedAt?.ToString("O")??"–"} → {reference.AfterCapturedAt?.ToString("O")??"–"}");
        if(diff.EvidenceChanges.Count==0&&diff.StepChanges.Count==0&&diff.ReferenceChange is null)lines.Add("Keine Unterschiede in diesen Auswertungen; kein Nachweis unveränderter Rohdaten.");
        if(diff.RepeatSignals is {} repeat)lines.Add(RepeatEvidence.Summary(repeat));
        lines.AddRange(diff.Limits);return string.Join("\n",lines);
    }
}
