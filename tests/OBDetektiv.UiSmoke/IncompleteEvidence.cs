using Avalonia.Media;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void IncompleteEvidence(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        vm.ElmArchivePath = Path.Combine(dir, "absent.json");
        Run(vm.ReviewElmCommand);
        var status = vm.ElmArchiveStatus;
        vm.ElmArchivePath = vm.ElmArchivePath;
        check(!vm.HasElmArchive && status.Contains("Keine Auswertung") && vm.ElmArchiveStatus == status,
            "unchanged-path-keeps-archive-error", status);

        vm.FaultHistoryRoot = () => Path.Combine(dir, "faults");
        vm.EvaluateFaultHistory();
        check(!vm.HasFaultHistory && vm.FaultHistoryStatus.StartsWith("Noch keine"), "empty-fault-store", vm.FaultHistoryStatus);
        string folder = Directory.CreateDirectory(vm.FaultHistoryStoreFactory().Directory).FullName;
        File.WriteAllText(Path.Combine(folder, "invalid.json"), "null");
        vm.EvaluateFaultHistory();
        check(!vm.HasFaultHistory && vm.FaultHistoryStatus.Contains("1 ungeeignete"),
            "invalid-history-is-not-a-clean-scan", vm.FaultHistoryStatus);
        foreach (var (level, color) in new[] { (FindingLevel.Abnormal, Brushes.DarkOrange),
            (FindingLevel.Notice, Brushes.Goldenrod), (FindingLevel.Normal, Brushes.SeaGreen),
            (FindingLevel.NotAssessable, Brushes.SlateGray) })
            check(MainViewModel.FaultLevelBrush(level) == color, "fault-history-color-" + level, color.ToString()!);

        vm.StandardConfirmed = "43 01 01 28";
        vm.StandardPending = "47 00";
        vm.StandardPermanent = "";
        Run(vm.StandardReviewCommand);
        check(vm.StandardReviewText.Contains("P0128: bestätigt gemeldet · pending nicht in Antwort · permanent unbekannt"),
            "reported-empty-and-unknown-distinct", vm.StandardReviewText);
        vm.DtcLookup = "  ";
        check(vm.DtcLookupResult.Contains("allgemeine Codes"), "blank-code-lookup", vm.DtcLookupResult);
        vm.DtcLookup = "P3FFF";
        check(vm.DtcLookupResult.StartsWith("P3FFF") && !vm.DtcLookupResult.Contains("Passende Prüfung"),
            "no-guidance-for-unknown-code", vm.DtcLookupResult);
        vm.VehicleLabSelectedScenario = vm.VehicleLabScenarios[0];
        string summary = vm.VehicleLabSummary;
        vm.VehicleLabSelectedScenario = vm.VehicleLabScenarios[0];
        check(vm.VehicleLabSummary == summary, "selecting-same-scenario-retains-progress", summary);

        var input = new VisitReportInput(DateTimeOffset.UnixEpoch, "Demo", "", null, false, null, null);
        var recording = ElmLiveLab.Run("warm-idle").Result.Recording!;
        var snapshot = ElmDataLab.Run("mil-on").Result.Data!;
        var separate = new VisitAnalysisViewModel(input with {
            Recording = recording, Data = snapshot, DataMatchRecording = false }, null);
        check(separate.FreezeCoverage.Contains("verschiedenen Sitzungen") && separate.VehicleDataAccent == Brushes.DarkOrange,
            "unrelated-freeze-frame-keeps-its-warning", separate.FreezeCoverage);
        var noFrame = new VisitAnalysisViewModel(input with {
            Recording = recording, Data = snapshot with { FreezeFrameDtc = "invalid" } }, null);
        check(noFrame.FreezeCoverage == "", "no-freeze-comparison-for-invalid-code", noFrame.FreezeCoverage);
        foreach (string example in new[] { "diesel", "recently-cleared", "minimal", "mode06-fail" })
        {
            var data = ElmDataLab.Run(example).Result.Data!;
            var view = new VisitAnalysisViewModel(input with { Data = data }, null);
            var expected = VehicleDataAnalysis.UsedCarVerdict(data);
            IBrush accent = expected.Level switch {
                FindingLevel.Normal => Brushes.SeaGreen, FindingLevel.Abnormal => Brushes.DarkOrange,
                FindingLevel.Notice => Brushes.Goldenrod, _ => Brushes.SlateGray };
            check(view.VehicleDataAccent == accent && view.VehicleDataVerdict == expected.Text &&
                view.ThermostatMilestones == "", "snapshot-only-" + example, view.VehicleDataVerdict);
        }

        Run(vm.ElmLiveSimulateCommand, "nothing-supported");
        check(vm.ElmLiveSupport.Contains("Nicht unterstützt") && vm.CurrentRecording == null,
            "empty-bitmap-no-invented-recording", vm.ElmLiveSupport);
        Run(vm.MeasurementUseRecordingCommand);
        check(vm.MeasurementStatus.Contains("Zuerst eine Aufzeichnung"), "no-measurement-from-empty-bitmap", vm.MeasurementStatus);
        var synthetic = Telemetry.MakeDemo(3, true);
        vm.ImportMeasurement(synthetic with { Frames = synthetic.Frames.Select(f =>
            f with { CapturedAt = synthetic.Frames[0].CapturedAt }).ToArray() });
        check(vm.MeasurementWindowText.Contains("Rahmenindex"), "equal-times-use-frame-order", vm.MeasurementWindowText);
    }
}
