namespace OBDetektiv.Core;

public sealed record AcquisitionItem(string Id,string Module,string Label,string Unit,string Kind,string State,
    int Known,int? Expected,DateTimeOffset? LastKnownAt,string Source,string Reason,string NextCheck,int ReportedUnsupported=0,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? LastPhaseEnteredAt=null);
public sealed record AcquisitionReview(string Schema,string Source,string Topic,string EvidenceRevision,
    IReadOnlyList<AcquisitionItem> Items,AcquisitionItem? Next,IReadOnlyList<string> Limits,
    DateTimeOffset? RecordingStart=null,DateTimeOffset? RecordingEnd=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DossierDefinitionReview? DefinitionCheck{get;init;}
}

// Read-only advice. A logical module or metric name is not a request, route, or permission.
public static class MeasurementAcquisitionPlan
{
    public static AcquisitionReview Review(DossierInput input)=>Review(input,null);

    public static AcquisitionReview Review(DossierInput input,DefinitionCatalog? catalog)
    {
        var report=DiagnosticDossier.Review(input);
        return FromCase(input,report,catalog);
    }
    internal static AcquisitionReview FromCase(DossierInput input,DossierReview report,DefinitionCatalog? catalog=null)
    {
        var rows=new List<AcquisitionItem>();
        if(input.Topic=="cruise")
        {
            var matrix=SignalMatrix.Analyze(input.Signals!).Evidence.ToDictionary(x=>(x.Step,x.Channel));
            var captures=report.DigitalEvidence.ToDictionary(x=>x.Step);
            // Collect the signal path and inhibit conditions, starting with the currently relevant advice.
            var focus=report.NextUnreviewed?.EvidenceIds.ToHashSet(StringComparer.Ordinal)??new HashSet<string>(StringComparer.Ordinal);
            bool IsFocus(AgentEvidence item) => focus.Contains("primary/" + item.Id);
            foreach(var fact in report.Primary.Evidence.OrderByDescending(IsFocus))
            {
                var parts=fact.Id.Split('.');
                if(parts.Length!=2)continue;
                matrix.TryGetValue((parts[0],parts[1]),out var signal);
                int known=signal is null?0:(signal.Before.HasValue?1:0)+(signal.During.HasValue?1:0)+(signal.After.HasValue?1:0);
                captures.TryGetValue(parts[0],out var capture);
                int unsupported=capture?.PhaseSamples.Count(s=>parts[1]=="16"?s.ColumnReportedUnsupported:s.EngineReportedUnsupported)??0;
                var state=fact.State switch {
                    EvidenceState.NotApplicable=>"not-applicable",
                    _ when parts[0]=="clutch"&&input.Context=="unknown"=>"context-required",
                    EvidenceState.Missing when unsupported==3=>"reported-unsupported",
                    EvidenceState.Missing=>known+unsupported==0?"missing":"partial",
                    EvidenceState.Unchanged or EvidenceState.Unexpected=>"verify-observation",
                    _=>"observed"};
                var reason=parts[1]=="16"?"Signal am Ursprung der Bedienhandlung.":DigitalSignals.Pedal(parts[0])?"Pedalzustand als mögliche Freigabebedingung.":"Vom Motorsteuergerät beobachteter Signalzustand.";
                string next=state switch {
                    "not-applicable"=>"Nicht anwendbar im gewählten Getriebekontext.",
                    "context-required"=>"Getriebevariante bestätigen.",
                    "observed"=>"Befund erhalten; bei Bedarf wiederholen.",
                    "reported-unsupported"=>"Gemeldete Nichtunterstützung prüfen und bei Bedarf dokumentierte alternative Messquelle verwenden.",
                    "verify-observation"=>"Identität, Signaldefinition und Bedienfolge kontrollieren; Wiederholungsprüfung dokumentieren.",
                    _=>"Passende dokumentierte Messwertdefinition ermitteln; zusammengehörige Phasen im Stand erfassen."};
                rows.Add(new(fact.Id,parts[1],parts[0],"aktiv/inaktiv","oem-signal",state,known,3,null,
                    capture?.Source??input.Source,reason,next,unsupported,capture?.PhaseSamples.LastOrDefault()?.EnteredAt));
            }
            var motorReference=report.ReferenceEvidence?.Plan.Items.Single(x=>x.Address=="01");
            var inhibitReason="Hebelsignale belegen keine Freigabe.";
            if(motorReference is not null)
                inhibitReason+=$" Historische Referenz STG 01: {motorReference.State}. {motorReference.NextCheck}";
            rows.Add(new("gra-inhibit","01","GRA-Freigabe / Sperrgrund","Status","oem-signal","definition-required",0,null,null,input.Source,
                inhibitReason,"ECU-Identität und dokumentierte Freigabeparameter ermitteln; keine Aktivierung erzwingen."));
        }
        else
        {
            var recording=input.Telemetry!;
            var profile=input.Topic=="coolant"?new[]{("coolant","Temperaturverlauf"),("rpm","Motorlauf und Betriebszustand"),("iat","Temperaturkontext, nicht automatisch Außentemperatur"),("load","Belastung und Wärmeentwicklung"),("speed","Betriebsbedingungen")}:new[]{("voltage","Versorgung am Steuergerät, nicht Klemmenspannung"),("rpm","Motorlauf und Ladezustandskontext")};
            foreach(var (key,reason) in profile)
            {
                var pid=ObdMode01.Pids.Single(p=>p.Key==key);
                int known=0,unsupported=0;DateTimeOffset? last=null;
                foreach(var frame in recording.Frames)
                {
                    Measurement? match=null;
                    foreach(var v in frame.Values)if(v.Id==key){match=v;break;}
                    var value=match??throw new InvalidDataException("Messwert fehlt im validierten Rahmen.");
                    if(value.Value.HasValue){known++;last=frame.CapturedAt;}
                    else if(value.Quality=="unsupported")unsupported++;
                }
                int total=recording.Frames.Count;
                string state=known==total?"observed":known>0?"partial":unsupported==total?"reported-unsupported":"missing";
                string next=state switch {"observed"=>"Vorhandene Aufnahme im Kontext auswerten.","partial"=>"Messlücken und Erfassungsbedingungen klären.","reported-unsupported"=>"Unterstützung anhand dokumentierter Alternative prüfen; nicht blind erneut abfragen.",_=>"Messwertquelle und Unterstützung klären; fehlende Werte nicht als Null interpretieren."};
                rows.Add(new(key,"standard-obd",pid.Label,pid.Unit,"standard-metric",state,known,total,last,recording.Source,reason,next,unsupported));
            }
            if(recording.Frames[^1].CapturedAt==recording.Frames[0].CapturedAt)rows.Add(new("time-series","operator","Messdauer","s","context","context-required",0,null,null,recording.Source,"Nur Momentaufnahme oder gleiche Zeitstempel.","Eine vorhandene zeitlich geordnete Aufnahme mit positiver Dauer ergänzen; keine automatische Abfrage."));
            if(input.Context=="unknown")rows.Add(new("context","operator","Betriebsbedingungen","Text","context","context-required",0,null,null,input.Source,"Messdaten allein bestätigen keinen Betriebszustand.","Betriebsbedingungen und Messaufbau dokumentieren."));
        }
        var nextItem=rows.FirstOrDefault(x=>x.State is "verify-observation" or "missing" or "partial" or "context-required" or "definition-required")??rows.FirstOrDefault(x=>x.State=="reported-unsupported");
        return new("autodiag.acquisition-plan.v1",report.Source,input.Topic,report.EvidenceRevision,rows.AsReadOnly(),nextItem,
            ["Plan für vorhandene oder zu beschaffende Evidenz; keine Live-Freigabe, keine CAN-Routen oder OEM-DIDs.","Messrahmenzeiten stammen aus der Aufnahme. Bei manuellen Signalphasen ist allein die protokollierte Eingabezeit bekannt, sofern vorhanden.","Nicht unterstützt ist ein gemeldeter Zustand, keine unabhängig bestätigte ECU-Eigenschaft. Fehlende Daten sind keine Gegenbefunde.","Prüfreihenfolge ist eine Orientierung, keine Fehlerwahrscheinlichkeit. Die Diagnoseakte bleibt maßgeblich."],
            input.Telemetry?.Frames[0].CapturedAt,input.Telemetry?.Frames[^1].CapturedAt)
        {
            DefinitionCheck=catalog is null?null:DossierDefinitionMatching.Review(report,catalog)
        };
    }
    public static string CaseHtml(DossierInput input)=>CaseHtml(input,null);

    public static string CaseHtml(DossierInput input,DefinitionCatalog? catalog)
    {
        var dossier=DiagnosticDossier.Review(input);
        return CaseHtml(dossier,FromCase(input,dossier,catalog));
    }
    public static string CaseHtml(DossierReview dossier,AcquisitionReview plan)=>CaseHtml(dossier,plan,null);

    public static string CaseHtml(DossierReview dossier,AcquisitionReview plan,CruiseRecheckReview? recheck)
    {
        if(plan.DefinitionCheck is {} check&&(dossier.EvidenceRevision!=check.EvidenceRevision||dossier.ReferenceEvidence?.Snapshot.EntryId!=check.ReferenceEntryId))
            throw new InvalidDataException("Definitionsabgleich gehört zu einer anderen Aktenrevision oder Referenz.");
        if(recheck is not null&&(dossier.Topic!="cruise"||dossier.Source!=recheck.Source||dossier.EvidenceRevision!=recheck.AfterRevision))
            throw new InvalidDataException("GRA-Nachprüfplan gehört zu einer anderen Aktenrevision.");
        var body=DiagnosticSession.Summary(DiagnosticSession.FromCase(dossier,plan))+"\n\nGesamtbefund\n"+DiagnosticDossier.Summary(dossier)+"\n\nMesswertplan\n"+Summary(plan)+"\n\nElektrische Prüfhilfe\n"+ElectricalReview.Summary(ElectricalReview.FromPlan(plan));
        if(recheck is not null)body+="\n\n"+CruiseRecheckPlan.Summary(recheck);
        return WorkshopHtml.Render("OBDetektiv · Diagnoseakte",dossier.Source,body);
    }
    public static string Summary(AcquisitionReview r)=>$"{r.Source} · {r.Topic} · Revision {r.EvidenceRevision[..12]}\nNächster Messhinweis: {r.Next?.Label??"–"} · {r.Next?.NextCheck??"Keine offene Messwerterfassung ausgewählt."}\n\n"+
        (r.DefinitionCheck is {} check?DossierDefinitionMatching.Summary(check)+"\n\n":"")+
        string.Join("\n\n",r.Items.Select(x=>$"{x.Module} · {x.Label} [{x.Unit}] — {x.State}\n{x.Known}/{x.Expected?.ToString()??"?"} bekannt · {x.Source} · {x.ReportedUnsupported} als nicht unterstützt gemeldet"+
            (x.Kind=="oem-signal"?$" · letzte Phaseneingabe UTC: {x.LastPhaseEnteredAt?.ToString("O")??"unbekannt"}":$" · letzte Messrahmenzeit: {x.LastKnownAt?.ToString("O")??"unbekannt"}")+ $"\n{x.Reason}\n{x.NextCheck}"))+"\n\n"+string.Join("\n",r.Limits);
}
