using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.J2534;

internal static partial class OfflineWorkflows
{
    private static void AdapterRecordings(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        foreach (var example in vm.ElmExamples)
        {
            vm.ElmExample = example;
            Run(vm.ElmSimulateCommand);
            var reading = vm.ElmSnapshot!;
            check(vm.CanSaveElm && vm.ElmSource.StartsWith("SIMULATION") && !vm.CanReadElm
                && (reading.Voltage.HasValue || vm.ElmVoltage == "—")
                && vm.ElmIdentity == (reading.Identity ?? "—"), "elm-example-" + example.Id, vm.ElmStatus);
            var file = Path.Combine(dir, example.Id + ".json");
            ElmEvidence.SaveNew(reading, file);
            vm.ElmArchivePath = file;
            Run(vm.ReviewElmCommand);
            check(vm.ElmArchive?.State == reading.State && vm.ElmArchive.Stop == reading.Stop
                && vm.ElmArchiveText.Contains("SIMULATION"), "elm-replay-" + example.Id, vm.ElmArchiveStatus);
        }
        vm.ElmArchivePath = Save(dir, "bad.json", new { voltage = 0 });
        Run(vm.ReviewElmCommand);
        check(!vm.HasElmArchive && vm.ElmArchiveStatus.StartsWith("Keine Auswertung"), "elm-no-stale-archive", "");
        vm.ElmFaultMode = true;
        vm.ElmFaultConsent = true;
        vm.ElmConsent = true;
        vm.ElmLiveConsent = true;
        vm.BatteryConsent = true;
        vm.VehicleDataConsent = true;
        check(!vm.CanReadElmFaults && !vm.CanReadElmLive && !vm.CanRunBattery && !vm.CanReadVehicleData
            && !vm.CanReadElm, "simulation-never-unlocks-adapter", "");
        vm.ConnectionIndex = 0;
        check(!vm.ElmMode && !vm.ElmFaultMode && !vm.ElmConsent && vm.ElmSnapshot == null, "switch-clears-elm", vm.ElmSource);
        vm.ConnectionIndex = 1;
        Run(vm.ElmFaultsSimulateCommand);
        check(vm.WorkshopText()?.Contains("SIMULATION") == true && vm.CanSaveElmFaults && vm.ElmSource.StartsWith("SIMULATION"), "workshop-example", "");
        Run(vm.VehicleDataSimulateCommand);
        check(vm.HasVehicleData && vm.VehicleDataValues.Count > 0 && vm.VehicleDataStatus.Contains("SIMULATION")
            && vm.ReadinessGuideText.Length > 0, "data-example", vm.VehicleDataStatus);
        var history = vm.BatteryHistoryPath();
        Run(vm.BatterySimulateCommand);
        check(vm.BatteryFindings.Count > 0 && vm.BatteryStatus.StartsWith("SIMULATION")
            && (history == null || !File.Exists(history)), "no-simulated-battery-history", vm.BatteryStatus);
        vm.VisitVehicle = "<synthetic>";
        vm.VisitNotes = "private <script>alert(1)</script>";
        var html = VisitReport.Render(vm.VisitInput());
        check(html.Contains("SIMULATION") && !html.Contains("<script>alert(1)</script>"), "visit-escapes-notes", "");
    }

    private static void Presets(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        foreach (var (id, page) in new[] { ("battery", 6), ("cruise", 2), ("vehicle-data", 3),
            ("thermostat-stand", 6), ("drive-full-load", 6), ("idle-extended", 6) })
        {
            Run(vm.ApplyDtcCheckCommand, id);
            check(vm.Page == page && !vm.ElmLiveConsent && !vm.CanReadElmLive && !vm.HardwareBusy, "preset-" + id, "");
        }
        Run(vm.ThermostatDrivePresetCommand);
        vm.ElmLiveInterval = int.MaxValue;
        vm.ElmLiveSamples = -1;
        check(vm.ElmLiveDrive && vm.ElmLiveInterval == 5 && vm.ElmLiveSamples == 300 && vm.ElmLiveDuration.Length > 0,
            "drive-preset-bounds", vm.ElmLiveDuration);
        Run(vm.ThermostatPresetCommand);
        check(!vm.ElmLiveDrive && vm.ElmLiveInterval == 10 && vm.ElmLiveSamples == 180, "stand-preset", "");
        Run(vm.ThermostatSimulateOpenCommand);
        var earlier = vm.CurrentRecording!;
        foreach (var t in new[] { "-40", "21,5", "50", "50.01", "-41", "NaN", "Infinity" })
        {
            vm.ThermostatAmbient = t;
            check(vm.ThermostatInputInfo.Contains("zwischen") == (t is "50.01" or "-41" or "NaN" or "Infinity"),
                "ambient-" + t, vm.ThermostatInputInfo);
        }
        vm.ThermostatAmbient = "15";
        Run(vm.ThermostatSimulateOkCommand);
        vm.ShowThermostatComparison(earlier, vm.CurrentRecording!);
        check(vm.ThermostatCompareVisible && vm.ThermostatCompareHeadline.Length > 0
            && vm.ThermostatCompareRows.Count > 0, "thermal-comparison", vm.ThermostatCompareExplanation);
        vm.ShowThermostatCompareError("fixture");
        check(!vm.ThermostatCompareVisible && vm.ThermostatCompareRows.Count == 0
            && vm.ThermostatCompareHeadline == "fixture", "thermal-no-stale-comparison", "");
        foreach (var scenario in ElmLiveLab.Names)
        {
            Run(vm.ElmLiveSimulateCommand, scenario);
            check(vm.ElmLiveStatus.StartsWith("SIMULATION") && !vm.CanReadElmLive && !vm.HardwareBusy,
                "live-example-" + scenario, vm.ElmLiveStatus);
        }
    }

    private static void Events(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        vm.AnalyzeMeasurementEvents();
        check(vm.EventRows.Count == 0 && vm.EventStatus.Contains("Kein Diagnosepaket"), "events-no-package", vm.EventStatus);
        void Missing(Action action, string expected, string name)
        {
            try { action(); check(false, name, "accepted"); }
            catch (InvalidOperationException ex) { check(ex.Message.Contains(expected), name, ex.Message); }
        }
        Missing(() => vm.ExportEventReview(), "Keine aktuelle", "events-no-review-to-export");
        var demo = Telemetry.MakeDemo(1);
        Missing(() => vm.CompareMeasurementEvents(demo), "Kein Diagnosepaket", "compare-needs-package");
        vm.AddMeasurementEventMarkers();
        vm.AttachMeasurementEvents();
        var package = OfflineDiagnosticPackages.Load(Example("q5-offline-package.json"));
        vm.SetEventPackage(package);
        vm.AnalyzeMeasurementEvents();
        check(vm.EventRows.Count == 0 && vm.EventStatus.Contains("Keine Messwert"), "events-no-data", vm.EventStatus);
        Missing(() => vm.CompareMeasurementEvents(demo), "Keine aktuelle", "compare-needs-current-data");
        var data = ExternalMeasurements.Load(Example("event-synthetic.csv"),
            ExternalMeasurements.LoadMapping(Example("event-synthetic-mapping.json")));
        vm.ImportMeasurement(data);
        vm.AnalyzeMeasurementEvents();
        var report = vm.ExportEventReview();
        check(report.Events.Count > 0 && vm.EventRows.Count == report.Events.Count + report.Rules.Count
            && vm.EventPackageInfo.Contains(package.Id), "events-synthetic", vm.EventStatus);
        Run(vm.DossierCruiseCommand);
        vm.AttachMeasurementEvents();
        check(vm.EventStatus.Contains("Zuerst Messwertakte") && vm.ExportDossier().EventPackage == null,
            "no-attachment-to-signal-case", vm.EventStatus);
        var full = vm.ExportWorkspace() with
        {
            Markers = Enumerable.Range(0, MeasurementWorkbench.MaxMarkers)
                .Select(i => new MeasurementMarker(0, "Manual " + i)).ToArray()
        };
        vm.ImportWorkspace(full);
        vm.AnalyzeMeasurementEvents();
        vm.AddMeasurementEventMarkers();
        check(vm.EventStatus.Contains(report.Events.Count + " wegen Markierungslimit") &&
            vm.ExportWorkspace().Markers!.SequenceEqual(full.Markers), "event-limit-preserves-manual-markers", vm.EventStatus);
        Run(vm.MeasurementClearMarkersCommand);
        vm.AddMeasurementEventMarkers();
        var count = vm.MeasurementMarkerRows.Count;
        vm.AddMeasurementEventMarkers();
        check(count > 0 && vm.MeasurementMarkerRows.Count == count, "events-mark-once", "");
        try { vm.CompareMeasurementEvents(data); check(false, "self-comparison-accepted", ""); }
        catch (InvalidDataException) { check(vm.RepairComparisonText.Contains("Keine gültige"), "no-self-comparison", ""); }
        var earlier = data with { Frames = data.Frames.Select(t => t with { CapturedAt = t.CapturedAt.AddDays(-1) }).ToArray() };
        vm.CompareMeasurementEvents(earlier);
        check(vm.RepairComparisonText.Length > 0, "event-comparison", "");
        vm.AgentContext = "cold-start";
        vm.AgentTopic = "coolant";
        Run(vm.DossierWorkspaceCommand);
        vm.AttachMeasurementEvents();
        check(vm.ExportDossier().EventPackage?.Id == package.Id, "events-bind-to-case", vm.EventStatus);
        Run(vm.MeasurementDemoCommand);
        check(vm.EventRows.Count == 0, "new-recording-invalidates-events", vm.EventStatus);
        vm.AnalyzeMeasurementEvents();
        vm.AttachMeasurementEvents();
        check(vm.EventStatus.Contains("unterschiedliche Daten"), "events-reject-mismatched-case", vm.EventStatus);
    }

    private static void ManualSignals(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        Run(vm.DigitalDemoCommand);
        var demo = vm.ExportDigital();
        vm.DigitalZoomIndex = 1;
        vm.DigitalPan = 200;
        vm.DigitalPan = double.NaN;
        check(vm.DigitalPan == 100 && !vm.DigitalEditable, "digital-pan-bounds", "");
        vm.DigitalStepIndex = 1;
        Run(vm.DigitalStartCommand);
        try { vm.ImportDigital(demo); check(false, "digital-import-during-edit", ""); }
        catch (InvalidOperationException) { check(vm.DigitalEditable, "digital-edit-protected", ""); }
        for (int i = 0; i < 3; i++)
        {
            vm.DigitalEngineIndex = vm.DigitalColumnIndex = i == 1 ? 2 : 1;
            Thread.Sleep(5); // Manual samples must have distinct millisecond timestamps.
            Run(vm.DigitalPhaseCommand);
        }
        Run(vm.DigitalStopCommand);
        check(!vm.DigitalEditable && vm.ExportDigital().Samples.Count == 3 && vm.DigitalNextPhase.Contains("vollständig"),
            "manual-phases", vm.DigitalStatus);
        vm.ImportDigital(demo);
        check(vm.ExportDigital().Samples.Count == demo.Samples.Count && vm.DigitalIdle, "digital-restore", "");
        Run(vm.DossierDemoCommand);
        Run(vm.DossierDigitalCommand);
        check(vm.ExportDossier().DigitalCaptures?.Count > 0, "digital-case", vm.DossierStatus);
    }

    private static void ReferenceFiles(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        Run(vm.ReferenceDemoCommand);
        check(vm.CurrentReferenceResult != null && vm.ReferenceRows.Count > 0, "reference-fixtures", vm.ReferenceScanStatus);
        vm.CandidateScanInput = "{}";
        Run(vm.ReferenceCompareCommand);
        check(vm.CurrentReferenceResult == null && vm.ReferenceRows.Count == 0, "reference-invalid", vm.ReferenceScanStatus);
        var selectedMode = vm.LegacyMode;
        vm.LegacyMode = -1;
        vm.LegacyMode = vm.LegacyModes.Length;
        check(vm.LegacyMode == selectedMode, "invalid-legacy-index-ignored", "");
        vm.ReferenceScanInput = null!;
        vm.CandidateScanInput = null!;
        check(vm.ReferenceScanInput == "" && vm.CandidateScanInput == "", "empty-reference-inputs", "");
        Run(vm.ReferenceResetCommand);
        var referenceText = vm.ReferenceScanInput;
        var candidateText = vm.CandidateScanInput;
        vm.ReferenceScanInput = referenceText;
        vm.CandidateScanInput = candidateText;
        check(vm.ReferenceScanInput.Contains("carport") && vm.CandidateScanInput.Contains("autodiag"), "reference-templates", "");
        foreach (var topic in vm.ReferencePlanTopics)
        {
            vm.ReferencePlanTopic = topic;
            Run(vm.ReferencePlanCommand);
            check(vm.ReferencePlanText.Length > 0, "reference-plan-" + topic, "");
        }
        Run(vm.ModuleHistoryDemoCommand);
        check(vm.ModuleHistoryText.Length > 0, "reference-module-history", "");
        Run(vm.DossierCruiseCommand);
        vm.ImportWorkflow(DeclarativeWorkflow.Load(Example("q5-cruise-workflow.json")));
        check(vm.ExportDossier().Workflow != null && vm.WorkflowSummary.Length > 0, "case-workflow", vm.DossierStatus);
        vm.RemoveWorkflow();
        check(vm.ExportDossier().Workflow == null, "case-remove-workflow", vm.DossierStatus);
        vm.ResetWorkflow();
        check(vm.ExportDossier().Workflow != null, "case-reset-workflow", vm.DossierStatus);
    }
}
