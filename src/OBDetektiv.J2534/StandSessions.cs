using OBDetektiv.Core;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBDetektiv.J2534;

// User-associated historical observations only. No driver, port, live permissions or requests.
public sealed record StandSession(string Schema,string Source,string? VehicleProfileId,string CycleId,
    string? IgnitionUtc,string LeverBefore,string ReportedCruise,string Stop,string Note,
    JsonElement? Supply,GraCycle? Gra);

public sealed record StandObservation(string CycleId,string? IgnitionUtc,string LeverBefore,string ReportedCruise,
    string Stop,string Note,SupplyReplay? Supply,GraReview? Gra,string Revision)
{
    public string Lever=>LeverBefore switch {"on"=>"EIN","off"=>"AUS",_=>"unbekannt"};
    public string Function=>ReportedCruise switch {"working"=>"funktionierte","failed"=>"ausgefallen",_=>"unbekannt"};
    public string StopText=>Stop switch
    {
        "open-timeout"=>"Zeitüberschreitung beim Öffnen","communication"=>"Kommunikationsabbruch",
        "supply"=>"Versorgung unklar","release"=>"Adapterfreigabe ungeklärt",_=>"kein Stopp eingetragen"
    };
    public decimal? ManualGraVolts { get; init; }
    public bool ManualVoltageStop=>GraFollowUp.OutsideSupplyRange(ManualGraVolts);
    public bool HasStop=>Stop!="none" || Supply?.FirstStop!=null || ManualVoltageStop;
    public string Summary=>$"{CycleId}   ·   Zündung {IgnitionUtc??"Zeit unbekannt"}\n"+
        $"Hebel vorher {Lever}   ·   GRA {Function}   ·   {StopText}\n"+
        (Supply==null?"Keine Spannungsreihe":Supply.Label+" · "+Supply.Summary+"\n"+
            string.Join("\n",Supply.Points.Select(p=>$"{p.Number} · {p.Utc?.ToString("O")??"Zeit unbekannt"} · {SupplyReplay.Voltage(p.Volts)} · {p.Finding}"))+
            "\n"+Supply.NextCheck)+"\n"+
        (Gra==null?"Keine GRA-Aufnahme":$"{Gra.Tracks.Length} Signalspuren · {Gra.CapturedUtc??"Zeit unbekannt"} · {Gra.NextCheck}")+
        (Note.Length==0?"":"\nNotiz · "+Note);
}

public sealed record StandSessionReview(string Source,string? VehicleProfileId,StandObservation A,StandObservation? B,
    GraCycleComparison? Signals,string[] Findings,string NextCheck)
{
    public required StandStopCheck[] StopChecks { get; init; }
    public string Schema=>"autodiag.stand-session-review.v1";
    public string Label=>Source=="simulation"?"SIMULATION":"OFFLINE · manuell zugeordnet · ungeprüft";
    public string Limit=>"Reihenfolge nach Auswahl. Profil und Zündwechsel laut Angabe. Keine bestätigte Fahrzeugidentität, Ursache oder Live-Freigabe.";
    public string Html()
    {
        var sheet=new OfflineTestSheet(B==null?"Q5 · Standprotokoll":"Q5 · Gegenprobe",Label);
        foreach(var (slot,entry) in new[]{("A",A),("B",B)})
        {
            if(entry==null)continue;
            sheet.Heading(slot+" · "+entry.CycleId);
            sheet.Text($"Zündung · {entry.IgnitionUtc??"Zeit unbekannt"} · Hebel vorher {entry.Lever} · GRA {entry.Function}");
            sheet.Text("Manuell · "+entry.StopText);
            if(entry.Note.Length>0)sheet.Text("Notiz · "+entry.Note);
            if(entry.Supply is {} supply)
            {
                sheet.Text(supply.Label+" · "+supply.Summary);
                sheet.Text(supply.NextCheck);
                sheet.StartTable("Probe","UTC","Spannung","Befund");
                foreach(var p in supply.Points)sheet.Row(p.Stop,p.Number.ToString(CultureInfo.InvariantCulture),
                    p.Utc?.ToString("O")??"unbekannt",SupplyReplay.Voltage(p.Volts),(p.Stop?"Stopp · ":"")+p.Finding);
                sheet.EndTable();
            }
            else sheet.Text("Keine Spannungsreihe zugeordnet.");
            sheet.Text(entry.Gra is {} gra?$"GRA-Aufnahme · {gra.CapturedUtc??"Zeit unbekannt"} · {gra.Tracks.Length} Spuren":"Keine GRA-Aufnahme.");
            sheet.Text("Revision · "+entry.Revision);
        }
        sheet.Heading("Auswertung");
        sheet.Text(NextCheck);
        foreach(var check in StopChecks.Skip(1))sheet.Text(check.Summary);
        foreach(var finding in Findings)sheet.Text(finding);
        if(Signals is {} comparison)
        {
            sheet.Heading($"GRA · {comparison.Plan.Complete} von {comparison.Plan.Planned} geplanten Spuren vergleichbar");
            if(StopChecks.Length==0)sheet.Text(comparison.NextCheck);
            else sheet.Text("Nur gespeicherte Signalbefunde. Stopp bleibt bestehen.");
            foreach(var item in comparison.Plan.Open)sheet.Text("□ "+item);
        }
        sheet.Text(Limit);
        return sheet.Finish();
    }
}

public static class StandSessions
{
    public const string Schema="autodiag.stand-session.v1";
    public const int MaxBytes=1_600_000;
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,MaxDepth=14,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    // Retain the selected series as a snapshot. Ignore arbitrary summary text supplied by an importer.
    public static JsonElement Snapshot(SupplyReplay replay)
    {
        var points=replay.Points.Select(p=>new SupplyPoint(p.Utc,p.Volts,p.State)).ToArray();
        return JsonSerializer.SerializeToElement(SupplyHistory.Describe(replay.Origin,points),Options);
    }

    public static StandSession Create(string profile,string cycle,string? utc,string lever,string function,string stop,
        string note,SupplyReplay? supply,GraCycle? gra)
    {
        var session=new StandSession(Schema,"offline-unverified",profile,cycle,utc,lever,function,stop,note,
            supply==null?null:Snapshot(supply),gra);
        _=Inspect(session);
        return session;
    }

    public static StandSession Load(string path)=>Parse(OfflineEvidenceFiles.ReadJson(path,MaxBytes));

    public static StandSession Parse(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length>MaxBytes)throw new InvalidDataException("Standprotokoll zu groß.");
        if(bytes.StartsWith(Encoding.UTF8.Preamble))bytes=bytes[3..];
        try
        {
            var session=JsonSerializer.Deserialize<StandSession>(bytes,Options)??throw new InvalidDataException("Leeres Standprotokoll.");
            _=Inspect(session);
            return session;
        }
        catch(JsonException ex){throw new InvalidDataException("Ungültiges Standprotokoll bei "+ex.Path,ex);}
    }

    public static void SaveNew(StandSession session,string path)
    {
        _=Inspect(session);
        var text=ReportJson.Serialize(session);
        if(Encoding.UTF8.GetByteCount(text)>MaxBytes)throw new InvalidDataException("Standprotokoll zu groß.");
        DiagnosticDossier.SaveNewText(OfflineEvidenceFiles.JsonPath(path),text);
    }

    private static DateTimeOffset? Start(string? raw)
    {
        if(raw==null)return null;
        if(!DateTimeOffset.TryParseExact(raw,"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var stamp) || stamp==DateTimeOffset.MinValue)
            throw new InvalidDataException("Zündzeit in UTC angeben (JJJJ-MM-TTThh:mm:ssZ) oder leer lassen.");
        return stamp;
    }

    private static IEnumerable<DateTimeOffset> Times(SupplyReplay? supply,GraReview? gra)
    {
        if(supply!=null)foreach(var p in supply.Points)if(p.Utc is {} time)yield return time;
        if(gra?.CapturedUtc is {} utc)yield return DateTimeOffset.Parse(utc,CultureInfo.InvariantCulture);
    }

    internal static StandObservation Inspect(StandSession session)
    {
        if(session is not {Schema:Schema,Source:"simulation" or "offline-unverified",CycleId.Length:>0 and <=48,
            LeverBefore:"unknown" or "on" or "off",ReportedCruise:"unknown" or "working" or "failed",
            Stop:"none" or "open-timeout" or "communication" or "supply" or "release",Note.Length:<=400} ||
            session.CycleId.Trim()!=session.CycleId || session.CycleId.Any(char.IsControl) ||
            session.Note.Any(c=>char.IsControl(c) && c is not ('\n' or '\r')))
            throw new InvalidDataException("Zyklusname, Angaben oder Notiz ungültig.");
        bool valid=Guid.TryParseExact(session.VehicleProfileId,"N",out var key) && key!=Guid.Empty &&
            key.ToString("N")==session.VehicleProfileId;
        if(session.Source=="simulation"?session.VehicleProfileId!=null:!valid)
            throw new InvalidDataException("Reale Zuordnung braucht eine lokale Profil-ID. Simulation ohne Profil.");
        var start=Start(session.IgnitionUtc);
        var supply=session.Supply is {} el?SupplyReplay.Parse(Encoding.UTF8.GetBytes(el.GetRawText())):null;
        if(supply!=null && supply.Source!=session.Source)
            throw new InvalidDataException("Spannungsquelle passt nicht zum Standprotokoll.");
        GraReview? gra=null;
        if(session.Gra is {} cycle)
        {
            gra=GraCycles.Review(cycle);
            if(gra.Source!=session.Source || cycle.Context.VehicleProfileId!=session.VehicleProfileId ||
               cycle.Context.CycleId!=session.CycleId || cycle.Context.ReportedCruise!=session.ReportedCruise)
                throw new InvalidDataException("GRA-Quelle, Fahrzeugprofil, Zyklusname oder gemeldete Funktion weicht ab.");
        }
        if(start is { } ignition && Times(supply,gra).Any(t=>t<ignition))
            throw new InvalidDataException("Eine zugeordnete Messung liegt vor der angegebenen Zündzeit.");
        string revision=Convert.ToHexString(SHA256.HashData(Encode(session)));
        return new(session.CycleId,session.IgnitionUtc,session.LeverBefore,session.ReportedCruise,session.Stop,session.Note,supply,gra,revision)
            {ManualGraVolts=session.Gra?.Context.SupplyVolts};
    }

    internal static byte[] Encode(StandSession session) => JsonSerializer.SerializeToUtf8Bytes(session, Options);

    internal static void RequireDistinct(StandObservation a, StandObservation b)
    {
        if (string.Equals(a.CycleId, b.CycleId, StringComparison.OrdinalIgnoreCase) ||
            a.IgnitionUtc != null && a.IgnitionUtc == b.IgnitionUtc)
            throw new InvalidDataException("Zwei unterschiedliche Zündzyklen erforderlich.");
        if (Start(a.IgnitionUtc) is { } t1 && Start(b.IgnitionUtc) is { } t2 &&
            (t1 < t2 && Times(a.Supply, a.Gra).Any(t => t >= t2) ||
             t2 < t1 && Times(b.Supply, b.Gra).Any(t => t >= t1)))
            throw new InvalidDataException("Eine Messung fällt bereits in den anderen Zündzyklus.");
        if (a.Supply is { } left && b.Supply is { } right && left.Origin == right.Origin &&
            (left.Points.SequenceEqual(right.Points) || Times(left, null).Intersect(Times(right, null)).Any()))
            throw new InvalidDataException("Spannungsreihen nicht eindeutig getrennt. Zuordnung beider Dateien prüfen.");
    }

    public static StandSessionReview Review(StandSession first,StandSession? second=null)
    {
        var a=Inspect(first);
        StandObservation? b=null;
        GraCycleComparison? signals=null;
        var findings=new List<string>();
        if(second!=null)
        {
            b=Inspect(second);
            if(first.Source!=second.Source || first.VehicleProfileId!=second.VehicleProfileId)
                throw new InvalidDataException("Verschiedene Quellen oder Profile. Kein Vergleich.");
            RequireDistinct(a,b);
            if(a.Supply is {} left && b.Supply is {} right && left.Origin!=right.Origin)
                findings.Add("Verschiedene Adapterwege. Spannungsreihen separat beurteilen.");
            if(first.Gra!=null && second.Gra!=null)signals=GraCycles.Compare(first.Gra,second.Gra);
            if(a.ReportedCruise=="unknown" || b.ReportedCruise=="unknown")
                findings.Add("Mindestens eine GRA-Funktion unbekannt. Die Schalterstellung allein belegt keine Funktion.");
            else if(a.ReportedCruise==b.ReportedCruise)
                findings.Add("Gleiches Verhalten gemeldet. Eine Gegenprobe mit anderem Verhalten fehlt.");
            else if(a.LeverBefore==b.LeverBefore && a.LeverBefore!="unknown")
                findings.Add($"Beide Male Hebel {a.Lever}, Ausfall nur in {(a.ReportedCruise=="failed"?"A":"B")}. Die gemeldete Ausgangsstellung allein erklärt den Unterschied nicht.");
            else findings.Add("GRA-Funktion unterschiedlich. Hebelstellung und weitere Bedingungen getrennt prüfen.");
            if(signals==null)findings.Add("Ohne zwei GRA-Aufnahmen ist kein Vergleich der Steuergerätesignale möglich.");
        }
        foreach(var (slot,item) in new[]{("A",a),("B",b)})
        {
            if(item==null)continue;
            if(item.Stop!="none")findings.Add($"{slot} · Manuell dokumentiert · {item.StopText}.");
            if(item.Supply?.FirstStop!=null)findings.Add($"{slot} · {item.Supply.NextCheck}");
            if(item.ManualGraVolts is {} volts)
                findings.Add($"{slot} · GRA-Angabe (manuell) · {volts.ToString(CultureInfo.GetCultureInfo("de-DE"))} V"+
                    (item.ManualVoltageStop?" · Stopp außerhalb 11,8–15,5 V.":""));
            if(item.IgnitionUtc==null || item.Supply?.MissingTimes>0 || item.Gra is {CapturedUtc:null})
                findings.Add($"{slot} · Zeitangaben unvollständig. Zeitliche Zuordnung nur laut Angabe.");
            if(item.Supply?.TimeConflict==true)findings.Add($"{slot} · Zeitfolge der Einzelproben prüfen.");
            if(item.Supply==null)findings.Add($"{slot} · Versorgung nicht durch eine Messreihe dokumentiert.");
        }
        if(signals!=null)findings.AddRange(signals.Plan.Contrasts.Select(c=>c.Finding));
        var checks=StandStopPlan.Build(a,b);
        string next=checks.Length>0?"Stopp · "+checks[0].Summary+" Keine automatische Wiederholung oder Freigabe.":
            signals?.NextCheck??(b==null?"Für die Gegenprobe einen getrennten Zündzyklus mit eigenen Angaben sichern.":
            "Verfügbarkeit passender GRA-Aufnahmen für beide Zyklen klären.");
        return new(first.Source,first.VehicleProfileId,a,b,signals,findings.ToArray(),next){StopChecks=checks};
    }

    public static StandSession Example(string slot)
    {
        var cycle=GraCycleLab.Example("set",slot);
        var first=slot=="A";
        var start=first?"2026-01-02T08:25:00Z":"2026-01-02T15:55:00Z";
        var sample=new SupplyPoint(Start(start)!.Value.AddMinutes(1),cycle.Context.SupplyVolts,"within-development-limits");
        return new(Schema,"simulation",null,cycle.Context.CycleId,start,"on",cycle.Context.ReportedCruise,"none","",
            JsonSerializer.SerializeToElement(SupplyHistory.Describe("simulation",[sample]),Options),cycle);
    }
}
