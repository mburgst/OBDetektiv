using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;

namespace OBDetektiv.Core;

// Normalized observations only. This module has no transport dependency.
public record DigitalSample(int Milliseconds, bool? Column, bool? Engine, string Marker = "none",
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? EnteredAt = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool ColumnReportedUnsupported = false,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool EngineReportedUnsupported = false);
public record DigitalCapture(string Schema, string Source, string Step, IReadOnlyList<DigitalSample> Samples);
public record DigitalTrackStats(string Channel, int Available, int Missing, int ObservedChanges, int UncertainIntervals, int ReportedUnsupported = 0);
public record DigitalReview(string Schema, string Source, string Step, int Samples, int DurationMilliseconds,
    IReadOnlyList<DigitalTrackStats> Tracks, SignalFinding? PhaseFinding, string Limitation, IReadOnlyList<DigitalSample> PhaseSamples);
public record DigitalWindow(DigitalCapture Capture, int Start, int End);

public static class DigitalSignals
{
    private const string LegacySchema="autodiag.digital.v1", EntrySchema="autodiag.digital.v2";
    private static readonly string[] LegacySampleFields=["column","engine","marker","milliseconds"];
    private static readonly string[] EntrySampleFields=[..LegacySampleFields,"enteredAt"];
    private static readonly string[] EntryOptionalFields=["columnReportedUnsupported","engineReportedUnsupported"];
    public const int MaxSamples=10000, MaxMilliseconds=1800000, MaxBytes=2*1024*1024;
    public const int MaxAdjacentGap=1000;
    public static IReadOnlyList<string> Steps {get;}=Array.AsReadOnly(new[]{"on","off","set","resume","plus","minus","cancel","brake-light","brake-pedal","clutch"});
    public static IReadOnlyList<string> Phases {get;}=Array.AsReadOnly(new[]{"before","during","after"});
    public static bool Pedal(string step)=>step is "brake-light" or "brake-pedal" or "clutch";
    public static DigitalCapture Empty(string step)=>new(LegacySchema,"manual-unverified",step,[]);
    public static DigitalCapture BeginManualEntry(string step)=>new(EntrySchema,"manual-unverified",step,[]);
    public static void Validate(DigitalCapture c)
    {
        if(c.Schema is not (LegacySchema or EntrySchema)||c.Source is not ("simulation" or "manual-unverified" or "offline-unverified")||!Steps.Contains(c.Step)||c.Samples is null||c.Samples.Count>MaxSamples)
            throw new InvalidDataException("Ungültige Signalaufzeichnung.");
        int prior=-1, phase=0;
        foreach(var s in c.Samples)
        {
            if(s is null||s.Milliseconds<=prior||s.Milliseconds>MaxMilliseconds||Pedal(c.Step)&&(s.Column is not null||s.ColumnReportedUnsupported))
                throw new InvalidDataException("Ungültige Zeitachse oder nicht anwendbarer Kanal.");
            bool entryMetadataValid=c.Schema==EntrySchema
                ? s.EnteredAt is {} entered && entered.Offset==TimeSpan.Zero && entered!=DateTimeOffset.MinValue
                : s.EnteredAt is null && !s.ColumnReportedUnsupported && !s.EngineReportedUnsupported;
            if(!entryMetadataValid||(s.ColumnReportedUnsupported&&s.Column is not null)||(s.EngineReportedUnsupported&&s.Engine is not null))
                throw new InvalidDataException("Ungültige Eingabezeit oder widersprüchlicher Unterstützungsstatus.");
            prior=s.Milliseconds;
            if(s.Marker=="none")continue;
            if(phase>=Phases.Count||s.Marker!=Phases[phase])throw new InvalidDataException("Phasen müssen eindeutig und in Reihenfolge erfasst werden.");
            phase++;
        }
    }
    public static DigitalCapture Parse(string json)=>ParseCore(json,true);
    internal static DigitalCapture ParseCore(string json,bool normalizeSource)
    {
        if(Encoding.UTF8.GetByteCount(json)>MaxBytes)throw new InvalidDataException("Signaldatei zu groß.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=8});
        static void Fields(JsonElement item,string[] required,string[]? optional=null)
        {
            if(item.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Signal-JSON-Objekt erwartet.");
            var seen=new HashSet<string>(StringComparer.Ordinal);
            if(item.EnumerateObject().Any(p=>!seen.Add(p.Name)||!required.Contains(p.Name)&&optional?.Contains(p.Name)!=true)||!required.All(seen.Contains))
                throw new InvalidDataException("Unbekannte, doppelte oder fehlende Signal-JSON-Felder.");
        }
        Fields(doc.RootElement,["samples","schema","source","step"]);
        var samples=doc.RootElement.GetProperty("samples");
        if(samples.ValueKind!=JsonValueKind.Array||samples.GetArrayLength()>MaxSamples)throw new InvalidDataException("Ungültige Stichprobenliste.");
        var schema=doc.RootElement.GetProperty("schema");
        if(schema.ValueKind!=JsonValueKind.String)throw new InvalidDataException("Ungültiges Signal-Schema.");
        bool entry=schema.ValueEquals(EntrySchema);
        foreach(var sample in samples.EnumerateArray())
        {
            Fields(sample,entry?EntrySampleFields:LegacySampleFields,entry?EntryOptionalFields:null);
            if(!entry)continue;
            var time=sample.GetProperty("enteredAt");
            if(time.ValueKind!=JsonValueKind.String||time.GetString() is not {} text||
                !(text.EndsWith('Z')||text.EndsWith("+00:00",StringComparison.Ordinal))||!time.TryGetDateTimeOffset(out _))
                throw new InvalidDataException("Eingabezeit muss als ISO-Zeit mit explizitem UTC-Bezug vorliegen.");
        }
        var c=doc.RootElement.Deserialize<DigitalCapture>(ReportJson.Options)??throw new InvalidDataException("Signaldatei leer.");
        Validate(c);return !normalizeSource||c.Source=="simulation"?c:c with{Source="offline-unverified"};
    }
    public static DigitalCapture Load(string path)
    {
        using var stream=File.OpenRead(path);if(stream.Length>MaxBytes)throw new InvalidDataException("Signaldatei zu groß.");
        var buffer=new byte[checked((int)stream.Length)+1];int n=stream.ReadAtLeast(buffer,buffer.Length,false);
        if(n!=buffer.Length-1)throw new InvalidDataException("Signaldatei während des Lesens verändert.");
        return Parse(new UTF8Encoding(false,true).GetString(buffer,0,n).TrimStart('\uFEFF'));
    }
    public static void SaveNew(DigitalCapture c,string path)
    {
        Validate(c);var json=ReportJson.Serialize(c);if(Encoding.UTF8.GetByteCount(json)>MaxBytes)throw new InvalidDataException("Signaldatei zu groß.");DiagnosticDossier.SaveNewText(path,json);
    }
    public static DigitalCapture Demo(bool transferFault=true)=>new("autodiag.digital.v1","simulation","resume",[
        new(0,false,false,"before"),new(500,false,false),new(1000,true,!transferFault,"during"),new(1500,true,!transferFault),new(2000,false,false,"after"),new(2500,null,false),new(3500,false,false)]);
    public static DigitalReview Review(DigitalCapture c)
    {
        Validate(c);
        DigitalTrackStats Track(string name,Func<DigitalSample,bool?> value,Func<DigitalSample,bool> unsupported)
        {
            int available=0,reportedUnsupported=0,changes=0,uncertain=0;DigitalSample? prior=null;
            foreach(var s in c.Samples)
            {
                var v=value(s);if(v.HasValue)available++;else if(unsupported(s))reportedUnsupported++;
                if(prior is not null){var p=value(prior);if(!p.HasValue||!v.HasValue||s.Milliseconds-prior.Milliseconds>MaxAdjacentGap)uncertain++;else if(p!=v)changes++;}
                prior=s;
            }
            return new(name,available,c.Samples.Count-available-reportedUnsupported,changes,uncertain,reportedUnsupported);
        }
        var tracks=new List<DigitalTrackStats>();
        if(!Pedal(c.Step))tracks.Add(Track("16",s=>s.Column,s=>s.ColumnReportedUnsupported));
        tracks.Add(Track("01",s=>s.Engine,s=>s.EngineReportedUnsupported));
        var phases=c.Samples.Where(s=>s.Marker!="none").ToArray();SignalFinding? finding=null;
        if(phases.Length==3)
        {
            string Row(string channel,Func<DigitalSample,bool?> select)=>c.Step+";"+channel+";"+string.Join(';',phases.Select(s=>select(s) is bool b?(b?"1":"0"):"?"));
            var csv="step;channel;before;during;after\n"+Row("01",s=>s.Engine);
            if(!Pedal(c.Step))csv+="\n"+Row("16",s=>s.Column);
            finding=SignalMatrix.Analyze(csv).Findings.Single(f=>f.Step==c.Step);
        }
        return new("autodiag.digital-review.v1",c.Source,c.Step,c.Samples.Count,c.Samples.Count==0?0:c.Samples[^1].Milliseconds-c.Samples[0].Milliseconds,tracks,finding,
            "Normalisierte manuelle oder synthetische Stichproben, keine kontinuierliche ECU-Messung. Phasen sind Bedienermarkierungen; keine bestätigte Synchronität. Änderungen nur zwischen bekannten benachbarten Stichproben bis 1000 ms, keine exakten Flankenzeiten oder Bauteildiagnose. Die Eingabezeit stammt vom lokalen Rechner. Fehlende und als nicht unterstützt gemeldete Werte belegen keinen Signalzustand.",phases);
    }
    public static string PhaseSummary(DigitalReview review)
    {
        static string Value(bool? value,bool unsupported)=>value switch
        {
            true=>"aktiv",false=>"inaktiv",_=>unsupported?"nicht unterstützt (gemeldet)":"unbekannt"
        };
        return string.Join("\n",review.PhaseSamples.Select(s=>
            $"{s.Marker} · {s.Milliseconds} ms · Eingabe UTC {s.EnteredAt?.ToString("O")??"unbekannt"} · STG 01 {Value(s.Engine,s.EngineReportedUnsupported)}"+
            (Pedal(review.Step)?"":$" · STG 16 {Value(s.Column,s.ColumnReportedUnsupported)}")));
    }
    public static DigitalWindow Window(DigitalCapture c,int percent,int zoom)
    {
        Validate(c);if(percent<0||percent>100||zoom is not (1 or 2 or 5 or 10))throw new ArgumentOutOfRangeException();
        int first=c.Samples.Count==0?0:c.Samples[0].Milliseconds, last=c.Samples.Count==0?1:Math.Max(first+1,c.Samples[^1].Milliseconds);
        int span=Math.Max(1,(last-first)/zoom), start=first+(int)((last-first-span)*(percent/100.0));return new(c,start,start+span);
    }
}
