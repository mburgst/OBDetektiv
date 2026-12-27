using OBDetektiv.Core;
using static OBDetektiv.Core.CheckOutcome;

internal static class CountercheckPriorityChecks
{
    internal static void Run(Action<bool, string> check, RecurringManeuverFinding complete,
        RecurringManeuverFinding missingControl, RecurringManeuverFinding rail)
    {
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

    internal static void MissingEvidence(Action<bool, string> check, RecurringManeuverFinding noSamples,
        RecurringManeuverFinding idleOnly, RecurringManeuverFinding unpaired)
    {
        var unavailable = Decide(noSamples, ("air-path", Inconclusive)).Plan;
        check(unavailable.Counterchecks is [{ Capture: null, Benefit.Limitation: not null }],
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
