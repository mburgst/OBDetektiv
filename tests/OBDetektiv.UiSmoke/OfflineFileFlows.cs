using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Media.Imaging;
using OBDetektiv.J2534;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

internal static partial class OfflineWorkflows
{
    // Await async-void Avalonia event handlers without running the native event loop.
    private sealed class OperationContext : SynchronizationContext
    {
        public int Pending { get; private set; }
        public override void OperationStarted() => Pending++;
        public override void OperationCompleted() => Pending--;
        public override void Post(SendOrPostCallback d, object? state) =>
            Dispatcher.UIThread.Post(() => d(state));
    }

    private static void Dispatch(Action action)
    {
        var old = SynchronizationContext.Current;
        var context = new OperationContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            action();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (context.Pending > 0)
            {
                if (timer.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException("Headless file operation");
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(1);
            }
            Dispatcher.UIThread.RunJobs();
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }

    internal static void FileDialogs(MainWindow window, string root, Action<bool, string, string> check)
    {
        if (window.StorageProvider is not PickerProxy || !AppPaths.IsOverridden)
            throw new InvalidOperationException("Headless picker required");
        string dir = Directory.CreateDirectory(Path.Combine(root, "dialog")).FullName;
        var vm = (MainViewModel)window.DataContext!;
        vm.Page = 2;
        Dispatcher.UIThread.RunJobs();
        var record = window.GetVisualDescendants().OfType<StandSeriesView>().Single()
            .GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Start dokumentieren");
        Dispatch(() => record.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        check(vm.Page == 5 && vm.LogEditing && window.FindControl<DeferredPage>("ReportsPage")!.Section("StandLog")
            is StandSessionView { IsEffectivelyVisible: true }, "stand-series-record-opens-visible-editor", vm.LogStatus);
        Run(vm.LogResetCommand);

        void Click(string handler, params string[] selections)
        {
            SmokeApp.Picker.Select(selections);
            var eventName = handler.EndsWith("ReferenceDrive") ? handler : handler + "_Click";
            var method = typeof(MainWindow).GetMethod(eventName, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(handler);
            var action = method.CreateDelegate<EventHandler<RoutedEventArgs>>(window);
            Dispatch(() => action(window, new RoutedEventArgs(Button.ClickEvent)));
            SmokeApp.Picker.Select(); // every selection must be consumed
        }
        string Export(string handler, string extension = "json")
        {
            var path = Path.Combine(dir, handler + "." + extension);
            Click(handler);
            check(!File.Exists(path), "dialog-save-cancel-" + handler, "");
            Click(handler, path);
            var bytes = File.ReadAllBytes(path);
            check(bytes.Length > 0, "dialog-" + handler, "");
            File.WriteAllText(path, "protected");
            Click(handler, path);
            check(File.ReadAllText(path) == "protected", "dialog-no-overwrite-" + handler, "");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        foreach (var handler in new[] { "OpenReferenceScan","OpenCandidateScan","OpenInventory","OpenDigital",
                     "OpenMeasurement","OpenExternalCsv","OpenWorkspace","OpenFaultCase","OpenWorkflow",
                     "ArchiveDossier","OpenDossier","CompareDossier","OpenEventPackage","OpenWorkerJournal","CompareEvents" })
            Click(handler);
        Click("OpenExternalCsv", Example("event-synthetic.csv"));
        check(!Directory.EnumerateFiles(dir).Any(), "cancel-open-no-output", "");
        // A provider can return an item with no filesystem path. The provider below has
        // no transport. Only the application's local-path validation can handle this URI.
        void NonLocal(string handler, Func<string> status, string? first=null)
        {
            int beforeRequests=SmokeApp.Picker.Requests;
            if(first==null) Click(handler, TestPicker.NonLocalItem);
            else Click(handler, first, TestPicker.NonLocalItem);
            check(SmokeApp.Picker.Requests==beforeRequests+(first==null?1:2) && status().Contains("lokale",StringComparison.OrdinalIgnoreCase),
                "reject-virtual-item-"+handler+(first==null?"":"-mapping"),status());
        }
        NonLocal("OpenReferenceScan",()=>vm.ReferenceScanStatus);
        NonLocal("OpenWorkerJournal",()=>vm.JournalText);
        NonLocal("OpenDigital",()=>vm.DigitalStatus);
        NonLocal("OpenMeasurement",()=>vm.MeasurementStatus);
        NonLocal("OpenWorkspace",()=>vm.MeasurementStatus);
        NonLocal("OpenCsvWizard",()=>vm.MeasurementStatus);
        Click("OpenExternalCsv",TestPicker.NonLocalItem,Example("event-synthetic-mapping.json"));
        check(vm.MeasurementStatus.Contains("Lokale CSV-Datei"),"reject-virtual-csv",vm.MeasurementStatus);
        NonLocal("OpenExternalCsv",()=>vm.MeasurementStatus,Example("event-synthetic.csv"));
        NonLocal("OpenFaultCase",()=>vm.FaultCaseStatus);
        foreach (var handler in new[]{"OpenWorkflow","ArchiveDossier","OpenDossier","CompareDossier"})
            NonLocal(handler,()=>vm.DossierStatus);
        NonLocal("OpenEventPackage",()=>vm.EventStatus);
        NonLocal("CompareEvents",()=>vm.EventStatus);
        NonLocal("FirstIdOpen",()=>vm.FirstIdStatus);
        NonLocal("OpenGraModules",()=>vm.GraModuleStatus);
        Click("OpenReferenceScan", Example("reference-baseline-demo.json"));
        Click("OpenCandidateScan", Example("reference-candidate-demo.json"));
        Run(vm.ReferenceCompareCommand);
        check(vm.CurrentReferenceResult != null, "dialog-scan-pair", vm.ReferenceScanStatus);
        Export("SaveReferenceComparison");
        NonLocal("SaveReferenceComparison",()=>vm.ReferenceScanStatus);
        var staleComparison=Path.Combine(dir,"stale-comparison.json");
        var priorCandidate=vm.CandidateScanInput;
        SmokeApp.Picker.BeforeSave=()=>vm.CandidateScanInput="";
        Click("SaveReferenceComparison",staleComparison);
        check(!File.Exists(staleComparison) && vm.ReferenceScanStatus.Contains("geändert"),
            "scan-edited-while-saving",vm.ReferenceScanStatus);
        int pickerCount=SmokeApp.Picker.Requests;
        Click("SaveReferenceComparison");
        check(SmokeApp.Picker.Requests==pickerCount && vm.ReferenceScanStatus.Contains("gültigen Vergleich"),
            "no-export-of-invalidated-scan",vm.ReferenceScanStatus);
        vm.CandidateScanInput=priorCandidate;
        Run(vm.ReferenceCompareCommand);
        Click("OpenInventory", Example("inventory-synthetic.json"));
        var inventory = Export("SaveInventory");
        var inventoryText=vm.InventoryInput;
        NonLocal("OpenInventory",()=>vm.InventoryStatus);
        NonLocal("SaveInventory",()=>vm.InventoryStatus);
        SmokeApp.Picker.Unavailable=true;
        try
        {
            int requests=SmokeApp.Picker.Requests;
            foreach(string handler in new[]{"OpenInventory","SaveInventory"})
            {
                Click(handler);
                check(requests==SmokeApp.Picker.Requests && vm.InventoryStatus.Contains("nicht verfügbar") &&
                    vm.InventoryInput==inventoryText,"provider-unavailable-"+handler,vm.InventoryStatus);
            }
        }
        finally { SmokeApp.Picker.Unavailable=false; }
        check(ModuleInventory.Load(inventory).Source == "simulation", "dialog-inventory-synthetic", "");
        Click("OpenDigital", Example("digital-resume-demo.json"));
        var digital = DigitalSignals.Load(Export("SaveDigital"));
        NonLocal("SaveDigital",()=>vm.DigitalStatus);
        check(digital.Source == "simulation" && digital.Step == "resume", "dialog-digital-source", vm.DigitalStatus);
        Click("OpenExternalCsv", Example("event-synthetic.csv"), Example("event-synthetic-mapping.json"));
        var workspace = Export("SaveWorkspace");
        var before = ReportJson.Serialize(vm.ExportWorkspace());
        Run(vm.MeasurementDemoCommand);
        Click("OpenWorkspace", workspace);
        check(ReportJson.Serialize(vm.ExportWorkspace()) == before, "dialog-workspace-roundtrip", vm.MeasurementStatus);
        Export("SaveMeasurement");
        Click("OpenEventPackage", Example("q5-offline-package.json"));
        Click("AnalyzeEvents");
        Click("MarkEvents");
        check(vm.MeasurementMarkerRows.Count > 0, "dialog-event-markers", vm.EventStatus);
        Export("SaveEventReview");
        var current = vm.ExportWorkspace().Recording;
        var earlier = current with { Frames = current.Frames.Select(frame =>
            frame with { CapturedAt = frame.CapturedAt.AddDays(-1) }).ToArray() };
        var comparisonPath = Path.Combine(dir, "earlier-recording.json");
        Telemetry.SaveNew(earlier, comparisonPath);
        Click("CompareEvents", comparisonPath);
        check(vm.RepairComparisonText.Contains("Vorher:") && vm.RepairComparisonText.Contains("Nachher:") &&
            vm.RepairComparisonText.Contains(vm.ExportEventReview().PackageSha256), "compare-earlier-file", vm.RepairComparisonText);
        var overlapping = Path.Combine(dir, "overlapping-recording.json");
        Telemetry.SaveNew(current, overlapping);
        Click("CompareEvents", overlapping);
        check(vm.EventStatus.Contains("Vergleich fehlgeschlagen") && !vm.RepairComparisonText.Contains("Vorher:"),
            "compare-reject-overlap-without-old-result", vm.EventStatus);
        NonLocal("SaveEventReview",()=>vm.EventStatus);
        NonLocal("SaveMeasurement",()=>vm.MeasurementStatus);
        NonLocal("SaveWorkspace",()=>vm.MeasurementStatus);
        Click("OpenFaultCase", Example("fault-case-demo.json"));
        var html = Export("SaveFaultCase", "html");
        NonLocal("SaveFaultCase",()=>vm.FaultCaseStatus);
        check(File.ReadAllText(html).Contains("<html", StringComparison.OrdinalIgnoreCase), "dialog-html", "");
        Click("OpenDossier", Example("dossier-demo.json"));
        Click("OpenWorkflow", Example("q5-cruise-workflow.json"));
        check(vm.ExportDossier().Workflow != null, "dialog-dossier-workflow", vm.DossierStatus);
        var dossier = Export("SaveDossier");
        Export("SaveDossierHtml", "html");
        NonLocal("SaveDossier",()=>vm.DossierStatus);
        Click("CompareDossier", dossier);
        check(vm.DossierDiff.Length > 0, "dialog-compare", vm.DossierStatus);
        Click("RemoveWorkflow");
        Click("ResetWorkflow");
        var previous = ReportJson.Serialize(vm.ExportDossier());
        Click("OpenDossier");
        check(ReportJson.Serialize(vm.ExportDossier()) == previous, "dialog-cancel-preserves-case", "");
        var bad = Save(dir, "bad.json", new { schema = "wrong" });
        Click("OpenDossier", bad);
        check(ReportJson.Serialize(vm.ExportDossier()) == previous && vm.DossierStatus.Contains("fehlgeschlagen"),
            "invalid-dossier-preserves-case", vm.DossierStatus);
        Click("OpenWorkspace", bad);
        check(vm.MeasurementStatus.Contains("fehlgeschlagen"), "invalid-workspace-refused", vm.MeasurementStatus);
        Click("OpenMeasurement", bad);
        check(vm.MeasurementStatus.Contains("fehlgeschlagen"), "invalid-recording-refused", vm.MeasurementStatus);
        Click("OpenDigital", bad);
        check(vm.DigitalStatus.Contains("fehlgeschlagen"), "invalid-signal-refused", vm.DigitalStatus);
        Click("OpenEventPackage", bad);
        check(vm.EventStatus.Contains("nicht übernommen"), "invalid-package-refused", vm.EventStatus);
        Click("FirstIdDemo");
        Click("FirstIdSupply");
        check(vm.FirstIdRows.Single().Outcome == "Teilbefund", "dialog-id-supply", vm.FirstIdStatus);
        Click("FirstIdReset");
        Click("TpDemo");
        Click("CanDemo");
        Click("GatewayTrace", Example("gd101-gateway-trace.json"));
        check(vm.FirstIdStatus.Contains("Frames geprüft"), "dialog-gateway", vm.FirstIdStatus);
        Click("TpOpen", Example("gd101-tp20-03.json"));
        check(vm.FirstIdStatus.Contains("TP-Ziel"), "dialog-tp", vm.FirstIdStatus);
        Click("FirstIdOpen", Example("gd101-id-16.json"));
        check(vm.FirstIdRows.Single().Module.StartsWith("16"), "dialog-identity", vm.FirstIdStatus);
        var identity = vm.FirstIdStatus;
        Click("FirstIdOpen");
        check(vm.FirstIdStatus == identity, "cancel-identity-keeps-selection", vm.FirstIdStatus);
        Click("DemoGraModules");
        Click("ClearGraModules");
        Click("OpenGraModules");
        Click("OpenGraModules",TestPicker.NonLocalItem);
        check(vm.GraFaultRows.Count==0 && vm.GraModuleStatus.Contains("Lokale Datei"),"reject-unmapped-module",vm.GraModuleStatus);
        void Tagged(string name,string tag)
        {
            var handler=typeof(MainWindow).GetMethod(name+"_Click",BindingFlags.Instance|BindingFlags.NonPublic)!
                .CreateDelegate<EventHandler<RoutedEventArgs>>(window);
            Dispatch(()=>handler(new Button { Tag=tag },new RoutedEventArgs(Button.ClickEvent)));
        }
        int openPage = vm.Page;
        Tagged("Jump", "missing-section");
        check(vm.Page == openPage, "unknown-section-does-not-switch-pages", vm.Page.ToString());
        Click("SimulateGraDirect");
        Tagged("SimulateGraDirect","16");
        check(vm.GraFaultRows.Single().Title.StartsWith("16") && vm.GraModuleStatus.StartsWith("SIMULATION"),
            "direct-demo-from-module-button",vm.GraModuleStatus);
        SmokeApp.Picker.Select(Save(dir,"gra-direct.json",GraDirectLab.Sample("03")));
        Tagged("OpenGraModules","direct");
        SmokeApp.Picker.Select();
        check(vm.GraFaultRows.Single().Title.StartsWith("03") && vm.GraModuleStatus.Contains("Offline"),
            "open-direct-gra-fixture",vm.GraModuleStatus);
        Click("OpenGraModules", Example("gra-module-faults-demo.json"));
        check(vm.GraFaultRows.Count > 0, "dialog-modules", vm.GraModuleStatus);
        Click("OpenAdapter");
        vm.ConnectionIndex = 1;
        Run(vm.ElmSimulateCommand);
        Click("OpenElm", Export("SaveElm"));
        check(vm.HasElmArchive, "dialog-elm-archive", vm.ElmArchiveStatus);
        var archivePath = vm.ElmArchivePath;
        var archiveStatus = vm.ElmArchiveStatus;
        Click("OpenElm");
        check(vm.HasElmArchive && vm.ElmArchivePath == archivePath && vm.ElmArchiveStatus == archiveStatus,
            "cancel-keeps-elm-archive", vm.ElmArchiveStatus);
        Export("SaveElmSheet", "html");
        NonLocal("SaveElm",()=>vm.ElmFileStatus);
        NonLocal("SaveElmSheet",()=>vm.ElmArchiveStatus);
        NonLocal("OpenElm",()=>vm.ElmArchiveStatus);
        Click("OpenElmFaults");
        Run(vm.ElmFaultsSimulateCommand);
        Export("SaveElmFaults");
        Click("OpenService");
        check(vm.Page == 10, "overview-opens-service-plan", vm.Page.ToString());
        // Use only the test platform's in-memory clipboard, never the system clipboard.
        if (window.PlatformImpl?.GetType().Assembly != typeof(Avalonia.Headless.HeadlessUnitTestSession).Assembly ||
            window.Clipboard is not { } clipboard)
            throw new InvalidOperationException("Headless windows required for copy tests");
        string? copied = null;
        Click("CopyWorkshopText");
        Dispatch(async () => copied = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard));
        check(vm.WorkshopCopyStatus.Contains("kopiert") && copied?.Contains("SIMULATION") == true && copied.Contains("P0300"),
            "copy-simulated-workshop-note", vm.WorkshopCopyStatus);
        Click("CopyVisitSummary");
        Dispatch(async () => copied = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard));
        check(vm.VisitStatus.Contains("kopiert") && copied?.Contains("Kurzbericht") == true && copied.Contains("SIMULATION"),
            "copy-simulated-visit-summary", vm.VisitStatus);
        var priorClipboardText = copied;
        Dispatch(async () => await vm.CopyVisitSummaryAsync(null));
        Dispatch(async () => await vm.CopyWorkshopTextAsync(null));
        check(vm.VisitStatus == "Zwischenablage nicht verfügbar." && vm.WorkshopCopyStatus == vm.VisitStatus,
            "unavailable-clipboard-replaces-earlier-success", vm.VisitStatus);
        Dispatch(async () => await vm.CopyVisitSummaryAsync(_ => Task.FromException(new IOException("busy"))));
        Dispatch(async () => await vm.CopyWorkshopTextAsync(_ => throw new UnauthorizedAccessException("denied")));
        Dispatch(async () => copied = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard));
        check(vm.VisitStatus == "Nicht kopiert · busy" && vm.WorkshopCopyStatus == "Nicht kopiert · denied" &&
            copied == priorClipboardText, "failed-copies-keep-clipboard-and-separate-status", vm.WorkshopCopyStatus);
        NonLocal("SaveElmFaults",()=>vm.ElmFileStatus);
        Run(vm.VehicleDataSimulateCommand);
        Click("CompareVehicleData", Export("SaveVehicleData"));
        Click("SaveVehicleData");
        Click("CompareVehicleData");
        var oldData = vm.VehicleData;
        var abandoned = Path.Combine(dir,"stale-data.json");
        SmokeApp.Picker.BeforeSave = () => Run(vm.VehicleDataSimulateCommand);
        Click("SaveVehicleData",abandoned);
        check(!ReferenceEquals(oldData,vm.VehicleData) && !File.Exists(abandoned),
            "abandon-stale-vehicle-snapshot",vm.VehicleFileStatus);
        SmokeApp.Picker.BeforeOpen = () => Run(vm.VehicleDataSimulateCommand);
        Click("CompareVehicleData",Path.Combine(dir,"SaveVehicleData.json"));
        check(vm.VehicleDataComparison.Count==0 && vm.VehicleFileStatus=="",
            "no-comparison-after-snapshot-changed",vm.VehicleFileStatus);
        NonLocal("SaveVehicleData",()=>vm.VehicleFileStatus);
        NonLocal("CompareVehicleData",()=>vm.VehicleFileStatus);
        Run(vm.VehicleHistorySimulateCommand);
        Export("SaveHistoryReport", "html");
        NonLocal("SaveHistoryReport",()=>vm.VehicleHistoryStatus);
        Run(vm.ElmLiveSimulateCommand, "drive-boost-low");
        vm.ReferenceConditionsText = "synthetic run";
        vm.ReferenceReasonText = "synthetic comparison";
        Click("CompareReferenceDrive", Export("SaveReferenceDrive"));
        check(vm.ReferenceStatus.Length > 0, "dialog-reference-drive", vm.ReferenceStatus);
        Export("SaveVisitReport", "html");
        NonLocal("SaveVisitReport",()=>vm.VisitStatus);
        NonLocal("CompareThermostat",()=>vm.ThermostatCompareHeadline);
        NonLocal("SaveReferenceDrive",()=>vm.ReferenceStatus);
        NonLocal("CompareReferenceDrive",()=>vm.ReferenceStatus);
        NonLocal("ExportLocalData",()=>vm.LocalDataStatus);
        NonLocal("SaveVehicleFile",()=>vm.VehicleDossierStatus);
        var archive = Export("ExportLocalData", "zip");
        using (var zip = System.IO.Compression.ZipFile.OpenRead(archive))
            check(zip.Entries.All(e => e.FullName.EndsWith(".json")), "history-export-scope", "");
        Click("SavePreferences");
        var normalSize = (vm.Preferences.Width, vm.Preferences.Height);
        try
        {
            window.WindowState = WindowState.Maximized;
            Click("SavePreferences");
            check((vm.Preferences.Width,vm.Preferences.Height) == normalSize,
                "maximized-preserves-restore-size",vm.PreferenceStatus);
        }
        finally { window.WindowState = WindowState.Normal; }
        // A report snapshots the visit before awaiting the picker. Edits made while
        // choosing a path must remain unsaved and absent from the older export.
        var stale = Path.Combine(dir,"previous-edit.html");
        string notes = vm.VisitNotes;
        vm.VisitNotes = "initial-dialog-note";
        SmokeApp.Picker.BeforeSave = () => vm.VisitNotes = "later-dialog-note";
        Click("SaveVisitReport",stale);
        string rendered = File.ReadAllText(stale);
        check(rendered.Contains("initial-dialog-note") && !rendered.Contains("later-dialog-note") &&
            vm.VisitNotes=="later-dialog-note" && !vm.VisitStatus.Contains(stale),
            "report-save-preserves-later-edits",vm.VisitStatus);
        var active = vm.ActiveVisit;
        var referencePath = Path.Combine(dir, "replacement.json");
        void SwitchVisit() => Run(vm.NewVisitCommand);
        SmokeApp.Picker.BeforeSave = SwitchVisit;
        Click("SaveReferenceDrive",referencePath);
        check(active != vm.ActiveVisit && !File.Exists(referencePath) && vm.ReferenceStatus=="",
            "reference-save-interrupted-by-new-visit",vm.ReferenceStatus);
        Click("CompareReferenceDrive");
        check(vm.ReferenceStatus.Contains("Messung laden"), "comparison-needs-measurements",vm.ReferenceStatus);
        vm.ActiveVisit = active;
        SmokeApp.Picker.BeforeOpen = SwitchVisit;
        Click("CompareReferenceDrive",Path.Combine(dir,"SaveReferenceDrive.json"));
        check(active != vm.ActiveVisit && vm.ReferenceStatus=="", "comparison-skips-new-visit",vm.ReferenceStatus);
        vm.ActiveVisit = active;
        SmokeApp.Picker.BeforeSave = SwitchVisit;
        var oldReport = Path.Combine(dir,"report-before-switch.html");
        Click("SaveVisitReport",oldReport);
        check(active != vm.ActiveVisit && File.ReadAllText(oldReport).Contains("later-dialog-note") &&
            vm.VisitNotes == "" && !vm.VisitStatus.Contains(oldReport), "export-does-not-mark-new-visit-saved",vm.VisitStatus);
        vm.ActiveVisit = active;
        vm.VisitNotes = notes;
        Export("SaveVehicleFile","html");
        var beforeBadInventory = vm.InventoryInput;
        Click("OpenInventory",bad);
        check(vm.InventoryInput==beforeBadInventory,
            "bad-inventory-preserves-previous", "");
        Click("OpenWorkflow",bad);
        check(vm.DossierStatus.Contains("nicht übernommen"),"bad-workflow",vm.DossierStatus);
        Click("ArchiveDossier",bad);
        check(vm.DossierStatus.Contains("nicht geändert"),"bad-archive",vm.DossierStatus);
        Click("OpenWorkerJournal",Path.Combine(dir,"missing.jsonl"));
        Click("OpenCsvWizard");
        Click("OpenCsvWizard",Path.Combine(dir,"absent.csv"));
        check(vm.MeasurementStatus.Contains("CSV-Import fehlgeschlagen"),"missing-csv",vm.MeasurementStatus);
        var visitForComparison = vm.ActiveVisit;
        var originalRecording = visitForComparison.Recording;
        var oldReferenceStatus = vm.ReferenceStatus;
        try
        {
            visitForComparison.Recording = null;
            int noFile = SmokeApp.Picker.Requests;
            Click("CompareThermostat");
            check(!vm.ThermostatCompareVisible && SmokeApp.Picker.Requests == noFile,
                "no-comparison-picker-without-current-data", vm.ThermostatCompareHeadline);
            visitForComparison.Recording = Telemetry.MakeDemo(1) with { Source = "obd-mode01-experimental" };
            Click("CompareReferenceDrive");
            check(SmokeApp.Picker.Requests == noFile && vm.ReferenceStatus.Contains("Fahrzeugprofil"),
                "no-profile-no-reference-picker", vm.ReferenceStatus);
        }
        finally
        {
            visitForComparison.Recording = originalRecording;
            vm.ReferenceStatus = oldReferenceStatus;
        }
        Click("CompareThermostat");
        Click("CompareThermostat",bad);
        check(!vm.ThermostatCompareVisible && vm.ThermostatCompareHeadline.Contains("nicht möglich"),
            "invalid-thermostat-file",vm.ThermostatCompareHeadline);
        Click("CompareThermostat", Save(dir,"earlier-thermostat.json",Telemetry.MakeDemo(5)));
        Click("FirstIdOpen",bad);
        check(vm.FirstIdRows.Count==0, "invalid-first-id-clears-rows",vm.FirstIdStatus);
        var original=Gd101Tp20Lab.LongSample("19");
        foreach (var (capture,expected) in new[] {
            (original with { Destination=1 }, "widerspricht"),
            (original with { Frames=original.Frames[1..] }, "fehlt"),
            (original with { Source="manual-unverified" }, "Manuelle Aufnahme") })
        {
            Click("TpOpen", Save(dir,"dialog-tp-"+expected+".json", capture));
            check(vm.FirstIdStatus.Contains(expected) && !vm.CanConfirmStationary,
                "dialog-tp-"+expected,vm.FirstIdStatus);
        }
        var manual=new GatewayTraceCapture(Tp20GatewayTrace.Schema,"manual-unverified","test","test",null,[]);
        Click("GatewayTrace",Save(dir,"manual-gateway.json",manual));
        check(vm.FirstIdStatus.Contains("Manuelle Aufnahme") && vm.FirstIdStatus.Contains("Aufnahmezeit unbekannt"),
            "manual-gateway-no-time",vm.FirstIdStatus);
        var emptyWorkers=Path.Combine(dir,"no-worker");
        vm.WorkerRoot=emptyWorkers;
        if(File.Exists(vm.WorkerPath)) throw new InvalidOperationException("Expected absent worker");
        Click("SupervisedGateway");
        check(!vm.GatewayLabBusy && !vm.HardwareBusy && !vm.CanConfirmStationary &&
            vm.FirstIdStatus.Contains("SIMULATION") && vm.HardwareOperationInfo==vm.FirstIdStatus,
            "gateway-simulation-without-worker",vm.FirstIdStatus);
        DiagnosticDialogs(vm, dir, check);
        CsvWizard(window, check);
        CsvWizardVariants(window, dir, check);
    }

    private static void DiagnosticDialogs(MainViewModel vm, string dir, Action<bool, string, string> check)
    {
        var host = new Window { DataContext = vm, Width = 900, Height = 700 };
        host.Show();
        try
        {
            void Invoke(Control view, string handler, string? tag, params string[] files)
                => InvokeThen(view, handler, tag, files, null);
            void InvokeThen(Control view, string handler, string? tag, string[] files, Action? afterClick)
            {
                if (host.Content != view) host.Content = view;
                SmokeApp.Picker.Select(files);
                var method = view.GetType().GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(handler);
                var action = method.CreateDelegate<EventHandler<RoutedEventArgs>>(view);
                Dispatch(() =>
                {
                    action(new Button { Tag = tag, Content = tag }, new RoutedEventArgs(Button.ClickEvent));
                    // The picker completes inline. Model an edit before the UI processes the save result.
                    afterClick?.Invoke();
                });
                SmokeApp.Picker.Select();
            }
            void Sheet(Control view, string handler)
            {
                var path = Path.Combine(dir, handler + ".html");
                Invoke(view, handler, null, path);
                var text = File.ReadAllText(path);
                check(text.Contains("<html", StringComparison.OrdinalIgnoreCase) && text.Contains("SIMULATION"), handler, "");
            }

            var supply = new SupplyReplayView();
            Invoke(supply,"PickArchive",null);
            Invoke(supply,"PickArchive",null,TestPicker.NonLocalItem);
            check(!vm.HasArchive && vm.ArchiveStatus.Contains("Lokale Datei"),"reject-unmapped-supply",vm.ArchiveStatus);
            var voltage = Save(dir, "series.json", SupplyReplay.Example());
            Invoke(supply, "PickArchive", null, voltage);
            check(vm.HasArchive && vm.ArchivePath == voltage, "pick-archive", vm.ArchiveStatus);
            Sheet(supply, "SaveArchiveSheet");

            var log = new StandSessionView();
            Invoke(log,"PickLogFile","supply",TestPicker.NonLocalItem);
            check(!vm.HasLogDraft && vm.LogStatus.Contains("Lokale Datei"),"reject-unmapped-log",vm.LogStatus);
            Invoke(log,"PickLogFile",null);
            check(!vm.HasLogDraft && !vm.LogConfirmed, "cancel-untitled-log-dialog", vm.LogStatus);
            Invoke(log,"PickLogFile","supply");
            Invoke(log,"PickLogFile","supply",voltage);
            Invoke(log,"PickLogFile","gra",voltage);
            check(vm.LogSupply==voltage && vm.LogSignals==voltage && !vm.LogConfirmed,"log-files-only-select",vm.LogStatus);
            Run(vm.LogResetCommand);
            foreach (var slot in new[] { "A", "B" })
                Invoke(log, "PickLogFile", slot, Save(dir, "log" + slot + ".json", StandSessions.Example(slot)));
            Run(vm.LogReadCommand);
            check(vm.HasLogReview && vm.CanShowLogSignals, "pick-stand", vm.LogStatus);
            Sheet(log, "SaveLogSheet");
            Invoke(log, "GuidePair", null);
            check(vm.Page == 2 && vm.StandHistory.Result?.Guide?.Next?.Id == "assignment" && vm.CanGuidePair,
                "cruise-guide-from-reviewed-pair", vm.LogStatus);
            var starts = new StandSeriesView();
            Invoke(starts, "Example", null);
            check(vm.StandHistory.Result?.Starts.Length == 4 && vm.StandHistory.CanShowSignals,
                "cruise-four-starts", vm.StandHistory.Status);
            Invoke(starts, "Answer", "no");
            check(!vm.StandHistory.CanAnswer && vm.StandHistory.CanUndo && vm.StandHistory.Ranking.Length == 0,
                "cruise-pause-on-mismatch", vm.StandHistory.Advice);
            Invoke(starts, "Undo", null);
            Invoke(starts, "Answer", "yes");
            Invoke(starts, "Answer", "no");
            check(vm.StandHistory.StepTitle.Contains("Widerspruch") && vm.StandHistory.Journal.Contains("Nein") &&
                vm.StandHistory.Ranking.Contains("SET"), "cruise-guided-countercheck", vm.StandHistory.Journal);
            var guidePath = Path.Combine(dir, "guide.html");
            Invoke(starts, "Save", null, guidePath);
            check(File.ReadAllText(guidePath).Contains("Widerspruch") && vm.StandHistory.CanUndo,
                "cruise-guide-export", vm.StandHistory.Status);
            Invoke(starts, "Clear", null);
            check(!vm.StandHistory.HasGuide && !vm.StandHistory.CanUndo && vm.StandHistory.Journal.Length == 0,
                "cruise-clear-guide", vm.StandHistory.Journal);
            SmokeApp.Picker.SelectGroup(vm.LogB, vm.LogA);
            Invoke(starts, "PickStarts", null);
            check(vm.StandHistory.Result?.Pair is { A.ReportedCruise: "working", B.ReportedCruise: "failed" } &&
                vm.StandHistory.CanShowSignals && vm.StandHistory.Findings.Length > 0, "stand-series-picker", vm.StandHistory.Status);
            Invoke(starts, "Answer", "unknown");
            check(vm.StandHistory.Result?.Guide?.Next?.Id == "transfer" && vm.StandHistory.CanUndo,
                "cruise-file-guide", vm.StandHistory.Question);
            Sheet(starts, "Save");
            Invoke(starts, "Signals", null);
            check(vm.MonitorPair && vm.Page == 8, "stand-series-monitor", vm.MonitorStatus);
            Invoke(starts, "PickStarts", null);
            check(vm.StandHistory.HasResult, "stand-series-cancel-preserves-selection", vm.StandHistory.Status);
            Invoke(starts, "PickStarts", null, vm.LogA);
            check(!vm.StandHistory.HasResult && !vm.StandHistory.CanShowSignals && vm.HasLogReview,
                "stand-series-reject-single-keeps-editor", vm.StandHistory.Status);
            SmokeApp.Picker.SelectGroup(vm.LogA, vm.LogB);
            InvokeThen(starts, "PickStarts", null, [], () => vm.StandHistory.Clear());
            check(!vm.StandHistory.HasResult, "stand-series-ignore-late-result", vm.StandHistory.Status);
            SmokeApp.Picker.SelectGroup(vm.LogA, TestPicker.NonLocalItem);
            Invoke(starts, "PickStarts", null);
            check(!vm.StandHistory.HasResult && vm.StandHistory.Status.Contains("Lokale Dateien"),
                "stand-series-reject-virtual-file", vm.StandHistory.Status);
            vm.Page = 2;
            vm.LogEditing = false;
            var busy = typeof(MainViewModel).GetProperty(nameof(vm.HardwareBusy))!;
            busy.SetValue(vm, true);
            try
            {
                Invoke(starts, "Record", null);
                check(vm.Page == 2 && !vm.LogEditing, "stand-series-busy-blocks-editor", "");
            }
            finally { busy.SetValue(vm, false); }
            InvokeThen(starts, "Record", null, [], () => vm.Page = 2);
            check(vm.Page == 2, "stand-series-late-scroll-respects-page-change", "");
            Invoke(starts, "Record", null);
            check(vm.LogEditing && vm.LogExpanded && vm.Page == 5, "cruise-open-stand-form", vm.LogStatus);
            Invoke(starts, "Example", null);
            Run(vm.LogResetCommand);
            vm.VehicleLabel = "Standalone log";
            vm.VehicleYear = "2010";
            Run(vm.HistoryAddVehicleCommand);
            check(!vm.StandHistory.HasResult && !vm.CanGuidePair && !vm.StandHistory.CanUndo,
                "stand-series-clear-on-profile-switch", vm.StandHistory.Status);
            var history = vm.StandHistory;
            var profile = vm.HistoryVehicle!.Id;
            Invoke(starts, "Answer", "yes");
            Invoke(starts, "Undo", null);
            Invoke(log, "GuidePair", null);
            check(!history.HasResult && vm.Page == 5, "old-guide-actions-after-profile-switch", history.Status);
            var first = StandSessions.Create(profile, "First", null, "on", "working", "none", "", null, null);
            var second = first with { CycleId = "Second", ReportedCruise = "failed" };
            void Compare(StandSession left, StandSession right, string name)
            {
                SmokeApp.Picker.SelectGroup(Save(dir, name + "-a.json", left), Save(dir, name + "-b.json", right));
                Invoke(starts, "PickStarts", null);
                Invoke(starts, "Signals", null);
                check(vm.Page == 5 && !history.CanShowSignals, "stand-series-no-monitor-" + name, history.Status);
            }
            Compare(first, second, "manual");
            check(history.Priority.Contains("Keine Ursache") && history.CanAnswer, "manual-guide-starts-open", history.Priority);
            check(history.Context.Contains(profile) && history.Selection.Contains("Second") && history.Findings.Length > 0,
                "stand-series-matched-profile", history.Status);
            var oldSheet = Path.Combine(dir, "previous-starts.html");
            InvokeThen(starts, "Save", null, [oldSheet], () => history.Clear("Neue Auswahl"));
            check(!history.HasResult && history.Status == "Neue Auswahl" && File.Exists(oldSheet) &&
                !File.ReadAllText(oldSheet).Contains(profile), "stand-series-ignore-old-save", history.Status);
            Compare(first with { Stop = "communication" }, second with { Stop = "release" }, "stops");
            Invoke(starts, "Answer", "yes");
            check(!history.HasGuide && !history.CanUndo, "stop-blocks-queued-answer", history.Status);
            check(history.Result is { Pair: null, Stops.Length: 2 } stopped && history.Selection == "" &&
                history.NextCheck.Contains(stopped.Stops[0].Summary) && history.Findings == stopped.Stops[1].Summary,
                "stand-series-separate-primary-and-secondary-stops", history.Findings);
            var other = Guid.NewGuid().ToString("N");
            Compare(first with { VehicleProfileId = other }, second with { VehicleProfileId = other }, "foreign");
            check(!history.HasResult && history.Status.Contains("anderen Fahrzeugprofil") && history.Findings == "",
                "stand-series-refuse-other-profile", history.Status);
            SmokeApp.Picker.SelectGroup(Path.Combine(dir, "logA.json"), Path.Combine(dir, "logB.json"));
            Invoke(starts, "PickStarts", null);
            check(history.Result is { Source: "simulation", VehicleProfileId: null } && history.CanShowSignals,
                "stand-series-simulation-stays-unassigned", history.Status);
            Invoke(starts, "Answer", "no");
            var paused = history.Result;
            Invoke(starts, "Answer", "yes");
            check(history.Result == paused && !history.CanAnswer && history.Journal.Contains("Nein"),
                "paused-guide-ignores-queued-answer", history.Journal);
            Invoke(starts, "Clear", null);
            vm.LogA = Path.Combine(dir, "manual-a.json");
            vm.LogB = Path.Combine(dir, "manual-b.json");
            Run(vm.LogReadCommand);
            Invoke(log, "GuidePair", null);
            check(vm.Page == 2 && history.HasGuide && history.Context.Contains(profile) && !history.CanShowSignals,
                "stand-guide-uses-reviewed-profile", history.Status);
            Invoke(starts, "Clear", null);
            Run(vm.LogResetCommand);
            vm.Page = 5;
            vm.LogName = "offline";
            vm.LogNote = "synthetic note";
            Run(vm.LogPreviewCommand);
            Invoke(log, "SaveLog", null);
            check(vm.HasLogDraft && !vm.LogConfirmed && vm.LogStatus.StartsWith("Speicherfehler"), "stand-save-guard", vm.LogStatus);
            vm.LogConfirmed = true;
            Invoke(log,"SaveLog",null);
            check(vm.HasLogDraft && vm.LogConfirmed,"cancel-preserves-log-draft",vm.LogStatus);
            Invoke(log,"SaveLog",null,TestPicker.NonLocalItem);
            check(vm.HasLogDraft && vm.LogConfirmed && vm.LogStatus.Contains("Lokale Datei"),
                "unmapped-log-save-keeps-draft",vm.LogStatus);
            var outdated=Path.Combine(dir,"stale-log.json");
            SmokeApp.Picker.BeforeSave=()=>vm.LogNote="new draft";
            Invoke(log,"SaveLog",null,outdated);
            check(!File.Exists(outdated) && !vm.LogConfirmed,"edit-revokes-log-confirmation",vm.LogStatus);
            vm.LogNote="synthetic note";
            Run(vm.LogPreviewCommand);
            vm.LogConfirmed=true;
            var previousLog = Path.Combine(dir, "previous-log.json");
            InvokeThen(log, "SaveLog", null, [previousLog], () =>
            {
                vm.LogName = "offline";
                vm.LogNote = "next draft";
                Run(vm.LogPreviewCommand);
                vm.LogConfirmed = true;
            });
            check(StandSessions.Load(previousLog).Note == "synthetic note" && vm.LogConfirmed &&
                vm.LogDraft?.Note == "next draft", "completed-log-save-keeps-new-draft", vm.LogStatus);
            vm.LogNote="synthetic note";
            Run(vm.LogPreviewCommand);
            vm.LogConfirmed=true;
            var saved = Path.Combine(dir, "private-log.json");
            Invoke(log, "SaveLog", null, saved);
            check(vm.HasLogReview && !vm.LogConfirmed && StandSessions.Load(saved).Note == "synthetic note",
                "stand-file-roundtrip", vm.LogStatus);

            var cycles = new GraMonitorView();
            var previousSlots = (vm.CycleA, vm.CycleB);
            Invoke(cycles, "PickCycle", null);
            check((vm.CycleA, vm.CycleB) == previousSlots, "cancel-untagged-cycle", vm.CycleFileStatus);
            Invoke(cycles,"PickCycle","B",TestPicker.NonLocalItem);
            check(vm.CycleFileStatus.Contains("Lokale Datei"),"reject-unmapped-cycle",vm.CycleFileStatus);
            Invoke(cycles,"PickSeries",null,TestPicker.NonLocalItem);
            check(vm.CycleFileStatus.Contains("Lokale Dateien"),"reject-unmapped-series",vm.CycleFileStatus);
            var lone=GraCycleLab.Example("set","A");
            lone=lone with {Context=lone.Context with {SupplyVolts=null,ReportedCruise="unknown"}};
            vm.CycleA=Save(dir,"single-cycle.json",lone);
            vm.CycleB="";
            Run(vm.LoadCyclesCommand);
            check(vm.HasMonitor && !vm.MonitorPair && vm.MonitorContext.Contains("Spannung offen") &&
                vm.MonitorRows.All(r=>r.FirstSpan==3),"show-lone-cycle",vm.MonitorStatus);
            foreach (var slot in new[] { "A", "B" })
                Invoke(cycles, "PickCycle", slot, Save(dir, slot + ".json", GraCycleLab.Example("set", slot)));
            Run(vm.LoadCyclesCommand);
            check(vm.MonitorPair, "pick-cycles", vm.MonitorStatus);
            Sheet(cycles, "SaveSheet");
            Invoke(cycles,"PickSeries",null);
            check(vm.MonitorPair,"series-cancel-keeps-pair",vm.MonitorStatus);
            Invoke(cycles,"PickSeries",null,Path.Combine(dir,"A.json"));
            check(!vm.HasSeries && vm.CycleFileStatus.Length>0,"series-needs-two-cycles",vm.CycleFileStatus);
            SmokeApp.Picker.SelectGroup(Path.Combine(dir,"A.json"),Path.Combine(dir,"B.json"));
            Invoke(cycles,"PickSeries",null);
            check(vm.HasSeries && vm.SeriesSummary.Length>0,"series-dialog-multiple-files",vm.CycleFileStatus);
            Invoke(cycles,"PickCycle","B");
            Invoke(cycles,"PickCycle","A");
            Invoke(cycles, "SaveCycle", null);
            check(vm.CycleFileStatus.StartsWith("Nicht gespeichert"), "cycle-save-guard", vm.CycleFileStatus);
            var fixture = GraLab.Example("expected");
            vm.GraDefinitions = Save(dir, "catalog.json", fixture.Catalog);
            vm.GraPath = Save(dir, "gra.json", fixture.Capture);
            Run(vm.GraImportCommand);
            Run(vm.ShowGraCommand);
            check(vm.CanPackCycle, "synthetic-cycle-source", vm.GraStatus);
            vm.CycleId = "standalone";
            foreach(var (index,reported) in new[]{ (0,"unknown"),(1,"working"),(2,"failed") })
            {
                vm.CycleReport=index;
                vm.CycleVoltage=" ";
                vm.ConfirmCycle=true;
                var context=vm.PrepareCycle().Context;
                check(context.ReportedCruise==reported && context.SupplyVolts==null,
                    "cycle-without-voltage-"+reported,vm.CycleFileStatus);
            }
            vm.CycleVoltage = "not a voltage";
            vm.ConfirmCycle = true;
            Invoke(cycles, "SaveCycle", null);
            check(vm.CycleFileStatus.Contains("Dezimalzahl"), "invalid-cycle-voltage", vm.CycleFileStatus);
            vm.CycleVoltage = "12,5";
            vm.CycleReport = 1;
            vm.ConfirmCycle = true;
            Invoke(cycles,"SaveCycle",null);
            check(vm.ConfirmCycle,"cancel-cycle-keeps-confirmation",vm.CycleFileStatus);
            Invoke(cycles,"SaveCycle",null,TestPicker.NonLocalItem);
            check(vm.ConfirmCycle && vm.CycleFileStatus.Contains("Lokale Datei"),"reject-unmapped-cycle-save",vm.CycleFileStatus);
            var staleCycle=Path.Combine(dir,"stale-cycle.json");
            SmokeApp.Picker.BeforeSave=()=>vm.CycleId="changed";
            Invoke(cycles,"SaveCycle",null,staleCycle);
            check(!vm.ConfirmCycle && !File.Exists(staleCycle),"cycle-revocation-during-picker",vm.CycleFileStatus);
            vm.CycleId="standalone";
            vm.ConfirmCycle=true;
            SmokeApp.Picker.BeforeSave=()=>{vm.CycleVoltage="12.3"; vm.ConfirmCycle=true;};
            var replaced=Path.Combine(dir,"replaced-cycle.json");
            Invoke(cycles,"SaveCycle",null,replaced);
            check(vm.ConfirmCycle && !File.Exists(replaced),"cycle-new-confirmation-does-not-authorize-old-file",vm.CycleFileStatus);
            vm.CycleVoltage="12,5";
            vm.ConfirmCycle=true;
            var detachedPath = Path.Combine(dir,"previous-model.json");
            SmokeApp.Picker.BeforeSave = () => cycles.DataContext = null;
            try { Invoke(cycles, "SaveCycle", null, detachedPath); }
            finally { cycles.DataContext = vm; }
            check(!File.Exists(detachedPath) && vm.ConfirmCycle, "detached-cycle-keeps-approval-in-original-model",vm.CycleFileStatus);
            var previousCycle = Path.Combine(dir, "previous-cycle.json");
            InvokeThen(cycles, "SaveCycle", null, [previousCycle], () =>
            {
                vm.CycleVoltage = "12.4";
                vm.ConfirmCycle = true;
            });
            check(vm.ConfirmCycle && vm.CycleVoltage == "12.4" && GraCycles.Load(previousCycle).Context.SupplyVolts == 12.5m,
                "completed-cycle-save-keeps-new-approval", vm.CycleFileStatus);
            vm.CycleVoltage = "12,5";
            vm.ConfirmCycle = true;
            var target = Path.Combine(dir, "cycle.json");
            Invoke(cycles, "SaveCycle", null, target);
            check(!vm.ConfirmCycle && GraCycles.Load(target).Context.SupplyVolts == 12.5m,
                "cycle-file-roundtrip", vm.CycleFileStatus);

            ChartGaps(check);
            // Exercise the real Avalonia drawing paths for observed, missing and unsupported points.
            var time=DateTimeOffset.UnixEpoch;
            var trace=DigitalSignals.BeginManualEntry("resume") with { Samples=[
                new(0,false,false,"before",time),new(10,false,true,"none",time.AddSeconds(1)),
                new(20,true,false,"during",time.AddSeconds(2)),new(30,null,null,"none",time.AddSeconds(3)),
                new(40,null,null,"none",time.AddSeconds(4),true,true),new(50,false,false,"after",time.AddSeconds(5))] };
            var pedal=trace with { Step="brake-pedal", Samples=trace.Samples.Select(s=>s with
                { Column=null,ColumnReportedUnsupported=false }).ToArray() };
            DigitalSignals.Validate(trace);
            DigitalSignals.Validate(pedal);
            byte[] Draw(DigitalWindow? view,int width=500,int height=180)
            {
                var chart=new DigitalSignalChart { View=view,Width=width,Height=height };
                host.Content=chart;
                host.UpdateLayout();
                using var buffer=new RenderTargetBitmap(new PixelSize(width,height));
                buffer.Render(chart);
                using var bytes=new MemoryStream();
                buffer.Save(bytes,PngBitmapEncoderOptions.Default);
                return bytes.ToArray();
            }
            var series=new DigitalWindow(trace,0,50);
            var full=Draw(series);
            check(!full.SequenceEqual(Draw(null)) && !full.SequenceEqual(Draw(new(pedal,0,50))) &&
                !full.SequenceEqual(Draw(new(trace,10,40))),"digital-lanes-markers-and-window","");
            check(Draw(series,39,100).SequenceEqual(Draw(null,39,100)) &&
                Draw(series,100,39).SequenceEqual(Draw(null,100,39)),"small-digital-chart-not-drawn","");

            Run(vm.MeasurementDemoCommand);
            vm.MeasurementNote = "fixture marker";
            Run(vm.MeasurementAddMarkerCommand);
            vm.MeasurementReference = "17";
            var plot = new MeasurementPlot { Data = vm.MeasurementRows.First().Chart };
            host.Content = plot;
            host.UpdateLayout();
            using var bitmap = new RenderTargetBitmap(new PixelSize(900, 700));
            bitmap.Render(plot);
            using var image = new MemoryStream();
            bitmap.Save(image, PngBitmapEncoderOptions.Default);
            check(plot.Bounds.Width > 40 && image.Length > 0 && plot.Data.Track == vm.MeasurementRows.First().Chart.Track,
                "render-measurement-plot", "");
        }
        finally { host.Close(); }
    }

    private static void CsvWizardVariants(MainWindow owner, string dir, Action<bool, string, string> check)
    {
        const string iso = "Zeitstempel\tEngine RPM (rpm)\n2026-03-01T10:00:00+01:00\t760,5\n2026-03-01T10:00:01+01:00\t800,5";
        foreach (var (id, csv) in new[] {
            ("tab", iso),
            ("comma", iso.Replace(',', '.').Replace('\t', ',')),
            ("unmapped", "unknown;extra\n1;2\n3;4"),
            ("malformed", "\"bad"),
        })
        {
            var dialog = new CsvImportDialog(csv);
            var result = dialog.ShowDialog<TelemetryRecording?>(owner);
            try
            {
                Dispatcher.UIThread.RunJobs();
                var controls = dialog.GetLogicalDescendants().ToList();
                Button Find(string caption) => controls.OfType<Button>().Single(b => b.Content as string == caption);
                void Press(string caption) => Dispatch(() => Find(caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
                string Text() => string.Join(" ", controls.OfType<TextBlock>().Select(t => t.Text));
                var accept = Find("Messwerte übernehmen");
                var save = Find("Zuordnung speichern");
                var validate = Find("Vollständig prüfen");
                check(!accept.IsEnabled && !save.IsEnabled, "csv-starts-unverified-" + id, "");
                if (id == "malformed")
                {
                    Press("Spalten anzeigen");
                    check(!validate.IsEnabled && Text().Contains("fehlgeschlagen"), "csv-no-invalid-headers", Text());
                }
                else if (id == "unmapped")
                {
                    if (validate.IsEnabled) Press("Vollständig prüfen");
                    check(!accept.IsEnabled && !save.IsEnabled && Text().Contains("Keine Spalte erkannt"),
                        "csv-unknown-columns", Text());
                }
                else
                {
                    Press("Vollständig prüfen");
                    check(accept.IsEnabled && save.IsEnabled, "csv-iso-ready-" + id, Text());
                    foreach (var (selection, label) in new[] {
                        (id == "tab" ? "Komma (,)" : "Punkt (.)", "decimal"),
                        ("ISO-Zeitstempel mit Offset", "format"), ("Zeitstempel", "time") })
                    {
                        var input = controls.OfType<ComboBox>().Single(c => c.SelectedItem as string == selection);
                        int selected = input.SelectedIndex;
                        input.SelectedIndex = -1;
                        Press("Vollständig prüfen");
                        check(!accept.IsEnabled && !save.IsEnabled && Text().Contains("Zeitspalte, Zeitformat"),
                            "csv-unset-" + label + "-" + id, Text());
                        input.SelectedIndex = selected;
                    }
                    Press("Vollständig prüfen");
                    check(accept.IsEnabled && save.IsEnabled, "csv-restored-required-fields-" + id, Text());
                    Press("Zuordnung speichern");
                    check(!result.IsCompleted && accept.IsEnabled, "csv-cancel-save-" + id, "");
                    SmokeApp.Picker.Select(TestPicker.NonLocalItem);
                    Press("Zuordnung speichern");
                    check(Text().Contains("nicht gespeichert") && accept.IsEnabled,"csv-virtual-save-"+id,Text());
                    var file = Path.Combine(dir, "mapping-" + id + ".json");
                    SmokeApp.Picker.Select(file);
                    Press("Zuordnung speichern");
                    SmokeApp.Picker.Select();
                    var json = File.ReadAllText(file);
                    var mapping = ExternalMeasurements.LoadMapping(file);
                    check(mapping.TimeFormat == "iso-offset" && mapping.Separator == (id == "tab" ? "\t" : ",")
                        && mapping.DecimalSeparator == (id == "tab" ? "," : ".") && mapping.Columns.Single().Metric == "rpm",
                        "csv-export-format-" + id, json);
                    File.WriteAllText(file, "existing");
                    SmokeApp.Picker.Select(file);
                    Press("Zuordnung speichern");
                    SmokeApp.Picker.Select();
                    check(File.ReadAllText(file) == "existing" && Text().Contains("nicht gespeichert"),
                        "csv-protect-existing-" + id, "");
                    var unit = controls.OfType<ComboBox>().Single(c => c.SelectedItem as string == mapping.Columns.Single().Unit);
                    unit.SelectedIndex = -1;
                    check(!accept.IsEnabled && !save.IsEnabled, "csv-unit-edit-revokes-" + id, "");
                    Press("Vollständig prüfen");
                    check(!accept.IsEnabled && Text().Contains("Einheit für"), "csv-needs-unit-" + id, Text());

                    // Lose the delimiter selection while the proposal is updating the form.
                    var separator = controls.OfType<ComboBox>().Single(c => c.SelectedItem as string is "Komma (,)" or "Tabulator"
                        && c.Items.Contains("Tabulator"));
                    separator.SelectedIndex = 0;
                    separator.SelectionChanged += (_, _) => separator.SelectedIndex = -1;
                    Press("Automatisch zuordnen");
                    check(!validate.IsEnabled && !accept.IsEnabled && !save.IsEnabled && Text().Contains("Vorschau fehlgeschlagen"),
                        "csv-lost-separator-stops-proposal-" + id, Text());
                }
                Press("Abbrechen");
                check(result.IsCompletedSuccessfully && result.Result is null, "csv-cancel-" + id, "");
            }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }

        var unmatched = new CsvImportDialog("seconds;custom-A;custom-B\n0.0;1;2\n1.0;2;3");
        var unassigned = unmatched.ShowDialog<TelemetryRecording?>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var controls = unmatched.GetLogicalDescendants().ToList();
            int requestsBeforeUnknown = SmokeApp.Picker.Requests;
            foreach (string name in new[] { "Zuordnung speichern", "Messwerte übernehmen" })
                controls.OfType<Button>().Single(b => b.Content as string == name)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(controls.OfType<TextBlock>().Any(t => t.Text?.Contains("Keine Spalte erkannt") == true) &&
                !unassigned.IsCompleted && SmokeApp.Picker.Requests == requestsBeforeUnknown,
                "csv-unrecognized-columns-cannot-save-or-import", "");
        }
        finally { unmatched.Close(null); }

        var narrow = new CsvImportDialog("seconds;Engine RPM;Other\n0.0;760;1\n1.0;800;2");
        _ = narrow.ShowDialog<TelemetryRecording?>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var labels = narrow.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            check(labels.Any(t => t.Contains("Nicht zugeordnet: Other") && !t.Contains("Other …")),
                "csv-single-unmatched-column-needs-no-ellipsis", string.Join(" ", labels.Take(5)));
        }
        finally { narrow.Close(null); }

        // Keep the preview bounded and tell the user which unit was inferred.
        var unknown = Enumerable.Range(1, 13).Select(i => "extra" + i).ToArray();
        var wide = new CsvImportDialog("seconds;Engine RPM;" + string.Join(';', unknown) +
            "\n0.0;760;" + new string('x', 80) + new string(';', unknown.Length - 1));
        var wideResult = wide.ShowDialog<TelemetryRecording?>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var controls = wide.GetLogicalDescendants().ToList();
            var labels = controls.OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            check(labels.Any(t => t.Contains("Einheit angenommen") && t.Contains("extra12 …") && !t.Contains("extra13")) &&
                labels.Any(t => t.Contains(new string('x', 60) + "…") && !t.Contains(new string('x', 61))),
                "csv-preview-shows-assumptions-and-truncation", string.Join(" ", labels.Take(8)));
            var separator = controls.OfType<ComboBox>().Single(c => c.SelectedItem is string s && s.StartsWith("Semikolon"));
            separator.SelectedIndex = -1;
            controls.OfType<Button>().Single(b => b.Content as string == "Spalten anzeigen")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(controls.OfType<TextBlock>().Any(t => t.Text?.Contains("Trennzeichen auswählen") == true) &&
                !controls.OfType<Button>().Single(b => b.Content as string == "Vollständig prüfen").IsEnabled,
                "csv-cleared-separator-invalidates-headers", "");
        }
        finally { wide.Close(null); }
        check(wideResult.IsCompletedSuccessfully && wideResult.Result == null, "csv-wide-preview-cancel", "");

        // Close before pumping the UI dispatcher. Dispatch drains the async-void handler,
        // so an accidental late update to the closed dialog would be observable here.
        var start = DateTimeOffset.UnixEpoch;
        var longCsv = "Zeitstempel\tEngine RPM (rpm)\n" + string.Join('\n', Enumerable.Range(0, 1200)
            .Select(i => $"{start.AddSeconds(i):O}\t800,5"));
        var checking = new CsvImportDialog(longCsv);
        var closed = checking.ShowDialog<TelemetryRecording?>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var controls = checking.GetLogicalDescendants().ToList();
            Button Find(string caption) => controls.OfType<Button>().Single(b => b.Content as string == caption);
            var status = controls.OfType<TextBlock>().Single(t => t.Text?.StartsWith("Zuordnung vollständig") == true);
            string? lastStatus = null;
            bool ready = false;
            Dispatch(() =>
            {
                Find("Vollständig prüfen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                lastStatus = status.Text;
                ready = Find("Messwerte übernehmen").IsEnabled;
                if (!ready)
                {
                    foreach (string action in new[] { "Automatisch zuordnen", "Spalten anzeigen", "Vollständig prüfen",
                        "Zuordnung speichern", "Messwerte übernehmen" })
                        Find(action).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    check(!closed.IsCompleted && status.Text == lastStatus && !Find("Messwerte übernehmen").IsEnabled,
                        "csv-late-clicks-cannot-restart-validation-or-confirm", status.Text ?? "");
                }
                Find("Abbrechen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            check(closed.IsCompletedSuccessfully && closed.Result == null && status.Text == lastStatus &&
                lastStatus?.Contains(ready ? "Geprüft:" : "wird geprüft") == true &&
                Find("Messwerte übernehmen").IsEnabled == ready && Find("Zuordnung speichern").IsEnabled == ready, "csv-close-during-validation", status.Text ?? "");
        }
        finally { if (checking.IsVisible) checking.Close(); }

        // A close can arrive while a CSV mapping's destination is still being selected.
        var closing = new CsvImportDialog(iso);
        var cancelled = closing.ShowDialog<TelemetryRecording?>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var controls = closing.GetLogicalDescendants().OfType<Button>().ToList();
            void Press(string caption) => Dispatch(() => controls.Single(b => b.Content as string == caption)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            Press("Vollständig prüfen");
            var mappingPath = Path.Combine(dir, "after-close.json");
            SmokeApp.Picker.BeforeSave = () =>
            {
                // A late selection event must not re-enable validation while the picker is open.
                var separator = closing.GetLogicalDescendants().OfType<ComboBox>()
                    .Single(c => c.SelectedItem is "Punkt (.)" or "Komma (,)" && c.ItemCount == 2);
                separator.SelectedIndex = 1 - separator.SelectedIndex;
                check(!controls.Single(b => b.Content as string == "Vollständig prüfen").IsEnabled,
                    "csv-pending-picker-blocks-revalidation", "");
                closing.Close(null);
            };
            SmokeApp.Picker.Select(mappingPath);
            Press("Zuordnung speichern");
            SmokeApp.Picker.Select();
            check(cancelled.IsCompletedSuccessfully && cancelled.Result == null && !File.Exists(mappingPath),
                "csv-close-during-mapping-picker", "");
        }
        finally { if (closing.IsVisible) closing.Close(); }

        // Go through the owner as well. Cancellation preserves the previous workspace.
        var vm = (MainViewModel)owner.DataContext!;
        var open = typeof(MainWindow).GetMethod("OpenCsvWizard_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<EventHandler<RoutedEventArgs>>(owner);
        var path = Path.Combine(dir, "wizard.csv");
        File.WriteAllText(path, iso);
        Run(vm.MeasurementDemoCommand);
        var previous = vm.MeasurementSource;
        foreach (bool import in new[] { false, true })
        {
            var launch = new Button();
            SmokeApp.Picker.Select(path);
            Dispatch(() =>
            {
                open(launch, new RoutedEventArgs(Button.ClickEvent));
                VisitRestartSmoke.WaitUntil(() => owner.OwnedWindows.OfType<CsvImportDialog>().Any(), "CSV wizard");
                var wizard = owner.OwnedWindows.OfType<CsvImportDialog>().Single();
                try
                {
                    check(!launch.IsEnabled && vm.MeasurementSource == previous, "csv-pending-keeps-snapshot", vm.MeasurementStatus);
                    void Press(string title) => Dispatch(() =>
                    {
                        var button = wizard.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == title);
                        if (!button.IsEnabled) throw new InvalidOperationException(title);
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    });
                    if (import) Press("Vollständig prüfen");
                    Press(import ? "Messwerte übernehmen" : "Abbrechen");
                }
                finally { if (wizard.IsVisible) wizard.Close(); }
            });
            SmokeApp.Picker.Select();
            check(launch.IsEnabled && (import ? vm.MeasurementSource.Contains(ExternalMeasurements.Source) &&
                vm.MeasurementSource.Contains("2 Messrahmen") : vm.MeasurementSource == previous),
                "csv-owner-"+(import ? "accepted" : "cancelled"), vm.MeasurementSource + vm.MeasurementStatus);
        }
        var frames = vm.ExportWorkspace().Recording.Frames;
        check(frames.Select(f => f.Values.Single(v => v.Id == "rpm").Value).SequenceEqual(new double?[] {760.5, 800.5}) &&
            frames[1].CapturedAt - frames[0].CapturedAt == TimeSpan.FromSeconds(1),
            "csv-owner-preserves-decimals-and-offset-time", vm.MeasurementSource);
    }

    private static void CsvWizard(MainWindow owner, Action<bool, string, string> check)
    {
        var dialog = new CsvImportDialog("seconds;Engine RPM (rpm);Coolant (°C)\n0.0;760;30\n1.0;800;31\n2.0;805;32");
        var result = dialog.ShowDialog<TelemetryRecording?>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var controls = dialog.GetLogicalDescendants().ToList();
            var start = controls.OfType<TextBox>().Single(t => t.MaxLength == 64);
            Button Find(string caption) => controls.OfType<Button>().Single(b => b.Content as string == caption);
            void Press(string caption) => Dispatch(() => Find(caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            var accept = Find("Messwerte übernehmen");
            Press("Spalten anzeigen");
            Press("Automatisch zuordnen");
            Press("Vollständig prüfen");
            check(!accept.IsEnabled, "relative-csv-needs-start", "");
            start.Text = "2026-01-02T10:00:00+01:00";
            Dispatcher.UIThread.RunJobs();
            Press("Vollständig prüfen");
            check(accept.IsEnabled, "csv-ready", string.Join(" ",controls.OfType<TextBlock>()
                .Where(t => t.Text?.Contains("Import nicht möglich") == true).Select(t => t.Text)));
            start.Text = "invalid";
            Dispatcher.UIThread.RunJobs();
            check(!accept.IsEnabled, "csv-edit-revokes-validation", "");
            start.Text = "2026-01-02T10:00:00+01:00";
            Dispatcher.UIThread.RunJobs();
            Press("Vollständig prüfen");
            if (accept.IsEnabled) Press("Messwerte übernehmen");
            check(result.IsCompletedSuccessfully && result.Result?.Frames.Count == 3, "csv-accept", "");
        }
        finally { if (dialog.IsVisible) dialog.Close(); }
    }
}
