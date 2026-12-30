using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    internal static void LateEvents(MainWindow closed, string root, Action<bool,string,string> check)
    {
        if (!AppPaths.IsOverridden || closed.IsVisible) throw new InvalidOperationException("Closed test window required");
        // BringIntoView raises a routed event only on an attached target.
        // Its old viewer, however, may no longer be part of the same tree.
        var section = new TextBlock { Text = "Section" };
        var host = new Window { Content = section };
        try
        {
            host.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            int scrollRequests = 0;
            section.AddHandler(Control.RequestBringIntoViewEvent, (_, _) => scrollRequests++);
            var detachedViewer = new ScrollViewer { Content = new TextBlock() };
            MainWindow.ScrollToSection(null, section);
            MainWindow.ScrollToSection(new ScrollViewer { Content = "pending" }, section);
            MainWindow.ScrollToSection(detachedViewer, section);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            check(scrollRequests == 3 && detachedViewer.Offset == default,
                "missing-or-detached-viewer-requests-fallback", scrollRequests.ToString());
        }
        finally { host.Close(); }
        // Shortcuts can arrive before lazy pages have a visual tree.
        var unopened = new MainWindow();
        try
        {
            var pending = (MainViewModel)unopened.DataContext!;
            void Invoke(string action, object? sender)
            {
                var handler=typeof(MainWindow).GetMethod(action+"_Click",BindingFlags.NonPublic|BindingFlags.Instance)!
                    .CreateDelegate<EventHandler<RoutedEventArgs>>(unopened);
                handler(sender,new RoutedEventArgs(Button.ClickEvent));
            }
            int initialPage = pending.Page;
            Invoke("Jump",null);
            Invoke("Jump",new Button {Tag="JumpLive"});
            check(pending.Page==initialPage && !unopened.IsVisible,"jump-before-attachment","");
            Invoke("AttachEvents",unopened);
            check(pending.EventStatus.Contains("Kein Diagnosepaket"),"attach-before-package",pending.EventStatus);
            Invoke("OpenElmFaults",unopened);
            check(pending.Page==4 && pending.ElmFaultMode && !pending.ElmConsent && !pending.HardwareBusy,
                "fault-shortcut-before-page-attachment","");
            Invoke("OpenAdapter",unopened);
            check(pending.Page==4 && !pending.ElmFaultMode && !pending.HardwareBusy,
                "adapter-shortcut-before-page-attachment","");
        }
        finally { unopened.Close(); }

        // A routed callback queued before teardown must not reopen a picker or change the old view model.
        var model = (MainViewModel)closed.DataContext!;
        var mode = model.ElmFaultMode;
        var requests = SmokeApp.Picker.Requests;
        closed.DataContext = null;
        string[] actions = [
            "OpenAdapter", "OpenElmFaults", "SavePreferences", "SaveSupply", "SaveProbeResponse",
            "OpenWorkerJournal", "OpenReferenceScan", "OpenCandidateScan", "SaveReferenceComparison",
            "OpenInventory", "SaveInventory", "OpenDigital", "SaveDigital", "OpenMeasurement", "OpenCsvWizard",
            "OpenExternalCsv", "OpenWorkspace", "SaveWorkspace", "SaveMeasurement", "OpenFaultCase", "SaveFaultCase",
            "OpenWorkflow", "ResetWorkflow", "RemoveWorkflow", "ArchiveDossier", "OpenDossier", "SaveDossier",
            "SaveDossierHtml", "CompareDossier", "OpenEventPackage", "AnalyzeEvents", "AttachEvents",
            "CompareEvents", "MarkEvents", "SaveEventReview", "SaveElmFaults", "SaveElm", "OpenElm", "SaveElmSheet",
            "FirstIdDemo", "FirstIdSupply", "FirstIdReset", "TpDemo", "CanDemo", "GatewayTrace", "TpOpen", "FirstIdOpen",
            "SaveVehicleFile", "OpenGraModules", "DemoGraModules", "SimulateGraDirect", "ClearGraModules", "ExportLocalData",
            "SaveReferenceDrive", "CompareReferenceDrive", "CompareThermostat", "SaveVehicleData", "CompareVehicleData",
            "SaveHistoryReport", "SaveVisitReport", "CopyVisitSummary", "CopyWorkshopText", "Jump", "OpenService"
        ];
        foreach (var name in actions)
        {
            var method = name.EndsWith("ReferenceDrive",StringComparison.Ordinal) ? name : name + "_Click";
            var handler = typeof(MainWindow).GetMethod(method,BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new MissingMethodException(name);
            var click = handler.CreateDelegate<EventHandler<RoutedEventArgs>>(closed);
            Dispatch(() => click(closed, new RoutedEventArgs(Button.ClickEvent)));
            check(SmokeApp.Picker.Requests == requests && closed.DataContext is null && !closed.IsVisible &&
                !model.HardwareBusy && model.ElmFaultMode == mode, "detached-" + name, "");
        }

        // Queued commands can also outlive a page while the window and its model stay alive.
        (Control Page, string[] Actions)[] pages = [
            (new GraMonitorView(), ["PickSeries","PickCycle","SaveCycle","SaveSheet"]),
            (new StandSessionView(), ["PickLogFile","SaveLog","SaveLogSheet","GuidePair"]),
            (new StandSeriesView(), ["PickStarts","Save","Signals","Answer","Undo"]),
            (new SupplyReplayView(), ["PickArchive","SaveArchiveSheet"])
        ];
        var detached = new MainViewModel();
        foreach (var (page,handlers) in pages)
        {
            foreach (var name in handlers)
            {
                var method = page.GetType().GetMethod(name,BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? throw new MissingMethodException(name);
                var click = method.CreateDelegate<EventHandler<RoutedEventArgs>>(page);
                page.DataContext = null;
                Dispatch(() => click(new Button { Tag = name == "Answer" ? "yes" : null }, new RoutedEventArgs(Button.ClickEvent)));
                page.DataContext = detached;
                Dispatch(() => click(page, new RoutedEventArgs(Button.ClickEvent)));
                Dispatch(() => click(new Button(), new RoutedEventArgs(Button.ClickEvent)));
                check(SmokeApp.Picker.Requests == requests && !detached.HasLogSnapshot && !detached.StandHistory.HasResult &&
                    detached.MonitorComparison is null && detached.ArchivedSupply is null, "detached-page-"+name, "");
            }
        }
        var starts = new StandSeriesView();
        foreach (var name in new[] { "Example", "Clear", "Record" })
        {
            var click = typeof(StandSeriesView).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!
                .CreateDelegate<EventHandler<RoutedEventArgs>>(starts);
            Dispatch(() => click(starts, new RoutedEventArgs(Button.ClickEvent)));
            check(starts.DataContext == null && SmokeApp.Picker.Requests == requests, "unbound-starts-" + name, "");
        }
        var unavailable = TestSheetDialog.Save(pages[0].Page, "unused", () => throw new InvalidOperationException());
        check(unavailable.IsCompletedSuccessfully && unavailable.Result.Contains("Kein Dateidialog"),
            "detached-page-does-not-render", "");

        // Deliver actual demo/replay timer callbacks on the UI thread, without manipulating the capture clock.
        var vm = new MainViewModel { TelemetryPath = Path.Combine(root, "ticks.json"), ColdDemo = true };
        var tick = typeof(MainViewModel).GetMethod("TickTelemetry",BindingFlags.NonPublic | BindingFlags.Instance)!
            .CreateDelegate<Action>(vm);
        tick();
        check(!vm.HasLiveTiles && vm.MetricSummary=="Keine Messwerte", "tick-empty",vm.FrameCount);
        var initial = Telemetry.MakeDemo(1);
        // A stored timestamp equal to the initial clock value is not a running schedule.
        var historical = initial with { Frames = [initial.Frames[0] with { CapturedAt = DateTimeOffset.MinValue }] };
        Telemetry.Validate(historical);
        vm.ActiveVisit.Recording = historical;
        check(!vm.SamplingInfo.Contains("Demo-Zielintervall"), "no-schedule-for-historical-frame", vm.SamplingInfo);
        vm.ActiveVisit.Recording = initial;
        tick();
        check(vm.CurrentRecording == initial, "queued-tick-without-schedule-is-inert", vm.FrameCount);
        int period = vm.DemoIntervals.Min();
        vm.DemoInterval = period;
        vm.LiveStartCommand.Execute(null);
        try
        {
            var first = vm.VisibleFrames.Single().CapturedAt;
            vm.AdvanceTelemetry(period - 1, TimeSpan.Zero);
            check(vm.VisibleFrames.Count == 1, "early-tick-cannot-duplicate-initial-frame", vm.FrameCount);
            Thread.Sleep(period * 2 + 20);
            tick();
            check(vm.VisibleFrames.Count == 2 && vm.VisibleFrames[1].CapturedAt > first &&
                vm.SamplingInfo.Contains("Demo-Zielintervall") && vm.TelemetrySource.StartsWith("SIMULATION"),
                "tick-late-single-sample",vm.SamplingInfo);
        }
        finally { vm.LiveStopCommand.Execute(null); }
        foreach (var replacement in new[] { Telemetry.MakeDemo(Telemetry.MaxFrames), ElmLiveLab.Run("warm-idle").Result.Recording! })
        {
            vm.LiveStartCommand.Execute(null);
            try
            {
                vm.ActiveVisit.Recording = replacement;
                tick();
                check(vm.CurrentRecording == replacement && vm.TelemetryStatus.Contains("Limit erreicht"),
                    "timer-never-appends-to-full-or-foreign-source", vm.TelemetryStatus);
            }
            finally { vm.LiveStopCommand.Execute(null); }
        }
        vm.LiveStartCommand.Execute(null);
        try
        {
            var start = vm.VisibleFrames.Single().CapturedAt;
            vm.AdvanceTelemetry(86_400_000, TimeSpan.Zero);
            check(vm.VisibleFrames.Count == 2 && vm.VisibleFrames[^1].CapturedAt == start.AddDays(1),
                "one-day-delay-creates-only-one-sample", vm.FrameCount);
            var prior = vm.CurrentRecording;
            vm.AdvanceTelemetry(86_400_001, TimeSpan.Zero);
            check(vm.CurrentRecording == prior && vm.TelemetryStatus.Contains("langer Unterbrechung"),
                "beyond-one-day-stops-without-sampling", vm.TelemetryStatus);
        }
        finally { vm.LiveStopCommand.Execute(null); }
        var demo = Telemetry.MakeDemo(3);
        var t = demo.Frames[0].CapturedAt;
        Telemetry.SaveNew(demo with { Frames = demo.Frames.Select((f,i)=>f with
            { CapturedAt=t.AddMilliseconds(i) }).ToArray() }, vm.TelemetryPath);
        vm.LiveLoadCommand.Execute(null);
        vm.LiveReplayCommand.Execute(null);
        try
        {
            check(vm.VisibleFrames.Count==1 && vm.VisibleFrames[0].CapturedAt==t, "replay-start",vm.FrameCount);
            Thread.Sleep(20);
            tick();
            check(vm.VisibleFrames.Count==3 && vm.TelemetryStatus.Contains("abgeschlossen") &&
                vm.VisibleFrames[^1].CapturedAt==t.AddMilliseconds(2),"replay-exact-timestamps",vm.TelemetryStatus);
        }
        finally { vm.LiveStopCommand.Execute(null); }
        vm.TelemetryPath = Path.Combine(root, "delayed.json");
        Telemetry.SaveNew(demo with { Frames = demo.Frames.Select((f, i) => f with
            { CapturedAt = t.AddMinutes(i) }).ToArray() }, vm.TelemetryPath);
        vm.LiveLoadCommand.Execute(null);
        vm.LiveReplayCommand.Execute(null);
        try
        {
            tick();
            check(vm.VisibleFrames.Count == 1 && vm.TelemetryStatus.Contains("Originalzeit") &&
                !vm.SamplingInfo.Contains("Demo-Zielintervall"), "replay-waits-for-timestamp", vm.TelemetryStatus);
        }
        finally { vm.LiveStopCommand.Execute(null); }

        var findRoot = typeof(MainViewModel).GetMethod("FindWorkerRoot", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<string, string>>();
        var repo = Directory.CreateDirectory(Path.Combine(root, "test-repo")).FullName;
        var app = Directory.CreateDirectory(Path.Combine(repo, "app")).FullName;
        var local = Path.Combine(app, "artifacts");
        check(findRoot(app) == local, "worker-default-path", findRoot(app));
        File.WriteAllText(Path.Combine(repo, "OBDetektiv.slnx"), "");
        check(findRoot(app) == Path.Combine(repo, "artifacts"), "worker-in-project", findRoot(app));
        // Empty marker only. No process is started.
        var marker = Directory.CreateDirectory(Path.Combine(local, "probe-arm64"));
        File.WriteAllText(Path.Combine(marker.FullName, "OBDetektiv.Cli.exe"), "");
        check(findRoot(app) == local, "bundled-worker-precedence", findRoot(app));
        Dispatch(async () => await vm.FlushVisitsForCloseAsync());
    }
}
