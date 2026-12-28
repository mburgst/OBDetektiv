namespace OBDetektiv.Core;

// Invented reading series to try the history view and to test its rules. Every reading is
// marked as simulation; the series never enters the local history store.
public static class VehicleHistoryLab
{
    internal sealed record Scenario(string Id, string Description, FindingLevel Expected, string? Area);
    private static readonly Scenario[] Cases = [
        new("stable", "Vier Lesungen ohne Auffälligkeit, Zähler laufen gleich", FindingLevel.Normal, null),
        new("cleared", "P0401 mit Leuchte, gelöscht, kommt beim nächsten Besuch wieder", FindingLevel.Abnormal, "Wiederkehrender Fehler"),
        new("rollback", "Kilometerstand sinkt zwischen zwei Lesungen", FindingLevel.Abnormal, "Kilometerstand"),
        new("mode06-drift", "Eine Bordprüfung nähert sich über vier Besuche der Grenze", FindingLevel.Notice, "Bordprüfungen"),
        new("trim-drift", "Langzeit-Gemischkorrektur wandert von 2 % auf 12 %", FindingLevel.Notice, "Gemischkorrektur Bank 1")
    ];

    public static IEnumerable<(string Id, string Description)> Scenarios => Cases.Select(c => (c.Id, c.Description));

    public sealed record Trial(string Id, VehicleHistoryResult Result, bool Passed);

    public static IReadOnlyList<VehicleDataSnapshot> Series(string name)
    {
        var scenario = Cases.SingleOrDefault(c => c.Id == name) ?? throw new ArgumentException("Unbekannter Verlaufs-Test.");
        return BuildSeries(scenario, ElmDataLab.Run("diesel").Result.Data);
    }

    internal static IReadOnlyList<VehicleDataSnapshot> BuildSeries(Scenario scenario, VehicleDataSnapshot? baseData)
    {
        if (baseData == null) throw new InvalidOperationException("Basisdaten fehlen.");
        if (baseData.Source != ElmVehicleData.SimulationSource) throw new InvalidOperationException("Nur simulierte Basisdaten verwenden.");
        var start = new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var list = new List<VehicleDataSnapshot>();
        for (int i = 0; i < 4; i++)
        {
            double odo = 84000 + 1500 * i, clear = 3000 + 1500 * i, warm = Math.Min(255, 40 + 30 * i), ltft = 2;
            bool mil = false; string? ff = null;
            var tests = baseData.Tests.ToList();
            switch (scenario.Id)
            {
                case "cleared":
                    if (i == 1) { mil = true; ff = "P0401"; }
                    if (i >= 2) { clear = 40 + 1500 * (i - 2); warm = 3 + 30 * (i - 2); }
                    if (i == 3) { mil = true; ff = "P0401"; }
                    break;
                case "rollback":
                    if (i == 3) odo = 62000;
                    clear = 3000 + 1500 * Math.Min(i, 2);
                    break;
                case "mode06-drift":
                    int k = tests.FindIndex(t => t.Passed == true && t.Max > t.Min);
                    if (k >= 0)
                    {
                        var t = tests[k];
                        double margin = new[] { 0.40, 0.28, 0.18, 0.09 }[i];
                        tests[k] = t with { Value = Math.Round(t.Max - margin * (t.Max - t.Min), 3) };
                    }
                    break;
                case "trim-drift":
                    ltft = new[] { 2.0, 5.5, 8.6, 12.5 }[i];
                    break;
            }
            var values = baseData.Values.Where(v => v.Key is not ("odometer" or "clear-distance" or "warmups" or "ltft1")).ToList();
            values.Add(new("A6", "odometer", "Kilometerstand", odo, "km", "simulation", null, null));
            values.Add(new("31", "clear-distance", "Strecke seit dem Löschen", clear, "km", "simulation", null, null));
            values.Add(new("30", "warmups", "Warmläufe seit dem Löschen", warm, "", "simulation", null, null));
            values.Add(new("07", "ltft1", "Langzeit-Gemischkorrektur Bank 1", ltft, "%", "simulation", null, null));
            var readiness = baseData.Readiness is { } r ? r with { MilRequested = mil, ReportedDtcCount = mil ? 1 : 0 } : null;
            list.Add(baseData with { CapturedUtc = start.AddDays(30 * i), Readiness = readiness, Values = values, Tests = tests, FreezeFrameDtc = ff, FreezeFrame = ff is null ? [] : baseData.FreezeFrame });
        }
        return list;
    }

    public static Trial Run(string name)
    {
        var scenario = Cases.Single(c => c.Id == name);
        var result = VehicleHistory.Analyze(Series(name));
        return new(name, result, Matches(scenario, result));
    }

    internal static bool Matches(Scenario scenario, VehicleHistoryResult result)
    {
        // The simulation notice is expected in every series; judge the remaining findings.
        var relevant = result.Findings.Where(f => f.Area != "Herkunft").ToArray();
        var worst = relevant.Any(f => f.Level == FindingLevel.Abnormal) ? FindingLevel.Abnormal : relevant.Any(f => f.Level == FindingLevel.Notice) ? FindingLevel.Notice : FindingLevel.Normal;
        return worst == scenario.Expected && result.Rows.All(r => r.Simulated) &&
            (scenario.Area is null || relevant.Any(f => f.Area == scenario.Area && f.Level == scenario.Expected));
    }
}
