using OBDetektiv.Core;

internal static class OfflineSeriesChecks
{
    internal static void Verify(Action<bool, string> check)
    {
        void Invalid(Action read, string message)
        {
            try { read(); }
            catch (InvalidDataException) { check(true, message); return; }
            check(false, "Unexpected acceptance: " + message);
        }

        var demo = Telemetry.MakeDemo(4, true);
        string[] pair = ["coolant", "rpm"];
        foreach (var metrics in new string[][] { null!, [], ["rpm", "rpm"], ["rpm", "future"], Enumerable.Repeat("rpm", 9).ToArray() })
        {
            Invalid(() => TimeSeriesDiagnostics.Review(demo, metrics), "Invalid track selection");
            Invalid(() => SignalCorrelation.Review(demo, metrics), "Invalid correlation selection");
        }
        foreach (double seconds in new[] { double.NaN, double.PositiveInfinity, 0, 3601 })
        {
            Invalid(() => TimeSeriesDiagnostics.Review(demo, pair, seconds), "Invalid time-series gap");
            Invalid(() => SignalCorrelation.Review(demo, pair, seconds), "Invalid correlation gap");
        }
        foreach (double seconds in new[] { double.NaN, 0, 86401 })
            Invalid(() => TimeSeriesDiagnostics.Review(demo, pair, 3600, seconds), "Invalid constant-value duration");

        var start = demo.Frames[0].CapturedAt;
        var split = demo with { Frames = demo.Frames.Select((f,i) => f with {
            CapturedAt = start.AddSeconds(i < 2 ? 0 : 3600 + i) }).ToArray() };
        var comparison = SignalCorrelation.Review(split, pair, 3600).Pairs.Single();
        check(comparison.Rates.Pairs == 1 && comparison.Rates.Pearson == null && comparison.SkippedRateIntervals == 2,
            "No slope across repeated timestamps or a long gap");
        foreach (var pid in ObdMode01.Live(true))
        {
            var response = new byte[pid.Bytes + 2];
            response[0] = 0x41;
            response[1] = pid.Id;
            var actual = ObdMode01.Decode(pid, response);
            check(actual is { Quality: "ok", Value: not null } && actual.Id == pid.Key, "Decode bounded PID " + pid.Key);
            response[1] ^= 1;
            check(ObdMode01.Decode(pid, response) is { Quality: "invalid-response", Value: null }, "Do not use a neighboring PID");
            response[0] = 0x42;
            response[1] = pid.Id;
            check(ObdMode01.Decode(pid, response).Value == null, "Another service cannot supply live values");
        }
        foreach (var json in new[] { "null", "[]", "{}", "{\"frames\":{}}" })
            Invalid(() => Telemetry.Parse(json), "Missing frame array");

        var input = DiagnosticDossier.NewTelemetry("coolant", demo, "warm-engine");
        var temp = demo with { Frames = demo.Frames.Select((f,i) => f with {
            Values = f.Values.Select(v => v.Id == "coolant" ? v with { Value = 90 - i } : v).ToArray() }).ToArray() };
        check(AdaptiveDiagnosis.TelemetryReview("coolant", temp, "warm-engine").Suggestions.Any(x =>
            x.Id == "warm-drop" && x.Kind == AdviceKind.Verify), "Cooling prompts verification, not a component verdict");
        var fault = FaultCases.Demo();
        foreach (var (time, relation) in new[] {
            (start.AddTicks(-1), "fault-before-recording"), (start, "fault-within-recording-range"),
            (demo.Frames[^1].CapturedAt, "fault-within-recording-range"),
            (demo.Frames[^1].CapturedAt.AddTicks(1), "fault-after-recording") })
        {
            var report = DiagnosticSession.Review(input with {
                Faults = fault with { Previous = null, Current = fault.Current with { CapturedAt = time } } });
            check(report.Quality.TemporalRelation == relation && report.Quality.FaultTime == time &&
                DiagnosticSession.Summary(report).Contains(relation), "Timing at recording boundary " + relation);
        }
        Invalid(() => GuidedSignalPlan.Review(input), "No digital guidance for temperature");
        Invalid(() => CruiseRecheckPlan.Review(input, input), "No cruise recheck for temperature");
        var cruise = DiagnosticDossier.Demo();
        Invalid(() => RepeatEvidence.Review(input, cruise), "First case has no signals");
        Invalid(() => RepeatEvidence.Review(cruise, input), "Second case has no signals");
        Invalid(() => RepeatEvidence.Review(cruise, cruise with { Context = "automatic" }), "Different transmission contexts");
        Invalid(() => RepeatEvidence.Review(cruise, DiagnosticDossier.NewCruise(SignalMatrix.Template, "unknown")),
            "No comparison of manual and demo observations");
        foreach (var json in new[] { null!, new string('x', DeclarativeWorkflow.MaxBytes + 1) })
            Invalid(() => DeclarativeWorkflow.Parse(json), "Bound workflow before parsing");
        foreach (var list in new ReferenceScanCapture[][] { null!, [], new ReferenceScanCapture[33] })
            Invalid(() => ModuleHistory.Review(list), "Reject module timeline outside 2–32 captures");

        var cycle = GraCycleLab.Example("set", "A");
        foreach (var invalid in new[] { null!, cycle with { Schema = "other" }, cycle with { Context = null! },
            cycle with { Catalog = null! }, cycle with { Capture = null! } })
            Invalid(() => GraCycles.Review(invalid), "Incomplete GRA cycle");
        var manual = DigitalSignals.BeginManualEntry("set");
        foreach (var timestamp in new DateTimeOffset?[] { null, DateTimeOffset.MinValue, start.ToOffset(TimeSpan.FromHours(2)) })
            Invalid(() => DigitalSignals.Validate(manual with { Samples = [new(0, false, false, "before", timestamp)] }),
                "Invalid manual sample provenance");
        foreach (var sample in new DigitalSample[] { new(0, null, null, EnteredAt: start),
            new(0, null, null, ColumnReportedUnsupported: true), new(0, null, null, EngineReportedUnsupported: true) })
            Invalid(() => DigitalSignals.Validate(DigitalSignals.Empty("set") with { Samples = [sample] }),
                "Legacy samples cannot silently add entry metadata");
    }
}
