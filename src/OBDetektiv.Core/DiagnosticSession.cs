namespace OBDetektiv.Core;

public sealed record SessionPhase(string Id,string State,string Detail);
public sealed record SessionEvidenceQuality(int Observed,int NeedsVerification,int MissingOrPartial,int ReportedUnsupported,int DefinitionRequired,int ContextRequired,int NotApplicable,DateTimeOffset? RecordingStart,DateTimeOffset? RecordingEnd,DateTimeOffset? FaultTime,string TemporalRelation);
public sealed record DiagnosticSessionReview(string Schema,string Source,string Topic,string Symptom,string EvidenceRevision,
    IReadOnlyList<SessionPhase> Phases,SessionEvidenceQuality Quality,int OpenSteps,int ReviewedSteps,int BlockedSteps,int DeferredSteps,int StaleNotes,
    DossierStep? NextJournalStep,AcquisitionItem? NextMeasurement,IReadOnlyList<string> Limits,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? VehicleProfileId=null);

// A projection of the current validated case, not a second decision engine or a live executor.
public static class DiagnosticSession
{
    public static DiagnosticSessionReview Review(DossierInput input)
    {
        var (dossier,_,acquisition)=HypothesisWorkbench.EvaluateWithAcquisition(input);
        return FromCase(dossier,acquisition);
    }
    public static DiagnosticSessionReview FromCase(DossierReview dossier,AcquisitionReview acquisition)
    {
        if(dossier.EvidenceRevision!=acquisition.EvidenceRevision||dossier.Source!=acquisition.Source||dossier.Topic!=acquisition.Topic)
            throw new InvalidDataException("Unterschiedliche Evidenzrevisionen.");
        int Count(string state)=>acquisition.Items.Count(x=>x.State==state);
        int StepCount(string state)=>dossier.Steps.Count(x=>x.ReviewState==state);
        var start=acquisition.RecordingStart;var end=acquisition.RecordingEnd;var fault=dossier.RelatedFaults?.CapturedAt;
        // A temporal overlap is not proof of association, especially for manually transcribed data.
        string relation=start is null||end is null||fault is null?"unknown":fault.Value<start.Value?"fault-before-recording":fault.Value>end.Value?"fault-after-recording":"fault-within-recording-range";
        var quality=new SessionEvidenceQuality(Count("observed"),Count("verify-observation"),Count("missing")+Count("partial"),Count("reported-unsupported"),Count("definition-required"),Count("context-required"),Count("not-applicable"),start,end,fault,relation);
        int open=StepCount("unreviewed"),reviewed=StepCount("reviewed"),blocked=StepCount("blocked"),deferred=StepCount("deferred");
        string work=open>0?"open":blocked+deferred>0?"blocked-or-deferred":"documented-only";
        SessionPhase[] referencePhases=dossier.ReferenceEvidence is {} reference
            ? [new("reference-context","historical-unverified",$"{reference.Snapshot.Capture.Tool} · {reference.Plan.ReferenceTime:O} · manuelle Zuordnung")]
            : [];
        return new("autodiag.session-review.v1",dossier.Source,dossier.Topic,dossier.Symptom,dossier.EvidenceRevision,
            [new("symptom","recorded",dossier.Symptom),
             new("acquisition",acquisition.Next is null?"no-open-measurement-selected":"needs-evidence",acquisition.Next?.NextCheck??"Keine offene Messwerterfassung ausgewählt."),
             new("fault-context",dossier.RelatedFaults?.Codes is null?"missing-or-invalid":"recorded",dossier.RelatedFaults?.Codes is null?"Kein gültiger zugeordneter Standard-Fehlerbefund.":"Standard-Fehlerbefund vorhanden; kein vollständiger OEM-Scan."),
             ..referencePhases,
             new("investigation",work,$"{open} offen · {reviewed} dokumentiert · {blocked} blockiert · {deferred} zurückgestellt"),
             new("repair-verification","not-established","Unabhängige Vorher-/Nachher-Prüfung erforderlich; keine automatische Reparaturbestätigung.")],quality,open,reviewed,blocked,deferred,dossier.StaleNotes,dossier.NextUnreviewed,acquisition.Next,
            ["Die beiden Vorschläge (Journal und Messwertplan) haben unterschiedliche Zwecke; die bestehende Prüfpriorität bleibt erhalten.","Zeitliche Überlappung bestätigt weder dasselbe Fahrzeug noch dieselbe Fehlerursache. Eingabezeiten manueller Signalphasen dienen der Dokumentation und fließen nicht in den Messrahmen-Zeitvergleich ein.","Dokumentierte, blockierte oder zurückgestellte Prüfungen sind keine bestandenen Prüfungen. Keine Hardwarefreigabe, keine automatischen Abfragen."],dossier.VehicleProfileId);
    }
    public static string Summary(DiagnosticSessionReview r)
    {
        string Time(DateTimeOffset? t)=>t?.ToString("O")??"unbekannt";
        var q=r.Quality;
        return $"{r.Source} · {r.Topic} · Revision {r.EvidenceRevision[..12]}\n"+
            (r.VehicleProfileId is {} profile?$"Manuell zugeordnete lokale Fahrzeugprofil-ID: {profile}\n":"")+
            string.Join("\n",r.Phases.Select(p=>$"{p.Id} [{p.State}] — {p.Detail}"))+
            $"\n\nMesswertqualität: {q.Observed} erfasst · {q.NeedsVerification} nachprüfen · {q.MissingOrPartial} fehlend/teilweise · {q.ReportedUnsupported} nicht unterstützt gemeldet · {q.DefinitionRequired} Definition fehlt · {q.ContextRequired} Kontext offen · {q.NotApplicable} nicht anwendbar"+
            $"\nAufnahme: {Time(q.RecordingStart)} bis {Time(q.RecordingEnd)}\nFehlerbefund: {Time(q.FaultTime)} · {q.TemporalRelation}"+
            $"\n\nNächste Journalaufgabe: {r.NextJournalStep?.Action??"keine offene Aufgabe"}\nNächster Messhinweis: {r.NextMeasurement?.NextCheck??"keiner ausgewählt"}\nÄltere Notizen: {r.StaleNotes}\n\n"+string.Join("\n",r.Limits);
    }
}
