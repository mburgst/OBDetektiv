using OBDetektiv.Core;
using static OBDetektiv.Core.CheckOutcome;

internal static class CountercheckPriorityChecks
{
    internal static void Run(Action<bool, string> check, RecurringManeuverFinding complete,
        RecurringManeuverFinding missingControl, RecurringManeuverFinding rail)
    {
        Resources(check, complete, rail);
        check(complete.Plan.RecommendedCountercheckId == null, "No countercheck recommendation without an unresolved decision");
        var open = Decide(complete, ("air-path", Inconclusive), ("reference", Inconclusive), ("measurement", Inconclusive));
        var plan = open.Plan;
        check(plan.RecommendedCountercheckId == "air-path" && plan.Counterchecks[0] is
            { Priority: 1, Benefit: { Impact: CountercheckImpact.Lead, Limitation: null } } &&
            plan.Counterchecks.Single(c => c.CauseId == "reference").Benefit.Impact == CountercheckImpact.LeadingTie,
            "The check that can change the sole leader outranks one that can only create a tie");
        foreach (var item in plan.Counterchecks)
        {
            int Rank(CheckOutcome outcome) => Decide(open, (item.CauseId, outcome)).Hypotheses.Single(h => h.Id == item.CauseId).Rank;
            check(item.Benefit.RankIfSupported == Rank(Supports) && item.Benefit.RankIfContradicted == Rank(Contradicts) &&
                !item.Benefit.Explanation.Contains("private note"), $"Both projected ranks match an actual correction for {item.CauseId}");
        }
        check(open.Hypotheses.Where(h => h.Result != null).All(h => h.Result!.Outcome == Inconclusive) &&
            plan.Completed.Count == 3 && plan.Remaining.Count == plan.Total - 3 && plan.Suggestion == open.Plan.Suggestion,
            "Comparing hypothetical outcomes neither submits a result nor consumes a step");
        var resolved = Decide(open, ("air-path", Supports)).Plan;
        check(resolved.RecommendedCountercheckId == "reference" && resolved.Completed.Count == 3 &&
            resolved.Counterchecks.All(c => c.CauseId != "air-path"),
            "A resolved check leaves the next most informative alternative first");
        var limited = Decide(missingControl, ("air-path", Inconclusive), ("reference", Inconclusive)).Plan;
        check(limited.RecommendedCountercheckId == "reference" &&
            limited.Counterchecks[1].Benefit.Limitation?.Contains("geringerer Last") == true,
            "A missing lower-load reference cannot be repaired by collecting only a new observation");
        var blocked = Decide(complete with { ReferenceSections = [] }, ("reference", Inconclusive), ("measurement", Inconclusive)).Plan;
        check(blocked.RecommendedCountercheckId == "measurement" && blocked.Counterchecks[1].Benefit.Limitation != null,
            "An independent pair remains useful when the recording baseline is absent");
        var conflict = Decide(open, ("conditions", Supports)).Plan;
        check(conflict.Counterchecks[0] is { CauseId: "conditions", Trigger: CountercheckTrigger.Conflict } &&
            conflict.RecommendedCountercheckId == "conditions", "Resolve a measurable conflict before other comparable controls");

        var tied = Decide(complete, ("conditions", Inconclusive), ("boost-control", Inconclusive));
        var reversed = tied with { Hypotheses = tied.Hypotheses.Reverse().ToArray() };
        check(tied.Plan.Counterchecks.Count == 2 && tied.Plan.Counterchecks.All(c => c.Priority == 1) &&
            tied.Plan.RecommendedCountercheckId == reversed.Plan.RecommendedCountercheckId,
            "Equal diagnostic benefit shares priority and keeps a deterministic recommendation");
        var history = new ProfileMeasurements(DateTimeOffset.UnixEpoch);
        var series = Telemetry.MakeDemo(1) with { Source = ElmLive.SimulationSource };
        var readings = ObdMode01.Live(true).Select(p => new Measurement(p.Key, p.Label, p.Unit, 1, "ok")).ToArray();
        series = series with { Frames = [new(DateTimeOffset.UnixEpoch, readings)] };
        history.Observe(1, new(Guid.NewGuid(), Guid.NewGuid().ToString("N"), DateTimeOffset.UnixEpoch, VisitOrigin.Example,
            "Demo", "", "", "", "", null, "", new(Guid.NewGuid(), series), null, null, null));
        var observed = tied with { Measurements = history };
        check(observed.Plan.Counterchecks[0] is { CauseId: "conditions", Observation.Source: CountercheckSource.Extended } &&
            observed.Plan.Counterchecks[1] is { CauseId: "boost-control", Observation: null, Priority: 2 } &&
            observed.Plan.Completed.SequenceEqual(tied.Plan.Completed),
            "Previously observed channels break a diagnostic tie without classifying a target pair or changing decisions");
        var manualOnly = observed with { Resources = new(null, CountercheckSource.Target) };
        check(manualOnly.Plan.RecommendedCountercheckId == "boost-control" &&
            manualOnly.Plan.Counterchecks[1] is { Priority: null, Observation: not null },
            "Manual exclusions always override historical availability and unknown capabilities remain selectable");
        var manual = Decide(rail, ("conditions", Inconclusive), ("rail-control", Inconclusive)).Plan;
        check(manual.RecommendedCountercheckId == "rail-control" &&
            manual.Counterchecks.Single(c => c.CauseId == "conditions").Benefit.Limitation?.Contains("manuell") == true,
            "A comparable pressure pair takes precedence over a context note");
    }

    private static void Resources(Action<bool, string> check, RecurringManeuverFinding complete, RecurringManeuverFinding rail)
    {
        var open = Decide(complete, ("air-path", Inconclusive), ("conditions", Inconclusive), ("measurement", Inconclusive));
        ManeuverCheckPlan Plan(int? minutes, CountercheckSource available = CountercheckSource.All) =>
            (open with { Resources = new(minutes, available) }).Plan;

        check(Plan(15).RecommendedCountercheckId == "air-path" &&
            Plan(10, CountercheckSource.Extended).RecommendedCountercheckId == "conditions" &&
            Plan(5).RecommendedCountercheckId == "measurement",
            "The time limit includes its boundary and can change the next check twice");
        var restricted = Plan(null, CountercheckSource.Pressure);
        check(restricted.Counterchecks[0] is { CauseId: "measurement", Priority: 1, Effort.Minutes: 5 } &&
            restricted.Counterchecks.Skip(1).All(c => c.Priority == null && c.DeferredReason != null) &&
            restricted.Remaining.SequenceEqual(open.Plan.Remaining) && restricted.Completed.SequenceEqual(open.Plan.Completed),
            "A missing source defers only the affected counterchecks and leaves the regular plan untouched");
        var none = Plan(3, CountercheckSource.None);
        check(none.RecommendedCountercheckId == null && none.Counterchecks.Count == 3 &&
            none.Counterchecks.All(c => c.Priority == null && c.DeferredReason?.Contains("und Zeitbudget") == true) &&
            none.CaptureFor("air-path")?.Kind == ManeuverCaptureKind.Recording,
            "An empty selection explains both constraints and keeps manual review available");
        check(Plan(9, CountercheckSource.Extended).RecommendedCountercheckId == null &&
            Plan(14).Counterchecks.Single(c => c.CauseId == "air-path").DeferredReason == "Zeitbudget überschritten.",
            "A short budget never falls back to a source that is not available");

        var equal = complete.Hypotheses.Single(h => h.Id == "conditions");
        var alternatives = Decide(complete with { Hypotheses = [equal, equal with { Id = "measurement" }] },
            ("conditions", Inconclusive), ("measurement", Inconclusive));
        MeasurementRankingChecks.Verify(alternatives, complete, check);
        var peers = alternatives.Plan;
        check(peers.Counterchecks[0].Benefit.Impact == peers.Counterchecks[1].Benefit.Impact &&
            peers.RecommendedCountercheckId == "measurement" && peers.Counterchecks[1].Priority == 2,
            "The quicker check wins when evidence, conflict and diagnostic impact are equal");
        var context = Decide(rail with { Resources = new(3) }, ("conditions", Inconclusive), ("rail-control", Inconclusive)).Plan;
        check(context.RecommendedCountercheckId == "conditions" &&
            context.Counterchecks[0].Effort.Source == CountercheckSource.Context &&
            context.Counterchecks[1].Effort.Source == CountercheckSource.Target,
            "Context remains a manual option when the target/actual check exceeds the budget");

        var reference = Decide(complete, ("reference", Inconclusive)).Plan.Counterchecks.Single();
        check(reference.Effort is { Source: CountercheckSource.Basic, Minutes: 5 },
            "A recording using only standard channels does not require extended values");
        var fallback = reference.Capture!.Independent("Test");
        check(CountercheckEffort.Estimate(fallback).Source == CountercheckSource.Independent,
            "A manual fallback for unsupported channels needs independent readings");
    }

    internal static void ReferenceControls(Action<bool, string> check, RecurringManeuverFinding pressure,
        RecurringManeuverFinding fuel, RecurringManeuverFinding stopped)
    {
        static ManeuverCountercheck Control(RecurringManeuverFinding f, string id) =>
            Decide(f, (id, Inconclusive)).Plan.Counterchecks.Single(c => c.CauseId == id);

        try
        {
            ManeuverChecks.Mechanism(pressure.Reference, "unknown", higher: false, pairedAir: false);
            check(false, "Unknown metric selected a mechanism");
        }
        catch (ArgumentOutOfRangeException ex) { check(ex.ParamName == "id", "Unknown metric cannot imply a cause"); }
        var regular = Control(pressure, "measurement").Capture!;
        var plan = new ManeuverCheckPlan([], []) { Capture = regular };
        check(plan.Capture != null && plan.CaptureFor(plan.Capture.CauseId) == plan.Capture &&
            plan.CaptureFor("missing") == null, "A missing cause cannot borrow the regular capture");
        var independent = Control(stopped, "pressure-reference");
        check(independent is { Effort: { Source: CountercheckSource.Pressure, Minutes: 5 }, Benefit.Limitation: null } &&
            independent.Capture?.PairCheck?.ReferenceBaro != null,
            "An engine-off pair with a known reference remains comparable");
        var selected = Decide(stopped, ("pressure-reference", Inconclusive));
        var cause = selected.Hypotheses.Single(h => h.Id == "pressure-reference");
        var incomplete = independent.Capture! with { PairCheck = null };
        check(CountercheckBenefit.Assess(selected, cause, incomplete).Limitation?.Contains("Druckpaar") == true,
            "An absent pair definition does not imply a known reference pressure");
        check(CountercheckEffort.Estimate(regular with { PairCheck = null }).Source == CountercheckSource.Independent,
            "Without a specified metric, a pair cannot assume an engine-off pressure source");

        var lower = pressure.ReferenceSections.Single(s => ManeuverSample.LowerDrive(s.Section));
        var main = pressure.ReferenceSections.Single(s => s.Section == pressure.Reference);
        var otherMotion = lower.Section.Motion == DrivingMotion.Steady ? DrivingMotion.Accelerating : DrivingMotion.Steady;
        foreach (var other in new[]
        {
            lower with { Section = lower.Section with { Motion = otherMotion } },
            lower with { Section = lower.Section with { Temperature = EngineTemperatureState.Cold } },
            lower with { Values = lower.Values.Where(v => v.Key != "maf").ToDictionary() }
        })
        {
            var changed = pressure with { ReferenceSections = [main, other] };
            check(Control(changed, "air-path").Benefit.Limitation?.Contains("geringerer Last") == true,
                "Lower load requires matching motion, temperature and complete channels");
        }
        var values = main.Values.ToDictionary();
        values["map"] = values["map"] with { Median = null };
        check(Control(pressure with { ReferenceSections = [main with { Values = values }, lower] }, "air-path")
                .Benefit.Limitation?.Contains("gültige Vergleichswerte") == true,
            "A mean without a usable median cannot establish the reference");

        var drive = fuel.ReferenceSections.Single(s => ManeuverSample.WarmLoadedDrive(s.Section));
        var idle = fuel.ReferenceSections.Single(s => s.Section == fuel.Reference);
        var atLimit = Control(fuel with { Resources = new(15, CountercheckSource.Extended) }, "fuel-demand");
        check(atLimit is { Effort: { Source: CountercheckSource.Extended, Minutes: 15 },
            Benefit.Limitation: null, DeferredReason: null, Priority: 1 },
            "A complete warm fuel comparison fits the exact extended-recording budget");
        foreach (var section in new[] { idle.Section with { Temperature = EngineTemperatureState.Cold }, drive.Section })
        {
            var changed = fuel with { Reference = section, ReferenceSections = [idle with { Section = section }, drive] };
            check(Control(changed, "fuel-demand").Benefit.Limitation?.Contains("warmer Leerlauf") == true,
                "A valid drive alone does not establish warm idle");
        }
        var partial = drive with { Values = drive.Values.Where(v => v.Key != "fuel-rate").ToDictionary() };
        check(Control(fuel with { ReferenceSections = [idle, partial] }, "fuel-demand").Benefit.Limitation != null,
            "A loaded drive without a fuel reading is not a control");
    }

    internal static void MissingEvidence(Action<bool, string> check, RecurringManeuverFinding noSamples,
        RecurringManeuverFinding idleOnly, RecurringManeuverFinding unpaired)
    {
        var unavailable = Decide(noSamples, ("air-path", Inconclusive)).Plan;
        check(unavailable.RecommendedCountercheckId == null &&
            unavailable.Counterchecks is [{ Capture: null, Benefit.Limitation: not null, DeferredReason: not null }],
            "A countercheck without section data explains why it cannot be evaluated");

        var fuel = Decide(idleOnly, ("fuel-demand", Inconclusive), ("reference", Inconclusive)).Plan;
        check(fuel.RecommendedCountercheckId == "reference" && fuel.Counterchecks[1] is
            { CauseId: "fuel-demand", Benefit.Limitation: not null },
            "An idle-only baseline cannot answer the warm loaded-drive control");

        var pressure = Decide(unpaired, ("pressure-reference", Inconclusive), ("measurement", Inconclusive)).Plan;
        check(pressure.RecommendedCountercheckId == "measurement" && pressure.Counterchecks[1] is
            { CauseId: "pressure-reference", Benefit.Limitation: not null },
            "A missing synchronous pressure reference favors an independent measurement");
    }

    private static RecurringManeuverFinding Decide(RecurringManeuverFinding finding, params (string Id, CheckOutcome Outcome)[] edits)
    {
        var decisions = edits.ToDictionary(e => e.Id, e => e.Outcome);
        return finding with
        {
            Hypotheses = ManeuverHypothesis.RankBySupport(finding.Hypotheses.Select(h =>
                decisions.TryGetValue(h.Id, out var answer)
                    ? h.WithResult(new(answer, "private note", DateTimeOffset.UnixEpoch)) : h))
        };
    }
}
