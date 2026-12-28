using OBDetektiv.Core;

internal static class VehicleHistoryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var (id, _) in VehicleHistoryLab.Scenarios) check(VehicleHistoryLab.Run(id).Passed, $"History lab {id} passes");

        var cleared = VehicleHistory.Analyze(VehicleHistoryLab.Series("cleared"));
        check(cleared.Findings.Single(f => f.Area == "Löschen").Level == FindingLevel.Notice && cleared.Findings.Single(f => f.Area == "Löschen").Observation.Contains("01.07.2026"), "Clearing between visits dated");
        check(cleared.Findings.Single(f => f.Area == "Wiederkehrender Fehler").Meaning.Contains("nach dem Löschen"), "Code returning after clearing flagged");
        check(cleared.Findings.Single(f => f.Area == "Herkunft").Level == FindingLevel.NotAssessable, "All-simulation series marked, not counted");

        var stable = VehicleHistoryLab.Series("stable");
        var shuffled = VehicleHistory.Analyze(stable.Reverse().ToArray());
        check(shuffled.Rows.Select(r => r.CapturedUtc).SequenceEqual(stable.Select(s => s.CapturedUtc)), "Readings sorted by date");
        var one = VehicleHistory.Analyze(stable.Take(1).ToArray());
        check(one.Findings.Single().Level == FindingLevel.NotAssessable && VehicleHistory.Summary(one).Level == FindingLevel.NotAssessable, "One reading is not a history");

        // Missing readiness must never become an observed "off", even after an earlier warning.
        var first = stable[0];
        var second = stable[1];
        var unavailable = second with { Readiness = null, Values = [], Tests = [], CalibrationIds = [], Cvns = [] };
        var blank = unavailable with { CapturedUtc = null };
        var lampOn = first with { Readiness = first.Readiness! with { MilRequested = true } };
        foreach (var prior in new[] { blank, first, lampOn })
        {
            var gap = VehicleHistory.Analyze([prior, unavailable]);
            check(gap.Rows[^1].Mil is null && gap.Rows[^1].DtcCount is null, "Missing lamp and code count remain unknown");
            var lamp = gap.Findings.SingleOrDefault(f => f.Area == "Motorkontrollleuchte");
            check(lamp?.Level == FindingLevel.NotAssessable && !lamp.Observation.Contains("jetzt aus"),
                $"No current lamp observation after {prior.Readiness?.MilRequested.ToString() ?? "unknown"}");
            check(VehicleHistory.Summary(gap).Level != FindingLevel.Normal, "An incomplete lamp history has no all-clear");
            var report = VehicleHistory.RenderHtml(gap, "Simulation", DateTimeOffset.UnixEpoch);
            check(report.Contains("class=\"na\">—") && !report.Contains("jetzt aus"), "Missing lamp shown consistently in HTML");
        }
        foreach (var later in new[] { second, VehicleHistoryLab.Series("cleared")[2] })
        {
            var off = VehicleHistory.Analyze([lampOn, later]);
            var lamp = off.Findings.Single(f => f.Area == "Motorkontrollleuchte");
            check(lamp.Level == FindingLevel.Notice && lamp.Observation.Contains("jetzt aus"), "A later explicit negative lamp reading remains distinct");
            check(lamp.Meaning.Contains("Zähler") == (later != second), "Only a measured counter drop is mentioned");
        }
        var sameFault = VehicleHistory.Analyze([first with { FreezeFrameDtc = "P0401" }, second with { FreezeFrameDtc = "P0401" }]);
        check(sameFault.Findings.Single(f => f.Area == "Wiederkehrender Fehler").Level == FindingLevel.Notice,
            "Repeated trigger without reset is not proof of recurrence after clearing");

        VehicleDataSnapshot SetCounter(int i, string key, double value) => stable[i] with
        {
            Values = stable[i].Values.Select(v => v.Key == key ? v with { Value = value } : v).ToArray()
        };
        var noOdo = first with { Values = first.Values.Where(v => v.Key != "odometer").ToArray() };
        var noOdo2 = second with { Values = second.Values.Where(v => v.Key != "odometer").ToArray() };
        foreach (var readings in new[] { new[] { noOdo, second }, new[] { first, noOdo2 },
                     new[] { first, SetCounter(1, "clear-distance", 65535) } })
            check(VehicleHistory.Analyze(readings).Findings.All(f => f.Area != "Zähler"),
                "No distance comparison without two odometers and two unsaturated distance counters");
        foreach (var (drop, expected) in new[] { (0.5, FindingLevel.Normal), (0.6, FindingLevel.Abnormal) })
        {
            var distance = VehicleHistory.Analyze([SetCounter(0, "odometer", 50000),
                SetCounter(1, "odometer", 50000 - drop)]);
            check(distance.Findings.Single(f => f.Area == "Kilometerstand").Level == expected,
                $"Odometer tolerance at {drop} km");
        }
        foreach (bool earlier in new[] { true, false })
        {
            // A reset on either side of two sightings does not separate them.
            var reads = Enumerable.Range(0, 3).Select(i => SetCounter(i, "clear-distance",
                i < (earlier ? 1 : 2) ? 300 + i : i) with
                { FreezeFrameDtc = (i == (earlier ? 0 : 2)) ? null : "P0401" }).ToArray();
            check(VehicleHistory.Analyze(reads).Findings.Single(f => f.Area == "Wiederkehrender Fehler").Level
                == FindingLevel.Notice, $"Counter reset outside both freeze-frame observations ({earlier})");
        }
        var drops = VehicleHistory.Analyze([first, SetCounter(1, "warmups", 30), SetCounter(2, "warmups", 20)]);
        check(drops.Findings.Single(f => f.Area == "Löschen").Level == FindingLevel.Abnormal, "Two separate warmup drops across three visits");
        var saturated = VehicleHistory.Analyze([SetCounter(0, "clear-distance", 65535), second]);
        check(saturated.Findings.All(f => f.Area != "Zähler" && (f.Area != "Löschen" || f.Level != FindingLevel.Notice)),
            "A saturated baseline cannot establish a counter mismatch or reset");

        foreach (var end in new[] { -8d, -7.9, 6.9, 7.9, 8.0 })
        {
            var trim = VehicleHistory.Analyze([first, SetCounter(1, "ltft1", end)]);
            var level = trim.Findings.Single(f => f.Area == "Gemischkorrektur Bank 1").Level;
            check(level == (Math.Abs(end) >= 8 ? FindingLevel.Notice : FindingLevel.Normal), $"Trim drift threshold {end}");
        }
        var progress = first.Readiness!.Monitors.First(m => m.Supported) with { State = "complete" };
        var before = first with { Readiness = first.Readiness with { Monitors = [progress] } };
        foreach (bool supported in new[] { true, false })
        {
            var after = second with { Readiness = second.Readiness! with { Monitors = [progress with { Supported = supported, State = "incomplete" }] } };
            var monitored = VehicleHistory.Analyze([before, after]);
            check(monitored.Findings.Any(f => f.Area == "Bereitschaft") == supported, "Only a supported monitor can regress");
        }

        foreach (var previous in new[] { progress with { Supported = false }, progress with { State = "incomplete" } })
        {
            var then = first with { Readiness = first.Readiness! with { Monitors = [previous] } };
            var now = second with { Readiness = second.Readiness! with { Monitors = [progress with { State = "incomplete" }] } };
            check(VehicleHistory.Analyze([then, now]).Findings.All(f => f.Area != "Bereitschaft"),
                "Regression requires a previously supported, complete monitor");
        }
        // Two independent limits must both be crossed for a narrowing Mode 06 margin.
        VehicleDataSnapshot Sample(int i, int value) => stable[i] with
        {
            Tests = [new("01", "Synthetic", "02", 1, value, 0, 100, value is >= 0 and <= 100)]
        };
        foreach (var (start, mid, end, expected) in new[] {
            (40, 30, 25, FindingLevel.Normal), (38, 30, 24, FindingLevel.Normal),
            (39, 30, 24, FindingLevel.Notice), (40, 40, 20, FindingLevel.Normal),
            (101, 102, 103, FindingLevel.Abnormal) })
        {
            var series = VehicleHistory.Analyze([Sample(0, start), Sample(1, mid), Sample(2, end)]);
            var trend = series.Trends.Single();
            check(trend.Level == expected && !trend.Text.Contains("vorher in Ordnung"), $"Mode 06 margin boundary {start}/{mid}/{end}");
            check(VehicleHistory.Summary(series).Level == expected, "Summary carries monitor finding");
        }
        var failedAfterGap = VehicleHistory.Analyze([Sample(0, 101), unavailable, Sample(2, 102)]);
        check(!failedAfterGap.Trends.Single().Text.Contains("vorher in Ordnung"),
            "Missing tests between failures do not count as a prior pass");
        var interrupted = VehicleHistory.Analyze([Sample(0, 35), unavailable, Sample(2, 20)]);
        check(interrupted.Trends.Single().MarginPercent.SequenceEqual(new double?[] { 35, null, 20 }), "Monitor gaps remain visible");
        check(VehicleHistory.RenderHtml(interrupted, "Simulation", DateTimeOffset.UnixEpoch).Contains("—"), "Sparse monitor history renders");
        check(VehicleHistory.Analyze([Sample(0, 35), unavailable]).Trends.Count == 0, "Single monitor test is not a trend");
        check(VehicleHistory.Analyze(Enumerable.Repeat(blank, VehicleHistory.MaxReadings).ToArray()).Rows.Count == VehicleHistory.MaxReadings,
            "History accepts the documented limit");
        try { VehicleHistory.Analyze(Enumerable.Repeat(blank, VehicleHistory.MaxReadings + 1).ToArray()); check(false, "Reading limit"); }
        catch (ArgumentException) { check(true, "History rejects an extra reading"); }
        try { VehicleHistory.RenderHtml(interrupted, new string('x', VisitReport.MaxVehicle + 1), DateTimeOffset.UnixEpoch); check(false, "Label limit"); }
        catch (ArgumentException) { check(true, "History rejects an oversized vehicle label"); }

        // Saturated counters do not count as clearing.
        var sat = stable.Select(s => s with { Values = s.Values.Select(v => v.Key == "warmups" ? v with { Value = 255 } : v).ToArray() }).ToArray();
        check(VehicleHistory.Analyze(sat).Findings.Single(f => f.Area == "Löschen").Level == FindingLevel.Normal, "Saturated warm-up counter is not a clear");

        // Counter mismatch without reset.
        var odd = stable.Select((s, i) => s with { Values = s.Values.Select(v => v.Key == "clear-distance" ? v with { Value = 3000 + 100 * i } : v).ToArray() }).ToArray();
        check(VehicleHistory.Analyze(odd).Findings.Any(f => f.Area == "Zähler" && f.Level == FindingLevel.Notice), "Counters running apart noticed");

        // New Mode 06 failure.
        var fail = stable.ToArray();
        var t0 = fail[^1].Tests.First(t => t.Passed == true && t.Max > t.Min);
        fail[^1] = fail[^1] with { Tests = fail[^1].Tests.Select(t => t == t0 ? t with { Value = t.Max + 1, Passed = false } : t).ToArray() };
        var failRes = VehicleHistory.Analyze(fail);
        check(failRes.Trends.First().Level == FindingLevel.Abnormal && failRes.Trends.First().Text.Contains("vorher in Ordnung"), "New on-board test failure first and flagged");
        check(VehicleHistory.Margin(t0 with { Value = t0.Min }) == 0 && VehicleHistory.Margin(t0 with { Passed = null }) is null, "Margin at the limit is zero, counters have none");

        // Software change.
        var sw = stable.ToArray();
        sw[2] = sw[2] with { CalibrationIds = ["ANDERE-SOFTWARE"] };
        check(VehicleHistory.Analyze(sw).Findings.Any(f => f.Area == "Software"), "Software change between visits noticed");

        // Mixed simulation and real.
        var mixed = stable.Select((s, i) => i == 0 ? s with { Source = ElmVehicleData.Source } : s).ToArray();
        check(VehicleHistory.Analyze(mixed).Findings.Single(f => f.Area == "Herkunft").Level == FindingLevel.Notice, "Mixing simulation with real readings warned");
        check(VehicleHistory.Analyze(mixed).Trends.Count == 0, "Incompatible sources never produce a vehicle trend");

        // HTML escapes and is labelled.
        var html = VehicleHistory.RenderHtml(cleared, "<script>x</script>", new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        check(!html.Contains("<script>x") && html.Contains("&lt;script&gt;") && html.Contains("SIMULATION") && html.Contains("Bordprüfungen im Verlauf"), "History HTML escaped and marked");
        var visit = VisitReport.Render(new(DateTimeOffset.Now, "Q5", "", null, false, null, null, History: cleared));
        check(visit.Contains("Verlauf über mehrere Lesungen") && visit.Contains("Wiederkehrender Fehler") && visit.Contains("class=\"sim\""), "Visit report carries the history");

        check(DtcCatalog.Count > 240 && DtcCatalog.Describe("P0568").Title.Contains("Tempomat") && DtcCatalog.Describe("U0415").Hint.Contains("Tempomat"), "Extended DTC texts include cruise-control causes");
        check(DtcCatalog.Codes.All(c => System.Text.RegularExpressions.Regex.IsMatch(c, "^(P0|P2|U0)[0-9A-F]{3}$")), "Catalog holds generic codes only");
        check(DtcCatalog.Lookup(" p0128 ").Code == "P0128" && DtcCatalog.Lookup("XYZ").Title.StartsWith("Kein gültiger"), "Lookup normalises input and rejects junk");

        // Store: real readings only, chronological, damaged files skipped.
        var dir = Path.Combine(Path.GetTempPath(), "obd-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new VehicleHistoryStore(dir);
            bool simRejected = false; try { store.Add(stable[0]); } catch (ArgumentException) { simRejected = true; }
            check(simRejected && store.Count == 0, "Simulations never enter the history store");
            var real = stable.Select(s => s with { Source = ElmVehicleData.Source }).ToArray();
            foreach (var s in real.Reverse()) store.Add(s);
            store.Add(real[0]);
            File.WriteAllText(Path.Combine(dir, "29991231-000000.json"), "{\"schema\":\"falsch\"}");
            var (loaded, skipped) = store.LoadAll();
            check(loaded.Count == 5 && skipped == 1 && loaded[0].CapturedUtc == real[0].CapturedUtc && loaded[^1].CapturedUtc == real[^1].CapturedUtc, "Store keeps every reading in order and skips damaged files");
            check(Directory.GetFiles(dir).Any(f => f.EndsWith("-1.json")), "Same timestamp does not overwrite");
            check(VehicleHistory.Analyze(loaded).Findings.All(f => f.Area != "Herkunft"), "Real history has no simulation warning");
            File.WriteAllText(Path.Combine(dir, "simulation.json"), VehicleDataFile.Serialize(stable[0]));
            File.WriteAllText(Path.Combine(dir, "broken-values.json"), VehicleDataFile.Serialize(real[0] with { Values = [null!] }));
            check(store.LoadAll() is { Readings.Count: 5, Skipped: 3 }, "Vehicle store skips simulations and null measurements on read");
            var empty = real[0] with { Values = [], Readiness = null, Tests = [], FreezeFrame = [], FreezeFrameDtc = null };
            check(VehicleDataAnalysis.UsedCarVerdict(empty).Level == FindingLevel.NotAssessable &&
                  VisitReport.Render(new(DateTimeOffset.Now, "Test", "", null, false, null, null, empty)).Contains("Fahrzeugdaten nicht bewertbar"),
                "Empty vehicle data cannot give the all-clear, even with an ECU name");
            var undated = new VehicleHistoryStore(Path.Combine(dir, "undated"));
            undated.Add(real[0] with { CapturedUtc = null });
            var unknownTime = undated.LoadAll().Readings.Single();
            var undatedPage = VehicleHistory.RenderHtml(VehicleHistory.Analyze([unknownTime]), "Test", DateTimeOffset.UnixEpoch);
            check(unknownTime.CapturedUtc == null && !undatedPage.Contains("SIMULATION"),
                "A file timestamp cannot substitute for a missing reading time");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        check(new VehicleHistoryStore(dir).LoadAll().Readings.Count == 0, "Missing store folder is an empty history");
    }
}
