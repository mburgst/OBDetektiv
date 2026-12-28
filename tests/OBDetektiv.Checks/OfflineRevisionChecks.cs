using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineRevisionChecks
{
    internal static void Verify(Action<bool, string> check)
    {
        void Invalid(Action read, string message)
        {
            try { read(); check(false, message); }
            catch (InvalidDataException) { check(true, message); }
        }

        // A missing phase, an explicitly unsupported channel and a known low signal are distinct.
        var start = DateTimeOffset.UnixEpoch;
        DigitalCapture Marked(string step, bool column, bool engine) => DigitalSignals.BeginManualEntry(step) with {
            Samples = DigitalSignals.Phases.Select((phase, i) =>
                new DigitalSample(i * 100, null, null, phase, start.AddSeconds(i), column, engine)).ToArray() };
        var blank = DiagnosticDossier.NewCruise(SignalMatrix.Template, "manual");
        var old = Marked("set", true, true);
        var saved = DiagnosticDossier.MergeDigital(blank, old);
        Invalid(() => DiagnosticDossier.Review(blank with { DigitalCaptures = [null!] }),
            "An absent capture cannot turn into a phase with an unknown signal");
        Invalid(() => DiagnosticDossier.Review(blank with { DigitalCaptures = Enumerable.Repeat(old, 11).ToArray() }),
            "Oversize digital evidence rejected before combining steps");
        var package = new OfflineDiagnosticPackage("autodiag.offline-package.v1", "test.offline", "1.0", "Synthetic",
            "OBDetektiv", "MIT", "Original test fixture", "offline-heuristic",
            [new("low", "Low", "Synthetic threshold", "Inspect data", 0, 2, 2, 2, [new("coolant", "°C", "lt", 75)])]);
        Invalid(() => DiagnosticDossier.Review(blank with { EventPackage = package }),
            "An event rule requires measurements even if the case already has digital evidence");

        var profile = Guid.NewGuid().ToString("N");
        var reference = new DossierReferenceSnapshot(Guid.NewGuid().ToString("N"), profile, ReferenceScans.Demo(false));
        var replaced = reference with { EntryId = Guid.NewGuid().ToString("N") };
        var revised = reference with { Capture = ReferenceScans.Demo(true) };
        check(DossierComparison.CompareReference(reference, null) is { Kind: "removed", AfterEntryId: null } &&
            DossierComparison.CompareReference(null, reference) is { Kind: "added", BeforeEntryId: null } &&
            DossierComparison.CompareReference(reference, replaced)?.Kind == "replaced" &&
            DossierComparison.CompareReference(reference, revised)?.Kind == "snapshot-differs" &&
            DossierComparison.CompareReference(reference, reference with { }) == null,
            "Reference identity and changes to a stored snapshot are independent");
        var automatic = DiagnosticDossier.NewCruise(SignalMatrix.Template, "automatic");
        check(DossierComparison.Compare(blank, automatic).RepeatSignals == null,
            "Different gearbox contexts cannot establish a repeated signal observation");
        foreach (var next in new[] { Marked("set", true, false), Marked("set", false, true), Marked("set", false, false) })
            Invalid(() => DiagnosticDossier.MergeDigital(saved, next), "Unknown cannot erase either recorded unsupported channel");
        check(DigitalSignals.PhaseSummary(DigitalSignals.Review(old)).Contains("STG 16 nicht unterstützt (gemeldet)") &&
            DigitalSignals.PhaseSummary(DigitalSignals.Review(Marked("set", false, false))).Contains("STG 01 unbekannt"),
            "Unsupported and unknown are distinct in the phase report");
        var resolved = old with { Samples = old.Samples.Select((s,i) => s with {
            Engine = i == 1, Column = i == 1, ColumnReportedUnsupported = false, EngineReportedUnsupported = false }).ToArray() };
        var updated = DiagnosticDossier.MergeDigital(saved, resolved);
        var state = DiagnosticDossier.Review(updated);
        check(state.DigitalEvidence.Single().PhaseSamples.All(s => s.Column != null && s.Engine != null) &&
            DiagnosticDossier.Review(saved).DigitalEvidence.Single().PhaseSamples.All(s => s.EngineReportedUnsupported),
            "Complete replacement leaves the prior capture unchanged");
        Invalid(() => DiagnosticDossier.MergeDigital(updated, old), "Later unsupported report cannot erase known phases");

        var clutch = DiagnosticDossier.MergeDigital(blank, Marked("clutch", false, true));
        Invalid(() => DossierSignalEdits.Preview(clutch, clutch.Signals!, "automatic"),
            "Changing gearbox cannot discard unsupported clutch observations");
        var unchanged = DossierSignalEdits.Preview(saved, saved.Signals!);
        check(!unchanged.Review.HasChanges && DossierSignalEdits.Summary(unchanged.Review).StartsWith("Keine fachlichen"),
            "Unchanged editor content keeps prior revision");
        var data = VirtualTelemetryLab.Dossier("warmup");
        Invalid(() => DossierSignalEdits.Preview(data, saved.Signals!), "Telemetry has no digital editor");
        Invalid(() => DiagnosticDossier.MergeDigital(data, resolved), "Telemetry cannot absorb a cruise capture");

        var (dossier, hypotheses, plan) = HypothesisWorkbench.EvaluateWithAcquisition(updated);
        foreach (var mismatch in new[] { hypotheses with { Source = "simulation" }, hypotheses with { Topic = "battery" },
            hypotheses with { EvidenceRevision = new string('0',64) } })
            Invalid(() => InvestigationPlan.FromCase(dossier, mismatch), "Reject hypotheses for another revision, source or topic");
        var comparison = CruiseRecheckPlan.Review(saved, updated);
        foreach (var mismatch in new[] { comparison with { Source = "simulation" }, comparison with { AfterRevision = comparison.BeforeRevision } })
            Invalid(() => MeasurementAcquisitionPlan.CaseHtml(dossier, plan, mismatch), "No stale recheck in HTML");
        var other = HypothesisWorkbench.EvaluateWithAcquisition(data);
        Invalid(() => MeasurementAcquisitionPlan.CaseHtml(other.Dossier, other.Acquisition, comparison), "No cruise recheck on telemetry");
        var link = new DossierDefinitionReview("test", updated.Source, updated.Topic, dossier.EvidenceRevision,
            new string('0',64), "missing", start, null, 0, [], "synthetic");
        foreach (var definition in new[] { link, link with { EvidenceRevision = comparison.BeforeRevision } })
            Invalid(() => MeasurementAcquisitionPlan.CaseHtml(dossier, plan with { DefinitionCheck = definition }),
                "An unmatched reference or revision cannot supply measurement definitions");

        foreach (string status in new[] { "reviewed", "deferred", "blocked" })
        {
            var noted = updated with { Notes = state.Steps.Select(step =>
                new DossierNote(state.EvidenceRevision, step.Id, status, "offline")).ToArray() };
            var review = DiagnosticSession.Review(noted);
            var expected = status == "reviewed" ? "documented-only" : "blocked-or-deferred";
            check(review.OpenSteps == 0 && review.Phases.Single(x => x.Id == "investigation").State == expected &&
                review.Phases.Single(x => x.Id == "repair-verification").State == "not-established" &&
                DiagnosticSession.Summary(review).Contains("keine offene Aufgabe"), "All steps " + status + " do not verify a repair");
            var diff = DossierComparison.Compare(updated, noted);
            check(diff.EvidenceChanges.Count == 0 && diff.StepChanges.Count == state.Steps.Count &&
                diff.StepChanges.All(s => s.Kind == "journal-changed"), "Journal edits leave observed data intact");
        }

        var sample = Gd101Tp20Lab.Sample("19");
        foreach (var header in new[] { "00 C0 00 10 60 03 01", "59 C0 01 10 60 03 01", "59 C0 00 11 60 03 01",
            "59 C0 00 10 60 08 01", "59 C0 00 10 60 03 02" })
        {
            var capture = sample with { Frames = [sample.Frames[0] with { Hex = header }, .. sample.Frames[1..]] };
            check(Tp20Observation.Inspect(capture).State == "missing-setup", "No TP route inferred from a malformed channel request");
        }
    }
}
