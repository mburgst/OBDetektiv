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
        public Func<(bool, IReadOnlyList<Driver>)> Discovery = () => throw new InvalidOperationException("Unexpected discovery");
        public int Scans;
        public (bool Supported, IReadOnlyList<Driver> Entries) DiscoverDrivers()
        {
            Scans++;
            return Discovery();
        }
        public WorkerResult Next = new(0, "[]", "");
        public Exception? Error;
        public bool Compatible = true;
        public bool Checked;
        public string[] Last = [];
        public string Capabilities = "";
        public int Calls;
        public Action? OnInspect, OnRun;
        public readonly TaskCompletionSource<GatewayRehearsalReport> Gateway = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken GatewayToken;
        public string GatewayArchitecture = "";
        public int Rehearsals;
        public Task<GatewayRehearsalReport> RehearseGatewayAsync(string path, string architecture, CancellationToken token)
        {
            Rehearsals++;
            GatewayArchitecture = architecture;
            GatewayToken = token;
            return Gateway.Task;
        }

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

    private static void GatewayResponses(Driver driver, string root, Action<bool, string, string> check)
    {
        var run = Guid.NewGuid();
        var receipt = GatewayRehearsal.Simulate(run, "ok");
        var report = GatewayRehearsal.Review(ReportJson.Serialize(receipt), run, receipt.Architecture.ToLowerInvariant(), "ok");
        check(report.Complete && !report.LiveAllowed && !report.RouteConfirmed, "gateway-report-is-synthetic", report.Detail);

        foreach (var outcome in new[] { "complete", "cancel", "shutdown" })
        {
            var client = new ScriptedWorker();
            var view = new MainViewModel(client) { WorkerRoot = root, SelectedDriver = driver };
            Dispatch(async () =>
            {
                var inFlight = view.RehearseGateway();
                check(view.GatewayLabBusy && view.HardwareBusy && view.CanCancelHardware &&
                    client.Rehearsals == 1 && client.GatewayArchitecture == driver.Architecture,
                    "gateway-respects-selected-architecture-" + outcome, view.FirstIdStatus);
                await view.RehearseGateway();
                check(client.Rehearsals == 1, "gateway-suppresses-reentry-" + outcome, view.FirstIdStatus);
                if (outcome != "complete")
                {
                    view.RequestHardwareCancellation();
                    check(client.GatewayToken.IsCancellationRequested && !view.CanCancelHardware &&
                        view.GatewayLabBusy && view.HardwareBusy, "gateway-awaits-confirmed-exit-" + outcome, view.HardwareOperationInfo);
                }
                if (outcome == "shutdown")
                    client.Gateway.SetException(new WorkerTerminationException("synthetic termination", new IOException()));
                else
                    client.Gateway.SetResult(report);
                await inFlight;
            });
            bool shown = outcome == "complete";
            check(!view.GatewayLabBusy && !view.HardwareBusy && !view.CanCancelHardware && !view.CanConfirmStationary &&
                view.HardwareLocked == (outcome == "shutdown") && view.HardwareOperationInfo == view.FirstIdStatus &&
                view.FirstIdStatus.Contains("Frames") == shown && view.FirstIdStatus.Contains(outcome switch
                {
                    "cancel" => "Abgebrochen", "shutdown" => "synthetic termination", _ => "Kein Zugriff"
                }) && client.Calls == 0, "gateway-only-displays-completed-rehearsal-" + outcome, view.FirstIdStatus);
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
        check(vm.FilteredStandardFaults.Count==0 && vm.StandardFaultSummary.Contains("Keine Aussage") &&
            vm.StandHint.Contains("schließen") && vm.SupplySummary=="","stand-no-hardware-evidence",vm.StandHint);
        foreach (var invalid in new[]{-1,vm.StandExamples.Length,vm.StandIndex})
        {
            int original=vm.StandIndex;
            vm.StandIndex=invalid;
            check(vm.StandIndex==original,"ignore-unused-stand-index",vm.StandResult);
        }
        foreach (bool fatal in new[] { false,true })
        {
            Reset(false);
            client.Error=fatal ? new WorkerTerminationException("synthetic termination",new IOException())
                : new IOException("synthetic inspection failure");
            Run(vm.TestStartupCommand);
            check(vm.HardwareLocked==fatal && !vm.HardwareBusy && client.Calls==0 && vm.StartupText.Contains("fehlgeschlagen"),
                "startup-failure-lock-"+fatal,vm.StartupText);
        }
        Reset(false);
        client.OnInspect = () => vm.DriversCommand.Execute(null);
        Run(vm.TestStartupCommand);
        client.OnInspect = null;
        check(client.Scans == 0, "busy-status-suppresses-discovery", vm.DriverStatus);
        check(!vm.HardwareLocked && !vm.HardwareBusy && client.Calls==0 && vm.StartupText.Contains("synthetic"),
            "compatible-status-without-operation",vm.StartupText);
        vm.OpenAdapter();
        check(!vm.ElmMode && vm.StartupText.Contains("synthetic"), "adapter-shortcut-keeps-startup-result", vm.StartupText);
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

        vm.ConnectionIndex = 99;
        vm.SelectedElmPort = port;
        check(vm.ElmMode && vm.SelectedElmPort is null && !vm.CanConfirmElm, "reject-undiscovered-port",vm.ElmStatus);
        vm.ElmExample = vm.ElmExamples.Single(s=>s.Id=="normal");
        Run(vm.ElmSimulateCommand);
        var selected = vm.ElmExample;
        vm.ElmExample = selected;
        vm.ElmExample = null!;
        vm.ElmExample = selected with { Id = "missing" };
        check(vm.ElmExample == selected && vm.ElmSource.StartsWith("SIMULATION") &&
            vm.ElmAccent == Avalonia.Media.Brushes.Turquoise,"preserve-valid-adapter-example",vm.ElmSource);
        vm.ElmExample = vm.ElmExamples.Single(s=>s.Id=="low");
        check(vm.ElmSource=="KEINE MESSUNG" && vm.ElmVoltage=="—" && vm.ElmStatus.Contains("erneut starten"),
            "scenario-change-discards-previous-reading",vm.ElmStatus);
        Run(vm.ElmSimulateCommand);
        check(vm.ElmAccent==Avalonia.Media.Brushes.Orange && !vm.ConfirmStationary,
            "low-demo-shows-stop-without-consent",vm.ElmStatus);

        Reset(false);
        Send(vm.ElmLiveDiscoverCommand,Reply(Array.Empty<ElmPort>()),"elm-ports","elm");
        check(vm.ElmMode && vm.ElmPorts.Count==0 && vm.ElmLiveStatus==vm.ElmStatus,
            "empty-discovery-keeps-port-unselected",vm.ElmLiveStatus);
        var normal = Adapter(ElmFaultLab.Run("multi").Result.Trace.Adapter);
        Ports();
        vm.ElmConsent=true;
        Send(vm.ElmReadCommand,Reply(normal),"_elm-worker","elm");
        check(vm.SelectedElmPort==null && !vm.CanReadElm && vm.ElmVoltage.Contains("V"),"supply-consumes-selection",vm.ElmStatus);
        check(vm.StepAdapterState.Contains("geprüft") && vm.ElmSource.Contains("COM97") && vm.ElmSource.EndsWith("UTC") && vm.ElmAccent==Avalonia.Media.Brushes.Turquoise,
            "adapter-test-shows-acquisition-time",vm.ElmSource);
        Ports();
        vm.ElmConsent=true;
        Send(vm.ElmReadCommand,Reply(normal with { Port="COM96" }),"_elm-worker","elm");
        check(vm.HardwareLocked && !vm.CanFindElm,"wrong-port-locks",vm.ElmStatus);
        Reset(true);
        Ports();
        vm.ElmConsent=true;
        Send(vm.ElmReadCommand,Reply(normal with { Closed=false }),"_elm-worker","elm");
        check(vm.HardwareLocked,"close-unconfirmed-locks",vm.ElmStatus);

        foreach (var scenario in new[] { "low", "missing", "silent", "busy", "invalid" })
        {
            Reset(true);
            Ports();
            vm.ElmConsent=true;
            var adapter = Adapter(ElmLab.Run(scenario).Result);
            Send(vm.ElmReadCommand,Reply(adapter),"_elm-worker","elm");
            check(vm.StepAdapterState.Contains(adapter.Opened ? "geprüft" : "nicht erreicht"),
                "adapter-availability-"+scenario,vm.StepAdapterState);
            check(vm.ElmSource.Contains(port.Port) && vm.ElmSource.EndsWith("UTC") == (adapter.IdentityUtc != null) &&
                vm.ElmAccent == Avalonia.Media.Brushes.Orange && !vm.CanReadElm && !vm.ElmConsent &&
                vm.ElmStatus==adapter.Advice, "adapter-stopped-"+scenario,vm.ElmStatus);
        }
        Reset(true);
        Ports();
        vm.ElmFaultMode=true;
        vm.ElmFaultConsent=true;
        var unavailable = new ElmReading(ElmReading.Live, port.Port, "port-unavailable", null, null, null, null,
            false, false, "", "", "");
        Send(vm.ElmFaultCommand,Reply(new ElmFaultTrace(unavailable, [])),"_elm-faults-worker","faults");
        check(!vm.HardwareLocked && vm.ElmFaultSnapshot?.Report == null &&
            vm.RealFaultText.Contains("Keine Aussage"), "unopened-port-no-false-closure-warning", vm.RealFaultText);

        foreach (var faultId in new[] { "multi","empty","no-route","drop","identity","close" })
        {
            Reset(true);
            if (faultId is "multi" or "empty" or "drop")
            {
                vm.VehicleLabel = null!;
                check(vm.VehicleLabel == "", "missing-vehicle-label-" + faultId, vm.VehicleLabel);
                vm.VehicleLabel = "Synthetic history " + faultId;
                vm.VehicleYear = "2010";
                Run(vm.HistoryAddVehicleCommand);
                check(vm.HistoryVehicle != null && vm.HistoryEntries.Count == 0, "fresh-history-" + faultId, vm.HistoryResult);
            }
            Ports();
            vm.ElmFaultMode=true;
            vm.VehicleHistoryAutoSave=true;
            vm.FaultHistoryRoot=()=>Path.Combine(root,"synthetic-fault-history-"+faultId);
            vm.Page=4;
            vm.ElmFaultConsent=true;
            var t = ElmFaultLab.Run(faultId).Result.Trace;
            var wire = t with { Adapter=Adapter(t.Adapter),Exchanges=t.Exchanges.Select(Stamp).ToArray() };
            Send(vm.ElmFaultCommand,Reply(wire),"_elm-faults-worker","faults");
            check(vm.ElmNeedsReset == (vm.ElmFaultSnapshot?.Report == null && !vm.HasSupply && !vm.HardwareLocked),
                "fault-reset-requires-stop-without-supply-" + faultId, vm.ElmStatus);
            check(!vm.ElmFaultConsent && !vm.CanReadElmFaults && (vm.HardwareLocked == (faultId=="close")) &&
                (faultId switch {
                    "multi" => vm.ElmFaultSnapshot?.Report?.Codes.Count==4,
                    "empty" => vm.ElmFaultSnapshot?.Report?.Codes.Count==0,
                    _ => vm.ElmFaultSnapshot?.Report is null && vm.RealFaultText.Contains("Keine Aussage") }),
                "diagnostic-result-"+faultId,vm.ElmStatus);
            check(vm.ElmSource.Contains(port.Port) && vm.ElmSource.Contains("experimentell") &&
                (vm.ElmFaultSnapshot?.Report != null ? vm.Page==3 : vm.ElmAccent==Avalonia.Media.Brushes.Orange),
                "fault-source-and-next-step-"+faultId,vm.ElmSource);
            if(faultId is "multi" or "empty")
            {
                check(vm.StandardFaultSummary.Contains("ELM327") && vm.Report.FaultHeadline.Contains("Gelesen") &&
                    vm.Report.FaultCards.Count==(faultId=="multi"?4:0),"time-and-source-"+faultId,vm.StandardFaultSummary);
                check(vm.FaultHistoryHeadline.Contains("zweite Lesung") &&
                    vm.FaultHistoryHeadline.Contains("kein Code")== (faultId=="empty"),
                    "single-reading-"+faultId,vm.FaultHistoryHeadline);
                vm.FaultQuery="P0133";
                check(vm.FilteredStandardFaults.Count==(faultId=="multi"?1:0),"filter-confirmed-"+faultId,vm.StandardFaultSummary);
                vm.FaultQuery=null!;
                check(vm.FaultQuery=="","clear-fault-filter",vm.FaultQuery);
            }
            else check(!vm.CanFindElm && vm.StandHint.Length>0,"stopped-fault-read-"+faultId,vm.StandHint);
            if (faultId is "multi" or "empty" or "drop")
            {
                Run(vm.HistorySaveFaultCommand);
                check(faultId == "drop"
                    ? vm.HistoryEntries.Count == 0 && vm.HistoryResult.Contains("Keine aktuelle gültige")
                    : vm.HistoryEntries is [{ Kind: "faults", Source: "unverified-elm-mode03-7E8" } entry] &&
                        entry.CapturedAt == vm.ElmFaultSnapshot!.CapturedUtc && entry.VehicleId == vm.HistoryVehicle!.Id,
                    "archive-current-mode03-only-" + faultId, vm.HistoryResult);
            }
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
            check(vm.VehicleDataValues.Count>0 && vm.VehicleDataExtra.Contains("Bordprüfungen") &&
                vm.VehicleDataExtra.Contains("Test"), "worker-data-details",vm.VehicleDataExtra);
            check(vm.HasVehicleData && vm.VehicleData?.FreezeFrameDtc=="P0128" && !vm.VehicleDataConsent,
                "data-valid-"+save,vm.VehicleDataStatus);
            Ports();
            vm.BatteryConsent=true;
            var b=ElmBatteryLab.Run("good").Result.Trace;
            var series = b with { Adapter=Adapter(b.Adapter), Samples=b.Samples.Select(s => s with { Exchange=Time(s.Exchange) }).ToArray() };
            Send(vm.BatteryCommand,Reply(series),"_elm-battery-worker","data");
            check(vm.BatteryCurve.Count>0 && vm.BatterySummary.Contains("min") && vm.BatterySummary.Contains("max"),
                "battery-curve-with-limits",vm.BatterySummary);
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
            vm.MetricIndex = vm.Metrics.ToList().FindIndex(p=>p.Key=="rpm");
            check(vm.TelemetrySource.StartsWith("FAHRZEUG") && vm.LatestValues.Count>0 && vm.MetricSummary.Contains("Max"),
                "worker-recording-metric-summary",vm.TelemetrySource+" "+vm.MetricSummary);
            check(client.Last.Contains(ElmLive.DriveConsent)==save && client.Last.Contains("--extended-values") &&
                !vm.ElmLiveConsent && vm.TelemetryStatus.Contains("10 Messungen"),"live-options-"+save,vm.ElmLiveStatus);
            vm.TimelineVisit=vm.ActiveVisit.Id.ToString("N");
            check(vm.TimelineRows.Count==3,"timeline-data-battery-and-recording",vm.TimelineVisit);
            var allRows = vm.TimelineRows;
            check(vm.HasTimeline && ReferenceEquals(allRows, vm.TimelineRows),
                "timeline-reuses-current-rows", vm.TimelineVisit);
            vm.TimelineModule="Adapter";
            check(vm.TimelineRows.Count==1,"timeline-filter-battery-only",vm.TimelineVisit);
            vm.TimelineSource = "no-such-source";
            check(!vm.HasTimeline && vm.TimelineRows.Count == 0,
                "timeline-empty-after-filter-change", vm.TimelineVisit);
            vm.TimelineSource = "";
            vm.TimelineModule="";
            check(vm.HasTimeline && vm.TimelineRows.Count == 3 && !ReferenceEquals(allRows, vm.TimelineRows),
                "timeline-rebuilt-after-filter-reset", vm.TimelineVisit);
            vm.TimelineVisit="";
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
            // Detached session only. Reuse the in-memory worker results without persisting an edited observation.
            var detached = new MainViewModel();
            var visit = detached.ActiveVisit;
            visit.Origin = VisitOrigin.Experimental;
            visit.Recording = vm.ActiveVisit.Recording;
            visit.RecordFaults(vm.ElmFaultSnapshot! with { CapturedUtc = null });
            check(detached.ThermostatInputInfo.StartsWith("Fehlerspeicher einbezogen") &&
                !detached.StepFaultsState.Contains(" um "), "no-invented-read-time-" + save, detached.ThermostatInputInfo);
            visit.Origin = VisitOrigin.Import;
            check(detached.ThermostatInputInfo.Contains("nicht einbezogen") &&
                !detached.ThermostatInputInfo.Contains("keine Codes"), "separate-imported-recording-" + save,
                detached.ThermostatInputInfo);
            ReadMemory("drop");
            check(vm.ThermostatInputInfo==before && vm.ActiveVisit.LastAttempt.Contains("früheren Lesung"),
                "keep-prior-complete-memory-"+save,vm.ThermostatInputInfo+vm.ActiveVisit.LastAttempt);
        }
        Reset(true);
        Ports();
        vm.VehicleHistoryAutoSave=true;
        vm.FaultHistoryRoot=()=>throw new IOException("synthetic storage problem");
        vm.ElmFaultMode=true;
        vm.ElmFaultConsent=true;
        var unsaved=ElmFaultLab.Run("multi").Result.Trace;
        Send(vm.ElmFaultCommand,Reply(unsaved with {
            Adapter=Adapter(unsaved.Adapter), Exchanges=unsaved.Exchanges.Select(Stamp).ToArray()
        }),"_elm-faults-worker","faults");
        check(vm.FaultHistoryStatus.Contains("Nicht im Verlauf") && vm.Report.FaultCards.Count==4,
            "history-write-failure-keeps-current-reading",vm.FaultHistoryStatus);
        Run(vm.FaultHistorySimulateCommand);
        check(vm.FaultHistoryHeadline.StartsWith("SIMULATION"),"fault-timeline-is-simulated",vm.FaultHistoryHeadline);
        vm.EvaluateFaultHistory();
        check(!vm.HasFaultHistory && vm.FaultHistoryStatus.Contains("nicht auswertbar") && vm.FaultHistoryHeadline=="",
            "history-read-error-clears-old-timeline",vm.FaultHistoryStatus);
        vm.FaultHistoryProfileChanged();
        check(vm.FaultHistoryStatus.Contains("nicht lesbar"),"failed-count-is-not-empty",vm.FaultHistoryStatus);
        // Port selection and the worker marker can disappear independently. Even a fresh
        // confirmation must not dispatch the operation once the executable is gone.
        foreach (var kind in new[] { "battery", "data", "live" })
        {
            Reset(true);
            Ports();
            vm.BatteryConsent = vm.VehicleDataConsent = vm.ElmLiveConsent = true;
            var missing = marker + ".absent";
            File.Move(marker, missing);
            try
            {
                Run(kind switch { "battery" => vm.BatteryCommand, "data" => vm.VehicleDataCommand, _ => vm.ElmLiveCommand });
                var status = kind switch { "battery" => vm.BatteryStatus, "data" => vm.VehicleDataStatus, _ => vm.ElmLiveStatus };
                check(client.Calls == 1 && !vm.HardwareLocked && status.Contains("fehlt") && vm.SelectedElmPort == null,
                    "worker-disappeared-after-selection-" + kind, status);
            }
            finally { File.Move(missing, marker); }
        }

        // A stopped adapter read and an empty positive vehicle report have different meanings.
        foreach (var scenario in new[] { "low-voltage", "close", "minimal", "timeout", "mode06-fail" })
        {
            Reset(true);
            Ports();
            vm.VehicleDataConsent = true;
            var trial = ElmDataLab.Run(scenario).Result;
            var t = trial.Trace;
            int n = 0;
            ElmExchange Time(ElmExchange e) => Stamp(e, n++);
            var trace = t with { Adapter = Adapter(t.Adapter), Setup = t.Setup.Select(Time).ToArray(),
                Requests = t.Requests.Select(Time).ToArray() };
            Send(vm.VehicleDataCommand, Reply(trace), "_elm-data-worker", "data");
            check(vm.HardwareLocked == (scenario == "close") && vm.HasVehicleData == (trial.Data != null) &&
                vm.VehicleDataStatus.Contains("Keine Daten übernommen") == (trial.Data == null) &&
                vm.VehicleDataStatus.Contains(trial.Message), "vehicle-data-outcome-" + scenario, vm.VehicleDataStatus);
            if (scenario == "minimal")
                check(vm.VehicleDataExtra.Contains("Nicht gelesen") && !vm.VehicleDataExtra.Contains("Bordprüfungen:"),
                    "missing-tests-are-not-passes", vm.VehicleDataExtra);
            if (scenario == "mode06-fail")
                check(vm.VehicleDataExtra.Contains("Test") && vm.VehicleData!.Tests.Any(t => t.Passed == false),
                    "show-failed-monitor", vm.VehicleDataExtra);
        }
        foreach (var scenario in new[] { "flat", "close", "storage" })
        {
            Reset(true);
            Ports();
            vm.BatteryConsent = true;
            vm.VehicleHistoryAutoSave = true;
            var b = ElmBatteryLab.Run(scenario == "flat" ? "flat" : "good").Result.Trace;
            var t = b with { Adapter = Adapter(b.Adapter) with { Closed = scenario != "close" },
                Samples = b.Samples.Select((s, i) => s with { Exchange = Stamp(s.Exchange, i) }).ToArray() };
            using var locked = scenario == "storage" ? File.Open(vm.BatteryHistoryPath(), FileMode.Open,
                FileAccess.Read, FileShare.None) : null;
            Send(vm.BatteryCommand, Reply(t), "_elm-battery-worker", "data");
            check(vm.HardwareLocked == (scenario == "close") && (scenario == "storage"
                    ? vm.BatteryHistoryStatus.Contains("nicht") && vm.BatteryCurve.Count > 0
                    : vm.BatteryHistoryStatus.Contains("nicht im Verlauf") && vm.BatteryCurve.Count == 0),
                "battery-stopped-or-unsaved-" + scenario, vm.BatteryStatus + vm.BatteryHistoryStatus);
        }
        foreach (var scenario in new[] { "close", "no-voltage-pid", "nothing-supported", "timeout" })
        {
            Reset(true);
            Ports();
            vm.ElmLiveSamples = 10;
            vm.ElmLiveInterval = 1;
            vm.ElmLiveExtended = false;
            vm.ElmLiveConsent = true;
            var t = ElmLiveLab.Run(scenario).Result.Trace;
            int n = 0;
            ElmExchange Time(ElmExchange e) => Stamp(e, n++);
            // Matching 10-row plan. A normal run needs all rows, a stopped trace ends at the first error.
            var rows = t.Samples.Length == 5 ? t.Samples.Concat(t.Samples) : t.Samples;
            var trace = t with { Plan = new(10, 1), Adapter = Adapter(t.Adapter),
                Setup = t.Setup.Select(Time).ToArray(), Bitmaps = t.Bitmaps.Select(Time).ToArray(),
                Samples = rows.Select(row => row.Select(Time).ToArray()).ToArray() };
            Send(vm.ElmLiveCommand, Reply(trace), "_elm-live-worker", "live");
            check(vm.HardwareLocked == (scenario == "close") && (scenario switch
            {
                "no-voltage-pid" => vm.ElmLiveSupport.Contains("Nicht unterstützt") && vm.TelemetryStatus.Contains("10 Messungen"),
                "timeout" => vm.ElmLiveStatus.Contains("1 vollständigen"),
                "nothing-supported" => vm.ElmLiveSupport.Contains("Nicht unterstützt") && vm.ElmLiveStatus.Contains("Keine Messwerte"),
                _ => vm.ElmLiveStatus.Contains("Anschlussfreigabe")
            }), "live-worker-" + scenario, vm.ElmLiveStatus + vm.ElmLiveSupport);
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
            if (kind == "faults")
                check(!vm.HasSupply && !vm.ElmNeedsReset, "unconfirmed-release-cannot-offer-reset", vm.ElmStatus);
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
        check(vm.StandHint.Contains("Stopp"),"locked-adapter-hint",vm.StandHint);
        var attempts=client.Calls;
        foreach(var blocked in new[]{vm.RouteCommand,vm.SnapshotCommand,vm.ReadDtcCommand,vm.ProbeCommand,vm.DriverCheckCommand})
            Run(blocked);
        check(client.Calls==attempts && vm.HardwareLocked,"locked-client-refuses-further-requests",vm.HardwareOperationInfo);
        Reset(true);
        var busyWindow=new MainWindow {DataContext=vm};
        busyWindow.Show();
        try
        {
            var previousVisit = vm.ActiveVisit;
            Run(vm.NewVisitCommand);
            var current=vm.ActiveVisit;
            client.OnRun=()=>
            {
                client.OnRun=null;
                vm.SelectedVisit = previousVisit;
                check(previousVisit != current && vm.ActiveVisit == current, "busy-visit-selection-ignored", vm.VisitHeading);
                vm.OpenAdapter();
                check(vm.HardwareBusy && vm.CanCancelHardware, "shortcut-cannot-restart-active-worker", "");
                check(vm.HardwareBusy && vm.StandHint.Contains("läuft"),"pending-explains-lock",vm.StandHint);
                var original = vm.ElmExample;
                vm.ElmExample = vm.ElmExamples.Last();
                vm.SelectedElmPort = port;
                vm.ElmFaultsSimulateCommand.Execute(null);
                check(vm.ElmExample==original && vm.SelectedElmPort is null && vm.ElmFaultSnapshot==null,
                    "busy-blocks-adapter-demo",vm.ElmStatus);
                var route = vm.RouteTraceText;
                vm.LoadRouteTraceCommand.Execute(null);
                check(vm.RouteTraceText == route, "busy-blocks-offline-route-import", vm.RouteTraceText);
                vm.ElmArchiveStatus="pending";
                vm.ReviewElmCommand.Execute(null);
                check(vm.ElmArchiveStatus=="pending","busy-does-not-replace-archive-review",vm.ElmArchiveStatus);
                var options=(vm.ElmLiveSamples,vm.ElmLiveInterval,vm.ElmLiveDrive);
                vm.ApplyDtcCheck("thermostat-stand");
                vm.SelectedDriver=null;
                foreach(var command in new[] {vm.ElmLiveDiscoverCommand,vm.ElmLiveSimulateCommand,vm.TestStartupCommand,
                    vm.ThermostatPresetCommand,vm.ThermostatDrivePresetCommand,vm.ThermostatSimulateOkCommand,
                    vm.ClearProfileCommand,vm.LiveStartCommand,vm.LiveLoadCommand,vm.SaveRouteTraceCommand,
                    vm.ReviewLastJournalCommand,vm.ReviewProbeEvidenceCommand,vm.VehicleDataSimulateCommand,
                    vm.BatterySimulateCommand,vm.StandDemoCommand,vm.ClearSupplyCommand,
                    vm.VehicleHistoryEvaluateCommand,vm.VehicleHistorySimulateCommand,
                    vm.FaultHistoryEvaluateCommand,vm.FaultHistorySimulateCommand})
                    command.Execute(null);
                check(options==(vm.ElmLiveSamples,vm.ElmLiveInterval,vm.ElmLiveDrive) &&
                    vm.CurrentRecording is null && vm.VehicleData is null && vm.BatteryCurve.Count==0 &&
                    !vm.HasStandResult && !vm.HasVehicleHistory && !vm.HasFaultHistory,
                    "pending-operation-rejects-presets-and-demos",vm.HardwareOperationInfo);
                vm.ConnectionIndex=0;
                vm.WorkerRoot="not-an-available-worker";
                vm.HistoryVehicle=null;
                vm.ElmFaultMode=true;
                foreach(var blocked in new[]{vm.SaveVisitCommand,vm.NewVisitCommand,vm.HistoryRefreshCommand,
                    vm.DriverCheckCommand,vm.ProbeCommand,vm.RouteCommand,vm.SnapshotCommand,vm.ReadDtcCommand})
                    blocked.Execute(null);
                busyWindow.Close();
                check(busyWindow.IsVisible && vm.HardwareBusy && !vm.CanCancelHardware &&
                    vm.ActiveVisit==current && vm.WorkerRoot==folder.FullName && vm.ElmMode && !vm.ElmFaultMode,
                    "busy-close-cancels-and-keeps-window",vm.HardwareOperationInfo);
            };
            Send(vm.ElmDiscoverCommand,Reply(new[]{port}),"elm-ports","elm");
            check(vm.ElmPorts.Count==0 && client.Calls==1 && !vm.HardwareBusy,"cancel-discards-late-port",vm.HardwareOperationInfo);
        }
        finally { if(busyWindow.IsVisible) VisitRestartSmoke.CloseAndWait(busyWindow); }

        // A missing file must stop before contacting even the test client.
        Reset(true);
        vm.WorkerRoot=Path.Combine(root,"missing-worker");
        Run(vm.ElmDiscoverCommand);
        check(client.Calls==0 && vm.ElmStatus.Contains("fehlt"),"missing-executable",vm.ElmStatus);
        // Keep the entire J2534 flow on the same in-memory client. No library exists at this path.
        var driver = new Driver("synthetic-id","Synthetic","Fixture","x64","04.04",Path.Combine(root,"nonexistent.dll"),true,"x64");
        Reset(false);
        client.Discovery = () => (true, [driver]);
        Run(vm.DriversCommand);
        check(vm.DriverList is [var item] && item == driver && vm.DriverStatus.Contains("1 registrierte") &&
            vm.SelectedDriver == null && !vm.CanConfirmProbe, "registration-is-not-consent", vm.DriverStatus);
        vm.SelectedDriver = driver;
        client.Discovery = () => throw new IOException("synthetic scan failed");
        Run(vm.DriversCommand);
        check(vm.DriverList.Count == 0 && vm.SelectedDriver == null && !vm.ConfirmHardware &&
            vm.DriverStatus == "synthetic scan failed", "failed-rescan-clears-selection", vm.DriverStatus);
        client.Discovery = () => (false, []);
        Run(vm.DriversCommand);
        check(client.Scans == 3 && vm.DriverStatus.Contains("nur unter Windows") && client.Calls == 0,
            "unsupported-discovery-no-probe", vm.DriverStatus);
        GatewayResponses(driver, folder.FullName, check);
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
            check(vm.StandHint.Contains("statisch prüfen"),"hint-before-static-inspection",vm.StandHint);
            check(vm.ProbePreparationStatus.Contains("statisch prüfen"),"before-inspection-hint",vm.ProbePreparationStatus);
            vm.OpenAdapter();
            check(vm.SelectedDriver == driver && !vm.ElmMode && vm.StartupArchitecture == driver.Architecture, "adapter-shortcut-keeps-selection", "");
            Send(vm.DriverCheckCommand,Reply(inspection),"driver-check","bound");
            check(vm.CanConfirmProbe && !vm.CanStartProbe && !vm.CanConfirmStationary,"preparation-needs-explicit-consent",vm.PreflightText);
            check(vm.StandHint.Contains("Adapterprobe"), "prepared-probe-prompt",vm.StandHint);
            check(vm.ProbePreparationStatus.Contains("vorgemerkt"),"bound-inspection-hint",vm.ProbePreparationStatus);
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
        vm.SelectedDriver = driver;
        void RequireStale(Driver expected, string path, string name)
        {
            try { vm.RequireCurrentSelection(expected, path); }
            catch (InvalidOperationException ex) { check(ex.Message.Contains("nicht übernommen"), name, ex.Message); return; }
            throw new Exception(name);
        }
        RequireStale(driver with { LibraryPath = "changed.dll" }, marker, "same-id-changed-registration");
        RequireStale(driver, marker + ".other", "changed-worker-path");
        vm.SelectedDriver = null;
        RequireStale(driver, marker, "driver-deselected");
        vm.SelectedDriver = driver;
        foreach (var invalid in new[] { Reply(inspection with { Source="offline" }),Reply(inspection with { DriverId="other" }),
            Reply(inspection with { Candidate=false }),Reply(inspection with { Sha256=null }), Reply(inspection with { ProbeExports=null }),
            Reply(inspection with { RegisteredLibraryPath="relative" }),new(1,"","failed"),new(0,"null","") })
        {
            Send(vm.DriverCheckCommand,invalid,"driver-check","bound");
            vm.ConfirmHardware=true;
            check(!vm.CanConfirmProbe && !vm.CanStartProbe && !vm.CanConfirmStationary,"invalid-inspection-blocks-probe",vm.PreflightText);
        }
        Prepare();
        Send(vm.ProbeCommand, Reply(probe with { SupplyVoltage = 10.4 }), "_probe-worker", "bound");
        check(vm.CurrentSupply?.FirstStop == 1 && vm.StandHint.Contains("Stopp bei Probe 1") &&
            vm.StandHint.Contains("zurücksetzen") && !vm.CanConfirmStationary && !vm.CanQueryRoute,
            "stopped-probe-explains-lock-and-reset", vm.StandHint);
        check(vm.ProbePreparationStatus.Contains("Stopp"), "supply-stop-blocks-preparation", vm.ProbePreparationStatus);
        Run(vm.ClearSupplyCommand);
        check(!vm.HasSupply && !vm.StandHint.Contains("Stopp bei Probe") && !vm.CanQueryRoute,
            "clear-supply-removes-warning-without-consent", vm.StandHint);
        foreach (var invalid in new[] { Reply(probe with { Source="simulation" }),Reply(probe with { DriverId="other" }),
            Reply(probe with { DriverSha256=null }),Reply(probe with { DriverSha256=new string('A',64) }),
            Reply(probe with { SupplyVoltage=null, VoltageUtc=null, VoltageStatus="timeout" }),Reply(probe with { SupplyVoltage=10.4 }),
            Reply(probe with { ApiVersion="unknown" }),new(1,"","failed"),new(0,"null","") })
        {
            Prepare();
            Send(vm.ProbeCommand,invalid,"_probe-worker","bound");
            check(!vm.CanConfirmStationary && !vm.CanQueryRoute && !vm.ConfirmHardware,"invalid-probe-blocks-route",vm.ProbeStatus);
        }
        // The zero-length marker is only a precondition for our in-memory worker.
        // Removing it between steps must also invalidate any previous authorisation.
        foreach (var stage in new[] { "probe","route","snapshot","faults" })
        {
            switch (stage)
            {
                case "probe": Prepare(); break;
                case "route": Probe(); break;
                case "snapshot": Route(); break;
                default: Snapshot(); break;
            }
            int count = client.Calls;
            var hidden = marker + ".unavailable";
            File.Move(marker,hidden);
            try
            {
                Run(stage switch { "probe" => vm.ProbeCommand, "route" => vm.RouteCommand,
                    "snapshot" => vm.SnapshotCommand, _ => vm.ReadDtcCommand });
            }
            finally { File.Move(hidden,marker); }
            check(client.Calls==count && !vm.CanStartProbe && !vm.CanConfirmStationary &&
                !vm.ConfirmStationary && !vm.ConfirmHardware, "worker-missing-before-"+stage, vm.EcuStatus);
        }
        Route();
        vm.RouteTracePath = Path.Combine(root,"trace-roundtrip.json");
        var priorTrace = vm.RouteTraceText;
        Run(vm.SaveRouteTraceCommand);
        check(File.Exists(vm.RouteTracePath) && vm.RouteTraceStatus.Contains("gespeichert"),
            "reviewed-trace-saved",vm.RouteTraceStatus);
        Run(vm.SaveRouteTraceCommand);
        check(vm.RouteTraceStatus.StartsWith("Speichern fehlgeschlagen"),"trace-refuses-overwrite",vm.RouteTraceStatus);
        Reset(false);
        vm.RouteTracePath = Path.Combine(root,"trace-roundtrip.json");
        Run(vm.LoadRouteTraceCommand);
        check(vm.RouteTraceStatus.StartsWith("Offline-Import") && vm.RouteTraceText==priorTrace &&
            !vm.CanConfirmStationary && !vm.CanQuerySnapshot, "imported-trace-never-grants-consent",vm.RouteTraceStatus);
        foreach (bool timedOut in new[] { true,false })
        {
            Probe();
            var terminal = timedOut ? RouteEventKind.Deadline : RouteEventKind.FinalReply;
            var stopped = RouteCheck.Interpret(timedOut ? null : Convert.FromHexString("7F0111"),route.Source) with {
                Timeline = new("autodiag.route-timeline.v1",[new(1,RouteEventKind.WriteAccepted),new(2,terminal)],0,3)
            };
            Send(vm.RouteCommand,Reply(stopped),"_route-worker","bound");
            check(vm.StandHint.Contains("Stopp bei PID 00") && !vm.CanConfirmStationary &&
                vm.EcuStatus.Contains(stopped.Outcome) && vm.EcuStatus.Contains(stopped.ResponseHex ?? "Rohdaten: keine"),
                "negative-or-missing-route-"+stopped.Outcome,vm.EcuStatus);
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
        // The reply belongs to a different source. A completed example remains in its own visit.
        Route();
        Run(vm.LiveStartCommand);
        Run(vm.LiveStopCommand);
        var example = vm.ActiveVisit;
        Send(vm.SnapshotCommand, Reply(snapshot), "_obd-worker", "bound");
        check(example != vm.ActiveVisit && example.Origin == VisitOrigin.Example &&
            example.Recording?.Source == "simulation" && vm.ActiveVisit.Origin == VisitOrigin.Experimental &&
            vm.CurrentRecording?.Source == snapshot.Source && !vm.HardwareBusy,
            "incoming-snapshot-preserves-separate-example-visit", vm.EcuStatus);
        foreach (var valid in new[] { response,empty })
        {
            Snapshot();
            Send(vm.ReadDtcCommand,Reply(valid),"_fault-worker","bound");
            check(!vm.CanConfirmStationary && !vm.ConfirmStationary &&
                vm.RealFaultText.Contains(valid==empty ? "Positive Antwort ohne" : "P0128"),"confirmed-list-or-positive-empty",vm.RealFaultText);
            check(vm.StandHint.Contains("abgeschlossen") && vm.StandardFaultSummary.Contains("J2534") &&
                vm.FilteredStandardFaults.Count==(valid==empty ? 0 : 1),"bound-stand-summary",vm.StandHint);
            Run(vm.FaultCaseCurrentCommand);
            vm.FaultCaseJson=vm.FaultCaseJson;
            check(vm.FaultCaseReady && vm.ExportFaultCase()!=null && vm.FaultCaseJson.Contains("manual-unverified"),
                "current-report-remains-unverified",vm.FaultCaseStatus);
        }
        Prepare();
        vm.RecordNextProbe=true;
        Send(vm.ProbeCommand,Reply(probe) with { RunId="synthetic" },"_probe-worker","bound");
        check(vm.HasProbeJournal && vm.HardwareOperationInfo.Contains("synthetic") && !vm.RecordNextProbe,"journal-per-operation",vm.HardwareOperationInfo);
        Run(vm.ReviewLastJournalCommand);
        check(vm.LastJournalText.Length>0 && !vm.HardwareBusy, "review-unavailable-synthetic-journal",vm.LastJournalText);
        vm.SelectedDriver=null;
        check(!vm.CanConfirmProbe && !vm.CanConfirmStationary,"deselection-revokes-bound-data","");
        // Use the fake worker's response and the real desktop file handlers.
        Probe();
        check(vm.SupplySummary.Length>0 && vm.CanQueryRoute,"supply-after-probe",vm.SupplySummary);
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
                SaveTo(TestPicker.NonLocalItem);
                check(Status().Contains("Lokale Datei") && !File.Exists(target),"unmapped-"+handler,Status());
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
            var savedProfile=vm.HistoryVehicle;
            vm.HistoryVehicle=savedProfile;
            check(vm.HasLogSnapshot,"unchanged-profile-preserves-copy",vm.LogStatus);
            vm.HistoryVehicle=null;
            check(!vm.HasLogSnapshot && vm.LogStatus.Contains("Profil gewechselt"),"profile-change-clears-copy",vm.LogStatus);
            vm.HistoryVehicle=savedProfile;
            Run(vm.CopySeriesCommand);
            check(vm.HasLogSnapshot && !vm.CanCopySeries && vm.LogSnapshotSummary.Contains("Letzte Probe"),
                "copied-series-summary",vm.LogStatus+vm.LogSnapshotSummary);
            vm.LogName = "offline-probe";
            vm.LogSupply = "conflicting-file";
            Run(vm.LogPreviewCommand);
            check(!vm.HasLogDraft && vm.LogStatus.Contains("Nur eine Spannungsquelle"),
                "reject-double-supply", vm.LogStatus);
            vm.LogSupply = "";
            vm.LogIgnition = "2026-03-01T10:00:00+01:00";
            Run(vm.LogPreviewCommand);
            check(!vm.HasLogDraft && vm.LogStatus.Contains("UTC"), "ignition-requires-utc", vm.LogStatus);
            vm.LogIgnition = utc.AddMinutes(-1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
            Run(vm.LogPreviewCommand);
            check(vm.HasLogDraft && vm.LogOverview.Contains("12") && !vm.LogOverview.Contains(" – "),
                "single-sample-log-preview", vm.LogStatus + vm.LogOverview);
            vm.LogConfirmed = true;
            var logPath = Path.Combine(root, "supply-log.json");
            StandSessions.SaveNew(vm.ConfirmedLog(), logPath);
            check(StandSessions.Load(logPath).IgnitionUtc == vm.LogIgnition, "log-utc-roundtrip", "");
            Run(vm.ClearSupplyCommand);
            check(!vm.LogConfirmed && !vm.HasLogDraft && vm.LogStatus.Contains("erneut prüfen"),
                "changed-series-revokes-approval", vm.LogStatus);
            check(vm.LogSnapshotSummary.Contains("Kopie bleibt unverändert"),"clear-keeps-frozen-series",vm.LogSnapshotSummary);
            var frozen = vm.LogSnapshotSummary;
            Run(vm.ClearSupplyCommand);
            check(!vm.HasLogDraft && vm.LogSnapshotSummary == frozen, "second-clear-preserves-frozen-series", vm.LogStatus);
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
