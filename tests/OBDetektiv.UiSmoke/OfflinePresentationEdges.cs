using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void OfflinePresentationEdges(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        var originalSummary = vm.DossierRecheckSummary;
        Run(vm.DossierRefreshRecheckCommand);
        check(!vm.DossierRecheckAvailable && vm.DossierRecheckSummary == originalSummary,
            "refresh-without-baseline-is-inert", vm.DossierRecheckSummary);
        vm.RouteTracePath = Path.Combine(dir, "no-route.json");
        Run(vm.SaveRouteTraceCommand);
        check(vm.RouteTraceStatus.Contains("Keine abgeschlossene") && !File.Exists(vm.RouteTracePath),
            "no-route-trace-without-completed-request", vm.RouteTraceStatus);
        Run(vm.DismissVisitRecoveryCommand);
        check(!vm.ShowVisitRecovery, "dismiss-before-recovery-startup", vm.VisitRecoveryError);
        vm.Page = 0;
        vm.ExpertMode = true;
        vm.ExpertMode = false;
        check(vm.Page == 0, "leaving-expert-mode-keeps-home", vm.Page.ToString());
        vm.ExpertMode = true;
        Run(vm.ResetPreferencesCommand);
        check(!vm.ExpertMode, "reset-clears-expert-mode", vm.PreferenceStatus);
        vm.ThemeIndex = 1;
        Run(vm.ThemeCommand);
        check(vm.ThemeIndex == 0, "toggle-from-light", vm.PreferenceStatus);
        Run(vm.ThemeCommand);
        check(vm.ThemeIndex == 1, "toggle-from-dark", vm.PreferenceStatus);
        vm.Page = 7;
        vm.ExpertMode = false;
        check(vm.Page == 0 && !vm.ExpertMode, "leaving-expert-page-returns-home", vm.Page.ToString());
        Run(vm.ResetPreferencesCommand);
        Run(vm.ResetPreferencesCommand);
        check(!vm.ExpertMode, "reset-default-settings-twice", vm.PreferenceStatus);

        vm.ConnectionIndex = 0;
        var old = vm.StepAdapterState;
        vm.SelectedElmPort = vm.SelectedElmPort;
        Run(vm.ElmSimulateCommand);
        check(!vm.ElmMode && vm.StepAdapterState == old && !vm.HardwareBusy, "elm-simulation-stays-in-own-mode", old);

        var visit = vm.ActiveVisit;
        visit.Battery = new VisitBattery(ElmBatteryTest.SimulationSource, "timeout", "", null, []);
        check(vm.BatterySummary == "", "no-range-for-empty-battery", vm.BatterySummary);
        visit.Battery = null;
        visit.Data = ElmDataLab.Run("diesel").Result.Data! with {
            Values = [new("01", "readiness", "Hidden", null, "", "raw", null, null),
                new("02", "ff-dtc", "Hidden", null, "", "raw", null, null)] };
        check(vm.VehicleDataValues.Count == 0, "summary-fields-are-not-duplicate-live-rows", vm.VehicleDataStatus);
        visit.Data = null;
        var scanBase = ReferenceScans.Demo(false);
        vm.ReferenceScanInput = ReportJson.Serialize(scanBase with { Modules = [new("03", "not-tested", "reported-absent")] });
        vm.CandidateScanInput = ReportJson.Serialize(ReferenceScans.Demo(true) with {
            Modules = [new("03", "not-tested", "reported-present")] });
        Run(vm.ReferenceCompareCommand);
        check(vm.ReferenceRows.Any(r => r.Details.Contains("als nicht verbaut gemeldet")),
            "installation-changes-show-absence-not-silence", vm.ReferenceScanStatus);
        visit.Recording = Telemetry.MakeDemo(1) with { Source = "obd-mode01-experimental" };
        check(vm.TelemetrySource.StartsWith("EXPERIMENTELL"), "experimental-legacy-source", vm.TelemetrySource);
        Run(vm.MeasurementUseRecordingCommand);
        check(vm.MeasurementStatus.StartsWith("Zuerst"), "no-snapshot-without-visible-frames", vm.MeasurementStatus);
        visit.Recording = Telemetry.MakeDemo(2);
        check(vm.StepLiveState.Contains("Beispiel") && vm.VisitContents.Contains("SIMULATION"),
            "plain-simulation-marked-in-visit", vm.StepLiveState);
        visit.Recording = null;

        var row = new ServiceRow(vm) { Name = "Synthetic", IntervalKm = "15000" };
        row.Update(null);
        check(row.TryItem(out _) != null && row.Text == "" && row.Due == null, "pending-service-not-an-input-error", row.Text);

        Run(vm.ServiceAddCommand);
        var draft = vm.ServiceRows.Last();
        draft.Name = "";
        vm.RefreshServiceStates();
        check(draft.Due == null && vm.GarageServiceLines.Count > 0, "invalid-line-cannot-establish-due-date", draft.Text);

        vm.VehicleLabel = new string('A', 75);
        vm.VehicleModel = new string('B', 75);
        Run(vm.HistoryAddVehicleCommand);
        var stamp = DateTimeOffset.UnixEpoch;
        var vehicle = vm.HistoryVehicle!.Display;
        var html = System.Net.WebUtility.HtmlDecode(vm.VehicleFileHtml(stamp));
        check(html.Contains(vehicle[..VisitReport.MaxVehicle]) && !html.Contains(vehicle),
            "long-vehicle-header-bounded", vm.HistoryResult);
        BatteryHistory.Append(vm.BatteryHistoryPath(), new(stamp, 12.2, null, null, null));
        vm.LogName = "Cycle";
        vm.LogSignals = Path.Combine(dir, "unavailable.json");
        Run(vm.LogPreviewCommand);
        check(!vm.HasLogDraft && vm.LogStatus.StartsWith("Keine Vorschau"), "unreadable-cycle-blocks-log", vm.LogStatus);
        vm.MaintenanceText = "No odometer";
        vm.HistoryMileage = "";
        Run(vm.HistoryMaintenanceCommand);
        vm.RefreshGarage();
        check(vm.TimelineRows.Any(e => e.Accent == Avalonia.Media.Brushes.Goldenrod),
            "timeline-low-rest-voltage-notice", vm.HistoryResult);
        check(vm.TimelineRows.Any(e => e.Kind == "Wartung" && e.Detail.EndsWith(" · maintenance")), "maintenance-with-unknown-mileage", vm.HistoryResult);

        vm.GraDefinitions = "";
        vm.GraResponder = "7E8";
        vm.GraPart = "";
        vm.GraVersion = "";
        foreach (var (software, shown) in new[] { ("62F1884142", "AB"), ("7F2231", "?") })
        {
            vm.GraSoftware = software;
            Run(vm.GraIdentifyCommand);
            check(vm.HasGra && vm.GraEcus.Contains("SW-Nr. " + shown) && vm.GraEcus.Contains("SW-Stand ?") &&
                vm.GraEcus.Contains("Teil ?"), "software-only-identity-" + shown, vm.GraStatus + vm.GraEcus);
        }
        var direct = GraDirectLab.Run("03", "identity").Report;
        vm.ShowGraDirect(direct with { Reference = direct.Reference with { Source = "manual-unverified" } });
        check(vm.GraModuleStatus.StartsWith("CAN-Aufnahme") && vm.GraModuleStatus.Contains("ungeprüft"),
            "external-can-is-unverified", vm.GraModuleStatus);
        var scan = GraModuleFaults.Demo().Reference with { Modules = [new("19", "responded", "reported-present")] };
        vm.ShowGraModules(GraModuleFaults.Parse(ReportJson.Serialize(scan)));
        check(!vm.GraModuleStatus.Contains("Identität gemeldet") && vm.GraModuleStatus.Contains("Fehlende"),
            "gateway-response-without-fingerprint", vm.GraModuleStatus);

        Run(vm.ElmLiveSimulateCommand, "no-route");
        check(vm.ElmLiveSupport == "", "no-support-list-after-no-route", vm.ElmLiveSupport);
        Run(vm.ElmLiveSimulateCommand, "");
        check(vm.CurrentRecording?.Source == ElmLive.SimulationSource && !vm.HardwareBusy,
            "empty-example-chooses-synthetic-default", vm.ElmLiveStatus);

        Run(vm.LiveStartCommand);
        try { Run(vm.MeasurementUseRecordingCommand); }
        finally { Run(vm.LiveStopCommand); }
        check(vm.ExportWorkspace().Recording.Frames.SequenceEqual(vm.VisibleFrames),
            "measurement-uses-visible-demo-frames", vm.MeasurementStatus);

        var blank = DiagnosticDossier.NewCruise(SignalMatrix.Template, "manual");
        var entry = DigitalSignals.BeginManualEntry("on") with { Samples = [
            new(0, false, false, "before", stamp),
            new(50, true, null, "during", stamp.AddSeconds(1), EngineReportedUnsupported: true),
            new(90, null, null, "after", stamp.AddSeconds(2))] };
        vm.ImportDossier(DiagnosticDossier.MergeDigital(blank, entry));
        check(vm.GuidedChoices.Any(c => c.Step == "on" && c.State == "partial"),
            "partial-input-remains-selectable", vm.GuidedPlanText);
        var unsupported = entry with { Samples = entry.Samples.Select(s => s with {
            Column = null, Engine = null, ColumnReportedUnsupported = true, EngineReportedUnsupported = true }).ToArray() };
        vm.ImportDossier(DiagnosticDossier.MergeDigital(blank, unsupported));
        check(vm.GuidedChoices.Any(c => c.Step == "on" && c.State == "reported-unsupported"),
            "reported-unsupported-remains-selectable", vm.GuidedPlanText);
    }
}
