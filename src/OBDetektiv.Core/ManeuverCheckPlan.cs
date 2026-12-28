namespace OBDetektiv.Core;

public sealed record ManeuverPlanStep(string CauseId, string Title, string Step, CheckOutcome? Outcome);

public sealed record ManeuverCheckPlan(
    IReadOnlyList<ManeuverPlanStep> Completed, IReadOnlyList<ManeuverPlanStep> Remaining)
{
    public ManeuverCheckSuggestion? Suggestion { get; init; }
    public MeasurementObservation? CaptureObservation { get; init; }
    public ManeuverCapturePlan? Capture { get; init; }
    public IReadOnlyList<ManeuverCountercheck> Counterchecks { get; init; } = [];
    public string? RecommendedCountercheckId => Counterchecks.FirstOrDefault(c => c.Priority == 1)?.CauseId;
    public string? FurtherCheck { get; init; }

    public ManeuverCapturePlan? CaptureFor(string causeId) => Capture?.CauseId == causeId ? Capture
        : Counterchecks.FirstOrDefault(c => c.CauseId == causeId)?.Capture;

    public int Total => Completed.Count + Remaining.Count;
    public int? CurrentStep => Remaining.Count == 0 ? null : Completed.Count + 1;

    // Only the next check is decided. Keep the rest in rank order until new evidence arrives.
    internal static ManeuverCheckPlan For(RecurringManeuverFinding finding)
    {
        var next = finding.Recommendation.CauseId;
        var completed = finding.Hypotheses.Where(h => h.Result != null)
            .OrderBy(h => h.Result!.SavedUtc).ThenBy(h => h.Id, StringComparer.Ordinal);
        var remaining = finding.Hypotheses.Where(h => h.Result == null)
            .OrderByDescending(h => h.Id == next);

        static ManeuverPlanStep Step(ManeuverHypothesis h) => new(h.Id, h.Title, h.NextCheck, h.Result?.Outcome);
        var evaluation = next == null ? default : ManeuverCheckEvaluation.For(finding, next);
        return new(completed.Select(Step).ToArray(), remaining.Select(Step).ToArray())
        {
            Suggestion = evaluation.Suggestion,
            Capture = evaluation.Capture,
            CaptureObservation = finding.Measurements?.Find(evaluation.Capture),
            Counterchecks = ManeuverCountercheck.For(finding),
            FurtherCheck = next != null && evaluation.Suggestion?.Outcome == CheckOutcome.Inconclusive &&
                (evaluation.Capture == null || finding.Conflicting)
                ? ManeuverCountercheck.StepFor(next, finding.Label) : null
        };
    }
}
