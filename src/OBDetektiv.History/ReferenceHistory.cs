using OBDetektiv.Core;

namespace OBDetektiv.History;

public sealed record ArchivedReferencePlan(string EntryId,string VehicleProfileId,string Tool,string ToolVersion,
    string VehicleAlias,string? CaptureContext,ReferencePlanResult Plan);

public sealed partial class HistoryStore
{
    public const string ReferenceKind="reference-scan";

    public HistoryItem ImportReference(string vehicleId,string path,string? context,string title,int? mileage=null)
        => ArchiveReference(vehicleId,ReferenceScans.Load(path),context,title,mileage);

    public HistoryItem ArchiveReference(string vehicleId,ReferenceScanCapture capture,string? context,string title,int? mileage=null)
    {
        ReferenceScans.Validate(capture);
        if(!ReferenceScans.HasObservations(capture))
            throw new InvalidDataException("Mindestens eine dokumentierte Modulbeobachtung erforderlich.");
        if(mileage<0)throw new InvalidDataException("Kilometerstand negativ.");
        context=ReferenceScans.NormalizeContext(context);
        if(capture.CaptureContext is {} original&&context is not null&&original!=context)
            throw new InvalidDataException("Der angegebene Kontext widerspricht dem Kontext der Aufnahmedatei.");

        string id=Key(vehicleId);
        string payload=ReportJson.Serialize(capture with{CaptureContext=capture.CaptureContext??context});
        var item=new HistoryItem(NewId(),id,ReferenceKind,capture.Source,capture.CapturedAt.ToUniversalTime(),DateTimeOffset.UtcNow,mileage,Text(title,160));
        if(!File.Exists(DatabasePath))throw new InvalidDataException("Keine lokale Fahrzeughistorie vorhanden.");

        using var connection=Open(create:false);
        using var transaction=connection.BeginTransaction();
        RequireVehicle(connection,id,transaction);
        HistorySchema.EnableReferences(connection,transaction);
        HistoryItem? existing;
        using(var command=Command(connection,"""
            SELECT id,vehicle_id,kind,source,captured_utc,added_utc,mileage_km,title FROM entries
            WHERE vehicle_id=$vehicle AND captured_utc=$time AND kind='reference-scan' AND payload=$payload
            ORDER BY added_utc,id LIMIT 1
            """,("$vehicle",id),("$time",Utc(item.CapturedAt)),("$payload",payload)))
        {
            command.Transaction=transaction;
            using var reader=command.ExecuteReader();
            existing=reader.Read()?Item(reader):null;
        }
        if(existing is null)Insert(connection,item,payload,transaction);
        transaction.Commit();
        return existing??item;
    }

    public ModuleHistoryResult ReviewReferenceHistory(IReadOnlyList<string> entryIds)
    {
        if(entryIds is null||entryIds.Count is <2 or >32)throw new InvalidDataException("Zwei bis 32 Referenzaufnahmen auswählen.");
        using var connection=Open();
        using var transaction=connection.BeginTransaction(deferred:true);
        var entries=entryIds.Select(id=>Get(connection,id,transaction)).ToArray();
        transaction.Commit();
        return CompareReferences(entries);
    }

    private static ModuleHistoryResult CompareReferences(IReadOnlyList<StoredEntry> entries)
    {
        string vehicle=entries[0].Item.VehicleId;
        if(entries.Any(e=>e.Item.VehicleId!=vehicle||e.Item.Kind!=ReferenceKind))
            throw new InvalidDataException("Nur Referenzaufnahmen desselben lokalen Fahrzeugprofils auswählen.");
        return ModuleHistory.ReviewForLocalProfile(vehicle,entries.Select(e=>ReferenceScans.Parse(e.Payload)).ToArray());
    }

    public ArchivedReferencePlan ReviewReferencePlan(string entryId,string topic)
    {
        var entry=Get(entryId);
        if(entry.Item.Kind!=ReferenceKind)throw new InvalidDataException("Einen archivierten Referenzscan auswählen.");
        var capture=ReferenceScans.Parse(entry.Payload);
        return new(entry.Item.Id,entry.Item.VehicleId,capture.Tool,capture.ToolVersion,capture.VehicleAlias,capture.CaptureContext,
            ReferenceScanPlan.Build(capture,topic));
    }

    public IReadOnlyList<HistoryItem> DossierReferenceEntries(string vehicleId)
    {
        string id=Key(vehicleId);
        if(!File.Exists(DatabasePath))return [];
        using var connection=Open(create:false);
        using var command=Command(connection,"""
            SELECT id,vehicle_id,kind,source,captured_utc,added_utc,mileage_km,title FROM entries
            WHERE vehicle_id=$vehicle AND kind='reference-scan' AND source='manual-unverified'
            ORDER BY captured_utc DESC,id LIMIT 200
            """,("$vehicle",id));
        using var reader=command.ExecuteReader();
        var result=new List<HistoryItem>();
        while(reader.Read())result.Add(Item(reader));
        return result.AsReadOnly();
    }

    public DossierInput AttachDossierReference(DossierInput input,string entryId)
    {
        if(input.Source!="manual-unverified"||input.VehicleProfileId is not {} id)
            throw new InvalidDataException("Zuerst eine manuelle Akte einem lokalen Fahrzeugprofil zuordnen.");
        if(!File.Exists(DatabasePath))throw new InvalidDataException("Keine lokale Fahrzeughistorie vorhanden.");
        using var connection=Open(create:false);
        var entry=Get(connection,entryId);
        if(entry.Item.Kind!=ReferenceKind||entry.Item.VehicleId!=id||entry.Item.Source!="manual-unverified")
            throw new InvalidDataException("Eine manuelle Referenzaufnahme desselben lokalen Profils auswählen.");
        var result=input with{ReferenceSnapshot=new(entry.Item.Id,id,ReferenceScans.Parse(entry.Payload))};
        _=DiagnosticDossier.Review(result);
        return result;
    }

    private static object ReferenceSummary(ReferenceScanCapture capture)=>new
    {
        documentedModules=capture.Modules.Count(m=>m.Reachability!="not-tested"||m.Installation!="unknown"),
        responded=capture.Modules.Count(m=>m.Reachability=="responded"),
        negative=capture.Modules.Count(m=>m.Reachability=="negative"),
        noResponse=capture.Modules.Count(m=>m.Reachability=="no-response")
    };
}
