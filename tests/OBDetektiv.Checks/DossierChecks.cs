using OBDetektiv.Core;

internal static class DossierChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var s = VehicleHistoryLab.Series("stable")[0];
        VehicleDataSnapshot With(params (string Key, double? Value)[] set) => s with
        {
            Values = s.Values.Where(v => !set.Any(x => x.Key == v.Key)).Concat(set.Where(x => x.Value is not null)
                .Select(x => s.Values.First(v => v.Key == "odometer") with { Key = x.Key, Value = x.Value })).ToArray()
        };
        LiveFinding? M(VehicleDataSnapshot d) => VehicleDataAnalysis.Analyze(d).SingleOrDefault(f => f.Area == "Kilometerstand");
        var ok = M(With(("odometer", 150000), ("clear-distance", 3000), ("mil-distance", 0)));
        check(ok is { Level: FindingLevel.Normal } && ok.Observation.Contains("150.000 km"), "Mileage: consistent counters are normal");
        var bad = M(With(("odometer", 1200), ("clear-distance", 3000)));
        check(bad is { Level: FindingLevel.Abnormal } && bad.Observation.Contains("3.000 km") && !bad.Meaning.Contains("tauschen"), "Mileage: clear distance above odometer is abnormal");
        var badMil = M(With(("odometer", 1200), ("mil-distance", 5000), ("clear-distance", null)));
        check(badMil is { Level: FindingLevel.Abnormal } && badMil.Observation.Contains("Motorleuchte"), "Mileage: MIL distance above odometer is abnormal");
        var none = M(With(("odometer", null), ("clear-distance", 800)));
        check(none is { Level: FindingLevel.NotAssessable } && none.NextStep.Contains("800 km"), "Mileage: without A6 the dashboard check is named");
        check(M(With(("odometer", null), ("clear-distance", null), ("mil-distance", null))) is null, "Mileage: no counters, no finding");
        check(M(With(("odometer", 1000), ("clear-distance", 65535))) is { Level: FindingLevel.Normal }, "Mileage: saturated counter is not a contradiction");

        var today = new DateOnly(2026, 12, 22);
        var due = ServicePlan.Evaluate([new("Ölwechsel", 15000, 12, new(2025, 1, 1), 100000), new("HU <b>", null, 24, null, null)], 120000, today);
        var timeline = VehicleTimeline.Build(VehicleHistoryLab.Series("cleared"), FaultHistoryLab.Series(), BatteryHistory.Example(), []);
        var vh = VehicleHistory.Analyze(VehicleHistoryLab.Series("cleared"));
        var fh = FaultHistory.Analyze(FaultHistoryLab.Series());
        var html = VehicleFileReport.Render("Testauto", new DateTimeOffset(2026, 12, 22, 20, 0, 0, TimeSpan.FromHours(1)), due, timeline, vh, fh);
        check(html.Contains("<h1>Fahrzeugakte</h1>") && html.Contains("lwechsel") && html.Contains("berf") && html.Contains("HU &lt;b&gt;"), "Dossier: maintenance table, escaped");
        check(html.Contains("Chronik") && html.Contains("P0401") && html.Contains("SIMULATION"), "Dossier: timeline, fault codes and simulation banner");
        check(!System.Text.RegularExpressions.Regex.IsMatch(html, "WAU[A-Z0-9]{14}") && html.Contains("keine Fahrgestellnummer"), "Dossier: no VIN, privacy note");
        var empty = VehicleFileReport.Render("", DateTimeOffset.Now, [], [], null, null);
        check(empty.Contains("Kein Wartungsplan") && empty.Contains("Noch nichts gespeichert") && !empty.Contains("SIMULATION"), "Dossier: empty file states what is missing");
        bool refused = false; try { VehicleFileReport.Render(new string('x', 200), DateTimeOffset.Now, [], [], null, null); } catch (ArgumentException) { refused = true; }
        check(refused, "Dossier: overlong vehicle text refused");
    }
}

internal static class VinMaskChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const string vin = "WVWZZZ1KZ6W000001"; // neutral test pattern, not a real vehicle
        check(VinMask.Apply($"Golf {vin} Benziner") == $"Golf {VinMask.Placeholder} Benziner" && VinMask.Apply(vin.ToLowerInvariant()) == VinMask.Placeholder, "VIN: hidden, also lower case");
        check(VinMask.Apply("12345678901234567") == "12345678901234567" && VinMask.Apply("ABCDEFGHJKLMNPRST") == "ABCDEFGHJKLMNPRST", "VIN: plain number or word kept");
        check(VinMask.Apply("WVWZZZ1KZ6W0000012") == "WVWZZZ1KZ6W0000012" && VinMask.Apply("WVWZZZ1KZ6O000001") == "WVWZZZ1KZ6O000001", "VIN: 18 characters or letter O kept");
        check(VinMask.Apply("DEMO-CALID-0001 · 2.0 TDI · 150.000 km") == "DEMO-CALID-0001 · 2.0 TDI · 150.000 km", "VIN: ordinary report text unchanged");
        var html = VehicleFileReport.Render("Q5 " + vin, DateTimeOffset.Now, [new(new("Zahnriemen " + vin, 120000, null, null, null), ServiceState.Unknown, "offen", null, null)],
            [new(DateTimeOffset.Now, "Archiv", "Kaufvertrag " + vin, vin, FindingLevel.NotAssessable)], null, null);
        check(!html.Contains(vin) && html.Contains("Fahrgestellnummer ausgeblendet"), "VIN: vehicle file hides it in profile, maintenance and timeline");
        var note = WorkshopNote.Build([], false, null, DateTimeOffset.Now, "Auto " + vin);
        check(!note.Contains(vin), "VIN: workshop note hidden");
        var sheet = new OfflineTestSheet("Standprotokoll", "Test"); sheet.Text("Notiz · " + vin);
        check(!sheet.Finish().Contains(vin), "VIN: stand protocol note hidden");
    }
}

internal static class Round18Checks
{
    internal static void Run(Action<bool, string> check)
    {
        var today = new DateOnly(2026, 12, 23);
        var due = ServicePlan.Evaluate([new("Ölwechsel", 15000, 12, new(2025, 1, 1), 100000), new("HU", null, 24, null, null)], 120000, today);
        var html = VisitReport.Render(new(DateTimeOffset.Now, "Testauto", "", null, false, null, null, Service: due));
        check(html.Contains("<h2>Wartung</h2>") && html.Contains("lwechsel") && html.Contains("class=\"bad\""), "Report: overdue maintenance listed");
        var fine = ServicePlan.Evaluate([new("Ölwechsel", 15000, 12, new(2026, 10, 1), 118000)], 120000, today);
        check(VisitReport.Render(new(DateTimeOffset.Now, "", "", null, false, null, null, Service: fine)).Contains("Nichts überfällig"), "Report: nothing due says so");
        check(!VisitReport.Render(new(DateTimeOffset.Now, "", "", null, false, null, null, Service: ServicePlan.Evaluate(ServicePlan.Examples, null, today))).Contains("<h2>Wartung</h2>"), "Report: no section without entries");

        var fh = FaultHistory.Analyze(FaultHistoryLab.Series());
        var any = fh.Codes.First(c => c.Trend is not (FaultTrend.Gone or FaultTrend.Once));
        check(FaultHistory.CardText(fh, any.Code).StartsWith("Verlauf: ") && FaultHistory.CardText(null, any.Code) == "" && FaultHistory.CardText(fh, "P9999") == "", "Fault card: history line only with a trend");
    }
}
