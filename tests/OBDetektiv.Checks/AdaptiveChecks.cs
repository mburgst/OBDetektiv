using OBDetektiv.Core;

internal static class AdaptiveChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var drive = ElmLiveLab.Run("drive-boost-ok").Result.Recording!;
        var noMap = drive.Frames[0] with { Values=drive.Frames[0].Values.Where(v=>v.Id!="map").ToArray() };
        check(ObservationCoverage.TimedPressureOffset(noMap)==null, "No pressure offset without a MAP sample");
        var legacy = ObservationCoverage.Pressure(drive, true);
        check(legacy.Pairs >= 3 && legacy.UnknownTiming == legacy.Pairs, "Legacy frames keep unknown PID timing");
        var timed = drive with
        {
            Source = ElmLive.Source,
            Frames = drive.Frames.Select(f => f with
            {
                Values = f.Values.Select(v => v.Value.HasValue ? v with
                {
                    ReceivedUtc = f.CapturedAt.AddMilliseconds(v.Id == "map" ? -50 : 0)
                } : v).ToArray()
            }).ToArray()
        };
        var coverage = ObservationCoverage.Pressure(Telemetry.Parse(ReportJson.Serialize(timed)), true);
        check(coverage.Pairs == 0 && coverage.DifferentTimes >= 3 &&
            LiveAnalysis.Analyze(timed, EngineKind.Diesel, 2, true).Findings.Single(f => f.Area.StartsWith("Ladedruck")).Level == FindingLevel.NotAssessable,
            "Different response times do not create simultaneous pressure pairs");
        var data = ElmDataLab.Run("mil-on").Result.Data!;
        check(OperatingConditions.FreezeFrame(data, drive).State == "unknown", "Unlinked demonstrations cannot confirm freeze frame coverage");
        var known = data with { Source = ElmVehicleData.Source, CapturedUtc = timed.Frames[0].CapturedAt.AddMinutes(-1),
            FreezeFrame = [new("04", "load", "Last", 85, "%", "ok", null, null)] };
        var later = timed with { Frames = timed.Frames.Select(f => f with
            { Values = f.Values.Select(v => v.Id == "load" ? v with { Value = 84 } : v).ToArray() }).ToArray() };
        check(OperatingConditions.FreezeFrame(known, later).State == "covered", "Freeze frame load band is covered");
        check(OperatingConditions.FreezeFrame(known with { CapturedUtc = null }, later).State == "unknown", "No invented order when capture time missing");
        check(OperatingConditions.FreezeFrame(known, drive).State == "unknown" &&
            OperatingConditions.FreezeFrame(known with { CapturedUtc = later.Frames[0].CapturedAt }, later).State == "unknown",
            "A different source or a simultaneous capture leaves temporal attribution open");
        var load = known.FreezeFrame.Single();
        foreach (var invalid in new[] { known with { FreezeFrame = [] }, known with { FreezeFrame = [load, load] },
            known with { FreezeFrame = [load with { Unit = "kPa" }] }, known with { FreezeFrame = [load with { Value = null }] } })
            check(OperatingConditions.FreezeFrame(invalid, later) is { State: "unknown", Conditions.Length: 0 },
                "Missing, duplicated, mislabelled or unknown load cannot establish exposure");
        bool noFrame = false;
        try { OperatingConditions.FreezeFrame(known with { FreezeFrameDtc = null }, later); }
        catch (InvalidDataException) { noFrame = true; }
        check(noFrame, "A missing freeze frame is distinct from unconfirmed operating conditions");
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        try
        {
            ReferenceDrive.Create(drive, "-", "warm", "thermisch stabil").SaveNew(path);
            var reference = ReferenceDrive.Load(path);
            var after = drive with { Frames = drive.Frames.Select(f => f with { CapturedAt = f.CapturedAt.AddDays(1) }).ToArray() };
            check(reference.Recording.Frames.All(f => f.Values.All(v => v.Raw == null)) &&
                reference.Compare(after, "-").Values.Any(v => v.Matched > 0), "Personal reference is reusable without raw data");
            bool rejected = false;
            try { reference.Compare(drive, "-"); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "Self-comparison of reference refused");
            rejected = false;
            try { reference.SaveNew(path); } catch (IOException) { rejected = true; }
            check(rejected, "Personal reference never overwritten");
        }
        finally { File.Delete(path); }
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
        var mismatch = Motor(a, GraCycleLab.Example("software", "B"));
        check(mismatch.Blocked == 1 && mismatch.Failed.Complete == 0, "Incompatible software is not an incomplete functional cycle");
        bool duplicate = false;
        try { Motor(a, a); } catch (InvalidDataException) { duplicate = true; }
        check(duplicate, "Cycle series refuses duplicated evidence");
    }
}
