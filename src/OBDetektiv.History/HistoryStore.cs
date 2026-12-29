using System.Globalization;
using System.Text.Json;
using OBDetektiv.Core;
using Microsoft.Data.Sqlite;

namespace OBDetektiv.History;
public record VehicleProfile(string Id,string Label,string Model,string Engine,int ModelYear,string Transmission,DateTimeOffset CreatedAt)
{
    public string Display => $"{Label} · {Model} · {ModelYear}";
}
public record HistoryItem(string Id,string VehicleId,string Kind,string Source,DateTimeOffset CapturedAt,DateTimeOffset AddedAt,int? MileageKm,string Title)
{
    public string Display => $"{CapturedAt:yyyy-MM-dd HH:mm} UTC · {Kind} · {Source} · {Title}";
}
public record StoredEntry(HistoryItem Item,string Payload);
public record MaintenanceNote(string Text);
public record HistoryComparison(string Kind,string Source,object Result,string Limitation);

// Storage is independent of the adapter and does not issue diagnostic requests.
public sealed partial class HistoryStore
{
    public const int MaxPayload=16*1024*1024;
    public static string DefaultPath => OBDetektiv.Core.AppPaths.Combine("history.db");
    public string DatabasePath {get;}
    public HistoryStore(string path){DatabasePath=Path.GetFullPath(path);}
    private static string Utc(DateTimeOffset t)=>t.ToUniversalTime().ToString("O",CultureInfo.InvariantCulture);
    private static DateTimeOffset Date(string t)=>DateTimeOffset.ParseExact(t,"O",CultureInfo.InvariantCulture);
    private static string Text(string? s,int max){s=s?.Trim();if(string.IsNullOrWhiteSpace(s)||s.Length>max||s.Any(char.IsControl))throw new InvalidDataException("Ungültiger oder zu langer Text.");return s;}
    private static string Key(string s)=>Guid.TryParseExact(s,"N",out var id)?id.ToString("N"):throw new InvalidDataException("Ungültige ID.");
    private static string NewId()=>Guid.NewGuid().ToString("N");
    private SqliteConnection Open(bool create=true)
    {
        if(create)Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        var c=new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource=DatabasePath,Mode=create?SqliteOpenMode.ReadWriteCreate:SqliteOpenMode.ReadWrite,
            ForeignKeys=true,Pooling=false,DefaultTimeout=5
        }.ToString());
        try
        {
            c.Open();
            int version=HistorySchema.Version(c);
            if(version==0&&create)
            {
                using var transaction=c.BeginTransaction();
                version=HistorySchema.Version(c,transaction);
                if(version==0)
                {
                    HistorySchema.Initialize(c,transaction);
                    version=HistorySchema.Original;
                }
                transaction.Commit();
            }
            if(!HistorySchema.IsSupported(version))throw new NotSupportedException($"Datenbankschema {version} wird nicht unterstützt.");
            return c;
        }
        catch{c.Dispose();throw;}
    }
    private static SqliteCommand Command(SqliteConnection c,string sql,params (string Name,object? Value)[] parameters){var cmd=c.CreateCommand();cmd.CommandText=sql;foreach(var p in parameters)cmd.Parameters.AddWithValue(p.Name,p.Value??DBNull.Value);return cmd;}
    public VehicleProfile AddVehicle(string label,string model,string engine,int year,string transmission){
        if(year is <1900 or >2100)throw new InvalidDataException("Ungültiges Modelljahr.");
        var p=new VehicleProfile(NewId(),Text(label,100),Text(model,100),Text(engine,100),year,Text(transmission,80),DateTimeOffset.UtcNow);
        using var c=Open();using var cmd=Command(c,"INSERT INTO vehicles VALUES ($id,$label,$model,$engine,$year,$trans,$date)",("$id",p.Id),("$label",p.Label),("$model",p.Model),("$engine",p.Engine),("$year",p.ModelYear),("$trans",p.Transmission),("$date",Utc(p.CreatedAt)));cmd.ExecuteNonQuery();return p;
    }
    public IReadOnlyList<VehicleProfile> Vehicles(){using var c=Open();using var cmd=Command(c,"SELECT id,label,model,engine,model_year,transmission,created_utc FROM vehicles ORDER BY label,id");using var r=cmd.ExecuteReader();var list=new List<VehicleProfile>();while(r.Read())list.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetInt32(4),r.GetString(5),Date(r.GetString(6))));return list;}

    public DossierInput BindDossierVehicle(DossierInput input,string vehicleId)
    {
        _=DiagnosticDossier.Review(input);
        string id=Key(vehicleId);
        if(input.Source!="manual-unverified")throw new InvalidDataException("Nur manuelle Akten einem Fahrzeugprofil zuordnen.");
        if(input.VehicleProfileId is {} current && current!=id)
            throw new InvalidDataException("Die Akte ist bereits einem anderen Fahrzeugprofil zugeordnet.");

        if(!File.Exists(DatabasePath))throw new InvalidDataException("Keine lokale Fahrzeughistorie vorhanden.");
        using(var c=Open(create:false))RequireVehicle(c,id);

        if(input.VehicleProfileId==id)return input;
        var bound=input with
        {
            VehicleProfileId=id,
            SignalArchive=input.SignalArchive?.Select(entry=>entry with{VehicleProfileId=id}).ToArray()
        };
        _=DiagnosticDossier.Review(bound);
        return bound;
    }

    public IReadOnlyList<HistoryItem> Entries(string vehicle,int limit=500){if(limit is <1 or >5000)throw new ArgumentOutOfRangeException(nameof(limit));using var c=Open();using var cmd=Command(c,"SELECT id,vehicle_id,kind,source,captured_utc,added_utc,mileage_km,title FROM entries WHERE vehicle_id=$v ORDER BY captured_utc DESC,id LIMIT $n",("$v",Key(vehicle)),("$n",limit));using var r=cmd.ExecuteReader();var list=new List<HistoryItem>();while(r.Read())list.Add(Item(r));return list;}
    private static HistoryItem Item(SqliteDataReader r)=>new(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),Date(r.GetString(4)),Date(r.GetString(5)),r.IsDBNull(6)?null:r.GetInt32(6),r.GetString(7));
    public StoredEntry Get(string id){using var c=Open();return Get(c,id);}
    private static StoredEntry Get(SqliteConnection connection,string id,SqliteTransaction? transaction=null)
    {
        using var command=Command(connection,"SELECT id,vehicle_id,kind,source,captured_utc,added_utc,mileage_km,title,payload FROM entries WHERE id=$id",("$id",Key(id)));
        command.Transaction=transaction;
        using var reader=command.ExecuteReader();
        if(!reader.Read())throw new KeyNotFoundException("Sitzung nicht gefunden.");
        var item=Item(reader);
        var payload=reader.GetString(8);
        var validated=Validate(item.Kind,payload,item.CapturedAt);
        if(validated.Source!=item.Source||validated.Captured!=item.CapturedAt)throw new InvalidDataException("Inkonsistente gespeicherte Quelle oder Zeit.");
        return new(item,payload);
    }
    private static void RequireVehicle(SqliteConnection connection,string id,SqliteTransaction? transaction=null)
    {
        using var command=Command(connection,"SELECT 1 FROM vehicles WHERE id=$id",("$id",id));
        command.Transaction=transaction;
        if(command.ExecuteScalar() is null)throw new InvalidDataException("Fahrzeugprofil nicht in der lokalen Historie vorhanden.");
    }
    public HistoryItem Import(string vehicle,string kind,string path,string title,int? mileage=null,DateTimeOffset? captured=null){if(kind==ReferenceKind)throw new InvalidDataException("Referenzscan mit expliziter Profilzuordnung und Kontext importieren.");if(new FileInfo(path).Length>MaxPayload)throw new InvalidDataException("Datei zu groß.");return Add(vehicle,kind,File.ReadAllText(path),title,mileage,captured);}
    public HistoryItem Add(string vehicle,string kind,string payload,string title,int? mileage=null,DateTimeOffset? captured=null){
        if(kind==ReferenceKind)throw new InvalidDataException("Referenzscan mit expliziter Profilzuordnung und Kontext archivieren.");
        if(mileage<0)throw new InvalidDataException("Kilometerstand negativ.");if(kind=="faults"&&captured is null)throw new InvalidDataException("Mode-03-Import erfordert explizite Erfassungszeit mit Zeitzone; nicht die Importzeit verwenden.");var now=DateTimeOffset.UtcNow;var v=Validate(kind,payload,captured??now);var item=new HistoryItem(NewId(),Key(vehicle),kind,v.Source,v.Captured.ToUniversalTime(),now,mileage,Text(title,160));
        using var c=Open();Insert(c,item,payload);return item;
    }
    private static void Insert(SqliteConnection connection,HistoryItem item,string payload,SqliteTransaction? transaction=null)
    {
        using var command=Command(connection,"INSERT INTO entries VALUES ($id,$v,$k,$s,$c,$a,$m,$t,$p)",
            ("$id",item.Id),("$v",item.VehicleId),("$k",item.Kind),("$s",item.Source),("$c",Utc(item.CapturedAt)),
            ("$a",Utc(item.AddedAt)),("$m",item.MileageKm),("$t",item.Title),("$p",payload));
        command.Transaction=transaction;
        command.ExecuteNonQuery();
    }
    public HistoryItem Maintenance(string vehicle,string note,string title,int? mileage,DateTimeOffset? date=null)=>Add(vehicle,"maintenance",ReportJson.Serialize(new MaintenanceNote(Text(note,2000))),title,mileage,date);
    public bool DeleteEntry(string id){_=Key(id);if(File.Exists(DatabasePath))HistoryBackup.BeforeDeletion(DatabasePath);using var c=Open();using var cmd=Command(c,"DELETE FROM entries WHERE id=$id",("$id",Key(id)));return cmd.ExecuteNonQuery()==1;}
    public bool DeleteVehicle(string id){_=Key(id);if(File.Exists(DatabasePath))HistoryBackup.BeforeDeletion(DatabasePath);using var c=Open();using var cmd=Command(c,"DELETE FROM vehicles WHERE id=$id",("$id",Key(id)));return cmd.ExecuteNonQuery()==1;}
    internal static T Read<T>(string payload) where T:class =>
        JsonSerializer.Deserialize<T>(payload,ReportJson.Options) ?? throw new InvalidDataException("Leere Daten.");
    private static (string Source,DateTimeOffset Captured) Validate(string kind,string payload,DateTimeOffset fallback){
        if(System.Text.Encoding.UTF8.GetByteCount(payload)>MaxPayload)throw new InvalidDataException("Sitzung zu groß.");
        switch(kind){
            case "telemetry":var t=Read<TelemetryRecording>(payload);Telemetry.Validate(t);return (t.Source=="simulation"?"simulation":t.Source==ExternalMeasurements.Source?ExternalMeasurements.Source:"unverified-obd-mode01",t.Frames[0].CapturedAt);
            case "cruise":var d=ReportJson.Parse(payload);return ("simulation",d.CreatedAt);
            case "faults":return (ObdFaults.HistorySource(Read<ObdFaultReport>(payload)),fallback);
            case "maintenance":_=Text(Read<MaintenanceNote>(payload).Text,2000);return ("manual-note",fallback);
            case ReferenceKind:var reference=ReferenceScans.Parse(payload);return (reference.Source,reference.CapturedAt);
            default:throw new InvalidDataException("Unbekannte Sitzungsart.");
        }
    }
    public HistoryComparison Compare(string beforeId,string afterId,string metric="coolant"){
        using var c=Open();using var transaction=c.BeginTransaction(deferred:true);
        var a=Get(c,beforeId,transaction);var b=Get(c,afterId,transaction);if(a.Item.Id==b.Item.Id||a.Item.VehicleId!=b.Item.VehicleId||a.Item.Kind!=b.Item.Kind||a.Item.Source!=b.Item.Source||a.Item.CapturedAt>=b.Item.CapturedAt)throw new InvalidDataException("Zwei chronologische, unterschiedliche Sitzungen desselben Profils, Typs und derselben Quelle auswählen.");
        transaction.Commit();
        const string caveat="Manuelle Fahrzeugzuordnung; keine bestätigte Identität. Unterschiedliche Betriebsbedingungen können Unterschiede erklären. Kein Reparaturnachweis.";
        switch(a.Item.Kind){
            case "telemetry":
                var x=TelemetryComparison.Describe(Read<TelemetryRecording>(a.Payload).Frames,metric);
                var y=TelemetryComparison.Describe(Read<TelemetryRecording>(b.Payload).Frames,metric);
                return new("telemetry",a.Item.Source,new{before=x,after=y,meanChange=y.Mean-x.Mean},caveat);
            case "faults":var old=Read<ObdFaultReport>(a.Payload).Codes;var current=Read<ObdFaultReport>(b.Payload).Codes;return new("faults",a.Item.Source,new{newlyReported=current.Except(old).Order().ToArray(),notReportedInLaterResponse=old.Except(current).Order().ToArray(),reportedInBoth=old.Intersect(current).Order().ToArray()},caveat+" Nur positive Mode-03-Antworten desselben nominellen Antwortgebers. Nicht erneut gemeldet bedeutet nicht repariert. Zeit ist bei Import manuell angegeben, nicht unabhängig bestätigt.");
            case "cruise":var first=ReportJson.Parse(a.Payload);var second=ReportJson.Parse(b.Payload);return new("cruise","simulation",first.Results.Select(s=>new{step=s.Id,before=s.Observation,after=second.Results.Single(z=>z.Id==s.Id).Observation}).ToArray(),"Ausschließlich simulierte Prüfsignale.");
            case ReferenceKind:var modules=CompareReferences([a,b]);return new(ReferenceKind,modules.Source,modules,modules.Limitation);
            default:throw new InvalidOperationException("Wartungsnotizen sind nicht vergleichbar.");
        }
    }
    // Strict allowlist: no names, IDs, notes, raw data, timestamps, mileage, VIN or imported free text.
    public object ShareSummary(string id){var e=Get(id);object summary=e.Item.Kind switch{
        "telemetry"=>TelemetrySummary(Read<TelemetryRecording>(e.Payload)),
        "cruise"=>new{steps=ReportJson.Parse(e.Payload).Results.GroupBy(r=>r.Observation).Select(g=>new{state=g.Key,count=g.Count()}).ToArray()},
        "faults"=>new{count=Read<ObdFaultReport>(e.Payload).Codes.Count},
        ReferenceKind=>ReferenceSummary(ReferenceScans.Parse(e.Payload)),
        _=>throw new InvalidOperationException("Wartungsnotizen nicht für öffentliche Zusammenfassungen zugelassen.")};
        return new{schema="autodiag.support-summary.v1",kind=e.Item.Kind,source=e.Item.Source,summary,limitation="Nur technische Zählwerte; vor Veröffentlichung prüfen."};
    }
    private static object TelemetrySummary(TelemetryRecording r)=>new{frames=r.Frames.Count,metrics=ObdMode01.Pids.Select(p=>new{metric=p.Key,available=r.Frames.Count(f=>f.Values.Any(v=>v.Id==p.Key&&v.Value.HasValue))}).ToArray()};
    public static DateTimeOffset ParseCapture(string text){if(text.Length<20||!(text.EndsWith("Z",StringComparison.Ordinal)|| ((text[^6]=='+'||text[^6]=='-')&&text[^3]==':'))||!DateTimeOffset.TryParse(text,CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))throw new InvalidDataException("ISO-Zeit mit Zeitzone erforderlich, z. B. 2026-12-12T10:00:00+01:00.");return date;}
    public static void WriteNew(string path,string content){using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.Write(content);}
}
