namespace OBDetektiv.Core;

// A virtual application-layer ECU only. No driver, CAN routing, native handle or wall-clock wait.
public sealed record VirtualScenario(string Id,string Label,string ExpectedOutcome);
public sealed record VirtualRun(string Schema,string Source,string Operation,string Scenario,string ExpectedOutcome,
    string Outcome,bool MatchesExpectation,IReadOnlyList<TraceEvent> Events,UdsReadResult? Final,string Limit);
public static class VirtualEcuLab
{
    public static IReadOnlyList<VirtualScenario> Scenarios {get;}=Array.AsReadOnly(new VirtualScenario[] {
        new("healthy","Positive Antwort","positive"),new("delayed","Verzögerte Antwort","positive"),
        new("busy","Negative Antwort: beschäftigt","negative"),new("unsupported","Nicht unterstützt","negative"),
        new("silent","Keine Antwort","no-final-response"),new("pending-only","Nur Pending","no-final-response"),
        new("deadline","Antwort nach Zeitlimit","deadline-exceeded"),new("pending-limit","Zu viele Pending-Antworten","pending-limit"),
        new("truncated","Verkürzte Antwort","invalid"),new("malformed-hex","Ungültige Offline-Hex-Kodierung","invalid"),new("unrelated","Nur fremde Antwort","no-final-response"),
        new("wrong-then-right","Fremde, dann passende Antwort","positive"),new("empty-faults","Positiver leerer Fehlerspeicher","positive")});
    public static IReadOnlyList<string> Operations {get;}=Array.AsReadOnly(new[]{"part","software","version","faults"});
    public static VirtualRun Run(string operation,string scenario)
    {
        var op=UdsRead.ParseOperation(operation);
        if(scenario=="empty-faults"&&op!=UdsReadOperation.FaultStatus)throw new ArgumentException("empty-faults nur für faults.");
        var good=UdsRead.Demo(op,"positive").Reply.Hex;
        var service=UdsRead.Request(op)[0];
        string N(byte code)=>$"7F{service:X2}{code:X2}";
        string unrelated=service==0x22?"7F1931":"7F2231";
        TimedReply[] replies=scenario switch {
            "healthy"=>[new(15,good)],"delayed"=>[new(20,N(0x78)),new(200,N(0x78)),new(3800,good)],
            "busy"=>[new(20,N(0x21))],"unsupported"=>[new(20,N(0x31))],"silent"=>[],
            "pending-only"=>[new(20,N(0x78))],"deadline"=>[new(20,N(0x78)),new(4001,good)],
            "pending-limit"=>Enumerable.Range(1,9).Select(i=>new TimedReply(i*100,N(0x78))).ToArray(),
            "truncated"=>[new(20,UdsRead.Demo(op,"truncated").Reply.Hex)],"malformed-hex"=>[new(20,"ZZ")],"unrelated"=>[new(10,unrelated)],
            "wrong-then-right"=>[new(10,unrelated),new(30,good)],"empty-faults"=>[new(15,"59020F")],
            _=>throw new ArgumentException("Unbekanntes Laborszenario.")};
        // The script rejects unknown names. Every accepted script must also
        // have exactly one published expectation in the simulation catalogue.
        var spec=Scenarios.Single(x=>x.Id==scenario);
        var result=OfflineUdsTrace.Evaluate(op,new ScriptedReadTransport(replies));
        var final=result.Final is {} f?f with {Source="simulation",Route="synthetic",CapturedAt=DateTimeOffset.UnixEpoch,
            Identity=f.Identity is {} i?i with{Source="simulation"}:null,Faults=f.Faults is {} d?d with{Source="simulation"}:null}:null;
        return new("autodiag.virtual-ecu.v1","simulation",operation,scenario,spec.ExpectedOutcome,result.Outcome,
            result.Outcome==spec.ExpectedOutcome,result.Events,final,"Virtuelle UDS-Nutzdaten, keine ECU-Adresse, kein echter Zeitablauf und keine Hardwarefreigabe. Labortest prüft nur Offline-Auswertung.");
    }
    public static IReadOnlyList<VirtualRun> Suite()=>Operations.SelectMany(op=>Scenarios.Where(s=>s.Id!="empty-faults"||op=="faults").Select(s=>Run(op,s.Id))).ToArray();
}
