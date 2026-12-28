using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class GatewayContractChecks
{
    internal static void Run(Action<bool, string> check)
    {
        void Reject(Action action, string why)
        {
            try { action(); }
            catch (InvalidDataException) { check(true, why); return; }
            throw new Exception("Unexpected acceptance: " + why);
        }

        // All channel traffic comes from the in-process fixture. No worker or hardware.
        var id = Guid.NewGuid();
        var receipt = GatewayRehearsal.Simulate(id, "ok");
        var arch = receipt.Architecture.ToLowerInvariant();
        string json = ReportJson.Serialize(receipt);
        check(GatewayRehearsal.Review(json, id, arch, "ok").Complete, "Valid gateway transcript");
        foreach (var item in new[] {
            receipt with { Schema="v0" }, receipt with { Source="verified" }, receipt with { Address="03" },
            receipt with { Run=Guid.Empty }, receipt with { Scenario="drop" }, receipt with { Architecture="other" },
            receipt with { MessageSize=0 }, receipt with { SupplyMv=null! }, receipt with { Calls=null! },
            receipt with { Frames=null! }, receipt with { Errors=null! }, receipt with { Closed=false },
            receipt with { SupplyMv=[12500] }, receipt with { Calls=receipt.Calls[..^1] },
            receipt with { Errors=["incomplete"] }, receipt with { Frames=receipt.Frames[..^1] } })
            Reject(() => GatewayRehearsal.Review(ReportJson.Serialize(item), id, arch, "ok"),
                "Gateway receipt must match the complete run");
        Reject(() => GatewayRehearsal.Review(json, Guid.Empty, arch, "ok"), "Empty run id");
        Reject(() => GatewayRehearsal.Review(json, id, "arm", "ok"), "Unsupported architecture");
        foreach (var bad in new[] { "", "null", "{", "[]", new string(' ',32769) })
            Reject(() => GatewayRehearsal.Review(bad, id, arch, "ok"), "Invalid gateway envelope");
        for (int i=0; i<receipt.Frames.Length; i++)
        {
            var changed = receipt.Frames.ToArray();
            changed[i] = changed[i] with { ElapsedUs=changed[i].ElapsedUs+1 };
            string edited = ReportJson.Serialize(receipt with { Frames=changed });
            Reject(() => GatewayRehearsal.Review(edited, id, arch, "ok"), "Unaccounted timing change at frame " + i);
        }

        var sample = Gd101Tp20Lab.LongSample("19");
        var setup = sample.Frames[0];
        Tp20Observation Observe(Tp20Frame first) =>
            Tp20Observation.Inspect(sample with { Frames=[first, ..sample.Frames.Skip(1)] });
        foreach (var bad in new[] { setup with { Direction="rx" }, setup with { CanId=0x201 },
            setup with { Hex="01" }, setup with { Hex="00C00010000301" }, setup with { Hex="01C10010000301" },
            setup with { Hex="01C00110000301" }, setup with { Hex="01C00011000301" },
            setup with { Hex="01C00010000801" }, setup with { Hex="01C00010000302" } })
            check(Observe(bad) is { State:"missing-setup", Service:null, ObservedTarget:null, LiveAllowed:false },
                "Invalid setup does not establish a route or service");

        var time = DateTimeOffset.UnixEpoch;
        var future = DateTimeOffset.UtcNow.AddDays(1);
        var trace = new GatewayTraceCapture(Tp20GatewayTrace.Schema, "simulation", "test", "synthetic", time, []);
        check(Tp20GatewayTrace.Inspect(trace) is { State:"missing-setup", FirstService:null, RouteConfirmed:false },
            "Empty trace has no setup and no first service");
        foreach (var bad in new[] { null!, trace with { Schema="v2" }, trace with { Source="verified" },
            trace with { Origin="" }, trace with { Origin=new string('t',201) }, trace with { Origin="test " },
            trace with { VehicleAlias="t\nt" }, trace with { VehicleAlias=new string('t',65) },
            trace with { CapturedAt=DateTimeOffset.MinValue }, trace with { CapturedAt=future } })
            Reject(() => Tp20GatewayTrace.Inspect(bad), "Invalid trace provenance or time");
        foreach (var hex in new[] { "01", "00C0", "0101" })
            check(Tp20GatewayTrace.Inspect(trace with { Frames=[setup with { Hex=hex }] }).State=="missing-setup",
                "Incomplete channel setup " + hex);
        var frame = new GatewayFirstFrame(0, "tx", 0x200, "01");
        var firstTrace = new GatewayFirstCapture(Tp20GatewayTrace.FirstSchema, "published-unverified", "test",
            "synthetic", null, [frame with { ElapsedUs=null }]);
        check(Tp20GatewayTrace.Parse(ReportJson.Serialize(firstTrace)) is
            { TimingAvailable:false, CapturedAt:null, FirstService:null }, "Absent times are never interpolated");
        foreach (var bad in new[] { firstTrace with { Schema="unknown" }, firstTrace with { Frames=null! },
            firstTrace with { Frames=[null!] }, firstTrace with { Frames=[frame with { ElapsedUs=-1 }] },
            firstTrace with { Frames=[frame,frame with { ElapsedUs=null }] },
            firstTrace with { Frames=Enumerable.Repeat(frame,129).ToArray() } })
            Reject(() => Tp20GatewayTrace.Parse(ReportJson.Serialize(bad)), "Invalid gateway frame collection");

        var capture = new Tp20GatewayCapture(Tp20GatewayObservation.Schema, "simulation", "test", time, "fixture", "5A9F91");
        Tp20GatewayObservation Parse(Tp20GatewayCapture c) => Tp20GatewayObservation.Parse(ReportJson.Serialize(c));
        check(Parse(capture) is { State:"unsupported-format", LiveAllowed:false, Limit.Length:>0 },
            "Short reply provides no gateway mapping");
        foreach (var bad in new[] { capture with { Schema="unknown" }, capture with { Source="verified" },
            capture with { Origin=" " }, capture with { Origin="a\tb" }, capture with { Origin=" a" },
            capture with { Origin=new string('x',161) }, capture with { VehicleAlias=new string('x',65) },
            capture with { VehicleAlias="a " }, capture with { CapturedAt=default }, capture with { CapturedAt=future } })
            Reject(() => Parse(bad), "Incomplete gateway record metadata");
        foreach (var (marker,end) in new[] { ("90","FF"), ("91","FE") })
        {
            string reply = "5A9F" + marker + new string('0',296) + end;
            check(Parse(capture with { ResponseHex=reply }) is { State:"unsupported-format", Pairs.Length:0 },
                "Correct size with wrong record framing supplies no pairs");
        }
    }
}
