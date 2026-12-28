using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineContractChecks
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        void Reject<T>(Action attempt, string label) where T : Exception
        {
            try { attempt(); }
            catch (T) { check(true, label); return; }
            check(false, "Unexpected acceptance: " + label);
        }
        void Invalid(Action attempt, string label) => Reject<InvalidDataException>(attempt, label);

        // Allocate only a temporary file. The length guard must run before decoding its NUL bytes.
        var file = Path.Combine(root, "over-limit.json");
        foreach (var (limit, read) in new (int, Func<string, object>)[] {
            (4096, PlotPresets.Load), (WorkerJournalReview.MaxBytes, WorkerJournalReview.Load), (128 * 1024, RouteTimelineReview.Load), (OfflineDiagnosticPackages.MaxBytes, OfflineDiagnosticPackages.Load),
            (FaultCases.MaxInputBytes, FaultCases.Load), (ModuleInventory.MaxBytes, ModuleInventory.Load),
            (MeasurementDefinitions.MaxBytes, MeasurementDefinitions.Load), (BatteryHistory.MaxBytes, BatteryHistory.Load),
            (DigitalSignals.MaxBytes, DigitalSignals.Load), (16 * 1024 * 1024, MeasurementWorkspaces.Load),
            (16 * 1024 * 1024, ReportJson.Load) })
        {
            using (var stream = File.Create(file)) stream.SetLength(limit + 1);
            try { read(file); check(false, "Oversize import " + read.Method.Name); }
            catch (InvalidDataException e) { check(e.Message.Contains("zu groß"), "Reject import by length before parsing"); }
        }
        File.WriteAllText(file, "null");
        Invalid(() => RouteTimelineReview.Load(file), "Empty route evidence");
        Invalid(() => PlotPresets.Load(file), "Empty plot preset");
        Invalid(() => ReportJson.Load(file), "Empty diagnostic report");
        Invalid(() => FaultCases.Parse("[]"), "Array as fault case");
        Invalid(() => MeasurementWorkspaces.Review(null!), "Missing measurement workspace");
        Reject<ArgumentException>(() => WorkshopHtml.Save(file, "test", "simulation", "test"), "HTML suffix");
        check(File.ReadAllText(file) == "null", "Bad suffix preserves existing file");

        var session = new CruiseSession(Scenario.Healthy);
        Reject<ArgumentException>(() => session.Capture("unknown"), "Unknown cruise step");
        Reject<ArgumentException>(() => Workshop.Get("unknown"), "Unknown workshop topic");
        Reject<NotSupportedException>(() => CruiseAnalysis.Evaluate(session.Report() with { Source = "manual-unverified" }),
            "Manual observations cannot become a demo assessment");
        foreach (var (scenario, topic) in new[] { (Scenario.Healthy, "Freigabebedingungen"),
            (Scenario.ResumeFault, "Schalter / Signalpfad"), (Scenario.BrakeStuck, "Bremssignal"), (Scenario.NoData, "Datenlücke") })
        {
            var run = new CruiseSession(scenario);
            foreach (var step in CruiseSession.Steps) run.Capture(step.Id);
            check(CruiseAnalysis.Evaluate(run.Report()).Hypotheses.Any(h => h.Category == topic), "Cruise evidence " + scenario);
        }
        var signals = SignalMatrix.Analyze(SignalMatrix.Template.Replace("on;16;;;", "on;16;?;1;0"));
        check(signals.Evidence.Single(x => x is { Step: "on", Channel: "16" }).Before == null, "Unknown phase remains missing");

        check(NavigationCatalog.Search(null).SequenceEqual(NavigationCatalog.Pages), "Empty search retains page order");
        check(DtcCatalog.Lookup(null!).Code == "" && !DtcCatalog.LooksLikeCode(null!) && DtcCatalog.Search(null!).Count == 0 &&
            DtcGuide.For(null!).Checks.Count == 0 && DtcUrgency.For(null!).Level == UrgencyLevel.Unknown &&
            DtcUrgency.Worst([]) == UrgencyLevel.Unknown, "Absent input supplies neither diagnosis nor urgency");
        foreach (var (code, family) in new[] { ("C3FFF", "Fahrwerk"), ("B2FFF", "Karosserie"),
            ("U3FFF", "Datenbus"), ("P2FFF", "Allgemeiner Antrieb"), ("X0FFF", "unbekannt") })
            check(DtcCatalog.Describe(code).Title.Contains(family), "DTC family fallback " + code);
        foreach (var reply in new[] { "", new string('0', 4097), "41010000", "420100000000", "410200000000" })
            Invalid(() => StandardObdReview.DecodeReadiness(reply), "Wrong readiness length, service or PID");
        foreach (var reply in new[] { "", "5902", "5802FF", "5901FF", "5902FF00", new string('0',16001) })
            Invalid(() => UdsEvidence.Dtcs(reply), "Malformed UDS DTC payload");
        foreach (var reply in new[] { "62F187", "63F18701" })
            Invalid(() => UdsEvidence.Identity(reply), "Missing identity or wrong service");
        foreach (var reply in new[] { "43", "4700", new string('0',2049) })
            Invalid(() => ObdFaults.ParseHex(reply), "Incomplete or excessive Mode 03 response");

        var data = ElmDataLab.Run("diesel").Result.Data!;
        ReadinessGuideResult Guide(string hex) => ReadinessGuide.Build(data with {
            Readiness = StandardObdReview.DecodeReadiness(hex),
            Values = [new("31", "clear-distance", "km", 250, "km", "synthetic", null, null)] });
        var boost = Guide("410180080808");
        check(boost is { Level: FindingLevel.Abnormal, Open.Count: 1 } && boost.Headline.Contains("250 km.") &&
            boost.DrivePlan.Any(x => x.Contains("beschleunigen")) && !boost.DrivePlan.Any(x => x.Contains("ausrollen")),
            "MIL and isolated boost monitor with unknown warmup count");
        var air = Guide("410100000808");
        check(air is { Level: FindingLevel.Notice, Open.Count: 1 } && air.DrivePlan[0].Contains("Leerlauf"),
            "Same bit denotes secondary air for spark ignition");

        Invalid(() => BatteryHistory.PathFor("invalid"), "Bad battery profile");
        var start = BatteryHistory.Example()[0] with { Rest = 12.1, CrankMin = null, Charge = null };
        var next = start with { CapturedUtc = start.CapturedUtc.AddDays(1) };
        var last = next with { CapturedUtc = next.CapturedUtc.AddDays(1), Rest = 12.2 };
        check(BatteryHistory.Analyze([last, start, next]) is [{}, { Level: FindingLevel.Normal }],
            "Rest recovered at threshold, no invented cranking or charging trend");
        var steady = BatteryHistory.Analyze([start with { CrankMin = 10.8, Charge = 13.1 },
            next with { CrankMin = 10.2, Charge = 13.1 }]);
        check(steady is [{}, { Level: FindingLevel.Normal }, { Level: FindingLevel.Notice }, { Level: FindingLevel.Notice }],
            "Crank voltage at limit, repeated low rest and charging voltages");

        Reject<ArgumentOutOfRangeException>(() => new SamplingSchedule(1), "Unsupported sample interval");
        var clock = new SamplingSchedule(250);
        var metric = new RecorderMetric("rpm", 250, 0);
        var planner = new RecorderPlanner([metric], 1);
        foreach (long time in new long[] { -1, 86_400_001 })
        {
            Reject<ArgumentOutOfRangeException>(() => clock.TrySample(time), "Sample time outside day");
            Invalid(() => planner.Tick(time), "Recorder time outside day");
        }
        check(clock.TrySample(86_400_000) && planner.Tick(86_400_000).Selected.SequenceEqual(["rpm"]), "Day boundary remains usable");
        foreach (var list in new RecorderMetric[][] { null!, [], [null!], Enumerable.Repeat(metric, 9).ToArray(),
            [metric with { Priority = -1 }], [metric with { Priority = 101 }], [metric with { IntervalMs = 10 }],
            [metric with { Metric = "unknown" }], [metric, metric] })
            Invalid(() => new RecorderPlanner(list, 1), "Invalid virtual recorder metrics");
        foreach (var budget in new[] { 0, 2 }) Invalid(() => new RecorderPlanner([metric], budget), "Recorder budget");

        var streamData = VirtualTelemetryLab.Create("warmup");
        var frame = streamData.Frames[0];
        var rpm = frame.Values.Single(m => m.Id == "rpm");
        Invalid(() => TelemetryComparison.Describe([frame], "absent"), "Unknown comparison metric");
        Invalid(() => TelemetryComparison.Describe([frame with { Values = [rpm, rpm] }], "rpm"), "Ambiguous RPM");
        Reject<ArgumentOutOfRangeException>(() => TelemetryComparison.Window([frame], -1), "Negative window");
        check(TelemetryComparison.Describe([frame with { Values = [] }], "rpm") is { Available: 0, Last: null },
            "Missing metric has no latest value");
        foreach (var (topic, context) in new[] { ("other", "unknown"), ("coolant", "engine-running"), ("battery", "cold-start") })
            Invalid(() => AdaptiveDiagnosis.TelemetryReview(topic, streamData, context), "Inconsistent telemetry context");
    }
}
