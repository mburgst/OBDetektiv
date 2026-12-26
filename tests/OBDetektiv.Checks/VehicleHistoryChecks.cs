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
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        check(new VehicleHistoryStore(dir).LoadAll().Readings.Count == 0, "Missing store folder is an empty history");
    }
}
