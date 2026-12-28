using OBDetektiv.Core;

internal static class OfflineReportChecks
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        var date = new DateOnly(2026, 4, 1);
        var item = new ServiceItem("Filter & Öl", 10000, 1, date.AddMonths(-1), 20000);
        var marked = ServicePlan.MarkDone([item, item with { Name = "Luftfilter" }], 0, date, null);
        check(marked[0].LastKm == 20000 && marked[0].LastDate == date && marked[1].LastDate == item.LastDate,
            "Unknown mileage retains the last observation on just the selected service");
        var late = ServicePlan.Due(item, null, date.AddDays(1));
        check(late.State == ServiceState.Overdue && late.Text.Contains("seit 1 Tag ") && late.KmLeft == null,
            "One day overdue with unknown mileage");
        try { ServicePlan.PathFor(new string('F', 32)); check(false, "Uppercase profile folder"); }
        catch (ArgumentException) { check(true, "Only canonical profile folder names"); }
        var services = new[] { late, ServicePlan.Due(item, 29999, date), ServicePlan.Due(marked[0] with { IntervalMonths = 4 }, 20000, date),
            ServicePlan.Due(item with { LastDate = null, LastKm = null }, null, date) };
        var instant = DateTimeOffset.UnixEpoch;
        var one = new FaultReading(instant, true, [new("confirmed", true, ["P0128"])]);
        var two = one with { CapturedUtc = instant.AddDays(1), Sets = [new("confirmed", false, [])] };
        var faults = FaultHistory.Analyze([two, one]);
        var visits = VehicleHistoryLab.Run("stable").Result;
        var fromFaults = VehicleFileReport.Render("Demo", instant, services, [], null, faults);
        check(fromFaults.Contains("SIMULATION") && fromFaults.Contains("<h2>Fehlercode-Verlauf") &&
            !fromFaults.Contains("<h2>Verlauf über mehrere") && fromFaults.Contains("Filter &amp;") &&
            services.All(s => fromFaults.Contains(System.Net.WebUtility.HtmlEncode(ServicePlan.Label(s.State)))), "Service states and simulated fault history alone");
        var single = VehicleFileReport.Render("", instant, [], [], visits with { Rows = visits.Rows.Take(1).ToArray() },
            FaultHistory.Analyze([one]));
        check(!single.Contains("<h2>Fehlercode-Verlauf") && !single.Contains("<h2>Verlauf über mehrere"),
            "A single observation does not establish a history section");
        foreach (var invalid in new[] { one with { CapturedUtc = default }, one with { Sets = [] },
            one with { Sets = Enumerable.Repeat(one.Sets[0], 4).ToArray() } })
        {
            try { FaultHistoryStore.Parse(FaultHistoryStore.Serialize(invalid)); check(false, "Invalid stored reading"); }
            catch (InvalidDataException) { check(true, "Cannot store invalid time or number of fault lists"); }
        }

        var malformed = System.Text.Json.Nodes.JsonNode.Parse(FaultHistoryStore.Serialize(one))!;
        malformed["reading"]!["sets"] = null;
        try { FaultHistoryStore.Parse(malformed.ToJsonString()); check(false, "Missing lists in archive"); }
        catch (InvalidDataException) { check(true, "Null fault lists are not negative results"); }

        var unused = VisitBattery.From(ElmBatteryLab.Run("flat").Result);
        check(unused.CapturedUtc == null && unused.Points.Count == 0, "Voltage stop before first battery sample");
        var input = new VisitReportInput(instant, "Demo", "", null, false, null, null,
            History: visits, FaultHistory: faults, Service: services);
        var html = VisitReport.Render(input);
        check(html.Contains("<h2>Fehlercode-Verlauf") && html.Contains("<h2>Verlauf über mehrere"),
            "Combined visit presents both histories");
        var path = Path.Combine(root, "visit.txt");
        try { VisitReport.Save(path, input); check(false, "Wrong report suffix"); }
        catch (ArgumentException) { check(!File.Exists(path), "Reject non-HTML destination before writing"); }

        var sample = Telemetry.MakeDemo(6, true);
        string Chart(double speed, double? coolant) => VisitReport.DriveChart(sample with {
            Frames = sample.Frames.Select(f => f with { Values = f.Values.Select(m => m.Id switch {
                "speed" => m with { Value = speed }, "coolant" => m with { Value = coolant }, _ => m }).ToArray() }).ToArray() });
        check(Chart(70, 90).Contains("<svg") && Chart(70, null) == "" && Chart(2000, 90) == "" &&
            Chart(70, double.MaxValue) == "", "Chart requires a finite bounded scale and measured temperature");
    }
}
