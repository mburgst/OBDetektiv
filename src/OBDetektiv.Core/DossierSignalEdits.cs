namespace OBDetektiv.Core;

public sealed record DossierSignalChange(string Step,string Channel,SignalEvidence? Before,SignalEvidence? After);
public sealed record DossierSignalEditReview(string BeforeRevision,string AfterRevision,string BeforeGearbox,string AfterGearbox,
    IReadOnlyList<DossierSignalChange> Changes,IReadOnlyList<string> RetainedDigitalSteps,IReadOnlyList<string> ReplacedDigitalSteps)
{
    public bool HasChanges=>BeforeRevision!=AfterRevision;
}
public sealed record DossierSignalEdit(DossierInput Updated,DossierSignalEditReview Review);

public static class DossierSignalEdits
{
    // The operator supplies a full draft for the current case. It is not a second capture to merge with old phases.
    public static DossierSignalEdit Preview(DossierInput input,string signals,string? gearbox=null)
    {
        if(input.Topic!="cruise"||input.Source!="manual-unverified")
            throw new InvalidDataException("Die Signalmatrix kann in einer manuellen Tempomatakte bearbeitet werden.");
        var oldReview=DiagnosticDossier.Review(input);
        string context=gearbox??input.Context;
        if(context is not ("unknown" or "manual" or "automatic"))
            throw new InvalidDataException("Getriebe: unknown, manual oder automatic.");
        if(context!=input.Context&&input.SignalArchive is {Count:>0})
            throw new InvalidDataException("Die archivierten Signalprüfungen gehören zum bisherigen Getriebekontext. Für einen anderen Kontext eine eigene Akte verwenden.");

        var original=SignalMatrix.Analyze(input.Signals!).Evidence.ToDictionary(e=>(e.Step,e.Channel));
        var proposed=SignalMatrix.Analyze(signals).Evidence.ToDictionary(e=>(e.Step,e.Channel));
        var changes=new List<DossierSignalChange>();
        foreach(var key in original.Keys.Union(proposed.Keys).OrderBy(k=>k.Step,StringComparer.Ordinal).ThenBy(k=>k.Channel,StringComparer.Ordinal))
        {
            var before=original.GetValueOrDefault(key);
            var after=proposed.GetValueOrDefault(key);
            if(before is not null&&SignalMatrix.RemovesKnown(before,after))
                throw new InvalidDataException($"{key.Step} · STG {key.Channel}: Der Entwurf würde bekannte Phasenwerte entfernen.");
            if(Values(before)!=Values(after))changes.Add(new(key.Step,key.Channel,before,after));
        }

        var affectedSteps=changes.Select(c=>c.Step).ToHashSet(StringComparer.Ordinal);
        if(context=="automatic"&&(input.Context!=context||affectedSteps.Contains("clutch"))&&
           (affectedSteps.Contains("clutch")||Values(proposed.GetValueOrDefault(("clutch","01")))!=default||
            oldReview.DigitalEvidence.Any(d=>d.Step=="clutch"&&d.PhaseSamples.Any(s=>s.EngineReportedUnsupported))))
            throw new InvalidDataException("Die angegebenen Kupplungsbeobachtungen passen nicht zum Automatik-Kontext. Bisherige Akte beibehalten und Zuordnung prüfen.");

        var retained=new List<DigitalCapture>();
        var replaced=new List<string>();
        foreach(var capture in input.DigitalCaptures??[])
        {
            var rows=DiagnosticDossier.CaptureRows(capture);
            if(affectedSteps.Contains(capture.Step))
            {
                if(rows.Any(r=>proposed.GetValueOrDefault((r.Step,r.Channel)) is not {Before:not null,During:not null,After:not null}))
                    throw new InvalidDataException($"{capture.Step}: Zum Ersetzen der digitalen Aufnahme alle zugehörigen Phasen vollständig eintragen oder eine neue digitale Prüfung übernehmen.");
                replaced.Add(capture.Step);
                continue;
            }
            // An omitted all-unknown row carries no new values. Keep its explicit linkage to the existing capture.
            foreach(var row in rows)proposed.TryAdd((row.Step,row.Channel),row);
            retained.Add(capture);
        }

        bool changed=changes.Count>0||context!=input.Context;
        var result=changed?input with
        {
            Signals=changes.Count>0?SignalMatrix.Serialize(proposed.Values):input.Signals,
            Context=context,
            DigitalCaptures=replaced.Count>0?(retained.Count>0?retained.ToArray():null):input.DigitalCaptures
        }:input;
        string revision=changed?DiagnosticDossier.Review(result).EvidenceRevision:oldReview.EvidenceRevision;
        return new(result,new(oldReview.EvidenceRevision,revision,input.Context,context,changes.AsReadOnly(),
            retained.Select(c=>c.Step).ToArray(),replaced.AsReadOnly()));
    }

    public static string Summary(DossierSignalEditReview review)
    {
        static string Bit(bool? b)=>b is null?"?":b.Value?"1":"0";
        static string Phases(SignalEvidence? row)=>$"{Bit(row?.Before)} / {Bit(row?.During)} / {Bit(row?.After)}";
        if(!review.HasChanges)return "Keine fachlichen Änderungen. Aktenrevision und digitale Zuordnungen bleiben erhalten.";
        var lines=new List<string>{$"Getriebekontext {review.BeforeGearbox} → {review.AfterGearbox}"};
        foreach(var change in review.Changes)
            lines.Add($"{change.Step} · STG {change.Channel}: {Phases(change.Before)} → {Phases(change.After)}");
        if(review.RetainedDigitalSteps.Count>0)lines.Add("Digitale Aufnahmen bleiben zugeordnet: "+string.Join(", ",review.RetainedDigitalSteps));
        if(review.ReplacedDigitalSteps.Count>0)lines.Add("Durch vollständige manuelle Phasen ersetzt: "+string.Join(", ",review.ReplacedDigitalSteps));
        return string.Join("\n",lines);
    }

    private static (bool? Before,bool? During,bool? After) Values(SignalEvidence? row)=>(row?.Before,row?.During,row?.After);
}
