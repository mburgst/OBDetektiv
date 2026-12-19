using System.Text;
using System.Text.Json;
namespace OBDetektiv.J2534;

public sealed record JournalObservation(DateTimeOffset Utc,string Stage,string State);
public sealed record JournalReview(string Schema,string Source,string ProcessStatus,IReadOnlyList<string> UnclosedStages,IReadOnlyList<JournalObservation> Events,bool PartialTail,IReadOnlyList<string> Warnings,string NextCheck);
public static class WorkerJournalReview
{
    public const int MaxBytes=32768;
    public static JournalReview Load(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>MaxBytes)throw new InvalidDataException("Journal zu groß.");
        var bytes=new byte[checked((int)stream.Length)+1];int n=stream.ReadAtLeast(bytes,bytes.Length,false);
        if(n!=bytes.Length-1)throw new InvalidDataException("Journal während des Lesens verändert.");
        // Decode complete lines only; interrupted UTF-8 at the very end is not a complete event.
        int last=n==0?-1:Array.LastIndexOf(bytes,(byte)10,n-1);
        return Parse(new UTF8Encoding(false,true).GetString(bytes,0,last+1),last+1<n);
    }
    public static JournalReview Parse(string text,bool partialTail=false)
    {
        if(Encoding.UTF8.GetByteCount(text)>MaxBytes)throw new InvalidDataException("Journal zu groß.");
        var events=new List<JournalObservation>();var warnings=new List<string>();var open=new HashSet<string>(StringComparer.Ordinal);
        string process="unknown";bool processStarted=false,processFinished=false;
        foreach(var line in text.Split('\n'))
        {
            if(line.Length==0)continue;
            using var doc=JsonDocument.Parse(line,new JsonDocumentOptions{MaxDepth=4});var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||!root.EnumerateObject().Select(x=>x.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]{"schema","stage","state","utc"}))throw new InvalidDataException("Ungültige Journalfelder.");
            if(root.GetProperty("schema").GetString()!="autodiag.worker-stage.v1")throw new InvalidDataException("Unbekanntes Journalschema.");
            string? stage=root.GetProperty("stage").GetString(),state=root.GetProperty("state").GetString(),stamp=root.GetProperty("utc").GetString();
            if(!Enum.GetNames<WorkerStage>().Contains(stage)||!Enum.GetNames<StageState>().Contains(state)||stamp is null||!(stamp.EndsWith('Z')||stamp.EndsWith("+00:00",StringComparison.Ordinal))||!root.GetProperty("utc").TryGetDateTimeOffset(out var utc))throw new InvalidDataException("Ungültiger Journalwert.");
            if(events.Count>0&&utc<events[^1].Utc&&!warnings.Contains("Zeitstempel rückläufig; keine Laufzeit ableiten."))warnings.Add("Zeitstempel rückläufig; keine Laufzeit ableiten.");
            events.Add(new(utc,stage!,state!));
            if(stage=="Process")
            {
                if(state=="Enter") {if(processStarted||processFinished)warnings.Add("Mehrfacher Prozessstart oder widersprüchliche Reihenfolge.");processStarted=true;process="started";}
                else {if(!processStarted||processFinished)warnings.Add("Prozessabschluss ohne eindeutigen Start.");processFinished=true;process=state!;}
            }
            else if(state=="Enter") {if(!open.Add(stage!)||!processStarted||processFinished)warnings.Add("Unerwarteter Phaseneintritt: "+stage);}
            else if(state is "Completed" or "Failed") {if(state=="Failed")warnings.Add("Fehler protokolliert: "+stage);if(!open.Remove(stage!))warnings.Add("Phasenabschluss ohne erfassten Eintritt: "+stage);if(!processStarted||processFinished)warnings.Add("Phase außerhalb des erfassten Prozesslaufs: "+stage);}
            else warnings.Add("Unerwarteter Phasenstatus: "+stage);
        }
        if(partialTail)warnings.Add("Unvollständige letzte Zeile ignoriert.");
        if(!processFinished)warnings.Add("Kein Prozessabschluss erfasst; Journal möglicherweise unvollständig oder begrenzt.");
        if(open.Count>0)warnings.Add("Mindestens eine Phase ohne protokollierten Abschluss; kein Nachweis, dass sie noch läuft.");
        if(process=="Completed"&&open.Count>0)warnings.Add("Prozessabschluss und Phasenjournal nicht vollständig konsistent.");
        string next=process is "TimedOut" or "Cancelled" or "Failed"||open.Count>0||warnings.Count>0?"Adapterzustand manuell prüfen; letzten Phaseneintrag und lokale Fehlermeldung vergleichen. Keine automatische Wiederholung.":"Journal mit Ergebnis der ursprünglichen Diagnose vergleichen; Prozessabschluss ist kein ECU-Erfolg.";
        return new("autodiag.worker-journal-review.v1","offline-unverified",process,open.Order(StringComparer.Ordinal).ToArray(),events,partialTail,warnings,next);
    }
    public static string Summary(JournalReview r)=>$"{r.Source} · Prozess: {r.ProcessStatus} · {r.Events.Count} Ereignisse\n"+string.Join("\n",r.Events.Select(e=>$"{e.Utc:HH:mm:ss.fff} UTC · {e.Stage} · {e.State}"))+"\nOffene Protokollphasen: "+string.Join(", ",r.UnclosedStages)+"\n"+string.Join("\n",r.Warnings)+"\n"+r.NextCheck;
}
