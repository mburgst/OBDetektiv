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

    internal static void Run(Action<bool, string> check)
    {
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
