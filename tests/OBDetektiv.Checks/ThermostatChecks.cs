using OBDetektiv.Core;

internal static class ThermostatChecks
{
    private static TelemetryRecording Make(int count, int seconds, Func<int, Dictionary<string, double?>> values, string source = ElmLive.SimulationSource)
    {
        var start = DateTimeOffset.Parse("2026-01-04T07:00:00Z");
        var frames = Enumerable.Range(0, count).Select(i =>
        {
            var v = values(i);
            bool external = source == ExternalMeasurements.Source;
            return new TelemetryFrame(start.AddSeconds(i * seconds), ObdMode01.Live(v.ContainsKey("oil")).Select(p =>
                v.TryGetValue(p.Key, out var x) && x is double d
                    ? external ? new Measurement(p.Key, p.Label, p.Unit, d, "external-unverified") : new Measurement(p.Key, p.Label, p.Unit, d, "ok", "00")
                    : ObdMode01.Missing(p, external ? "external-missing" : v.ContainsKey(p.Key) ? "no-response" : "unsupported")).ToArray());
        }).ToArray();
        return new("autodiag.telemetry.v1", source, "Test", frames);
    }
    private static Dictionary<string, double?> P(double coolant, double rpm = 800, double iat = 8, double speed = 0) =>
        new() { ["rpm"] = rpm, ["coolant"] = coolant, ["iat"] = iat, ["speed"] = speed, ["voltage"] = 14, ["map"] = 101, ["load"] = 20, ["maf"] = 10 };
    private static ThermostatResult A(TelemetryRecording r, double? ambient = null, IReadOnlyList<string>? codes = null) =>
        ThermostatAnalysis.Analyze(r, new(ambient, codes));
    private static FindingLevel L(ThermostatResult r, string area) => r.Findings.Single(f => f.Area.StartsWith(area)).Level;

    internal static void Run(Action<bool, string> check)
    {
        // Healthy: 8 °C to 88 °C in 25 min, then stable.
        var ok = Make(180, 10, i => P(i < 150 ? 8 + i * 80.0 / 150 : 88 - i % 2));
        var okR = A(ok, 7, []);
        check(okR.Verdict == ThermostatVerdict.NoFinding, "Healthy warm-up gives no thermostat finding");
        check(L(okR, "Warmlauf") == FindingLevel.Normal && L(okR, "Regelverhalten") == FindingLevel.Normal, "Warm-up and regulation normal");
        check(okR.Milestones.Single(m => m.TargetC == 80).Minutes is > 22 and < 23, "Time to 80 °C is measured");
        check(L(okR, "Temperaturgeber") == FindingLevel.Normal, "Cold-start sensor plausibility normal when coolant matches intake air and ambient");

        // Stuck open: plateau at 62 °C.
        var open = Make(180, 10, i => P(8 + 54 * (1 - Math.Exp(-i / 36.0))));
        var openR = A(open, 7, []);
        check(openR.Verdict == ThermostatVerdict.StuckOpenSuspected && L(openR, "Warmlauf") == FindingLevel.Abnormal, "Plateau below 75 °C suspected as open thermostat");
        check(openR.Remedies.Any(r => r.Contains("Schlauchtest")) && openR.Remedies.Any(r => r.Contains("Kühlmittelstand")), "Open thermostat remedies include coolant level and hose test");
        check(openR.Milestones.Single(m => m.TargetC == 80).Minutes is null, "Unreached milestone is null, not zero");

        // Plateau 76–78 °C: borderline only.
        var near = Make(180, 10, i => P(Math.Min(77, 8 + i * 0.8)));
        check(A(near, null, []).Verdict == ThermostatVerdict.Borderline, "Plateau just below 80 °C is borderline");

        // Still rising when the recording ends.
        var rising = Make(120, 10, i => P(8 + i * 0.4));
        check(L(A(rising), "Warmlauf") == FindingLevel.NotAssessable, "Still rising after 20 min is not assessable");
        check(L(A(Make(60, 10, i => P(8 + i * 0.3))), "Warmlauf") == FindingLevel.NotAssessable, "Recording under 15 min is not assessable");
        check(L(A(Make(160, 10, i => P(8 + i * 0.18))), "Warmlauf") == FindingLevel.Abnormal, "Under 60 °C after 25 min flagged");

        // Warm start: warm-up not assessable, regulation still assessed.
        var warm = Make(60, 10, i => P(88 - (i % 3)));
        var warmR = A(warm);
        check(L(warmR, "Warmlauf") == FindingLevel.NotAssessable && L(warmR, "Regelverhalten") == FindingLevel.Normal, "Warm start: only regulation is assessed");
        check(warmR.Verdict == ThermostatVerdict.NoFinding, "Warm and stable recording gives no finding");

        // Cooling down when warm, with speed from an imported drive recording.
        var drive = Make(60, 10, i => P(i < 20 ? 88 : 88 - (i - 20) * 0.5, 1800, 8, i < 20 ? 0 : 100), ExternalMeasurements.Source);
        var driveR = A(drive);
        check(driveR.Verdict == ThermostatVerdict.StuckOpenSuspected && driveR.Findings.Single(f => f.Area.StartsWith("Regel")).Observation.Contains("km/h"),
            "Cooling down while driving (imported) flagged with speed");
        check(driveR.Limits[0].StartsWith("Importiert"), "Imported source labelled");
        check(L(A(Make(60, 10, i => P(88 - (i % 2) * 5))), "Regelverhalten") == FindingLevel.Notice, "5 °C swing is a notice");

        // Drive recording over ELM: warm-up while driving, stable when warm, then a cool-down at speed.
        var driveOk = Make(300, 5, i => P(Math.Min(88, 8 + i * 0.6), 1800, 8, i < 6 ? 0 : 90), ElmLive.SimulationSource);
        var driveOkR = A(driveOk, null, []);
        check(driveOkR.Verdict == ThermostatVerdict.NoFinding && driveOkR.Findings.Single(f => f.Area.StartsWith("Regel")).Meaning.Contains("Fahrt"), "Stable while driving is rated normal and says so");
        check(driveOkR.Limits.Any(l => l.StartsWith("Fahrtaufzeichnung")), "Drive recording gets drive limits");
        check(A(ok).Limits.Any(l => l.StartsWith("Standmessung")), "Stationary recording points to the drive test");
        var driveCold = Make(300, 5, i => P(i < 150 ? Math.Min(86, 8 + i * 0.6) : 86 - (i - 150) * 0.1, 2000, 8, 110), ElmLive.SimulationSource);
        check(A(driveCold).Verdict == ThermostatVerdict.StuckOpenSuspected, "Cool-down at 110 km/h after warm-up flagged");

        // Sensor faults.
        var openCircuit = Make(30, 10, _ => P(-40));
        var ocR = A(openCircuit);
        check(ocR.Verdict == ThermostatVerdict.SensorSuspected && ocR.Findings[0].Observation.Contains("-40"), "−40 °C reading points to the sensor");
        check(L(ocR, "Überhitzung") == FindingLevel.NotAssessable, "Invalid sensor values are not used for overheating");
        var jump = Make(30, 10, i => P(i == 10 ? 70 : 20 + i * 0.1));
        check(A(jump).Verdict == ThermostatVerdict.SensorSuspected, "Implausible jump points to the sensor");
        var mismatch = Make(180, 10, i => P(i < 150 ? 25 + i * 0.4 : 86, 800, 5));
        check(L(A(mismatch, 5, []), "Temperaturgeber") == FindingLevel.Notice, "Coolant 20 °C above intake air at cold start is a notice");
        check(L(A(ok), "Temperaturgeber") == FindingLevel.Normal, "Plausibility uses intake air when ambient missing");

        // Overheating.
        var hot = Make(60, 10, i => P(95 + i * 0.3));
        check(A(hot).Verdict == ThermostatVerdict.Overheating && A(hot).Remedies[0].Contains("abstellen"), "Over 110 °C is overheating with stop advice");
        check(L(A(Make(30, 10, _ => P(106))), "Überhitzung") == FindingLevel.Notice, "106 °C is a notice");

        // Fault codes.
        check(L(okR, "Fehlerspeicher") == FindingLevel.Normal, "No codes is normal");
        check(L(A(ok), "Fehlerspeicher") == FindingLevel.NotAssessable, "Unread fault memory is not assessable, not empty");
        var p0128 = A(ok, null, ["P0128"]);
        check(p0128.Verdict == ThermostatVerdict.StuckOpenSuspected && L(p0128, "Fehlerspeicher") == FindingLevel.Abnormal, "P0128 raises open-thermostat suspicion even with a good warm-up");
        check(p0128.Headline.Contains("Fehlerspeicher") && p0128.Explanation.Contains("P0128") &&
              p0128.Explanation.Contains("Temperaturkurve ist unauffällig") && !p0128.Remedies.Any(r => r.Contains("tauschen lassen")),
            "Thermostat reports counterevidence and calls for verification before replacement");
        check(A(ok, null, ["P0217"]).Headline.Contains("Fehlerspeicher"), "A stored overheating code is distinct from a measured overheat");
        check(A(ok, null, ["P0117"]).Verdict == ThermostatVerdict.SensorSuspected, "Sensor code points to the sensor");
        check(L(A(ok, null, ["P0300"]), "Fehlerspeicher") == FindingLevel.Normal, "Unrelated codes are not counted");

        // Engine off, missing coolant, input checks.
        check(A(Make(20, 10, _ => P(10, 0))).Verdict == ThermostatVerdict.NotAssessable, "Engine off is not assessable");
        var noCoolant = Make(20, 10, i => { var d = P(10); d.Remove("coolant"); return d; });
        check(A(noCoolant).Verdict == ThermostatVerdict.NotAssessable && A(noCoolant).Findings[0].Level == FindingLevel.NotAssessable, "Unsupported coolant PID is not assessable");
        bool rejected = false; try { A(ok, 80); } catch (ArgumentException) { rejected = true; }
        check(rejected, "Implausible ambient temperature rejected");
        foreach (var ambient in new[] { double.NaN, -40.01, double.NegativeInfinity, double.PositiveInfinity })
        {
            try { A(ok, ambient); check(false, $"Invalid ambient accepted: {ambient}"); }
            catch (ArgumentException) { check(true, $"Reject ambient {ambient}"); }
        }
        check(ThermostatAnalysis.Describe("P0126") is { Length: > 0 } && ThermostatAnalysis.Describe("Z0000") is null,
            "Do not invent temperature code descriptions");
        check(L(A(ok, null, ["P0125", "P0126"]), "Fehlerspeicher") == FindingLevel.Notice,
            "Two advisory codes do not become an abnormal code");
        check(A(noCoolant, null, ["P0128"]).Explanation.Contains("reicht") &&
            A(open, null, ["P0217"]).Explanation.Contains("anderen Befund"),
            "Missing and conflicting measurements remain distinct from fault memory");
        var shorted = A(Make(15, 10, _ => P(ThermostatAnalysis.SensorShortC)));
        check(shorted.Verdict == ThermostatVerdict.SensorSuspected &&
            L(shorted, "Überhitzung") == FindingLevel.NotAssessable, "Upper sensor boundary is not overheating");
        var idle = A(Make(60, 10, i => P(i < 20 ? 88 : 80)));
        check(L(idle, "Regelverhalten") == FindingLevel.Abnormal &&
            !idle.Findings.Single(f => f.Area.StartsWith("Regelverhalten")).Observation.Contains("km/h"),
            "Exact eight-degree drop while stationary has no driving attribution");
        foreach (var (oil, level) in new[] { (69d, FindingLevel.Notice), (70d, FindingLevel.Normal), (78d, FindingLevel.Abnormal) })
        {
            var pair = Make(10, 10, _ => { var d = P(68); d["oil"] = oil; return d; });
            check(L(A(pair), "Öl und Kühlmittel") == level, $"Oil at {oil} and coolant at 68 °C");
        }

        // Lab scenarios go through the real decoder and supervisor review.
        foreach (var (id, verdict) in new[] { ("thermostat-ok", ThermostatVerdict.NoFinding), ("thermostat-open", ThermostatVerdict.StuckOpenSuspected),
                     ("sensor-open", ThermostatVerdict.SensorSuspected), ("overheat", ThermostatVerdict.Overheating) })
        {
            var trial = ElmLiveLab.Run(id);
            var r = A(trial.Result.Recording!, null, []);
            check(trial.Passed && r.Verdict == verdict && r.Limits[0].StartsWith("SIMULATION"), $"Lab {id} passes and is rated {verdict}");
        }
    }
}
