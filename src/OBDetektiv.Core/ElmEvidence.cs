using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public sealed record ElmPhase(string Name,string Finding,int? ReceivedBytes,DateTimeOffset? Utc,bool Attention)
{
    internal string Time=>Utc?.ToString("O")??"";
    internal string Bytes=>ReceivedBytes?.ToString(CultureInfo.InvariantCulture)??"";
}

public sealed record ElmEvidence(string Source,string State,string? Identity,decimal? Voltage,DateTimeOffset? VoltageUtc,bool Opened,
    bool Closed,bool Stop,ElmPhase[] Phases,string NextCheck)
{
    public string Schema=>"autodiag.elm-review.v1";
    public string Label=>Source=="simulation"?"SIMULATION":"OFFLINE · ELM327 · ungeprüft";
    public string Limit=>"Antwortinhalt geprüft. Empfangspausen, physischer Anschluss und Fahrzeugidentität bleiben unbelegt. Keine Live-Freigabe.";
    public string Summary=>Label+(Stop?" · Stopp":"")+"\n"+string.Join("\n",Phases.Select(p=>
        $"{p.Name} · {p.Finding}"+(p.ReceivedBytes==null?"":$" · {p.Bytes} Bytes")+(p.Utc==null?"":" · "+p.Time)))+
        "\n"+NextCheck+"\n"+Limit;

    public string Html()
    {
        var sheet=new OfflineTestSheet("GD101 · ELM327-Einzelbefund",Label);
        sheet.Text((Stop?"Stopp · ":"")+NextCheck);
        sheet.StartTable("Schritt","Befund","Empfangene Bytes","UTC");
        foreach(var p in Phases)sheet.Row(p.Attention,p.Name,p.Finding,p.Bytes,p.Time);
        sheet.EndTable();
        sheet.Text(Limit);
        return sheet.Finish();
    }

    // Existing elm-probe JSON format. Never trust display advice or restore a port from a file.
    private sealed record Archive(string Source,string Port,string State,string? Identity,decimal? Voltage,
        string? IdentityUtc,string? VoltageUtc,bool Opened,bool Closed,string InitialHex,string IdentityHex,
        string VoltageHex,int Baud,bool Stop,string Advice);
    public const int MaxBytes=8192;
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,MaxDepth=4,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    private static DateTimeOffset? Timestamp(string? text)
    {
        if(text==null)return null;
        if(!(text.EndsWith('Z') || text.EndsWith("+00:00",StringComparison.Ordinal)) ||
           !DateTimeOffset.TryParseExact(text,["yyyy-MM-dd'T'HH:mm:ssK","yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
               CultureInfo.InvariantCulture,DateTimeStyles.None,out var time) || time==DateTimeOffset.MinValue)
            throw new InvalidDataException("Ungültige ELM-Zeit. UTC erforderlich.");
        return time;
    }

    internal static void RequireSize(int bytes)
    {
        if(bytes>MaxBytes)throw new InvalidDataException("ELM-Befund zu groß.");
    }

    private static ElmReading Decode(ReadOnlySpan<byte> bytes)
    {
        RequireSize(bytes.Length);
        if(bytes.StartsWith(Encoding.UTF8.Preamble))bytes=bytes[3..];
        Archive file;
        try{file=JsonSerializer.Deserialize<Archive>(bytes,Options)??throw new InvalidDataException("Leerer ELM-Befund.");}
        catch(JsonException ex){throw new InvalidDataException("Ungültiges ELM-Antwortformat.",ex);}
        var reading=new ElmReading(file.Source,file.Port,file.State,file.Identity,file.Voltage,
            Timestamp(file.IdentityUtc),Timestamp(file.VoltageUtc),file.Opened,file.Closed,
            file.InitialHex,file.IdentityHex,file.VoltageHex);
        if(file.Baud!=ElmPort.Baud || file.Stop!=reading.Stop)
            throw new InvalidDataException("Baudrate oder Stopp widerspricht dem ELM-Befund.");
        Validate(reading);
        return reading;
    }

    public static ElmReading ParseWorker(string json,ElmPort selected)
    {
        if(json.Length>MaxBytes)throw new InvalidDataException("ELM-Antwort zu groß.");
        var reading=Decode(Encoding.UTF8.GetBytes(json));
        if(!selected.Valid() || reading.Source!=ElmReading.Live || reading.Port!=selected.Port ||
            reading.Identity!=null && reading.IdentityUtc==null || reading.Voltage!=null && reading.VoltageUtc==null)
            throw new InvalidDataException("ELM-Antwort passt nicht zur Auswahl oder Messzeit fehlt.");
        return reading;
    }

    public static ElmEvidence Load(string path)=>Parse(OfflineEvidenceFiles.ReadJson(path,MaxBytes));
    public static ElmEvidence Parse(ReadOnlySpan<byte> bytes)=>Describe(Decode(bytes));

    public static void SaveNew(ElmReading reading,string path)
    {
        Validate(reading);
        var text=ReportJson.Serialize(reading);
        RequireSize(Encoding.UTF8.GetByteCount(text));
        DiagnosticDossier.SaveNewText(OfflineEvidenceFiles.JsonPath(path),text);
    }

    private static List<byte> Frame(string hex)
    {
        if(hex==null || hex.Length>Elm327.MaxBytes*2 || hex.Length%2!=0 || !hex.All(Uri.IsHexDigit))
            throw new InvalidDataException("Ungültige ELM-Antwortbytes.");
        return [..Convert.FromHexString(hex)];
    }

    private static void Validate(ElmReading r)
    {
        if(r.Source switch
        {
            "simulation"=>r.Port!="DEMO" || r.IdentityUtc!=null || r.VoltageUtc!=null,
            ElmReading.Live=>!ElmPort.ValidName(r.Port),
            _=>true
        })throw new InvalidDataException("Ungültige ELM-Quelle oder Anschlussangabe.");
        if(r.IdentityUtc is { } identityTime && (r.Identity==null || identityTime.Offset!=TimeSpan.Zero || identityTime==DateTimeOffset.MinValue) ||
           r.VoltageUtc is { } voltageTime && (r.Voltage==null || voltageTime.Offset!=TimeSpan.Zero || voltageTime==DateTimeOffset.MinValue) ||
           r.VoltageUtc<r.IdentityUtc)throw new InvalidDataException("Widersprüchliche ELM-Zeitangaben.");
        var initial=Frame(r.InitialHex);
        var id=Frame(r.IdentityHex);
        var volts=Frame(r.VoltageHex);
        if(r.Opened!=(r.State!="port-unavailable") || !r.Opened && (r.Closed || initial.Count!=0) ||
           r.Identity==null && (r.Voltage!=null || volts.Count!=0) ||
           r.Identity!=null && r.Identity!=Elm327.ReadIdentity(id) ||
           !Elm327.Ready(initial) && (id.Count!=0 || r.State is not ("unexpected-input" or "communication-error")))
            throw new InvalidDataException("ELM-Ablauf oder Kennung widerspricht den Antwortbytes.");

        // Timing is not in the byte stream. An incomplete reception can look syntactically valid.
        // Never promote it to a measurement when the original capture recorded an interruption.
        bool valid=r.State switch
        {
            "port-unavailable" or "unexpected-input" or "identity-timeout"=>r.Identity==null && id.Count==0,
            "identity-invalid"=>r.Identity==null && id.Count>0,
            "communication-error"=>r.Voltage==null,
            "voltage-timeout"=>r.Identity!=null && volts.Count==0,
            "voltage-invalid"=>r.Identity!=null && volts.Count>0 && r.Voltage==null,
            "voltage-unsupported" or "within-development-limits" or "voltage-out-of-range"=>
                r.Identity!=null && Elm327.ReadVoltage(volts)==(r.State,r.Voltage),
            _=>false
        };
        if(!valid)throw new InvalidDataException("ELM-Status oder Spannungswert widerspricht den Antwortbytes.");
    }

    private static ElmEvidence Describe(ElmReading r)
    {
        string identity=r.Identity??(r.State switch
        {
            "identity-timeout"=>"Zeitlimit ohne Antwort","identity-invalid"=>"Antwort nicht verwertbar",
            "communication-error"=>"nicht bestätigt",_=>"entfallen"
        });
        string voltage=r.Voltage is {} value?value.ToString("0.00#",CultureInfo.GetCultureInfo("de-DE"))+" V":r.State switch
        {
            "voltage-timeout"=>"Zeitlimit ohne Antwort","voltage-unsupported"=>"nicht unterstützt",
            "voltage-invalid"=>"Antwort nicht verwertbar","communication-error" when r.Identity!=null=>"nicht bestätigt",
            _=>"entfallen"
        };
        string initial=!r.Opened?"Anschluss nicht geöffnet":r.State=="unexpected-input"?"unklare Eingangsdaten":
            r.State=="communication-error" && r.Identity==null?"Kommunikation unterbrochen":
            r.InitialHex.Length==0?"keine Startdaten":"Startdaten akzeptiert";
        if(r.State=="voltage-out-of-range")voltage+=" · außerhalb des Prüfbereichs";
        if(r.Source!= "simulation" && r.Identity!=null && r.IdentityUtc==null)identity+=" · Zeit unbekannt";
        if(r.Source!= "simulation" && r.Voltage!=null && r.VoltageUtc==null)voltage+=" · Zeit unbekannt";
        ElmPhase[] phases=[
            new("Eingang",initial,r.InitialHex.Length/2,null,!r.Opened || r.State=="unexpected-input"),
            new("ATI",identity,r.IdentityHex.Length/2,r.IdentityUtc,r.Identity==null),
            new("ATRV",voltage,r.VoltageHex.Length/2,r.VoltageUtc,r.State!="within-development-limits"),
            new("Schließen",!r.Opened?"entfallen":r.Closed?"bestätigt":"nicht bestätigt",null,null,r.Opened&&!r.Closed)
        ];
        return new(r.Source=="simulation"?"simulation":"offline-unverified",r.State,r.Identity,r.Voltage,
            r.VoltageUtc,r.Opened,r.Closed,r.Stop,phases,r.Advice);
    }
}
