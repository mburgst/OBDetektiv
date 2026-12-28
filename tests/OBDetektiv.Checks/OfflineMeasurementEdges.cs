using OBDetektiv.Core;
using System.Text.Json;

internal static class OfflineMeasurementEdges
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        var time = DateTimeOffset.UnixEpoch;
        var steady = Enumerable.Range(0, 10).Select(i => new BatteryPoint(i, 12.5)).ToArray();
        // Exercise the history conversion in memory only. Never persist fabricated hardware readings.
        var fixture = ElmBatteryLab.Run("no-start").Result with { Source = ElmBatteryTest.Source, Points = steady };
        var rest = BatteryHistory.FromResult(fixture, time, null);
        check(rest is { Rest: 12.5, CrankMin: null, Charge: null }, "No crank or charging value inferred at rest");
        var late = steady.ToArray();
        late[^1] = new(9, 10.1);
        check(BatteryHistory.FromResult(fixture with { Points = late }, time, null) is
            { CrankMin: 10.1, Charge: null } && ElmBatteryTest.Analyze(late).Any(x => x.Level == FindingLevel.NotAssessable),
            "A late dip gives no charging assessment");
        var record = new BatteryRecord(time, 12.1, null, null, null);
        var recovered = BatteryHistory.Analyze([record with { CapturedUtc = time.AddDays(1), Rest = 12.2 }, record]);
        check(recovered.All(x => x.Level != FindingLevel.Notice), "A single low rest observation is not a repeated deficit");

        var demo = Telemetry.MakeDemo(2);
        var snapshot = AdaptiveDiagnosis.TelemetryReview("coolant", demo with { Frames = [demo.Frames[0]] });
        check(snapshot.Suggestions.Any(s => s.Id == "time-series") && snapshot.Evidence.All(e => e.Id != "coolant-delta"),
            "A snapshot cannot provide a temperature trend");
        foreach (var missing in new[] { 0, 1 })
        {
            var gap = demo with { Source = ExternalMeasurements.Source, Frames = demo.Frames.Select((f, i) =>
                f with { Values = f.Values.Select(v => v.Id == "coolant" && i == missing
                    ? v with { Value = null, Quality = "external-missing", Raw = null }
                    : v with { Quality = "external-unverified", Raw = null }).ToArray() }).ToArray() };
            check(AdaptiveDiagnosis.TelemetryReview("coolant", gap).Evidence.All(x => x.Id != "coolant-delta"),
                "No temperature difference from a single available endpoint");
        }
        var hot = new Measurement("coolant", "T", "°C", 110, "synthetic");
        check(LiveTiles.Format(10.2, "1/min") == "10" &&
            LiveTiles.From(new(time, [hot])).Single().Level == FindingLevel.Abnormal,
            "Small RPM values round to integers and critical coolant starts at 110");
        var events = new OfflineDiagnosticPackage("autodiag.offline-package.v1", "fixture", "v1", "Fixture", "Test",
            "MIT", "Synthetic", "offline-heuristic", [new("low", "Low", "Synthetic", "Check", 0, 1, 2, 2,
                [new("voltage", "V", "lt", 12)])]);
        foreach (string context in new[] { "rested-engine-off", "engine-running" })
        {
            var input = DiagnosticDossier.NewTelemetry("battery", demo, context) with { EventPackage = events };
            check(DiagnosticDossier.Review(input).EventEvidence != null, "Voltage rules accepted in battery dossier " + context);
        }

        var later = demo with { Frames = demo.Frames.Select(f => f with { CapturedAt = f.CapturedAt.AddHours(1) }).ToArray() };
        var deferred = events with { Rules = [events.Rules.Single() with { EarliestSeconds = 60 }] };
        check(RepairComparison.Compare(deferred, demo, later).Rules.Single().Finding == "insufficient-observation",
            "A rule beginning after the last frame has no eligible opportunity");
        var imported = later with { Source = ExternalMeasurements.Source, Frames = later.Frames.Select(f =>
            f with { Values = f.Values.Select(v => v with { Quality = "external-unverified", Raw = null }).ToArray() }).ToArray() };
        Telemetry.Validate(imported);
        try { RepairComparison.Compare(events, demo, imported); check(false, "Mixed sources accepted"); }
        catch (InvalidDataException) { check(true, "Even a matching vehicle and later time do not license a source change"); }
        var equality = events with { Id = "low_voltage", Rules = [events.Rules.Single() with {
            Conditions = [new("voltage", "V", "lte", 12)] }] };
        check(RepairComparison.Compare(equality, demo, later).Rules.Single().Finding == "not-observed-in-either",
            "Complete event-free opportunities do not indicate repair");
        var pedal = DigitalSignals.Demo() with { Step = "brake-pedal",
            Samples = DigitalSignals.Demo().Samples.Select(s => s with { Column = null }).ToArray() };
        var summary = DigitalSignals.PhaseSummary(DigitalSignals.Review(pedal));
        check(summary.Contains("STG 01") && !summary.Contains("STG 16"), "Pedal phases show only the applicable channel");
        var inputTime = "2026-01-02T03:04:05-03:30";
        check(ExternalMeasurements.ExplicitStart(inputTime).Offset == TimeSpan.FromMinutes(-210),
            "Preserve explicit negative half-hour offset");
        foreach (string header in new[] { "Voltage (measured) [V]", "Voltage (signal volt)" })
        {
            var suggestion = CsvAutoMapping.Suggest($"Time;{header}\n0;12.1\n1;12.2\n");
            check(suggestion.Columns.Single() is { Unit: "V", UnitAssumed: false }, "Explicit unit in " + header);
        }

        check(Elm327.ReadIdentity([13, 10, 32]) == null, "An empty trimmed reply carries no ELM identity");
        var interrupted = new ElmReading("simulation", "DEMO", "communication-error", null, null, null, null,
            true, true, "", "", "");
        ElmEvidence Inspect(ElmReading e) => ElmEvidence.Parse(JsonSerializer.SerializeToUtf8Bytes(e, ReportJson.Options));
        check(Inspect(interrupted).Summary.Contains("Kommunikation unterbrochen"),
            "Lost communication before identity is distinct from an absent prompt");
        try
        {
            Inspect(interrupted with { State = "identity-timeout", InitialHex = "4142" });
            check(false, "Unexpected input hidden by timeout");
        }
        catch (InvalidDataException) { check(true, "Unsolicited initial input contradicts an ordinary identity timeout"); }

        var faults = FaultCases.Review(FaultCases.Demo() with { Freeze = null });
        check(FaultCases.Html(faults).Contains("Keine Freeze-Frame-Daten"), "HTML explains absent freeze frames");
        var target = Path.Combine(root, "bad-extension.txt");
        try { FaultCases.SaveHtml(target, faults); check(false, "Wrong HTML extension accepted"); }
        catch (ArgumentException) { check(!File.Exists(target), "Reject a misleading HTML extension before file creation"); }
        var trends = FaultHistory.Analyze([new(time, true, [new("confirmed", true, ["P1234", "P0562"])])]);
        check(trends.Codes.Count == 2 && DtcGuide.CheckText("P1234") == "" && DtcGuide.CheckText("P0562").Length > 0,
            "Unsupported fault code retains its history without a fabricated guide");
    }
}
