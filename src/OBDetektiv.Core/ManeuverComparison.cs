namespace OBDetektiv.Core;

public sealed record ManeuverValue(double? Mean, int Valid, int Total, int Absent, string[] Qualities)
{
    public bool Present => Absent < Total;
    public double? Median { get; init; }
}

public sealed record ManeuverMetric(string Id, string Label, string Unit, ManeuverValue? Before, ManeuverValue? After)
{
    internal (ManeuverValue Before, ManeuverValue After, double Delta)? Comparison =>
        Before?.Mean is double left && After?.Mean is double right && double.IsFinite(right - left)
            ? (Before, After, right - left) : null;

    public double? Difference => Comparison?.Delta;
    public ManeuverAssessment? Assessment { get; init; }
    internal FindingLevel? Level => Assessment?.Level;
}

public sealed record ManeuverMatch(ManeuverSection? Before, ManeuverSection? After, IReadOnlyList<ManeuverMetric> Metrics)
{
    public bool Paired => Before != null && After != null;
    public int AbnormalCount => Metrics.Count(m => m.Level == FindingLevel.Abnormal);
    public int NoticeCount => Metrics.Count(m => m.Level == FindingLevel.Notice);
    public int UnassessedCount => Metrics.Count(m => m.Level == FindingLevel.NotAssessable);
}

// Retain summaries even for reference sections that have no counterpart until a later capture.
internal sealed record ManeuverMeasurements(ManeuverSection Section, IReadOnlyDictionary<string, ManeuverValue> Values)
{
    internal static ManeuverMeasurements Read(TelemetryRecording recording, ManeuverSection section) =>
        new(section, ObdMode01.Live(true).ToDictionary(p => p.Key, p => Measure(recording, section, p.Key)));

    internal static ManeuverMatch Describe(ManeuverMeasurements? before, ManeuverMeasurements? after)
    {
        var metrics = new List<ManeuverMetric>();
        foreach (var pid in ObdMode01.Live(true))
        {
            var x = before?.Values[pid.Key];
            var y = after?.Values[pid.Key];
            if (x?.Present != true && y?.Present != true) continue;
            metrics.Add(new(pid.Key, pid.Label, pid.Unit, x, y));
        }
        return new(before?.Section, after?.Section, before != null && after != null
            ? ManeuverDiagnostics.Assess(before.Section, metrics) : metrics);
    }

    // Never compare means over different subsets of a section. Preserve the reason for gaps.
    private static ManeuverValue Measure(TelemetryRecording recording, ManeuverSection section, string id)
    {
        int absent = 0;
        var values = new List<double>();
        double mean = 0;
        var qualities = new HashSet<string>();
        for (int i = section.FirstFrame - 1; i < section.LastFrame; i++)
        {
            var reading = recording.Frames[i].Values.FirstOrDefault(m => m.Id == id);
            if (reading == null) { absent++; continue; }
            qualities.Add(reading.Quality);
            if (reading.Value is not { } value) continue;
            values.Add(value);
            // Constant readings must stay identical even at different sampling rates.
            mean += (value - mean) / values.Count;
        }
        int total = section.FrameCount;
        bool complete = values.Count == total && double.IsFinite(mean);
        return new(complete ? mean : null, values.Count, total, absent, [.. qualities])
        {
            Median = complete && values.All(v => ManeuverDiagnostics.InRange(id, v))
                ? LiveAnalysis.Median(values) : null
        };
    }
}

public sealed record ManeuverComparison(string BeforeSource, string AfterSource, bool Compatible,
    int? UnknownBefore, int? UnknownAfter, IReadOnlyList<ManeuverMatch> Sections)
{
    public int Matched => Sections.Count(s => s.Paired);
    public int OnlyBefore => Sections.Count(s => s.After == null);
    public int OnlyAfter => Sections.Count(s => s.Before == null);
    public int AbnormalPairs => Sections.Count(s => s.AbnormalCount > 0);
    public int NoticeOnlyPairs => Sections.Count(s => s.AbnormalCount == 0 && s.NoticeCount > 0);

    internal static ManeuverComparison Compare(TelemetryRecording before, TelemetryRecording after, bool compatible)
    {
        if (!compatible) return new(before.Source, after.Source, false, null, null, []);
        var left = ManeuverDetector.Find(before, out int unknownBefore);
        var right = ManeuverDetector.Find(after, out int unknownAfter);
        return new(before.Source, after.Source, true, unknownBefore, unknownAfter,
            Match(left.Select(s => ManeuverMeasurements.Read(before, s)).ToArray(), after, right, includeSingles: true));
    }

    internal static IReadOnlyList<ManeuverMatch> Match(IReadOnlyList<ManeuverMeasurements> left,
        TelemetryRecording after, IReadOnlyList<ManeuverSection> right, bool includeSingles)
    {
        var used = new bool[right.Count];
        var matches = new List<ManeuverMatch>();
        var singles = new List<ManeuverMatch>();

        // Earlier recording in order, closest unused candidate in the other recording.
        // The two recordings need not contain the maneuvers in the same order.
        foreach (var reference in left)
        {
            int best = -1;
            double distance = double.PositiveInfinity;
            for (int i = 0; i < right.Count; i++)
            {
                if (used[i]) continue;
                double candidate = Distance(reference.Section, right[i]);
                if (candidate >= distance) continue;
                best = i;
                distance = candidate;
                if (distance == 0) break;
            }
            if (best < 0)
            {
                if (includeSingles) singles.Add(ManeuverMeasurements.Describe(reference, null));
            }
            else
            {
                used[best] = true;
                matches.Add(ManeuverMeasurements.Describe(reference, ManeuverMeasurements.Read(after, right[best])));
            }
        }
        if (!includeSingles) return matches;
        for (int i = 0; i < right.Count; i++)
            if (!used[i]) singles.Add(ManeuverMeasurements.Describe(null, ManeuverMeasurements.Read(after, right[i])));
        return [.. matches, .. singles];
    }

    // Generic comparison windows. The relative distances rank candidates, not faults.
    internal static bool Comparable(ManeuverSection a, ManeuverSection b) => double.IsFinite(Distance(a, b));

    internal static double Distance(ManeuverSection a, ManeuverSection b)
    {
        if (a.Motion != b.Motion || a.Temperature != b.Temperature || a.LoadBand != b.LoadBand)
            return double.PositiveInfinity;
        double start = Math.Abs(a.StartSpeed - b.StartSpeed) / 10;
        double end = Math.Abs(a.EndSpeed - b.EndSpeed) / 10;
        double rpm = Math.Abs(a.MeanRpm - b.MeanRpm) / 250;
        double load = Math.Abs(a.MeanLoad - b.MeanLoad) / 10;
        double coolant = Math.Abs(a.MeanCoolant - b.MeanCoolant) / 10;
        double duration = Math.Max(a.Seconds, b.Seconds) / Math.Min(a.Seconds, b.Seconds) - 1;
        if (start > 1 || end > 1 || rpm > 1 || load > 1 || coolant > 1 || duration > 1)
            return double.PositiveInfinity;
        return start + end + rpm + load + coolant + duration;
    }
}
