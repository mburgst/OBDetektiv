using OBDetektiv.Core;
using OBDetektiv.J2534;

namespace OBDetektiv.Desktop;

// Rendering a run must preserve negative verdicts, including mixed suites.
internal static class LabText
{
    public static string Probes(IReadOnlyList<ProbeLabRun> suite) =>
        $"SIMULATION · {suite.Count(r=>r.MatchesExpectation)} / {suite.Count} Szenarien bestanden\n"+
        string.Join("\n",suite.Select(r=>$"{(r.MatchesExpectation?"OK":"Abweichung")} · {r.Scenario} · {r.Outcome}"));

    public static string Adapter(AdapterLabResult r) =>
        $"SIMULATION · {r.Scenario}\nErwartet: {r.ExpectedOutcome} · Erhalten: {r.Outcome}\n" +
        $"{(r.MatchesExpectation ? "Erwartung erfüllt" : "Abweichung")} · {r.Writes} Schreibversuch(e), {r.Reads} Leseaufrufe, {r.ElapsedMs} virtuelle ms\n" +
        string.Join("\n", r.Timeline.Events.Select(e => $"{e.ElapsedMs} ms · {e.Kind}")) +
        $"\nNicht gespeicherte Ereignisse: {r.Timeline.OmittedEvents}\n{r.Error}\nKeine reale Verbindung oder Freigabe.";

    public static string Adapters(IReadOnlyList<AdapterLabResult> suite) =>
        $"SIMULATION · {suite.Count(r => r.MatchesExpectation)} / {suite.Count}\n" +
        string.Join("\n", suite.Select(r => $"{(r.MatchesExpectation ? "OK" : "FAIL")} · {r.Scenario} · {r.Outcome}")) + "\nKeine Hardwarevalidierung.";

    public static string Lifecycle(IReadOnlyList<LifecycleResult> runs) =>
        $"SIMULATION · Lifecycle {runs.Count(x=>x.MatchesExpectation)}/{runs.Count}\n"+
        string.Join("\n",runs.Select(x=>$"{(x.MatchesExpectation?"OK":"FAIL")} · {x.Scenario}: {string.Join(" → ",x.Stages)} · Fehler {x.Errors}"));

    public static string Ecu(VirtualRun result) =>
        $"SIMULATION · {result.Operation} / {result.Scenario}\nErwartet: {result.ExpectedOutcome}\nErhalten: {result.Outcome}\n"+
        (result.MatchesExpectation?"Test entspricht Erwartung.":"Abweichung von Erwartung!")+"\n\n"+
        string.Join("\n",result.Events.Select(e=>$"{e.ElapsedMs} ms · {e.Reply.Kind} · {e.Reply.Hex} · {e.Reply.Detail}"))+"\n\n"+result.Limit;

    public static string Ecus(IReadOnlyList<VirtualRun> suite) =>
        $"SIMULATION · {suite.Count(r=>r.MatchesExpectation)} / {suite.Count} erwartete Ergebnisse\n\n"+
        string.Join("\n",suite.Select(r=>$"{(r.MatchesExpectation?"OK":"FAIL")} · {r.Operation} / {r.Scenario} · {r.Outcome}"))+"\n\nNur Offline-Logik; keine Treiber- oder Fahrzeugvalidierung.";
}
