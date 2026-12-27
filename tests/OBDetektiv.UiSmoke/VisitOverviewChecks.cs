using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void VisitOverview(MainViewModel vm,string dir,Action<bool,string,string> check)
    {
        ManeuverViewChecks.Run(check);
        var originalStatus = vm.WorkshopCopyStatus;
        bool attempted = false;
        Dispatch(async () => await vm.CopyWorkshopTextAsync(_ => { attempted = true; return Task.CompletedTask; }));
        check(!attempted && vm.WorkshopCopyStatus == originalStatus,
            "empty-visit-cannot-copy-a-workshop-note", vm.WorkshopCopyStatus);
        check(vm.WorkshopText()==null && vm.StepFaultsState.Contains("offen") &&
            vm.StepLiveState.Contains("offen") && vm.StepReportState.Contains("offen") &&
            vm.StepAdapterState.Contains("offen"),"empty-overview",vm.VisitContents);
        check(vm.VisitContents.Contains("Notizen: leer") && vm.VisitContents.Contains("nicht gelesen") &&
            vm.VisitContents.Contains("nicht ausgewertet"),"unknown-evidence-summary",vm.VisitContents);
        check(vm.ThermostatInputInfo.Contains("noch nicht gelesen"),"no-thermostat-codes",vm.ThermostatInputInfo);
        foreach (var value in new[] { "NaN", "51", "-40,1", "unknown" })
        {
            vm.ThermostatAmbient=value;
            check(vm.ThermostatInputInfo.Contains("bitte als Zahl"),"outside-ambient-"+value,vm.ThermostatInputInfo);
        }
        foreach (var value in new[] { "-40", "50", "2,5", " " })
        {
            vm.ThermostatAmbient=value;
            check(!vm.ThermostatInputInfo.Contains("bitte als Zahl"),"valid-ambient-"+value,vm.ThermostatInputInfo);
        }
        vm.VisitNotes=new string('a',VisitReport.MaxNotes+1);
        check(vm.VisitContents.Contains("Notizen zu lang"),"notes-limit-warning","");
        vm.VisitNotes="local observation";
        check(vm.VisitContents.Contains("✓ Notizen") && !vm.VisitContents.Contains("zu lang"),"notes-length-corrected","");
        var oldPage=vm.Page;
        Run(vm.ApplyDtcCheckCommand,null);
        Run(vm.ApplyDtcCheckCommand,"unknown");
        check(vm.Page==oldPage,"unknown-dtc-check-keeps-page","");
        foreach(var (id,page) in new[] { ("battery",6),("cruise",2),("vehicle-data",3),("thermostat-stand",6),
            ("drive-full-load",6),("idle-extended",6) })
        {
            Run(vm.ApplyDtcCheckCommand,id);
            check(vm.Page==page && !vm.HardwareBusy && !vm.ElmLiveConsent &&
                !vm.CanConfirmStationary && !vm.CanStartProbe,"preset-selects-only-"+id,vm.StandHint);
            if(id=="drive-full-load" || id=="idle-extended")
                check(vm.ElmLiveExtended && vm.ElmLiveDrive==(id=="drive-full-load") && vm.ElmLiveInterval==2 &&
                    vm.ElmLiveSamples==(id=="drive-full-load" ? 60 : 30),"preset-window-"+id,vm.ElmLiveStatus);
        }
        Run(vm.ThermostatDrivePresetCommand);
        check(vm.ElmLiveDrive && vm.ElmLiveSamples==300 && vm.ElmLiveInterval==5 && !vm.HardwareBusy,
            "drive-preset-no-start",vm.ElmLiveStatus);
        Run(vm.ThermostatPresetCommand);
        check(!vm.ElmLiveDrive && vm.ElmLiveSamples==180 && vm.ElmLiveInterval==10 && !vm.HardwareBusy,
            "stationary-preset-no-start",vm.ElmLiveStatus);
        Run(vm.ThermostatSimulateOpenCommand);
        check(vm.ThermostatInputInfo.Contains("P0128") && vm.VisitContents.Contains("SIMULATION") &&
            vm.StepLiveState.Contains("Beispiel"),"simulated-codes-visible",vm.ThermostatInputInfo);
        Run(vm.ThermostatSimulateOkCommand);
        check(!vm.ThermostatInputInfo.Contains("P0128") && vm.ThermostatInputInfo.Contains("keine"),
            "new-scenario-replaces-codes",vm.ThermostatInputInfo);
        Run(vm.ThermostatCompareExampleCommand);
        check(vm.ThermostatCompareVisible && vm.ThermostatCompareRows.Count>0 &&
            vm.ThermostatCompareExplanation.Length>0 && vm.ThermostatCompareCaveats.Length>0,
            "thermostat-comparison-details",vm.ThermostatCompareHeadline);
        vm.ShowThermostatCompareError("incomplete");
        check(!vm.ThermostatCompareVisible && vm.ThermostatCompareHeadline=="incomplete" &&
            vm.ThermostatCompareExplanation=="" && vm.ThermostatCompareRows.Count==0 && vm.ThermostatCompareCaveats=="",
            "comparison-error-clears-old-results",vm.ThermostatCompareHeadline);
        vm.ConnectionIndex=1;
        Run(vm.ElmSimulateCommand);
        check(vm.StepAdapterState.Contains("Beispiel") && !vm.CanReadElm,"simulation-not-a-real-adapter",vm.StepAdapterState);
        Run(vm.ElmFaultsSimulateCommand);
        check(vm.WorkshopText() is { Length:>0 } && vm.StepFaultsState.Contains("Fehlerspeicher (Beispiel)"),
            "simulated-workshop-note",vm.StepFaultsState);
        Run(vm.VehicleDataSimulateCommand);
        check(vm.StepFaultsState.Contains("Fahrzeugdaten (Beispiel)") && vm.VisitContents.Contains("✓ Fahrzeugdaten"),
            "simulated-data-summary",vm.StepFaultsState);
        Run(vm.VehicleHistorySimulateCommand);
        check(vm.VisitContents.Contains("✓ Verlauf"),"simulated-history-summary",vm.VisitContents);
        check(vm.VehicleHistoryRows.Count>0 && vm.VehicleHistoryRows.All(r=>r.Contains("Simulation")) &&
            vm.VehicleHistoryVerdict.Length>0 && vm.VehicleHistoryFindings.Count>0,"simulation-rows-with-origin",vm.VehicleHistoryStatus);
        foreach (var (query,wanted) in new[] { ("","allgemeine Codes"),("P0128","P0128"),("xyz123xyz","Kein Code"),("Sensor","Treffer") })
        {
            vm.DtcLookup=query;
            check(vm.DtcLookupResult.Contains(wanted),"diagnostic-code-search-"+query,vm.DtcLookupResult);
        }
        vm.MarkVisitReportSaved();
        check(vm.StepReportState.Contains("gespeichert um"),"report-save-time",vm.StepReportState);
        Dispatch(async () => await vm.FlushVisitsForCloseAsync());
    }
}
