using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Threading;
using OBDetektiv.Core;
using OBDetektiv.Desktop;

// Run each stage in its own process. Only the private database and the expected ID cross restarts.
internal static class VisitRestartSmoke
{
    internal static int Run(string stage, string folder)
    {
        string root = Path.GetFullPath(folder);
        string marker = Path.Combine(root, "visit-smoke.id");
        if (stage == "create")
        {
            if (Directory.Exists(root)) throw new IOException("Fresh test directory required.");
            Directory.CreateDirectory(root);
        }
        else if (stage is not ("resume" or "verify") || !File.Exists(marker))
            throw new InvalidDataException("Missing offline visit fixture.");

        Environment.SetEnvironmentVariable(AppPaths.DataRootVariable, root);
        using var session = HeadlessUnitTestSession.StartNew(typeof(SmokeApp));
        return session.Dispatch(() =>
        {
            var sink = new BindingErrorSink();
            Logger.Sink = sink;
            Check(AppPaths.Root == root, "private data root");
            var window = new MainWindow { Width = 1366, Height = 900 };
            window.Show();
            var vm = (MainViewModel)window.DataContext!;
            vm.Page = 5;
            Dispatcher.UIThread.RunJobs();
            if (stage == "create") Create(vm, marker);
            else Resume(vm, Guid.Parse(File.ReadAllText(marker)), stage == "verify");
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Check(sink.Errors.Count == 0, "bindings " + string.Join(", ", sink.Errors));
            Console.WriteLine("PASS visit restart " + stage);
            return 0;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void Create(MainViewModel vm, string marker)
    {
        vm.VisitNotes = "Ohne Profil";
        vm.SaveVisitCommand.Execute(null);
        vm.VisitNotes = "Während des Speicherns geändert";
        WaitForStorage(vm);
        Check(vm.ActiveVisit.IsDirty && vm.VisitNotes == "Während des Speicherns geändert", "ongoing edits stay unsaved");
        Check(vm.SavedVisits.Count == 1, "unassigned visit saved");
        vm.VehicleLabel = "Testprofil";
        vm.HistoryAddVehicleCommand.Execute(null);
        Check(vm.HistoryVehicle != null && vm.SavedVisits.Count == 0, "separate profile");
        vm.ElmFaultsSimulateCommand.Execute(null);
        vm.RecordVisitFaults(null);
        vm.ElmLiveSimulateCommand.Execute("drive-boost-low");
        vm.VehicleDataSimulateCommand.Execute(null);
        vm.BatterySimulateCommand.Execute(null);
        vm.VisitVehicle = "Beispiel";
        vm.VisitNotes = "Erste Notiz";
        vm.ThermostatAmbient = "4,5";
        vm.ReferenceConditionsText = "Ebene Strecke";
        vm.ReferenceReasonText = "Referenz";
        Execute(vm, vm.SaveVisitCommand);
        Check(vm.SavedVisits.Single().Revision == 1 && !vm.ActiveVisit.IsDirty, "initial save");
        File.WriteAllText(marker, vm.ActiveVisit.Id.ToString());
    }

    private static void Resume(MainViewModel vm, Guid id, bool verify)
    {
        Check(vm.HistoryVehicle == null && vm.SavedVisits.Single().ProfileId == null, "unassigned index on startup");
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.VisitNotes == "Ohne Profil", "unassigned notes");
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        Check(vm.SavedVisits.Single().Id == id && vm.VisitNotes == "", "profile index without automatic restore");
        vm.VisitNotes = "Anderer Entwurf";
        var draft = vm.ActiveVisit;
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.ActiveVisit.Id == id && vm.VisitVehicle == "Beispiel" && vm.VisitHeading.Contains("früher erfasst") &&
            vm.ThermostatAmbient == "4,5" && vm.ReferenceConditionsText == "Ebene Strecke" && vm.ReferenceReasonText == "Referenz",
            "identity, annotations and historical label");
        Check(vm.Report.HasFaultResult && vm.Report.FaultHeadline.Contains("abgebrochen") &&
            vm.VisibleFrames.Count > 0 && vm.HasVehicleData && vm.BatteryCurve.Count > 0, "restored measurements");
        Check(!vm.ConfirmHardware && !vm.ElmFaultConsent && !vm.ElmLiveConsent && !vm.BatteryConsent &&
            !vm.CanSaveElmFaults && vm.SelectedElmPort == null && vm.ActiveVisit.ReportSavedAt == null, "no connection, consent or export restored");
        Check(vm.VisitNotes == (verify ? "Fortgesetzt" : "Erste Notiz") &&
            vm.SavedVisits.Single().Revision == (verify ? 2 : 1) && !vm.ActiveVisit.IsDirty, "latest revision");
        Check(vm.ActiveVisit.FaultsMatchRecording && vm.ActiveVisit.DataMatchRecording, "original acquisition retained");
        if (!verify)
        {
            vm.VisitNotes = "Fortgesetzt";
            Check(vm.ActiveVisit.IsDirty, "edits detected");
            vm.ActiveVisit = draft;
            Check(vm.VisitNotes == "Anderer Entwurf", "draft preserved");
            Execute(vm, vm.OpenSavedVisitCommand);
            Check(vm.VisitNotes == "Fortgesetzt", "reopening preserves unsaved changes");
            Execute(vm, vm.SaveVisitCommand);
            Check(vm.SavedVisits.Single().Revision == 2, "update without duplicate");
        }
        else
        {
            vm.ElmLiveSimulateCommand.Execute("drive-boost-ok");
            Check(!vm.VisitInput().FaultsMatchRecording && !vm.VisitInput().DataMatchRecording,
                "new measurements do not absorb older evidence");
        }
    }

    private static void Execute(MainViewModel vm, ICommand command)
    {
        command.Execute(null);
        WaitForStorage(vm);
    }

    private static void WaitForStorage(MainViewModel vm)
    {
        var watch = Stopwatch.StartNew();
        while (vm.VisitStorageBusy && watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Dispatcher.UIThread.RunJobs();
        Check(!vm.VisitStorageBusy && (vm.VisitStorageMessage.Length == 0 || vm.VisitStorageMessage.StartsWith("Bereits geöffnet")),
            vm.VisitStorageMessage);
    }

    private static void Check(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException(detail);
    }
}
