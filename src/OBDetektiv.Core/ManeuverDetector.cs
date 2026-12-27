namespace OBDetektiv.Core;

public enum DrivingMotion { Stationary, Idle, RaisedRpm, Steady, Accelerating, Slowing }

public sealed record ManeuverSection(DrivingMotion Motion, OperatingState LoadBand, EngineTemperatureState Temperature,
    int FirstFrame, int LastFrame, DateTimeOffset Start, DateTimeOffset End, double StartSpeed, double EndSpeed,
    double MeanRpm, double MeanLoad, double MeanCoolant)
{
    public int FrameCount => LastFrame - FirstFrame + 1;
    public double Seconds => (End - Start).TotalSeconds;
}

// Heuristics for contiguous intervals in a validated, saved recording. No pedal or gear inference.
internal static class ManeuverDetector
{
    private sealed record Point(DateTimeOffset Time, double Speed, double Rpm, double Load, double Coolant)
    {
        public EngineTemperatureState Temperature => OperatingConditions.Temperature(Coolant);
        public OperatingState LoadBand => OperatingConditions.LoadBand(Load);
        public DrivingMotion Stand => Rpm switch
        {
            0 => DrivingMotion.Stationary,
            <= LiveAnalysis.IdleRpmMax => DrivingMotion.Idle,
            _ => DrivingMotion.RaisedRpm
        };
    }

    private static Point? Read(TelemetryFrame frame)
    {
        if (ObservationCoverage.Value(frame, "speed") is not double speed || speed is < 0 or > 255 ||
            ObservationCoverage.Value(frame, "rpm") is not double rpm || rpm is < 0 or > 16383.75 ||
            ObservationCoverage.Value(frame, "load") is not double load || load is < 0 or > 100 ||
            ObservationCoverage.Value(frame, "coolant") is not double coolant || coolant is < -40 or > 215 ||
            (rpm < LiveAnalysis.IdleRpmMin && (rpm != 0 || speed != 0))) return null;
        return new(frame.CapturedAt, speed, rpm, load, coolant);
    }

    private static DrivingMotion? Classify(Point? a, Point? b)
    {
        if (a == null || b == null || a.Temperature != b.Temperature) return null;
        double seconds = (b.Time - a.Time).TotalSeconds;
        if (seconds is <= 0 or > 5) return null;
        if (a.Speed == 0 && b.Speed == 0)
            return a.Stand == b.Stand && a.LoadBand == b.LoadBand ? a.Stand : null;
        if (a.Rpm == 0 || b.Rpm == 0) return null;
        double change = b.Speed - a.Speed;
        if (change >= seconds) return DrivingMotion.Accelerating;
        if (change <= -seconds) return DrivingMotion.Slowing;
        return a.Speed > 0 && b.Speed > 0 && a.LoadBand == b.LoadBand ? DrivingMotion.Steady : null;
    }

    internal static IReadOnlyList<ManeuverSection> Find(TelemetryRecording recording, out int unknown)
    {
        var points = recording.Frames.Select(Read).ToArray();
        unknown = points.Count(p => p == null);
        var result = new List<ManeuverSection>();
        var intervals = new DrivingMotion?[Math.Max(0, points.Length - 1)];
        for (int i = 0; i < intervals.Length; i++)
            intervals[i] = Classify(points[i], points[i + 1]);

        AccountForSpeedResolution(points, intervals);
        foreach (var (first, last, motion) in Runs(intervals))
        {
            if (last - first < 2) continue;
            var section = Summarize(points, first, last, motion);
            if (section != null) result.Add(section);
        }
        return result;
    }

    // Adjacent runs can share their turning point, never a measured interval.
    private static IEnumerable<(int First, int Last, DrivingMotion Motion)> Runs(DrivingMotion?[] intervals)
    {
        int first = 0;
        while (first < intervals.Length)
        {
            int last = first + 1;
            while (last < intervals.Length && intervals[last] == intervals[first]) last++;
            if (intervals[first] is { } motion) yield return (first, last, motion);
            first = last;
        }
    }

    // Mode 01 speed advances in whole km/h. Only interval labels change, never observations.
    private static void AccountForSpeedResolution(Point?[] points, DrivingMotion?[] intervals)
    {
        // A brief repeated reading within one continuous rise or fall.
        foreach (var (first, last, motion) in Runs(intervals))
        {
            if (motion != DrivingMotion.Steady || first == 0 || last == intervals.Length) continue;
            var trend = intervals[first - 1];
            if (trend is not (DrivingMotion.Accelerating or DrivingMotion.Slowing) || trend != intervals[last]) continue;
            var a = points[first]!;
            var b = points[last]!;
            if (a.Speed == b.Speed && (b.Time - a.Time).TotalSeconds <= 1)
                Array.Fill(intervals, trend, first, last - first);
        }

        // An isolated one-step change during steady travel is not a new maneuver.
        foreach (var (first, last, motion) in Runs(intervals))
        {
            if (last != first + 1 || motion is not (DrivingMotion.Accelerating or DrivingMotion.Slowing)) continue;
            var a = points[first]!;
            var b = points[last]!;
            if (a.Speed > 0 && b.Speed > 0 && a.LoadBand == b.LoadBand && Math.Abs(b.Speed - a.Speed) <= 1)
                intervals[first] = DrivingMotion.Steady;
        }
    }

    private static ManeuverSection? Summarize(Point?[] points, int first, int last, DrivingMotion motion)
    {
        var a = points[first]!;
        var b = points[last]!;
        if ((b.Time - a.Time).TotalSeconds < 2) return null;
        if (motion is DrivingMotion.Accelerating or DrivingMotion.Slowing && Math.Abs(b.Speed - a.Speed) < 5)
            return null;
        double rpm = 0, load = 0, coolant = 0, min = a.Speed, max = a.Speed;
        for (int i = first; i <= last; i++)
        {
            var point = points[i]!;
            int count = i - first + 1;
            rpm += (point.Rpm - rpm) / count;
            load += (point.Load - load) / count;
            coolant += (point.Coolant - coolant) / count;
            min = Math.Min(min, point.Speed);
            max = Math.Max(max, point.Speed);
        }
        if (motion == DrivingMotion.Steady && max - min > 5) return null;
        return new(motion, OperatingConditions.LoadBand(load), a.Temperature, first + 1, last + 1,
            a.Time, b.Time, a.Speed, b.Speed, rpm, load, coolant);
    }
}
