namespace OBDetektiv.Core;

public sealed record GuidedSignalStep(string Step,string State,int Known,int Required,string Instruction,int ReportedUnsupported=0);
public sealed record GuidedSignalReview(string Schema,string Source,string Context,IReadOnlyList<GuidedSignalStep> Steps,string? Next,string Limitation);

// Completeness of normalized observations, not component health or hardware authorization.
public static class GuidedSignalPlan
{
    private static readonly string[] Order=["on","set","resume","plus","minus","cancel","off","brake-light","brake-pedal","clutch"];
    public static GuidedSignalReview Review(DossierInput input)
    {
        if(input.Topic!="cruise")throw new InvalidDataException("Tempomatakte erforderlich.");
        var report=DiagnosticDossier.Review(input);
        var rows=SignalMatrix.Analyze(input.Signals!).Evidence.ToDictionary(r=>(r.Step,r.Channel));
        var captures=report.DigitalEvidence.ToDictionary(r=>r.Step);
        var steps=new List<GuidedSignalStep>();
        foreach(var step in Order)
        {
            int required=DigitalSignals.Pedal(step)?3:6, known=0;
            foreach(var channel in DigitalSignals.Pedal(step)?new[]{"01"}:new[]{"01","16"})
                if(rows.TryGetValue((step,channel),out var r))known+=(r.Before.HasValue?1:0)+(r.During.HasValue?1:0)+(r.After.HasValue?1:0);
            int unsupported=captures.TryGetValue(step,out var capture)
                ? capture.PhaseSamples.Sum(s=>(s.EngineReportedUnsupported?1:0)+(s.ColumnReportedUnsupported?1:0)) : 0;
            string state=(step,input.Context) switch
            {
                ("clutch","automatic")=>"not-applicable",
                ("clutch","unknown")=>"context-required",
                _ when known==required=>"complete",
                _ when known+unsupported==required=>"reported-unsupported",
                _ when known+unsupported==0=>"missing",
                _=>"partial"
            };
            string hint=step switch{"on"=>"Ausgang AUS, EIN betätigen, EIN beibehalten.","off"=>"Ausgang EIN, AUS betätigen, AUS beibehalten.","clutch" when state=="context-required"=>"Getriebevariante bestätigen; keine Kupplungsprüfung voraussetzen.","clutch" when state=="not-applicable"=>"Für gewählte Automatik nicht anwendbar.",_=>"Ausgangszustand erfassen, Bedienhandlung ausführen, anschließend loslassen und erneut erfassen."};
            if(state=="reported-unsupported")hint="Gemeldete Nichtunterstützung dokumentiert. Geeignete unabhängige Quelle prüfen, falls der Signalweg offen bleibt.";
            steps.Add(new(step,state,known,required,hint,unsupported));
        }
        return new("autodiag.guided-signals.v1",report.Source,input.Context,steps,steps.FirstOrDefault(s=>s.State is "missing" or "partial")?.Step,"Nur normalisierte Standprüfungen. Vollständigkeit ist kein Nachweis funktionierender GRA. Reihenfolge ist eine Bedienhilfe, keine Hardwarefreigabe. Getriebe und Quelle nicht unabhängig verifiziert.");
    }
    public static string Summary(GuidedSignalReview r)
    {
        int complete=r.Steps.Count(s=>s.State=="complete");
        int pending=r.Steps.Count(s=>s.State is "missing" or "partial");
        var lines=r.Steps.Select(s=>
        {
            var support=s.ReportedUnsupported==0?"":$", {s.ReportedUnsupported} als nicht unterstützt gemeldet";
            return $"{s.Step}: {s.State} ({s.Known}/{s.Required} bekannt{support}) · {s.Instruction}";
        });
        return $"{complete} vollständige Prüfschritte · {pending} offen · {r.Source}\n"+string.Join("\n",lines)+"\n"+r.Limitation;
    }
}
