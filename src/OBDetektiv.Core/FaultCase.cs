using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

// One manually associated vehicle and responder; offline input, never a hardware permit.
public record FaultSnapshot([property:JsonRequired] DateTimeOffset CapturedAt,
    [property:JsonRequired] string Responder,[property:JsonRequired] string Outcome,string? Raw=null);
public record FreezeSample([property:JsonRequired] int Pid,[property:JsonRequired] int Frame,[property:JsonRequired] string Raw);
public record FaultCaseInput([property:JsonRequired] string Schema,[property:JsonRequired] string Source,
    [property:JsonRequired] FaultSnapshot Current,FaultSnapshot? Previous=null,IReadOnlyList<FreezeSample>? Freeze=null);
public record FaultHint(string Code,string Area,string Check);
public record FaultDelta(IReadOnlyList<string> NewlyReported,IReadOnlyList<string> NotReportedLater,IReadOnlyList<string> ReportedBoth);
public record FreezeGroup(int Frame,string Status,string? TriggerCode,IReadOnlyList<FreezeFrameEvidence> Samples);
public record FaultCaseReport(string Schema,string Source,DateTimeOffset CapturedAt,string Responder,string Outcome,
    IReadOnlyList<string>? Codes,DateTimeOffset? PreviousCapturedAt,FaultDelta? Comparison,
    IReadOnlyList<FreezeGroup> FreezeFrames,IReadOnlyList<FaultHint> Hints,IReadOnlyList<string> Limits);

public static class FaultCases
{
    public const int MaxInputBytes=128*1024;
    private static readonly JsonSerializerOptions Strict=new(ReportJson.Options){PropertyNameCaseInsensitive=false,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    public static FaultCaseInput Parse(string json)
    {
        if(json is null||Encoding.UTF8.GetByteCount(json)>MaxInputBytes)throw new InvalidDataException("Befunddatei zu groß oder fehlt.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=12});
        void Check(JsonElement e){if(e.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in e.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Doppeltes JSON-Feld.");Check(p.Value);}}else if(e.ValueKind==JsonValueKind.Array)foreach(var x in e.EnumerateArray())Check(x);}
        Check(doc.RootElement);
        if(doc.RootElement.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Befund muss ein JSON-Objekt sein.");
        foreach(var name in new[]{"current","previous"})
        {
            if(!doc.RootElement.TryGetProperty(name,out var snapshot)||snapshot.ValueKind==JsonValueKind.Null)continue;
            if(snapshot.ValueKind!=JsonValueKind.Object||!snapshot.TryGetProperty("capturedAt",out var date)||date.ValueKind!=JsonValueKind.String)throw new InvalidDataException("Erfassungszeit fehlt.");
            var stamp=date.GetString()!;
            if(!stamp.EndsWith("Z",StringComparison.Ordinal)&&!(stamp.Length>=6&&(stamp[^6]=='+'||stamp[^6]=='-')&&stamp[^3]==':'))throw new InvalidDataException("Erfassungszeit mit expliziter Zeitzone erforderlich.");
        }
        var input=doc.RootElement.Deserialize<FaultCaseInput>(Strict)??throw new InvalidDataException("Leerer Befund.");
        _=Review(input);return input;
    }
    public static FaultCaseInput Load(string path){using var stream=File.OpenRead(path);if(stream.Length>MaxInputBytes)throw new InvalidDataException("Befunddatei zu groß.");using var reader=new StreamReader(stream);return Parse(reader.ReadToEnd());}
    private static IReadOnlyList<string>? Codes(FaultSnapshot s)
    {
        if(s is null||s.CapturedAt==default||s.Responder is not ("7E8" or "7E9" or "7EA" or "7EB" or "7EC" or "7ED" or "7EE" or "7EF"))throw new InvalidDataException("Erfassungszeit und nomineller 11-Bit-OBD-Antwortgeber erforderlich.");
        if(s.Outcome=="unavailable"){if(s.Raw is not null)throw new InvalidDataException("Keine Rohdaten bei fehlender Abfrage erwartet.");return null;}
        if(s.Outcome!="positive-response"||s.Raw is null)throw new InvalidDataException("Nur positive Mode-03-Nutzdaten oder explizit fehlende Abfrage unterstützt.");
        return ObdFaults.ParseHex(s.Raw).Codes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }
    public static FaultCaseReport Review(FaultCaseInput input)
    {
        if(input is null||input.Schema!="autodiag.fault-case.v1"||input.Source is not ("simulation" or "manual-unverified"))throw new InvalidDataException("Unbekannte Befundquelle oder Schema.");
        var current=input.Current;var codes=Codes(current);FaultDelta? delta=null;
        if(input.Previous is {} prev)
        {
            var old=Codes(prev);
            if(prev.Responder!=current.Responder||prev.CapturedAt>=current.CapturedAt)throw new InvalidDataException("Vergleich nur bei gleichem nominellen Antwortgeber und chronologischen Erfassungen.");
            if(old is not null&&codes is not null)delta=new(codes.Except(old).ToArray(),old.Except(codes).ToArray(),old.Intersect(codes).ToArray());
        }
        var freeze=input.Freeze??[];
        if(freeze.Count>128||freeze.Any(x=>x is null)||freeze.Select(x=>(x.Frame,x.Pid)).Distinct().Count()!=freeze.Count)throw new InvalidDataException("Maximal 128 eindeutige Frame/PID-Kombinationen.");
        var groups=freeze.GroupBy(x=>x.Frame).OrderBy(g=>g.Key).Select(g=>{
            var samples=g.OrderBy(x=>x.Pid).Select(x=>FreezeFrameOffline.Decode(x.Pid,x.Frame,x.Raw)).ToArray();
            var trigger=samples.SingleOrDefault(x=>x.Pid==2);
            var code=trigger?.TriggerCode;
            string state=trigger?.Outcome=="no-stored-frame-indicated"?"no-stored-frame-indicated":code is null?"trigger-unavailable":codes is null?"current-faults-unavailable":codes.Contains(code)?"code-match-unverified":"trigger-not-in-current-response";
            return new FreezeGroup(g.Key,state,code,samples);
        }).ToArray();
        var hints=(codes??[]).Select(Hint).ToArray();
        return new("autodiag.fault-case-report.v1",input.Source,current.CapturedAt,current.Responder,current.Outcome,codes,input.Previous?.CapturedAt,delta,groups,hints,
            ["Nur Standard-OBD Mode 03 und offline Mode 02; kein vollständiger VAG-Scan.","Fahrzeug, Antwortgeber, Zeitstempel und Freeze-Frame-Gruppierung sind manuell zugeordnet, nicht unabhängig bestätigt.","Ein Code-Treffer zwischen Mode 02 und 03 beweist weder Gleichzeitigkeit noch Ursache. Freeze Frame ist kein Live-Messwert.","Nicht erneut gemeldet bedeutet nicht repariert; fehlende Antwort bedeutet unbekannt.","Prüfhinweise sind keine Teilefreigabe. Bericht vor Weitergabe überprüfen."]);
    }
    internal static FaultHint Hint(string code)=>code switch
    {
        "P0571"=>new(code,"Tempomat / Bremssignal","Im Stand die Bremslichtfunktion und die dokumentierten Pedalsignale prüfen; danach die GRA-Freigabebedingungen vergleichen."),
        "P0562"=>new(code,"Bordnetz","Versorgungsspannung und Masseverbindungen unter dokumentierten Bedingungen vergleichen; Zeitpunkt des Fehlers beachten."),
        "P2181" or "P0125"=>new(code,"Kühlmittel","Temperaturverlauf und Sensorplausibilität bei bekannten Betriebsbedingungen prüfen. Kühlkreislauf in der Werkstatt beurteilen lassen."),
        _=>new(code,"Noch nicht klassifiziert","Bedeutung anhand passender ECU- und Fahrzeugdokumentation klären; keine Ursache aus dem Code allein ableiten.")
    };
    public static FaultCaseInput Demo()=>new("autodiag.fault-case.v1","simulation",
        new(new DateTimeOffset(2026,1,2,12,0,0,TimeSpan.Zero),"7E8","positive-response","430205710562"),
        new(new DateTimeOffset(2026,1,1,12,0,0,TimeSpan.Zero),"7E8","positive-response","430205712181"),
        [new(2,0,"4202000571"),new(5,0,"4205006B"),new(12,0,"420C001F40"),new(13,0,"420D0000"),new(66,0,"42420030D4")]);
    public static string Summary(FaultCaseReport r)
    {
        string ListCodes(IEnumerable<string> c)=>string.Join(", ",c.DefaultIfEmpty("keine"));
        var b=new StringBuilder();b.AppendLine($"Quelle: {r.Source} | {r.CapturedAt:O} | Antwortgeber {r.Responder}");
        b.AppendLine(r.Codes is null?"Keine gültige Abfrage – Fehlerstatus unbekannt.":"Gemeldete Standard-DTCs: "+ListCodes(r.Codes));
        if(r.Comparison is {} d){b.AppendLine("Neu gemeldet: "+ListCodes(d.NewlyReported));b.AppendLine("Nicht erneut gemeldet: "+ListCodes(d.NotReportedLater));b.AppendLine("In beiden: "+ListCodes(d.ReportedBoth));}
        else if(r.PreviousCapturedAt is not null)b.AppendLine("Vergleich nicht möglich: gültige Antwort fehlt.");
        foreach(var g in r.FreezeFrames){b.AppendLine($"Freeze Frame {g.Frame:X2} · {g.TriggerCode??"unbekannt"} · {g.Status}");foreach(var s in g.Samples){if(s.Measurement is {} m)b.AppendLine($"  {m.Label}: {m.Value?.ToString("0.##",CultureInfo.InvariantCulture)??"unbekannt"} {m.Unit}");else b.AppendLine($"  PID {s.Pid:X2}: {s.TriggerCode??s.Outcome}");}}
        foreach(var h in r.Hints)b.AppendLine($"{h.Code} · {h.Area}: {h.Check}");
        foreach(var l in r.Limits)b.AppendLine("• "+l);return b.ToString();
    }
    public static string Html(FaultCaseReport r)
    {
        string E(string? s)=>WebUtility.HtmlEncode(VinMask.Apply(s??"–"));
        string C(IEnumerable<string> values)=>E(string.Join(", ",values.DefaultIfEmpty("keine")));
        var b=new StringBuilder("<!doctype html><html lang=\"de\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>OBDetektiv · Befundbericht</title><style>body{font:15px system-ui;color:#17283d;max-width:900px;margin:32px auto;padding:0 20px;line-height:1.55}h1,h2{line-height:1.2}h2{border-bottom:1px solid #ccd5df;padding-bottom:7px;margin-top:30px}table{width:100%;border-collapse:collapse}th,td{text-align:left;padding:8px;border-bottom:1px solid #ddd;vertical-align:top}aside{background:#edf1f5;padding:12px}section{break-inside:avoid}@media print{body{margin:0;padding:0}aside{background:none;border:1px solid #777}}</style></head><body><h1>OBDetektiv · Werkstattbericht</h1>");
        b.Append("<aside><strong>Quelle: ").Append(E(r.Source)).Append("</strong><br>Offline-Auswertung · nicht unabhängig verifiziert<br>Erfasst: ").Append(E(r.CapturedAt.ToString("O"))).Append("<br>Antwortgeber: ").Append(E(r.Responder)).Append("</aside>");
        b.Append("<h2>Fehlerspeicher</h2><p>").Append(r.Codes is null?"Keine gültige Abfrage – unbekannt.":C(r.Codes)).Append("</p>");
        if(r.PreviousCapturedAt is {} t){b.Append("<h2>Historischer Vergleich</h2><p>Frühere Erfassung: ").Append(E(t.ToString("O"))).Append("</p>");if(r.Comparison is {} d)b.Append("<table><tr><th>Neu gemeldet</th><td>").Append(C(d.NewlyReported)).Append("</td></tr><tr><th>Nicht erneut gemeldet</th><td>").Append(C(d.NotReportedLater)).Append("</td></tr><tr><th>In beiden Antworten</th><td>").Append(C(d.ReportedBoth)).Append("</td></tr></table>");else b.Append("<p>Vergleich nicht möglich.</p>");}
        b.Append("<h2>Gespeicherte Momentwerte</h2>");if(r.FreezeFrames.Count==0)b.Append("<p>Keine Freeze-Frame-Daten übergeben.</p>");
        foreach(var g in r.FreezeFrames){b.Append("<section><h3>Frame ").Append(g.Frame.ToString("X2")).Append(" · ").Append(E(g.TriggerCode)).Append("</h3><p>").Append(E(g.Status)).Append("</p><table><thead><tr><th>Messgröße / PID</th><th>Wert / Status</th></tr></thead><tbody>");foreach(var s in g.Samples)b.Append("<tr><td>").Append(E(s.Measurement?.Label??$"PID {s.Pid:X2}")).Append("</td><td>").Append(E(s.Measurement is {} m?$"{m.Value?.ToString("0.##",CultureInfo.InvariantCulture)??"–"} {m.Unit}":s.TriggerCode??s.Outcome)).Append("</td></tr>");b.Append("</tbody></table></section>");}
        b.Append("<h2>Nächste Prüfungen</h2>");if(r.Hints.Count==0)b.Append("<p>Keine codespezifischen Hinweise verfügbar.</p>");else{b.Append("<table><thead><tr><th>Code / Bereich</th><th>Prüfhinweis</th></tr></thead><tbody>");foreach(var h in r.Hints)b.Append("<tr><td>").Append(E(h.Code+" · "+h.Area)).Append("</td><td>").Append(E(h.Check)).Append("</td></tr>");b.Append("</tbody></table>");}
        b.Append("<h2>Geltungsgrenzen</h2><ul>");foreach(var l in r.Limits)b.Append("<li>").Append(E(l)).Append("</li>");return b.Append("</ul><footer>OBDetektiv · MIT · Offline-Befund</footer></body></html>").ToString();
    }
    public static void SaveHtml(string path,FaultCaseReport report){if(!Path.GetExtension(path).Equals(".html",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("HTML-Dateiendung erforderlich.");using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(stream,new UTF8Encoding(false));writer.Write(Html(report));}
}
