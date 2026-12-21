using OBDetektiv.Core;

internal static class AirflowBoostChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // Profile text: displacement and charging.
        check(VehicleProfileHints.DisplacementLiters("2.0 TDI") == 2.0 && VehicleProfileHints.DisplacementLiters("1,4 TSI") == 1.4 &&
              VehicleProfileHints.DisplacementLiters("Motor 1968 ccm") == 1.968 && VehicleProfileHints.DisplacementLiters("3.0l V6") == 3.0,
            "Displacement read from usual profile texts");
        check(VehicleProfileHints.DisplacementLiters("Q5 8R") is null && VehicleProfileHints.DisplacementLiters("2.0") is null &&
              VehicleProfileHints.DisplacementLiters("12.5 TDI") is null && VehicleProfileHints.DisplacementLiters("") is null,
            "No displacement guessed from model codes, bare numbers or implausible sizes");
        check(VehicleProfileHints.TurboExpected("2.0 TFSI", EngineKind.Petrol) == true && VehicleProfileHints.TurboExpected("Diesel", EngineKind.Diesel) == true &&
              VehicleProfileHints.TurboExpected("1.6 MPI", EngineKind.Petrol) is null && VehicleProfileHints.TurboExpected("2.0 Sauger", EngineKind.Petrol) == false,
            "Charging only assumed where the profile says so or for diesel");

        // Speed-density reference: 2.0 l, 101 kPa, 20 °C, 800 1/min draws about 16 g/s.
        double ve = LiveAnalysis.VolumetricEfficiency(16.0, 800, 101, 20, 2.0)!.Value;
        check(Math.Abs(ve - 1.0) < 0.01 && LiveAnalysis.VolumetricEfficiency(10, 0, 101, 20, 2.0) is null, "Volumetric efficiency formula and engine-off guard");

        LiveFinding F(string scenario, string area, double? litres = 2.0, bool? turbo = true)
        {
            var trial = ElmLiveLab.Run(scenario);
            check(trial.Passed, $"Lab scenario {scenario} passes");
            return LiveAnalysis.Analyze(trial.Result.Recording!, EngineKind.Diesel, litres, turbo).Findings.Single(f => f.Area.StartsWith(area));
        }
        var ok = F("drive-boost-ok", "Luftmasse");
        check(ok.Level == FindingLevel.Normal && ok.Observation.Contains("85 %"), "Full-load drive: air mass plausible (85 %)");
        check(F("drive-boost-ok", "Ladedruck").Level == FindingLevel.Normal, "Full-load drive: charge pressure normal");
        var low = F("drive-boost-low", "Ladedruck");
        check(low.Level == FindingLevel.Abnormal && low.NextStep.Contains("P0299") && low.Observation.Contains("12 kPa"), "Low charge pressure flagged with next step");
        check(F("drive-boost-low", "Luftmasse").Level == FindingLevel.Normal, "Low boost alone does not blame the air mass meter");
        var air = F("airflow-low", "Luftmasse");
        check(air.Level == FindingLevel.Abnormal && air.Meaning.Contains("Luftmassenmesser"), "Air mass far below expectation flagged");
        check(F("airflow-low", "Luftmasse", litres: null).Level == FindingLevel.NotAssessable, "Unknown displacement: air mass not assessed, no guess");
        check(F("drive-boost-low", "Ladedruck", turbo: null).Level == FindingLevel.NotAssessable, "Unknown charging: low boost not judged");
        check(F("drive-boost-low", "Ladedruck", turbo: false).Level == FindingLevel.Normal, "Naturally aspirated: no boost expected");

        // Stationary recordings: no boost finding; diesel with EGR open only coarse.
        var idle = LiveAnalysis.Analyze(ElmLiveLab.Run("extended-ok").Result.Recording!, EngineKind.Diesel, 2.0, true);
        check(idle.Findings.All(f => !f.Area.StartsWith("Ladedruck")), "Stationary recording gets no charge pressure finding");
        var coarse = idle.Findings.Single(f => f.Area.StartsWith("Luftmasse"));
        check(coarse.Level == FindingLevel.Normal && coarse.Observation.Contains("Abgasrückführung"), "Diesel idle with EGR only coarsely judged");
        var basic = LiveAnalysis.Analyze(ElmLiveLab.Run("warm-idle").Result.Recording!, EngineKind.Diesel, 2.0, true);
        var basicAir = basic.Findings.Single(f => f.Area.StartsWith("Luftmasse"));
        check(basicAir.Level == FindingLevel.Normal && basicAir.Observation.Contains("nicht mitgelesen") && basicAir.Meaning.StartsWith("Grob"), "Diesel idle without EGR value is only judged coarsely");

        // A short snapshot of a warm engine is no thermostat verdict.
        check(ThermostatAnalysis.Analyze(ElmLiveLab.Run("drive-boost-ok").Result.Recording!).Verdict == ThermostatVerdict.NotAssessable,
            "Thermostat: 18 s of warm data give no 'in order' verdict");
        check(ThermostatAnalysis.Analyze(ElmLiveLab.Run("thermostat-ok").Result.Recording!).Verdict == ThermostatVerdict.NoFinding,
            "Thermostat: full warm-up test still judged as in order");

        // Report and drive example carry the findings.
        var drive = ElmLiveLab.Run("drive-boost-low").Result.Recording!;
        var html = VisitReport.Render(new VisitReportInput(DateTimeOffset.Now, "Test", "", null, false, drive, null, Engine: EngineKind.Diesel, DisplacementLiters: 2.0, Turbo: true));
        check(html.Contains("Ladedruck unter Last") && html.Contains("Plausibilit"), "Visit report shows charge pressure and air mass findings");
    }
}
