using Avalonia.Media;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void MissingReports(MainViewModel vm, string directory, Action<bool, string, string> check)
    {
        static bool Invalid(Action action)
        {
            try { action(); return false; }
            catch (InvalidOperationException) { return true; }
        }

        var advice = new AgentAdvice("review", AdviceKind.Verify, 5, "Lücke", "Prüfen", []);
        check(MainViewModel.Recommendation(null, false) == "Keine weitere Empfehlung." &&
            MainViewModel.Recommendation(null, true) == "Keine weitere Empfehlung." &&
            MainViewModel.Recommendation(advice, true) == "Historisch: Lücke\n→ Prüfen" &&
            MainViewModel.Recommendation(advice, false) == "Lücke\n→ Prüfen",
            "Historischer Hinweis bleibt getrennt", vm.AgentNext);
        check(MainWindow.WriterFor(null) == null && MainViewModel.WindowTime(null) == "–",
            "Fehlende Zwischenablage und leeres Zeitfenster", vm.DigitalTimeText);
        check(Invalid(() => MainViewModel.DecodeLegacy(-1, "", "", "")) &&
            Invalid(() => MainViewModel.DecodeLegacy(vm.LegacyModes.Length, "", "", "")),
            "Unbekannter Modus startet keinen Decoder", vm.LegacyResult);

        vm.EndHardware();
        vm.EndHardware();
        check(!vm.HardwareBusy && !vm.CanCancelHardware && Invalid(() => { _ = vm.HardwareToken; }),
            "Doppelter Abschluss im Leerlauf liefert kein aktives Token", vm.HardwareOperationInfo);
        check(MainViewModel.VisitFailure(MainViewModel.VisitOperation.Save) == "Termin nicht gespeichert" &&
            MainViewModel.VisitFailure(MainViewModel.VisitOperation.Recover) == "Termin nicht geöffnet",
            "Fehlertexte unterscheiden Sicherung und Wiederaufnahme", vm.VisitStorageMessage);
        check(VisitAnalysisViewModel.VehicleAccent(FindingLevel.NotAssessable) == Brushes.SlateGray &&
            VisitAnalysisViewModel.VehicleAccent(FindingLevel.Normal) == Brushes.SeaGreen &&
            VisitAnalysisViewModel.VehicleAccent(FindingLevel.Notice) == Brushes.Goldenrod &&
            VisitAnalysisViewModel.VehicleAccent(FindingLevel.Abnormal) == Brushes.DarkOrange,
            "Unbewertbare Fahrzeugdaten erhalten eine neutrale Farbe", vm.VisitContents);
        check(VisitCheckGuide.DescribeHistory(null, CountercheckSource.None) == "" &&
            VisitCheckGuide.DescribeHistory(null, CountercheckSource.Context).Contains("manuell") &&
            VisitCheckGuide.DescribeHistory(null, CountercheckSource.Pressure).Contains("offen"),
            "Erfassung ohne Messquelle bleibt von noch offener Messung unterscheidbar", vm.VisitContents);
        var battery = ElmBatteryLab.Run("good").Result;
        check(!MainViewModel.HasBatteryFindings(null) && !MainViewModel.HasBatteryFindings(battery with { Findings = [] }) &&
            MainViewModel.HasBatteryFindings(battery), "Leere Batteriebefunde zählen nicht als abgeschlossener Test", vm.VisitContents);

        var fault = ElmFaultLab.Run("multi").Result;
        string original = MainViewModel.FaultDetails(fault.Message, fault.Report!, null);
        string pending = MainViewModel.FaultDetails(fault.Message, fault.Report!,
            [new("07", "pending", "no-data", "", null, null)]);
        check(original == MainViewModel.FaultDetails(fault.Message, fault.Report!, []) &&
            fault.Report!.Codes.All(code => original.Contains(code)) && pending.StartsWith(original) &&
            pending.Contains("Anstehend (07)") && pending.Contains("Keine Aussage über Fehlerfreiheit"),
            "Optionale Fehlergruppen verdrängen die bestätigten Codes nicht", pending);
    }
}
