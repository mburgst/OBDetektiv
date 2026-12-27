using OBDetektiv.Core;

internal static class ManeuverComparisonChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var start = DateTimeOffset.UnixEpoch;
        var visit = new VisitSnapshot(Guid.NewGuid(), null, start, VisitOrigin.Example, "Demo", "", "", "", "",
            null, "", null, null, null, null);
        var demo = Telemetry.MakeDemo(1) with { Source = ElmLive.SimulationSource };
        TelemetryFrame Sample(int second, double speed, double rpm = 2000, double? load = 40,
            double coolant = 88, double? map = 120)
        {
            double? Value(Measurement m) => m.Id switch
            {
                "speed" => speed, "rpm" => rpm, "load" => load, "coolant" => coolant, "map" => map, _ => m.Value
            };
            return new(start.AddSeconds(second), demo.Frames[0].Values.Select(m => m with
                { Value = Value(m), Quality = Value(m) == null ? "no-response" : "ok" }).ToArray());
        }
        TelemetryFrame[] Run(int time, int speed, int step = 0, int rpm = 2000, int load = 40, int coolant = 88,
            int map = 120, int interval = 1) => Enumerable.Range(0, 8 / interval + 1)
                .Select(i => Sample(time + interval * i, speed + step * interval * i, rpm, load, coolant, map)).ToArray();
        VisitSnapshot Save(TelemetryFrame[] frames) => VisitCodec.Decode(VisitCodec.Encode(
            visit with { Recording = new(Guid.NewGuid(), demo with { Frames = frames }) }));
        ManeuverComparison Compare(TelemetryFrame[] a, TelemetryFrame[] b) =>
            VisitComparison.Inspect(Save(a), Save(b)).Maneuvers!;

        var idle = Run(0, 0, rpm: 800, load: 20);
        var acceleration = Run(20, 40, 5, load: 80);
        var steady = Run(40, 80);
        var slowing = Run(60, 80, -5, load: 15);
        var left = Save([.. idle, .. acceleration, .. steady, .. slowing]);
        var right = Save([.. Run(3600, 80), .. Run(3620, 40, 5, load: 82, map: 150, interval: 2), .. Run(3640, 0, rpm: 805, load: 21)]);
        var comparison = VisitComparison.Inspect(left, right, VisitTimeBasis.Utc);
        var report = comparison.Maneuvers!;
        check(comparison.Alignments.Single().Matched == 0 && report is { Matched: 3, OnlyBefore: 1, OnlyAfter: 0 } &&
            report.Sections.Select(s => s.Before!.Motion).SequenceEqual(
                [DrivingMotion.Idle, DrivingMotion.Accelerating, DrivingMotion.Steady, DrivingMotion.Slowing]),
            "Maneuvers match across clock shifts, reordered sections and different sampling rates");
        var pair = report.Sections[1];
        check(pair.Before is { FirstFrame: 10, LastFrame: 18, FrameCount: 9, Seconds: 8 } &&
            pair.After is { FirstFrame: 10, LastFrame: 14, FrameCount: 5, Seconds: 8 } &&
            pair.After.Start == start.AddSeconds(3620) && pair.Metrics.Single(m => m.Id == "map") is
            { Unit: "kPa", Before.Mean: 120, After.Mean: 150, Difference: 30 },
            "Original frame ranges, timestamps, means and signed changes survive the comparison");
        check(pair.Metrics.Single(m => m.Id == "voltage").Difference == 0,
            "Equal constant readings stay equal at different sampling rates");
        check(report is { AbnormalPairs: 1, NoticeOnlyPairs: 0 } && pair.AbnormalCount == 1 &&
            pair.Metrics.Single(m => m.Id == "map").Assessment is
                { Level: FindingLevel.Abnormal, Threshold: 20, MedianDifference: 30, NextCheck.Length: > 0 } &&
            report.Sections[0].Metrics.Single(m => m.Id == "voltage").Assessment?.Level == FindingLevel.Normal,
            "Matched pressure shifts include a threshold, median evidence and a next check");
        check(report.Sections[^1].Metrics.All(m => m.Assessment == null),
            "No diagnostic rating for a single recording segment");
        check(report.Sections[^1].Metrics.All(m => m.After == null && m.Difference == null) &&
            VisitComparison.Inspect(right, left).Maneuvers is { Matched: 3, OnlyAfter: 1 },
            "An unmatched deceleration retains its evidence without a fabricated change");
        check(Compare(idle, Run(0, 0, rpm: 0, load: 0)).Matched == 0 &&
            Compare(idle, Run(0, 0, rpm: 1800, load: 20)).Matched == 0 &&
            Compare(acceleration, slowing).Matched == 0, "Stationary, idle, raised rpm and motion direction stay distinct");
        check(Compare(steady, Run(0, 80, coolant: 79)).Matched == 0 &&
            Compare(steady, Run(0, 80, load: 80)).Matched == 0 &&
            Compare(steady, Run(0, 80, rpm: 2251)).Matched == 0 &&
            Compare(steady, Run(0, 91)).Matched == 0, "Temperature, load, rpm and speed constrain similarity");
        check(Compare(steady, Run(0, 90, rpm: 2250, load: 50, coolant: 98)).Matched == 1,
            "Comparison windows include their exact limits");
        check(Compare(steady, steady[..5]).Matched == 1 && Compare(steady, steady[..4]).Matched == 0 &&
            Compare(steady, Run(0, 80, load: 51)).Matched == 0 && Compare(steady, Run(0, 80, coolant: 99)).Matched == 0,
            "Duration, engine load and coolant windows reject dissimilar runs within the same bands");
        var transition = Compare([Sample(0, 10), Sample(1, 13), Sample(2, 16), Sample(3, 13), Sample(4, 10)], steady);
        check(transition.Sections[0].Before is { Motion: DrivingMotion.Accelerating, LastFrame: 3 } &&
            transition.Sections[1].Before is { Motion: DrivingMotion.Slowing, FirstFrame: 3 },
            "A reversal separates the maneuvers at the original turning point");

        var jitter = Enumerable.Range(0, 9).Select(i => Sample(i, 80 + i % 2)).ToArray();
        check(Compare(steady, jitter).Sections.Single() is { Paired: true, After: { Motion: DrivingMotion.Steady, FrameCount: 9 } },
            "Whole-km/h jitter preserves a steady section and its original frames");
        var stair = Enumerable.Range(0, 17).Select(i => Sample(0, 40 + i / 2) with
            { CapturedAt = start.AddMilliseconds(500 * i) }).ToArray();
        var climb = Compare(Run(0, 40, 1), stair).Sections.Single();
        check(climb.Paired && climb.After is { Motion: DrivingMotion.Accelerating, FirstFrame: 2, LastFrame: 17 } &&
            climb.Metrics.Single(m => m.Id == "speed").After?.Mean == 44,
            "Repeated speed readings within a rising trend do not fragment the run or replace actual speeds");
        check(Compare(acceleration, [Sample(0, 40), Sample(1, 45), Sample(3, 45), Sample(4, 50)]).OnlyAfter == 0,
            "A two-second plateau separates short changes that do not qualify on their own");

        var repeated = Compare([.. steady, .. Run(100, 80)], [.. Run(0, 85), .. Run(60, 80)]);
        check(repeated.Matched == 2 && repeated.Sections[0].After!.FirstFrame == 10 &&
            repeated.Sections[1].After!.FirstFrame == 1 && Compare([.. steady, .. Run(100, 80)], steady).OnlyBefore == 1,
            "Closest unused section wins and no candidate is reused");
        var missing = Compare(steady, [Sample(0, 80), Sample(1, 80, load: null), Sample(2, 80)]);
        check(missing is { Matched: 0, UnknownAfter: 1, OnlyAfter: 0 } &&
            Compare(steady, [Sample(0, 80), Sample(1, 80), Sample(20, 80)]).Matched == 0 &&
            Compare(steady, [Sample(0, 80), Sample(1, 80), Sample(1, 80)]).Matched == 0,
            "Missing context, gaps and duplicate timestamps cannot make a sustained maneuver");
        var incomplete = Compare(steady, [.. Run(0, 80)[..8], Sample(8, 80, map: null)]);
        check(incomplete.Sections.Single().Metrics.Single(m => m.Id == "map") is
            { After: { Valid: 8, Total: 9, Mean: null, Median: null } reading, Difference: null,
              Assessment.Level: FindingLevel.NotAssessable } && reading.Qualities.Contains("no-response"),
            "A missing outcome stays missing and cannot bias the delta");
        var optional = ObdMode01.Find("oil")!;
        var oil = new Measurement(optional.Key, optional.Label, optional.Unit, 90, "ok");
        var partial = steady.Select((f, i) => i == 0 ? f : f with { Values = [.. f.Values, oil] }).ToArray();
        check(Compare(steady, partial).Sections.Single().Metrics.Single(m => m.Id == "oil") is
            { Before: { Present: false, Absent: 9 }, After: { Valid: 8, Absent: 1, Mean: null }, Difference: null },
            "An absent optional channel is distinct from a reading without a response");
        var other = right.Recording!;
        var foreign = right with { Recording = other with { Value = other.Value with { Vehicle = "Other" } } };
        check(VisitComparison.Inspect(left, foreign).Maneuvers is { Compatible: false, Sections.Count: 0, UnknownBefore: null } &&
            VisitComparison.Inspect(left, right with { Vehicle = "Other" }).Maneuvers is { Compatible: false, Sections.Count: 0 } &&
            VisitComparison.Inspect(left, visit).Maneuvers == null, "No cross-vehicle or single-recording matches");

        ManeuverMetric Metric(TelemetryFrame[] a, TelemetryFrame[] b, string id) =>
            Compare(a, b).Sections.Single().Metrics.Single(m => m.Id == id);
        TelemetryFrame[] With(TelemetryFrame[] frames, string id, double value) => frames.Select(f => f with
        {
            Values = f.Values.Select(m => m.Id == id ? m with { Value = value } : m).ToArray()
        }).ToArray();

        // Include all optional PIDs on an otherwise unchanged steady section. Out-of-range
        // samples remain visible but may not turn a raw delta into diagnostic evidence.
        TelemetryFrame[] Extended(string id, double value)
        {
            var pid = ObdMode01.Find(id)!;
            return steady.Select(f => f with
            {
                Values = [.. f.Values.Where(m => m.Id != id), new Measurement(id, pid.Label, pid.Unit, value, "ok")]
            }).ToArray();
        }
        foreach (var (id, minimum, maximum) in new (string, double, double)[]
        {
            ("map",0,255), ("baro",0,255), ("iat",-40,215), ("ambient",-40,215), ("oil",-40,215),
            ("maf",0,655.35), ("voltage",0,65.535), ("rail",0,6553.5), ("fuel-rate",0,3276.75),
            ("egr-cmd",0,100), ("egr-error",-100,99.21875), ("stft1",-100,99.21875),
            ("stft2",-100,99.21875), ("ltft1",-100,99.21875), ("ltft2",-100,99.21875)
        })
        {
            var low = Extended(id, minimum);
            var high = Extended(id, maximum);
            var limits = Metric(low, high, id);
            check(limits.Before?.Median == minimum && limits.After?.Median == maximum &&
                limits.Assessment?.Level is FindingLevel.Abnormal or FindingLevel.Notice,
                $"Maneuver comparison accepts both representable ends of {id}");
            var tooLow = Metric(Extended(id, minimum - 1), high, id);
            var tooHigh = Metric(low, Extended(id, maximum == 99.21875 ? 100 : maximum + 1), id);
            check(tooLow is { Before.Median: null, Difference: not null, Assessment.Level: FindingLevel.NotAssessable } &&
                tooHigh is { After.Median: null, Difference: not null, Assessment.Level: FindingLevel.NotAssessable },
                $"Maneuver comparison does not assess an out-of-range {id} on either side");
        }
        foreach (var (id, minimum, maximum) in new (string, double, double)[]
        {
            ("rpm",0,16383.75), ("speed",0,255), ("coolant",-40,215), ("load",0,100)
        })
        {
            foreach (var value in new[] { minimum - 1, maximum + 1 })
                check(Compare(steady, With(steady, id, value)) is { Matched: 0, OnlyAfter: 0, UnknownAfter: 9 },
                    $"Unusable motion context {id} = {value} cannot produce a segment");
        }
        var stopped = Run(0, 0, rpm: 0, load: 0);
        check(Metric(stopped, Run(0, 0, rpm: 0, load: 0, map: 125), "map").Assessment is
            { Threshold: 5, Level: FindingLevel.Abnormal } &&
            Metric(stopped, stopped, "rpm").Assessment?.Level == FindingLevel.NotAssessable &&
            Metric(stopped, stopped, "maf").Assessment?.Level == FindingLevel.NotAssessable,
            "Stopped engine has its own pressure threshold and no running rpm or air rule");
        foreach (var step in new[] { -5, 0, 5 })
            check(Metric(Run(0, 80, step, load: 85), Run(0, 80, step, load: 85, map: 137), "map")
                .Assessment?.Threshold == (step < 0 ? 15 : 20), $"High load pressure context with speed slope {step}");
        foreach (int lowValue in new[] { 95, 50 })
        {
            var split = steady.Select((f, i) => Sample(i, 80, map: i < 5 ? 140 : lowValue)).ToArray();
            check(Metric(steady, split, "map").Assessment is { Level: FindingLevel.Notice, MedianDifference: 20 },
                $"Median alone cannot support a pressure shift when remaining samples read {lowValue}");
        }

        var spike = Compare(steady, [.. steady[..8], Sample(48, 80, map: 255)]);
        check(spike is { AbnormalPairs: 0, NoticeOnlyPairs: 1 } &&
            spike.Sections.Single().Metrics.Single(m => m.Id == "map").Assessment is
                { Level: FindingLevel.Notice, MedianDifference: 0 },
            "One pressure spike can trigger a review but cannot establish a typical shift");
        check(Metric(steady, Run(0, 80, map: 135), "map").Assessment?.Level == FindingLevel.Abnormal &&
            Metric(steady, Run(0, 80, map: 134), "map").Assessment?.Level == FindingLevel.Normal &&
            Metric(acceleration, Run(0, 40, 5, load: 80, map: 135), "map").Assessment?.Level == FindingLevel.Normal,
            "Pressure thresholds are inclusive and use the actual operating state");
        check(Metric(steady, Run(0, 80, load: 48), "load").Assessment?.Level == FindingLevel.Notice &&
            Metric(steady, Run(0, 80, rpm: 2200), "rpm").Assessment?.Level == FindingLevel.Notice &&
            Metric(idle, Run(0, 0, rpm: 900, load: 20), "rpm").Assessment?.Level == FindingLevel.Abnormal,
            "Load and driving rpm are context, idle rpm has its own diagnostic rule");
        check(Metric(steady, Run(0, 80, map: -1), "map") is
            { Difference: -121, Assessment.Level: FindingLevel.NotAssessable },
            "Out-of-range input remains visible without a diagnostic conclusion");

        var baseAir = With(steady, "maf", 45);
        var moreAir = With(Run(0, 80, map: 150), "maf", 55);
        var forward = Metric(baseAir, moreAir, "maf").Assessment!;
        var reverse = Metric(moreAir, baseAir, "maf").Assessment!;
        check(forward is { Level: FindingLevel.Abnormal, Threshold: 10, MedianDifference: 10 } &&
            reverse is { Level: FindingLevel.Abnormal, Threshold: 10, MedianDifference: -10 } &&
            Metric(baseAir, With(steady, "maf", 54), "maf").Assessment?.Level == FindingLevel.Normal &&
            Metric(With(steady, "maf", 0), With(steady, "maf", 2), "maf").Assessment?.Level == FindingLevel.Normal,
            "Relative screening thresholds are symmetric and retain an absolute floor around zero");
        check(Metric(baseAir, moreAir, "map").Assessment!.Interpretation.Contains("dieselbe Richtung") &&
            Metric(baseAir, With(moreAir, "maf", 30), "map").Assessment!.Interpretation.Contains("gegenläufig") &&
            !Metric(baseAir, With(moreAir, "maf", 45), "map").Assessment!.Interpretation.Contains("Luftmasse"),
            "Pressure interpretation distinguishes corroborating, conflicting and inconclusive airflow");
        // Use genuinely disjoint recording windows. Each candidate is compared with the same reference.
        ManeuverRecurrence Repeated(TelemetryFrame[] baseline, params TelemetryFrame[][] series)
        {
            var versions = series.Prepend(baseline).Select((frames, i) =>
                ((long)i + 1, Save(frames.Select(f => f with { CapturedAt = f.CapturedAt.AddHours(i) }).ToArray())));
            return ManeuverRecurrence.Analyze(visit, false, 0, versions);
        }
        void Reason(string id, TelemetryFrame[] a, TelemetryFrame[] b, double expected)
        {
            var result = Repeated(a, b, b);
            var finding = result.Findings.SingleOrDefault(f => f.MetricId == id);
            check(finding is { Assessed: 2, Hits.Count: 2, Opposite: 0 } &&
                finding.Higher == (expected > 0) && finding.Hits.Select(h => h.Recording).SequenceEqual([2, 3]) &&
                finding.Hits.All(h => Math.Abs(h.Difference - expected) < 1e-8 &&
                    h.MedianDifference == expected && h.Threshold <= Math.Abs(expected)) &&
                !string.IsNullOrWhiteSpace(finding.PossibleCause) && !string.IsNullOrWhiteSpace(finding.Counterevidence) &&
                !string.IsNullOrWhiteSpace(finding.NextCheck),
                $"Repeated {id} needs two independent changes of {expected} and an explanation with a next check");
        }
        Reason("map", stopped, With(stopped, "map", 130), 10);
        Reason("map", Run(0, 80, load: 85), Run(0, 80, load: 85, map: 150), 30);
        Reason("voltage", With(stopped, "voltage", 12), With(stopped, "voltage", 13), 1);
        Reason("voltage", With(steady, "voltage", 13), With(steady, "voltage", 14), 1);
        Reason("coolant", With(steady, "coolant", 96), steady, -8);
        Reason("coolant", steady, With(steady, "coolant", 97), 9);
        Reason("rpm", idle, With(idle, "rpm", 930), 130);
        foreach (var (id, from, to) in new (string, double, double)[]
        {
            ("iat", 30, 45), ("oil", 90, 75),
            ("fuel-rate", 2, 4), ("rail", 200, 300),
            ("egr-error", 5, -10), ("stft1", 0, 12),
            ("stft2", 12, 0), ("ltft1", 12, -1), ("ltft2", 0, 12)
        })
            Reason(id, Extended(id, from), Extended(id, to), to - from);
        var lower = With(steady, "map", 90);
        var higher = With(steady, "map", 150);
        var directions = Repeated(steady, lower, higher, steady, lower, higher, steady).Findings;
        check(directions.Count == 2 && directions.Select(f => f.Higher).Distinct().Count() == 2 &&
            directions.All(f => f is { Opposite: 2, BelowThreshold: 2, Assessed: 6 } &&
                f.Counterevidence.Contains("2 Vergleichen")), "Repeated deviations in opposite directions stay separate");
        var context = Repeated(steady, With(higher, "load", 49), With(higher, "load", 49));
        check(context.Findings.SingleOrDefault(f => f.MetricId == "map") is { } contextual &&
            contextual.Hits.All(h => h.ContextChanged) && contextual.PossibleCause.Contains("Betriebs-"),
            "Recurring pressure change is qualified by different load");

        // Invalid ownership is a contract error. Valid but unusable recordings are counted separately.
        foreach (var otherVisit in new[] { visit with { ProfileId = Guid.NewGuid().ToString("N") },
            visit with { Id = Guid.NewGuid() }, visit with { Started = visit.Started.AddSeconds(1) } })
        {
            try
            {
                ManeuverRecurrence.Analyze(visit, false, 0, [(1L, otherVisit)]);
                check(false, "Mismatched visit accepted as a revision");
            }
            catch (InvalidDataException) { check(true, "Reject a changed profile, visit or start time"); }
        }
        try
        {
            ManeuverRecurrence.Analyze(visit, true, 0, []);
            check(false, "Unassigned anchor accepted for profile comparison");
        }
        catch (InvalidOperationException) { check(true, "An unassigned anchor has no profile-wide comparison"); }
        check(Repeated(steady, steady[..2]) is { WithoutData: 1, Recordings.Count: 1, Findings.Count: 0 },
            "A distinct but too short recording stays visible as unusable");
        foreach (var absentKey in new[] { "speed", "rpm", "load", "coolant" })
        {
            var gap = steady.Select(f => f with { Values = f.Values.Select(m => m.Id == absentKey
                ? m with { Value = null, Quality = "no-response" } : m).ToArray() }).ToArray();
            check(Compare(steady, gap) is { Matched: 0, UnknownAfter: 9 },
                $"A missing {absentKey} cannot establish a maneuver");
        }
        foreach (var (a, b) in new[] { (0d, 0.5d), (0.5d, 0d) })
        {
            var creeping = Enumerable.Range(0, 9).Select(i => Sample(i, i % 2 == 0 ? a : b)).ToArray();
            check(Compare(steady, creeping) is { Matched: 0, OnlyAfter: 0 },
                "Alternating standstill and creeping cannot establish steady travel");
        }
        var cyclingLoad = idle.Select((f, i) => Sample(i, 0, 800, i % 2 == 0 ? 10 : 80)).ToArray();
        check(Compare(idle, cyclingLoad) is { Matched: 0, OnlyAfter: 0 },
            "Repeated load band changes do not form one idle section");
        var highLoadDeceleration = Run(0, 80, -5, load: 85);
        Reason("map", highLoadDeceleration, With(highLoadDeceleration, "map", 140), 20);
        Reason("maf", With(steady, "maf", 20), With(steady, "maf", 40), 20);

        var even = new[] { Sample(0, 80, map: 81), Sample(2, 80, map: 115), Sample(4, 80, map: 125), Sample(6, 80, map: 159) };
        check(Metric(steady, even, "map") is { After.Median: 120, Assessment.Level: FindingLevel.Normal },
            "Even-length segments use the midpoint of the two central readings");
    }
}
