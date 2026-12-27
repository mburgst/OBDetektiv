using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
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
        var archive = Export("ExportLocalData", "zip");
        using (var zip = System.IO.Compression.ZipFile.OpenRead(archive))
            check(zip.Entries.All(e => e.FullName.EndsWith(".json")), "history-export-scope", "");
        Click("SavePreferences");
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
            {
                if (host.Content != view) host.Content = view;
                SmokeApp.Picker.Select(files);
                var method = view.GetType().GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(handler);
                var action = method.CreateDelegate<EventHandler<RoutedEventArgs>>(view);
                Dispatch(() => action(new Button { Tag = tag }, new RoutedEventArgs(Button.ClickEvent)));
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
            var voltage = Save(dir, "series.json", SupplyReplay.Example());
            Invoke(supply, "PickArchive", null, voltage);
            check(vm.HasArchive && vm.ArchivePath == voltage, "pick-archive", vm.ArchiveStatus);
            Sheet(supply, "SaveArchiveSheet");

            var log = new StandSessionView();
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
            Run(vm.LogResetCommand);
            vm.VehicleLabel = "Standalone log";
            vm.VehicleYear = "2010";
            Run(vm.HistoryAddVehicleCommand);
            vm.LogName = "offline";
            vm.LogNote = "synthetic note";
            Run(vm.LogPreviewCommand);
            Invoke(log, "SaveLog", null);
            check(vm.HasLogDraft && !vm.LogConfirmed && vm.LogStatus.StartsWith("Speicherfehler"), "stand-save-guard", vm.LogStatus);
            vm.LogConfirmed = true;
            Invoke(log,"SaveLog",null);
            check(vm.HasLogDraft && vm.LogConfirmed,"cancel-preserves-log-draft",vm.LogStatus);
            var outdated=Path.Combine(dir,"stale-log.json");
            SmokeApp.Picker.BeforeSave=()=>vm.LogNote="new draft";
            Invoke(log,"SaveLog",null,outdated);
            check(!File.Exists(outdated) && !vm.LogConfirmed,"edit-revokes-log-confirmation",vm.LogStatus);
            vm.LogNote="synthetic note";
            Run(vm.LogPreviewCommand);
            vm.LogConfirmed=true;
            var saved = Path.Combine(dir, "private-log.json");
            Invoke(log, "SaveLog", null, saved);
            check(vm.HasLogReview && !vm.LogConfirmed && StandSessions.Load(saved).Note == "synthetic note",
                "stand-file-roundtrip", vm.LogStatus);

            var cycles = new GraMonitorView();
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
            vm.CycleVoltage = "not a voltage";
            vm.ConfirmCycle = true;
            Invoke(cycles, "SaveCycle", null);
            check(vm.CycleFileStatus.Contains("Dezimalzahl"), "invalid-cycle-voltage", vm.CycleFileStatus);
            vm.CycleVoltage = "12,5";
            vm.CycleReport = 1;
            vm.ConfirmCycle = true;
            Invoke(cycles,"SaveCycle",null);
            check(vm.ConfirmCycle,"cancel-cycle-keeps-confirmation",vm.CycleFileStatus);
            var target = Path.Combine(dir, "cycle.json");
            Invoke(cycles, "SaveCycle", null, target);
            check(!vm.ConfirmCycle && GraCycles.Load(target).Context.SupplyVolts == 12.5m,
                "cycle-file-roundtrip", vm.CycleFileStatus);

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
                    Press("Zuordnung speichern");
                    check(!result.IsCompleted && accept.IsEnabled, "csv-cancel-save-" + id, "");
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
                }
                Press("Abbrechen");
                check(result.IsCompletedSuccessfully && result.Result is null, "csv-cancel-" + id, "");
            }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }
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
