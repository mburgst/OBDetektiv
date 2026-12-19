namespace OBDetektiv.Core;

public sealed record ElectricalCheck(string Id,string Module,string State,string Evidence,string Action,string Boundary);
public sealed record ElectricalPlan(string Schema,string Source,string EvidenceRevision,IReadOnlyList<ElectricalCheck> Checks,string Limitation);
public static class ElectricalReview
{
    public static ElectricalPlan Review(DossierInput input)=>FromPlan(MeasurementAcquisitionPlan.Review(input));
    public static ElectricalPlan FromPlan(AcquisitionReview plan)
    {
        var checks=new List<ElectricalCheck>();
        foreach(var item in plan.Items.Where(i=>i.State!="not-applicable"))
        {
            if(plan.Topic=="cruise"&&item.Kind=="oem-signal")
                checks.Add(new(item.Id,item.Module,item.State,$"{item.Known}/{item.Expected?.ToString()??"?"} Phasen · {item.Source}",item.NextCheck,"Standprüfung; keine Aktivierung erzwingen. Elektrische Messungen an Steckern nur durch Fachkundige mit passendem Stromlaufplan."));
            else if(plan.Topic=="battery"&&(item.Id is "voltage" or "context" or "rpm"))
                checks.Add(new(item.Id,item.Module,item.State,$"{item.Known}/{item.Expected?.ToString()??"?"} Werte · {item.Source}",item.Id=="voltage"?"ECU-Spannungswert mit fachgerecht gemessener Klemmenspannung unter denselben dokumentierten Betriebsbedingungen vergleichen.":item.NextCheck,"Keine Batterie abklemmen, keine Leitungen überbrücken; Messaufbau und Herstellerangaben beachten."));
            else if(plan.Topic=="coolant"&&(item.Id is "coolant" or "iat" or "context"))
                checks.Add(new(item.Id,item.Module,item.State,$"{item.Known}/{item.Expected?.ToString()??"?"} Werte · {item.Source}",item.Id=="coolant"?"Temperatursignal bei dokumentiertem Kaltstart mit plausibler Umgebung und unabhängigem Temperaturbefund vergleichen.":item.NextCheck,"Kein Öffnen des heißen Kühlsystems; Sensor-/Leitungsmessungen nur mit verifiziertem Schaltplan."));
        }
        return new("autodiag.electrical-plan.v1",plan.Source,plan.EvidenceRevision,checks.AsReadOnly(),"Prüfhinweise, keine nachgewiesenen Defekte. Keine Pinbelegungen, Sollwerte oder Hardwareaktionen; Ergebnisse im bestehenden Prüfjournal dokumentieren.");
    }
    public static string Summary(ElectricalPlan p)=>string.Join("\n\n",p.Checks.Select(x=>$"{x.Module} · {x.Id} — {x.State}\n{x.Evidence}\n{x.Action}\n{x.Boundary}"))+"\n\n"+p.Limitation;
}
