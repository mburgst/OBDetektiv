using OBDetektiv.Core;
using OBDetektiv.History;

internal static class ManeuverRecurrenceChecks
{
    internal static void Run(Action<bool, string> check)
    {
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
    }
}
