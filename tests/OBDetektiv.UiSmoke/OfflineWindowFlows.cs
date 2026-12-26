using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void Labs(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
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
        vm.LocalDataDeleteArmed = true;
        Run(vm.DeleteBatteryHistoryCommand);
        check(!vm.LocalDataDeleteArmed && vm.LocalDataStatus.Length > 0, "battery-delete-once", "");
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
