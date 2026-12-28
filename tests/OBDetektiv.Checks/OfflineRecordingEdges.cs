using OBDetektiv.Core;
using System.Text;

internal static class OfflineRecordingEdges
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        void Invalid(Action test, string reason)
        {
            try { test(); }
            catch (InvalidDataException) { check(true, reason); return; }
            check(false, "Unexpected acceptance: " + reason);
        }

        var normal = ElmLiveLab.Run("warm-idle").Result.Trace;
        var none = ElmLiveLab.Run("nothing-supported").Result.Trace;
        var shortList = ElmLiveLab.Run("no-page20").Result.Trace;
        Invalid(() => ElmLive.Review(normal with { Plan = null! }, true), "Cannot replay a missing plan");
        Invalid(() => ElmLive.Review(none with { Samples = [normal.Samples[0]] }, true),
            "Recording must respect the prior negative support mask");
        Invalid(() => ElmLive.Review(shortList with { Bitmaps = [normal.Bitmaps[0]] }, true),
            "Unannounced support page refused");
        var low = ElmLiveLab.Run("low-voltage").Result.Trace;
        var close = ElmLive.Review(low with { Adapter = low.Adapter with { Closed = false } }, true);
        check(close is { State: "close-failed", Recording: null, Supported.Length: 0, Unsupported.Length: 0 },
            "Failure to close before discovery cannot certify an unsupported PID");
        var extended = none with { Plan = none.Plan with { Extended = true, IntervalSeconds = 2 } };
        check(ElmLive.Review(extended, true) is { State: "no-supported-values", Unsupported.Length: > 0 }, "Extended PIDs require an announced support page");

        string Hex(string s) => Convert.ToHexString(Encoding.ASCII.GetBytes(s + "\r>"));
        var first = normal.Samples[0][0];
        var truncated = first with { Hex = Hex("7E8 02 41 " + first.Command[2..]) };
        check(ElmLive.Review(normal with { Samples = [[truncated]] }, true) is { State: "invalid", Recording: null },
            "A correct PID with no data byte is an invalid measurement");
        foreach (var (cmd, reply) in new[] {
            ("0904", "7E8 04 49 04 01 00"), ("090A", "7E8 04 49 0A 01 00"),
            ("0601", "7E8 10 0B 46 01 01 00 00 00\r7E8 21 00 00 00 00 00"),
            ("0601", "7E8 10 13 46 01 01 00 00 00\r7E8 21 00 00 00 00 02 01 00\r7E8 22 00 00 00 00 00 00") })
            check(ElmVehicleData.Decode(new(cmd, "received", Hex(reply), null)).State == "invalid",
                "Reject malformed metadata or mixed monitor records " + cmd);
        var planner = new ElmVehicleData.Planner([0x41, 0, 0, 0, 0, 1]);
        for (int page = 0x20; page <= 0xc0; page += 0x20)
        {
            string cmd = $"01{page:X2}";
            check(planner.Next() == cmd && planner.Feed(cmd, new("ok", "", [0x41, (byte)page, 0, 0, 0, 1])),
                "Sequentially announced bitmap " + cmd);
        }
        check(planner.Next() != "01E0", "Do not extend the planned support chain beyond C0");
        var data = ElmDataLab.Run("diesel").Result.Trace;
        Invalid(() => ElmVehicleData.ReviewSimulation(data with { Requests = data.Requests[..1] }),
            "One valid response without a deadline does not end a longer planned sequence");
        Invalid(() => ElmVehicleData.ReviewSimulation(data with { Requests = [] }), "No vehicle results after setup");
        check(StandardObdReview.DecodeReadiness("410100800000").Notes.Any(n => n.Contains("Reservierte")),
            "Reserved readiness bit remains opaque");

        var demo = Telemetry.MakeDemo(3);
        Invalid(() => MeasurementWorkbench.Review(demo, new(0, 2, 0, 2, ["rpm"], Markers: [new(1, new string('A', 101))])),
            "Reject a marker beyond the character budget");
        foreach (string key in new[] { "rpm", "coolant" })
        {
            var gap = demo with { Source = ExternalMeasurements.Source, Frames = demo.Frames.Select((f, index) =>
                f with { Values = f.Values.Select(v => index == 1 && v.Id == key
                    ? v with { Value = null, Quality = "external-missing", Raw = null }
                    : v with { Quality = "external-unverified", Raw = null }).ToArray() }).ToArray() };
            check(SignalCorrelation.Review(gap, ["rpm", "coolant"]).Pairs.Single() is
                { Levels.Pairs: 2, Rates.Pairs: 0 }, "A missing middle value excludes both adjacent rates " + key);
        }
        var markers = Enumerable.Range(0, 101).Select(i => new MeasurementMarker(1, i.ToString())).ToArray();
        Invalid(() => MeasurementWorkbench.Review(demo, new(0, 2, 0, 2, ["rpm"], Markers: markers)),
            "Reject a 101st marker");
        var original = demo.Frames[0].Values[0];
        foreach (var (source, value) in new[] {
            ("simulation", original with { Quality = "ok" }),
            ("simulation", original with { Value = null }),
            (ExternalMeasurements.Source, original with { Raw = "00", Quality = "external-unverified" }),
            (ExternalMeasurements.Source, original with { Quality = "external-missing", Raw = null }),
            (ExternalMeasurements.Source, original with { Quality = "external-unverified", Value = null, Raw = null }) })
            Invalid(() => Telemetry.Validate(demo with { Source = source, Frames = [demo.Frames[0] with {
                Values = [value, .. demo.Frames[0].Values.Skip(1)] }] }), "Inconsistent value and source quality " + value.Quality);

        var stamp = DateTimeOffset.UnixEpoch;
        var empty = new FaultReading(stamp, true, [new("confirmed", true, [])]);
        var read = new FaultReading(stamp.AddDays(1), true, [new("confirmed", true, ["P1234", "P0562"])]);
        var again = read with { CapturedUtc = stamp.AddDays(2) };
        var incomplete = again with { Sets = [new("pending", true, [])] };
        check(FaultHistory.Analyze([empty, read, again]).Codes.All(c => c.Trend == FaultTrend.Persisting) &&
            FaultHistory.Analyze([read, incomplete]).Codes.All(c => c.Trend == FaultTrend.Unknown),
            "A pending-only follow-up cannot undo a confirmed code");
        check(VehicleTimeline.Build([], [empty, read with { Simulated = false }], [], [])
            .All(e => !e.Detail.Contains("neu:")), "No fault delta across a change of origin");
        Invalid(() => new FaultHistoryStore(Path.Combine(root, "bad-fault-history")).Add(empty with { Simulated = false, Sets = null! }),
            "Do not persist a missing fault-set container");
    }
}
