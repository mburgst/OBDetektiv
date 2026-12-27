using OBDetektiv.Core;
using OBDetektiv.History;

internal static class ManeuverCheckResultChecks
{
    internal static void Verify(HistoryStore store, VisitSnapshot first, VisitSnapshot second, VisitSnapshot third,
        VisitIndex profileVisit, Action<bool, string> check)
    {
        Guid id = Guid.NewGuid();
        store.SaveVisit(first with { Id = id }, 0);
        store.SaveVisit(second with { Id = id }, 1);
        var last = store.SaveVisit(third with { Id = id }, 2);
        var initial = store.ReviewVisitManeuvers(id, null);
        int number = initial.Findings.Select(f => f.MetricId).ToList().IndexOf("map") + 1;
        ManeuverHypothesis Cause(ManeuverRecurrence r, string key) =>
            r.Findings[number - 1].Hypotheses.Single(h => h.Id == key);
        ManeuverRecurrence Record(ManeuverRecurrence r, string key, CheckOutcome? outcome, string note = "") =>
            store.SetManeuverCheck(id, null, false, r.ReviewId!, number, key, outcome, note);
        void Refused(Action attempt, string name)
        {
            try { attempt(); check(false, name); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { check(true, name); }
        }

        Refused(() => Record(initial, "bad-id", CheckOutcome.Supports), "Unknown causes are rejected before migration");
        Refused(() => Record(initial, "air-path", CheckOutcome.Supports, new string('a', 401)), "Check notes are bounded");
        Refused(() => Record(initial, "air-path", (CheckOutcome)99), "Invalid check outcomes are rejected");
        check(HistoryBackup.Verify(store.DatabasePath).SchemaVersion == 4, "Review and rejected checks leave schema 4 intact");

        var against = Record(initial, "air-path", CheckOutcome.Contradicts, "  Abweichung im Stand  ");
        var air = Cause(against, "air-path");
        check(air is { Rank: > 1, Support: CauseSupport.Weakened, MeasurementSupport: CauseSupport.Corroborated,
                Result: { Note: "Abweichung im Stand", Source: "manual-unverified" } } &&
            against.Findings[number - 1].PossibleCause != initial.Findings[number - 1].PossibleCause &&
            against.Findings.Single(f => f.MetricId == "maf").Hypotheses.All(h => h.Result == null) &&
            store.LoadVisit(id, null).Index == last && store.VisitVersions(id, null).Count == 3,
            "Manual contradiction changes the selected ranking without editing measurements or creating a revision");
        Refused(() => Record(initial, "air-path", CheckOutcome.Supports), "Stale comparisons cannot overwrite a check");
        var backup = Path.Combine(Path.GetDirectoryName(store.DatabasePath)!, "check-backup.db");
        check(HistoryBackup.Copy(store.DatabasePath, backup).SchemaVersion == 5 &&
            Cause(new HistoryStore(backup).ReviewVisitManeuvers(id, null), "air-path").Result == air.Result,
            "Checks survive restart and schema 5 backup with their actual entry time");

        var positive = Record(against, "reference", CheckOutcome.Supports);
        var corrected = Record(positive, "reference", CheckOutcome.Supports, "Neue Notiz");
        check(Cause(corrected, "reference") is { Rank: 1, Support: CauseSupport.Corroborated, Result.Note: "Neue Notiz" } &&
            Cause(positive, "reference").Support == Cause(corrected, "reference").Support &&
            Cause(corrected, "air-path").Result == air.Result, "One current outcome per cause without cumulative weighting");
        var next = corrected.Findings[number - 1].Recommendation;
        check(next.CauseId == "conditions" && next == positive.Findings[number - 1].Recommendation &&
            next == new HistoryStore(store.DatabasePath).ReviewVisitManeuvers(id, null).Findings[number - 1].Recommendation &&
            corrected.Findings.Single(f => f.MetricId == "maf").Recommendation.CauseId == "air-path",
            "An edit and a restart preserve the open alternative without affecting a different channel");
        var resumedPlan = new HistoryStore(store.DatabasePath).ReviewVisitManeuvers(id, null).Findings[number - 1].Plan;
        check(resumedPlan.CurrentStep == 3 && resumedPlan.Completed.Count == 2 &&
            resumedPlan.Remaining[0].CauseId == next.CauseId && resumedPlan.Completed.SequenceEqual(corrected.Findings[number - 1].Plan.Completed),
            "Corrections do not advance the plan twice and restart resumes with the same cause");
        var open = Record(corrected, "reference", CheckOutcome.Inconclusive);
        check(Cause(open, "reference") is { Support: CauseSupport.Compatible, Result.Outcome: CheckOutcome.Inconclusive },
            "An inconclusive result has no effect on the measured support");
        var reset = Record(Record(open, "reference", null), "air-path", null);
        check(reset.Findings[number - 1].Hypotheses.SequenceEqual(initial.Findings[number - 1].Hypotheses) &&
            reset.Findings[number - 1].Recommendation == initial.Findings[number - 1].Recommendation &&
            reset.Findings[number - 1].Plan.Remaining.SequenceEqual(initial.Findings[number - 1].Plan.Remaining),
            "Reset restores original ranks, reasons and next steps");

        var saved = Record(reset, "reference", CheckOutcome.Supports);
        store.SaveVisit(third with { Id = id, Notes = "Only notes" }, 3);
        check(store.ReviewVisitManeuvers(id, null).ReviewId == saved.ReviewId,
            "A note-only save preserves the check against the same measurements");
        var original = third.Recording!;
        var later = original.Value.Frames.Select(f => f with { CapturedAt = f.CapturedAt.AddDays(1) }).ToArray();
        store.SaveVisit(third with { Id = id, Recording = new(original.Acquisition, original.Value with { Frames = later }) }, 4);
        var newReport = store.ReviewVisitManeuvers(id, null);
        check(newReport.Findings.Count > 0 && newReport.Findings.SelectMany(f => f.Hypotheses).All(h => h.Result == null)
            && store.ReviewVisitManeuvers(id, null, expectedRevision: 4).ReviewId == saved.ReviewId,
            "New recordings invalidate old results while the historical comparison stays reproducible");
        Refused(() => Record(saved, "reference", null), "Changed measurements cannot be updated through a stale view");

        var profile = store.ReviewVisitManeuvers(profileVisit.Id, profileVisit.ProfileId, true);
        var target = profile.Findings[0].Hypotheses[0];
        var updated = store.SetManeuverCheck(profileVisit.Id, profileVisit.ProfileId, true, profile.ReviewId!,
            1, target.Id, CheckOutcome.Contradicts);
        check(updated.Findings[0].Hypotheses.Single(h => h.Id == target.Id).Support == CauseSupport.Weakened &&
            updated.Findings[0].Recommendation.CauseId != target.Id &&
            store.ReviewVisitManeuvers(profileVisit.Id, profileVisit.ProfileId, true).ReviewId == updated.ReviewId &&
            store.ReviewVisitManeuvers(id, null).ReviewId == newReport.ReviewId,
            "Profile-wide checks are scoped to that vehicle and comparison mode");
    }
}
