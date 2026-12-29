namespace OBDetektiv.Core;

public sealed record HypothesisEvidence(string Id,string State,string Detail,string Relation);
public sealed record EvidenceHypothesis(string Id,string Title,string Status,IReadOnlyList<HypothesisEvidence> Evidence,string DistinguishingTest);
public sealed record HypothesisReview(string Schema,string Source,string EvidenceRevision,string Topic,
    IReadOnlyList<EvidenceHypothesis> Hypotheses,DossierStep? NextUndocumented,IReadOnlyList<string> Limits);

// Explicit qualitative evidence relations; no numerical probability or component replacement decision.
public static class HypothesisWorkbench
{
    public static HypothesisReview Review(DossierInput input)
    {
        return EvaluateCase(input).Hypotheses;
    }
    public static (DossierReview Dossier,HypothesisReview Hypotheses) EvaluateCase(DossierInput input)
    {
        var dossier=DiagnosticDossier.Review(input);
        return (dossier,FromValidated(dossier,input.Context));
    }
    public static (DossierReview Dossier,HypothesisReview Hypotheses,AcquisitionReview Acquisition) EvaluateWithAcquisition(DossierInput input)
    {
        var (dossier,hypotheses)=EvaluateCase(input);
        return (dossier,hypotheses,MeasurementAcquisitionPlan.FromCase(input,dossier));
    }
    internal static EvidenceHypothesis Assess(string id, string title, IReadOnlyList<HypothesisEvidence> links, string test)
    {
        bool supports = links.Any(e => e.Relation == "supports");
        bool counters = links.Any(e => e.Relation == "against");
        string status = supports && counters ? "mixed" : supports ? "supported-for-review" : counters ? "counterevidence" : "open";
        return new(id, title, status, links, test);
    }

    internal static EvidenceHypothesis[] Prioritize(IEnumerable<EvidenceHypothesis> items) =>
        items.OrderBy(h => h.Status switch { "mixed" => 0, "supported-for-review" => 1, "open" => 2, _ => 3 })
            .ThenBy(h => h.Id, StringComparer.Ordinal).ToArray();

    internal static HypothesisReview FromValidated(DossierReview dossier,string context)
    {
        var facts=dossier.Primary.Evidence.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var output=new List<EvidenceHypothesis>();
        AgentEvidence Fact(string id)=>facts.TryGetValue(id,out var f)?f:new(id,EvidenceState.Missing,"Keine Beobachtung vorhanden.");
        HypothesisEvidence Link(string id,string relation){var f=Fact(id);return new(id,f.State.ToString(),f.Detail,relation);}
        void Add(string id,string title,IReadOnlyList<HypothesisEvidence> links,string test) =>
            output.Add(Assess(id, title, links, test));
        if(dossier.Topic=="cruise")
        {
            foreach(var step in new[]{"on","off","set","resume","cancel","plus","minus"})
            {
                var a=step+".16";var b=step+".01";var origin=Fact(a).State;var engine=Fact(b).State;
                string Relation(EvidenceState state)=>state switch {EvidenceState.Expected=>"against",EvidenceState.Unchanged or EvidenceState.Unexpected=>"supports",_=>"unknown"};
                Add("origin-"+step,$"Signalursprung: {step}",[Link(a,Relation(origin))],"Bedienfolge, normalisierte Definition, Polarität und Signal am J527 im Stand prüfen.");
                // A transfer pattern needs paired observations. Missing/unexpected signals are not support for a localized transfer issue.
                var transfer=origin==EvidenceState.Expected&&engine==EvidenceState.Unchanged;
                var both=origin==EvidenceState.Expected&&engine==EvidenceState.Expected;
                Add("transfer-"+step,$"Signalweiterleitung / Zuordnung: {step}",
                    [Link(a,transfer?"supports":both?"against":"unknown"),Link(b,transfer?"supports":both?"against":"unknown")],
                    "ECU-Identitäten und Messwertzuordnung bestätigen; dieselbe Bedienhandlung mit beiden Steuergeräten vergleichen.");
            }
            foreach(var pedal in new[]{"brake-light","brake-pedal","clutch"})
            {
                var id=pedal+".01";var state=Fact(id).State;
                if(state==EvidenceState.NotApplicable)continue;
                string relation=pedal=="clutch"&&context=="unknown"?"unknown":state switch {EvidenceState.Expected=>"against",EvidenceState.Unchanged or EvidenceState.Unexpected=>"supports",_=>"unknown"};
                Add("pedal-"+pedal,$"Pedalbedingung: {pedal}",[Link(id,relation)],"Anwendbarkeit, beide Bremssignale bzw. Kupplungssignal und GRA-Freigabe im Stand prüfen.");
            }
            Add("inhibit","Weitere GRA-Freigabebedingungen",[],"Dokumentierten Sperrgrund und Fehlerspeicher erfassen; keine Aktivierung erzwingen.");
        }
        else if(dossier.Topic=="coolant")
        {
            Add("cooling-regulation","Kühlmittelregelung / Thermostat",[Link("coolant","context"),Link("coolant-delta","context")],"Vergleichbare Warmlaufaufzeichnungen und Betriebsbedingungen prüfen. Keine Bauteildiagnose allein aus Temperatur.");
            Add("temperature-sensor","Temperatursensor / Messwertplausibilität",[Link("coolant","context"),Link("iat","context")],"Sensorwerte und dokumentierte Umgebung bei vergleichbarem Zustand fachgerecht prüfen.");
        }
        else
        {
            Add("battery","Batteriezustand",[Link("voltage","context"),Link("rpm","context")],"Fachgerechter Batterie- und Startsystemtest; Steuergerätespannung ist keine Klemmenspannung.");
            Add("charging","Ladesystem / Spannungsversorgung",[Link("voltage","context"),Link("context","context")],"Betriebszustand und unabhängige Spannungsmessung prüfen lassen.");
        }
        if(dossier.SignalArchive is {} archive)
            foreach(var row in archive.Signals.Where(r=>r.Classification=="different-observations"))
                Add("repeat-"+row.Id,"Wiederholbarkeit / Signalzuordnung: "+row.Id,
                    [new("archive/"+row.Id,row.Classification,$"{row.Known} bekannte, {row.Missing} fehlende Beobachtungen. Unterschiedliche normalisierte Werte; keine bestätigte gemeinsame Messbedingung.","supports")],
                    "Bedienhandlung, Signaldefinition und Betriebsbedingungen bei wiederholter Standprüfung vergleichen; kein Nachweis eines intermittierenden Defekts.");
        // A DTC supports investigating a topic, not a component diagnosis or a same-time signal claim.
        if(dossier.RelatedFaults is {} related)
        {
            var relevant=dossier.Topic switch {"cruise"=>new[]{"P0571","P0562"},"coolant"=>new[]{"P0125","P2181"},_=>new[]{"P0562"}};
            foreach(var code in relevant)
            {
                bool reported=related.Codes?.Contains(code)==true;
                string state=related.Codes is null?"unavailable":reported?"reported":"not-reported";
                var detail=$"Nomineller Antwortgeber {related.Responder}, {related.CapturedAt:O}. "+(reported?"Code in zugeordneter aktueller Mode-03-Antwort gemeldet.":"Kein positiver Hinweis aus dieser Antwort; kein Ausschluss.");
                var links=new List<HypothesisEvidence>{new("fault/"+code,state,detail,reported?"supports":"unknown")};
                foreach(var group in related.FreezeFrames)
                    if(group.TriggerCode==code)
                        links.Add(new($"freeze/{group.Frame:X2}/{code}",group.Status,"Manuell zugeordneter gespeicherter Frame; Zeit und Ursache nicht verifiziert.","context"));
                var hint=related.Hints.FirstOrDefault(h=>h.Code==code);
                Add("fault-topic-"+code,"Zusätzlicher Prüfhinweis: "+code,links,hint?.Check??"Dokumentierte ECU- und Fehlerbedingungen prüfen; keine Bauteildiagnose.");
            }
        }
        if(dossier.EventEvidence is {} events)
            foreach(var r in events.Rules)
                Add("event-"+r.RuleId,"Heuristischer Prüfhinweis: "+r.Title,
                    [new("event/"+r.RuleId,r.EventCount>0?"observed":"not-observed",$"{r.EventCount} Ereignisse; {r.UnknownFrames} unbekannte Rahmen. {r.Rationale}",r.EventCount>0?"supports":"unknown")],r.NextCheck);
        return new("autodiag.hypotheses.v1",dossier.Source,dossier.EvidenceRevision,dossier.Topic,
            Prioritize(output),
            dossier.NextUnreviewed,["Qualitative Prüfhinweise, keine Wahrscheinlichkeiten oder Ausschlussdiagnosen.","Gegenbefund betrifft nur beobachtete Bedienhandlung; intermittierende Fehler bleiben möglich.","Herkunft nicht unabhängig bestätigt. Keine Live-Abfrage oder automatische Reparaturempfehlung.","Fehlercode-Bezug ist ein separater Prüfhinweis. Keine bestätigte zeitliche oder ursächliche Verbindung mit Signalen."]);
    }
    public static string Summary(HypothesisReview report,bool includeOpen=true)
    {
        string Label(string status)=>status switch {"mixed"=>"Widersprüchliche Hinweise","supported-for-review"=>"Prüfhinweis","counterevidence"=>"Gegenbefund",_=>"Offen"};
        string Relation(string relation)=>relation switch {"supports"=>"stützt Prüfung","against"=>"Gegenbefund","context"=>"Kontext",_=>"unbekannt"};
        var visible=report.Hypotheses.Where(h=>includeOpen||h.Status!="open").ToArray();
        return $"Quelle: {report.Source} · {visible.Length}/{report.Hypotheses.Count} Hypothesen angezeigt\n\n"+
            (visible.Length==0?"Keine gerichteten Hinweise; offene Hypothesen einblenden.":string.Join("\n\n",visible.Select(h=>$"{h.Title} — {Label(h.Status)}\n"+string.Join("\n",h.Evidence.Select(e=>$"  {e.Id}: {e.State} / {Relation(e.Relation)} ({e.Detail})"))+"\n→ "+h.DistinguishingTest)))+"\n\n"+string.Join("\n",report.Limits);
    }
}
