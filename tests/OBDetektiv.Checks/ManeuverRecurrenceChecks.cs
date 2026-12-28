using OBDetektiv.Core;
using OBDetektiv.History;

internal static class ManeuverRecurrenceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        ManeuverSuggestionChecks.Run(check);
        var root = Directory.CreateTempSubdirectory("obdetektiv-recurring-");
        try { Verify(new HistoryStore(Path.Combine(root.FullName, "history.db")), check); }
        finally { root.Delete(recursive: true); }
    }

    private static void Verify(HistoryStore store, Action<bool, string> check)
    {
        var acquisition = Guid.NewGuid();
        var start = DateTimeOffset.UnixEpoch;
        var visit = new VisitSnapshot(Guid.NewGuid(), null, start, VisitOrigin.Example, "Demo", "", "", "", "",
            null, "", null, null, null, null);
        var template = Telemetry.MakeDemo(1) with { Source = ElmLive.SimulationSource };
        VisitSnapshot Run(int minute, double? pressure, double air = 60, int speed = 80, int interval = 1)
        {
            double? Value(Measurement m) => m.Id switch
            {
                "rpm" => 2100, "load" => 85, "speed" => speed, "coolant" => 88,
                "map" => pressure, "maf" => air, _ => m.Value
            };
            var values = template.Frames[0].Values.Select(m => m with
                { Value = Value(m), Quality = Value(m) == null ? "no-response" : "ok" }).ToArray();
            var frames = Enumerable.Range(0, 8 / interval + 1).Select(i =>
                new TelemetryFrame(start.AddMinutes(minute).AddSeconds(i * interval), values)).ToArray();
            return visit with { Recording = new(acquisition, template with { Frames = frames }) };
        }

        var first = Run(0, 180);
        var lower = Run(1, 140, 40);
        var lateStart = ManeuverRecurrence.Analyze(visit with { ProfileId="A" }, false, 0,
            [(1, first with { ProfileId="A" })]);
        check(lateStart is { Recordings.Count:1, DetectedSources.Count:1 },
            "A newer note without a recording retains the first compatible source");
        VisitVersionChecks.LegacyProfile(Path.Combine(Path.GetDirectoryName(store.DatabasePath)!, "profile-v3.db"),
            [first, lower, Run(2, 150, 42)], check);
        store.SaveVisit(first, 0);
        store.SaveVisit(lower, 1);
        store.SaveVisit(lower with { Notes = "Only notes" }, 2);
        store.RestoreVisitVersion(visit.Id, null, 2, 3);
        var duplicate = store.ReviewVisitManeuvers(visit.Id, null);
        check(duplicate is { Recordings.Count: 2, Overlapping: 2, Findings.Count: 0 },
            "Notes and restored versions cannot repeat one measured deviation");
        store.SaveVisit(Run(2, 150, 42, interval: 2), 4);
        store.SaveVisit(Run(3, 215), 5);
        store.SaveVisit(Run(4, 180), 6);
        store.SaveVisit(Run(5, null), 7);
        store.SaveVisit(Run(6, 140, speed: 40), 8);
        store.SaveVisit(Run(7, 140) with { Vehicle = "Elsewhere" }, 9);
        var last = store.SaveVisit(Run(8, 180), 10);
        var report = store.ReviewVisitManeuvers(visit.Id, null);
        var map = report.Findings.Single(f => f.MetricId == "map");
        check(map is { Higher: false, Assessed: 5, Opposite: 1, BelowThreshold: 2, Unassessed: 1, WithoutMatch: 1 } &&
            map.Hits.Select(h => report.Recordings[h.Recording - 1].Revision).SequenceEqual([2L, 5L]) &&
            map.Hits.Select(h => h.Difference).SequenceEqual([-40d, -30d]) && map.Hits[1].LastFrame == 5,
            "A distinct series counts once even within the same acquisition, preserving counterevidence and original frames");
        check(report.Incompatible == 1 && map.PossibleCause.Contains("Luftweg") && map.Counterevidence.Contains("Richtung") &&
            map.NextCheck.Contains("Umgebungsdruck") && store.LoadVisit(visit.Id, null).Index == last,
            "Recurring low pressure and airflow suggest a check without changing the saved appointment");
        check(store.ReviewVisitManeuvers(visit.Id, null, expectedRevision: 4).Findings.Count == 0,
            "A review pinned to an earlier revision excludes subsequent measurements");

        ManeuverRecurrence Review(params VisitSnapshot[] rows) =>
            ManeuverRecurrence.Analyze(first, false, 0, rows.Select((v, i) => ((long)i + 1, v)));
        var reversed = Review(first, lower, Run(2, 215));
        check(reversed.Findings.Count == 0 && Review(first, lower, Run(1, 139, 39)).Overlapping == 1,
            "Opposite directions and overlapping recording windows never form a recurrence");
        var contrary = Review(first, lower, Run(2, 150, 90)).Findings.Single();
        check(contrary.Counterevidence.Contains("gegenläufig") && !contrary.PossibleCause.Contains("Luftweg"),
            "Contradictory airflow weakens the joint air-path hypothesis");
        var changed = Review(first, Run(1, 140, 40, speed: 89), Run(2, 150, 42, speed: 89));
        check(changed.Findings.Count == 2 && changed.Findings.All(f =>
            f.Hits.All(h => h.ContextChanged) && f.PossibleCause.Contains("Umgebungsbedingungen")),
            "Repeated context changes take priority over an air-path hypothesis");
        var joint = Review(first, lower, Run(2, 150, 42));
        check(joint.Findings.Count == 2 && joint.Findings.All(f =>
            f.Hypotheses[0] is { Rank: 1, Id: "air-path", Support: CauseSupport.Corroborated } &&
            f.Hypotheses.Single(h => h.Id == "measurement").Support == CauseSupport.Weakened &&
            f.NextCheck == f.Hypotheses[0].NextCheck && f.PossibleCause == f.Hypotheses[0].Title),
            "Repeated same-section pressure and airflow support the joint explanation in either channel");
        check(map.Hypotheses[0].Support == CauseSupport.Compatible &&
            contrary.Hypotheses.Single(h => h.Id == "air-path") is { Rank: > 1, Support: CauseSupport.Weakened } &&
            contrary.Hypotheses[0].Id == "measurement",
            "Counterexamples limit corroboration and conflicting airflow lowers the joint explanation");
        check(changed.Findings.All(f => f.Hypotheses[0] is { Id: "conditions", Support: CauseSupport.Corroborated }
            && f.Hits.All(h => h.ContextSignals.SequenceEqual(["speed"]))),
            "Confirmed changes in the same operating condition move its check to the front");
        var isolated = Review(first, Run(1, 140), Run(2, 140)).Findings.Single();
        check(isolated.Hypotheses.Count(h => h.Rank == 1) == 2 &&
            isolated.Hypotheses.Where(h => h.Rank == 1).All(h => h.Support == CauseSupport.Compatible) &&
            isolated.Hypotheses.Any(h => h is { Rank: 1, Id: "reference" }) &&
            isolated.Hypotheses.All(h => h.Id != "air-path"),
            "A single affected channel cannot distinguish an atypical reference or confirm a restricted air path");

        VisitSnapshot WithRpmSpikes(VisitSnapshot snapshot)
        {
            var data = snapshot.Recording!.Value;
            var frames = data.Frames.Select((f, i) => i >= 4 ? f : f with
                { Values = f.Values.Select(m => m.Id == "rpm" ? m with { Value = 2560 } : m).ToArray() }).ToArray();
            return snapshot with { Recording = new(acquisition, data with { Frames = frames }) };
        }
        var uncertain = Review(first, WithRpmSpikes(lower), WithRpmSpikes(Run(2, 140, 40)));
        check(uncertain.Findings.Count == 2 && uncertain.Findings.All(f => f.Hits.All(h =>
            h.ContextChanged && h.ContextSignals.Count == 0) && f.Hypotheses.All(h => h.Support != CauseSupport.Corroborated)),
            "A context notice from a mean shift alone cannot corroborate a cause");

        CheckRecommendations(isolated with { Hypotheses = [isolated.Hypotheses[0]] }, check);
        CheckRecommendations(isolated, check);
        CheckRecommendations(joint.Findings.Single(f => f.MetricId == "map"), check);
        CheckRecommendations(changed.Findings.Single(f => f.MetricId == "map"), check);
        check(changed.Findings.All(f => f.Plan.Suggestion is { CauseId: "conditions", Outcome: CheckOutcome.Supports }) &&
            uncertain.Findings.All(f => f.Plan.Suggestion?.Outcome == CheckOutcome.Inconclusive) &&
            map.Plan.Suggestion?.Outcome == CheckOutcome.Inconclusive,
            "Repeated context shifts, isolated spikes and inconsistent controls lead to distinct proposals");
        VerifyRecommendations(map, changed.Findings.Single(f => f.MetricId == "map"), isolated, check);
        var hypotheses = joint.Findings.Concat(changed.Findings).Append(contrary).Append(isolated).Append(map);
        check(hypotheses.All(f => f.Hypotheses.Select(h => h.Rank).Distinct().SequenceEqual(
                Enumerable.Range(1, f.Hypotheses.Select(h => h.Support).Distinct().Count())) &&
            f.Hypotheses.All(h => h.Reason.Length > 0 && h.Interpretation.Length > 0) &&
            f.Hypotheses.Select(h => h.NextCheck).Distinct().Count() == f.Hypotheses.Count),
            "Ranks are dense with ties and every hypothesis has a reason, a distinct check and an interpretation");

        VisitSnapshot AtRest(int minute, double coolant)
        {
            var data = Run(minute, 100, speed: 0).Recording!.Value;
            var values = data.Frames[0].Values.Select(m => m with
                { Value = m.Id switch { "rpm" => 0, "load" => 0, "coolant" => coolant, _ => m.Value } }).ToArray();
            var frames = data.Frames.Select(f => f with { Values = values }).ToArray();
            return visit with { Recording = new(acquisition, data with { Frames = frames }) };
        }
        var rest = Review(AtRest(0, 94), AtRest(1, 84), AtRest(2, 85)).Findings.Single();
        check(rest.MetricId == "coolant" && rest.Hypotheses[0].Id == "stand-time" &&
            rest.Hypotheses.All(h => !h.Title.Contains("Thermostat")),
            "An engine-off comparison checks residual heat before interpreting a lower temperature");

        var doubleRun = first with { Recording = new(acquisition, template with
            { Frames = [.. first.Recording!.Value.Frames, .. Run(1, 180).Recording!.Value.Frames] }) };
        var doubleLow = lower with { Recording = new(acquisition, template with
            { Frames = [.. Run(2, 140).Recording!.Value.Frames, .. Run(3, 140).Recording!.Value.Frames] }) };
        check(Review(doubleRun, doubleLow).Findings.Count == 0,
            "Two affected maneuvers within one recording are not two recordings");
        var foreign = lower with { Recording = new(acquisition, lower.Recording!.Value with { Vehicle = "Other" }) };
        check(Review(first, foreign, lower with { Origin = VisitOrigin.Import }, visit) is
            { Incompatible: 2, WithoutData: 1, Findings.Count: 0 },
            "Source context, recorded vehicle and missing recordings remain separate");

        for (int i = 12; i <= ManeuverRecurrence.WindowSize + 1; i++)
            store.SaveVisit(Run(i, 180), i - 1);
        var recent = store.ReviewVisitManeuvers(visit.Id, null);
        check(recent.OutsideWindow == 1 && recent.Recordings[0].Revision == 2 &&
            recent.Recordings[^1].Revision == ManeuverRecurrence.WindowSize + 1,
            "The review bounds the number of loaded versions and reports older exclusions");

        string profile = store.AddVehicle("A", "Test", "unknown", 2010, "unknown").Id;
        string other = store.AddVehicle("B", "Test", "unknown", 2010, "unknown").Id;
        VisitIndex SaveImport(VisitSnapshot snapshot, string key) => store.SaveVisit(snapshot with
            { Id = Guid.NewGuid(), ProfileId = key, Origin = VisitOrigin.Import }, 0);
        SaveImport(first, profile);
        SaveImport(lower, profile);
        SaveImport(Run(3, 145, 41), other);
        var head = SaveImport(Run(2, 150, 42), profile);
        check(store.ReviewVisitManeuvers(head.Id, profile).Findings.Count == 0 &&
            store.ReviewVisitManeuvers(head.Id, profile, acrossProfile: true) is
                { Recordings.Count: 3, Findings.Count: 2, Origin: VisitOrigin.Import },
            "Profile review includes one head per assigned visit and no foreign vehicle");
        try
        {
            store.ReviewVisitManeuvers(visit.Id, null, acrossProfile: true);
            check(false, "Unassigned visits must not be joined");
        }
        catch (InvalidOperationException) { check(true, "Unassigned visits must not be joined"); }

        ManeuverCheckResultChecks.Verify(store, first, lower, Run(2, 150, 42), head, check);
        ProfileMeasurementChecks.Verify(store, first, lower, Run(2, 150, 42), check);
    }

    // Each cause can be untested, supported, contradicted or still unclear. Check every
    // mixed state, including ties and the transition to a follow-up without an open cause.
    private static void CheckRecommendations(RecurringManeuverFinding finding, Action<bool, string> check)
    {
        var original = finding.Hypotheses;
        if (original.Count is < 1 or > 5) throw new InvalidOperationException("Expected a bounded synthetic cause list.");
        int completed = 0;
        int combinations = 1 << (2 * original.Count);
        CheckOutcome?[] states = [null, CheckOutcome.Supports, CheckOutcome.Contradicts, CheckOutcome.Inconclusive];
        for (int mask = 0; mask < combinations; mask++)
        {
            var ranked = ManeuverHypothesis.RankBySupport(original.Select((cause, i) =>
                cause.WithResult(states[(mask >> (i * 2)) & 3] is { } result
                    ? new ManeuverCheckResult(result, "", DateTimeOffset.UnixEpoch) : null)));
            var example = finding with { Hypotheses = ranked };
            var next = example.Recommendation;
            var open = ranked.Where(h => h.Result == null).ToArray();
            var plan = example.Plan;
            if (plan.Total != original.Count || plan.Completed.Count != ranked.Length - open.Length ||
                plan.Remaining.FirstOrDefault()?.CauseId != next.CauseId ||
                !plan.Completed.Select(x => x.CauseId).SequenceEqual(ranked.Where(h => h.Result != null)
                    .Select(h => h.Id).Order(StringComparer.Ordinal)) ||
                !plan.Remaining.Select(x => x.CauseId).SequenceEqual(open.OrderByDescending(h => h.Id == next.CauseId).Select(h => h.Id)))
                throw new Exception($"Incorrect plan order for {finding.MetricId}, combination {mask}");
            if (open.Length == 0)
            {
                if (!(next.CauseId == null && next.Step.Contains(finding.Label) && next.Reason.Length > 0 &&
                    (!ranked.Any(h => h.Result!.Outcome == CheckOutcome.Inconclusive) || next.Title.Contains("Unklar"))))
                    throw new Exception($"Missing follow-up for {finding.MetricId}, combination {mask}");
                completed++;
                continue;
            }

            var target = open.Single(h => h.Id == next.CauseId);
            if (!(target.Rank == open[0].Rank && next.Step == target.NextCheck && next.Reason.Length > 0 &&
                example.PossibleCause == ranked[0].Title && example.NextCheck == next.Step))
                throw new Exception($"Wrong open rank for {finding.MetricId}, combination {mask}");
        }
        check(completed == (int)Math.Pow(3, original.Count),
            $"Recommendations cover all {combinations} combinations for {finding.MetricId} ({completed} final states)");
    }


    private static void VerifyRecommendations(RecurringManeuverFinding mixed, RecurringManeuverFinding changed,
        RecurringManeuverFinding isolated, Action<bool, string> check)
    {
        static RecurringManeuverFinding Apply(RecurringManeuverFinding finding, string id, CheckOutcome outcome) =>
            finding with
            {
                Hypotheses = ManeuverHypothesis.RankBySupport(finding.Hypotheses.Select(h => h.Id == id
                    ? h.WithResult(new ManeuverCheckResult(outcome, "", DateTimeOffset.UnixEpoch)) : h))
            };

        var supported = Apply(mixed, "air-path", CheckOutcome.Supports);
        var rejected = Apply(mixed, "air-path", CheckOutcome.Contradicts);
        check(supported.Hypotheses[0].Id == "air-path" && supported.Recommendation.CauseId == "reference" &&
            supported.NextCheck == supported.Hypotheses.Single(h => h.Id == "reference").NextCheck &&
            rejected.Recommendation.CauseId == "conditions" && supported.Recommendation.Reason.Contains("gestützt"),
            "Support prompts a reference cross-check while counterevidence favors a different untested peer");
        check(supported.Plan.Remaining[0].CauseId == "reference" && rejected.Plan.Remaining[0].CauseId == "conditions" &&
            supported.Plan.Completed.Single().Outcome == CheckOutcome.Supports &&
            rejected.Plan.Completed.Single().Outcome == CheckOutcome.Contradicts,
            "The same first check branches into different plans depending on its outcome");
        check(Apply(changed, "air-control", CheckOutcome.Supports).Recommendation.CauseId == "conditions" &&
            isolated.Recommendation.CauseId == isolated.Hypotheses[0].Id && isolated.Recommendation.Reason.Contains("Rang 1"),
            "Changed conditions retain priority and initial ties preserve the existing order");
        var unclear = Apply(isolated, "air-control", CheckOutcome.Inconclusive);
        check(unclear.Recommendation.CauseId == "reference" &&
            Apply(unclear, "reference", CheckOutcome.Contradicts).Recommendation.CauseId == "measurement",
            "An inconclusive check defers to the best open rank, preferring independent measurement in a tie");

        foreach (var result in Enum.GetValues<CheckOutcome>())
        {
            var current = mixed;
            for (int step = 1; step <= mixed.Hypotheses.Count; step++)
            {
                var next = current.Recommendation;
                var target = current.Hypotheses.Single(h => h.Id == next.CauseId);
                check(target.Result == null && target.Rank == current.Hypotheses.First(h => h.Result == null).Rank &&
                    next.Step == target.NextCheck && next.Reason.Length > 0,
                    $"A {result} sequence recommends an unchecked cause at the best remaining rank");
                var plan = current.Plan;
                check(plan.Suggestion?.CauseId == target.Id && plan.Suggestion.Reason.Length > 0 &&
                    plan.Suggestion.Evidence.Length > 0 && plan.Total == mixed.Hypotheses.Count && plan.CurrentStep == step &&
                    plan.Remaining[0].CauseId == target.Id && plan.Remaining[0].Step == next.Step &&
                    plan.Remaining.All(s => s.Outcome == null) && plan.Completed.All(s => s.Outcome == result) &&
                    plan.Completed.Concat(plan.Remaining).Select(s => s.CauseId).Distinct().Count() == plan.Total,
                    $"Plan step {step} separates {result} checks from the remaining work");
                current = Apply(current, target.Id, result);
            }
            check(current.Plan is { CurrentStep: null, Remaining.Count: 0, Suggestion: null } &&
                current.Plan.Completed.Count == mixed.Hypotheses.Count, $"A completed {result} plan has no next cause");
            var followUp = current.Recommendation;
            check(followUp.CauseId == null && followUp.Step.Contains(mixed.Label) &&
                current.Hypotheses.All(h => h.NextCheck != followUp.Step) && followUp.Title.Contains(result switch
                {
                    CheckOutcome.Supports => "gegenprüfen",
                    CheckOutcome.Contradicts => "Vergleichsgrundlage",
                    _ => "Unklaren Befund"
                }), $"All {result} checks lead to a distinct request for new evidence");
        }
    }
}
