using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void Labs(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        var adapter = vm.SelectedAdapterScenario;
        var probe = vm.SelectedProbeLabScenario;
        vm.SelectedAdapterScenario = null!;
        vm.SelectedAdapterScenario = "not-a-scenario";
        vm.SelectedProbeLabScenario = null!;
        vm.SelectedProbeLabScenario = probe with { Id = "missing" };
        check(vm.SelectedAdapterScenario == adapter && vm.SelectedProbeLabScenario == probe,
            "labs-keep-selection-for-detached-or-missing-entry", "");
        foreach (var scenario in vm.AdapterScenarios)
        {
            vm.SelectedAdapterScenario = scenario;
            Run(vm.AdapterLabRunCommand);
            check(vm.AdapterLabText.Contains("Erwartung erfüllt") && vm.AdapterLabText.Contains(scenario),
                "adapter-" + scenario, vm.AdapterLabText);
        }
        Run(vm.AdapterLabSuiteCommand);
        check(vm.AdapterLabText.StartsWith("SIMULATION") && !vm.AdapterLabText.Contains("FAIL"), "adapter-suite", vm.AdapterLabText);
        foreach (var scenario in vm.ProbeLabScenarios)
        {
            vm.SelectedProbeLabScenario = scenario;
            Run(vm.ProbeLabRunCommand);
            check(vm.ProbeLabText.Contains(scenario.Label) && vm.ProbeLabText.Contains("Erwartung erfüllt"), "probe-" + scenario.Id, vm.ProbeLabText);
        }
        Run(vm.ProbeLabSuiteCommand);
        check(vm.ProbeLabText.StartsWith("SIMULATION") && !vm.ProbeLabText.Contains("Abweichung"), "probe-suite", vm.ProbeLabText);
        foreach (var operation in vm.LabOperations)
        {
            vm.LabOperation = operation;
            foreach (var scenario in vm.LabScenarios)
            {
                vm.LabScenario = scenario;
                Run(vm.LabRunCommand);
                check(vm.LabResult.StartsWith("SIMULATION") && vm.LabResult.Contains("entspricht Erwartung"),
                    $"virtual-{operation}-{scenario.Id}", vm.LabResult);
            }
        }
        Run(vm.LabSuiteCommand);
        check(!vm.CanConfirmStationary && !vm.CanQueryFaults && !vm.CanReadElm, "virtual-no-permission", "");
        vm.StandardReadiness = "41 01 81 07 00 00";
        vm.StandardConfirmed = "43 01 01 28";
        vm.StandardPending = "47 00";
        vm.StandardPermanent = "4A 00";
        Run(vm.StandardReviewCommand);
        check(vm.StandardReviewText.Contains("P0128") && vm.StandardReviewText.Contains("NICHT VERIFIZIERT"),
            "manual-standard", vm.StandardReviewText);
        vm.StandardConfirmed = "";
        check(!vm.StandardReviewText.Contains("P0128"), "manual-invalidated", "");
        vm.StandardReadiness = "";
        vm.StandardConfirmed = "";
        vm.StandardPending = "47 01 01 28";
        vm.StandardPermanent = "4A 00";
        Run(vm.StandardReviewCommand);
        check(vm.StandardReviewText.Contains("P0128: bestätigt unbekannt") &&
            vm.StandardReviewText.Contains("pending gemeldet") && vm.StandardReviewText.Contains("permanent nicht in Antwort"),
            "unknown-and-empty-lists-remain-distinct", vm.StandardReviewText);
        var preservedOperation = vm.LabOperation;
        vm.LabOperation = "unknown";
        vm.LabOperation = null!;
        vm.LabScenario = null;
        Run(vm.LabRunCommand);
        check(vm.LabOperation == preservedOperation && vm.LabResult.Contains("Szenario auswählen"),
            "detached-virtual-scenario-cannot-run", vm.LabResult);
        vm.LabScenario = vm.LabScenarios.First();
        foreach (var (index, id, data) in new[] {
            (0, "01", "61 01 00"), (1, "80", "5A 80 01"),
            (2, "00", File.ReadAllText(Example("tp20-synthetic.txt"))), (3, "05", "42 05 00 50") })
        {
            vm.LegacyMode = index;
            vm.LegacyId = id;
            vm.LegacyFrame = "00";
            vm.LegacyInput = data;
            Run(vm.LegacyDecodeCommand);
            check(vm.LegacyResult.StartsWith("{"), "legacy-decode-" + index, vm.LegacyResult);
            vm.LegacyInput = "not-hex";
            Run(vm.LegacyDecodeCommand);
            check(!vm.LegacyResult.StartsWith("{"), "legacy-reject-" + index, vm.LegacyResult);
        }
        vm.ProbeResultPath = Save(dir, "bad.json", new { state = "ok" });
        vm.ProbeJournalPath = vm.ProbeResultPath;
        Dispatch(() => Run(vm.ReviewProbeEvidenceCommand));
        check(!vm.CanConfirmStationary && vm.ProbeEvidenceText.Length > 0, "untrusted-probe", vm.ProbeEvidenceText);
    }

    private static void LocalRecords(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        vm.VehicleLabel = "Workshop profile";
        vm.VehicleYear = "2010";
        Run(vm.HistoryAddVehicleCommand);
        Run(vm.VehicleHistoryEvaluateCommand);
        Run(vm.FaultHistoryEvaluateCommand);
        check(!vm.HasFaultHistory && vm.VehicleHistoryRows.Count == 0 && vm.VehicleHistoryStatus.StartsWith("0 Lesung"), "new-profile-no-history", vm.VehicleHistoryStatus);
        Run(vm.VehicleHistorySimulateCommand);
        Run(vm.FaultHistorySimulateCommand);
        check(vm.HasVehicleHistory && vm.VehicleHistoryRows.Count > 0 && vm.VehicleHistoryVerdict.Length > 0
            && vm.FaultHistoryRows.Count > 0, "synthetic-histories", vm.FaultHistoryStatus);
        vm.DtcLookup = "P0128";
        check(vm.DtcLookupResult.Contains("P0128"), "dtc-known", vm.DtcLookupResult);
        vm.DtcLookup = "n/a";
        check(!vm.DtcLookupResult.Contains("P0128"), "dtc-unknown", vm.DtcLookupResult);
        Run(vm.LocalDataRefreshCommand);
        check(vm.LocalDataText.Length > 0 && !vm.LocalDataDeleteArmed, "data-overview", "");
        Run(vm.DeleteVehicleHistoryCommand);
        check(vm.LocalDataStatus.Length == 0, "unarmed-delete-blocked", "");
        if (!AppPaths.IsOverridden || !Path.GetFullPath(vm.BatteryHistoryPath()).StartsWith(AppPaths.Root))
            throw new InvalidOperationException("History isolation");
        var export = DesktopFiles.DefaultPath("offline-test.html");
        if (export.Length > 0)
        {
            if (Path.GetDirectoryName(export) != AppPaths.Combine("private"))
                throw new InvalidOperationException("Export isolation");
            check(DesktopFiles.PrepareExport(export) == export && Directory.Exists(Path.GetDirectoryName(export)),
                "default-export-creates-private-folder", "");
        }
        var batteryPath = vm.BatteryHistoryPath();
        Directory.CreateDirectory(Path.GetDirectoryName(batteryPath)!);
        if (!File.Exists(batteryPath)) File.WriteAllText(batteryPath, "[]");
        if (OperatingSystem.IsWindows())
        {
            using var locked = File.Open(batteryPath, FileMode.Open, FileAccess.Read, FileShare.None);
            vm.LocalDataDeleteArmed = true;
            Run(vm.DeleteBatteryHistoryCommand);
            check(!vm.LocalDataDeleteArmed && vm.LocalDataStatus.StartsWith("Nicht gelöscht") && File.Exists(batteryPath),
                "locked-history-delete-preserves-data-and-consumes-confirmation", vm.LocalDataStatus);
        }
        vm.LocalDataDeleteArmed = true;
        Run(vm.DeleteBatteryHistoryCommand);
        check(!vm.LocalDataDeleteArmed && vm.LocalDataStatus == "Batterie-Verlauf gelöscht." && !File.Exists(batteryPath),
            "battery-delete-once", vm.LocalDataStatus);
        vm.LocalDataDeleteArmed = true;
        Run(vm.DeleteBatteryHistoryCommand);
        check(!vm.LocalDataDeleteArmed && vm.LocalDataStatus.Contains("keinen Batterie-Verlauf"),
            "empty-history-delete-is-distinct", vm.LocalDataStatus);
        vm.LocalDataDeleteArmed = true;
        Run(vm.DeleteVehicleHistoryCommand);
        check(!vm.LocalDataDeleteArmed && vm.LocalDataStatus.Contains("0 Lesung"), "simulation-not-archived", vm.LocalDataStatus);

        int n = vm.ServiceRows.Count;
        Run(vm.ServiceAddCommand);
        var row = vm.ServiceRows.Last();
        row.Name = "Offline service";
        row.IntervalKm = "-1";
        Run(vm.ServiceSaveCommand);
        check(vm.ServiceDirty && vm.ServiceStatus.StartsWith("Nicht gespeichert"), "service-invalid", vm.ServiceStatus);
        row.IntervalKm = "15000";
        row.IntervalMonths = "12";
        vm.ServiceKm = "42000";
        Run(vm.ServiceDoneCommand, row);
        check(!vm.ServiceDirty && row.LastKm == "42000" && row.LastDate.Length > 0, "service-done", vm.ServiceStatus);
        Run(vm.TimelineRefreshCommand);
        check(vm.VehicleFileHtml(DateTimeOffset.Now).Contains("Offline service"), "service-in-report", "");
        Run(vm.ServiceRemoveCommand, vm.ServiceRows.Single(r => r.Name == "Offline service"));
        Run(vm.ServiceSaveCommand);
        check(!vm.ServiceDirty && vm.ServiceRows.Count == n, "service-remove", vm.ServiceStatus);
    }

    private static void CaseReferences(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        vm.VehicleLabel = "Synthetic manual fixture";
        vm.VehicleYear = "2010";
        Run(vm.HistoryAddVehicleCommand);
        var profile = vm.HistoryVehicle!;
        Run(vm.DossierCruiseCommand);
        Run(vm.DossierLoadVehicleProfilesCommand);
        check(vm.DossierVehicleAssociationOpen && !vm.DossierCanBindVehicle, "case-unbound", vm.DossierStatus);
        vm.DossierVehicleSelection = vm.HistoryVehicles.Single(v => v.Id == profile.Id);
        Run(vm.DossierBindVehicleCommand);
        var original = vm.ExportDossier();
        check(original.VehicleProfileId == profile.Id && vm.DossierReferenceAvailable,
            "case-selected-profile", vm.DossierVehicleProfileText);
        Run(vm.DossierLoadReferencesCommand);
        check(vm.DossierReferenceChoices.Count == 0, "no-cross-profile-reference", vm.DossierReferenceStatus);
        // Model the supported manual input format with made-up identifiers and a fixed fixture time.
        var capture = ReferenceScans.Demo(false) with { Source = "manual-unverified", VehicleAlias = "Synthetic" };
        vm.HistoryKind = OBDetektiv.History.HistoryStore.ReferenceKind;
        vm.HistoryReferenceContext = "Synthetic stationary fixture";
        vm.HistoryInputPath = Save(dir, "manual.json", capture);
        vm.ConfirmHistoryReference = true;
        var sameKind = vm.HistoryKind;
        var samePath = vm.HistoryInputPath;
        vm.HistoryKind = sameKind;
        vm.HistoryInputPath = samePath;
        check(vm.ConfirmHistoryReference, "unchanged-reference-keeps-approval", "");
        Run(vm.HistoryImportCommand);
        check(!vm.ConfirmHistoryReference && !vm.HistoryResult.StartsWith("Fehler"), "manual-reference-import", vm.HistoryResult);
        Run(vm.DossierLoadReferencesCommand);
        vm.DossierReferenceSelection = vm.DossierReferenceChoices.Single();
        Run(vm.DossierAttachReferenceCommand);
        check(vm.DossierHasReference && vm.ExportDossier().ReferenceSnapshot != null && !vm.CanConfirmStationary,
            "reference-grants-no-access", vm.DossierStatus);
        check(vm.DossierReferenceCaption.StartsWith("Zugeordnet") && vm.DossierReferenceText.Length>0 &&
            vm.DossierVehicleProfileText.Contains(profile.Id), "case-presents-bound-reference",vm.DossierReferenceCaption);
        vm.DossierDefinitionPath = null!;
        Run(vm.DossierCheckDefinitionsCommand);
        check(!vm.DossierCanCheckDefinitions && vm.DossierDefinitionPath == "" && vm.DossierDefinitionStatus == "",
            "missing-definition-file-cannot-authorize-a-match", vm.DossierDefinitionStatus);
        vm.DossierDefinitionPath = Example("definitions-demo.json");
        Run(vm.DossierCheckDefinitionsCommand);
        check(vm.DossierDefinitionStatus.Contains("unbestätigtes Profil") && !vm.CanQueryRoute,
            "definition-offline-only", vm.DossierDefinitionStatus);
        var matched = vm.DossierDefinitionStatus;
        vm.DossierDefinitionPath = Example("definitions-demo.json");
        check(vm.DossierDefinitionStatus == matched, "same-definition-keeps-current-comparison", matched);
        vm.DossierDefinitionPath = vm.HistoryInputPath;
        check(vm.DossierDefinitionStatus.Length == 0, "definition-selection-invalidates", "");
        Run(vm.DossierCheckDefinitionsCommand);
        check(vm.DossierDefinitionStatus.Contains("fehlgeschlagen"), "reject-wrong-definition-schema", vm.DossierDefinitionStatus);
        vm.CompareDossier(original);
        vm.DossierRecheckBeforeConditions = "synthetic A";
        vm.DossierRecheckAfterConditions = "synthetic B";
        Run(vm.DossierRefreshRecheckCommand);
        check(vm.DossierRecheckAvailable && vm.DossierRecheckSummary.Contains("synthetic B"), "case-recheck-context", vm.DossierRecheckSummary);
        var comparison = vm.DossierRecheckSummary;
        vm.DossierRecheckBeforeConditions = "synthetic A";
        vm.DossierRecheckAfterConditions = "synthetic B";
        check(vm.DossierRecheckSummary == comparison, "unchanged-conditions-do-not-discard-result", vm.DossierRecheckSummary);
        vm.DossierRecheckAfterConditions = new string('X', CruiseRecheckPlan.MaxConditionsLength + 1);
        Run(vm.DossierRefreshRecheckCommand);
        check(vm.DossierRecheckSummary.Contains("konnte nicht"), "case-recheck-length", vm.DossierRecheckSummary);
        Run(vm.DossierRemoveReferenceCommand);
        check(!vm.DossierHasReference && vm.ExportDossier().VehicleProfileId == profile.Id,
            "remove-reference-keeps-profile", vm.DossierStatus);
        vm.RouteTracePath = Example("route-trace-synthetic.json");
        Run(vm.LoadRouteTraceCommand);
        check(vm.RouteTraceStatus.StartsWith("Offline-Import") && !vm.CanQueryRoute, "trace-no-permission", vm.RouteTraceStatus);
        vm.RouteTracePath = vm.HistoryInputPath;
        Run(vm.LoadRouteTraceCommand);
        check(vm.RouteTraceText.StartsWith("Keine gültige"), "trace-rejects-reference", vm.RouteTraceStatus);
        Run(vm.MeasurementDemoCommand);
        for (int i = 0; i < vm.InstrumentProfiles.Length; i++)
        {
            vm.InstrumentProfile = i;
            Run(vm.ApplyInstrumentProfileCommand);
            Run(vm.AnalyzeSeriesCommand);
            check(vm.InstrumentTiles.Count > 0 && vm.SeriesRows.Count > 0, "instrument-profile-" + i, vm.SeriesStatus);
        }
        vm.SeriesGap = "-1";
        Run(vm.AnalyzeSeriesCommand);
        check(vm.SeriesRows.Count == 0, "series-negative-gap", vm.SeriesStatus);
        foreach (var (search, index) in new[] { ("j2534", 0), ("elm", 1) })
        {
            vm.LauncherOpen = true;
            vm.NavigationQuery = search;
            vm.NavigationSelected = vm.NavigationChoices.First(x => x.Index == 4);
            Run(vm.GoNavigationCommand);
            check(vm.Page == 4 && vm.ConnectionIndex == index && !vm.LauncherOpen && !vm.CanReadElm,
                "navigate-offline-" + search, vm.NavigationHint);
        }
    }

    private static void Guided(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        Run(vm.DossierDemoCommand);
        check(!vm.GuidedCanStart, "no-manual-in-simulation", "");
        Run(vm.DossierCruiseCommand);
        if (!Path.GetFullPath(vm.RecoveryRoot).StartsWith(AppPaths.Root)) throw new InvalidOperationException("Recovery isolation");
        vm.RecoveryEnabled = true;
        check(vm.RecoveryStatus.StartsWith("Privater Wiederherstellungspunkt"), "private-checkpoint", vm.RecoveryStatus);
        vm.GuidedSelection = vm.GuidedChoices.First();
        Run(vm.GuidedStartCommand);
        check(vm.DigitalEditable && vm.Page == 13 && !vm.GuidedCanMerge, "guided-locked", vm.DigitalStatus);
        for (int i = 0; i < 3; i++)
        {
            vm.DigitalEngineIndex = vm.DigitalColumnIndex = i == 1 ? 2 : 1;
            Thread.Sleep(5);
            Run(vm.DigitalPhaseCommand);
        }
        Run(vm.DigitalStopCommand);
        check(vm.GuidedCanMerge, "guided-three-phases", vm.DigitalStatus);
        Run(vm.GuidedMergeCommand);
        check(!vm.GuidedCanMerge && vm.ExportDossier().DigitalCaptures?.Count == 1, "guided-merge-once", vm.DossierStatus);
        vm.RecoveryEnabled = false;
        vm.OpenJournalReview(Path.Combine(dir, "absent"));
        check(vm.JournalText.Contains("nicht ausgewertet"), "journal-missing", vm.JournalText);

        Run(vm.MeasurementDemoCommand);
        vm.TriggerMetric = 0;
        vm.TriggerDirection = 1;
        vm.TriggerThreshold = "not-a-number";
        Run(vm.AnalyzeTriggersCommand);
        check(vm.TriggerRows.Count == 0, "invalid-trigger", vm.TriggerStatus);
        vm.TriggerThreshold = "12";
        vm.TriggerHysteresis = "0.1";
        vm.TriggerBefore = vm.TriggerAfter = "2";
        vm.TriggerGap = "5";
        Run(vm.AnalyzeTriggersCommand);
        Run(vm.MarkTriggersCommand);
        check(vm.TriggerStatus.Length > 0, "recorder-review", vm.TriggerStatus);
        for (int i = 0; i < 2; i++)
        {
            vm.RecorderProfile = i;
            Run(vm.RecorderDemoCommand);
            check(vm.RecorderSummary.Contains("virtuelle"), "recorder-budget-" + i, vm.RecorderSummary);
        }
    }
}
