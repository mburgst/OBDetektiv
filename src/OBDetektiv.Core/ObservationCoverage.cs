namespace OBDetektiv.Core;

public sealed record ObservationCoverage(string Source, string Question, int Eligible, int Pairs, int DifferentTimes,
    int UnknownTiming, double? LargestGapSeconds, string[] Required, string[] Missing)
{
    public string Summary => $"{Question} · {Source} · {string.Join(" + ", Required)} · {Pairs}/{Eligible} gemeinsame Rahmen, " +
        $"{DifferentTimes} zeitversetzt, {UnknownTiming} ohne Einzelzeiten · " +
        (LargestGapSeconds is { } gap ? $"größte Lücke {gap:0.###} s" : "größte Lücke unbekannt") +
        (Missing.Length > 0 ? " · " + string.Join(", ", Missing) : "");

    internal static double? Value(TelemetryFrame frame, string key) => frame.Values.FirstOrDefault(v => v.Id == key)?.Value;
    internal static bool HighLoad(TelemetryFrame f) => Value(f, "load") >= 80 && Value(f, "rpm") >= 1800 && Value(f, "speed") > 0;

    // Legacy files only document frame membership. Never synthesize a PID response time.
    internal static (double Map, double Baro, DateTimeOffset? Time)? PairedPressures(TelemetryFrame frame)
    {
        var map = frame.Values.FirstOrDefault(v => v.Id == "map");
        var baro = frame.Values.FirstOrDefault(v => v.Id == "baro");
        if (map?.Value is double pressure && baro?.Value is double reference && map.ReceivedUtc == baro.ReceivedUtc)
            return (pressure, reference, map.ReceivedUtc);
        return null;
    }

    internal static double? TimedPressureOffset(TelemetryFrame frame)
    {
        if (PairedPressures(frame) is not { Time: not null } pair ||
            !ManeuverDiagnostics.InRange("map", pair.Map) || !ManeuverDiagnostics.InRange("baro", pair.Baro))
            return null;
        return pair.Map - pair.Baro;
    }

    public static ObservationCoverage Pressure(TelemetryRecording recording, bool driving)
    {
        Telemetry.Validate(recording);
        string[] required = driving ? ["map", "baro", "load", "rpm", "speed"] : ["map", "baro", "rpm", "speed"];
        int eligible = 0, pairs = 0, different = 0, unknown = 0;
        var missing = new Dictionary<string, int>();
        DateTimeOffset? previous = null;
        double? gap = null;
        foreach (var f in recording.Frames)
        {
            foreach (var key in required)
            {
                var value = f.Values.FirstOrDefault(v => v.Id == key);
                if (value?.Value != null) continue;
                string reason = key + " · " + (value?.Quality ?? "fehlt");
                missing[reason] = missing.GetValueOrDefault(reason) + 1;
            }
            if (driving ? !HighLoad(f) : Value(f, "rpm") != 0 || Value(f, "speed") != 0) continue;
            eligible++;
            var map = f.Values.FirstOrDefault(v => v.Id == "map");
            var baro = f.Values.FirstOrDefault(v => v.Id == "baro");
            if (map?.Value == null || baro?.Value == null) continue;
            if (map.ReceivedUtc == null || baro.ReceivedUtc == null) unknown++;
            if (map.ReceivedUtc != baro.ReceivedUtc)
            {
                if (map.ReceivedUtc.HasValue && baro.ReceivedUtc.HasValue) different++;
                continue;
            }
            pairs++;
            var at = map.ReceivedUtc ?? f.CapturedAt;
            if (previous is { } last) gap = Math.Max(gap ?? 0, (at - last).TotalSeconds);
            previous = at;
        }
        return new(recording.Source, driving ? "Druck unter Last" : "Druck bei Motor aus", eligible, pairs, different, unknown,
            gap, required, missing.Select(x => $"{x.Key} × {x.Value}").ToArray());
    }
}
