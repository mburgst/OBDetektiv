using System.Globalization;
using System.Net;
using System.Text;
namespace OBDetektiv.Core;

public record CheckItem(string Module,string Signal,string Action,string Reason);
public record DiagnosticPlan(string Id,string Title,string Symptom,IReadOnlyList<CheckItem> Checks,string Limitation);
public static class Workshop
{
    public static IReadOnlyList<DiagnosticPlan> Plans {get;}=Array.AsReadOnly(new DiagnosticPlan[]{
        new("cruise","Tempomat / GRA","Keine Aktivierung oder sporadischer Ausfall",[
            new("16 / 01","Hebel EIN, AUS, SET, RESUME, CANCEL, +/−","Im Stand jede Funktion einzeln betätigen; beide Steuergeräte vergleichen.","Signalursprung von Weiterleitung unterscheiden."),
            new("01","Bremslicht- und Bremspedalsignal","Ruhezustand, gedrückt, wieder losgelassen vergleichen.","Eine unplausible Freigabe kann GRA verhindern."),
            new("01 / 02","Kupplung bzw. Getriebestatus","Schaltgetriebe: Kupplungssignal prüfen; Automatik: Status dokumentieren.","Getriebevariante zuerst bestätigen."),
            new("01 / 03 / 19","GRA-Freigabe, Sperrgrund, DTCs","Fehlerspeicher und Steuergeräteidentitäten auslesen; keine Fehler löschen.","Andere Systeme können die Freigabe verhindern.")],"OEM-Signaldefinitionen müssen zum konkreten ECU-Softwarestand passen. Keine Aktivierung im Stand erzwingen."),
        new("coolant","Kühlmittel / Thermostat","Temperatur erreicht selten 90 °C oder schwankt",[
            new("01","Kühlmittel- und Ansauglufttemperatur","Nach längerer Standzeit beide Werte und Außentemperatur notieren.","Plausibilität eines kalten Sensors prüfen."),
            new("01","Kühlmitteltemperatur, Drehzahl, Last","Vorhandene Aufzeichnungen mit Zeitbasis und Betriebsbedingungen vergleichen.","Warmlaufverhalten und Temperaturabfall unterscheiden."),
            new("01 / Werkstatt","Kühlerkreislauf und Sensoren","Bei auffälliger Kurve Thermostat, Sensoren und Kühlkreislauf gezielt prüfen lassen.","Temperatur allein beweist kein defektes Thermostat.")],"Keine Warmfahrprobe durch die Software; Wetter, Heizung, Last und Motorcode beeinflussen das Ergebnis."),
        new("consumption","Kraftstoffverbrauch / Motor","Erhöhter Verbrauch",[
            new("01","Kühlmittel, Last, Drehzahl, Luftmasse","Vorhandene Aufzeichnungen mit Streckenbedingungen vergleichen.","Kalter Betrieb und Lastunterschiede trennen."),
            new("01","Ladedruck Soll/Ist, Luftmasse Soll/Ist, Einspritzkorrekturen","Nur dokumentierte OEM-Signale nach Identifikation verwenden.","Sensor-, Regelungs- und Zylinderabweichungen eingrenzen."),
            new("Werkstatt","Reifendruck, Bremsfreigängigkeit, Wartung","Mechanische Einflüsse prüfen lassen.","Verbrauch hat nicht nur elektronische Ursachen.")],"Keine Verbrauchsberechnung aus Luftmasse allein beim Diesel; keine Eingriffe in Emissionssysteme."),
        new("battery","Batterie / Startprobleme","Startprobleme oder Unterspannungsfehler",[
            new("Adapter","OBD-Versorgung","Mit Adapterprobe Spannung dokumentieren; Kontakt und Versorgung prüfen.","OBD-Spannung ist nicht identisch mit kalibrierter Klemmenspannung."),
            new("01 / 19","Steuergerätespannung, Unterspannungs-DTCs","Verfügbare Werte mit Zeitpunkt vergleichen.","Gemeinsame Versorgungsprobleme erkennen."),
            new("Werkstatt","Batterie- und Ladesystemtest","Bei Auffälligkeit einen fachgerechten Belastungs- und Ladesystemtest durchführen lassen.","Spannung allein bestimmt keinen Batteriezustand.")],"Kein automatischer Start- oder Belastungstest."),
        new("boost","Ladedruck / Leistung","Leistungsverlust oder unplausible Motorlast",[
            new("01","Saugrohrdruck absolut und Umgebungsdruck","Vorhandene Daten auf Plausibilität vergleichen.","Absolutdruck ist nicht relativer Ladedruck."),
            new("01","Soll-/Ist-Ladedruck, Drehzahl, Last","Synchron aufgezeichnete, dokumentierte OEM-Werte auswerten.","Regelabweichungen von Betriebsbedingungen trennen.")],"Standard-PID MAP allein reicht nicht für eine Turboladerdiagnose."),
        new("injection","Einspritzung / Laufruhe","Unruhiger Motorlauf",[
            new("01","Drehzahl, Kühlmittel, Fehlercodes","Betriebszustand und vorhandene Messwerte dokumentieren.","Kaltlauf von reproduzierbarer Abweichung unterscheiden."),
            new("01","Zylinderkorrekturen, Raildruck Soll/Ist","ECU-spezifische Definitionen und Herstellervorgaben prüfen.","Korrekturwert allein beweist keinen defekten Injektor.")],"Keine Stellgliedtests oder Eingriffe in das Kraftstoffsystem.")
    });
    public static DiagnosticPlan Get(string id)=>Plans.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Unbekannter Diagnosebereich.");
    public static string Describe(DiagnosticPlan p)=>p.Symptom+"\n\n"+string.Join("\n\n",p.Checks.Select((c,i)=>$"{i+1}. [{c.Module}] {c.Signal}\n{c.Action}\nWarum: {c.Reason}"))+"\n\nGrenze: "+p.Limitation;
}
public record SignalEvidence(string Step,string Channel,bool? Before,bool? During,bool? After);
public record SignalFinding(string Step,string Result,string NextCheck);
public record SignalAssessment(string Source,IReadOnlyList<SignalEvidence> Evidence,IReadOnlyList<SignalFinding> Findings,string Limitation);
public static class SignalMatrix
{
    private const string Header="step;channel;before;during;after";
    public const string Template=Header+"\non;16;;;\non;01;;;\nset;16;;;\nset;01;;;\nresume;16;;;\nresume;01;;;\nplus;16;;;\nplus;01;;;\nminus;16;;;\nminus;01;;;\ncancel;16;;;\ncancel;01;;;\noff;16;;;\noff;01;;;\nbrake-light;01;;;\nbrake-pedal;01;;;\nclutch;01;;;";
    private static readonly string[] Steps=["on","off","set","resume","plus","minus","cancel","brake-light","brake-pedal","clutch"];
    private static bool? ParseBit(string s)=>s.AsSpan().Trim() switch{"0"=>false,"1"=>true,""=>null,"?"=>null,_=>throw new InvalidDataException("Nur 0, 1, leer oder ? als Signal zulässig.")};
    public static SignalAssessment Analyze(string text)
    {
        if(text is null||text.Length>16000)throw new InvalidDataException("Signalmatrix fehlt oder ist zu groß.");
        var lines=text.Replace("\r","").Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(lines.Length<1||lines[0]!=Header)throw new InvalidDataException("Kopfzeile fehlt oder ist falsch.");
        var data=new List<SignalEvidence>();var keys=new HashSet<(string,string)>();
        foreach(var line in lines.Skip(1)){var f=line.Split(';');if(f.Length!=5||!Steps.Contains(f[0])||f[1] is not ("01" or "16")||(f[0] is "brake-light" or "brake-pedal" or "clutch")&&f[1]!="01"||!keys.Add((f[0],f[1])))throw new InvalidDataException("Ungültige oder doppelte Zeile: "+line);data.Add(new(f[0],f[1],ParseBit(f[2]),ParseBit(f[3]),ParseBit(f[4])));}
        var findings=new List<SignalFinding>();
        foreach(var step in Steps){var motor=State(data.SingleOrDefault(e=>e.Step==step&&e.Channel=="01"));var column=State(data.SingleOrDefault(e=>e.Step==step&&e.Channel=="16"));bool pedal=step is "brake-light" or "brake-pedal" or "clutch";
            if(pedal){findings.Add(motor switch{"expected"=>new(step,"Normalisierter Signalverlauf wie erwartet","Zweiten Bremskanal bzw. Freigabestatus prüfen; Kupplung bei Automatik nicht anwendbar."),"missing"=>new(step,"Keine vollständigen Daten","Fehlendes Signal erfassen oder Nichtanwendbarkeit dokumentieren."),_=>new(step,"Signalverlauf auffällig","Signaldefinition, Pedalschalter und Verkabelung prüfen; kein Teiletausch allein aus diesem Befund.")});continue;}
            findings.Add((column,motor) switch{("expected","expected")=>new(step,"Beide normalisierten Signalverläufe wie erwartet","GRA-Freigabe separat prüfen."),("expected","unchanged")=>new(step,"Lenksäule reagiert, Motorwert unverändert","Signalweiterleitung, ECU-Zuordnung und Freigabe prüfen."),("unchanged","unchanged")=>new(step,"Beide Werte unverändert","Hebel, J527, Zuordnung und Leitungen prüfen."),_ when column=="missing"||motor=="missing"=>new(step,"Vergleich unvollständig","Fehlende Vorher-/Während-/Nachher-Werte nachtragen."),_=>new(step,"Abweichender Signalverlauf","Zuordnung, Polarität, Bedienfolge und Signalpfad prüfen.")});}
        return new("manual-unverified",data,findings,"Nur manuell übernommene, auf aktiv=1 normalisierte Signale. Keine automatische ECU-Abfrage, keine Herkunftsprüfung. EIN/AUS bleiben nach Betätigung im neuen Zustand; Taster kehren zurück. OEM-Messwertdefinitionen sind nicht enthalten.");
    }

    internal static string State(SignalEvidence? e)
    {
        if(e is null || e.Before is null || e.During is null || e.After is null) return "missing";
        var expected = e.Step == "off" ? (true,false,false) : e.Step == "on" ? (false,true,true) : (false,true,false);
        if ((e.Before.Value,e.During.Value,e.After.Value) == expected) return "expected";
        return e.Before == e.During && e.During == e.After ? "unchanged" : "unexpected";
    }

    internal static bool RemovesKnown(SignalEvidence before,SignalEvidence? after)=>
        (before.Before.HasValue&&after?.Before is null)||(before.During.HasValue&&after?.During is null)||
        (before.After.HasValue&&after?.After is null);

    internal static string Serialize(IEnumerable<SignalEvidence> rows)
    {
        static string Bit(bool? b)=>b is null?"?":b.Value?"1":"0";
        return string.Join("\n",new[]{Header}.Concat(rows.OrderBy(x=>x.Step,StringComparer.Ordinal)
            .ThenBy(x=>x.Channel,StringComparer.Ordinal)
            .Select(e=>$"{e.Step};{e.Channel};{Bit(e.Before)};{Bit(e.During)};{Bit(e.After)}")));
    }
}
public record MetricStats(string Key,string Unit,int Available,int Total,double? Min,double? Max,double? First,double? Last);
public record TelemetryReview(string Source,double DurationSeconds,IReadOnlyList<MetricStats> Metrics,IReadOnlyList<string> Observations,IReadOnlyList<string> Limits);
public static class RecordingReview
{
    internal static double? TemperatureChange(MetricStats coolant, double duration) =>
        duration > 0 && coolant.First is double start && coolant.Last is double end && coolant.Available >= 2
            ? end - start : null;

    internal static bool SustainedCold(MetricStats coolant, MetricStats rpm, double duration) =>
        duration >= 600 && coolant.Available == coolant.Total && coolant.Max is double max && max < 75 &&
        rpm.Available == rpm.Total && rpm.Min is double minRpm && minRpm > 500;

    public static TelemetryReview Analyze(TelemetryRecording r){Telemetry.Validate(r);var metrics=ObdMode01.Pids.Select(p=>{var stats=TelemetryComparison.Describe(r.Frames,p.Key);return new MetricStats(p.Key,p.Unit,stats.Available,stats.Frames,stats.Minimum,stats.Maximum,r.Frames[0].Values.Single(v=>v.Id==p.Key).Value,r.Frames[^1].Values.Single(v=>v.Id==p.Key).Value);}).ToArray();var duration=(r.Frames[^1].CapturedAt-r.Frames[0].CapturedAt).TotalSeconds;var obs=new List<string>();var t=metrics.Single(m=>m.Key=="coolant");var rpm=metrics.Single(m=>m.Key=="rpm");
        obs.Add($"{r.Frames.Count} Rahmen über {duration:F1} s; {metrics.Sum(m=>m.Available)} / {metrics.Sum(m=>m.Total)} Werte verfügbar.");
        if(t.First is double first&&t.Last is double last&&duration>0)obs.Add($"Kühlmittel: {first:F1} → {last:F1} °C, Änderung {last-first:+0.0;-0.0;0.0} °C.");
        if (SustainedCold(t, rpm, duration))
            obs.Add("In diesem mindestens zehnminütigen Ausschnitt bleibt die gemessene Kühlmitteltemperatur unter 75 °C bei durchgehend erfasster Drehzahl über 500/min. Kontext prüfen; kein Thermostatnachweis.");
        if(duration<600)obs.Add("Zeitfenster für belastbare Warmlaufaussage zu kurz; mindestens längere Aufzeichnung mit dokumentierten Bedingungen erforderlich.");
        if(metrics.Any(m=>m.Available<m.Total))obs.Add("Messwertlücken vorhanden; fehlend bedeutet nicht null oder fehlerfrei.");
        return new(r.Source,duration,metrics,obs,["Nur deskriptive Statistik; 75 °C / 600 s sind heuristische Anzeigegrenzen, keine Audi-Spezifikation.","Keine automatische Bauteildiagnose. Außentemperatur, Last, Heizung und Sensorabweichungen berücksichtigen.",r.Source==Demo.Source?"Simulation, kein realer Befund.":"Importierte Quelle; Fahrzeugidentität und Herkunft nicht unabhängig geprüft."]);}
}
public static class WorkshopHtml
{
    public static string Render(string title,string source,string body){string E(string s)=>WebUtility.HtmlEncode(VinMask.Apply(s));return "<!doctype html><html lang=\"de\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>"+E(title)+"</title><style>body{font:16px system-ui;max-width:900px;margin:40px auto;padding:0 20px;color:#162338}pre{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.55}small{color:#516178}@media print{body{margin:0}}</style><h1>"+E(title)+"</h1><p><strong>Quelle: "+E(source)+"</strong></p><small>OBDetektiv · "+DateTimeOffset.UtcNow.ToString("O",CultureInfo.InvariantCulture)+" · keine Teilefreigabe</small><hr><pre>"+E(body)+"</pre></html>";}
    public static void Save(string path,string title,string source,string body){if(!Path.GetExtension(path).Equals(".html",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("HTML-Dateiendung erforderlich.");OfflineEvidenceFiles.SaveHtml(path, Render(title, source, body));}
}
