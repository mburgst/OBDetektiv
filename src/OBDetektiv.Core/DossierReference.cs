using System.Text.Json.Serialization;

namespace OBDetektiv.Core;

public sealed record DossierReferenceSnapshot(
    [property:JsonRequired] string EntryId,
    [property:JsonRequired] string VehicleProfileId,
    [property:JsonRequired] ReferenceScanCapture Capture);

public sealed record DossierReferenceReview(DossierReferenceSnapshot Snapshot,ReferencePlanResult Plan,ReferencePlanItem? Next);

public static class DossierReferences
{
    public static string Summary(DossierReferenceReview review)
    {
        var capture=review.Snapshot.Capture;
        return $"Historische Modulreferenz · {capture.Tool} {capture.ToolVersion} · Alias {capture.VehicleAlias}\n"+
            $"Erfassungskontext: {capture.CaptureContext??"unbekannt"}\n"+ReferenceScanPlan.Summary(review.Plan,focusOnly:true);
    }

    internal static DossierReferenceReview? Review(DossierInput input)
    {
        if(input.ReferenceSnapshot is not {} snapshot)return null;
        if(input.Source!="manual-unverified"||input.VehicleProfileId is null||snapshot.VehicleProfileId!=input.VehicleProfileId||
           !Guid.TryParseExact(snapshot.EntryId,"N",out var id)||id==Guid.Empty||id.ToString("N")!=snapshot.EntryId)
            throw new InvalidDataException("Modulreferenz benötigt eine manuelle Akte mit derselben lokalen Profilzuordnung und gültiger Archiv-ID.");

        ReferenceScans.Validate(snapshot.Capture);
        if(snapshot.Capture.Source!="manual-unverified"||!ReferenceScans.HasObservations(snapshot.Capture))
            throw new InvalidDataException("Nur unabhängige manuell dokumentierte Modulbeobachtungen können zugeordnet werden.");

        var plan=ReferenceScanPlan.Build(snapshot.Capture,input.Topic,input.Context);
        var focus=plan.Items.Where(x=>x.InFocus).ToArray();
        var next=focus.FirstOrDefault(x=>x.State=="contradiction")??
            focus.FirstOrDefault(x=>x.Identity?.State!="reported-complete")??focus.FirstOrDefault();
        return new(snapshot,plan,next);
    }
}
