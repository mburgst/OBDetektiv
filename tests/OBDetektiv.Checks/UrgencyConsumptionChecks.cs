using OBDetektiv.Core;

internal static class UrgencyConsumptionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var urgent = DtcUrgency.For("P0217");
        check(DtcUrgency.Text("P0217").Contains(urgent.Label) && DtcUrgency.Text("P0217").Contains(urgent.Advice),
            "The plain-text warning includes the urgency and the action");
        check(DtcUrgency.For("P0217").Level == UrgencyLevel.Stop && DtcUrgency.For("P0524").Level == UrgencyLevel.Stop, "Overheating and oil pressure: stop");
        check(DtcUrgency.For("P0300").Level == UrgencyLevel.Soon && DtcUrgency.For("P0299").Level == UrgencyLevel.Soon && DtcUrgency.For("P0101").Level == UrgencyLevel.Soon, "Misfire, boost, MAF: soon");
        check(DtcUrgency.For("P0420").Level == UrgencyLevel.Emission && DtcUrgency.For("P0401").Level == UrgencyLevel.Emission, "Catalyst and EGR flow: emission test");
        check(DtcUrgency.For("P0128").Level == UrgencyLevel.Plan && DtcUrgency.For("P0571").Level == UrgencyLevel.Plan, "Thermostat and cruise: can wait");
        check(DtcUrgency.For("P1234").Level == UrgencyLevel.Unknown && DtcUrgency.For("U0100").Level == UrgencyLevel.Unknown && DtcUrgency.Worst(["P1234", "P0420", "P0300"]) == UrgencyLevel.Soon,
            "Manufacturer codes not guessed; worst level of several codes");

        var faults = VisitReport.FromElm(ElmFaultLab.Run("multi").Result);
        var cards = WorkshopNote.Cards(faults);
        check(cards.Count == 4 && cards[0].Urgency.Level == UrgencyLevel.Soon && cards[^1].Urgency.Level == UrgencyLevel.Emission, "Fault cards sorted by urgency");
        var note = WorkshopNote.Build(faults, true, ElmDataLab.Run("mil-on").Result.Data, new DateTimeOffset(2026, 12, 22, 19, 0, 0, TimeSpan.FromHours(1)), "Audi Q5");
        check(note.StartsWith("SIMULATION") && note.Contains("22.12.2026 19:00") && note.Contains("P0300") && note.Contains("Dringlichkeit: Bald in die Werkstatt") &&
              note.Contains("Freeze Frame: Beim Speichern von P0128") && note.Contains("Sinnvolle nächste Messungen") && !note.Contains("0902"),
            "Workshop note: codes, urgency, freeze frame, checks");
        var picture = OverallPicture.Build(new(DateTimeOffset.Now, "", "", [new("Bestätigt (Mode 03)", true, ["P0128", "P0217"], "")], false, null, null));
        check(picture.Priorities[0].Topic == "P0217" && picture.Priorities[0].Text.Contains("Sofort anhalten"), "Overall picture puts stop codes first");

        var drive = ElmLiveLab.Run("drive-boost-ok").Result.Recording!;
        var fuel = LiveAnalysis.Analyze(drive, EngineKind.Diesel, 2.0, true).Findings.Single(f => f.Area.StartsWith("Verbrauch"));
        check(fuel.Level == FindingLevel.Normal && fuel.Observation.Contains("14,0 l/100 km") && fuel.Observation.Contains("PID 5E"), "Consumption measured from PID 5E");
        var basic = new TelemetryRecording("autodiag.telemetry.v1", "simulation", "x", Enumerable.Range(0, 6).Select(i =>
            new TelemetryFrame(DateTimeOffset.UnixEpoch.AddSeconds(i * 2), ObdMode01.Pids.Select(p => new Measurement(p.Key, p.Label, p.Unit,
                p.Key switch { "speed" => 50, "maf" => 10, "rpm" => 1800, "coolant" => 90, "load" => 30, "map" => 60, "iat" => 20, _ => 14 }, "synthetic")).ToArray())).ToArray());
        var petrol = LiveAnalysis.Analyze(basic, EngineKind.Petrol).Findings.Single(f => f.Area.StartsWith("Verbrauch"));
        var diesel = LiveAnalysis.Analyze(basic, EngineKind.Diesel).Findings.Single(f => f.Area.StartsWith("Verbrauch"));
        check(petrol.Observation.Contains("6,6 l/100 km") && petrol.Observation.Contains("geschätzt") && diesel.Level == FindingLevel.NotAssessable,
            "Petrol estimate from air mass; diesel without 5E not assessed");
        var idle = LiveAnalysis.Analyze(ElmLiveLab.Run("warm-idle").Result.Recording!).Findings;
        check(!idle.Any(f => f.Area.StartsWith("Verbrauch")), "No consumption finding without driving");

        var csv = CsvAutoMapping.Suggest("Time (s),Engine RPM (rpm),Vehicle speed (km/h),Engine fuel rate (l/h),Fuel consumption (l/100km)\n0,800,0,0.8,0\n");
        check(csv.Columns.Any(c => c.Metric == "fuel-rate" && c.Header.StartsWith("Engine fuel rate")) && csv.Unmatched.Contains("Fuel consumption (l/100km)"), "CSV: fuel rate mapped, l/100 km not");
    }
}
