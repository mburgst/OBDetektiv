using OBDetektiv.Core;

internal static class GraModuleFaultChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var demo = GraModuleFaults.Demo();
        var json = ReportJson.Serialize(demo);
        var report = GraModuleFaults.Parse(json);
        check(!report.LiveAllowed && report.Reference.Source == "simulation" &&
            report.Gateway.Address == "19" && report.Modules.Select(r => r.Module.Address).SequenceEqual(["03","16"]),
            "GRA logical modules only and no live permission");
        check(report.Modules[0] is { Outcome: "positive", Codes: ["123456"], Uds.Source: "simulation" } &&
            report.Modules[0].Uds!.Records.Single().SupportedSetFlags.SequenceEqual(["confirmedDtc"]) &&
            report.Modules[1] is { Outcome: "reported-empty", Codes.Count: 0, Uds: null },
            "GRA pending followed by UDS evidence distinct from external KWP list");

        var baseline = GraModuleFaults.Parse(ReportJson.Serialize(ReferenceScans.Demo(false)));
        check(baseline.Modules.All(r => r is { Outcome: "not-tested", Codes: null }) &&
            baseline.Modules[0].Module.Identity?.State == "reported-incomplete", "Reference reachability is no DTC result");
        var manual = demo with { Reference = demo.Reference with { Source = "manual-unverified",
            CapturedAt = demo.Reference.CapturedAt.ToOffset(TimeSpan.FromHours(2)), CaptureContext = "Stand A" },
            Faults = [new("16", "reported-codes", ["00123","C0123-02"]), new("03","timeout")] };
        var external = GraModuleFaults.Parse(ReportJson.Serialize(manual));
        check(!external.LiveAllowed && external.Reference.Source == "manual-unverified" &&
            external.Reference.CapturedAt.EqualsExact(manual.Reference.CapturedAt) && external.Reference.CaptureContext == "Stand A" &&
            external.Modules[0] is { Outcome: "timeout", Codes: null } &&
            external.Modules[1].Codes is ["00123","C0123-02"], "GRA independent partial results, original time and unmodified codes");

        GraModuleResult Replay(params TimedReply[] frames) => GraModuleFaults.Review(demo with {
            Faults = [new("03", "uds-1902ff", Replies: frames)] }).Modules[0];
        check(Replay(new TimedReply(1,"5902FF")) is { Outcome:"positive-empty", Codes.Count:0 },
            "UDS positive empty requires a nonzero availability mask");
        check(Replay(new TimedReply(1,"5902FF1122330144556608")).Codes is ["112233","445566"], "Multiple raw UDS codes");
        foreach (var (hex, outcome) in new[] {
            ("590200","inconclusive-mask"), ("59020112345608","inconclusive-mask"), ("59020F12345600","inconclusive-mask"),
            ("5902FF1234560112345608","invalid"), ("5902FF12","invalid"), ("ZZ","invalid"),
            ("7F1978","pending"), ("7F1911","unsupported"), ("7F1912","unsupported"), ("7F1922","negative"),
            ("4300","ambiguous"), ("5901FF","ambiguous") })
        {
            var row = Replay(new TimedReply(1,hex));
            check(row.Outcome == outcome && row.Codes is null && row.Uds is null, $"GRA unknown list for {hex}");
        }
        check(Replay().Outcome == "no-response" && Replay(new TimedReply(4001,"5902FF")).Outcome == "timeout" &&
            Replay(Enumerable.Repeat(new TimedReply(3,"7F1978"),9).ToArray()).Outcome == "pending-limit",
            "GRA silence distinct from timeout and pending budget");
        check(Replay(new(1,"4300"),new(2,"5902FF")).Codes is null &&
            Replay(new(1,"5902FF"),new(2,"5902FF")).Codes is null, "Reject extra or mixed replies");

        var both = demo.Reference with { Modules = demo.Reference.Modules.Select(m =>
            m.Address == "16" ? m with { Protocol = "uds" } : m).ToArray() };
        var paired = GraModuleFaults.Review(demo with { Reference = both,
            Faults = [demo.Faults[0], new("16","uds-1902ff", Replies:[new(3,"5902FFAABBCC04")])] });
        check(paired.Modules[0].Codes is ["123456"] && paired.Modules[1].Codes is ["AABBCC"] &&
            !paired.LiveAllowed, "Replay both UDS modules independently");

        void Reject(string text, string reason)
        {
            try { GraModuleFaults.Parse(text); }
            catch (InvalidDataException) { check(true, "Rejected GRA " + reason); return; }
            check(false, "Expected rejection of GRA " + reason);
        }
        void RejectInput(GraFaultCapture input, string reason) => Reject(ReportJson.Serialize(input), reason);
        RejectInput(demo with { Faults = [demo.Faults[0],demo.Faults[0]] }, "duplicate address");
        RejectInput(demo with { Faults = [new("01","reported-empty")] }, "motor substitution");
        RejectInput(demo with { Faults = [demo.Faults[0] with { Address = "16" }] }, "UDS trace assigned to KWP");
        RejectInput(demo with { Faults = [new("16","reported-codes",[])] }, "implicit empty");
        RejectInput(demo with { Faults = [new("16","reported-codes",["C123","c123"])] }, "duplicate code");
        RejectInput(demo with { Faults = [new("03","negative",["C123"])] }, "negative with codes");
        RejectInput(demo with { Faults = [new("03","uds-1902ff", Replies:[new(5,"7F1978"),new(1,"5902FF")])] }, "time reversal");
        RejectInput(demo with { Reference = ReferenceScans.Demo(true) }, "no matching reference");
        Reject(json.Replace("reported-present","reported-absent"), "installation conflict");
        var conflict = GraModuleFaults.Parse(ReportJson.Serialize(demo.Reference).Replace("reported-present","reported-absent"));
        check(conflict.Modules.All(r => r.Outcome == "contradiction" && r.Codes is null &&
            r.NextCheck == r.Module.NextCheck) && conflict.Gateway.State == "contradiction",
            "GRA highlights conflicting reference even without separate fault observations");
        Reject(json.Replace("+00:00",""), "missing time zone");
        Reject(json.Replace("\"elapsedMs\": 10,", ""), "missing elapsed time");
        Reject(json.Replace("\"elapsedMs\": 10,", "\"elapsedMs\": 15, \"elapsedMs\": 10,"), "duplicate nested key");
        Reject(json.Replace("\"faults\":", "\"liveAllowed\":true,\"faults\":"), "transport permission");
        Reject(json.Replace("simulation","live"), "false provenance");
        Reject(new string(' ', ReferenceScans.MaxBytes+1), "oversize input");
    }
}
