namespace OBDetektiv.Core;

public sealed record ManeuverValue(double? Mean, int Valid, int Total, int Absent, string[] Qualities)
{
    public bool Present => Absent < Total;
}

public sealed record ManeuverMetric(string Id, string Label, string Unit, ManeuverValue? Before, ManeuverValue? After)
{
    public double? Difference => (After?.Mean - Before?.Mean) is double delta && double.IsFinite(delta) ? delta : null;
}

public sealed record ManeuverMatch(ManeuverSection? Before, ManeuverSection? After, IReadOnlyList<ManeuverMetric> Metrics)
{
    public bool Paired => Before != null && After != null;
}

public sealed record ManeuverComparison(string BeforeSource, string AfterSource, bool Compatible,
    int? UnknownBefore, int? UnknownAfter, IReadOnlyList<ManeuverMatch> Sections)
{
    public int Matched => Sections.Count(s => s.Paired);
    public int OnlyBefore => Sections.Count(s => s.After == null);
    public int OnlyAfter => Sections.Count(s => s.Before == null);

    internal static ManeuverComparison Compare(TelemetryRecording before, TelemetryRecording after, bool compatible)
    {
        if (!compatible) return new(before.Source, after.Source, false, null, null, []);
        var left = ManeuverDetector.Find(before, out int unknownBefore);
        var right = ManeuverDetector.Find(after, out int unknownAfter);
        var used = new bool[right.Count];
        var matches = new List<ManeuverMatch>();
        var singles = new List<ManeuverMatch>();

        // Earlier recording in order, closest unused candidate in the other recording.
        // The two recordings need not contain the maneuvers in the same order.
        foreach (var section in left)
        {
            int best = -1;
            double distance = double.PositiveInfinity;
            for (int i = 0; i < right.Count; i++)
            {
                if (used[i]) continue;
                double candidate = Distance(section, right[i]);
                if (candidate >= distance) continue;
                best = i;
                distance = candidate;
                if (distance == 0) break;
            }
            if (best < 0) singles.Add(Describe(section, null));
            else
            {
                used[best] = true;
                matches.Add(Describe(section, right[best]));
            }
        }
        for (int i = 0; i < right.Count; i++)
            if (!used[i]) singles.Add(Describe(null, right[i]));
        return new(before.Source, after.Source, true, unknownBefore, unknownAfter, [.. matches, .. singles]);

        ManeuverMatch Describe(ManeuverSection? a, ManeuverSection? b)
        {
            var metrics = new List<ManeuverMetric>();
            foreach (var pid in ObdMode01.Live(true))
            {
                var x = Measure(before, a, pid.Key);
                var y = Measure(after, b, pid.Key);
                if (x?.Present != true && y?.Present != true) continue;
                metrics.Add(new(pid.Key, pid.Label, pid.Unit, x, y));
            }
            return new(a, b, metrics);
        }
    }

    // Generic comparison windows. The relative distances rank candidates, not faults.
    private static double Distance(ManeuverSection a, ManeuverSection b)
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

    // Never compare means over different subsets of a section. Preserve the reason for gaps.
    private static ManeuverValue? Measure(TelemetryRecording recording, ManeuverSection? section, string id)
    {
        if (section == null) return null;
        int valid = 0, absent = 0;
        double mean = 0;
        var qualities = new HashSet<string>();
        for (int i = section.FirstFrame - 1; i < section.LastFrame; i++)
        {
            var reading = recording.Frames[i].Values.FirstOrDefault(m => m.Id == id);
            if (reading == null) { absent++; continue; }
            qualities.Add(reading.Quality);
            if (reading.Value is not { } value) continue;
            valid++;
            // Constant readings must stay identical even at different sampling rates.
            mean += (value - mean) / valid;
        }
        int total = section.FrameCount;
        return new(valid == total && double.IsFinite(mean) ? mean : null, valid, total, absent, [.. qualities]);
    }
}
