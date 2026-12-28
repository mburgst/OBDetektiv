using OBDetektiv.Core;

internal static class ThermostatComparisonChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var open = ElmLiveLab.Run("thermostat-open").Result.Recording!;
        var ok = ElmLiveLab.Run("thermostat-ok").Result.Recording!;
        // Make the order explicit: "after" one day later.
        TelemetryRecording Later(TelemetryRecording r, int days) => r with { Frames = r.Frames.Select(f => f with { CapturedAt = f.CapturedAt.AddDays(days) }).ToArray() };
        var repaired = ThermostatComparison.Compare(open, Later(ok, 1));
        check(repaired.Change == ThermostatChange.Improved && repaired.Explanation.Contains("90") && repaired.Caveats[0].StartsWith("SIMULATION"),
            "Before/after repair: improvement recognised, simulation labelled");
        var row80 = repaired.Rows.Single(r => r.Label.StartsWith("80"));
        check(row80.Before == "nicht erreicht" && row80.After.EndsWith("min") && row80.Change == "jetzt erreicht", "80 °C row shows it is reached now");
        check(repaired.Rows.Single(r => r.Label == "Ergebnis").Change == "geändert", "Verdict row shows the change");

        var worse = ThermostatComparison.Compare(ok, Later(open, 1));
        check(worse.Change == ThermostatChange.Worse, "Reverse order reads as worse");
        var same = ThermostatComparison.Compare(open, Later(open, 1));
        check(same.Change == ThermostatChange.Unchanged && same.Explanation.Contains("falsches Thermostat"), "Still stuck after repair: other causes named");
        var swapped = ThermostatComparison.Compare(Later(open, 1), ok);
        check(swapped.Caveats.Any(c => c.Contains("Reihenfolge")), "After older than before is flagged");
        var shortRun = ElmLiveLab.Run("warm-idle").Result.Recording!;
        check(ThermostatComparison.Compare(open, Later(shortRun, 1)).Change == ThermostatChange.NotComparable, "Too short a test is not compared");
        var cold = ThermostatComparison.Compare(open, Later(ok, 1), new(-5), new(15));
        check(cold.Caveats.Any(c => c.Contains("Außentemperatur")), "Different outside temperatures are named");
        static bool Blocked(ThermostatComparisonResult result) =>
            result.Change == ThermostatChange.NotComparable && result.Rows.All(row => row.Change == "—");
        check(Blocked(swapped) && Blocked(ThermostatComparison.Compare(open, ok)), "Reversed and overlapping recordings cannot show an improvement");
        check(Blocked(cold) && Blocked(ThermostatComparison.Compare(open, Later(ok, 1), new(5), new(15))),
            "The ambient difference limit includes the boundary");
        check(Blocked(ThermostatComparison.Compare(open, Later(ok, 1) with { Vehicle = "Other" })) &&
              Blocked(ThermostatComparison.Compare(open, Later(ok, 1) with { Source = ElmLive.Source })),
            "Different vehicles or source classes prevent a repair trend");
        var later = Later(ok, 1);
        TelemetryRecording Speed(double? speed) => later with { Frames = later.Frames.Select(f => f with
        {
            Values = f.Values.Select(v => v.Id == "speed" ? v with { Value = speed, Quality = speed is null ? "unsupported" : "ok" } : v).ToArray()
        }).ToArray() };
        check(Blocked(ThermostatComparison.Compare(open, Speed(10))) && Blocked(ThermostatComparison.Compare(open, Speed(null))),
            "A slow drive and unknown speed are not equivalent to a stationary test");
        check(Blocked(ThermostatComparison.Compare(open, Later(ElmLiveLab.Run("overheat").Result.Recording!, 1))),
            "Overheating cannot count as better warm-up");
    }
}
