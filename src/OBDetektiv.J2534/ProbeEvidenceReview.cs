using System.Text;
using System.Text.Json;

namespace OBDetektiv.J2534;

public sealed record SavedProbeObservation(string ReportedSource,string Firmware,string DllVersion,string ApiVersion,
    double? SupplyVoltage,string? VoltageStatus,ProbeAssessment Assessment)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DriverSha256{get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? VoltageUtc{get;init;}
}
public sealed record SavedProbeJournal(string State,string Association,JournalReview Review)
{
    public ProbeTimeline? Timeline {get;init;}
}
public sealed record ProbeEvidenceReport(string Schema,string Source,SavedProbeObservation? Result,SavedProbeJournal? Journal,string NextCheck,string Limitation);

// Imported evidence is a separate projection. It is never consumed by hardware eligibility checks.
public static class ProbeEvidenceReview
{
    public const int MaxResultBytes=16384;
    private static readonly string[] ResultFields=["source","driverId","firmware","dllVersion","apiVersion","status",
        "supplyVoltage","voltageStatus","assessment","journalRunId","driverSha256","voltageUtc"];
    private static readonly string[] ProbeStages=["Open","Version","Voltage","Close"];

    public static ProbeEvidenceReport Load(string? resultPath,string? journalPath)
    {
        if(resultPath is null&&journalPath is null)throw new InvalidDataException("Adapterantwort oder Worker-Journal auswählen.");
        var result=resultPath is null?null:LoadResult(resultPath);
        var journal=journalPath is null?null:WorkerJournalReview.Load(journalPath);
        string? filename=journalPath is null?null:Path.GetFileNameWithoutExtension(journalPath);
        return Build(result,journal,filename);
    }

    private static ProbeResult LoadResult(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>MaxResultBytes)throw new InvalidDataException("Adapterantwort zu groß.");
        var bytes=new byte[checked((int)stream.Length)+1];
        int read=stream.ReadAtLeast(bytes,bytes.Length,false);
        if(read!=bytes.Length-1)throw new InvalidDataException("Adapterantwort während des Lesens verändert.");
        return ParseResult(new UTF8Encoding(false,true).GetString(bytes,0,read).TrimStart('\uFEFF'));
    }

    internal static ProbeResult ParseResult(string text)
    {
        if(Encoding.UTF8.GetByteCount(text)>MaxResultBytes)throw new InvalidDataException("Adapterantwort zu groß.");
        using var doc=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=5});
        var root=doc.RootElement;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Any(x=>!ResultFields.Contains(x.Name)||!seen.Add(x.Name)))
            throw new InvalidDataException("Unbekannte oder doppelte Felder in der Adapterantwort.");
        string? ReadText(string name,int max,bool optional=false)
        {
            if(!root.TryGetProperty(name,out var field)||field.ValueKind==JsonValueKind.Null)
            {
                if(optional)return null;
                throw new InvalidDataException("Pflichtfeld in der Adapterantwort fehlt.");
            }
            if(field.ValueKind!=JsonValueKind.String||field.GetString() is not {} value||value.Length>max||value.Any(char.IsControl))
                throw new InvalidDataException("Ungültiges Textfeld in der Adapterantwort.");
            return value;
        }
        string source=ReadText("source",32)!;
        if(source!="hardware-probe")throw new InvalidDataException("Gespeicherte OBDetektiv-Adapterantwort erwartet.");
        string driver=ReadText("driverId",512)!;
        if(string.IsNullOrWhiteSpace(driver))throw new InvalidDataException("Treiberreferenz in der Adapterantwort fehlt.");
        double? volts=null;
        if(root.TryGetProperty("supplyVoltage",out var voltage)&&voltage.ValueKind!=JsonValueKind.Null)
        {
            if(voltage.ValueKind!=JsonValueKind.Number||!voltage.TryGetDouble(out var value)||!double.IsFinite(value)||value is <0 or >40)
                throw new InvalidDataException("Spannungswert außerhalb des Formats der Adapterantwort.");
            volts=value;
        }
        string? run=ReadText("journalRunId",32,true);
        if(run is not null&&!Guid.TryParseExact(run,"N",out _))throw new InvalidDataException("Ungültige Journal-ID in der Adapterantwort.");
        string? sha=ReadText("driverSha256",64,true);
        DateTimeOffset? voltageUtc=null;
        if(ReadText("voltageUtc",48,true) is {} utc)
        {
            if(volts is null || ReadText("voltageStatus",256,true)!="ok" ||
               !(utc.EndsWith('Z') || utc.EndsWith("+00:00",StringComparison.Ordinal)) ||
               !root.GetProperty("voltageUtc").TryGetDateTimeOffset(out var stamp) || stamp==DateTimeOffset.MinValue)
                throw new InvalidDataException("Ungültige UTC-Zeit der Spannungsmessung.");
            voltageUtc=stamp;
        }
        if(sha is not null&&!ProbeDriverBinding.IsSha256(sha))throw new InvalidDataException("Ungültiger DLL-Fingerabdruck in der Adapterantwort.");
        // The serialized assessment is informational. Recompute from the imported fields.
        return new(source,driver,ReadText("firmware",256)!,ReadText("dllVersion",256)!,ReadText("apiVersion",256)!,
            ReadText("status",512)!,volts,ReadText("voltageStatus",256,true)){JournalRunId=run,DriverSha256=sha,VoltageUtc=voltageUtc};
    }

    private static ProbeEvidenceReport Build(ProbeResult? result,JournalReview? journal,string? journalName)
    {
        var observation=result is null?null:new SavedProbeObservation(result.Source,result.Firmware,result.DllVersion,result.ApiVersion,
            result.SupplyVoltage,result.VoltageStatus,result.Assessment){DriverSha256=result.DriverSha256,VoltageUtc=result.VoltageUtc};
        SavedProbeJournal? evidence=null;
        if(journal is not null)
        {
            string association="journal-only";
            if(result is not null)
                association=Guid.TryParseExact(result.JournalRunId,"N",out var answerId)&&Guid.TryParseExact(journalName,"N",out var fileId)
                    ?answerId==fileId?"matching-recorded-id":"id-mismatch":"unlinked";
            var state=JournalState(journal);
            evidence=new(state,association,journal)
            {
                Timeline=state is "different-operation" or "no-probe-phases"?null:ProbeTimeline.Read(journal)
            };
        }
        string next=NextCheck(observation,evidence);
        return new("autodiag.probe-evidence-review.v1","offline-unverified",observation,evidence,next,
            "Die Journal-ID ist ein Dateizuordnungshinweis. Protokollierte Phasenrückkehr belegt weder die Adapterfreigabe noch einen Spannungswert. Die Auswertung löst keine Hardwareoperation aus.");
    }

    private static string JournalState(JournalReview journal)
    {
        var native=journal.Events.Where(x=>x.Stage!="Process").ToArray();
        if(native.Any(x=>!ProbeStages.Contains(x.Stage)))return "different-operation";
        if(native.Length==0)return "no-probe-phases";
        if(native.Any(x=>x is {Stage:"Close",State:"Failed"}))return "close-failed";
        string[] stages=native.Any(x=>x.Stage=="Voltage")?ProbeStages:["Open","Version","Close"];
        var expected=stages.SelectMany(stage=>new[]{(stage,"Enter"),(stage,"Completed")});
        return journal.ProcessStatus=="Completed"&&journal.Warnings.Count==0&&native.Select(x=>(x.Stage,x.State)).SequenceEqual(expected)
            ?"probe-phases-returned":"incomplete-probe";
    }

    private static string NextCheck(SavedProbeObservation? result,SavedProbeJournal? journal)
    {
        if(journal?.Association=="id-mismatch")return "Journal-ID und Dateiname weichen ab. Passendes Protokoll suchen und beide Dateien getrennt beurteilen.";
        if(result is not null&&journal?.Association=="unlinked")return "Zuordnung des Journals ist offen. Herkunft der Dateien klären und die gespeicherte Adapterantwort separat prüfen.";
        if(journal?.State=="close-failed")return "Das Journal meldet einen Fehler beim Schließen. Adapterzustand und lokale Fehlermeldung prüfen.";
        if(journal?.State=="different-operation")return "Das Journal enthält Phasen einer anderen Operation. Das Journal der Adapterprobe auswählen.";
        if(journal?.Timeline is {Finding:not "returned"} timeline)return timeline.Advice;
        if(journal?.State is "no-probe-phases" or "incomplete-probe")return "Die Probephasen sind nicht vollständig dokumentiert. Letzten Eintrag, lokale Fehlermeldung und Adapterzustand prüfen.";
        if(result is null)return "Die gespeicherte Adapterantwort ergänzen. Das Journal belegt weder API noch Versorgungsspannung.";
        return result.Assessment.State=="within-development-limits"
            ?"Gespeicherten Befund mit den Bedingungen des ursprünglichen Tests abgleichen. Eine weitere Operation erfordert eine eigene Freigabe."
            :result.Assessment.Detail;
    }

    public static string Summary(ProbeEvidenceReport report)
    {
        string result=report.Result is {} r
            ?$"Adapterantwort · API {r.ApiVersion} · Firmware {r.Firmware} · DLL {r.DllVersion}\nSpannung {(r.SupplyVoltage is double value?value.ToString("0.00#",System.Globalization.CultureInfo.CurrentCulture)+" V":"unbekannt")} · {r.VoltageStatus??"unbekannt"}"+
                (r.VoltageUtc is {} utc?$" · {utc:O}":"")+
                (r.Assessment.Detail==report.NextCheck?"":"\n"+r.Assessment.Detail)+
                (r.DriverSha256 is null?"":"\nDLL SHA-256 "+r.DriverSha256)
            :"Keine Adapterantwort ausgewählt.";
        string journal=report.Journal is {} j?JournalSummary(j):"Kein Worker-Journal ausgewählt.";
        return $"Gespeicherter Befund · {report.Source}\n{report.NextCheck}\n\n{result}\n\n{journal}\n\n{report.Limitation}";
    }

    private static string JournalSummary(SavedProbeJournal journal)
    {
        string association=journal.Association switch
        {
            "matching-recorded-id"=>"passender Journal-Dateiname",
            "id-mismatch"=>"abweichender Journal-Dateiname",
            "unlinked"=>"Zuordnung offen",
            _=>"einzeln ausgewertet"
        };
        string state=journal.State switch
        {
            "probe-phases-returned"=>"Rückkehr der Probephasen protokolliert",
            "no-probe-phases"=>"keine Probephasen erfasst",
            "close-failed"=>"Fehler beim Schließen",
            "different-operation"=>"Phasen einer anderen Operation",
            _=>"Probephasen unvollständig"
        };
        var events=journal.Review.Events;
        string time=events.Count==0?"":$"\nOriginalzeit {events[0].Utc:O} → {events[^1].Utc:O}";
        string intervals=journal.Timeline is {Phases.Length:>0} t
            ?"\nUTC-Abstände inkl. Protokollierung · keine reine Treiberlaufzeit\n"+t.Summary:"";
        return $"Worker-Journal · {state} · {association}{intervals}{time}\n"+WorkerJournalReview.Summary(journal.Review);
    }
}
