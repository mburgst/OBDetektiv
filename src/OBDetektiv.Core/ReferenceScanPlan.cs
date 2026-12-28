namespace OBDetektiv.Core;

public record ReferenceIdentity(string State,string? PartNumber,string? SoftwareVersion,string? Protocol);
public record ReferencePlanItem(string Address,string Module,string State,string Reason,string NextCheck,bool InFocus,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ReferenceIdentity? Identity=null);
public record ReferencePlanResult(string Schema,string Source,string Topic,DateTimeOffset ReferenceTime,
    IReadOnlyList<ReferencePlanItem> Items,string Limitation)
{
    public string[] Focus => Items.Where(i => i.InFocus).Select(i => $"{i.Address} {i.Module} · " + (i.State switch
    {
        "reference-response" => i.Identity?.State == "reported-complete" ? "Antwort dokumentiert" : "Antwort, Identität lückenhaft",
        "reference-no-response" => "unbeantwortet", "reference-negative" => "abgelehnt", "unknown" => "unbekannt",
        _ => i.Reason
    })).ToArray();
}

// Logical addresses for documentation only; never used by native transport.
public static class ReferenceScanPlan
{
    public static IReadOnlyList<string> Topics {get;}=Array.AsReadOnly(new[]{"cruise","coolant","battery","general"});
    public static ReferencePlanResult Build(ReferenceScanCapture reference,string topic,string? cruiseGearbox=null)
    {
        ReferenceScans.Validate(reference);
        string[] order=topic switch{
            "cruise" when cruiseGearbox=="manual"=>["19","16","01","03"],
            "cruise"=>["19","16","01","03","02"],"coolant"=>["19","01","08","17"],
            "battery"=>["19","09","01","17"],"general"=>["19","01","03","16","09","02","08","17","44","53"],
            _=>throw new InvalidDataException("Unbekannter Diagnosebereich.")};
        var map=reference.Modules.ToDictionary(x=>x.Address,StringComparer.Ordinal);
        var rows=new List<ReferencePlanItem>();
        foreach(var id in order.Concat(VehicleCatalog.Q5.Select(x=>x.Address)).Distinct(StringComparer.Ordinal))
        {
            var module=VehicleCatalog.Q5.Single(x=>x.Address==id);map.TryGetValue(id,out var m);
            bool focus=order.Contains(id);
            ReferenceIdentity? identity=m is {Reachability:"responded"}
                ? new(m.PartNumber is not null&&m.SoftwareVersion is not null&&m.Protocol is "uds" or "kwp2000"
                    ? "reported-complete" : "reported-incomplete",m.PartNumber,m.SoftwareVersion,m.Protocol) : null;
            string state,reason,next;
            if(m?.Installation=="reported-absent" && m.Reachability=="responded")
                (state,reason,next)=("contradiction","Verbauangabe und Antwort widersprechen sich.","Originalbefunde und Fahrzeugzuordnung kontrollieren.");
            else if(m?.Reachability=="responded")
                (state,reason,next)=("reference-response","Antwort im Referenzwerkzeug dokumentiert.",identity?.State=="reported-complete"
                    ? "Gemeldete Identität unabhängig abgleichen und eine belegte Diagnoseverbindung dokumentieren."
                    : "Fehlende Teilenummer, Softwareversion oder Protokoll in der unabhängigen Referenz dokumentieren.");
            else if(m?.Reachability=="negative")
                (state,reason,next)=("reference-negative","Referenz meldet eine abgelehnte Anfrage.","Tatsächlich verwendeten Diagnosedienst und Antwort prüfen.");
            else if(m?.Reachability=="no-response")
                (state,reason,next)=("reference-no-response","Referenz meldet keine Antwort.","Betriebszustand und Diagnoseverbindung klären; kein Nachweis eines ECU-Defekts.");
            else if(m?.Installation=="reported-absent")
                (state,reason,next)=("reported-absent","Extern als nicht verbaut gemeldet; nicht verifiziert.","Bei Bedarf Verbauliste bestätigen; keine automatische Abfrage.");
            else if(m?.Installation=="reported-present")
                (state,reason,next)=("reported-present-unchecked","Verbau gemeldet, Antwort fehlt.","Referenzidentität und Erreichbarkeit dokumentieren.");
            else (state,reason,next)=("unknown","Keine ausreichende Referenzbeobachtung.","Verbau bzw. Erreichbarkeit anhand einer unabhängigen Aufnahme klären.");
            rows.Add(new(id,module.Name,state,(focus?"Diagnosefokus. ":"Ergänzender Kandidat. ")+reason,next,focus,identity));
        }
        return new("autodiag.reference-plan.v1",reference.Source=="simulation"?"simulation":"offline-unverified",topic,reference.CapturedAt,rows.AsReadOnly(),"Dokumentationsplan aus externen Angaben. Keine physischen Adressen, keine Live-Freigabe und kein AutoScan; nicht gemeldete Module sind nicht automatisch abwesend.");
    }

    public static string Summary(ReferencePlanResult plan,bool focusOnly=false)=>$"{plan.Source} · {plan.ReferenceTime:O}\n{plan.Limitation}\n\n"+
        string.Join("\n\n",plan.Items.Where(x=>!focusOnly||x.InFocus).Select(x=>$"{x.Address} · {x.Module}\n{x.State} — {x.Reason}\n"+
            (x.Identity is {} identity?$"Gemeldete Identität ({identity.State}): {identity.PartNumber??"–"} / {identity.SoftwareVersion??"–"} / {identity.Protocol??"–"}\n":"")+x.NextCheck));
}
