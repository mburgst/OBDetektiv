using OBDetektiv.Core;

internal static class LiveAnalysisChecks
{
    // Builds a recording in the ELM simulation format; values per key are functions of the sample index.
    private static TelemetryRecording Make(int count, int seconds, Func<int, Dictionary<string, double?>> values)
    {
        var start = DateTimeOffset.Parse("2026-01-04T07:00:00Z");
        var frames = Enumerable.Range(0, count).Select(i =>
        {
            var v = values(i);
            return new TelemetryFrame(start.AddSeconds(i * seconds), ObdMode01.Pids.Select(p =>
                v.TryGetValue(p.Key, out var x) && x is double d ? new Measurement(p.Key, p.Label, p.Unit, d, "ok", "00")
                : ObdMode01.Missing(p, v.ContainsKey(p.Key) ? "no-response" : "unsupported")).ToArray());
        }).ToArray();
        return new("autodiag.telemetry.v1", ElmLive.SimulationSource, "Test", frames);
    }
    private static Dictionary<string, double?> Idle(double rpm, double coolant, double volts, double map = 101) =>
        new() { ["rpm"] = rpm, ["coolant"] = coolant, ["voltage"] = volts, ["map"] = map, ["speed"] = 0, ["load"] = 20, ["iat"] = 10, ["maf"] = 10 };
    private static LiveFinding Get(TelemetryRecording r, string area) => LiveAnalysis.Analyze(r).Findings.Single(f => f.Area.StartsWith(area));

    private static Measurement Metric(string key, double value)
    {
        var pid = ObdMode01.Find(key)!;
        return new(key, pid.Label, pid.Unit, value, "ok", null);
    }

    private static void CheckOperatingPoints(Action<bool, string> check)
    {
        // A load change at rest and a sub-resolution roll are neither steady driving nor acceleration.
        foreach (var (speed, load) in new[] { (0, 90), (1, 20) })
        {
            var alternating = Make(6, 2, i =>
            {
                var values = Idle(800, 88, 14);
                if (i % 2 == 1) { values["speed"] = speed; values["load"] = load; }
                return values;
            });
            check(ManeuverDetector.Find(alternating, out var unknown).Count == 0 && unknown == 0,
                $"Changing load at rest or alternating crawl precludes a steady section ({speed}, {load})");
        }
        foreach (var (key, min, max) in new[] { ("speed", 0d, 255d), ("rpm", 500, 16383.75),
            ("load", 0, 100), ("coolant", -40, 215) })
        foreach (double value in new[] { Math.BitDecrement(min), min, max, Math.BitIncrement(max) })
        {
            var edge = Make(5, 2, _ =>
            {
                var values = Idle(800, 88, 14);
                values[key] = value;
                return values;
            });
            bool inside = value >= min && value <= max;
            var runs = ManeuverDetector.Find(edge, out int unknown);
            check(unknown == (inside ? 0 : 5) && runs.Count == (inside ? 1 : 0),
                $"Maneuver eligibility at {key} {value:R}");
        }

        // A simulated archive with known individual reply times, entirely in memory.
        var off = Make(6, 2, i => Idle(0, 20, 12, 100));
        var timed = off with { Source = ElmLive.Source, Frames = off.Frames.Select((f, i) =>
        {
            var instant = f.CapturedAt;
            var values = f.Values.Where(m => m.Id != "map").ToList();
            values.Add(i == 2 ? ObdMode01.Missing(ObdMode01.Find("map")!, "no-response")
                : Metric("map", 100) with { ReceivedUtc = instant });
            if (i != 3) values.Add(Metric("baro", 101) with
                { ReceivedUtc = i == 1 ? instant.AddMilliseconds(-1) : i == 4 ? null : instant });
            return f with { Values = values };
        }).ToArray() };
        var pairsAtRest = ObservationCoverage.Pressure(timed, false);
        check(pairsAtRest is { Eligible: 6, Pairs: 2, LargestGapSeconds: 10, DifferentTimes: 1, UnknownTiming: 1 } &&
            pairsAtRest.Missing.Length == 2, "Two aligned pressure pairs span shifted, absent and undated replies");
        var rolling = Make(6, 2, _ =>
        {
            var values = Idle(0, 20, 12, 100);
            values["speed"] = 1;
            return values;
        });
        check(ObservationCoverage.Pressure(rolling, false).Eligible == 0, "Zero RPM cannot prove standstill with a moving vehicle");
    }

    private static void CheckIntervals(Action<bool, string> check)
    {
        // Two consecutive, fully measured intervals at rest are necessary for the idle rate.
        TelemetryRecording Trip(int firstMoving)
        {
            var trip = Make(15, 10, i =>
            {
                var values = Idle(i < firstMoving ? 800 : 2000, 88, 14, 101);
                values["speed"] = i < firstMoving ? 0 : 72;
                return values;
            });
            return trip with { Frames = trip.Frames.Select((f, i) => f with
                { Values = [.. f.Values, Metric("fuel-rate", i < firstMoving ? 0.75 : 6)] }).ToArray() };
        }
        var mixed = Trip(3);
        check(TripSummary.Build(mixed.Frames)?.IdleLitresPerHour is > 0.74999 and < 0.75001 &&
            Get(mixed, "Verbrauch").Observation.Contains("Leerlauf") &&
            Get(mixed, "Saugrohr").NextStep.Contains("eigenen Befund"),
            "A stop followed by a drive retains the measured idle rate and the separate boost assessment");
        var brief = Trip(2);
        check(TripSummary.Build(brief.Frames)?.IdleLitresPerHour == null &&
            !Get(brief, "Verbrauch").Observation.Contains("Leerlauf"), "One idle interval gives no hourly consumption");
        foreach (var (key, value) in new[] { ("speed", 1), ("rpm", 499), ("rpm", 1201) })
        {
            var frames = mixed.Frames.ToArray();
            frames[1] = frames[1] with { Values = frames[1].Values.Select(m =>
                m.Id == key ? m with { Value = value } : m).ToArray() };
            check(TripSummary.Build(frames) is { IdleLitresPerHour: null, FuelLitres: > 0 },
                $"Crawling or non-idle RPM splits both idle intervals ({key} {value})");
        }
        var cold = Make(10, 0, i => Idle(800, 20 + i, 14));
        check(Get(cold, "Kühlmittel").Level == FindingLevel.NotAssessable &&
            !Get(cold, "Kühlmittel").Observation.Contains("∞"), "Identical timestamps cannot establish a warm-up rate");
        foreach (var pressure in new[] { 19, 20, 55, 56, 84, 85, 115, 116 })
        {
            var level = Get(Make(5, 1, _ => Idle(800, 88, 14, pressure)), "Saugrohr").Level;
            check(level == (pressure is 20 or 55 or 85 or 115 ? FindingLevel.Normal : FindingLevel.Abnormal),
                $"Idle pressure at and around both generic ranges ({pressure} kPa)");
        }

        var baseline = Make(6, 2, i => Idle(i == 0 ? 500 : 800, 70, 14));
        foreach (int pairs in new[] { 4, 5 })
        {
            var series = baseline with { Frames = baseline.Frames.Select((frame, i) =>
            {
                List<Measurement> values = [.. frame.Values, Metric("stft1", 1), Metric("ltft1", 2)];
                if (i <= pairs) values.AddRange([Metric("stft2", -15), Metric("ltft2", -7)]);
                return frame with { Values = values };
            }).ToArray() };
            var mixture = Get(series, "Gemisch");
            check(mixture.Level == (pairs == 5 ? FindingLevel.Abnormal : FindingLevel.Normal) &&
                mixture.Observation.Contains("Bank 2") == (pairs == 5),
                $"Bank 2 needs five complete warm pairs above the idle threshold ({pairs} eligible pairs)");
        }
        var selective = Make(6, 2, i => Idle(800, i == 0 ? 69 : 70, 14));
        var subset = selective with { Frames = selective.Frames.Select((f, i) => f with
            { Values = i == 0 ? f.Values : [.. f.Values, ObdMode01.Missing(ObdMode01.Find("stft1")!, "unsupported")] }).ToArray() };
        check(Get(subset, "Datenqualität").Level == FindingLevel.Normal &&
            Get(subset, "Datenqualität").Observation.Contains("Nicht unterstützt") &&
            Get(subset, "Gemisch").Level == FindingLevel.NotAssessable,
            "A later unsupported optional PID does not imply a gap or a usable trim pair");

        foreach (int demand in new[] { 5, 6 })
        {
            var series = baseline with { Frames = baseline.Frames.Select(f => f with
                { Values = [.. f.Values, Metric("egr-cmd", demand)] }).ToArray() };
            var air = LiveAnalysis.Analyze(series, EngineKind.Diesel, 2).Findings.Single(f => f.Area.StartsWith("Luftmasse"));
            check(air.Observation.Contains("Liefergrad Frischluft") == (demand == 6),
                $"At low load, EGR above five percent permits only a coarse airflow comparison ({demand})");
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        CheckIntervals(check);
        CheckOperatingPoints(check);
        check(Get(Make(20, 2, _ => Idle(800, 88, 14.1)), "Bordnetz").Level == FindingLevel.Normal, "Charging voltage 14.1 V is normal");
        check(Get(Make(20, 2, _ => Idle(800, 88, 12.7)), "Bordnetz").Level == FindingLevel.Abnormal, "Charging voltage below 13.2 V flagged");
        check(Get(Make(20, 2, _ => Idle(800, 88, 15.2)), "Bordnetz").Level == FindingLevel.Abnormal, "Overcharging flagged");
        check(Get(Make(10, 2, _ => Idle(0, 20, 11.8)), "Bordnetz").Level == FindingLevel.Abnormal, "Discharged battery with ignition on flagged");
        check(Get(Make(10, 2, _ => Idle(0, 20, 12.25)), "Bordnetz").Level == FindingLevel.Notice, "Partly charged battery noticed");
        var noVolt = Make(10, 2, i => { var d = Idle(800, 88, 14); d.Remove("voltage"); return d; });
        check(Get(noVolt, "Bordnetz").Level == FindingLevel.NotAssessable, "Unsupported voltage PID is not assessable, not zero");

        check(Get(Make(121, 10, i => Idle(800, Math.Min(90, 15 + i * 0.8), 14)), "Kühlmittel").Level == FindingLevel.Normal, "Normal warm-up reaches 80 °C");
        check(Get(Make(121, 10, i => Idle(800, 15 + i * 0.4, 14)), "Kühlmittel").Level == FindingLevel.Abnormal, "Slow warm-up below 70 °C after 20 min flagged");
        check(Get(Make(30, 10, i => Idle(800, i < 10 ? 70 + i * 2 : 88 - (i - 10), 14)), "Kühlmittel").Level == FindingLevel.Abnormal, "Drop after reaching operating temperature flagged");
        check(Get(Make(30, 1, i => Idle(800, 15 + i * 0.2, 14)), "Kühlmittel").Level == FindingLevel.NotAssessable, "Short cold recording is not assessable");
        check(Get(Make(30, 10, i => Idle(i % 2 == 0 ? 0 : 800, 20 + i, 14)), "Kühlmittel").Level == FindingLevel.NotAssessable, "Engine not running throughout is not assessable");

        check(Get(Make(20, 2, i => Idle(800 + (i % 2) * 6, 88, 14)), "Leerlauf").Level == FindingLevel.Normal, "Stable idle is normal");
        check(Get(Make(20, 2, i => Idle(800 + (i % 2) * 160, 88, 14)), "Leerlauf").Level == FindingLevel.Abnormal, "Unstable idle flagged");
        check(Get(Make(3, 2, _ => Idle(800, 88, 14)), "Leerlauf").Level == FindingLevel.NotAssessable, "Too few idle samples not assessable");
        var noSpeed = Make(10, 2, _ => { var d = Idle(800, 88, 14); d["speed"] = null; return d; });
        check(Get(noSpeed, "Leerlauf").Level == FindingLevel.NotAssessable &&
              Get(noSpeed, "Saugrohr").Level == FindingLevel.NotAssessable, "Unknown speed cannot establish idle");
        double[] temperatures = [71, 45, 80, 90, 85, 82, 91];
        var drop = Get(Make(temperatures.Length, 2, i => Idle(800, temperatures[i], 14)), "Kühlmittel");
        check(drop.Level == FindingLevel.Abnormal && drop.Observation.Contains("8,0 °C"),
            "Coolant drop compares only earlier warm peaks to later readings, including the 8 degree boundary");

        check(Get(Make(10, 2, _ => Idle(800, 88, 14, 101)), "Saugrohr").Level == FindingLevel.Normal, "Idle MAP near ambient is normal");
        check(Get(Make(10, 2, _ => Idle(0, 20, 12.5, 60)), "Saugrohr").Level == FindingLevel.Abnormal, "Implausible MAP with engine off flagged");

        var gaps = Make(10, 2, i => { var d = Idle(800, 88, 14); if (i == 3) d["rpm"] = null; return d; });
        check(Get(gaps, "Datenqualität").Level == FindingLevel.Notice, "Gaps in supported values reported");
        var lab = ElmLiveLab.Run("cold-start").Result.Recording!;
        var result = LiveAnalysis.Analyze(lab);
        check(result.Findings.Count == 6 && result.Limits[0].StartsWith("SIMULATION"), "Simulation is labelled in the analysis");
    }
}
