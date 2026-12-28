using OBDetektiv.Core;

internal static class OfflineSignalEdges
{
    internal static void Verify(Action<bool, string> check)
    {
        void Invalid(Action test, string reason)
        {
            try { test(); }
            catch (InvalidDataException) { check(true, reason); return; }
            check(false, "Unexpected acceptance: " + reason);
        }

        // ISO-TP length includes the positive service and DID. Neither transport may silently truncate text.
        string[] LongIdentity(string id)
        {
            var segments = new List<string> { id + " 10 54 62 F1 87 41 41 41" };
            int seq = 1;
            foreach (var chunk in Enumerable.Repeat("41", 78).Chunk(7))
                segments.Add($"{id} {0x20 + seq++:X2} " + string.Join(" ", chunk));
            return segments.ToArray();
        }
        var adapter = Gd101IdentityLab.Sample("03");
        adapter.Exchanges[12] = adapter.Exchanges[12] with { Reply = string.Join("\r", LongIdentity(adapter.ResponseId!)) + "\r>" };
        check(Gd101Identity.Review(adapter).State == "invalid-identity", "Reject 81-byte segmented adapter identity");
        var can = GraDirectLab.Sample("03");
        can.Exchanges[0] = can.Exchanges[0] with { Replies = [new(35, LongIdentity(can.ResponseId))] };
        check(GraDirectRead.Replay(can).Outcome == "invalid-identity", "Reject 81-byte segmented offline CAN identity");

        var (capture, catalog) = GraLab.Example("expected");
        var bit = catalog.Signals[0];
        Invalid(() => GraRecording.Review(capture with { Modules = [capture.Modules[0] with { Responder = null! }] }, catalog),
            "No GRA observation without a responder");
        Invalid(() => GraRecording.Review(capture, catalog with { Signals = [bit with { Bit = null }] }),
            "A valid scalar definition cannot substitute for a pedal bit");
        Invalid(() => MeasurementDefinitions.Decode(catalog, "absent", bit.Ecu, "AB00"), "Definition id must resolve exactly");
        Invalid(() => MeasurementDefinitions.Parse("""{"schema":"autodiag.definitions.v1","signals":[42]}"""),
            "Scalar is not a definition object");
        var little = catalog with { Signals = catalog.Signals.Select(d => d with { ByteOrder = "little" }).ToArray() };
        var baseline = GraRecording.Review(capture, catalog);
        check(GraRecording.Review(capture, little).Tracks.Select(t => t.State).SequenceEqual(baseline.Tracks.Select(t => t.State)),
            "Changing byte order on one-byte fields preserves all pedal and switch bits");
        var set = capture.Sequences.Single(s => s.Module == "01" && s.Bindings[0].Step == "set");
        var stuck = set with { Phases = [set.Phases[0], set.Phases[1], set.Phases[2] with { Reply = set.Phases[1].Reply }] };
        var result = GraRecording.Review(capture with { Sequences = capture.Sequences.Select(s => s == set ? stuck : s).ToArray() }, catalog);
        check(result.NextCheck.Contains("Verlauf für set auffällig"), "Active after release is unexpected at the engine");
        var a = GraCycleLab.Example("set", "A");
        var b = GraCycleLab.Example("set", "B");
        // Both paths fail for an earlier step. Only the later SET contrast isolates a single channel.
        var multiple = b with { Capture = b.Capture with { Sequences = b.Capture.Sequences.Select(s =>
            s.Bindings[0].Step == "on" ? s with { Phases = [s.Phases[0],
                s.Phases[1] with { Reply = s.Phases[0].Reply }, s.Phases[2]] } : s).ToArray() } };
        var comparison = GraCycles.Compare(a, multiple);
        check(comparison.Plan.Contrasts.Length == 3 && comparison.NextCheck.Contains("Motorwert unterschiedlich"),
            "A shared discrepancy cannot mask a later isolated engine-side contrast");
        var shifted = b with { Catalog = b.Catalog with {
            Signals = b.Catalog.Signals.Select(d => d with { ByteOrder = "little" }).ToArray() } };
        var series = GraCycleSeries.Build([a, shifted]);
        check(series.Signals.Any(s => s.Blocked == 1) && series.Summary.Contains("Definition") &&
            OfflineTestSheet.Cruise(GraCycles.Compare(a, shifted)).Contains("gesperrt"),
            "Changed definitions are disclosed even when decoded bytes agree");
        var profile = Guid.NewGuid().ToString("N");
        GraCycle External(GraCycle original) => original with {
            Context = original.Context with { VehicleProfileId = profile },
            Capture = original.Capture with { Source = "offline-unverified" } };
        var external = GraCycles.Compare(External(a), External(b));
        check(external.Blocked > 0 && OfflineTestSheet.Cruise(external).Contains("OFFLINE"),
            "A manual capture cannot reuse a simulated fingerprint");
        var repeat = b with { Capture = b.Capture with { CapturedUtc = "2026-01-03T08:30:00Z" } };
        check(System.Net.WebUtility.HtmlDecode(OfflineTestSheet.Cruise(GraCycles.Compare(b, repeat with {
            Context = repeat.Context with { CycleId = "Demo-C" } }))).Contains("gleich auffällig"),
            "Two unchanged abnormal phases remain abnormal");

        var blank = DiagnosticDossier.NewCruise(SignalMatrix.Template, "manual") with { VehicleProfileId = profile };
        var stamp = DateTimeOffset.UnixEpoch;
        var entry = DigitalSignals.BeginManualEntry("on") with { Samples = [
            new(0, false, false, "before", stamp),
            new(50, true, null, "during", stamp.AddSeconds(1), EngineReportedUnsupported: true),
            new(90, null, null, "after", stamp.AddSeconds(2))] };
        var annotated = DiagnosticDossier.MergeDigital(blank, entry);
        var report = DiagnosticDossier.Review(annotated);
        var noAdvice = report with { Recommended = null, DigitalEvidence = [report.DigitalEvidence.Single() with { PhaseFinding = null }] };
        var summary = DiagnosticDossier.Summary(noAdvice);
        check(summary.Contains("Empfehlung: –") && summary.Contains("Digital: on"), "No invented action or lost samples without an assessment");
        var diff = DossierComparison.Compare(annotated, annotated) with { BeforeRecommendation = null, AfterRecommendation = null };
        check(DossierComparison.Summary(diff).Contains("Empfehlung: – → –"), "A comparison supports two absent recommendations");
        var hypotheses = HypothesisWorkbench.Review(annotated);
        var mixed = hypotheses.Hypotheses.First() with { Status = "mixed", Evidence = [
            new("a", "unexpected", "Synthetic", "supports"), new("b", "expected", "Synthetic", "against")] };
        var conflicting = HypothesisWorkbench.Summary(hypotheses with { Hypotheses = [mixed] });
        check(conflicting.Contains("Widersprüchliche Hinweise") && conflicting.Contains("Gegenbefund"),
            "A mixed assessment must disclose counterevidence");
        var plan = GuidedSignalPlan.Review(annotated);
        check(plan.Next == "on" && plan.Steps.First() is { State: "partial", ReportedUnsupported: 1 } &&
            GuidedSignalPlan.Summary(plan).Contains("nicht unterstützt gemeldet"), "Partial first action preserves unsupported channel");
        var expected = SignalMatrix.Analyze(blank.Signals!).Evidence.Select(e => e with {
            Before = e.Step == "off", During = e.Step != "off", After = e.Step == "on" }).ToArray();
        var completed = DossierSignalEdits.Preview(annotated, SignalMatrix.Serialize(expected)).Updated;
        check(completed.DigitalCaptures == null && MeasurementAcquisitionPlan.Review(completed).Next?.Id == "gra-inhibit",
            "A complete replacement removes the superseded capture and leaves the separate enablement question open");
        var updated = completed with { Symptom = "Synthetic follow-up" };
        var recheck = CruiseRecheckPlan.Review(completed, updated, "Same", "Same");
        check(recheck.Next == recheck.InhibitCheck && CruiseRecheckPlan.Summary(recheck).Contains("Schaltgetriebe"),
            "Matched manual phases do not imply cruise enablement");
        var different = expected.Select(e => e.Step == "on" ? e with { After = false } : e).ToArray();
        var history = SignalObservationArchive.Attach(completed, completed with { Signals = SignalMatrix.Serialize(different) }, "Prior");
        check(DiagnosticDossier.Review(history).SignalArchive!.Signals.Any(s => s.Classification == "different-observations"),
            "Unexpected and expected phases give differing observations");
        Invalid(() => DiagnosticDossier.Review(DiagnosticDossier.NewTelemetry("coolant", Telemetry.MakeDemo(2), "unknown")
            with { SignalArchive = history.SignalArchive }), "No switch history in a coolant recording");
    }
}
