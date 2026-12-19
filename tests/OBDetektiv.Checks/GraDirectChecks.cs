using OBDetektiv.Core;

internal static class GraDirectChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var address in new[] { "03", "16" })
        {
            var tx = address == "03" ? "501" : "502";
            string[] frames = [tx+" 03 22 F1 87", tx+" 03 22 F1 89", tx+" 03 19 02 FF"];
            foreach (var (scenario, sent, outcome) in new[] {
                ("identity",2,"identity-only"), ("faults",3,address == "03" ? "positive" : "positive-empty"),
                ("mismatch",2,"identity-mismatch"), ("supply",2,"supply-stop"),
                ("silent",1,"no-response"), ("negative",3,"negative") })
            {
                var trial = GraDirectLab.Run(address,scenario);
                check(trial.SentFrames.SequenceEqual(frames[..sent]) && trial.Report.Outcome == outcome &&
                    !trial.Report.LiveAllowed && (scenario == "faults" || trial.Report.Faults?.Codes == null),
                    $"GRA direct virtual endpoint {address} {scenario}");
            }
        }
        var c = GraDirectLab.Sample("03");
        var first = c.Exchanges[0];
        var second = c.Exchanges[1];
        var third = c.Exchanges[2];
        GraDirectCapture WithModule(Func<ReferenceModule,ReferenceModule> edit, string address = "03") =>
            c with { Reference = c.Reference with { Modules = c.Reference.Modules.Select(m =>
                m.Address == address ? edit(m) : m).ToArray() } };
        GraDirectCapture Exchange(int index, GraCanExchange replacement) =>
            c with { Exchanges = c.Exchanges.Select((e,i) => i == index ? replacement : e).ToArray() };
        GraDirectCapture FirstReply(params string[] frames) =>
            Exchange(0, first with { Replies = [new(10,frames)] });
        GraDirectReport Run(GraDirectCapture capture) => GraDirectRead.Parse(ReportJson.Serialize(capture));
        void Stop(GraDirectCapture input,string state,int steps,string reason)
        {
            var r = Run(input);
            check(!r.LiveAllowed && r.Outcome == state && r.Steps.Count == steps &&
                r.UnusedExchanges == input.Exchanges.Length - steps && r.Faults?.Codes == null &&
                (steps == 3 || !r.Steps.Any(s => s.Request == "1902FF")), $"GRA direct stop {reason} ({r.Outcome})");
        }
        var a = Run(c);
        check(!a.LiveAllowed && a.Steps.Select(s => s.Request).SequenceEqual(["22F187","22F189","1902FF"]) &&
            a.Steps.Select(s => s.Value).SequenceEqual(["DEMO-A","0002",null]) &&
            a.Steps.Last().ResponseMs == 180 && a.Faults is { Codes: ["123456","654321"], Uds.Source: "simulation" },
            "GRA direct ABS identity before multi-frame DTCs and pending");
        var b = Run(GraDirectLab.Sample("16"));
        check(b.Address == "16" && b.Steps[0].Value == "DEMO-L" && b.Steps[1].Value == "0003" &&
            b.Faults is { Outcome: "positive-empty", Codes.Count: 0 } && !b.LiveAllowed,
            "GRA direct column identity and distinct empty response");
        var external = Run(c with { Reference = c.Reference with { Source = "manual-unverified",
            CapturedAt = c.Reference.CapturedAt.ToOffset(TimeSpan.FromHours(2)) } });
        check(external.Reference.CapturedAt.Offset == TimeSpan.FromHours(2) &&
            external.Faults?.Uds?.Source == "manual-unverified" && !external.LiveAllowed, "GRA direct origin preserved");

        var unknown = WithModule(m => m with { PartNumber = null, SoftwareVersion = null });
        var identification = Run(unknown with { Scope = "identity", Exchanges = [first,second] });
        check(identification.Outcome == "identity-only" && identification.Steps.All(s => s.Outcome == "observed") &&
            identification.Faults == null, "GRA direct identification without confirming new reference");
        Stop(unknown,"reference-incomplete",2,"missing independent fields");
        Stop(WithModule(m => m with { PartNumber = "demo-a" }),"identity-mismatch",1,"exact case");
        Stop(WithModule(m => m with { SoftwareVersion = "2" }),"identity-mismatch",2,"leading zeros");
        Stop(WithModule(m => m with { Protocol = "kwp2000" }),"protocol-open",0,"KWP");
        Stop(WithModule(m => m with { Protocol = null }),"protocol-open",0,"unknown protocol");
        Stop(WithModule(m => m with { Installation = "reported-absent" }),"target-open",0,"contradiction");
        Stop(WithModule(m => m with { Installation = "unknown" }),"target-open",0,"unconfirmed installation");
        Stop(WithModule(m => m with { PartNumber = null }, "19"),"gateway-open",0,"gateway incomplete");
        Stop(WithModule(m => m with { Installation = "reported-absent" }, "19"),"gateway-open",0,"gateway conflict");
        Stop(WithModule(m => m with { Installation = "unknown" }, "19"),"gateway-open",0,"gateway installation unknown");
        Stop(c with { Address = "16" },"target-open",0,"module swap");
        Stop(c with { Exchanges = [first] },"missing-step",1,"partial");
        Stop(Exchange(0,first with { Voltage = null }),"supply-stop",1,"no supply");
        Stop(Exchange(1,second with { Voltage = 15.51m }),"supply-stop",2,"high supply");
        Stop(Exchange(2,third with { Voltage = 11.79m }),"supply-stop",3,"low supply before DTC");
        check(Run(Exchange(2,third with { Voltage = 11.79m })).Steps[2].Request == null,
            "GRA direct supply stop never accepts DTC request");
        Stop(Exchange(0,first with { RequestFrame = "501 03 22 F1 89" }),"wrong-request",1,"unexpected DID");
        Stop(Exchange(0,first with { RequestFrame = "502 03 22 F1 87" }),"invalid-frame",1,"wrong target ID");
        Stop(Exchange(2,third with { RequestFrame = "501 01 03" }),"wrong-request",3,"no standard OBD substitution");
        Stop(FirstReply("511 10 09 62 F1 87 44 45 4D","512 21 4F 2D 41"),"invalid-frame",1,"changed CAN ID");
        Stop(FirstReply("511 10 09 62 F1 87 44 45 4D","511 22 4F 2D 41"),"invalid-frame",1,"sequence");
        Stop(FirstReply("511 10 09 62 F1 87 44 45 4D"),"invalid-frame",1,"truncated");
        Stop(FirstReply("511 04 62 F1 87 FF"),"invalid-identity",1,"nonprintable");
        Stop(FirstReply("511 04 62 F1 89 31"),"ambiguous",1,"wrong echo");
        Stop(FirstReply("511 03 7F 22 78"),"pending",1,"pending only");
        Stop(FirstReply("511 03 7F 22 11"),"unsupported",1,"unsupported read");
        Stop(FirstReply("511 03 7F 22 22"),"negative",1,"negative");
        Stop(Exchange(1,second with { Replies = [] }),"no-response",2,"no version");
        Stop(Exchange(1,second with { Replies = [second.Replies[0],second.Replies[0]] }),"ambiguous",2,"duplicate final");
        Stop(Exchange(2,third with { Replies = [new(4001,["511 03 59 02 FF"])] }),"timeout",3,"deadline");
        Stop(Exchange(2,third with { StartMs = 24900 }),"timeout",3,"whole session deadline");
        Stop(Exchange(2,third with { Replies = [new(5,["511 03 59 02 00"])] }),"inconclusive-mask",3,"unsupported bits");
        Stop(Exchange(2,third with { Replies = [new(5,["511 03 7F 19 22"])] }),"negative",3,"negative faults");

        void Reject(string text, string reason)
        {
            try { GraDirectRead.Parse(text); }
            catch (InvalidDataException) { check(true, "GRA direct rejects " + reason); return; }
            check(false, "Expected rejection of " + reason);
        }
        void Invalid(GraDirectCapture input,string reason) => Reject(ReportJson.Serialize(input),reason);
        Invalid(c with { Scope = "identity" }, "additional DTC request");
        Invalid(c with { Address = "19" }, "other module");
        Invalid(c with { RequestId = "7E0" }, "OBD request");
        Invalid(c with { ResponseId = "7E8" }, "OBD response");
        Invalid(c with { ResponseId = "800" }, "non 11-bit");
        Invalid(c with { ResponseId = c.RequestId }, "same request and response");
        Invalid(Exchange(1,second with { StartMs = 35 }), "overlap");
        Invalid(Exchange(2,third with { Replies = [third.Replies[1], third.Replies[0]] }), "time reversal");
        var json = ReportJson.Serialize(c);
        Reject(json.Replace("\"elapsedMs\": 35,", ""), "missing time");
        Reject(json.Replace("\"elapsedMs\": 35,", "\"elapsedMs\": 1,\"elapsedMs\": 35,"), "duplicate field");
        Reject(json.Replace("\"scope\":", "\"liveAllowed\":true,\"scope\":"), "privilege flag");
        Reject(json.Replace("+00:00",""), "missing offset");
        Reject(json.Replace("simulation","live"), "false provenance");
        Reject(new string(' ',ReferenceScans.MaxBytes+1), "oversize file");
    }
}
