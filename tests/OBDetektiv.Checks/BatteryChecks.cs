using OBDetektiv.Core;

internal static class BatteryChecks
{
    private static FindingLevel L(string scenario, string area) => ElmBatteryLab.Run(scenario).Result.Findings.Single(f => f.Area.StartsWith(area)).Level;

    internal static void Run(Action<bool, string> check)
    {
        foreach (var (id, _) in ElmBatteryLab.Scenarios) check(ElmBatteryLab.Run(id).Passed, $"Battery lab {id} passes");
        var good = ElmBatteryLab.Run("good").Result;
        check(good.Points.Count > 100 && good.Points.Min(p => p.Volts) < 10.6, "Fast sampling captures the cranking dip");
        check(L("good", "Ruhespannung") == FindingLevel.Normal && L("good", "Startspannung") == FindingLevel.Normal && L("good", "Ladespannung") == FindingLevel.Normal, "Good battery without findings");
        check(L("weak", "Startspannung") == FindingLevel.Abnormal && L("weak", "Ruhespannung") == FindingLevel.Notice, "Weak battery flagged");
        check(L("no-charge", "Ladespannung") == FindingLevel.Abnormal, "Missing charge flagged");
        check(L("no-start", "Startspannung") == FindingLevel.NotAssessable, "No crank is not assessable");
        var flat = ElmBatteryLab.Run("flat").Result;
        check(flat.Points.Count == 0 && flat.Message.Contains("laden"), "Flat battery: no test, advice to charge");
        var timeout = ElmBatteryLab.Run("timeout").Result;
        check(timeout.State == "timeout" && timeout.Points.Count > 5, "Timeout keeps earlier values");
        var t = good.Trace;
        foreach (var scenario in new[] { "busy", "silent", "close" })
        {
            var adapter = ElmLab.Run(scenario).Result;
            var unavailable = ElmBatteryTest.ReviewSimulation(t with { Adapter = adapter, Samples = [] });
            check(unavailable.Points.Count == 0 &&
                unavailable.State == (scenario == "close" ? "close-failed" : adapter.State),
                $"Adapter stop {scenario} is not an empty successful measurement");
        }
        var lateStart = Enumerable.Range(0, 12).Select(i => new BatteryPoint(i, i == 10 ? 10 : 12.5)).ToArray();
        check(ElmBatteryTest.Measure(lateStart) is { Cranked: true, Charge: null } &&
            ElmBatteryTest.Analyze(lateStart).Single(f => f.Area.StartsWith("Ladespannung")).Level == FindingLevel.NotAssessable,
            "A late dip without recovery samples leaves charging unknown");
        foreach (var (outcome, hex, expected) in new[]
        {
            ("interrupted", "31", "interrupted"), ("incomplete", "", "timeout"),
            ("incomplete", "31", "incomplete"), ("received", "3F0D3E", "invalid"),
            ("ok", "31", "invalid")
        })
        {
            var stopped = t with { Samples = [new(0, new("ATRV", outcome, hex, null))] };
            check(ElmBatteryTest.ReviewSimulation(stopped) is { Points.Count: 0 } result && result.State == expected,
                $"Battery stop {outcome} with {hex.Length / 2} bytes cannot create a reading");
        }
        var shuffled = t with { Samples = t.Samples.Reverse().ToArray() };
        bool rejected = false; try { ElmBatteryTest.ReviewSimulation(shuffled); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "Out-of-order samples rejected");
        check(!ElmBatteryTest.ValidSeconds(5) && !ElmBatteryTest.ValidSeconds(120) && ElmBatteryTest.ValidSeconds(30), "Test duration bounded");
        check(DtcCatalog.Describe("P0128").Title.Contains("Thermostat") && DtcCatalog.Describe("P1234").Title.StartsWith("Hersteller") && DtcCatalog.Count > 80, "DTC texts known and manufacturer codes not guessed");
    }
}

internal static class VehicleCompareChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var before = ElmDataLab.Run("mil-on").Result.Data!;
        var after = ElmDataLab.Run("recently-cleared").Result.Data!;
        var round = VehicleDataFile.Parse(VehicleDataFile.Serialize(before));
        check(round.FreezeFrameDtc == "P0128" && round.Readiness!.MilRequested && round.Values.Count == before.Values.Count, "Vehicle data survives save and load");
        var cmp = VehicleDataFile.Compare(before, after);
        check(cmp.Single(f => f.Area == "Löschen").Level == FindingLevel.Notice, "Clearing between readings detected");
        check(cmp.Single(f => f.Area == "Motorkontrollleuchte").Observation.Contains("nachher aus"), "MIL change reported");
        check(cmp.Single(f => f.Area == "Bereitschaft").Level == FindingLevel.Notice, "Open monitors after repair noticed");
        var fail = ElmDataLab.Run("mode06-fail").Result.Data!;
        var ok = ElmDataLab.Run("diesel").Result.Data!;
        check(VehicleDataFile.Compare(fail, ok).Single(f => f.Area == "Bordprüfungen").Observation.StartsWith("Wieder innerhalb"), "Fixed on-board test confirmed");
        check(!VehicleDataFile.Compare(fail, ok).Any(f => f.Meaning.Contains("bestätigt die Reparatur")), "Do not infer repair from passing self-test");
        check(VehicleDataFile.Compare(fail, fail).Single(f => f.Area == "Bordprüfungen").Level == FindingLevel.Abnormal, "Persistent failing self-test remains abnormal");
        check(VehicleDataFile.Compare(fail, ok with { Source = ElmVehicleData.Source }).Single().Level == FindingLevel.NotAssessable, "Do not compare simulation and experimental data");
        check(VehicleDataFile.Compare(fail, ok with { CalibrationIds = ["different"] }).Single().Area == "Software", "Calibration change prevents cross-software judgement");
        check(VehicleDataFile.Compare(ok, fail).Single(f => f.Area == "Bordprüfungen").Level == FindingLevel.Abnormal, "New failed test flagged");
        bool rejected = false; try { VehicleDataFile.Parse("{\"schema\":\"x\",\"data\":null}"); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "Foreign file rejected");
        var html = VisitReport.Render(new(DateTimeOffset.Parse("2026-12-20T10:00:00+01:00"), "Q5", "", null, false, null, null, null, ElmBatteryLab.Run("weak").Result));
        check(html.Contains("Batterie- und Starttest") && html.Contains("SIMULATION"), "Visit report includes battery test");
    }
}

internal static class UsedCarChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(VehicleDataAnalysis.UsedCarVerdict(ElmDataLab.Run("diesel").Result.Data!).Level == FindingLevel.Normal, "Used-car check clean for healthy diesel");
        var cleared = VehicleDataAnalysis.UsedCarVerdict(ElmDataLab.Run("recently-cleared").Result.Data!);
        check(cleared.Level == FindingLevel.Notice && cleared.Text.Contains("Seit dem letzten Löschen"), "Used-car check asks about recent clearing");
        check(VehicleDataAnalysis.UsedCarVerdict(ElmDataLab.Run("mil-on").Result.Data!).Level == FindingLevel.Abnormal, "Used-car check flags MIL");
    }
}
