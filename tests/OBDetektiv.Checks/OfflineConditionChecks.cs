using OBDetektiv.Core;
using OBDetektiv.J2534;

internal static class OfflineConditionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var speed = new DataValue("0D", "speed", "Geschwindigkeit", 40, "km/h", "ok", null, null);
        check(OperatingConditions.FreezeBand([speed], "speed", 10) == new ConditionBand("speed", 30, 50, "km/h") &&
            OperatingConditions.FreezeBand([], "speed", 10) == null &&
            OperatingConditions.FreezeBand([speed, speed], "speed", 10) == null &&
            OperatingConditions.FreezeBand([speed with { Unit = "mph" }], "speed", 10) == null &&
            OperatingConditions.FreezeBand([speed with { Value = null }], "speed", 10) == null &&
            OperatingConditions.FreezeBand([speed], "unknown", 10) == null,
            "Vergleichsfenster braucht genau einen Messwert mit passender Einheit und bekannter PID");
        check(FreezeFrameStory.DescribeOperation(OperatingState.Idle, null, null) == "Leerlauf im Stand" &&
            FreezeFrameStory.DescribeOperation(OperatingState.HighLoad, null, null) == "Fahrt unter hoher Last" &&
            FreezeFrameStory.ReproduceParts(EngineTemperatureState.Cold, OperatingState.LowLoad, null).Last() == "gleichmäßige Fahrt",
            "Ohne Einzelwerte erfindet die Anzeige weder Geschwindigkeit noch Drehzahl");
        check(FreezeFrameStory.Group("P012") == "" && FreezeFrameStory.Group("P01280") == "" &&
            FreezeFrameStory.Group("P0128") == "coolant", "Unvollständige und überlange Codes erhalten keine Fehlergruppe");

        var test = new ThermostatResult("simulation", ThermostatVerdict.NoFinding, "", "", [new(60, 2), new(80, null)], [], [], []);
        check(ThermostatComparison.Minutes(test, 60) == 2 && ThermostatComparison.Minutes(test, 80) == null &&
            ThermostatComparison.Minutes(test, 90) == null, "Fehlende und nicht erreichte Warmlaufziele bleiben ohne Zeitwert");
        check(VisitReport.ValidAxis(32) && !VisitReport.ValidAxis(33) && !VisitReport.ValidAxis(0) &&
            !VisitReport.ValidAxis(double.NaN) && !VisitReport.ValidAxis(double.PositiveInfinity),
            "Ungültige oder unbeschränkte Diagrammachsen werden verworfen");
        var at = DateTimeOffset.UnixEpoch;
        var coolant = new Measurement("coolant", "Kühlmittel", "°C", 80, "ok");
        var chart = VisitReport.Chart(new("simulation", "simulation", "A",
            [new(at, [coolant]), new(at.AddMinutes(1), []), new(at.AddMinutes(2), [coolant])]));
        check(chart.Contains("d=\" M46.0") && chart.Contains(" M768.0") && !chart.Contains(" L"),
            "Messlücke unterbricht die Kühlmittelkurve auch bei ganz fehlender Spalte");

        var review = new JournalReview("test", "simulation", "unknown", [], [], false, [], "");
        var journal = new SavedProbeJournal("incomplete-probe", "single", review);
        check(ProbeEvidenceReview.NextCheck(null, journal).Contains("nicht vollständig") &&
            ProbeEvidenceReview.NextCheck(null, journal with { State = "no-probe-phases" }).Contains("nicht vollständig") &&
            ProbeEvidenceReview.NextCheck(null, journal with { Timeline = new("timeout", [], "Stopp") }) == "Stopp",
            "Unvollständiges Journal ohne Zeitachse und vorrangiger Zeitabbruch bleiben unterscheidbar");
        var report = new ProbeEvidenceReport("test", "simulation", null, journal with { Timeline = new("returned", [], "") }, "", "");
        check(!ProbeEvidenceReview.Summary(report).Contains("UTC-Abstände"), "Keine Laufzeitangabe für leere Phasenliste");
    }
}
