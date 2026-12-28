using OBDetektiv.Core;

internal static class ReadinessBatteryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var diesel = ReadinessGuide.Build(ElmDataLab.Run("diesel").Result.Data!);
        check(diesel.Level == FindingLevel.Normal && diesel.Open.Count == 0 && diesel.Inspection.Contains("bereit"), "All monitors complete: ready for emissions test");
        var cleared = ReadinessGuide.Build(ElmDataLab.Run("recently-cleared").Result.Data!);
        check(cleared.Level == FindingLevel.Notice && cleared.Open.Count > 0 && cleared.Headline.Contains("vor kurzem gelöscht") && cleared.DrivePlan[^1].Contains("erneut lesen"), "Open monitors get a drive plan");
        check(cleared.Open.All(o => !o.Condition.Contains("mit warmem Motor gemischt")), "Every open diesel monitor has its own hint");
        var mil = ReadinessGuide.Build(ElmDataLab.Run("mil-on").Result.Data!);
        check(mil.Level == FindingLevel.Abnormal && mil.Inspection.Contains("Motorkontrollleuchte ist an"), "Warning lamp fails the pre-check");
        var none = ReadinessGuide.Build(ElmDataLab.Run("diesel").Result.Data! with { Readiness = null });
        check(none.Level == FindingLevel.NotAssessable, "No readiness, no verdict");
        check(cleared.Open.All(o => cleared.Text.Contains($"{o.Monitor}: {o.Condition}")) &&
            cleared.DrivePlan.Select((step, index) => $"{index + 1}. {step}").All(cleared.Text.Contains) &&
            !none.Text.Contains("Fahrprogramm") && none.Text.Contains(none.Inspection),
            "Only known incomplete monitors produce a numbered plan and specific conditions");
        var petrol = ElmDataLab.Run("diesel").Result.Data!;
        var evap = petrol with { Readiness = petrol.Readiness! with { IgnitionType = "spark", Monitors = [new("evap", "Tankentlüftung", true, true, "incomplete"), new("catalyst", "Katalysator", true, true, "incomplete")] } };
        var pg = ReadinessGuide.Build(evap);
        check(pg.DrivePlan[0].Contains("8 Stunden") && pg.DrivePlan.Any(p => p.Contains("mehreren Tagen")) && pg.DrivePlan.Any(p => p.Contains("ausrollen")), "Petrol EVAP and catalyst plan includes cold start, days and coasting");
        var report = VisitReport.Render(new(DateTimeOffset.Now, "Q5", "", null, false, null, null, ElmDataLab.Run("recently-cleared").Result.Data));
        check(report.Contains("Vorcheck Abgasuntersuchung") && report.Contains("Fahrprogramm"), "Report carries the drive plan");

        // Battery history
        var ex = BatteryHistory.Analyze(BatteryHistory.Example());
        check(ex.Single(f => f.Area == "Startspannung im Verlauf").Level == FindingLevel.Notice && ex.Single(f => f.Area == "Ladezustand im Verlauf").Level == FindingLevel.Notice, "Weakening battery noticed over tests");
        check(BatteryHistory.Analyze(BatteryHistory.Example().Take(1).ToArray()).Single().Level == FindingLevel.NotAssessable, "One battery test is not a history");
        var good = ElmBatteryLab.Run("good").Result;
        check(BatteryHistory.FromResult(good, DateTimeOffset.UtcNow, null) is null, "Simulated battery tests never enter the history");
        var real = good with { Source = ElmBatteryTest.Source };
        var rec = BatteryHistory.FromResult(real, DateTimeOffset.UtcNow, 8);
        check(rec is { CrankMin: < 10.6, Charge: > 13 } && rec.Rest > 12, "Real battery test becomes a record with rest, crank and charge");
        var m = ElmBatteryTest.Measure(good.Points)!;
        check(m.Cranked && ElmBatteryTest.Analyze(good.Points).Any(f => f.Observation.Contains(m.Min.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("de-DE")))), "Measures match the single-test findings");
        var dir = Path.Combine(Path.GetTempPath(), "obd-bat-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(dir, "battery-history.json");
            check(BatteryHistory.Load(path).Count == 0, "Missing battery history is empty");
            foreach (var r in BatteryHistory.Example().Reverse()) BatteryHistory.Append(path, r);
            var loaded = BatteryHistory.Load(path);
            check(loaded.Count == 5 && loaded[0].CapturedUtc < loaded[^1].CapturedUtc && !File.Exists(path + ".tmp"), "Battery history saved in order, atomically");
            File.WriteAllText(path, "{\"schema\":\"autodiag.battery-history.v1\",\"records\":[{\"capturedUtc\":\"2026-01-01T00:00:00Z\",\"rest\":99,\"crankMin\":null,\"charge\":null,\"ambientC\":null}]}");
            bool rejected = false; try { BatteryHistory.Load(path); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "Implausible battery history rejected");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
