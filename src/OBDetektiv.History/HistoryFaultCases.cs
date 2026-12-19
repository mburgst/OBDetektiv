using OBDetektiv.Core;
using System.Text.Json;
namespace OBDetektiv.History;

public static class HistoryFaultCases
{
    // Existing positive history records only. No database changes, no automatic linking of unrelated freeze data.
    public static FaultCaseInput Create(HistoryStore store,string beforeId,string afterId)
    {
        var before=store.Get(beforeId);var after=store.Get(afterId);
        if(before.Item.Id==after.Item.Id||before.Item.VehicleId!=after.Item.VehicleId||before.Item.Kind!="faults"||after.Item.Kind!="faults"||before.Item.Source!=after.Item.Source||before.Item.CapturedAt>=after.Item.CapturedAt)
            throw new InvalidDataException("Zwei chronologische Fehlersitzungen desselben Fahrzeugprofils und derselben Quelle auswählen.");
        FaultSnapshot ConvertEntry(StoredEntry e)
        {
            var r=JsonSerializer.Deserialize<ObdFaultReport>(e.Payload,ReportJson.Options)??throw new InvalidDataException("Leerer Fehlerbefund.");
            return new(e.Item.CapturedAt,r.Responder,r.Status,r.Raw);
        }
        var result=new FaultCaseInput("autodiag.fault-case.v1","manual-unverified",ConvertEntry(after),ConvertEntry(before));
        _=FaultCases.Review(result);return result;
    }
}
