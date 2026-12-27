using System.Reflection;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.J2534;

internal static partial class OfflineWorkflows
{
    // This fake has no executable, registry, driver, adapter or process implementation.
    // The marker file in the disposable UI root only exercises the desktop existence check.
    private sealed class ScriptedWorker : IDesktopWorker
    {
        public WorkerResult Next = new(0, "[]", "");
        public Exception? Error;
        public bool Compatible = true;
        public bool Checked;
        public string[] Last = [];
        public string Capabilities = "";
        public int Calls;
        public Action? OnInspect, OnRun;
        public Task<WorkerStartup> InspectAsync(string path, string architecture, CancellationToken token,
            bool requireElm, bool requireEcuBinding)
        {
            OnInspect?.Invoke();
            token.ThrowIfCancellationRequested();
            if (Error != null) throw Error;
            return Task.FromResult(new WorkerStartup(architecture,"fixture",Compatible ? "compatible" : "missing",1,"synthetic"));
        }
        public Task CheckAsync(string path, string architecture, CancellationToken token, bool requireElm, bool requireEcuBinding,
            bool requireElmFaults, bool requireElmLive, bool requireElmData, bool requireElmLiveExtended)
        {
            token.ThrowIfCancellationRequested();
            if (!Compatible) throw new WorkerStatusException(new(architecture,"fixture","invalid",0,"synthetic"));
            Checked = true;
            Capabilities = requireEcuBinding ? "bound" : !requireElm ? "unknown" :
                requireElmFaults ? "faults" : requireElmData ? "data" : requireElmLive ?
                    (requireElmLiveExtended ? "extended" : "live") : "elm";
            return Task.CompletedTask;
        }
        public Task<WorkerResult> RunAsync(string path, IEnumerable<string> args, TimeSpan timeout, CancellationToken token,
            WorkerJournalRequest? journal)
        {
            Calls++;
            Last = args.ToArray();
            if (!Checked || !token.CanBeCanceled || timeout <= TimeSpan.Zero) throw new InvalidOperationException("Missing preflight");
            Checked = false;
            OnRun?.Invoke();
            if (Error != null) throw Error;
            return Task.FromResult(Next);
        }
    }

    internal static void WorkerResponses(string root, Action<bool,string,string> check)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (!AppPaths.IsOverridden || AppPaths.Root != root) throw new InvalidOperationException("Private UI fixture required");
        var folder = Directory.CreateDirectory(Path.Combine(root,"synthetic-worker"));
        var marker = Path.Combine(Directory.CreateDirectory(Path.Combine(folder.FullName,"probe-x64")).FullName,"OBDetektiv.Cli.exe");
        using (File.Open(marker,FileMode.CreateNew,FileAccess.Write)) { }
        static WorkerResult Reply(object data) => new(0,ReportJson.Serialize(data),"");
        var port = new ElmPort("COM97", new string('A',64));
        var utc = DateTimeOffset.UnixEpoch.AddDays(20000);
        ElmReading Adapter(ElmReading source) => source with { Source=ElmReading.Live, Port=port.Port,
            IdentityUtc=source.Identity is null ? null : utc, VoltageUtc=source.Voltage is null ? null : utc.AddSeconds(1) };
        ElmExchange Stamp(ElmExchange source,int i) => source with { ReceivedUtc=source.Outcome=="received" ? utc.AddSeconds(i+2) : null };
        var client = new ScriptedWorker();
        var vm = new MainViewModel(client) { WorkerRoot=folder.FullName };
        void Finish()
        {
            Dispatch(async () => await vm.FlushVisitsForCloseAsync());
            check(!vm.HardwareBusy && !vm.CanCancelHardware && !vm.HasPendingVisitChanges,"worker-idle-after-fixture",vm.HardwareOperationInfo);
        }
        void Reset(bool elm)
        {
            Finish();
            client = new ScriptedWorker();
            vm = new MainViewModel(client) { WorkerRoot=folder.FullName, ConnectionIndex=elm ? 1 : 0 };
        }
        void Run(ICommand command) => Dispatch(() => command.Execute(null));
        void Send(ICommand command, WorkerResult reply, string request, string capabilities)
        {
            int calls = client.Calls;
            client.Next = reply;
            Run(command);
            check(client.Calls == calls+1 && client.Last.FirstOrDefault()==request && client.Capabilities==capabilities && !vm.HardwareBusy,
                "dispatch-"+request+"-"+capabilities,vm.HardwareOperationInfo);
        }
        void Ports()
        {
            Send(vm.ElmLiveDiscoverCommand,Reply(new[] { port }),"elm-ports","elm");
            vm.SelectedElmPort = port;
            check(vm.SelectedElmPort == port && !vm.ElmConsent && !vm.ElmFaultConsent && !vm.ElmLiveConsent &&
                !vm.VehicleDataConsent && !vm.BatteryConsent,"fresh-fixture-needs-approval",vm.ElmStatus);
        }

        // All of these paths must stop before requesting any operation.
        vm.ConnectionIndex = 0;
        foreach (var command in new[] { vm.ElmDiscoverCommand,vm.ElmReadCommand,vm.ElmFaultCommand,vm.ElmLiveCommand,
            vm.VehicleDataCommand,vm.BatteryCommand,vm.ProbeCommand,vm.RouteCommand,vm.ReadDtcCommand,vm.SnapshotCommand,vm.DriverCheckCommand })
            Run(command);
        check(client.Calls==0 && !vm.HardwareBusy,"no-selection-no-request","");
        client.OnInspect = vm.RequestHardwareCancellation;
        Run(vm.TestStartupCommand);
        check(vm.StartupText.Contains("abgebrochen") && !vm.HardwareBusy && client.Calls==0,"status-cancel-no-request",vm.StartupText);
        client.OnInspect = null;
        client.Compatible = false;
        Run(vm.TestStartupCommand);
        check(vm.StartupText.Contains("synthetic") && !vm.CanConfirmProbe,"incompatible-status",vm.StartupText);
        vm.ConnectionIndex=1;
        Run(vm.ElmDiscoverCommand);
        check(client.Calls==0 && vm.HardwareOperationInfo.Contains("synthetic"),"preflight-failure-no-request",vm.HardwareOperationInfo);
        client.Compatible=true;
        foreach (var failure in new Exception[] { new IOException("synthetic"),new TimeoutException("timed out"),
            new OperationCanceledException(),new IOException("PassThruOpen: J2534-Status 0x00000009") })
        {
            client.Error=failure;
            Run(vm.ElmDiscoverCommand);
            check(!vm.HardwareBusy && !vm.HardwareLocked && vm.ElmPorts.Count==0 && !vm.CanReadElm,"worker-error-"+failure.GetType().Name,vm.ElmStatus);
        }
        client.Error=null;
        foreach (var invalid in new WorkerResult[] { new(0,"null",""), Reply(new ElmPort?[] { null }),Reply(new[]{port,port}),
            Reply(new[] { port with { Binding="x" } }),new(1,"","fixture failure"),Reply(Array.Empty<ElmPort>()) })
        {
            Send(vm.ElmDiscoverCommand,invalid,"elm-ports","elm");
            check(vm.ElmPorts.Count==0 && !vm.CanConfirmElm && vm.SelectedElmPort==null,"invalid-discovery",vm.ElmStatus);
        }

        var normal = Adapter(ElmFaultLab.Run("multi").Result.Trace.Adapter);
        Ports();
        vm.ElmConsent=true;
        Send(vm.ElmReadCommand,Reply(normal),"_elm-worker","elm");
        check(vm.SelectedElmPort==null && !vm.CanReadElm && vm.ElmVoltage.Contains("V"),"supply-consumes-selection",vm.ElmStatus);
        Ports();
        vm.ElmConsent=true;
        Send(vm.ElmReadCommand,Reply(normal with { Port="COM96" }),"_elm-worker","elm");
        check(vm.HardwareLocked && !vm.CanFindElm,"wrong-port-locks",vm.ElmStatus);
        Reset(true);
        Ports();
        vm.ElmConsent=true;
        Send(vm.ElmReadCommand,Reply(normal with { Closed=false }),"_elm-worker","elm");
        check(vm.HardwareLocked,"close-unconfirmed-locks",vm.ElmStatus);

        foreach (var faultId in new[] { "multi","empty","no-route","drop","identity","close" })
        {
            Reset(true);
            Ports();
            vm.ElmFaultMode=true;
            vm.ElmFaultConsent=true;
            var t = ElmFaultLab.Run(faultId).Result.Trace;
            var wire = t with { Adapter=Adapter(t.Adapter),Exchanges=t.Exchanges.Select(Stamp).ToArray() };
            Send(vm.ElmFaultCommand,Reply(wire),"_elm-faults-worker","faults");
            check(!vm.ElmFaultConsent && !vm.CanReadElmFaults && (vm.HardwareLocked == (faultId=="close")) &&
                (faultId switch {
                    "multi" => vm.ElmFaultSnapshot?.Report?.Codes.Count==4,
                    "empty" => vm.ElmFaultSnapshot?.Report?.Codes.Count==0,
                    _ => vm.ElmFaultSnapshot?.Report is null && vm.RealFaultText.Contains("Keine Aussage") }),
                "diagnostic-result-"+faultId,vm.ElmStatus);
        }
        foreach (bool save in new[] { false,true })
        {
            Reset(true);
            vm.VehicleHistoryAutoSave=save;
            Ports();
            vm.VehicleDataConsent=true;
            var data = ElmDataLab.Run("mil-on").Result.Trace;
            int n=0;
            ElmExchange Time(ElmExchange e) => Stamp(e,n++);
            var dataTrace = data with { Adapter=Adapter(data.Adapter), Setup=data.Setup.Select(Time).ToArray(),Requests=data.Requests.Select(Time).ToArray() };
            Send(vm.VehicleDataCommand,Reply(dataTrace),"_elm-data-worker","data");
            check(vm.StepFaultsState.Contains("Fahrzeugdaten") && !vm.StepFaultsState.Contains("Beispiel") &&
                vm.VisitContents.Contains("✓ Fahrzeugdaten"),"timestamped-data-overview",vm.StepFaultsState);
            check(vm.HasVehicleData && vm.VehicleData?.FreezeFrameDtc=="P0128" && !vm.VehicleDataConsent,
                "data-valid-"+save,vm.VehicleDataStatus);
            Ports();
            vm.BatteryConsent=true;
            var b=ElmBatteryLab.Run("good").Result.Trace;
            var series = b with { Adapter=Adapter(b.Adapter), Samples=b.Samples.Select(s => s with { Exchange=Time(s.Exchange) }).ToArray() };
            Send(vm.BatteryCommand,Reply(series),"_elm-battery-worker","data");
            check(!vm.BatteryConsent && vm.BatteryFindings.Count>0 && vm.BatteryHistoryStatus.Contains(save ? "abgelegt" : "aus"),
                "battery-history-"+save,vm.BatteryHistoryStatus);
            Ports();
            vm.ElmLiveSamples=10;
            vm.ElmLiveInterval=2;
            vm.ElmLiveExtended=true;
            vm.ElmLiveDrive=save;
            vm.ElmLiveConsent=true;
            var l=ElmLiveLab.Run("extended-ok").Result.Trace;
            var live=l with { Adapter=Adapter(l.Adapter),Setup=l.Setup.Select(Time).ToArray(),Bitmaps=l.Bitmaps.Select(Time).ToArray(),
                Samples=l.Samples.Select(row=>row.Select(Time).ToArray()).ToArray() };
            Send(vm.ElmLiveCommand,Reply(live),"_elm-live-worker","extended");
            check(vm.StepLiveState.Contains("Messung, 10 Werte") && vm.VisitContents.Contains("✓ Live-Messung") &&
                !vm.StepLiveState.Contains("Beispiel"),"recording-overview",vm.StepLiveState);
            check(client.Last.Contains(ElmLive.DriveConsent)==save && client.Last.Contains("--extended-values") &&
                !vm.ElmLiveConsent && vm.TelemetryStatus.Contains("10 Messungen"),"live-options-"+save,vm.ElmLiveStatus);
            // Combine only observations from the same synthetic session. A later failed read
            // must keep its own warning and never replace the earlier complete reading.
            void ReadMemory(string scenario)
            {
                Ports();
                vm.ElmFaultMode=true;
                vm.ElmFaultConsent=true;
                var faults=ElmFaultLab.Run(scenario).Result.Trace;
                Send(vm.ElmFaultCommand,Reply(faults with {
                    Adapter=Adapter(faults.Adapter),Exchanges=faults.Exchanges.Select(Stamp).ToArray()
                }),"_elm-faults-worker","faults");
            }
            ReadMemory(save ? "multi" : "empty");
            var before=vm.ThermostatInputInfo;
            check(before.Contains("Fehlerspeicher vom") && before.Contains("einbezogen:") &&
                (save ? before.Contains(vm.ElmFaultSnapshot!.Report!.Codes.First()) : before.Contains("keine Codes")),
                "same-session-thermostat-"+save,before);
            check(vm.WorkshopText() is { Length: >0 } && vm.VisitContents.Contains("Fehlerspeicher"),
                "same-session-workshop-"+save,vm.VisitContents);
            ReadMemory("drop");
            check(vm.ThermostatInputInfo==before && vm.ActiveVisit.LastAttempt.Contains("früheren Lesung"),
                "keep-prior-complete-memory-"+save,vm.ThermostatInputInfo+vm.ActiveVisit.LastAttempt);
        }
        foreach (var kind in new[] { "battery","data","live","faults" })
        {
            Reset(true);
            Ports();
            vm.ElmFaultMode=true;
            vm.ElmLiveExtended=false;
            vm.BatteryConsent=vm.VehicleDataConsent=vm.ElmLiveConsent=vm.ElmFaultConsent=true;
            var action=kind switch { "battery"=>vm.BatteryCommand,"data"=>vm.VehicleDataCommand,"live"=>vm.ElmLiveCommand,_=>vm.ElmFaultCommand };
            Send(action,new(1,"","synthetic failure"),"_elm-"+kind+"-worker",kind is "battery" or "data" ? "data" : kind);
            check(vm.HardwareLocked && !vm.CanFindElm && !vm.CanRunBattery && !vm.CanReadElmLive &&
                !vm.CanReadVehicleData && !vm.CanReadElmFaults,"failed-response-freezes-"+kind,vm.HardwareOperationInfo);
        }
        Reset(true);
        client.OnRun=vm.RequestHardwareCancellation;
        Send(vm.ElmDiscoverCommand,Reply(new[]{port}),"elm-ports","elm");
        check(vm.ElmPorts.Count==0 && !vm.HardwareBusy && vm.HardwareOperationInfo.Contains("Abbruch"),"late-response-after-cancel",vm.HardwareOperationInfo);
        client.OnRun=null;
        client.Error=new WorkerTerminationException("synthetic termination",new IOException());
        Run(vm.ElmDiscoverCommand);
        check(vm.HardwareLocked && !vm.HardwareBusy,"unconfirmed-termination-locks",vm.HardwareOperationInfo);

        // A missing file must stop before contacting even the test client.
        Reset(true);
        vm.WorkerRoot=Path.Combine(root,"missing-worker");
        Run(vm.ElmDiscoverCommand);
        check(client.Calls==0 && vm.ElmStatus.Contains("fehlt"),"missing-executable",vm.ElmStatus);
        // Keep the entire J2534 flow on the same in-memory client. No library exists at this path.
        var driver = new Driver("synthetic-id","Synthetic","Fixture","x64","04.04",Path.Combine(root,"nonexistent.dll"),true,"x64");
        string hash = new string('B',64);
        var inspection = new DriverInspectionResult("offline-driver-inspection",driver.Id,"04.04","x64","x64",true,hash,true,true,"fixture")
        {
            RegisteredLibraryPath = driver.LibraryPath,
            ProbeExports = new("read",[new("PassThruOpen",true,"named"),new("PassThruClose",true,"named"),
                new("PassThruReadVersion",true,"named"),new("PassThruIoctl",false,"named")])
        };
        var probe = new ProbeResult("hardware-probe",driver.Id,"fixture","fixture","04.04","ok",12.6,"ok")
            { DriverSha256=hash, VoltageUtc=utc };
        var route = RouteCheck.Interpret(Convert.FromHexString("410008000001"),"obd-route-experimental") with
        {
            Timeline = new("autodiag.route-timeline.v1",[new(1,RouteEventKind.WriteAccepted),new(2,RouteEventKind.FinalReply)],0,3)
        };
        var frame = Telemetry.MakeDemo(1).Frames[0];
        var snapshot = new TelemetryRecording("autodiag.telemetry.v1","obd-mode01-experimental","Synthetic",
            [frame with { Values=frame.Values.Select(v => v with { Quality="ok" }).ToArray() }]);
        var response = ObdFaults.ParseHex("43010128") with { Source="obd-mode03-experimental",Responder="7E8" };
        var empty = ObdFaults.ParseHex("4300") with { Source=response.Source,Responder=response.Responder };

        void Prepare()
        {
            Reset(false);
            vm.SelectedDriver=driver;
            Send(vm.DriverCheckCommand,Reply(inspection),"driver-check","bound");
            check(vm.CanConfirmProbe && !vm.CanStartProbe && !vm.CanConfirmStationary,"preparation-needs-explicit-consent",vm.PreflightText);
            vm.ConfirmHardware=true;
        }
        void Probe()
        {
            Prepare();
            Send(vm.ProbeCommand,Reply(probe),"_probe-worker","bound");
            check(vm.StandHint.Contains("PID 00") && vm.StationaryLabel.Contains("PID 00") &&
                vm.HardwareChecklist.Contains("Probe in dieser Sitzung akzeptiert"),"current-probe-checklist",vm.HardwareChecklist);
            check(!vm.ConfirmHardware && vm.CanConfirmStationary && !vm.CanQueryRoute && client.Last.Contains(hash) &&
                client.Last.Contains(driver.LibraryPath),"probe-bound-approval-consumed",vm.ProbeStatus);
            vm.ConfirmStationary=true;
            check(vm.CanQueryRoute && !vm.CanQueryFaults && !vm.CanQuerySnapshot,"only-route-after-probe",vm.EcuStatus);
        }
        void Route()
        {
            Probe();
            Send(vm.RouteCommand,Reply(route),"_route-worker","bound");
            check(!vm.ConfirmStationary && !vm.CanQuerySnapshot,"route-consumes-consent",vm.EcuStatus);
            check(vm.StationaryLabel.Contains("Mode 01") && vm.StandHint.Contains("Mode 01") &&
                vm.HardwareChecklist.Contains("positive Antwort in dieser Sitzung"),"route-checklist",vm.HardwareChecklist);
            vm.ConfirmStationary=true;
            check(!vm.CanQueryFaults && !vm.CanQueryRoute && vm.CanQuerySnapshot,"only-snapshot-after-route",vm.EcuStatus);
        }
        void Snapshot()
        {
            Route();
            Send(vm.SnapshotCommand,Reply(snapshot),"_obd-worker","bound");
            check(!vm.ConfirmStationary && !vm.CanQueryFaults,"snapshot-consumes-consent",vm.EcuStatus);
            check(vm.StationaryLabel.Contains("Mode 03") && vm.StandHint.Contains("Mode 03") &&
                vm.HardwareChecklist.Contains("akzeptierter Snapshot in dieser Sitzung"),"snapshot-checklist",vm.HardwareChecklist);
            vm.ConfirmStationary=true;
            check(vm.CanQueryFaults && !vm.CanQueryRoute && !vm.CanQuerySnapshot,"only-faults-after-snapshot",vm.EcuStatus);
        }
        Reset(false);
        vm.SelectedDriver=driver;
        foreach (var invalid in new[] { Reply(inspection with { Source="offline" }),Reply(inspection with { DriverId="other" }),
            Reply(inspection with { Candidate=false }),Reply(inspection with { Sha256=null }), Reply(inspection with { ProbeExports=null }),
            Reply(inspection with { RegisteredLibraryPath="relative" }),new(1,"","failed"),new(0,"null","") })
        {
            Send(vm.DriverCheckCommand,invalid,"driver-check","bound");
            vm.ConfirmHardware=true;
            check(!vm.CanConfirmProbe && !vm.CanStartProbe && !vm.CanConfirmStationary,"invalid-inspection-blocks-probe",vm.PreflightText);
        }
        foreach (var invalid in new[] { Reply(probe with { Source="simulation" }),Reply(probe with { DriverId="other" }),
            Reply(probe with { DriverSha256=null }),Reply(probe with { DriverSha256=new string('A',64) }),
            Reply(probe with { SupplyVoltage=null, VoltageUtc=null, VoltageStatus="timeout" }),Reply(probe with { SupplyVoltage=10.4 }),
            Reply(probe with { ApiVersion="unknown" }),new(1,"","failed"),new(0,"null","") })
        {
            Prepare();
            Send(vm.ProbeCommand,invalid,"_probe-worker","bound");
            check(!vm.CanConfirmStationary && !vm.CanQueryRoute && !vm.ConfirmHardware,"invalid-probe-blocks-route",vm.ProbeStatus);
        }
        foreach (var invalid in new[] { Reply(route with { Source="offline-unverified" }),Reply(route with { Timeline=null }),
            Reply(route with { ResponseHex="4100" }),new(0,"null",""),new(1,"","failed") })
        {
            Probe();
            Send(vm.RouteCommand,invalid,"_route-worker","bound");
            check(!vm.CanConfirmStationary && !vm.CanQuerySnapshot,"invalid-route-blocks-snapshot",vm.EcuStatus);
        }
        foreach (var invalid in new[] { Reply(Telemetry.MakeDemo(1)),Reply(snapshot with { Frames=[..snapshot.Frames,..snapshot.Frames] }),
            Reply(snapshot with { Frames=[frame with { Values=frame.Values.Select(v => v with { Value=null, Quality="unsupported" }).ToArray() }] }),
            Reply(snapshot with { Frames=[frame with { Values=snapshot.Frames[0].Values.Select((v,i)=>i==0 ? v with { Value=null, Quality="no-response" } : v).ToArray() }] }),
            new(0,"null",""),new(1,"","failed") })
        {
            Route();
            Send(vm.SnapshotCommand,invalid,"_obd-worker","bound");
            check(!vm.CanConfirmStationary && !vm.CanQueryFaults,"invalid-snapshot-blocks-codes",vm.EcuStatus);
        }
        foreach (var invalid in new[] { Reply(response with { Source="simulation" }),Reply(response with { Status="timeout" }),
            Reply(response with { Responder="other" }),Reply(response with { Codes=null! }),Reply(response with { Codes=[] }),
            Reply(response with { Raw="4300" }),new(1,"","failed"),new(0,"null","") })
        {
            Snapshot();
            Send(vm.ReadDtcCommand,invalid,"_fault-worker","bound");
            check(!vm.CanConfirmStationary && vm.RealFaultText.Contains("keine Aussage"),"inconsistent-fault-is-not-negative",vm.RealFaultText);
        }
        foreach (var valid in new[] { response,empty })
        {
            Snapshot();
            Send(vm.ReadDtcCommand,Reply(valid),"_fault-worker","bound");
            check(!vm.CanConfirmStationary && !vm.ConfirmStationary &&
                vm.RealFaultText.Contains(valid==empty ? "Positive Antwort ohne" : "P0128"),"confirmed-list-or-positive-empty",vm.RealFaultText);
        }
        Prepare();
        vm.RecordNextProbe=true;
        Send(vm.ProbeCommand,Reply(probe) with { RunId="synthetic" },"_probe-worker","bound");
        check(vm.HasProbeJournal && vm.HardwareOperationInfo.Contains("synthetic") && !vm.RecordNextProbe,"journal-per-operation",vm.HardwareOperationInfo);
        vm.SelectedDriver=null;
        check(!vm.CanConfirmProbe && !vm.CanConfirmStationary,"deselection-revokes-bound-data","");
        // Use the fake worker's response and the real desktop file handlers.
        Probe();
        var exportWindow = new MainWindow { DataContext=vm };
        try
        {
            if (exportWindow.StorageProvider is not PickerProxy) throw new InvalidOperationException("Headless picker required");
            foreach (string handler in new[] { "SaveSupply", "SaveProbeResponse" })
            {
                var method = typeof(MainWindow).GetMethod(handler+"_Click",BindingFlags.NonPublic | BindingFlags.Instance)!;
                var click = method.CreateDelegate<EventHandler<RoutedEventArgs>>(exportWindow);
                void SaveTo(params string[] selection)
                {
                    SmokeApp.Picker.Select(selection);
                    Dispatch(() => click(exportWindow,new RoutedEventArgs(Button.ClickEvent)));
                    SmokeApp.Picker.Select();
                }
                var target = Path.Combine(folder.FullName, handler+".json");
                string Status() => handler=="SaveSupply" ? vm.SupplyFileStatus : vm.ProbeResponseFileStatus;
                SaveTo();
                check(!File.Exists(target) && Status().Length==0, "cancel-"+handler,Status());
                SaveTo(target);
                string json = File.ReadAllText(target);
                check(Status().Contains("gespeichert") && (handler=="SaveSupply"
                    ? SupplyReplay.Load(target).Summary.Length>0
                    : json.Contains(driver.Id) && json.Contains(hash)), "roundtrip-"+handler,Status());
                File.WriteAllText(target,"protected");
                SaveTo(target);
                check(Status().Contains("fehlgeschlagen") && File.ReadAllText(target)=="protected",
                    "no-overwrite-"+handler,Status());
            }
            Run(vm.CopySeriesCommand);
            check(!vm.HasLogSnapshot && vm.LogStatus.Contains("Fahrzeugprofil"),"series-without-profile",vm.LogStatus);
            vm.VehicleLabel="Synthetic supply";
            vm.VehicleYear="2010";
            Run(vm.HistoryAddVehicleCommand);
            check(vm.HistoryVehicle!=null,"series-requires-profile",vm.HistoryResult);
            check(vm.CanCopySeries && vm.LogSnapshotSummary=="","supply-can-be-frozen",vm.LogSnapshotSummary);
            Run(vm.CopySeriesCommand);
            check(vm.HasLogSnapshot && !vm.CanCopySeries && vm.LogSnapshotSummary.Contains("Letzte Probe"),
                "copied-series-summary",vm.LogStatus+vm.LogSnapshotSummary);
            Run(vm.ClearSupplyCommand);
            check(vm.LogSnapshotSummary.Contains("Kopie bleibt unverändert"),"clear-keeps-frozen-series",vm.LogSnapshotSummary);
            Run(vm.RemoveSeriesCommand);
            check(!vm.HasLogSnapshot && vm.LogSnapshotSummary=="","remove-frozen-series",vm.LogSnapshotSummary);
            int requests=SmokeApp.Picker.Requests;
            foreach (string handler in new[] { "SaveSupply", "SaveProbeResponse" })
            {
                var click=typeof(MainWindow).GetMethod(handler+"_Click",BindingFlags.NonPublic | BindingFlags.Instance)!
                    .CreateDelegate<EventHandler<RoutedEventArgs>>(exportWindow);
                Dispatch(() => click(exportWindow,new RoutedEventArgs(Button.ClickEvent)));
            }
            check(SmokeApp.Picker.Requests==requests && !vm.HasSupply && !vm.CanConfirmStationary &&
                vm.LastProbeResponse==null,"no-export-after-clear",vm.SupplyFileStatus);
        }
        finally { exportWindow.DataContext=null; exportWindow.Close(); }
        Finish();
    }
}
