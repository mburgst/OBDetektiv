using OBDetektiv.Core;

internal static class VehicleDataChecks
{
    private static LiveFinding F(string scenario, string area) =>
        VehicleDataAnalysis.Analyze(ElmDataLab.Run(scenario).Result.Data!).Single(f => f.Area.StartsWith(area));

    internal static void Run(Action<bool, string> check)
    {
        foreach (var (id, _) in ElmDataLab.Scenarios) check(ElmDataLab.Run(id).Passed, $"Vehicle data lab {id} passes");
        var diesel = ElmDataLab.Run("diesel");
        var d = diesel.Result.Data!;
        check(!diesel.Commands.Contains("0902"), "VIN is never requested");
        check(diesel.Commands.Count(c => c == "0100") == 1, "Route bitmap read once");
        check(d.Values.Single(v => v.Key == "rail").Value == 400 && d.Values.Single(v => v.Key == "ambient").Value == 5, "Rail pressure and ambient temperature decoded");
        check(d.Values.Single(v => v.Key == "obd-standard").Text == "EOBD (Europa)" && d.Values.Single(v => v.Key == "fuel-type").Text == "Diesel", "OBD standard and fuel type as text");
        check(d.Values.Single(v => v.Key == "dpf1-raw") is { Value: null, Quality: "raw" }, "Complex DPF PID kept as raw bytes, not guessed");
        check(d.CalibrationIds.SequenceEqual(["DEMO-CALID-0001"]) && d.Cvns.SequenceEqual(["1A2B3C4D"]) && d.EcuName == "ECM-EngineControl", "Mode 09 ids decoded");
        check(d.Tests.Count == 5 && d.Tests.Count(t => t.Passed == null) == 2, "Mode 06 results decoded, misfire counters not rated");
        check(d.FreezeFrameDtc is null && !diesel.Commands.Any(c => c.StartsWith("02")), "No freeze frame requested without stored DTC");
        check(d.Readiness is { MilRequested: false, IgnitionType: "compression" }, "Readiness decoded as diesel without MIL");

        check(F("diesel", "Motorkontroll").Level == FindingLevel.Normal && F("diesel", "Bordprüfungen").Level == FindingLevel.Normal, "Healthy diesel without findings");
        check(F("recently-cleared", "Seit dem letzten").Level == FindingLevel.Notice && F("recently-cleared", "Bereitschaft").Level == FindingLevel.Notice, "Recently cleared memory and open monitors noticed");
        var mil = ElmDataLab.Run("mil-on").Result.Data!;
        check(mil.FreezeFrameDtc == "P0128" && mil.FreezeFrame.Single(v => v.Key == "coolant").Value == 70, "Freeze frame DTC and conditions decoded");
        check(F("mil-on", "Motorkontroll").Level == FindingLevel.Abnormal && F("mil-on", "Freeze").Observation.Contains("Thermostat"), "MIL on flagged and freeze frame explained");
        check(F("mode06-fail", "Bordprüfungen").Level == FindingLevel.Abnormal, "Failed on-board test flagged");
        var minimal = ElmDataLab.Run("minimal").Result.Data!;
        check(minimal.Tests.Count == 0 && minimal.NotAnswered.Any(n => n.Contains("Bordprüfungen")) && F("minimal", "Bordprüfungen").Level == FindingLevel.NotAssessable, "Unanswered services stay distinct from empty");
        var timeout = ElmDataLab.Run("timeout").Result;
        check(timeout.State == "timeout" && timeout.Data!.Values.Any(v => v.Key == "coolant") && !timeout.Trace.Requests.Any(r => r.Command == "010D"), "Timeout stops without retry and keeps earlier values");
        check(ElmDataLab.Run("close").Result is { State: "close-failed", Data: null }, "Unclear port release gives no data");

        check(ElmVehicleData.Allowed("0105") && ElmVehicleData.Allowed("020500") && ElmVehicleData.Allowed("0904") && !ElmVehicleData.Allowed("0902") &&
              !ElmVehicleData.Allowed("04") && !ElmVehicleData.Allowed("3E00") && !ElmVehicleData.Allowed("0105 ") && !ElmVehicleData.Allowed("01ff"), "Command allowlist excludes VIN, clearing and free text");
        check(ElmVehicleData.Dtc(0x01, 0x28) == "P0128" && ElmVehicleData.Dtc(0xC1, 0x00) == "U0100", "DTC bytes decoded");

        // Tampered trace: an answer for a command the planner would not send is rejected.
        var t = diesel.Result.Trace;
        var swapped = t with { Requests = t.Requests.Select(r => r.Command == "0105" ? r with { Command = "0104" } : r).ToArray() };
        bool rejected = false; try { ElmVehicleData.ReviewSimulation(swapped); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "Supervisor rejects an order the planner would not produce");

        var html = VisitReport.Render(new(DateTimeOffset.Parse("2026-12-20T10:00:00+01:00"), "Q5", "", null, false, null, null, mil));
        check(html.Contains("Fahrzeugdaten Motorsteuergerät") && html.Contains("P0128") && html.Contains("SIMULATION"), "Visit report includes vehicle data");
    }
}
