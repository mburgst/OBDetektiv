using OBDetektiv.Core;

internal static class AdaptiveChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var set = GraCycleLab.Run("set").Investigation;
        check(set.Alternatives.Count == 2 && set.Next.Contains("Definition") && set.Quality is { Pairs: 6, Complete: 4 } &&
            set.Alternatives[1].For.Contains("16 erkennt SET"), "SET isolates column versus engine with counterevidence");
        var gap = GraCycleLab.Run("gap").Investigation;
        check(gap.Alternatives.Count == 0 && gap.Quality is { Pairs: 5, Complete: 3 } && gap.Summary.Contains("während"),
            "Missing phase takes priority over an explanation");
        check(GraCycleLab.Run("software").Investigation.Next.Contains("gesperrt"), "Software change blocks interpretation");
        var a = GraCycleLab.Example("set", "A");
        var b = GraCycleLab.Example("set", "B");
        var partial = GraCycleLab.Example("gap", "B");
        GraCycle Another(GraCycle c, int day, string state, decimal supply = 12.5m) => c with
        {
            Context = c.Context with { CycleId = "test" + day, ReportedCruise = state, SupplyVolts = supply },
            Capture = c.Capture with { CapturedUtc = $"2026-01-{day:00}T00:00:00Z" }
        };
        CycleSignal Motor(params GraCycle[] cycles) => GraCycleSeries.Build(cycles).Signals.Single(s => s is { Module: "01", Step: "set" });
        var pair = Motor(a, b);
        var series = Motor(Another(partial, 3, "failed"), a, b, Another(a, 4, "unknown"), Another(a, 5, "failed", 10));
        check(pair.Working == new CycleCount(1, 0) && pair.Failed == new CycleCount(1, 1) &&
            series.Working == pair.Working && series.Failed == pair.Failed &&
            series is { Incomplete: 1, Unknown: 1, Stopped: 1 }, "Cycle series preserves complete pairs when adding gaps and stops");
        bool duplicate = false;
        try { Motor(a, a); } catch (InvalidDataException) { duplicate = true; }
        check(duplicate, "Cycle series refuses duplicated evidence");
    }
}
