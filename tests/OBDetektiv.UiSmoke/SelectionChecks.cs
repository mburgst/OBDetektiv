using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    private static void SelectionChanges(MainViewModel vm, string dir, Action<bool,string,string> check)
    {
        // Only inject a simulated discovery result. No adapter or worker command is invoked.
        vm.ConnectionIndex = 1;
        var a = new ElmPort("COM97", new string('A',64));
        var b = new ElmPort("COM98", new string('B',64));
        typeof(MainViewModel).GetProperty(nameof(vm.ElmPorts))!.SetValue(vm, new[] {a,b});
        vm.SelectedElmPort = new ElmPort("COM97", new string('C',64));
        check(vm.SelectedElmPort == null && !vm.CanConfirmElmLive,"reject-unknown-binding","");
        vm.SelectedElmPort = a;
        vm.ElmConsent = true;
        check(vm.CanReadElm && !vm.CanReadElmFaults && !vm.CanReadElmLive, "selection-separate-consents", "");
        vm.ElmFaultMode = true;
        vm.ElmFaultConsent = true;
        check(!vm.ElmConsent && vm.CanReadElmFaults, "selection-fault-mode-consent", "");
        vm.ElmLiveConsent = vm.BatteryConsent = vm.VehicleDataConsent = true;
        check(vm.CanReadElmLive && vm.CanRunBattery && vm.CanReadVehicleData,"selection-first-port","");
        vm.SelectedElmPort = b;
        check(!vm.ElmLiveConsent && !vm.CanReadElmLive, "change-port-revokes-live", "");
        check(!vm.BatteryConsent && !vm.CanRunBattery, "change-port-revokes-battery", "");
        check(!vm.VehicleDataConsent && !vm.CanReadVehicleData, "change-port-revokes-data", "");
        check(!vm.ElmFaultConsent && !vm.CanReadElmFaults, "change-port-revokes-faults", "");
        vm.ElmFaultMode = false;
        foreach (var samples in vm.ElmLiveSampleOptions)
        foreach (var interval in vm.ElmLiveIntervalOptions)
        {
            vm.ElmLiveConsent = true;
            vm.ElmLiveSamples = samples;
            check(!vm.CanReadElmLive && vm.ElmLiveSamples == samples, $"sample-choice-{samples}-{interval}", "");
            vm.ElmLiveConsent = true;
            vm.ElmLiveInterval = interval;
            check(!vm.CanReadElmLive && vm.ElmLiveInterval == interval, $"interval-choice-{samples}-{interval}", "");
            vm.ElmLiveConsent = true;
            vm.ElmLiveExtended = true;
            check(!vm.CanReadElmLive && vm.ElmLiveDuration.Contains("nur Grundwerte") == (interval == 1),
                $"extended-choice-{samples}-{interval}", vm.ElmLiveDuration);
        }
        vm.ElmLiveConsent = true;
        vm.ElmLiveDrive = true;
        check(!vm.CanReadElmLive && vm.ElmLiveConsentText.Contains("im Stand"), "drive-choice-requires-confirmation","");
        vm.ElmLiveDrive = false;
        vm.ElmLiveSamples = -1;
        vm.ElmLiveInterval = 0;
        check(vm.ElmLiveSamples == 300 && vm.ElmLiveInterval == 10, "invalid-plan-values-ignored", "");
        vm.ElmLiveConsent = vm.BatteryConsent = vm.VehicleDataConsent = true;
        vm.SelectedElmPort = null;
        vm.SelectedElmPort = a;
        check(!vm.CanReadElmLive && !vm.CanRunBattery && !vm.CanReadVehicleData, "clear-port-cannot-revive-consent","");

        // Exercise the UI lock without a device operation.
        var busy=typeof(MainViewModel).GetProperty(nameof(vm.HardwareBusy))!;
        busy.SetValue(vm,true);
        try
        {
            vm.SelectedElmPort=b;
            vm.ConnectionIndex=0;
            vm.ElmFaultMode=true;
            vm.ElmLiveSamples=10;
            vm.ElmLiveInterval=2;
            vm.ElmLiveExtended=false;
            vm.ElmLiveDrive=true;
            vm.ElmConsent=vm.ElmFaultConsent=vm.ElmLiveConsent=vm.BatteryConsent=vm.VehicleDataConsent=true;
            check(vm.SelectedElmPort==a && vm.ConnectionIndex==1 && !vm.ElmFaultMode,"busy-stable-binding","");
            check(vm.ElmLiveSamples==300 && vm.ElmLiveInterval==10 && vm.ElmLiveExtended && !vm.ElmLiveDrive,"busy-stable-plan","");
            check(!vm.CanReadElm && !vm.CanReadElmLive && !vm.CanReadElmFaults && !vm.CanReadVehicleData &&
                !vm.CanRunBattery && !vm.CanFindElm && !vm.CanCancelHardware,"busy-no-permissions","");
        }
        finally { busy.SetValue(vm,false); }
        vm.ConnectionIndex=0;
        vm.ConfirmHardware=true;
        vm.ConfirmStationary=true;
        check(!vm.ConfirmHardware && !vm.ConfirmStationary && !vm.CanQueryRoute && !vm.CanQueryFaults &&
            !vm.CanQuerySnapshot && vm.SelectedElmPort==null, "connection-change-resets-evidence","");
    }
}
