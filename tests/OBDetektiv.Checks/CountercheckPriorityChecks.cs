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
        var peers = Decide(complete with { Hypotheses = [equal, equal with { Id = "measurement" }] },
            ("conditions", Inconclusive), ("measurement", Inconclusive)).Plan;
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
