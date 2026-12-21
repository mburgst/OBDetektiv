using OBDetektiv.Core;

internal static class ProfileChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(VehicleProfileHints.FromText("2.0 TDI 125 kW") == EngineKind.Diesel && VehicleProfileHints.FromText("2.0 TFSI") == EngineKind.Petrol && VehicleProfileHints.FromText("") == EngineKind.Unknown, "Engine kind from profile text");
        var diesel = ElmDataLab.Run("diesel").Result.Data!;
        check(VehicleProfileHints.FromData(diesel) == EngineKind.Diesel, "Engine kind from readiness");
        check(VehicleProfileHints.ProfileMatch("Q5", "2.0 TDI", diesel)!.Level == FindingLevel.Normal && VehicleProfileHints.ProfileMatch("Golf", "1.4 TSI", diesel)!.Level == FindingLevel.Notice && VehicleProfileHints.ProfileMatch("X", "", diesel) is null, "Profile mismatch noticed, unknown profile silent");

        // Idle manifold pressure: petrol vacuum must not be called abnormal any more.
        var rec = ElmLiveLab.Run("warm-idle").Result.Recording!;
        TelemetryRecording WithMap(double kpa) => rec with { Frames = rec.Frames.Select(f => f with { Values = f.Values.Select(v => v.Id == "map" ? v with { Value = kpa } : v).ToArray() }).ToArray() };
        FindingLevel M(TelemetryRecording r, EngineKind k) => LiveAnalysis.Analyze(r, k).Findings.Single(f => f.Area.StartsWith("Saugrohr")).Level;
        check(M(WithMap(35), EngineKind.Unknown) == FindingLevel.Normal && M(WithMap(35), EngineKind.Petrol) == FindingLevel.Normal, "Petrol idle vacuum is normal");
        check(M(WithMap(101), EngineKind.Diesel) == FindingLevel.Normal && M(WithMap(35), EngineKind.Diesel) == FindingLevel.Notice && M(WithMap(101), EngineKind.Petrol) == FindingLevel.Notice, "Idle pressure checked against the profile");
        check(M(WithMap(70), EngineKind.Unknown) == FindingLevel.Abnormal && M(WithMap(70), EngineKind.Petrol) == FindingLevel.Abnormal, "Implausible idle pressure stays abnormal");
    }
}
