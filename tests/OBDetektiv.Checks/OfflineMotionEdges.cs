using OBDetektiv.Core;

internal static class OfflineMotionEdges
{
    internal static void Verify(Action<bool, string> check)
    {
        var time = DateTimeOffset.UnixEpoch;
        // Total duration alone cannot establish a slope in the last five minutes.
        var cold = Telemetry.MakeDemo(3, true);
        LiveFinding Warmup(params int[] times)
        {
            var spaced = cold with { Frames = times.Select((seconds, i) => cold.Frames[i] with {
                CapturedAt = time.AddSeconds(seconds) }).ToArray() };
            return ThermostatAnalysis.Analyze(spaced).Findings.Single(f => f.Area == "Warmlaufkurve");
        }
        foreach (var missing in new[] { Warmup(0, 900), Warmup(0, 599, 900), Warmup(0, 900, 900) })
            check(missing.Level == FindingLevel.NotAssessable && !missing.Observation.Contains("°C/min"),
                "No plateau or numeric rate without two distinct times in the trailing window");
        check(Warmup(0, 600, 900).Observation.Contains("°C/min"), "A point exactly five minutes before the end is usable");
        var sample = Telemetry.MakeDemo(4);
        TelemetryRecording Pair(double speed, double rpm, double load)
        {
            TelemetryFrame At(int i) => sample.Frames[i] with {
                CapturedAt = time.AddSeconds(i),
                Values = sample.Frames[i].Values.Select(v => v with { Value = v.Id switch {
                    "speed" => speed, "coolant" => 85, "rpm" => i < 2 ? 850 : rpm,
                    "load" => i < 2 ? 20 : load, _ => v.Value } }).ToArray() };
            return sample with { Frames = Enumerable.Range(0, 4).Select(At).ToArray() };
        }
        foreach (var recording in new[] { Pair(0, 2000, 20), Pair(40, 850, 75) })
            check(ManeuverDetector.Find(recording, out int unknown).Count == 0 && unknown == 0,
                "A change of standing state or load interrupts an otherwise steady interval");
        var section = new ManeuverSection(DrivingMotion.Idle, OperatingState.LowLoad, EngineTemperatureState.Warm,
            0, 10, time, time.AddSeconds(10), 0, 0, 850, 20, 85);
        check(ManeuverComparison.Comparable(section, section with { End = time.AddSeconds(20) }) &&
            !ManeuverComparison.Comparable(section, section with { End = time.AddSeconds(20).AddTicks(1) }),
            "The twofold duration limit is inclusive at the tick boundary");
        check(!ManeuverComparison.Comparable(section, section with { EndSpeed = 11 }),
            "The end speed alone can exceed the comparison tolerance");
        var value = new ManeuverValue(12, 4, 4, 0, []) { Median = 12 };
        var metric = new ManeuverMetric("voltage", "Voltage", "V", value, value);
        check((metric with { Before = value with { Mean = -double.MaxValue },
            After = value with { Mean = double.MaxValue } }).Difference == null, "Overflow cannot become a finite delta");
        foreach (var incomplete in new[] { metric with { Before = value with { Median = null } },
            metric with { After = value with { Median = null } } })
            check(ManeuverDiagnostics.Evaluate(incomplete, section).Level == FindingLevel.NotAssessable,
                "Finite means without comparable medians cannot support an assessment");
        var emptyPlan = new ManeuverCheckPlan([], []);
        check(emptyPlan.CaptureFor("unknown") == null && emptyPlan.CurrentStep == null,
            "No capture is implied by an empty plan");
        var service = new ServiceDue(new("Test", 15000, null, null, null), ServiceState.Unknown, "Unknown", null, null);
        var report = new VisitReportInput(time, "", "", null, false, null, null, Service: [service]);
        check(VisitReport.Render(report) == VisitReport.Render(report with { Service = null }),
            "An unassessable maintenance entry does not add a due-service table");
    }
}
