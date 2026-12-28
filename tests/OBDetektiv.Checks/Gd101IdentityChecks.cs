using OBDetektiv.Core;

internal static class Gd101IdentityChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var (address,part,version) in new[] { ("19","DEMO-G","0001"), ("03","DEMO-A","0002"), ("16","DEMO-L","0003") })
        {
            var c = Gd101IdentityLab.Sample(address);
            var result = Gd101Identity.Parse(ReportJson.Serialize(c));
            check(result.Complete && result.Address == address && result.Source == "simulation" &&
                !result.LiveAllowed && result.Observations.Select(x => x.Value).SequenceEqual([part,version]) &&
                result.Observations.Select(x => x.ReplyMs).SequenceEqual([9050,10250]),
                "GD101 first ID without prior identity, contact or gateway scan " + address);
            check(result.MatchedCommands.SequenceEqual(c.Exchanges.Select(x => x.Command)) &&
                result.MatchedCommands.Where(x => !x.StartsWith("AT")).SequenceEqual(["22F187","22F189"]) &&
                result.Adapter == "ELM327 v1.3a" && result.Voltage == 12.5m && result.SecondVoltage == 12.45m,
                "GD101 first ID only two reads after ELM setup " + address);
            foreach (var (name,state,count,observed) in new[] {
                ("kwp","protocol-open",0,0), ("no-route","route-open",0,0), ("wrong-id","invalid-frame",13,0),
                ("silent","timeout",13,0), ("supply","voltage-out-of-range",14,1),
                ("negative","negative",15,1), ("close","close-failed",15,2) })
            {
                var r = Gd101IdentityLab.Run(address,name);
                check(r.State == state && r.MatchedCommands.Length == count && r.Observations.Count == observed &&
                    !r.Complete && !r.LiveAllowed && r.Closed == (count == 0 ? null : name != "close"),
                    $"GD101 first ID stop {address} {name} ({r.State})");
            }
        }

        var sample = Gd101IdentityLab.Sample("19");
        var manual = sample with { Source = "manual-unverified", CapturedAt = sample.CapturedAt.ToOffset(TimeSpan.FromHours(2)) };
        var external = Gd101Identity.Parse(ReportJson.Serialize(manual));
        check(external.Source == "manual-unverified" && !external.LiveAllowed &&
            external.CapturedAt.EqualsExact(manual.CapturedAt) && external.Observations[0].Raw == "62F18744454D4F2D47",
            "GD101 first ID manual capture retains source, bytes and time");
        Gd101IdCapture Edit(int i,IdExchange step) => sample with {
            Exchanges = sample.Exchanges.Select((e,n) => n == i ? step : e).ToArray() };
        Gd101IdCapture Reply(int i,string value) => Edit(i,sample.Exchanges[i] with { Reply = value });
        void Stop(Gd101IdCapture input,string state,int matched,string reason)
        {
            var r = Gd101Identity.Review(input);
            check(!r.Complete && !r.LiveAllowed && r.State == state && r.MatchedCommands.Length == matched,
                $"GD101 first ID {reason} ({r.State})");
        }
        Stop(sample with { RequestId = null },"route-open",0,"missing request ID");
        Stop(sample with { ResponseId = null },"route-open",0,"missing response ID");
        Stop(Reply(12,"22F187\r?\r>"),"unsupported",13,"echo and adapter refusal");
        Stop(Reply(12,"513 03 7F 22 12\r>"),"unsupported",13,"unsupported subfunction");
        Stop(Reply(12,"513 03 7F 22 31\r>"),"negative",13,"explicit negative response");
        Stop(Reply(12,"513 04 62 F1 87 20\r>"),"invalid-identity",13,"whitespace only");
        Stop(sample with { Protocol = "unknown" },"protocol-open",0,"unknown protocol");
        Stop(sample with { Transport = "unknown" },"route-open",0,"unknown transport");
        Stop(sample with { RouteEvidence = "unbekannt" },"route-open",0,"missing route evidence");
        Stop(sample with { Initial = "BUSY\r>" },"unexpected-input",0,"unclear initial data");
        Stop(Reply(0,"OTHER\r>"),"identity-invalid",1,"unknown adapter");
        Stop(Reply(1,"11.79V\r>"),"voltage-out-of-range",2,"low initial voltage");
        Stop(Reply(5,"A6\r>"),"setup",6,"automatic protocol");
        Stop(Reply(11,"?\r>"),"setup",12,"unsupported filter");
        Stop(sample with { RequestId = "505" },"wrong-command",10,"unexpected header");
        Stop(sample with { ResponseId = "505" },"wrong-command",11,"unexpected filter");
        Stop(Edit(12,sample.Exchanges[12] with { Command = "1902FF" }),"wrong-command",12,"no DTC operation");
        Stop(Edit(14,sample.Exchanges[14] with { Command = "22F187" }),"wrong-command",14,"no repeated DID");
        Stop(Reply(12,"513 10 09 62 F1 87 44 45 4D\r511 21 4F 2D 47\r>"),"invalid-frame",13,"foreign continuation");
        Stop(Reply(12,"513 10 09 62 F1 87 44 45 4D\r513 22 4F 2D 47\r>"),"invalid-frame",13,"sequence");
        Stop(Reply(12,"513 04 62 F1 89 41\r>"),"unrelated",13,"wrong DID");
        Stop(Reply(12,"513 04 62 F1 87 FF\r>"),"invalid-identity",13,"opaque part number");
        Stop(Reply(12,"513 03 7F 22 78\r>"),"pending",13,"pending only");
        Stop(Reply(12,"513 03 7F 22 11\r>"),"unsupported",13,"unsupported DID service");
        Stop(Reply(12,"NO DATA\r>"),"no-response",13,"no data");
        Stop(Reply(12,"513 04 62 F1 87 41\r"),"incomplete",13,"prompt missing");
        Stop(Reply(12,"513 04 62 F1 87 41\r>>"),"invalid-prompt",13,"ambiguous prompt");
        Stop(Reply(13,"15.51V\r>"),"voltage-out-of-range",14,"overvoltage");
        Stop(sample with { Exchanges = sample.Exchanges[..13] },"missing",13,"partial capture");
        Stop(Edit(14,sample.Exchanges[14] with { ElapsedMs = 4000 }),"timeout",14,"reply deadline");
        Stop(Edit(14,sample.Exchanges[14] with { StartMs = 25001 }),"timeout",14,"session deadline");

        void Reject(string text,string reason)
        {
            try { Gd101Identity.Parse(text); }
            catch (InvalidDataException) { check(true,"GD101 first ID rejects " + reason); return; }
            check(false,"Expected rejection of " + reason);
        }
        void Invalid(Gd101IdCapture input,string reason) => Reject(ReportJson.Serialize(input),reason);
        Reject("[]","array root");
        Invalid(sample with { Initial = "\u007f" },"non-printable input");
        Invalid(sample with { Initial = "ü" },"non-ASCII input");
        Invalid(sample with { Address = "01" },"motor");
        Invalid(sample with { Source = "live" },"forged live source");
        Invalid(sample with { RequestId = "7DF" },"functional OBD address");
        Invalid(sample with { ResponseId = "7E8" },"engine response");
        Invalid(sample with { RequestId = sample.ResponseId },"identical IDs");
        Invalid(sample with { Exchanges = [..sample.Exchanges,sample.Exchanges[^1]] },"extra exchange");
        Invalid(Edit(2,sample.Exchanges[2] with { StartMs = 5 }),"time reversal");
        Invalid(Reply(12,new string('X',4096)),"overlong reply");
        var json = ReportJson.Serialize(sample);
        Reject(json.Replace("+00:00",""),"missing offset");
        Reject(json.Replace("\"address\":","\"address\":\"03\",\"address\":"),"duplicate target");
        Reject(json.Replace("\"address\":","\"liveAllowed\":true,\"address\":"),"forged permission");
        Reject(json.Replace("\"address\":","\"partNumber\":\"known\",\"address\":"),"preloaded identity");
        Reject(new string(' ',ReferenceScans.MaxBytes+1),"oversize");
    }
}
