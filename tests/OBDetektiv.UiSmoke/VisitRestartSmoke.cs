using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Threading;
using OBDetektiv.Core;
using OBDetektiv.Desktop;
using OBDetektiv.History;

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
        else if (stage is not ("resume" or "verify" or "interrupt" or "recover") || !File.Exists(marker))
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
            switch (stage)
            {
                case "create": Create(vm, marker); break;
                case "interrupt": Interrupt(vm); break;
                case "recover": Recover(window, vm); break;
                default: Resume(vm, Guid.Parse(File.ReadAllText(marker)), stage == "verify"); break;
            }
            CloseAndWait(window);
            Check(!vm.HasPendingVisitChanges, "close waits for all profiles");
            Check(sink.Errors.Count == 0, "bindings " + string.Join(", ", sink.Errors));
            Console.WriteLine("PASS visit restart " + stage);
            return 0;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void Create(MainViewModel vm, string marker)
    {
        Check(!File.Exists(HistoryStore.DefaultPath), "startup without edits leaves no database");
        vm.VisitNotes = "Ohne Profil";
        vm.SaveVisitCommand.Execute(null);
        vm.VisitNotes = "Während des Speicherns geändert";
        Check(vm.ActiveVisit.IsDirty, "ongoing edit remains dirty before commit");
        WaitForStorage(vm);
        Check(!vm.ActiveVisit.IsDirty && vm.VisitNotes == "Während des Speicherns geändert", "ongoing edit included");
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
        vm.ClearProfileCommand.Execute(null);
        vm.VisitNotes = "Letzte Eingabe vor dem Schließen";
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        Check(vm.HasPendingVisitChanges, "pending edit from another profile");
    }

    private static void Resume(MainViewModel vm, Guid id, bool verify)
    {
        Check(vm.HistoryVehicle == null && vm.SavedVisits.Single().ProfileId == null, "unassigned index on startup");
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.VisitNotes == "Letzte Eingabe vor dem Schließen", "unassigned notes flushed on close");
        vm.HistoryVehicle = vm.HistoryVehicles.Single();
        Check(vm.SavedVisits.Count == (verify ? 2 : 1) && vm.VisitNotes == "", "profile index without automatic restore");
        vm.SelectedSavedVisit = vm.SavedVisits.Single(v => v.Id == id);
        var draft = vm.ActiveVisit;
        if (!verify) vm.VisitNotes = "Anderer Entwurf";
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.ActiveVisit.Id == id && vm.VisitVehicle == "Beispiel" && vm.VisitHeading.Contains("früher erfasst") &&
            vm.ThermostatAmbient == "4,5" && vm.ReferenceConditionsText == "Ebene Strecke" && vm.ReferenceReasonText == "Referenz",
            "identity, annotations and historical label");
        Check(vm.Report.HasFaultResult && vm.Report.FaultHeadline.Contains("abgebrochen") &&
            vm.VisibleFrames.Count > 0 && vm.HasVehicleData && vm.BatteryCurve.Count > 0, "restored measurements");
        Check(!vm.ConfirmHardware && !vm.ElmFaultConsent && !vm.ElmLiveConsent && !vm.BatteryConsent &&
            !vm.CanSaveElmFaults && vm.SelectedElmPort == null && vm.ActiveVisit.ReportSavedAt == null, "no connection, consent or export restored");
        Check(vm.VisitNotes == (verify ? "Fortgesetzt" : "Erste Notiz") &&
            vm.SavedVisits.Single(v => v.Id == id).Revision == (verify ? 2 : 1) && !vm.ActiveVisit.IsDirty, "latest revision");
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
            Check(vm.SavedVisits.Count == 2 && vm.SavedVisits.Single(v => v.Id == id).Revision == 2 &&
                vm.SavedVisits.Single(v => v.Id == draft.Id).Revision == 1, "update without duplicate and separate autosaved draft");
        }
        else
        {
            vm.ElmLiveSimulateCommand.Execute("drive-boost-ok");
            Check(!vm.VisitInput().FaultsMatchRecording && !vm.VisitInput().DataMatchRecording,
                "new measurements do not absorb older evidence");
        }
    }

    private static void Interrupt(MainViewModel vm)
    {
        Execute(vm, vm.OpenSavedVisitCommand);
        vm.ElmFaultsSimulateCommand.Execute(null);
        vm.VisitNotes = "Vor Prozessabbruch";
        WaitUntil(() => !vm.HasPendingVisitChanges, "automatic commit");
        Check(vm.ActiveVisit.Persisted != null && !vm.ActiveVisit.IsDirty, "confirmed without save command");
        Console.WriteLine("PASS automatic commit before process exit");
        // Bypass window closing, application shutdown and disposal of the headless session.
        Environment.Exit(0);
    }

    private static void Recover(MainWindow window, MainViewModel vm)
    {
        Execute(vm, vm.OpenSavedVisitCommand);
        Check(vm.VisitNotes == "Vor Prozessabbruch" && vm.Report.HasFaultResult && !vm.ElmFaultConsent,
            "automatic commit survives abrupt exit without restoring permissions");
        var store = new HistoryStore(HistoryStore.DefaultPath);
        var id = vm.ActiveVisit.Id;
        var revision = vm.ActiveVisit.Persisted!.Revision;
        vm.VisitNotes = "Vor Prozessabbruch";
        Check(!vm.HasPendingVisitChanges, "unchanged note schedules no write");

        // Inject a rejected snapshot, then correct it after cancelling the close.
        vm.ActiveVisit.Reason = new string('x', 241);
        vm.VisitNotes = "Noch zu retten";
        window.Close();
        WaitUntil(() => window.OwnedWindows.Count > 0, "failed close warning");
        Check(window.IsVisible && vm.VisitSaveWarning.Length > 0 && vm.ActiveVisit.IsDirty &&
            store.LoadVisit(id, null).Snapshot.Notes == "Vor Prozessabbruch", "failed write preserves last commit");
        window.OwnedWindows.Single().Close(false);
        WaitUntil(() => ((Avalonia.Controls.Control)window.Content!).IsEnabled, "return to editor");
        vm.ReferenceReasonText = "Korrigiert";
        WaitUntil(() => !vm.HasPendingVisitChanges, "corrected write");
        var result = store.LoadVisit(id, null);
        Check(vm.VisitSaveWarning == "" && result.Index.Revision == revision + 1 &&
            result.Snapshot.Notes == "Noch zu retten", "correction preserves edits and advances a single revision");
    }

    internal static void CheckConcurrentEdit(string root)
    {
        var store = new HistoryStore(Path.Combine(root, "overlapping-edits.db"));
        var visit = new VisitSession(profile: null) { Notes = "Erste Fassung" };
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        VisitIndex Save(VisitSnapshot snapshot, long revision)
        {
            if (revision == 0)
            {
                started.Set();
                if (!release.Wait(TimeSpan.FromSeconds(30))) throw new TimeoutException();
            }
            return store.SaveVisit(snapshot, revision);
        }

        bool dirtyAfterFirstWrite = false;
        var queue = new VisitSaveQueue(Save, saved =>
        {
            if (saved.Persisted?.Revision == 1) dirtyAfterFirstWrite = saved.IsDirty;
        });
        visit.MarkEdited();
        queue.Request(visit);
        try
        {
            WaitUntil(() => started.IsSet, "first snapshot in progress");
            foreach (string notes in new[] { "Zweite Fassung", "Letzte Fassung" })
            {
                visit.Notes = notes;
                visit.MarkEdited();
                queue.Request(visit);
            }
        }
        finally { release.Set(); }
        WaitUntil(() => queue.Completion.IsCompleted, "queued edits committed");
        queue.Completion.GetAwaiter().GetResult();
        var result = store.LoadVisit(visit.Id, null);
        Check(dirtyAfterFirstWrite && !visit.IsDirty && result.Index.Revision == 2 &&
            result.Snapshot.Notes == "Letzte Fassung", "ongoing edits coalesced without a stale clean state");
    }

    internal static void CloseAndWait(MainWindow window)
    {
        window.Close();
        WaitUntil(() => !window.IsVisible, "window close");
    }

    private static void Execute(MainViewModel vm, ICommand command)
    {
        command.Execute(null);
        WaitForStorage(vm);
    }

    private static void WaitForStorage(MainViewModel vm)
    {
        WaitUntil(() => !vm.VisitStorageBusy, "manual save or open");
        Check(vm.VisitStorageMessage.Length == 0 || vm.VisitStorageMessage.StartsWith("Bereits geöffnet"), vm.VisitStorageMessage);
    }

    private static void WaitUntil(Func<bool> done, string detail)
    {
        var watch = Stopwatch.StartNew();
        while (!done() && watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Dispatcher.UIThread.RunJobs();
        Check(done(), detail);
    }

    private static void Check(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException(detail);
    }
}
