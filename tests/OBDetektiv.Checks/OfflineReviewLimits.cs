using OBDetektiv.Core;

internal static class OfflineReviewLimits
{
    internal static void Run(Action<bool, string> check)
    {
        var dossier = DiagnosticDossier.Demo();
        var report = DiagnosticDossier.Review(dossier);
        var sample = DigitalSignals.Demo();
        var unmarked = DigitalSignals.Review(sample with { Samples = sample.Samples.Select(s => s with { Marker = "none" }).ToArray() });
        var acquisition = MeasurementAcquisitionPlan.FromCase(dossier, report with { DigitalEvidence = [unmarked] });
        check(unmarked.PhaseSamples.Count == 0 &&
            acquisition.Items.Single(x => x.Label == "resume" && x.Module == "16").LastPhaseEnteredAt == null,
            "Unmarked samples cannot supply a last phase timestamp");
        var empty = report with { Primary = report.Primary with { Evidence = [] }, Recommended = null, Steps = [] };
        var workflow = DeclarativeWorkflow.FromCase(DeclarativeWorkflow.CruiseDefault(), empty);
        check(workflow.Stages.Single(s => s.Id == "collect-origin").Status == "applicable" &&
            workflow.Stages.Single(s => s.Id == "origin-expected") is { Status: "waiting-evidence", Observations: [{ Actual: "Missing", Status: "unknown" }] },
            "An absent workflow fact requests collection and cannot satisfy an expected state");

        var diff = DossierComparison.CompareReviews(empty, report, "unknown", "manual");
        var reverse = DossierComparison.CompareReviews(report, empty, "manual", "unknown");
        check(diff.BeforeRecommendation == null && diff.AfterRecommendation == report.Recommended!.Id &&
            reverse.BeforeRecommendation == report.Recommended.Id && reverse.AfterRecommendation == null &&
            diff.StepChanges.All(s => s.Kind == "added") && reverse.StepChanges.All(s => s.Kind == "not-suggested-later"),
            "Comparison preserves the direction of missing recommendations and removed steps");
        try
        {
            DiagnosticDossier.Review(dossier with { EventPackage = new("test", "test", "1", "", "", "MIT", "", "", []) });
            check(false, "Accepted an event package on a switch-only case");
        }
        catch (InvalidDataException ex) { check(ex.Message.Contains("Messwertakte"), "A switch matrix has no telemetry for events"); }

        check(DtcGuide.CheckText("P0128").Length > 0 && DtcGuide.CheckText("P1999") == "",
            "No fabricated instructions for an unknown manufacturer code");
        check(FaultHistory.MarkText(null) == "?" && FaultHistory.MarkText("") == "–" &&
            FaultHistory.MarkText("confirmed") == "B" && FaultHistory.MarkText("pending") == "A" &&
            FaultHistory.MarkText("partial") == "partial" && FaultHistory.MarkText("permitted") == "permitted" &&
            FaultHistory.MarkText("other") == "other" && FaultHistory.MarkText("permanent") == "P",
            "A new list marker remains distinguishable from empty, missing and permanent");
        var row = new GraComparisonRow("01", "set", null, null, "same", null, [], []);
        check(!row.ExpectedInFirstCycle && row.ComparisonState == "incomplete",
            "A comparison label cannot replace a missing first-cycle track");
        check(ThermostatAnalysis.MilestoneSummary([]) == "" &&
            ThermostatAnalysis.MilestoneSummary([new(80, 5)]).EndsWith('.'),
            "Only measured warm-up targets contribute a summary");

        check(Elm327.ParseVoltage("12.5") == ("within-development-limits", 12.5m) &&
            Elm327.ParseVoltage("40").Volts == 40m && Elm327.ParseVoltage("40.001").Volts == null &&
            new[] { "12,5", "1e2", "-1", "?", new string('9', 40) }.All(v => Elm327.ParseVoltage(v).Volts == null),
            "Voltage parsing rejects invalid syntax, overflow and excessive input");
        ElmEvidence.RequireSize(ElmEvidence.MaxBytes);
        try { ElmEvidence.RequireSize(ElmEvidence.MaxBytes + 1); check(false, "Exceeded ELM archive limit"); }
        catch (InvalidDataException ex) { check(ex.Message.Contains("zu groß"), "The read and write limit is inclusive"); }
        check(!Gd101Identity.HasTimeOffset(null) && !Gd101Identity.HasTimeOffset("12:03:00") &&
            !Gd101Identity.HasTimeOffset("1") && !Gd101Identity.HasTimeOffset("2026-01-02T03:04:05+03.30") &&
            Gd101Identity.HasTimeOffset("2026-01-02T03:04:05Z") && Gd101Identity.HasTimeOffset("2026-01-02T03:04:05-03:30"),
            "Capture timestamps require an explicit zone before deserialization");
    }
}
