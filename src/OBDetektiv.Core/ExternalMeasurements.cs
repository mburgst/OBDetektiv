using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public sealed record CsvPreview(IReadOnlyList<string> Headers,IReadOnlyList<string[]> Rows);
public sealed record CsvColumn([property:JsonRequired] string Header,[property:JsonRequired] string Metric,[property:JsonRequired] string Unit);
public sealed record CsvMapping([property:JsonRequired] string Schema,[property:JsonRequired] string Separator,
    [property:JsonRequired] string DecimalSeparator,[property:JsonRequired] string TimeHeader,
    [property:JsonRequired] string TimeFormat,DateTimeOffset? Start,
    [property:JsonRequired] IReadOnlyList<CsvColumn> Columns);

// Explicit mapping only; no guessing units, timestamp, column meaning or ECU identity.
public static class ExternalMeasurements
{
    public const string Source="external-csv-unverified";
    public const int MaxBytes=4*1024*1024;
    private static readonly JsonSerializerOptions Strict=new(ReportJson.Options){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,PropertyNameCaseInsensitive=false};
    public static CsvMapping LoadMapping(string path)
    {
        using var s=File.OpenRead(path);if(s.Length>32768)throw new InvalidDataException("CSV-Zuordnung zu groß.");
        using var doc=JsonDocument.Parse(s);CheckJson(doc.RootElement);
        var m=doc.RootElement.Deserialize<CsvMapping>(Strict)??throw new InvalidDataException("CSV-Zuordnung fehlt.");
        if(m.TimeFormat=="elapsed-seconds"&&(!doc.RootElement.TryGetProperty("start",out var start)||start.ValueKind!=JsonValueKind.String||!HasOffset(start.GetString()!)))throw new InvalidDataException("Startzeit benötigt expliziten UTC-Offset.");
        Validate(m);return m;
    }
    internal static void CheckJson(JsonElement e)
    {
        if(e.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in e.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Doppeltes JSON-Feld.");CheckJson(p.Value);}}
        else if(e.ValueKind==JsonValueKind.Array)foreach(var x in e.EnumerateArray())CheckJson(x);
    }
    private static bool HasOffset(string t)=>t.EndsWith('Z')||t.Length>=6&&(t[^6]=='+'||t[^6]=='-')&&t[^3]==':';
    public static void Validate(CsvMapping m)
    {
        if(m is null||m.Schema!="autodiag.csv-mapping.v1"||m.Separator is not (";" or "," or "\t")||m.DecimalSeparator is not ("." or ",")||m.TimeFormat is not ("iso-offset" or "elapsed-seconds")||string.IsNullOrWhiteSpace(m.TimeHeader)||m.TimeHeader.Length>200||m.Columns is null||m.Columns.Count<1||m.Columns.Count>ObdMode01.Pids.Count+ObdMode01.Extra.Count||m.TimeFormat=="elapsed-seconds"&&(m.Start is null||m.Start==default(DateTimeOffset)))throw new InvalidDataException("Ungültige CSV-Zuordnung.");
        var headers=new HashSet<string>(StringComparer.Ordinal){m.TimeHeader};var keys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var c in m.Columns)
        {
            if(c is null||string.IsNullOrWhiteSpace(c.Header)||c.Header.Length>200||!headers.Add(c.Header)||!keys.Add(c.Metric))throw new InvalidDataException("Doppelte oder ungültige Spaltenzuordnung.");
            _=ConvertUnit(c.Metric,c.Unit,0);
        }
    }
    public static TelemetryRecording Load(string path,CsvMapping mapping)
    {
        return Parse(ReadSnapshot(path),mapping);
    }
    public static string ReadSnapshot(string path)
    {
        using var s=File.OpenRead(path);long length=s.Length;if(length>MaxBytes)throw new InvalidDataException("CSV-Datei zu groß (4 MiB).");
        var bytes=new byte[checked((int)length)+1];int count=s.ReadAtLeast(bytes,bytes.Length,throwOnEndOfStream:false);
        if(count>=bytes.Length||count>MaxBytes)throw new InvalidDataException("CSV-Datei zu groß oder während des Lesens gewachsen.");
        using var memory=new MemoryStream(bytes,0,count,false);
        using var r=new StreamReader(memory,new UTF8Encoding(false,true),detectEncodingFromByteOrderMarks:true);
        var text=r.ReadToEnd();CheckSize(text);return text;
    }
    private static void CheckSize(string csv)
    {
        if(csv is null||Encoding.UTF8.GetByteCount(csv)>MaxBytes)throw new InvalidDataException("CSV-Datei zu groß oder fehlt.");
    }
    private static string[] Header(StringReader r,char separator)
    {
        var header=Row((r.ReadLine()??throw new InvalidDataException("CSV leer.")).TrimStart('\uFEFF'),separator);
        if(header.Length<2||header.Length!=header.Distinct(StringComparer.Ordinal).Count()||header.Any(h=>string.IsNullOrWhiteSpace(h)||h.Length>200||h.Any(char.IsControl)))throw new InvalidDataException("Leere, doppelte oder ungültige Spaltenüberschrift.");
        return header;
    }
    public static CsvPreview Preview(string csv,string separator,int maximumRows=5)
    {
        CheckSize(csv);if(separator is not (";" or "," or "\t")||maximumRows is <1 or >10)throw new InvalidDataException("Ungültige Vorschauparameter.");
        using var r=new StringReader(csv);var header=Header(r,separator[0]);var rows=new List<string[]>();string? line;
        while(rows.Count<maximumRows&&(line=r.ReadLine()) is not null)
        {
            if(string.IsNullOrWhiteSpace(line))continue;
            var cells=Row(line,separator[0]);if(cells.Length!=header.Length)throw new InvalidDataException("Spaltenzahl in Vorschau weicht ab.");rows.Add(cells);
        }
        return new(header,rows);
    }
    public static IReadOnlyList<string> Units(string metric)
    {
        var p=ObdMode01.Find(metric)??throw new InvalidDataException("Unbekannte Messgröße.");
        return metric switch {"coolant" or "iat" or "oil" or "ambient"=>[p.Unit,"°F"],"baro"=>[p.Unit,"mbar","bar"],"rail"=>[p.Unit,"MPa","kPa"],"rpm"=>[p.Unit,"rpm"],"speed"=>[p.Unit,"mph"],"map"=>[p.Unit,"bar-absolute","mbar-absolute"],"voltage"=>[p.Unit,"mV"],"maf"=>[p.Unit,"kg/h"],_=>[p.Unit]};
    }
    public static DateTimeOffset ExplicitStart(string text)
    {
        if(!HasOffset(text)||!DateTimeOffset.TryParseExact(text,["yyyy-MM-dd'T'HH:mm:ssK","yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var start))throw new InvalidDataException("Startzeit im ISO-Format mit Offset angeben, z. B. 2026-01-01T10:00:00+01:00.");
        return start;
    }
    public static TelemetryRecording Parse(string csv,CsvMapping m)
    {
        Validate(m);CheckSize(csv);
        using var r=new StringReader(csv);var header=Header(r,m.Separator[0]);
        int Find(string name){int i=Array.IndexOf(header,name);return i>=0?i:throw new InvalidDataException("Zugeordnete Spalte fehlt: "+name);}
        var time=Find(m.TimeHeader);var columns=m.Columns.ToDictionary(c=>c.Metric,c=>(Column:c,Index:Find(c.Header)),StringComparer.Ordinal);
        // The eight base values are always present (missing ones marked); extended values only when mapped.
        var pids=ObdMode01.Pids.Concat(ObdMode01.Extra.Where(p=>columns.ContainsKey(p.Key))).ToArray();
        var mapped=pids.Select(p=>columns.TryGetValue(p.Key,out var c)?(Index:c.Index,Unit:c.Column.Unit):(Index:-1,Unit:p.Unit)).ToArray();
        var culture=(NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();culture.NumberDecimalSeparator=m.DecimalSeparator;
        double Number(string s){if(!double.TryParse(s,NumberStyles.Float,culture,out var n)||!double.IsFinite(n))throw new InvalidDataException("Ungültige Zahl.");return n;}
        var frames=new List<TelemetryFrame>();string? line;int row=1;
        while((line=r.ReadLine()) is not null)
        {
            row++;if(string.IsNullOrWhiteSpace(line))continue;
            if(frames.Count>=Telemetry.MaxFrames)throw new InvalidDataException("Maximal 3600 Messrahmen; Datei vorher aufteilen.");
            try
            {
                var cells=Row(line,m.Separator[0]);if(cells.Length!=header.Length)throw new InvalidDataException("Spaltenzahl weicht ab.");
                DateTimeOffset stamp;
                if(m.TimeFormat=="elapsed-seconds") {double seconds=Number(cells[time]);if(seconds<0||seconds>604800)throw new InvalidDataException("Relative Zeit außerhalb 0–604800 Sekunden.");stamp=m.Start!.Value.AddSeconds(seconds);}
                else stamp=ExplicitStart(cells[time]);
                if(frames.Count>0&&stamp<frames[^1].CapturedAt)throw new InvalidDataException("Zeitstempel nicht chronologisch.");
                var values=new Measurement[pids.Length];
                for(int i=0;i<values.Length;i++)
                {
                    var p=pids[i];var c=mapped[i];
                    if(c.Index<0||string.IsNullOrWhiteSpace(cells[c.Index])){values[i]=ObdMode01.Missing(p,"external-missing");continue;}
                    var n=ConvertUnit(p,c.Unit,Number(cells[c.Index]));
                    if(!double.IsFinite(n)||Math.Abs(n)>MeasurementWorkbench.MaxMagnitude)throw new InvalidDataException("Messwert außerhalb des Darstellungsbereichs.");
                    values[i]=new(p.Key,p.Label,p.Unit,n,"external-unverified");
                }
                frames.Add(new(stamp,values));
            }
            catch(Exception e) when(e is InvalidDataException or ArgumentOutOfRangeException){throw new InvalidDataException($"CSV-Zeile {row}: {e.Message}",e);}
        }
        var recording=new TelemetryRecording("autodiag.telemetry.v1",Source,"Extern zugeordnet (Identität unbestätigt)",frames);Telemetry.Validate(recording);return recording;
    }
    private static double ConvertUnit(string key,string unit,double n)
    {
        var p=ObdMode01.Find(key)??throw new InvalidDataException("Unbekannte Messgröße.");
        return ConvertUnit(p,unit,n);
    }
    private static double ConvertUnit(ObdMode01.Pid p,string unit,double n)
    {
        if(unit==p.Unit)return n;
        var key=p.Key;
        return (key,unit) switch {("coolant" or "iat" or "oil" or "ambient","°F")=>(n-32)*5/9,("baro","mbar")=>n/10,("baro","bar")=>n*100,("rail","MPa")=>n*10,("rail","kPa")=>n/100,("rpm","rpm")=>n,("speed","mph")=>n*1.609344,("map","bar-absolute")=>n*100,("map","mbar-absolute")=>n/10,("voltage","mV")=>n/1000,("maf","kg/h")=>n/3.6,_=>throw new InvalidDataException("Nicht unterstützte Einheit; keine automatische Umdeutung: "+key+" / "+unit)};
    }
    // Single-line CSV records, doubled quotes; reject multiline fields and malformed quotes.
    private static string[] Row(string line,char separator)
    {
        if(line.Length>65536)throw new InvalidDataException("CSV-Zeile zu lang.");
        var cells=new List<string>();var b=new StringBuilder();bool quoted=false,closed=false;
        for(int i=0;i<line.Length;i++)
        {
            char c=line[i];
            if(quoted){if(c=='"'){if(i+1<line.Length&&line[i+1]=='"'){b.Append('"');i++;}else{quoted=false;closed=true;}}else b.Append(c);continue;}
            if(c==separator){cells.Add(b.ToString());b.Clear();closed=false;if(cells.Count>=128)throw new InvalidDataException("Zu viele CSV-Spalten.");continue;}
            if(closed)throw new InvalidDataException("Zeichen nach geschlossenem CSV-Feld.");
            if(c=='"'){if(b.Length!=0)throw new InvalidDataException("Ungültige CSV-Anführungszeichen.");quoted=true;}else b.Append(c);
        }
        if(quoted)throw new InvalidDataException("Offenes CSV-Feld; mehrzeilige Felder werden nicht unterstützt.");cells.Add(b.ToString());return cells.ToArray();
    }
}
