using OBDetektiv.Core;

internal static class GarageChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var today = new DateOnly(2026, 12, 22);
        ServiceDue D(int? ik, int? im, DateOnly? ld, int? lk, int? km) => ServicePlan.Due(new("x", ik, im, ld, lk), km, today);
        check(D(15000, 12, new(2026, 3, 1), 100000, 116000).State == ServiceState.Overdue && D(15000, 12, new(2026, 3, 1), 100000, 116000).Text.Contains("1.000 km überfällig"),
            "Oil change overdue by mileage");
        check(D(null, 24, new(2025, 1, 10), null, null).State == ServiceState.Soon && D(null, 24, new(2024, 12, 1), null, null).State == ServiceState.Overdue,
            "Inspection soon and overdue by date");
        check(D(15000, 12, new(2026, 10, 1), 140000, 141000).State == ServiceState.Ok && D(15000, null, null, 100000, null).Text.Contains("Kilometerstand fehlt"),
            "Within interval is ok; missing mileage named");
        check(D(null, null, new(2026, 1, 1), null, null).State == ServiceState.Unknown && D(15000, 12, null, null, 120000).State == ServiceState.Unknown,
            "No interval or never done stays open");
        var plan = ServicePlan.Examples;
        var done = ServicePlan.MarkDone(plan, 0, today, 123456);
        check(done[0].LastDate == today && done[0].LastKm == 123456 && ServicePlan.Parse(ServicePlan.Serialize(done))[0].LastKm == 123456, "Mark done and round trip");
        bool bad = false; try { ServicePlan.Validate([new("", 100, null, null, null)]); } catch (InvalidDataException) { bad = true; }
        bool bad2 = false; try { ServicePlan.Parse("{\"Schema\":\"x\",\"Items\":[]}"); } catch (InvalidDataException) { bad2 = true; }
        check(bad && bad2, "Invalid plans are refused");
        var sorted = ServicePlan.Evaluate([new("a", 15000, null, null, 1000), new("b", 15000, null, null, 100000)], 120000, today);
        check(sorted[0].Item.Name == "a" && sorted[0].State == ServiceState.Overdue, "Most overdue first");

        var readings = VehicleHistoryLab.Series("cleared");
        var faults = FaultHistoryLab.Series();
        var timeline = VehicleTimeline.Build(readings, faults, BatteryHistory.Example(), [new(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), "Wartung", "Thermostat ersetzt", "123.000 km", FindingLevel.NotAssessable)]);
        check(timeline.Count == readings.Count + faults.Count + BatteryHistory.Example().Count + 1 && timeline.Zip(timeline.Skip(1)).All(p => p.First.When >= p.Second.When),
            "Timeline merges all sources newest first");
        var cleared = timeline.Single(e => e.Kind == "Fehlerspeicher" && e.Detail.Contains("nicht mehr gespeichert"));
        check(cleared.Title.EndsWith("leer") && timeline.Any(e => e.Detail.Contains("neu: P0401")), "Timeline names new and gone codes");
    }
}
