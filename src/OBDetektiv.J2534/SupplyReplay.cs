using OBDetektiv.Core;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.J2534;

// Historical review only. Never reconstruct a live selection, binding or permission from an export.
public sealed record SupplyObservation(int Number, DateTimeOffset? Utc, decimal? Volts, string State,
    bool Stop, string Finding);
public sealed record SupplyReplay(string Source,string Origin,SupplyObservation[] Points,
    decimal? Min,decimal? Max,int Gaps,int MissingTimes,bool TimeConflict,int? FirstStop,string NextCheck)
{
    public string Schema=>"autodiag.supply-replay.v1";
    public string Limit=>"Einzelproben ohne Fahrzeugkennung. Keine Aussage über die Zwischenzeit, Batteriezustand oder aktuelle Freigabe.";
    public string Label=>Origin switch { "simulation"=>"SIMULATION",ElmReading.Live=>"OFFLINE · ELM327 · ungeprüft",_=>"OFFLINE · J2534 · ungeprüft" };
    public static string Voltage(decimal? value)=>value is {} v ? v.ToString("0.00#",CultureInfo.GetCultureInfo("de-DE"))+" V":"unbekannt";
    public string Summary=>Points.Length==1
        ? $"1 Probe · {Voltage(Points[0].Volts)} · Lücken {Gaps} · Werte ohne Zeit {MissingTimes}"
        : $"{Points.Length} Proben · Min {Voltage(Min)} · Max {Voltage(Max)} · Lücken {Gaps} · Werte ohne Zeit {MissingTimes}";

    // Read the v1 envelope explicitly. Computed properties such as Schema cannot be validated by
    // deserializing straight into SupplyReview. Never display imported free-form summary text.
    private sealed record Archive(string Schema,string Source,Entry[] Points,decimal? Min,decimal? Max,string Summary);
    private sealed record Entry(string? Utc,decimal? Volts,string State);
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,MaxDepth=5,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    public const int MaxBytes=32_768;
    public static SupplyReplay Load(string path)
    {
        var data=OfflineEvidenceFiles.ReadJson(path,MaxBytes);
        ReadOnlySpan<byte> bytes=data;
        if(bytes.StartsWith(Encoding.UTF8.Preamble))bytes=bytes[3..];
        // Only a standalone input may be an elm-probe answer. Embedded series retain the v1 contract.
        if(bytes.Length<=ElmEvidence.MaxBytes)
        {
            try
            {
                var reader=new Utf8JsonReader(bytes,new JsonReaderOptions{MaxDepth=5});
                while(reader.Read())
                {
                    if(reader.TokenType!=JsonTokenType.PropertyName || reader.CurrentDepth!=1)continue;
                    if(reader.ValueTextEquals("schema"))break;
                    if(!reader.ValueTextEquals("initialHex"))continue;
                    var elm=ElmEvidence.Parse(bytes);
                    var point=new SupplyPoint(elm.VoltageUtc,elm.Voltage,elm.Opened&&!elm.Closed?"close-failed":elm.State);
                    var series=SupplyHistory.Describe(elm.Source=="simulation"?"simulation":ElmReading.Live,[point]);
                    return Parse(JsonSerializer.SerializeToUtf8Bytes(series,ReportJson.Options));
                }
            }
            catch(JsonException ex){throw new InvalidDataException("Ungültige Spannungsdatei.",ex);}
        }
        return Parse(bytes);
    }

    public static SupplyReplay FromSeries(SupplyReview series)
    {
        var copy=Parse(JsonSerializer.SerializeToUtf8Bytes(series,ReportJson.Options));
        if(copy.Source=="simulation")throw new InvalidDataException("Simulation ist keine Messreihe für ein Fahrzeugprofil.");
        return copy;
    }

    public static SupplyReplay Parse(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length>MaxBytes)throw new InvalidDataException("Spannungsdatei zu groß.");
        if(bytes.StartsWith(Encoding.UTF8.Preamble))bytes=bytes[3..];
        Archive? file;
        try { file=JsonSerializer.Deserialize<Archive>(bytes,Options); }
        catch(JsonException ex){throw new InvalidDataException("Ungültige Spannungsdatei bei "+ex.Path,ex);}
        if(file is not {Schema:"autodiag.supply-review.v1",Source:"simulation" or "hardware-probe" or ElmReading.Live,
            Points.Length:>=1 and <=SupplyHistory.Limit})
            throw new InvalidDataException("Keine unterstützte Spannungsreihe mit 1–16 Proben.");
        var observations=new List<SupplyObservation>();
        DateTimeOffset? previous=null;
        bool timeConflict=false;
        foreach(var point in file.Points)
        {
            if(point==null || point.Volts is <0 or >40 || point.Volts is decimal v && decimal.Round(v,3)!=v)
                throw new InvalidDataException("Ungültiger Spannungswert.");
            DateTimeOffset? utc=null;
            if(point.Utc is {} raw)
            {
                if(point.Volts==null || !(raw.EndsWith('Z') || raw.EndsWith("+00:00",StringComparison.Ordinal)) ||
                   !DateTimeOffset.TryParseExact(raw,["yyyy-MM-dd'T'HH:mm:ssK","yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                       CultureInfo.InvariantCulture,DateTimeStyles.None,out var time) || time==DateTimeOffset.MinValue)
                    throw new InvalidDataException("UTC-Zeit nur zu vorhandenem Spannungswert zulässig.");
                if(previous>=time)timeConflict=true;
                previous=utc=time;
            }
            var finding=Describe(file.Source,point.State,point.Volts);
            observations.Add(new(observations.Count+1,utc,point.Volts,point.State,point.State!="within-development-limits",finding));
        }
        decimal? min=observations.Min(p=>p.Volts),max=observations.Max(p=>p.Volts);
        if(min!=file.Min || max!=file.Max)throw new InvalidDataException("Extremwerte widersprechen den Einzelproben.");
        var first=observations.Find(p=>p.Stop);
        string next=first==null?"Einzelwerte im OBDetektiv-Prüfbereich. Stabile Versorgung bleibt zu klären.":
            $"Stopp bei Probe {first.Number} · {first.Finding}. Spätere Werte heben den Befund nicht auf.";
        if(observations.Any(p=>p.State=="close-failed"))next+=" Freigabe des Anschlusses ungeklärt.";
        if(timeConflict)next+=" UTC-Reihenfolge widersprüchlich. Angezeigt wird die Dateireihenfolge.";
        return new(file.Source=="simulation"?"simulation":"offline-unverified",file.Source,observations.ToArray(),min,max,
            observations.Count(p=>p.Volts==null),observations.Count(p=>p.Volts!=null && p.Utc==null),timeConflict,first?.Number,next);
    }

    private static string Describe(string source,string state,decimal? volts)
    {
        var voltage=volts switch {null=>"Spannung unbekannt",<11.8m=>"unter 11,8 V",>15.5m=>"über 15,5 V",_=>"im Prüfbereich"};
        if(state=="within-development-limits" && volts is >=11.8m and <=15.5m ||
           state=="voltage-out-of-range" && volts is <11.8m or >15.5m)return voltage;
        if(source!="hardware-probe" && state=="close-failed")return "Schließen fehlgeschlagen · "+voltage;
        if(source!=ElmReading.Live && state=="api-mismatch")return "API abweichend · "+voltage;
        if(volts==null)
        {
            if(source!="hardware-probe" && ElmErrors.TryGetValue(state,out var detail))return detail;
            if(source!=ElmReading.Live && state=="voltage-unavailable")return "Spannung nicht verfügbar";
            if(source=="simulation" && state=="probe-failed")return "Adapterprobe fehlgeschlagen";
        }
        throw new InvalidDataException("Zustand passt nicht zur Quelle oder zum Spannungswert.");
    }

    private static readonly Dictionary<string,string> ElmErrors=new()
    {
        ["unexpected-input"]="Unklarer Portinhalt",["port-unavailable"]="Port nicht verfügbar",
        ["identity-timeout"]="Zeitüberschreitung bei ATI",["identity-invalid"]="Kennung unklar",
        ["voltage-timeout"]="Zeitüberschreitung bei ATRV",["voltage-unsupported"]="ATRV nicht unterstützt",
        ["voltage-invalid"]="Spannungsantwort ungültig",["communication-error"]="Kommunikation unterbrochen"
    };

    public string Html()
    {
        var sheet=new OfflineTestSheet("GD101 · Spannungsreihe",Label);
        sheet.Text(Summary);
        sheet.Text(NextCheck);
        sheet.StartTable("Probe","Zeit UTC","Spannung","Befund");
        foreach(var p in Points)
            sheet.Row(p.Stop,p.Number.ToString(CultureInfo.InvariantCulture),p.Utc?.ToString("O")??"unbekannt",
                Voltage(p.Volts),(p.Stop?"Stopp · ":"")+p.Finding);
        sheet.EndTable();
        sheet.Text("OBDetektiv-Prüfbereich 11,8–15,5 V. "+Limit);
        return sheet.Finish();
    }

    public static SupplyReview Example()=>SupplyHistory.Describe("simulation",[
        new(null,12.60m,"within-development-limits"),new(null,11.79m,"voltage-out-of-range"),
        new(null,null,"voltage-timeout"),new(null,12.24m,"within-development-limits")]);
}
