using System.Globalization;
using System.Text;
using System.Text.Json;
namespace OBDetektiv.Core;

public record Measurement(string Id, string Label, string Unit, double? Value, string Quality, string? Raw = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ReceivedUtc { get; init; }
}
public record TelemetryFrame(DateTimeOffset CapturedAt, IReadOnlyList<Measurement> Values);
public sealed record RecordingStop(string Metric, string Reason);
public record TelemetryRecording(string Schema, string Source, string Vehicle, IReadOnlyList<TelemetryFrame> Frames)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RecordingStop? Stop { get; init; }
}
public static class ObdMode01
{
    public record Pid(byte Id, string Key, string Label, string Unit, int Bytes);
    public static IReadOnlyList<Pid> Pids { get; } = Array.AsReadOnly(new Pid[] {
        new(0x04,"load","Motorlast","%",1), new(0x05,"coolant","Kühlmittel","°C",1),
        new(0x0B,"map","Saugrohrdruck absolut","kPa",1), new(0x0C,"rpm","Drehzahl","1/min",2),
        new(0x0D,"speed","Geschwindigkeit","km/h",1), new(0x0F,"iat","Ansaugluft","°C",1),
        new(0x10,"maf","Luftmasse","g/s",2), new(0x42,"voltage","Steuergerätespannung","V",2) });
    // Optional values for extended ELM recordings and mapped external measurements.
    public static IReadOnlyList<Pid> Extra { get; } = Array.AsReadOnly(new Pid[] {
        new(0x06,"stft1","Kurzzeit-Gemischkorrektur Bank 1","%",1), new(0x07,"ltft1","Langzeit-Gemischkorrektur Bank 1","%",1),
        new(0x08,"stft2","Kurzzeit-Gemischkorrektur Bank 2","%",1), new(0x09,"ltft2","Langzeit-Gemischkorrektur Bank 2","%",1),
        new(0x23,"rail","Raildruck","bar",2), new(0x2C,"egr-cmd","AGR Sollwert","%",1), new(0x2D,"egr-error","AGR Abweichung","%",1),
        new(0x33,"baro","Luftdruck","kPa",1), new(0x46,"ambient","Außentemperatur","°C",1), new(0x5C,"oil","Motoröl","°C",1),
        new(0x5E,"fuel-rate","Kraftstoffverbrauch","l/h",2) });
    private static readonly IReadOnlyList<Pid> Extended = Array.AsReadOnly(Pids.Concat(Extra).ToArray());
    private static readonly Dictionary<string, Pid> ByKey = Extended.ToDictionary(p => p.Key, StringComparer.Ordinal);
    private static readonly Dictionary<byte, Pid> ById = Extended.ToDictionary(p => p.Id);

    public static IReadOnlyList<Pid> Live(bool extended) => extended ? Extended : Pids;
    public static Pid? Find(string? key) => key is null ? null : ByKey.GetValueOrDefault(key);
    public static bool Supports(byte page, ReadOnlySpan<byte> response, byte pid)
    {
        if(page%32!=0 || response.Length!=6 || response[0]!=0x41 || response[1]!=page) throw new InvalidDataException("Ungültige PID-Bitmap.");
        int bit=pid-page-1; return bit>=0 && bit<32 && (response[2+bit/8] & (0x80>>(bit%8)))!=0;
    }
    public static Measurement Decode(Pid pid, ReadOnlySpan<byte> response)
    {
        var raw=Convert.ToHexString(response);
        // Even a caller-supplied PID definition must not turn a truncated
        // two-byte reading into a plausible one-byte value.
        if (pid.Bytes is not (1 or 2) || response.Length != pid.Bytes + 2 ||
            response[0] != 0x41 || response[1] != pid.Id ||
            ById.TryGetValue(pid.Id, out var known) && known.Bytes != pid.Bytes)
            return new(pid.Key,pid.Label,pid.Unit,null,"invalid-response",raw);
        int a=response[2], ab=pid.Bytes==2?a*256+response[3]:a;
        double value=pid.Id switch {0x04 or 0x2C=>a*100.0/255,0x05 or 0x0F or 0x46 or 0x5C=>a-40,0x0B or 0x0D or 0x33=>a,0x0C=>ab/4.0,0x10=>ab/100.0,0x42=>ab/1000.0,
            0x06 or 0x07 or 0x08 or 0x09 or 0x2D=>a*100.0/128-100,0x23=>ab*0.1,0x5E=>ab/20.0,_=>throw new NotSupportedException()};
        return new(pid.Key,pid.Label,pid.Unit,value,"ok",raw);
    }
    public static Measurement Missing(Pid p,string quality)=>new(p.Key,p.Label,p.Unit,null,quality);
}
public static class Telemetry
{
    public const int MaxFrames=3600;
    private static readonly JsonSerializerOptions StrictRecordingOptions=new(ReportJson.Options){PropertyNameCaseInsensitive=false,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow};
    public static TelemetryFrame DemoFrame(double second, bool coldRunning=false)
    {
        double temp=20+70*(1-Math.Exp(-second/80.0));
        if(coldRunning) temp=20+50*(1-Math.Exp(-second/65.0));
        var numbers=new Dictionary<string,double>{{"load",20+4*Math.Sin(second/6.0)},{"coolant",temp},{"map",100+5*Math.Sin(second/8.0)},{"rpm",810+18*Math.Sin(second/3.0)},{"speed",0},{"iat",20+second/60.0},{"maf",11+Math.Sin(second/3.0)},{"voltage",14.1+0.12*Math.Sin(second/8.0)}};
        return new(DateTimeOffset.UtcNow,ObdMode01.Pids.Select(p=>new Measurement(p.Key,p.Label,p.Unit,Math.Round(numbers[p.Key],2),"synthetic")).ToArray());
    }
    public static TelemetryRecording MakeDemo(int count,bool cold=false)
    {
        if(count<1||count>MaxFrames)throw new ArgumentOutOfRangeException(nameof(count));
        var start=DateTimeOffset.UtcNow;
        return new("autodiag.telemetry.v1","simulation",Demo.Vehicle,Enumerable.Range(0,count).Select(i=>DemoFrame(i,cold) with {CapturedAt=start.AddSeconds(i)}).ToArray());
    }
    public static TelemetryRecording Load(string path)
    {
        const int maxBytes=16*1024*1024;
        using var stream=File.OpenRead(path);
        var bytes = BoundedSnapshot.Read(stream, maxBytes, "Aufzeichnung zu groß.",
            "Aufzeichnung während des Lesens verändert.");
        try{return Parse(new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF'));}
        catch(DecoderFallbackException ex){throw new InvalidDataException("Aufzeichnung ist kein gültiges UTF-8.",ex);}
    }
    public static TelemetryRecording Parse(string json)
    {
        if(json is null||Encoding.UTF8.GetByteCount(json)>16*1024*1024)throw new InvalidDataException("Aufzeichnung fehlt oder ist zu groß.");
        try{
            using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=20});
            void Check(JsonElement e){
                if(e.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var p in e.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Doppeltes Aufzeichnungsfeld.");Check(p.Value);}}
                else if(e.ValueKind==JsonValueKind.Array)foreach(var v in e.EnumerateArray())Check(v);
            }
            var root=doc.RootElement;Check(root);
            ValidateJsonShape(root);
            var r=root.Deserialize<TelemetryRecording>(StrictRecordingOptions)??throw new InvalidDataException("Leere Aufzeichnung.");Validate(r);return r;
        }catch(JsonException ex){throw new InvalidDataException("Ungültiges Aufzeichnungs-JSON.",ex);}
    }
    internal static void ValidateJsonShape(JsonElement root)
    {
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("frames",out var frames)||frames.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Messrahmen fehlen.");
        if(frames.GetArrayLength() is <1 or >MaxFrames)throw new InvalidDataException("Ungültige Anzahl Messrahmen.");
        foreach(var frame in frames.EnumerateArray()){
            if(frame.ValueKind!=JsonValueKind.Object||!frame.TryGetProperty("capturedAt",out var stamp)||stamp.ValueKind!=JsonValueKind.String)throw new InvalidDataException("Messzeit fehlt.");
            var t=stamp.GetString();if(t is null||!(t.EndsWith('Z')||(t.Length>=6&&(t[^6] is '+' or '-')&&t[^3]==':')))throw new InvalidDataException("Messzeit mit expliziter Zeitzone erforderlich.");
            if(!frame.TryGetProperty("values",out var values)||values.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Messwerte fehlen.");
            if(values.GetArrayLength()<ObdMode01.Pids.Count||values.GetArrayLength()>ObdMode01.Pids.Count+ObdMode01.Extra.Count)throw new InvalidDataException("Ungültige Anzahl Messwerte.");
            foreach (var value in values.EnumerateArray())
            {
                if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("value", out _))
                    throw new InvalidDataException("Messwertfeld fehlt. Unbekannte Werte ausdrücklich als null angeben.");
                if (value.TryGetProperty("receivedUtc", out var received) && received.ValueKind != JsonValueKind.Null &&
                    (received.ValueKind != JsonValueKind.String || received.GetString() is not { } iso ||
                    !(iso.EndsWith('Z') || iso.EndsWith("+00:00", StringComparison.Ordinal))))
                    throw new InvalidDataException("Antwortzeit in UTC erforderlich.");
            }
        }
    }
    internal static bool SupportsExtended(string source) =>
        source is ElmLive.Source or ElmLive.SimulationSource or ExternalMeasurements.Source;

    public static void Validate(TelemetryRecording r)
    {
        if (r.Schema != "autodiag.telemetry.v1" || string.IsNullOrWhiteSpace(r.Vehicle) ||
            r.Source is not ("simulation" or "obd-mode01-experimental" or ElmLive.Source or ElmLive.SimulationSource or ExternalMeasurements.Source) ||
            r.Frames is null || r.Frames.Count is < 1 or > MaxFrames)
            throw new InvalidDataException("Unbekannte oder ungültige Aufzeichnung.");

        if (r.Stop is { } stop && (r.Source is not (ElmLive.Source or ElmLive.SimulationSource) ||
            ObdMode01.Find(stop.Metric) == null || stop.Reason is not ("interrupted" or "deadline" or "timeout" or
                "incomplete" or "invalid" or "unsupported" or "no-data" or "missing" or "pending" or "rejected")))
            throw new InvalidDataException("Ungültiger Abbruchgrund der Messung.");
        bool extended = SupportsExtended(r.Source);
        int maxValues = ObdMode01.Live(extended).Count;
        var seen = new HashSet<string>(maxValues, StringComparer.Ordinal);
        var previous = DateTimeOffset.MinValue;
        foreach (var frame in r.Frames)
        {
            if (frame is null || frame.CapturedAt < previous || frame.Values is null ||
                frame.Values.Count < ObdMode01.Pids.Count || frame.Values.Count > maxValues)
                throw new InvalidDataException("Ungültiger Messrahmen.");
            seen.Clear();
            foreach (var value in frame.Values)
            {
                if (value is null || !seen.Add(value.Id))
                    throw new InvalidDataException("Ungültiger Messrahmen.");
                if (value.ReceivedUtc is { } time && (time.Offset != TimeSpan.Zero || time < previous ||
                    time > frame.CapturedAt || value.Value == null || r.Source != ElmLive.Source))
                    throw new InvalidDataException("Antwortzeit passt nicht zur Quelle oder zum Messrahmen.");
                var pid = ObdMode01.Find(value.Id);
                if (pid is null || pid.Unit != value.Unit || pid.Label != value.Label ||
                    value.Value is double number && !double.IsFinite(number) || !ValidQuality(r.Source, value))
                    throw new InvalidDataException("Ungültige Messwertqualität oder Quelle.");
            }
            previous = frame.CapturedAt;
            foreach (var required in ObdMode01.Pids)
                if (!seen.Contains(required.Key)) throw new InvalidDataException("Ungültiger Messrahmen.");
        }
    }

    private static bool ValidQuality(string source, Measurement value) => source switch
    {
        "simulation" => value is { Quality: "synthetic", Value: not null },
        ExternalMeasurements.Source => value.Raw is null && value is
            { Quality: "external-unverified", Value: not null } or { Quality: "external-missing", Value: null },
        _ => value is { Quality: "ok", Value: not null } or
            { Quality: "unsupported" or "no-response" or "invalid-response", Value: null }
    };
    public static void SaveNew(TelemetryRecording recording, string path)
    {
        Validate(recording);
        DiagnosticDossier.SaveNewText(path, ReportJson.Serialize(recording));
    }

    public static void ExportCsv(TelemetryRecording recording, string path)
    {
        Validate(recording);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(file, new UTF8Encoding(true));
        writer.WriteLine("source;timestamp;id;unit;value;quality;receivedUtc");
        foreach (var frame in recording.Frames)
            foreach (var value in frame.Values)
                writer.WriteLine(string.Join(';', recording.Source, frame.CapturedAt.ToString("O"), value.Id, value.Unit,
                    value.Value?.ToString(CultureInfo.InvariantCulture) ?? "", value.Quality, value.ReceivedUtc?.ToString("O") ?? ""));
    }

    public static void Save(TelemetryRecording r,string path){Validate(r);File.WriteAllText(path,ReportJson.Serialize(r));}
    public static void Csv(TelemetryRecording r,string path)
    {
        Validate(r);using var w=new StreamWriter(path,false,new UTF8Encoding(true));w.WriteLine("source;timestamp;id;unit;value;quality;raw");
        foreach(var f in r.Frames)foreach(var v in f.Values)w.WriteLine(string.Join(';',r.Source,f.CapturedAt.ToString("O"),v.Id,v.Unit,v.Value?.ToString(CultureInfo.InvariantCulture)??"",v.Quality,SafeRaw(v.Raw)));
    }
    private static string SafeRaw(string? raw)=>raw is not null&&raw.All(Uri.IsHexDigit)?raw:"";
}
