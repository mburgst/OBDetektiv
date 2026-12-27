namespace OBDetektiv.Core;

public sealed record ManeuverPlanStep(string CauseId, string Title, string Step, CheckOutcome? Outcome);

public sealed record ManeuverCheckPlan(
    IReadOnlyList<ManeuverPlanStep> Completed, IReadOnlyList<ManeuverPlanStep> Remaining)
{
    public ManeuverCheckSuggestion? Suggestion { get; init; }
    public ManeuverCapturePlan? Capture { get; init; }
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
            Capture = evaluation.Capture
        };
    }
}
