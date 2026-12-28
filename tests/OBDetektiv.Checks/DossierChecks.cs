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

internal static class TripChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var t0 = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
        TelemetryFrame F(int s, double speed, double? fuel, double coolant) => new(t0.AddSeconds(s),
            new List<Measurement> { new("speed", "v", "km/h", speed, "ok"), new("coolant", "c", "°C", coolant, "ok") }
                .Concat(fuel is { } x ? [new Measurement("fuel-rate", "f", "l/h", x, "ok")] : []).ToArray());
        var frames = new List<TelemetryFrame>();
        for (int s = 0; s <= 600; s++) frames.Add(F(s, s < 200 ? 50 : s < 500 ? 120 : 0, 6, Math.Min(90, 60 + s / 5.0)));
        var t = TripSummary.Build(frames)!;
        check(Math.Abs(t.DistanceKm - (50 * 200 + 120 * 300) / 3600.0) < 0.3 && Math.Abs(t.MovingMinutes - 500 / 60.0) < 0.1 && Math.Abs(t.IdleMinutes - 100 / 60.0) < 0.1,
            "Trip: distance, moving and idle time");
        check(Math.Abs(t.CityShare - 0.4) < 0.01 && Math.Abs(t.MotorwayShare - 0.6) < 0.01 && t.MaxKmh == 120, "Trip: town and motorway shares");
        check(t.FuelLitres is { } l && Math.Abs(l - 1.0) < 0.01 && t.LitresPer100 is { } p && Math.Abs(p - 1.0 / t.DistanceKm * 100) < 0.2, "Trip: fuel litres and l/100 km");
        check(t.CoolantMinWarm == 80 && t.CoolantMax == 90, "Trip: coolant after warm-up");
        var noFuel = TripSummary.Build(frames.Select((f, i) => i < 100 ? f : F(i, i < 200 ? 50 : i < 500 ? 120 : 0, null, 85)).ToList())!;
        check(noFuel.FuelLitres is null && noFuel.LitresPer100 is null, "Trip: partial fuel data is not summed");
        var gap = frames.Take(300).Concat(frames.Skip(400).Select(f => f)).ToList();
        var tg = TripSummary.Build(gap)!;
        check(tg.Gaps == 1 && tg.DistanceKm < t.DistanceKm && TripSummary.Finding(gap)!.Meaning.Contains("Lücke"), "Trip: gaps skipped and named");
        check(TripSummary.Build(frames.Select(f => F((int)(f.CapturedAt - t0).TotalSeconds, 0, null, 70)).ToList()) is null, "Trip: standstill recording has no trip");
        var sparse = Enumerable.Range(0, 13).Select(i => F(i * 10, 60, i < 6 ? 3 : 9, 90)).ToList();
        var dense = sparse.Concat(Enumerable.Range(0, 5).Select(i => F(i * 10 + 5, 60, 3, 90))).OrderBy(x => x.CapturedAt).ToList();
        var a = TripSummary.Build(sparse)!;
        var b = TripSummary.Build(dense)!;
        check(Math.Abs(a.Driving.PerHundred!.Value - b.Driving.PerHundred!.Value) < 1e-8 && b.Driving.Seconds == 120,
            "Fuel: doubling the sample rate in one segment does not bias the result");
        check(t.Driving.PerHundred < t.Total.PerHundred && tg.Total.Seconds == 499,
            "Fuel: idle fuel only counts towards total and a 101 second gap is excluded");
        var missing = TripSummary.Build(sparse.Select((f,i) => i == 6 ? F(60, 60, null, 90) : f).ToArray())!;
        check(missing.Total.Seconds == 100 && missing.Driving.Intervals == 10, "Fuel: missing value excludes both adjacent intervals");
        var finding = TripSummary.Finding(frames)!;
        check(finding.Area == "Fahrtübersicht" && finding.Observation.Contains("Autobahn 60 %") && finding.Observation.Contains("l/100 km"), "Trip: plain-language finding");
    }
}

internal static class LiveTileChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var frame = new TelemetryFrame(DateTimeOffset.Now, [
            new("rpm", "Drehzahl", "1/min", 812.5, "ok"), new("voltage", "Spannung", "V", 11.2, "ok"),
            new("coolant", "Kühlmittel", "°C", 88.4, "ok"), new("oil", "Motoröl", "°C", null, "unsupported"), new("maf", "Luftmasse", "g/s", 4.25, "ok")]);
        var t = LiveTiles.From(frame);
        check(t[0].Id == "coolant" && t[0].Value == "88" && t.Single(x => x.Id == "voltage").Value == "11,20" && t.Single(x => x.Id == "maf").Value == "4,3", "Tiles: order and German formatting");
        check(t.Single(x => x.Id == "oil") is { Value: "—", State: "nicht unterstützt", Level: FindingLevel.NotAssessable }, "Tiles: missing value stays missing, never 0");
        check(t.Single(x => x.Id == "voltage").Level == FindingLevel.Abnormal && t[0].Level == FindingLevel.Normal, "Tiles: generic ranges for coolant and voltage");
        check(LiveTiles.From(null).Count == 0 && LiveTiles.StateText("no-response") == "keine Antwort", "Tiles: empty and state texts");
    }
}

internal static class DtcSearchChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var thermo = DtcCatalog.Search("Thermostat");
        check(thermo.Count >= 1 && thermo[0].Code == "P0128", "DTC search: Thermostat finds P0128 first");
        check(DtcCatalog.Search("kuehlmittel thermostat").Any(h => h.Code == "P0128") && DtcCatalog.Search("KÜHLMITTEL").Count >= 2, "DTC search: case and umlaut spelling ignored");
        check(DtcCatalog.Search("xyzunbekannt").Count == 0 && DtcCatalog.Search("a").Count == 0 && DtcCatalog.Search("").Count == 0, "DTC search: nothing guessed, short input ignored");
        check(DtcCatalog.Search("e", 500).Count == 0 && DtcCatalog.Search("Sonde", 3).Count <= 3, "DTC search: limit respected");
        check(DtcCatalog.LooksLikeCode("p0128") && DtcCatalog.LooksLikeCode("P01") && !DtcCatalog.LooksLikeCode("Thermostat") && !DtcCatalog.LooksLikeCode("Batterie"), "DTC search: code shape told apart from words");
    }
}

internal static class CoolingCodeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(DtcCatalog.Search("Thermostat").Select(h => h.Code).Intersect(["P0128", "P0597", "P0598", "P0599", "P2181"]).Count() == 5, "Cooling codes: thermostat search finds all five");
        check(DtcUrgency.For("P0217").Level == UrgencyLevel.Stop && DtcUrgency.For("P0526").Level == UrgencyLevel.Soon && DtcUrgency.For("P0597").Level == UrgencyLevel.Plan, "Cooling codes: urgency");
        check(DtcGuide.For("P0598").Checks.Any(c => c.Id == "thermostat-stand") && DtcGuide.For("P244B").Checks.Any(c => c.Id == "vehicle-data"), "Cooling codes: fitting checks");
        check(!DtcCatalog.Describe("P2181").Title.StartsWith("Allgemeiner") && !DtcCatalog.Describe("P244A").Title.StartsWith("Allgemeiner") && DtcCatalog.Count >= 265, "Cooling codes: own texts present");
    }
}

internal static class VisitSummaryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var drive = ElmLiveLab.Run("drive-boost-low").Result.Recording!;
        var faults = VisitReport.FromElm(ElmFaultLab.Run("multi").Result);
        var due = ServicePlan.Evaluate([new("Ölwechsel", 15000, 12, new(2025, 1, 1), 100000)], 120000, new DateOnly(2026, 12, 23));
        var input = new VisitReportInput(new DateTimeOffset(2026, 12, 23, 19, 0, 0, TimeSpan.FromHours(1)), "Q5 WVWZZZ1KZ6W000001", "Anzeige fällt auf der Autobahn", faults, true, drive, 4,
            Engine: EngineKind.Diesel, DisplacementLiters: 2.0, Turbo: true, Service: due);
        var text = VisitSummary.Text(input);
        check(text.StartsWith("OBDetektiv – Kurzbericht vom 23.12.2026 19:00") && text.Contains("SIMULATION") && !text.Contains("WVWZZZ1KZ6W000001"), "Summary: header, simulation, VIN hidden");
        check(text.Contains("Zuerst:") && text.Contains("1. ") && text.Contains("P0300") && text.Contains("Nächster Schritt:"), "Summary: priorities numbered with next step");
        check(text.Contains("Fahrt: ") && text.Contains("lwechsel: überfällig") && text.Contains("Notizen: Anzeige fällt"), "Summary: trip, maintenance and notes");
        var empty = VisitSummary.Text(new VisitReportInput(DateTimeOffset.Now, "", "", null, false, null, null));
        check(empty.Contains("Nicht gemacht: ") && !empty.Contains("Zuerst:") && !empty.Contains("SIMULATION"), "Summary: nothing done is named, not called fine");
    }
}

internal static class DriveChartChecks
{
    internal static TelemetryRecording Drive()
    {
        var t0 = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
        var frames = new List<TelemetryFrame>();
        for (int s = 0; s <= 1200; s += 10)
        {
            double speed = s < 300 ? 50 : s < 900 ? 130 : 30;
            double cool = s < 300 ? Math.Min(90, 40 + s / 5.0) : s < 900 ? 90 - Math.Min(18, (s - 300) / 20.0) : 72 + (s - 900) / 30.0;
            frames.Add(new(t0.AddSeconds(s), [new("speed", "v", "km/h", speed, "ok"), new("coolant", "c", "°C", cool, "ok"), new("rpm", "n", "1/min", 2000, "ok")]));
        }
        return new("autodiag.telemetry.v1", "simulation", "Test", frames);
    }

    internal static void Run(Action<bool, string> check)
    {
        var svg = VisitReport.DriveChart(Drive());
        check(svg.Contains("Kühlmittel und Geschwindigkeit") && svg.Contains("class=\"spd\"") && svg.Contains("40 °C") && svg.Contains("100 °C") && svg.Contains(">160<") && svg.Contains(">40<"), "Drive chart: zoomed coolant scale and speed axis");
        var stand = Drive() with { Frames = Drive().Frames.Select(f => f with { Values = f.Values.Select(v => v.Id == "speed" ? v with { Value = 0 } : v).ToArray() }).ToArray() };
        check(VisitReport.DriveChart(stand) == "", "Drive chart: none for standstill recordings");
        var gap = Drive() with { Frames = Drive().Frames.Select(f => f with { Values = f.Values.Select(v => v.Id == "coolant" && f.CapturedAt.Second == 0 && f.CapturedAt.Minute == 5 ? v with { Value = null, Quality = "no-response" } : v).ToArray() }).ToArray() };
        check(System.Text.RegularExpressions.Regex.Matches(VisitReport.DriveChart(gap), " M").Count >= 2, "Drive chart: missing value breaks the line, never drawn as 0");
    }
}

internal static class KeyOnChecks
{
    static TelemetryRecording Rec(params Dictionary<string, double?>[] frames)
    {
        var t0 = new DateTimeOffset(2026, 12, 24, 7, 0, 0, TimeSpan.Zero);
        return new("autodiag.telemetry.v1", ElmLive.SimulationSource, "Test", frames.Select((d, i) => new TelemetryFrame(t0.AddSeconds(2 * i),
            ObdMode01.Live(true).Select(p => d.TryGetValue(p.Key, out var v) ? new Measurement(p.Key, p.Label, p.Unit, v, v is null ? "unsupported" : "ok")
                : new Measurement(p.Key, p.Label, p.Unit, null, "unsupported")).ToArray())).ToArray());
    }
    static LiveFinding? K(TelemetryRecording r) => LiveAnalysis.Analyze(r).Findings.SingleOrDefault(f => f.Area.StartsWith("Sensorabgleich"));

    internal static void Run(Action<bool, string> check)
    {
        var ok = new Dictionary<string, double?> { ["rpm"] = 0, ["speed"] = 0, ["map"] = 98, ["baro"] = 97, ["coolant"] = 6, ["iat"] = 5, ["ambient"] = 4, ["oil"] = 6 };
        check(K(Rec(ok, ok)) is { Level: FindingLevel.Normal }, "Key on: matching sensors are normal");
        var map = new Dictionary<string, double?>(ok) { ["map"] = 115 };
        check(K(Rec(map, map)) is { Level: FindingLevel.Abnormal } f && f.Meaning.Contains("18 kPa"), "Key on: intake pressure far from barometric is abnormal");
        var warmSun = new Dictionary<string, double?>(ok) { ["iat"] = 25 };
        check(K(Rec(warmSun)) is { Level: FindingLevel.Notice }, "Key on: temperature spread after rest is a notice");
        var warm = new Dictionary<string, double?>(ok) { ["coolant"] = 85, ["iat"] = 30 };
        check(K(Rec(warm)) is { Level: FindingLevel.Normal } w && w.Meaning.Contains("kaltem Motor"), "Key on: warm engine temperatures not compared");
        var running = new Dictionary<string, double?>(ok) { ["rpm"] = 800, ["map"] = 35 };
        check(K(Rec(running, running)) is null, "Key on: no finding without engine-off frames");
        var noBaro = new Dictionary<string, double?>(ok) { ["baro"] = null };
        check(K(Rec(noBaro)) is { } nb && nb.Observation.Contains("PID 33 fehlt"), "Key on: missing barometric pressure is named");
        var mapOnly = new Dictionary<string, double?> { ["rpm"] = 0, ["speed"] = 0, ["map"] = 115 };
        var baroOnly = new Dictionary<string, double?> { ["rpm"] = 0, ["speed"] = 0, ["baro"] = 97 };
        check(K(Rec(mapOnly))?.Level == FindingLevel.NotAssessable, "Key on: one pressure alone cannot establish agreement");
        check(K(Rec(mapOnly, baroOnly))?.Level == FindingLevel.NotAssessable, "Key on: separate frames cannot manufacture a pressure pair");
        check(K(Rec(mapOnly, ok))?.Level == FindingLevel.Normal, "Key on: a lone outlier never changes the paired pressure comparison");
        check(K(Rec(map, new(map) { ["map"] = 79 }))?.Level == FindingLevel.Abnormal, "Key on: opposite pressure deviations cannot cancel");
        check(K(Rec(new Dictionary<string, double?>(ok) { ["speed"] = null })) is null, "Key on: missing speed does not establish standstill");
        var shortRun = new Dictionary<string, double?>(running) { ["voltage"] = 14 };
        foreach (var recording in new[] { Rec(shortRun), Rec(shortRun, shortRun) })
            check(LiveAnalysis.Analyze(recording).Findings.Single(f => f.Area == "Bordnetz / Batterie").Level == FindingLevel.NotAssessable,
                "Voltage: too few running samples and no engine-off sample are not assessable");
    }
}
