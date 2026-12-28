namespace OBDetektiv.Core;

public enum VisitTimeBasis { Elapsed, Utc, Position }

public sealed record VisitTimeAlignment(string Series, VisitTimeBasis Basis, int Matched, int OnlyBefore,
    int OnlyAfter, double? ToleranceSeconds, double? MaxDifferenceSeconds, bool Incompatible);

internal readonly record struct SamplePair(int? Before, int? After, bool Timed = true)
{
    public bool IsTimePair => Timed && Before.HasValue && After.HasValue;
    public string Label => !Timed || Before == After
        ? Number(Before ?? After) : $"{Number(Before)} ↔ {Number(After)}";

    private static string Number(int? index) => index is int i ? (i + 1).ToString() : "–";

    public static IEnumerable<SamplePair> ByPosition(int before, int after)
    {
        for (int i = 0; i < Math.Max(before, after); i++)
            yield return new(i < before ? i : null, i < after ? i : null, Timed: false);
    }
}

// Both inputs are ordered by the visit validator. Work in ticks so an exact tie stays exact.
internal static class VisitTimeMatcher
{
    public static (VisitTimeAlignment Info, IReadOnlyList<SamplePair> Pairs) Match(
        string series, long[] before, long[] after, VisitTimeBasis basis, bool compatible)
    {
        if (!compatible || basis == VisitTimeBasis.Position)
        {
            int common = Math.Min(before.Length, after.Length);
            return (new(series, VisitTimeBasis.Position, common, before.Length - common, after.Length - common,
                null, null, !compatible), SamplePair.ByPosition(before.Length, after.Length).ToArray());
        }

        long tolerance = Math.Min(Interval(before), Interval(after)) / 2;
        var pairs = new List<SamplePair>(Math.Max(before.Length, after.Length));
        int i = 0, j = 0, matched = 0;
        int nextBefore = 0, nextAfter = 0;
        long maxDifference = 0;
        while (i < before.Length && j < after.Length)
        {
            // Advance past each group of duplicate timestamps only once.
            if (i == nextBefore) nextBefore = NextDistinct(before, i);
            if (j == nextAfter) nextAfter = NextDistinct(after, j);
            long delta = before[i] - after[j];
            if (delta < 0 && (-delta > tolerance || CloserNext(before, nextBefore, after[j], -delta)))
            {
                while (i < nextBefore) pairs.Add(new(i++, null));
            }
            else if (delta > 0 && (delta > tolerance || CloserNext(after, nextAfter, before[i], delta)))
            {
                while (j < nextAfter) pairs.Add(new(null, j++));
            }
            else
            {
                pairs.Add(new(i++, j++));
                maxDifference = Math.Max(maxDifference, Math.Abs(delta));
                matched++;
            }
        }
        while (i < before.Length) pairs.Add(new(i++, null));
        while (j < after.Length) pairs.Add(new(null, j++));

        var info = new VisitTimeAlignment(series, basis, matched, before.Length - matched, after.Length - matched,
            TimeSpan.FromTicks(tolerance).TotalSeconds, matched == 0 ? null : TimeSpan.FromTicks(maxDifference).TotalSeconds, false);
        return (info, pairs);
    }

    private static int NextDistinct(long[] times, int index)
    {
        int next = index + 1;
        while (next < times.Length && times[next] == times[index]) next++;
        return next;
    }

    // Prefer a closer timestamp, retaining the earlier sample and stored order on ties.
    private static bool CloserNext(long[] times, int next, long target, long distance) =>
        next < times.Length && Math.Abs(times[next] - target) < distance;

    // The lower median ignores duplicates and limits the influence of a long interruption.
    // Without a measurable interval on either side, only exact times can match.
    private static long Interval(long[] times)
    {
        var gaps = new List<long>();
        for (int i = 1; i < times.Length; i++)
            if (times[i] > times[i - 1]) gaps.Add(times[i] - times[i - 1]);
        gaps.Sort();
        return gaps.Count == 0 ? 0 : gaps[(gaps.Count - 1) / 2];
    }
}
