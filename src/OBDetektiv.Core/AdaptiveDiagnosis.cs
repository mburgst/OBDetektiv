using System.Globalization;

namespace OBDetektiv.Core;

public enum EvidenceState { Missing, Expected, Unchanged, Unexpected, NotApplicable, Observed }
public enum AdviceKind { Clarify, Collect, Verify, Workshop }
public record AgentEvidence(string Id, EvidenceState State, string Detail);
public record AgentAdvice(string Id, AdviceKind Kind, int Priority, string Reason, string Action, IReadOnlyList<string> EvidenceIds);
public record AgentReport(string Schema, string Topic, string Source, IReadOnlyList<AgentEvidence> Evidence,
    IReadOnlyList<AgentAdvice> Suggestions, AgentAdvice? NextStep, IReadOnlyList<string> Limits);

// Deterministic, offline only. Advice is text, never an executable command or hardware request.
public static class AdaptiveDiagnosis
{
    private static AgentReport Finish(string topic,string source,List<AgentEvidence> facts,List<AgentAdvice> advice,params string[] limits)
    {
        if(source=="simulation")advice=advice.Select(x=>x with{Action="Nur als Demo-Prüfplan: "+x.Action}).ToList();
        var ordered=advice.OrderBy(x=>x.Priority).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        return new("autodiag.agent.v1",topic,source,facts.ToArray(),ordered,ordered.FirstOrDefault(),
            [..limits,"Keine automatische Fahrzeugabfrage, kein Nachweis eines defekten Bauteils. Vorschläge vor Ausführung prüfen."]);
    }
    private static void Add(List<AgentAdvice> a,string id,AdviceKind kind,int priority,string reason,string action,params string[] evidence)
        =>a.Add(new(id,kind,priority,reason,action,evidence));
    private static EvidenceState Classify(SignalEvidence? e)
    {
        if(e is null||e.Before is not bool b||e.During is not bool d||e.After is not bool r)return EvidenceState.Missing;
        var expected=e.Step switch{"on"=>(false,true,true),"off"=>(true,false,false),_=>(false,true,false)};
        return (b,d,r)==expected?EvidenceState.Expected:b==d&&d==r?EvidenceState.Unchanged:EvidenceState.Unexpected;
    }
    private static string Bits(SignalEvidence? e)
    {
        string B(bool? v)=>v is null?"?":v.Value?"1":"0";
        return e is null?"Keine Zeile":$"{B(e.Before)} / {B(e.During)} / {B(e.After)}";
    }
    public static AgentReport Cruise(string csv,string gearbox="unknown")
    {
        if(gearbox is not ("unknown" or "manual" or "automatic"))throw new InvalidDataException("Getriebe: unknown, manual oder automatic.");
        var matrix=SignalMatrix.Analyze(csv);var facts=new List<AgentEvidence>();var advice=new List<AgentAdvice>();
        var indexed=matrix.Evidence.ToDictionary(e=>(e.Step,e.Channel));
        EvidenceState Read(string step,string module)
        {
            indexed.TryGetValue((step,module),out var e);
            var s=step=="clutch"&&gearbox=="automatic"?EvidenceState.NotApplicable:Classify(e);
            facts.Add(new($"{step}.{module}",s,s==EvidenceState.NotApplicable?"Automatik laut Eingabe; Kupplungspedal nicht anwendbar":Bits(e)));return s;
        }
        foreach(var step in new[]{"brake-light","brake-pedal","clutch"})
        {
            var s=Read(step,"01");var key=step+".01";
            if(step=="clutch"&&gearbox=="unknown") {Add(advice,"gearbox",AdviceKind.Clarify,25,"Getriebevariante unbekannt","Schaltgetriebe oder Automatik bestätigen; Kupplungssignal nicht voraussetzen.",key);continue;}
            if(s is EvidenceState.Unchanged or EvidenceState.Unexpected)
                Add(advice,"verify-"+step,AdviceKind.Verify,10,"Pedalsignal weicht vom erwarteten normalisierten Verlauf ab","Messwertdefinition, Polarität, Bedienfolge und beide Bremssignale bzw. Kupplungsschalter im Stand überprüfen.",key);
            else if(s==EvidenceState.Missing) Add(advice,"collect-"+step,AdviceKind.Collect,40,"Pedalsignal unvollständig","Dokumentierten Vorher-/Während-/Nachher-Wert erfassen, sofern verfügbar.",key);
        }
        foreach(var step in new[]{"on","off","set","resume","cancel","plus","minus"})
        {
            var a=Read(step,"16");var b=Read(step,"01");var keys=new[]{step+".16",step+".01"};
            if(a==EvidenceState.Missing||b==EvidenceState.Missing)
                Add(advice,"collect-"+step,AdviceKind.Collect,50,"Steuergerätevergleich unvollständig","Fehlende normalisierte Werte derselben Bedienhandlung erfassen; kombinierte oder nicht unterstützte Signale nicht als Defekt werten.",keys);
            if(a==EvidenceState.Expected&&b==EvidenceState.Unchanged)
                Add(advice,"transfer-"+step,AdviceKind.Verify,15,"Lenksäulensignal plausibel, Motorwert unverändert","ECU-Zuordnung, Messwertdefinition und Signalpfad prüfen; erst danach Weiterleitungsfehler erwägen.",keys);
            else if(a==EvidenceState.Unchanged&&b==EvidenceState.Unchanged)
                Add(advice,"lever-"+step,AdviceKind.Verify,15,"Beide normalisierten Werte unverändert","Bedienfolge, Messwertdefinition, Hebel und J527-Signalursprung prüfen.",keys);
            else if((a is EvidenceState.Unchanged or EvidenceState.Unexpected) || (b is EvidenceState.Unchanged or EvidenceState.Unexpected))
                Add(advice,"verify-"+step,AdviceKind.Verify,20,"Mindestens ein Signalverlauf auffällig","Signalzuordnung, Polarität und Betätigung prüfen; fehlende Gegenmessung verhindert Lokalisierung.",keys);
        }
        Add(advice,"gra-inhibit",AdviceKind.Collect,80,"Hebelsignale allein belegen keine Freigabe","Dokumentierten GRA-Sperrgrund, ECU-Identitäten und Fehlerspeicher 01/03/16/19 separat erfassen. Keine Aktivierung im Stand erzwingen.");
        return Finish("cruise","manual-unverified",facts,advice,matrix.Limitation,"Keine automatische Korrelation mit anderen Sitzungen. Prioritäten sind Prüf-Reihenfolge, keine Fehlerwahrscheinlichkeit.");
    }
    public static AgentReport CruiseDemo(DiagnosticReport report)
    {
        // Reuse report parser to validate the existing format; never promote demo to manual evidence.
        report=ReportJson.Parse(ReportJson.Serialize(report));var facts=new List<AgentEvidence>();var advice=new List<AgentAdvice>();
        foreach(var s in report.Results)
        {
            var expected=s.Id=="off"?(true,false):(false,true);
            var state=s.Observation is Observation.Missing or Observation.NotTested||s.Before is null||s.During is null?EvidenceState.Missing:
                (s.Before.Value,s.During.Value)==expected?EvidenceState.Expected:s.Before==s.During?EvidenceState.Unchanged:EvidenceState.Unexpected;
            facts.Add(new(s.Id,state,"Synthetischer Vorher-/Während-Wert"));
            if(state==EvidenceState.Missing)Add(advice,"demo-collect-"+s.Id,AdviceKind.Collect,50,"Demo-Schritt ohne vollständige Daten","Synthetischen Prüfschritt ergänzen.",s.Id);
            else if(state!=EvidenceState.Expected)Add(advice,"demo-verify-"+s.Id,AdviceKind.Verify,10,"Synthetische Abweichung","Im Simulationsmodus Signaldefinition und Prüfschritt nachvollziehen.",s.Id);
        }
        Add(advice,"demo-limit",AdviceKind.Clarify,80,"Demo besitzt keine realen GRA-Freigabedaten","Für Fahrzeugdiagnose getrennte echte oder manuell übernommene Daten verwenden.");
        return Finish("cruise","simulation",facts,advice,"Nur synthetische Daten; keine Aussage über das Fahrzeug.");
    }
    public static AgentReport TelemetryReview(string topic,TelemetryRecording recording,string context="unknown")
    {
        if(topic is not ("coolant" or "battery"))throw new InvalidDataException("Messwertthema: coolant oder battery.");
        if(context!="unknown" && !(topic=="coolant"?context is "cold-start" or "warm-engine":context is "rested-engine-off" or "engine-running"))throw new InvalidDataException("Betriebskontext passt nicht zum Thema.");
        Telemetry.Validate(recording);var review=RecordingReview.Analyze(recording);
        var facts=new List<AgentEvidence>();var advice=new List<AgentAdvice>();
        string[] required=topic=="coolant"?["coolant","iat","rpm","load","speed"]:["voltage","rpm"];
        foreach(var key in required)
        {
            var m=review.Metrics.Single(x=>x.Key==key);
            string F(double? x)=>x?.ToString("0.##",CultureInfo.InvariantCulture)??"?";
            facts.Add(new(key,m.Available==0?EvidenceState.Missing:EvidenceState.Observed,$"{m.Available}/{m.Total}; min {F(m.Min)}, max {F(m.Max)}, erster {F(m.First)}, letzter {F(m.Last)} {m.Unit}"));
            if(m.Available<m.Total)Add(advice,"coverage-"+key,AdviceKind.Collect,m.Available==0?10:30,"Messwert fehlt ganz oder teilweise","Unterstützung, Datenqualität und Erfassungsbedingungen prüfen; fehlende Werte nicht als Null interpretieren.",key);
        }
        facts.Add(new("context",context=="unknown"?EvidenceState.Missing:EvidenceState.Observed,"Manuell angegebener, nicht verifizierter Kontext: "+context));
        if(review.DurationSeconds<=0)Add(advice,"time-series",AdviceKind.Collect,20,"Keine positive Aufzeichnungsdauer","Vorhandene zeitlich geordnete Aufzeichnung ergänzen; Snapshot ist kein Verlauf.");
        if(topic=="coolant")
        {
            if(context=="unknown")Add(advice,"cold-context",AdviceKind.Clarify,40,"Kaltstart und Umgebung nicht durch Datenformat bestätigt","Standzeit, Außentemperatur, Heizung, Last und Betriebsbedingungen dokumentieren.","context","coolant","iat","rpm");
            var t=review.Metrics.Single(x=>x.Key=="coolant");
            if(review.DurationSeconds>0&&t.First is double start&&t.Last is double end&&t.Available>=2)
            {
                var delta=end-start;facts.Add(new("coolant-delta",EvidenceState.Observed,$"Ende minus Anfang: {delta.ToString("0.##",CultureInfo.InvariantCulture)} °C"));
                if(context=="cold-start"&&delta<=0)Add(advice,"warmup-no-rise",AdviceKind.Verify,35,"Im als Kaltstart beschriebenen Verlauf kein Nettoanstieg","Dauer, Motorlauf, Umgebung und Sensorplausibilität überprüfen; kurze oder unterbrochene Aufzeichnung kann dies erklären.","context","coolant-delta","rpm");
                if(context=="warm-engine"&&delta<0)Add(advice,"warm-drop",AdviceKind.Verify,35,"Im als warm beschriebenen Verlauf fällt der Endwert unter den Anfangswert","Temperaturverlauf mit Last, Heizung und Betriebszustand vergleichen; Messrauschen oder Abkühlung sind möglich. Keine Thermostatdiagnose allein daraus.","context","coolant-delta","load");
            }
            Add(advice,"coolant-compare",AdviceKind.Verify,60,"Temperaturverlauf allein identifiziert kein Thermostat","Bei vergleichbaren vorhandenen Aufzeichnungen Verlauf und Abfall vergleichen; Sensor und Kühlsystem ggf. fachgerecht prüfen lassen.","coolant","load","rpm");
        }
        else
        {
            if(context=="unknown")Add(advice,"voltage-context",AdviceKind.Clarify,40,recording.Source==ExternalMeasurements.Source?"Herkunft der zugeordneten Spannungsmessung nicht bestätigt":"Spannung stammt vom Motorsteuergerät, nicht zwingend von Batterieklemmen","Zündung, Motorlauf, Ruhezeit, Verbraucher und Temperatur dokumentieren.","context","voltage","rpm");
            else Add(advice,"voltage-crosscheck",AdviceKind.Verify,40,"Betriebskontext manuell angegeben","Steuergerätespannung bei diesem Betriebszustand mit fachgerecht gemessener Klemmenspannung vergleichen.","context","voltage","rpm");
            Add(advice,"battery-test",AdviceKind.Workshop,60,"Batteriezustand und Ladeleistung aus diesen Daten nicht nachweisbar","Bei Startproblemen fachgerechten Batterie- und Ladesystemtest durchführen lassen.","voltage");
        }
        var source=recording.Source=="simulation"?"simulation":recording.Source==ExternalMeasurements.Source?ExternalMeasurements.Source:"unverified-obd-mode01";
        return Finish(topic,source,facts,advice,"Keine herstellerbezogenen Grenzwerte ohne Motor-/ECU-Identifikation. Messrahmen können sequenzielle Abfragen enthalten.",source=="simulation"?"Nur synthetische Daten; keine Aussage über das Fahrzeug.":"Importierte Quelle nicht unabhängig verifiziert; keine aktuelle Live-Messung.");
    }
    public static AgentReport Faults(ObdFaultReport report)
    {
        var source=ObdFaults.HistorySource(report);
        var facts=new List<AgentEvidence>{new("dtc-count",EvidenceState.Observed,$"{report.Codes.Count} gemeldete Standard-DTCs")};
        var advice=new List<AgentAdvice>();
        foreach(var code in report.Codes.Distinct().Order(StringComparer.Ordinal))facts.Add(new("dtc-"+code,EvidenceState.Observed,code));
        if(report.Codes.Count>0)Add(advice,"dtc-context",AdviceKind.Verify,20,"Standard-DTCs gemeldet","Bedeutung und Kontext anhand fahrzeugspezifischer Dokumentation klären; keine Fehler löschen.","dtc-count");
        Add(advice,"oem-scan",AdviceKind.Collect,50,"Standard-OBD deckt nicht alle Steuergeräte ab","Separaten dokumentierten OEM-Fehlerspeicher erfassen, wenn verifiziert verfügbar.","dtc-count");
        return Finish("faults",source,facts,advice,"Keine vollständige VAG-Diagnose. Leere Liste ist keine Freigabe. Daten können historisch sein.");
    }
}
