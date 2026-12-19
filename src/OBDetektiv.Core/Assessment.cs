namespace OBDetektiv.Core;
public record DiagnosticHypothesis(string Category,string Evidence,string NextCheck);
public record CruiseAssessment(string Source,string Coverage,IReadOnlyList<DiagnosticHypothesis> Hypotheses,IReadOnlyList<string> Limits);
public static class CruiseAnalysis
{
    public static CruiseAssessment Evaluate(DiagnosticReport report)
    {
        if(report.Source!=Demo.Source)throw new NotSupportedException("Nur validierte Demo-Berichte.");
        var results=report.Results;var hypotheses=new List<DiagnosticHypothesis>();
        foreach(var r in results.Where(x=>x.Observation==Observation.NoChange))
            hypotheses.Add(r.Id=="brake"&&r.Before==true?new("Bremssignal","Im Demo-Test dauerhaft aktiv.","Bremslicht- und Bremspedalsignal getrennt vergleichen; keine Teileentscheidung."):new("Schalter / Signalpfad",$"{r.Label}: kein synthetischer Signalwechsel.","Signal im Lenksäulen- und Motorsteuergerät vergleichen; Zuordnung und Leitungen prüfen."));
        if(results.Any(x=>x.Observation is Observation.Missing or Observation.NotTested))hypotheses.Add(new("Datenlücke","Mindestens ein Signal fehlt oder ist ungeprüft.","Messwertdefinition und Steuergeräteidentität prüfen; fehlende Schritte wiederholen."));
        if(results.All(x=>x.Observation==Observation.Changed))hypotheses.Add(new("Freigabebedingungen","Alle Demo-Signale wechseln.","GRA-Freigabe, Brems-/Kupplungssignale, Motor- und ABS-Fehler prüfen."));
        return new(Demo.Source,$"{results.Count(x=>x.Observation is Observation.Changed or Observation.NoChange)} / {results.Count} auswertbar",hypotheses,["Simulation, kein realer Fahrzeugbefund.","Schalterwechsel allein beweist weder korrekte Freigabe noch einen Hardwaredefekt."]);
    }
}
