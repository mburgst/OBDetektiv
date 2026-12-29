using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineDataBoundaryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        Mode01(check);
        Protocol(check);
        TraceEvidence(check);
        CatalogChanges(check);
        IncompleteObservations(check);
    }

    private static void TraceEvidence(Action<bool,string> check)
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var received = new ElmExchange("ATRV", "received", "", now);
        var untimed = received with { ReceivedUtc = null };
        check(received.HasValidTime(false, null) && received.HasValidTime(false, now) &&
            received.HasValidTime(false, now.AddTicks(-1)), "First, equal and increasing UTC reception times");
        check(!received.HasValidTime(false, now.AddTicks(1)) &&
            !(received with { ReceivedUtc = now.ToOffset(TimeSpan.FromHours(1)) }).HasValidTime(false, null),
            "No backward timestamps or non-UTC offsets");
        check(!untimed.HasValidTime(false, null) && untimed.HasValidTime(true, null) &&
            !received.HasValidTime(true, null), "Only an actual response needs a timestamp");
        check((untimed with { Outcome = "timeout" }).HasValidTime(false, now) &&
            !(received with { Outcome = "timeout" }).HasValidTime(false, now), "Timeout is not a reception");

        var trace = ElmBatteryLab.Run("good").Result.Trace;
        var empty = trace.Samples[0] with { Exchange = null! };
        Reject<InvalidDataException>(() => ElmBatteryTest.ReviewSimulation(trace with { Samples = [empty] }),
            "Missing exchange in a battery sample is invalid data", check);

        var missing = new Measurement("rpm", "RPM", "1/min", null, "timeout");
        var extension = new Measurement("unknown-channel", "Fixture", "", null, "unsupported");
        var quality = LiveAnalysis.DataQuality([new(now, [missing, extension]), new(now.AddSeconds(1),
            [missing with { Value = 800, Quality = "ok" }])]);
        check(quality.Level == FindingLevel.Notice && quality.Observation.Contains("unknown-channel") &&
            quality.Observation.Contains("1 Lücken"), "Unsupported extension and one timeout are counted separately");

        var input = new VisitReportInput(now, "Demo", "", null, false, null, null);
        var picture = OverallPicture.Build(input) with { Simulated = true, Headline = "Beispiel" };
        var summary = VisitSummary.Text(input, picture);
        check(summary.Contains("SIMULATION") && summary.IndexOf("SIMULATION", StringComparison.Ordinal) <
            summary.IndexOf("Beispiel", StringComparison.Ordinal), "Simulation label survives a custom summary title");
    }

    private static void Mode01(Action<bool, string> check)
    {
        var known = ObdMode01.Live(true).ToDictionary(p => p.Id);
        int unsupported = 0;
        for (int id = 0; id <= byte.MaxValue; id++)
        {
            if (known.TryGetValue((byte)id, out var pid))
            {
                foreach (int width in new[] { 0, 1, 2, 3 }.Where(w => w != pid.Bytes))
                {
                    byte[] reply = [0x41, pid.Id, .. new byte[width]];
                    check(ObdMode01.Decode(pid with { Bytes = width }, reply) is
                        { Quality: "invalid-response", Value: null } bad && bad.Raw == Convert.ToHexString(reply),
                        $"A mismatched definition cannot supply a {width}-byte {pid.Key} reading");
                }
                continue;
            }

            var unknown = new ObdMode01.Pid((byte)id, "unknown", "unknown", "", 1);
            try
            {
                ObdMode01.Decode(unknown, [0x41, (byte)id, 0x7F]);
                throw new Exception($"Unlisted PID {id:X2} produced a measurement");
            }
            catch (NotSupportedException) { unsupported++; }
        }
        check(unsupported == 256 - known.Count, "All unlisted PID numbers refuse synthetic response bytes");
    }

    private static void Protocol(Action<bool, string> check)
    {
        // Exercise the shape check independently of the allowed command list.
        foreach (byte service in new byte[] { 0, 3, 5, 7, 8, 10, 0xFF })
            check(!ElmVehicleData.ValidPayload(service, 0, new byte[6]), $"No data decoder for service {service:X2}");
        foreach (byte id in new byte[] { 1, 2, 3, 5, 7, 8, 9, 11, 0xFF })
            check(!ElmVehicleData.ValidPayload(9, id, new byte[6]) && !ElmVehicleData.Allowed($"09{id:X2}"),
                $"No unlisted Mode 09 identifier {id:X2}");
        check(ObdCatalog.Find(0xFF) == null && !ElmVehicleData.ValidPayload(1, 0xFF, new byte[3]) &&
            !ElmVehicleData.ValidPayload(2, 0xFF, new byte[4]), "Unknown live and freeze-frame PIDs have no implied width");

        var trace = ElmFaultLab.Run("no-route").Result.Trace;
        var last = trace.Exchanges[^1];
        var negative = last with { Hex = Convert.ToHexString("7E8 03 7F 01 22\r>"u8) };
        var rejected = ElmFaults.Review(trace with { Exchanges = [.. trace.Exchanges[..^1], negative] }, true);
        check(rejected is { State: "rejected", Stage: "0100", Report: null },
            "A negative route response is not a successful empty fault read");
        check(ElmFaults.Kind(ElmFaultStep.Stored) == "confirmed", "Stored and pending faults stay distinct");
        foreach (var step in new[] { ElmFaultStep.Defaults, ElmFaultStep.Supply, (ElmFaultStep)255 })
        {
            Reject<ArgumentOutOfRangeException>(() => ElmFaults.Service(step), "No diagnostic service for " + step, check);
            Reject<ArgumentOutOfRangeException>(() => ElmFaults.Kind(step), "No stored-fault label for " + step, check);
        }

        int calls = 0;
        Reject<InvalidOperationException>(() => StandardObd.ReadSession((_,_,_,_) => { calls++; return null; },
            true, UdsReadOperation.PartNumber, false), "Conflicting session modes stop before the exchange", check);
        check(calls == 0, "Inconsistent mode cannot reach the scripted transport");

        byte[] bytes = [1,2,3,4,5,6,7,8];
        var message = Tp20CanSession.Message(0x200, bytes);
        bytes[0] = 0;
        check(message.DataSize == 12 && message.Data.AsSpan(0,12).SequenceEqual(new byte[] {0,0,2,0,1,2,3,4,5,6,7,8}),
            "Simulated CAN message preserves the identifier and copies all eight bytes");
        Reject<InvalidDataException>(() => Tp20CanSession.Message(0x200, new byte[9]), "Refuse a ninth CAN byte", check);
    }

    private static void CatalogChanges(Action<bool, string> check)
    {
        // Synthetic reports from different catalogue revisions. Missing keys
        // must not acquire an observation or be counted as a change.
        var input = DiagnosticDossier.NewCruise(SignalMatrix.Template, "automatic");
        var review = DiagnosticDossier.Review(input);
        var before = review with { Primary = review.Primary with
            { Evidence = [new("old", EvidenceState.Expected, "a"), new("shared", EvidenceState.Expected, "b")] } };
        var after = review with { Primary = review.Primary with
            { Evidence = [new("new", EvidenceState.Unchanged, "c"), new("shared", EvidenceState.Expected, "b")] } };
        var repeat = RepeatEvidence.FromCases(before, after, input.Context, input.Context);
        check(repeat is { SameKnown: 1, ChangedKnown: 0, MissingOrUnavailable: 2 } &&
            repeat.Signals.Single(s => s.Id == "old") is { LaterState: "Missing", LaterDetail: "–" } &&
            repeat.Signals.Single(s => s.Id == "new") is { EarlierState: "Missing", EarlierDetail: "–" },
            "One-sided evidence stays missing in both comparison directions");
        var archive = SignalObservationArchive.Attach(input, input, "earlier");
        var row = SignalObservationArchive.FromCase(archive, after.Primary)!.Signals.Single(s => s.Id == "new");
        check(row is { Known: 1, Missing: 1, Classification: "insufficient-evidence" } &&
            row.Observations[0] is { State: "Missing", Detail: "–" }, "New signal is unknown in an earlier archive");
        var origin = HypothesisWorkbench.FromValidated(after, input.Context).Hypotheses.Single(h => h.Id == "origin-on");
        check(origin.Status == "open" && origin.Evidence.Single() is { State: "Missing", Relation: "unknown" },
            "Missing signal keys neither support nor refute a location");
        var support = new HypothesisEvidence("a", "observed", "synthetic", "supports");
        var against = new HypothesisEvidence("b", "observed", "synthetic", "against");
        var mix = HypothesisWorkbench.Assess("mixed-case", "fixture", [support,against], "verify");
        var positive = HypothesisWorkbench.Assess("other", "fixture", [support], "verify");
        check(mix.Status == "mixed" && mix.Evidence.Count == 2 &&
            HypothesisWorkbench.Prioritize([origin,positive,mix]).SequenceEqual([mix,positive,origin]),
            "Conflicting evidence stays visible and takes priority over a single indication");
    }

    private static void IncompleteObservations(Action<bool, string> check)
    {
        var data = VirtualTelemetryLab.Dossier("warmup");
        var recording = data.Telemetry!;
        var first = recording.Frames[0];
        var broken = first with { Values = first.Values.Where(v => v.Id != "coolant").ToArray() };
        var sparse = data with { Telemetry = recording with { Frames = [broken] } };
        var report = DiagnosticDossier.Review(data);
        Reject<InvalidDataException>(() => MeasurementAcquisitionPlan.FromCase(sparse, report),
            "A missing column after review invalidates the acquisition plan", check);
        check(ObservationCoverage.TimedPressureOffset(first with { Values = [] }) == null,
            "An absent pressure channel cannot supply a timed offset");
        var trip = new TripSummaryResult(10, 15, 11, 4, 55, 80, 0.5, 0.5, 0, 1, null, 80, null, 0);
        string text = TripSummary.Finding(trip).Observation;
        check(!text.Contains("l/100 km") && !text.Contains("Kühlmittel"),
            "Partial totals cannot manufacture a fuel rate or a warm range");
    }

    private static void Reject<T>(Action action, string message, Action<bool,string> check) where T : Exception
    {
        try { action(); }
        catch (T) { check(true, message); return; }
        throw new Exception(message);
    }
}
