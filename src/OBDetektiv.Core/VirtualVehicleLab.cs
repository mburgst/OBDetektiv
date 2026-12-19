namespace OBDetektiv.Core;

public sealed record VehicleLabScenario(string Id,string Label);
public sealed record VehicleLabCheck(string Id,string Label);
public sealed record VehicleLabObservation(string CheckId,string Signature,DigitalCapture? Digital=null,FaultCaseInput? Faults=null,IReadOnlyDictionary<string,string>? Modules=null);
public sealed record VehicleLabChoice(string CheckId,string Label,int DistinctOutcomes,int SeparatedPairs,int TotalPairs);
public sealed record VehicleLabResult(string Schema,string Source,string Scenario,IReadOnlyList<VehicleLabObservation> Observations,
    IReadOnlyList<string> CompatibleModels,IReadOnlyList<VehicleLabChoice> Choices,DossierInput Dossier,
    DossierReview Review,HypothesisReview Hypotheses,InvestigationReview Investigation,IReadOnlyList<string> Limits);

// Closed synthetic model library. No vehicle requests, no OEM mapping, no native dependency.
public static class VirtualVehicleLab
{
    public static IReadOnlyList<VehicleLabScenario> Scenarios {get;}=Array.AsReadOnly(new VehicleLabScenario[]{
        new("healthy","Plausible beobachtete Signale"),new("resume-transfer","RESUME nur in STG 16"),
        new("resume-origin","RESUME in beiden unverändert"),new("brake-stuck","Bremspedalsignal dauerhaft aktiv"),
        new("combined","RESUME-Weiterleitung und Bremspedal auffällig"),new("column-unavailable","Keine Daten aus STG 16"),
        new("engine-unavailable","Keine Daten aus STG 01")});
    public static IReadOnlyList<VehicleLabCheck> Checks {get;}=Array.AsReadOnly(new VehicleLabCheck[]{
        new("resume","RESUME · STG 16 / 01"),new("set","SET · STG 16 / 01"),new("brake-pedal","Bremspedal · STG 01"),
        new("brake-light","Bremslichtsignal · STG 01"),new("on","GRA EIN · STG 16 / 01"),new("off","GRA AUS · STG 16 / 01"),
        new("cancel","CANCEL · STG 16 / 01"),new("plus","Geschwindigkeit + · STG 16 / 01"),new("minus","Geschwindigkeit − · STG 16 / 01"),
        new("faults","Standard-OBD-Fehlerbefund (virtuell)"),new("modules","Modul-Erreichbarkeit 01 / 03 / 16 / 19 (virtuell)")});
    private static VehicleLabObservation Observe(string scenario,string check)
    {
        bool engineMissing=scenario=="engine-unavailable",columnMissing=scenario=="column-unavailable";
        bool brake=scenario is "brake-stuck" or "combined";
        if(check=="faults")
        {
            var snapshot=new FaultSnapshot(new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero),"7E8",
                engineMissing?"unavailable":"positive-response",engineMissing?null:brake?"43010571":"4300");
            var faults=new FaultCaseInput("autodiag.fault-case.v1","simulation",snapshot);
            return new(check,snapshot.Raw??"unavailable",Faults:faults);
        }
        if(check=="modules")
        {
            // Logical, invented observations; not a gateway installation list or CAN route.
            var modules=new Dictionary<string,string>{{"01",engineMissing?"no-response":"responding"},{"03","responding"},{"16",columnMissing?"no-response":"responding"},{"19","responding"}};
            return new(check,string.Join("/",modules.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key+":"+x.Value)),Modules:modules);
        }
        bool pedal=DigitalSignals.Pedal(check);
        bool[] normal=check switch{"on"=>[false,true,true],"off"=>[true,false,false],_=>[false,true,false]};
        var samples=new DigitalSample[3];
        for(int i=0;i<3;i++)
        {
            bool? a=pedal||columnMissing?null:check=="resume"&&scenario=="resume-origin"?false:normal[i];
            bool? b=engineMissing?null:check=="brake-pedal"&&brake?true:check=="resume"&&(scenario is "resume-transfer" or "resume-origin" or "combined")?false:normal[i];
            samples[i]=new(i*500,a,b,DigitalSignals.Phases[i]);
        }
        string Bit(bool? b)=>b is null?"?":b.Value?"1":"0";
        return new(check,string.Concat(samples.Select(s=>Bit(s.Column)))+"/"+string.Concat(samples.Select(s=>Bit(s.Engine))),
            Digital:new("autodiag.digital.v1","simulation",check,samples));
    }
    public static VehicleLabResult Run(string scenario,IReadOnlyList<string> completed)
    {
        if(!Scenarios.Any(s=>s.Id==scenario)||completed is null||completed.Count>Checks.Count||completed.Any(c=>!Checks.Any(x=>x.Id==c))||completed.Distinct(StringComparer.Ordinal).Count()!=completed.Count)
            throw new InvalidDataException("Unbekanntes Szenario, ungültige oder doppelte Laborprüfung.");
        var observations=completed.Select(c=>Observe(scenario,c)).ToArray();
        var input=DiagnosticDossier.NewCruise(SignalMatrix.Template,"automatic","SIMULATION: Tempomat funktioniert nicht") with{Source="simulation"};
        foreach(var observation in observations)
        {
            if(observation.Digital is {} capture)input=DiagnosticDossier.MergeDigital(input,capture);
            if(observation.Faults is {} faults)input=input with{Faults=faults};
        }
        var (review,hypotheses)=HypothesisWorkbench.EvaluateCase(input);
        var investigation=InvestigationPlan.FromCase(review,hypotheses);
        // Exact equality only within this finite deterministic synthetic model library.
        var candidates=Scenarios.Where(s=>observations.All(o=>Observe(s.Id,o.CheckId).Signature==o.Signature)).Select(s=>s.Id).ToArray();
        int pairs=candidates.Length*(candidates.Length-1)/2;
        var choices=Checks.Where(c=>!completed.Contains(c.Id)).Select(c=>{
            var groups=candidates.GroupBy(s=>Observe(s,c.Id).Signature,StringComparer.Ordinal).Select(g=>g.Count()).ToArray();
            return new VehicleLabChoice(c.Id,c.Label,groups.Length,pairs-groups.Sum(n=>n*(n-1)/2),pairs);
        }).OrderByDescending(c=>c.SeparatedPairs).ThenBy(c=>c.CheckId,StringComparer.Ordinal).ToArray();
        return new("autodiag.vehicle-lab.v1","simulation",scenario,observations,candidates,choices,input,review,hypotheses,investigation,
            ["Nur synthetisches Modell für normalisierte GRA-Signale, nicht das reale Q5-Verhalten. Automatik als Laborannahme.",
            "01/16-Signale und Standard-DTCs werden in die bestehende Diagnoseakte übernommen; virtuelle 03/19-Erreichbarkeit bleibt separat und ist keine Verbauliste.",
            "Getrennte Modellpaare zählen nur unterscheidbare Signaturen dieser sieben erfundenen Szenarien. Keine Wahrscheinlichkeit, kein realer Informationsgewinn und keine allgemeine Diagnosepriorität.",
            "Auch ein einziges verbleibendes Modell beweist keinen Defekt oder eine Reparatur. Keine Zeitgleichheit, OEM-Messwertdefinition oder Hardwarefreigabe."]);
    }
    public static string Summary(VehicleLabResult r)
    {
        var lines=new List<string>{"SIMULATION · "+r.Scenario,$"{r.Observations.Count} / {Checks.Count} Prüfungen · {r.CompatibleModels.Count} kompatible Labormodelle",
            "Modelle: "+string.Join(", ",r.CompatibleModels),"", "Erfasste virtuelle Beobachtungen:"};
        lines.AddRange(r.Observations.Select(o=>o.CheckId+" · "+o.Signature));
        lines.Add("\nLabormodell-Vergleich (keine reale Prüfreihenfolge):");
        lines.AddRange(r.Choices.Select(c=>$"{c.Label}: {c.SeparatedPairs}/{c.TotalPairs} Modellpaare unterscheidbar"));
        lines.Add("\nRegelbasierte Diagnoseakte: "+(r.Review.NextUnreviewed?.Action??"Kein offener Vorschlag"));
        lines.Add(HypothesisWorkbench.Summary(r.Hypotheses,false));
        lines.AddRange(r.Limits);return string.Join("\n",lines);
    }
}
