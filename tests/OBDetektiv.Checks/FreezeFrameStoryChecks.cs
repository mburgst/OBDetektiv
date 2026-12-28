using OBDetektiv.Core;

internal static class FreezeFrameStoryChecks
{
    private static VehicleDataSnapshot Snap(string? dtc, params (string Key, double Value)[] ff) =>
        new("test", null, null, [], dtc, ff.Select(f => new DataValue("02", f.Key, f.Key, f.Value, "", "ok", null, null)).ToArray(), [], [], [], null, []);

    internal static void Run(Action<bool, string> check)
    {
        var lab = ElmDataLab.Run("mil-on").Result.Data!;
        var r = FreezeFrameStory.Read(lab)!;
        check(r.Code == "P0128" && r.Temperature == EngineTemperatureState.WarmingUp && r.Operation == OperatingState.PartLoad && r.SpeedKmh == 95,
            "Lab freeze frame: P0128 at 70 °C while driving 95 km/h");
        check(r.Notes.Any(n => n.Contains("Thermostat")) && r.CheckId == "thermostat-stand" && r.Reproduce.Contains("Warmlaufphase") && r.Reproduce.Contains("km/h"),
            "Coolant code while driving cold points to thermostat and how to reproduce");
        var finding = VehicleDataAnalysis.Analyze(lab).Single(f => f.Area == "Freeze Frame");
        check(finding.Meaning.Contains("Motor noch nicht warm") && finding.NextStep.Contains("Thermostat-Prüfung"), "Freeze frame finding explains the situation");

        var lean = FreezeFrameStory.Read(Snap("P0171", ("coolant", 88), ("rpm", 780), ("speed", 0), ("load", 20), ("stft1", 12), ("ltft1", 15)))!;
        check(lean.Operation == OperatingState.Idle && lean.Notes.Any(n => n.Contains("Falschluft")) && lean.Notes.Any(n => n.Contains("+27")), "Lean at idle points to vacuum leak");
        var leanLoad = FreezeFrameStory.Read(Snap("P0171", ("coolant", 90), ("rpm", 2600), ("speed", 110), ("load", 75), ("stft1", 10), ("ltft1", 14)))!;
        check(leanLoad.Operation == OperatingState.HighLoad && leanLoad.Notes.Any(n => n.Contains("unter Last")), "Lean under load points to fuel delivery or MAF");

        var cold = FreezeFrameStory.Read(Snap("P0300", ("coolant", 12), ("iat", 10), ("rpm", 900), ("speed", 0)))!;
        check(cold.Temperature == EngineTemperatureState.Cold && cold.Notes.Any(n => n.Contains("kurz nach dem Start")) && cold.Reproduce.Contains("Kaltstart"), "Cold-start misfire");

        foreach (var (shortTrim, longTrim, strong) in new[] { (-10, -10, true), (-10, -9, false), (5, 5, false) })
        {
            var idle = FreezeFrameStory.Read(Snap("P0172", ("rpm", 800), ("stft1", shortTrim), ("ltft1", longTrim)))!;
            var moving = FreezeFrameStory.Read(Snap("P0172", ("speed", 50), ("stft1", shortTrim), ("ltft1", longTrim)))!;
            check(idle.Operation == OperatingState.Idle && moving.Operation == OperatingState.PartLoad &&
                new[] { idle, moving }.All(story => story.Notes.Any(n => n.Contains("abgemagert")) == strong &&
                    !story.Notes.Any(n => n.Contains("Falschluft") || n.Contains("Anfettung unter Last"))),
                $"Trim direction and threshold stay distinct at {shortTrim + longTrim} percent");
        }
        var missingTrim = FreezeFrameStory.Read(Snap("P0171", ("stft1", 25)))!;
        check(!missingTrim.Notes.Any(n => n.Contains("Gemischkorrektur zusammen")),
            "Missing long-term trim cannot be replaced with zero");
        foreach (var (coolant, intake, close) in new[] { (12, 17, true), (12, 18, false), (85, 85, false) })
        {
            var story = FreezeFrameStory.Read(Snap("P0300", ("coolant", coolant), ("iat", intake)))!;
            check(story.Notes.Any(n => n.Contains("kurz nach dem Start")) == close,
                $"Cold-start context at coolant {coolant} and intake {intake}");
        }

        var unknown = FreezeFrameStory.Read(Snap("P1234", ("load", 50)))!;
        check(unknown.Temperature == EngineTemperatureState.Unknown && unknown.Operation == OperatingState.Unknown && unknown.Notes.Count == 0 && unknown.CheckId == null,
            "Missing values are not guessed, manufacturer code gets no check");
        check(FreezeFrameStory.Read(Snap(null)) == null && FreezeFrameStory.Read(Snap("XYZ")) == null, "No freeze frame, no story");
    }
}
