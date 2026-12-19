namespace OBDetektiv.Core;

public sealed record CruiseRecheckPhase(string Phase,string State,int? RelativeMilliseconds,DateTimeOffset? EnteredAt);
public sealed record CruiseRecheckChannel(string Address,string State,IReadOnlyList<CruiseRecheckPhase> Phases);
public sealed record CruiseRecheckObservation(string Source,IReadOnlyList<CruiseRecheckChannel> Channels);
public sealed record CruiseRecheckFinding(string Step,string State,CruiseRecheckObservation Before,CruiseRecheckObservation After,string Action);
public sealed record CruiseRecheckAction(string Id,string Action);
public sealed record CruiseRecheckSetup(string BeforeGearbox,string AfterGearbox,string? BeforeConditions,string? AfterConditions,
    string ConditionsState,string? VehicleProfileId,string ReferenceState,DossierReferenceChange? ReferenceChange);
public sealed record CruiseRecheckReview(string Schema,string Source,string BeforeRevision,string AfterRevision,CruiseRecheckSetup Setup,
    IReadOnlyList<CruiseRecheckAction> Preparation,IReadOnlyList<CruiseRecheckFinding> Steps,CruiseRecheckAction Next,
    CruiseRecheckAction InhibitCheck,IReadOnlyList<string> Limits);

// Documents an offline comparison and the next discriminating check. It never schedules a vehicle operation.
public static class CruiseRecheckPlan
{
    public const int MaxConditionsLength=500;

    public static CruiseRecheckReview Review(DossierInput before,DossierInput after,string? beforeConditions=null,string? afterConditions=null)
    {
        var a=DiagnosticDossier.Review(before);var b=DiagnosticDossier.Review(after);
        DossierComparison.RequireCompatible(a,b);
        if(a.Topic!="cruise")throw new InvalidDataException("GRA-Nachprüfplan erfordert zwei Tempomatakten.");
        var repeat=before.Context==after.Context?RepeatEvidence.FromCases(a,b,before.Context,after.Context):null;
        var reference=DossierComparison.CompareReference(a.ReferenceEvidence?.Snapshot,b.ReferenceEvidence?.Snapshot);
        return FromPair(before,after,a,b,repeat,reference,beforeConditions,afterConditions);
    }

    internal static CruiseRecheckReview FromPair(DossierInput before,DossierInput after,DossierReview a,DossierReview b,
        RepeatSignalReview? repeat,DossierReferenceChange? reference,string? beforeConditions=null,string? afterConditions=null)
    {
        var conditionsA=Conditions(beforeConditions);var conditionsB=Conditions(afterConditions);
        var conditionsState=conditionsA is null||conditionsB is null?"undocumented":conditionsA==conditionsB?"reported-same":"reported-different";
        var referenceState=reference?.Kind??(a.ReferenceEvidence is null?"undocumented":"same-historical-reference");
        var setup=new CruiseRecheckSetup(before.Context,after.Context,conditionsA,conditionsB,conditionsState,a.VehicleProfileId,referenceState,reference);
        var preparation=new List<CruiseRecheckAction>();
        if(before.Context!=after.Context)
            preparation.Add(new("gearbox-context","Abweichenden Getriebekontext klären und den Vergleich mit passenden Akten neu öffnen."));
        if(a.EvidenceRevision==b.EvidenceRevision)
            preparation.Add(new("same-revision","Ein zweiter Evidenzstand fehlt. Eine eigenständig dokumentierte Nachprüfung als weitere Akte sichern."));
        if(a.Source!="simulation"&&a.VehicleProfileId is null)
            preparation.Add(new("vehicle-profile","Zuordnung beider Akten zum selben Fahrzeug belegen und das passende lokale Profil verwenden."));
        if(conditionsState!="reported-same")
            preparation.Add(new("capture-conditions",conditionsState=="undocumented"
                ?"Für beide Stände Zündung, Motorzustand, Bedienfolge sowie Quelle und Signaldefinition dokumentieren."
                :"Unterschiedliche Bedingungen klären. Die relevanten Beobachtungen unter denselben dokumentierten Bedingungen wiederholen."));
        if(reference is not null)
            preparation.Add(new("reference-changed","Geänderte historische Modulreferenz prüfen. ECU-Identitäten und Signaldefinitionen für beide Stände abgleichen."));

        var beforeMatrix=SignalMatrix.Analyze(before.Signals!).Evidence.ToDictionary(x=>(x.Step,x.Channel));
        var afterMatrix=SignalMatrix.Analyze(after.Signals!).Evidence.ToDictionary(x=>(x.Step,x.Channel));
        var beforeFacts=a.Primary.Evidence.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var afterFacts=b.Primary.Evidence.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var beforeDigital=a.DigitalEvidence.ToDictionary(x=>x.Step,StringComparer.Ordinal);
        var afterDigital=b.DigitalEvidence.ToDictionary(x=>x.Step,StringComparer.Ordinal);
        var patterns=repeat?.Signals.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var findings=new List<CruiseRecheckFinding>();
        foreach(var step in DigitalSignals.Steps)
        {
            var oldCapture=beforeDigital.GetValueOrDefault(step);var newCapture=afterDigital.GetValueOrDefault(step);
            var earlier=Observation(step,a.Source,beforeMatrix,beforeFacts,oldCapture);
            var later=Observation(step,b.Source,afterMatrix,afterFacts,newCapture);
            (string state,string action)=Finding(step,setup,earlier,later,oldCapture,newCapture,patterns);
            findings.Add(new(step,state,earlier,later,action));
        }
        var ordered=findings.OrderBy(Priority).ToArray();
        var inhibit=new CruiseRecheckAction("gra-inhibit","Freigabestatus und Sperrgrund mit belegter ECU-Identität und passender Definition separat dokumentieren. Eine Standprüfung der Eingänge bestätigt keine GRA-Funktion.");
        var first=ordered.FirstOrDefault(x=>Priority(x)<6);
        return new("autodiag.cruise-recheck.v1",a.Source,a.EvidenceRevision,b.EvidenceRevision,setup,preparation.AsReadOnly(),ordered,
            preparation.FirstOrDefault()??(first is null?inhibit:new(first.Step,first.Action)),inhibit,
            ["Vorher und nachher sind vom Bediener gewählte Aktenstände. Bedingungen und Fahrzeugzuordnung sind unbestätigte Angaben.",
             "Relative Zeit und UTC-Eingabezeit stammen aus den markierten Stichproben. Der tatsächliche ECU-Messzeitpunkt bleibt unbekannt.",
             "Nur dokumentierte Standbedingungen. Der Plan löst keine Abfrage aus und bestätigt weder eine Reparatur noch eine Freigabe."]);
    }

    private static string? Conditions(string? text)
    {
        if(text is {Length:>MaxConditionsLength}||text?.Any(char.IsControl)==true)
            throw new InvalidDataException("Standbedingungen dürfen höchstens 500 Zeichen ohne Steuerzeichen enthalten.");
        return string.IsNullOrWhiteSpace(text)?null:text.Trim();
    }

    private static CruiseRecheckObservation Observation(string step,string source,Dictionary<(string,string),SignalEvidence> matrix,
        Dictionary<string,AgentEvidence> facts,DigitalReview? capture)
    {
        string[] addresses=DigitalSignals.Pedal(step)?["01"]:["16","01"];
        var channels=new List<CruiseRecheckChannel>();
        foreach(string address in addresses)
        {
            var state=facts[step+"."+address].State;
            if(state==EvidenceState.NotApplicable)
            {
                channels.Add(new(address,state.ToString(),[]));
                continue;
            }
            var row=matrix.GetValueOrDefault((step,address));
            bool?[] values=[row?.Before,row?.During,row?.After];
            var phases=new List<CruiseRecheckPhase>();
            foreach(var (marker,index) in DigitalSignals.Phases.Select((marker,index)=>(marker,index)))
            {
                var sample=capture?.PhaseSamples[index];
                bool unsupported=address=="16"?sample?.ColumnReportedUnsupported==true:sample?.EngineReportedUnsupported==true;
                string phaseState=values[index] switch{true=>"active",false=>"inactive",_=>unsupported?"reported-unsupported":"unknown"};
                phases.Add(new(marker,phaseState,sample?.Milliseconds,sample?.EnteredAt));
            }
            channels.Add(new(address,state.ToString(),phases.AsReadOnly()));
        }
        return new(capture is null?source+"/matrix":capture.Source+"/digital",channels.AsReadOnly());
    }

    private static (string State,string Action) Finding(string step,CruiseRecheckSetup setup,CruiseRecheckObservation a,CruiseRecheckObservation b,
        DigitalReview? oldCapture,DigitalReview? newCapture,Dictionary<string,RepeatSignalFinding>? patterns)
    {
        if(setup.BeforeGearbox!=setup.AfterGearbox)
            return ("gearbox-context-differs","Getriebekontext klären, bevor die Signalverläufe verglichen werden.");
        if(step=="clutch"&&setup.AfterGearbox=="automatic")return ("not-applicable","Kupplungspedalprüfung entfällt bei gewählter Automatik.");
        if(step=="clutch"&&setup.AfterGearbox=="unknown")return ("gearbox-required","Getriebevariante bestätigen und Anwendbarkeit der Kupplungspedalprüfung klären.");
        if(a.Channels.Concat(b.Channels).SelectMany(x=>x.Phases).Any(x=>x.State=="reported-unsupported"))
            return ("reported-unsupported","Gemeldete Nichtunterstützung je Phase prüfen und bei Bedarf eine dokumentierte alternative Messquelle verwenden.");
        if(a.Channels.Concat(b.Channels).Any(x=>x.State==nameof(EvidenceState.Missing)))
            return ("incomplete-evidence","Fehlende Phasen derselben Bedienhandlung dokumentieren. Den vorhandenen Stand separat erhalten.");
        if(a.Source!=b.Source)
            return ("source-differs","Herkunft, Definition und Normalisierung angleichen und den Schritt mit derselben dokumentierten Methode wiederholen.");
        if(oldCapture is not null&&newCapture is not null&&oldCapture.PhaseSamples.SequenceEqual(newCapture.PhaseSamples))
            return ("same-documented-phases","Identische digitale Phasen dokumentiert. Eine eigenständige Wiederholung erfassen.");
        bool expectedA=a.Channels.All(x=>x.State==nameof(EvidenceState.Expected));
        bool expectedB=b.Channels.All(x=>x.State==nameof(EvidenceState.Expected));
        if(expectedA&&expectedB)return ("same-expected-pattern","Normalisierte Phasen beider Stände passen zum erwarteten Muster. GRA-Freigabe separat prüfen.");
        if(!expectedA&&expectedB)return ("later-expected-pattern","Den späteren plausiblen Verlauf mit einer eigenständigen Wiederholung unter dokumentierten Bedingungen absichern.");
        bool changed=b.Channels.Any(x=>patterns?.GetValueOrDefault(step+"."+x.Address)?.Classification=="changed-observation");
        string check=DigitalSignals.Pedal(step)?"Pedalsignal, Polarität und den zugehörigen Freigabestatus gezielt gegenprüfen.":
            "Dieselbe Bedienhandlung an Lenksäule und Motorsteuergerät gegenprüfen. Signaldefinition, Zuordnung und Weiterleitung mit dokumentieren.";
        return (changed?"later-deviation-changed":"deviation-repeated-in-records",check);
    }

    private static int Priority(CruiseRecheckFinding finding)=>finding.State switch
    {
        "later-deviation-changed" or "deviation-repeated-in-records"=>DigitalSignals.Pedal(finding.Step)?0:1,
        "later-expected-pattern"=>2,
        "source-differs" or "same-documented-phases"=>3,
        "gearbox-required"=>4,
        "incomplete-evidence" or "reported-unsupported"=>5,
        _=>6
    };

    public static string Summary(CruiseRecheckReview review)
    {
        static string Value(string state)=>state switch{"active"=>"1","inactive"=>"0","reported-unsupported"=>"nicht unterstützt (gemeldet)",_=>"?"};
        static string Gearbox(string context)=>context switch{"manual"=>"Schaltgetriebe","automatic"=>"Automatik",_=>"unbekannt"};
        static string Status(string state)=>state switch
        {
            "gearbox-context-differs"=>"Abweichender Getriebekontext",
            "not-applicable"=>"Nicht anwendbar",
            "gearbox-required"=>"Getriebevariante offen",
            "reported-unsupported"=>"Nichtunterstützung gemeldet",
            "incomplete-evidence"=>"Phasen unvollständig",
            "source-differs"=>"Abweichende Herkunft",
            "same-documented-phases"=>"Identische digitale Phasen",
            "same-expected-pattern"=>"Beide Verläufe plausibel",
            "later-expected-pattern"=>"Späterer Verlauf plausibel",
            "later-deviation-changed"=>"Spätere Abweichung verändert",
            _=>"Abweichung in beiden Akten dokumentiert"
        };
        static string Observed(CruiseRecheckObservation value)=>value.Source+" · "+string.Join(" | ",value.Channels.Select(c=>
            c.Address+" "+(c.Phases.Count==0?"nicht anwendbar":string.Join(" / ",c.Phases.Select(p=>Value(p.State)))+
            (c.Phases[0].RelativeMilliseconds is null?"":" · "+string.Join(" / ",c.Phases.Select(p=>$"{p.RelativeMilliseconds} ms, Eingabe UTC {p.EnteredAt?.ToString("O")??"unbekannt"}"))))));
        var setup=review.Setup;
        var reference=setup.ReferenceState switch
        {
            "undocumented"=>"offen",
            "same-historical-reference"=>"gleicher historischer Stand",
            "added"=>"im späteren Stand ergänzt",
            "removed"=>"im späteren Stand entfernt",
            _=>"geändert"
        };
        var lines=new List<string>
        {
            "GRA-Nachprüfplan · "+review.Source,
            $"Nächster Schritt · {review.Next.Id}\n{review.Next.Action}",
            $"{review.BeforeRevision[..12]} → {review.AfterRevision[..12]} · lokales Profil {setup.VehicleProfileId??"offen"}",
            $"Getriebe {Gearbox(setup.BeforeGearbox)} → {Gearbox(setup.AfterGearbox)} · Modulreferenz {reference}",
            $"Bedingungen vorher · {setup.BeforeConditions??"unbekannt"}",
            $"Bedingungen nachher · {setup.AfterConditions??"unbekannt"}"
        };
        lines.AddRange(review.Preparation.Where(x=>x.Id!=review.Next.Id).Select(x=>x.Action));
        lines.Add($"Freigabe / Sperrgrund · {review.InhibitCheck.Action}");
        lines.Add("Reihenfolge der Phasen · vor / während / nach der Bedienhandlung");
        foreach(var step in review.Steps)
        {
            lines.Add($"{step.Step} · {Status(step.State)}\nVorher · {Observed(step.Before)}\nNachher · {Observed(step.After)}\n{step.Action}");
        }
        lines.AddRange(review.Limits);
        return string.Join("\n\n",lines);
    }

    public static string Html(CruiseRecheckReview review)=>WorkshopHtml.Render("OBDetektiv · GRA-Nachprüfplan",review.Source,Summary(review));
}
