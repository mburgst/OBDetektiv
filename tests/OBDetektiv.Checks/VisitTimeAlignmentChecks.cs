using OBDetektiv.Core;

internal static class VisitTimeAlignmentChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var start = DateTimeOffset.UnixEpoch;
        var visit = new VisitSnapshot(Guid.NewGuid(), null, start, VisitOrigin.Example, "Demo", "", "", "", "",
            null, "", null, null, null, null);
        var run = Guid.NewGuid();
        var demo = Telemetry.MakeDemo(1);
        VisitSnapshot Series(int delay, params int[] milliseconds)
        {
            var frames = milliseconds.Select(ms => Telemetry.DemoFrame(ms / 1000d) with
                { CapturedAt = start.AddSeconds(delay).AddMilliseconds(ms) }).ToArray();
            return visit with { Recording = new(run, demo with { Frames = frames }) };
        }

        var fast = Series(0, 0, 1000, 2000, 3000, 4000);
        var slow = Series(60, 0, 2000, 4000);
        var elapsed = VisitComparison.Inspect(fast, slow);
        check(elapsed.Alignments is [{ Basis: VisitTimeBasis.Elapsed, Matched: 3, OnlyBefore: 2, OnlyAfter: 0,
            ToleranceSeconds: 0.5, MaxDifferenceSeconds: 0 }] && elapsed.Summary.Any(c => c.Field == "Messbeginn"),
            "Different starts and intervals align by elapsed time without changing the saved start times");
        var extra = elapsed.SeriesDetails.Page(1, "Drehzahl");
        check(extra.Rows is [{ Field: "Messrahmen 2 ↔ – · Drehzahl (rpm)" }, { Field: "Messrahmen 4 ↔ – · Drehzahl (rpm)" }] &&
            extra.Rows.All(r => r.After == "Rahmen nicht vorhanden") && elapsed.SeriesDetails.Count == 2 * ObdMode01.Pids.Count,
            "Unmatched samples remain accessible without duplication or interpolation");
        var backwards = VisitComparison.Inspect(slow, fast);
        check(backwards.Alignments is [{ Matched: 3, OnlyBefore: 0, OnlyAfter: 2 }] &&
            backwards.SeriesDetails.Page(1, "Drehzahl").Rows.Select(r => r.After).SequenceEqual(extra.Rows.Select(r => r.Before)),
            "Swapping recordings preserves time matches and swaps every unmatched value");
        var utc = VisitComparison.Inspect(fast, slow, VisitTimeBasis.Utc);
        check(utc.Alignments is [{ Matched: 0, OnlyBefore: 5, OnlyAfter: 3, MaxDifferenceSeconds: null }] &&
            utc.SeriesDetails.Count == 8 * ObdMode01.Pids.Count, "UTC does not pair disjoint captures");
        var overlap = VisitComparison.Inspect(fast, Series(2, 0, 1000, 2000), VisitTimeBasis.Utc);
        check(overlap.Alignments is [{ Matched: 3, OnlyBefore: 2 }] &&
            overlap.SeriesDetails.Page(1, "Drehzahl").Rows[2].Field.Contains("3 ↔ 1"), "UTC aligns the overlap of staggered starts");
        var positional = VisitComparison.Inspect(fast, slow, VisitTimeBasis.Position);
        check(positional.Alignments is [{ Basis: VisitTimeBasis.Position, ToleranceSeconds: null }] &&
            positional.SeriesDetails.Page(1, "Rahmenzeit").Total == 3, "Position mode retains the original timestamps");

        var drift = VisitComparison.Inspect(fast, Series(2, 0, 1200, 2000, 3000, 4000));
        check(drift.Alignments is [{ Matched: 5, MaxDifferenceSeconds: 0.2 }] &&
            drift.SeriesDetails.Page(1, "Rahmenzeit").Rows is [{ Field: "Messrahmen 2 · Zeit" }],
            "The original frame times and the residual timing difference remain visible");
        var paired = VisitComparison.Inspect(fast, Series(90, 0, 2100, 4000)).SeriesDetails;
        check(paired.Page(1, "Drehzahl", pairedOnly: true).Rows is [{ Field: "Messrahmen 3 ↔ 2 · Drehzahl (rpm)" }] &&
            paired.Page(1, "Drehzahl").Total == 3 && elapsed.SeriesDetails.Page(1, "Drehzahl", pairedOnly: true).Total == 0,
            "The pair filter hides only unmatched frames and can show an empty channel without losing the full list");
        var gap = VisitComparison.Inspect(fast, Series(0, 0, 1000, 4000));
        check(gap.Alignments is [{ Matched: 3, OnlyBefore: 2 }] && gap.SeriesDetails.Page(1, "Drehzahl").Total == 2,
            "A pause does not shift later samples by index");
        var duplicates = VisitComparison.Inspect(Series(0, 0, 1000, 1000, 2000), Series(3, 0, 1000, 2000));
        check(duplicates.Alignments is [{ Matched: 3, OnlyBefore: 1 }] &&
            duplicates.SeriesDetails.Page(1, "Drehzahl").Rows.Single().Field.Contains("3 ↔ –"),
            "Duplicate timestamps retain their stored order and identity");
        var closer = VisitComparison.Inspect(Series(0, 0, 900, 1000, 2000, 3000), Series(0, 0, 1000, 2000, 3000));
        check(closer.SeriesDetails.Page(1, "Drehzahl").Rows.Single().Field.Contains("2 ↔ –"),
            "A closer following frame wins over an earlier candidate inside the tolerance");
        var tie = VisitComparison.Inspect(fast, Series(0, 0, 1500, 3000));
        check(tie.SeriesDetails.Page(1, "Drehzahl").Rows[0].Field == "Messrahmen 2 · Drehzahl (rpm)",
            "At equal distance the earlier frame wins deterministically");
        check(VisitComparison.Inspect(Series(0, 0), Series(1, 0), VisitTimeBasis.Utc).Alignments is
            [{ Matched: 0, ToleranceSeconds: 0 }], "Single samples require exact times without a measurable cadence");

        var other = slow.Recording!;
        var incompatible = slow with { Recording = other with { Value = other.Value with { Vehicle = "Other" } } };
        check(VisitComparison.Inspect(fast, incompatible).Alignments is [{ Basis: VisitTimeBasis.Position, Incompatible: true }],
            "Different recorded vehicle labels cannot silently align");
        VisitSnapshot Response(int delay, int lag)
        {
            var frame = demo.Frames[0] with { CapturedAt = start.AddSeconds(delay) };
            var values = frame.Values.Select(m => m with { Quality = "ok", ReceivedUtc = frame.CapturedAt.AddMilliseconds(-lag) }).ToArray();
            var recording = demo with { Source = ElmLive.Source, Frames = [frame with { Values = values }] };
            return visit with { Origin = VisitOrigin.Experimental, Recording = new(run, recording) };
        }
        var moved = VisitComparison.Inspect(Response(0, 100), Response(60, 100));
        check(moved.Summary is [{ Field: "Messbeginn" }] && moved.SeriesDetails.Count == 0 &&
            VisitComparison.Inspect(Response(0, 100), Response(60, 120)).SeriesDetails.Count == ObdMode01.Pids.Count,
            "A common clock shift is shown once while changed response timings remain visible");

        VisitSnapshot Battery(params int[] seconds) => visit with
        {
            Battery = new(run, new VisitBattery(ElmBatteryTest.SimulationSource, "ok", "", null,
                seconds.Select(t => new BatteryPoint(t, 12 + t / 10d)).ToArray()))
        };
        var curve = VisitComparison.Inspect(Battery(0, 1, 2, 3, 4), Battery(2, 4), VisitTimeBasis.Utc);
        check(curve.Alignments is [{ Basis: VisitTimeBasis.Elapsed, Matched: 2, OnlyBefore: 3 }] &&
            curve.SeriesDetails.Count == 3, "Battery comparisons respect seconds from test start even after a missing first sample");
    }
}
