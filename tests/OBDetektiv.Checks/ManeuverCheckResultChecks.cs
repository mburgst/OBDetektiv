using OBDetektiv.Core;
using OBDetektiv.History;

internal static class ManeuverCheckResultChecks
{
    private static void ResultRules(Action<bool, string> check)
    {
        var time = DateTimeOffset.UnixEpoch;
        var valid = new ManeuverCheckResult(CheckOutcome.Supports, new string('ü', ManeuverCheckResult.MaxNoteLength), time);
        valid.Validate();
        check(valid.Source == "manual-unverified" && valid.Note.Length == 400, "A full-length Unicode observation remains manual");
        foreach (var (bad, description) in new[]
        {
            (valid with { Outcome = (CheckOutcome)(-1) }, "invalid outcome"),
            (valid with { Note = null! }, "missing note"),
            (valid with { Note = valid.Note + "a" }, "401 characters"),
            (valid with { Note = "first\nsecond" }, "two lines"),
            (valid with { Note = "a\0b" }, "embedded NUL"),
            (valid with { SavedUtc = default }, "missing check time"),
            (valid with { SavedUtc = time.ToOffset(TimeSpan.FromHours(-1)) }, "non-UTC time")
        })
        {
            try { bad.Validate(); check(false, "Accepted " + description); }
            catch (InvalidDataException) { check(true, "Rejected " + description); }
        }

        // Each update must be applied to the measurements, even after a contradictory previous entry.
        var supported = new Dictionary<CauseSupport, CauseSupport>
        {
            [CauseSupport.Weakened] = CauseSupport.Open, [CauseSupport.Open] = CauseSupport.Compatible,
            [CauseSupport.Compatible] = CauseSupport.Corroborated, [CauseSupport.Corroborated] = CauseSupport.Corroborated
        };
        ManeuverCheckResult?[] states = [null, valid, valid with { Outcome = CheckOutcome.Contradicts },
            valid with { Outcome = CheckOutcome.Inconclusive }];
        foreach (var (measurement, stronger) in supported)
        {
            var original = new ManeuverHypothesis("A", measurement, "A", "reason", "next", "interpretation");
            foreach (var previous in states)
            foreach (var latest in states)
            {
                var edited = original.WithResult(previous).WithResult(latest);
                var expected = latest?.Outcome switch
                {
                    CheckOutcome.Supports => stronger,
                    CheckOutcome.Contradicts => CauseSupport.Weakened,
                    _ => measurement
                };
                check(edited.Result == latest && edited.Support == expected && edited.MeasurementSupport == measurement &&
                    edited.WithResult(null) == original && original.Result == null,
                    $"Manual correction {measurement} / {previous?.Outcome} -> {latest?.Outcome} preserves measured support");
            }
        }
        // Ties preserve the suggested check order and never skip a rank, even with missing support levels.
        var candidates = supported.Keys.Select((s, i) => new ManeuverHypothesis(i.ToString(), s, "A", "R", "N", "I")).ToArray();
        foreach (var a in states)
        foreach (var b in states)
        foreach (var c in states)
        foreach (var d in states)
        {
            var updates = new[] { a, b, c, d };
            var input = candidates.Select((h, i) => h.WithResult(updates[i])).ToArray();
            var ranked = ManeuverHypothesis.RankBySupport(input);
            var levels = input.Select(h => h.Support).Distinct().Order().ToArray();
            check(ranked.Length == input.Length && ranked.All(h => h.Rank == Array.IndexOf(levels, h.Support) + 1) &&
                ranked.Select(h => h.Id).SequenceEqual(levels.SelectMany(level => input.Where(h => h.Support == level).Select(h => h.Id))),
                $"Ranks after editing four checks: {a?.Outcome}, {b?.Outcome}, {c?.Outcome}, {d?.Outcome}");
        }
    }

    internal static void Verify(HistoryStore store, VisitSnapshot first, VisitSnapshot second, VisitSnapshot third,
        VisitIndex profileVisit, Action<bool, string> check)
    {
        ResultRules(check);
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
        Refused(() => Record(initial, "air-path", null, "must not disappear"), "No hidden note on a reset");
        Refused(() => Record(initial, "air-path", null), "Clearing an absent result rolls back migration");
        Refused(() => store.SetManeuverCheck(id, null, false, initial.ReviewId!, number, "air-path",
            CheckOutcome.Supports, "Line 1\r\nLine 2"), "Do not store multiline results");
        foreach (int bad in new[] { 0, -1, initial.Findings.Count + 1 })
        {
            try
            {
                store.SetManeuverCheck(id, null, false, initial.ReviewId!, bad, "reference", CheckOutcome.Supports);
                check(false, "Accepted out-of-range finding");
            }
            catch (ArgumentOutOfRangeException) { check(true, $"Finding {bad} is outside the numbered review"); }
        }
        var absent = store.SaveVisit(first with { Id = Guid.NewGuid() }, 0);
        Refused(() => store.SetManeuverCheck(absent.Id, null, false, initial.ReviewId!, number, "air-path", CheckOutcome.Supports),
            "An unrelated visit without any recurrence cannot take a manual result");
        foreach (bool write in new[] { false, true })
        {
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            try
            {
                if (write)
                    store.SetManeuverCheck(id, null, false, initial.ReviewId!, number, "reference", CheckOutcome.Supports,
                        cancellation: cancel.Token);
                else store.ReviewVisitManeuvers(id, null, cancellation: cancel.Token);
                check(false, "Cancelled review completed");
            }
            catch (OperationCanceledException ex) { check(ex.CancellationToken == cancel.Token, $"Cancelled review (write = {write})"); }
        }
        check(store.ReviewVisitManeuvers(id, null).ReviewId == initial.ReviewId,
            "An interrupted or rejected check cannot affect the saved comparison");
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

        var copy = new HistoryStore(backup);
        var longest = new string('ä', 399) + "Ö";
        var copyResult = copy.SetManeuverCheck(id, null, false, against.ReviewId!, number,
            "reference", CheckOutcome.Inconclusive, longest);
        var refreshed = new HistoryStore(backup).ReviewVisitManeuvers(id, null);
        check(Cause(refreshed, "reference").Result?.Note == longest && Cause(refreshed, "air-path").Result == air.Result &&
            refreshed.ReviewId == copyResult.ReviewId && store.ReviewVisitManeuvers(id, null).ReviewId == against.ReviewId,
            "Independent backup supports two checks and the full Unicode note without touching the original");
        Refused(() => copy.SetManeuverCheck(id, null, false, against.ReviewId!, number, "air-path", null),
            "A stale reset cannot remove another reader's entry");
        var retained = copy.SetManeuverCheck(id, null, false, refreshed.ReviewId!, number, "air-path", null);
        check(Cause(retained, "reference").Result?.Note == longest && Cause(retained, "air-path").Result == null,
            "A reset is scoped to exactly one recorded cause");
        check(copy.DeleteVisit(id, null, last.Revision) && HistoryBackup.Verify(backup).SchemaVersion == 5,
            "Deleting the visit also releases its manual findings without invalidating backup integrity");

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
        CountercheckProfileChecks.Verify(store, profileVisit, id, check);
    }
}
