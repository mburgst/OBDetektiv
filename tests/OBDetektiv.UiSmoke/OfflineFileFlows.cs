using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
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
            Click(handler, path);
            var bytes = File.ReadAllBytes(path);
            check(bytes.Length > 0, "dialog-" + handler, "");
            File.WriteAllText(path, "protected");
            Click(handler, path);
            check(File.ReadAllText(path) == "protected", "dialog-no-overwrite-" + handler, "");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        Click("OpenReferenceScan", Example("reference-baseline-demo.json"));
        Click("OpenCandidateScan", Example("reference-candidate-demo.json"));
        Run(vm.ReferenceCompareCommand);
        check(vm.CurrentReferenceResult != null, "dialog-scan-pair", vm.ReferenceScanStatus);
        Export("SaveReferenceComparison");
        Click("OpenInventory", Example("inventory-synthetic.json"));
        var inventory = Export("SaveInventory");
        check(ModuleInventory.Load(inventory).Source == "simulation", "dialog-inventory-synthetic", "");
        Click("OpenDigital", Example("digital-resume-demo.json"));
        var digital = DigitalSignals.Load(Export("SaveDigital"));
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
        Click("OpenFaultCase", Example("fault-case-demo.json"));
        var html = Export("SaveFaultCase", "html");
        check(File.ReadAllText(html).Contains("<html", StringComparison.OrdinalIgnoreCase), "dialog-html", "");
        Click("OpenDossier", Example("dossier-demo.json"));
        Click("OpenWorkflow", Example("q5-cruise-workflow.json"));
        check(vm.ExportDossier().Workflow != null, "dialog-dossier-workflow", vm.DossierStatus);
        var dossier = Export("SaveDossier");
        Export("SaveDossierHtml", "html");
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
        Click("DemoGraModules");
        Click("ClearGraModules");
        Click("OpenGraModules", Example("gra-module-faults-demo.json"));
        check(vm.GraFaultRows.Count > 0, "dialog-modules", vm.GraModuleStatus);
        Click("OpenAdapter");
        vm.ConnectionIndex = 1;
        Run(vm.ElmSimulateCommand);
        Click("OpenElm", Export("SaveElm"));
        check(vm.HasElmArchive, "dialog-elm-archive", vm.ElmArchiveStatus);
        Export("SaveElmSheet", "html");
        Click("OpenElmFaults");
        Run(vm.ElmFaultsSimulateCommand);
        Export("SaveElmFaults");
        Run(vm.VehicleDataSimulateCommand);
        Click("CompareVehicleData", Export("SaveVehicleData"));
        Run(vm.VehicleHistorySimulateCommand);
        Export("SaveHistoryReport", "html");
        Run(vm.ElmLiveSimulateCommand, "drive-boost-low");
        vm.ReferenceConditionsText = "synthetic run";
        vm.ReferenceReasonText = "synthetic comparison";
        Click("CompareReferenceDrive", Export("SaveReferenceDrive"));
        check(vm.ReferenceStatus.Length > 0, "dialog-reference-drive", vm.ReferenceStatus);
        Export("SaveVisitReport", "html");
        Click("SavePreferences");
        CsvWizard(window, check);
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
